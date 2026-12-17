namespace CalendarCR;

// 预览只生成候选数据。用户确认后，CalendarStore 一次性校验并写入。
public sealed record Change(CalendarData Next, string Preview, string? Error)
{
    public static Change Plan(CalendarData data, Schedule? original, Schedule? replacement, bool future = false)
    {
        var rows = data.Items.ToList();
        var records = data.Records.ToList();
        var skipped = new List<string>();
        string scope = original == null ? "新增" : "仅这一次";
        if (original?.SeriesId is Guid group && future)
        {
            scope = $"从 {original.Date:yyyy-MM-dd} 起，此组当日及以后的安排";
            DateOnly pivot = original.Date;
            var protectedDates = new HashSet<DateOnly>();
            var excluded = new HashSet<DateOnly>();
            var previous = rows.Where(r => r.SeriesId == group).ToArray();
            var stop = previous.Where(r => r.Weekdays != 0).Max(r => r.StopBefore);
            if (previous.Any(r => r.Weekdays != 0 && r.StopBefore == null)) stop = null;
            foreach (var row in previous)
            {
                if (row.Weekdays == 0 && row.Date < pivot || row.StopBefore <= pivot) continue;
                rows.Remove(row);
                if (row.Excluded != null) excluded.UnionWith(row.Excluded.Where(x => x >= pivot));
                if (row.Weekdays != 0 && row.Date < pivot)
                    rows.Add(row with { StopBefore = pivot, Excluded = row.Excluded?.Where(d => d < pivot).ToArray() });

                // 按原值冻结已完成实例。即使新规则删掉该星期，记录仍能找到原任务。
                foreach (var entry in data.Records.Where(r => r.TaskId == row.Id && r.Date >= pivot))
                {
                    var copy = Single(row, entry.Date) with { SeriesId = replacement == null ? null : group };
                    rows.Add(copy);
                    records.Remove(entry);
                    records.Add(entry with { TaskId = copy.Id });
                    protectedDates.Add(entry.Date);
                    skipped.Add($"{entry.Date:yyyy-MM-dd}　{row.Title}（{entry.Minutes} 分钟）");
                }
            }
            foreach (var one in previous.Where(r => r.Weekdays == 0)) excluded.Remove(one.Date);
            excluded.UnionWith(protectedDates);
            if (replacement != null)
            {
                if (replacement.Weekdays == 0 || replacement.Date != pivot)
                    return new(data, scope, "请选择每周重复的星期，并保持分界日期不变。");
                replacement = replacement with { Id = Guid.NewGuid(), SeriesId = group, StopBefore = stop,
                    Excluded = excluded.Order().ToArray() };
            }
        }
        else if (original != null)
        {
            if (data.RecordFor(original) != null)
                return new(data, scope, "这次已有实际记录。如需修改计划或删除，请先撤销完成。");
            var row = rows.Single(x => x.Id == original.Id);
            rows.Remove(row);
            if (row.Weekdays != 0)
                rows.Add(row with { Excluded = [.. row.Excluded ?? [], original.Date] });
            if (replacement != null && original.SeriesId != null)
                replacement = Single(replacement, replacement.Date) with
                {
                    SeriesId = original.Date == replacement.Date ? original.SeriesId : null
                };
        }
        if (replacement != null)
        {
            if (replacement.Course is { GoalOverride: false })
                replacement = replacement with { GoalId = data.InheritedGoal(replacement) };
            if (replacement.Weekdays != 0 && replacement.SeriesId == null)
                replacement = replacement with { SeriesId = Guid.NewGuid() };
            rows.Add(replacement);
        }
        var next = data with { Items = rows.ToArray(), Records = records.ToArray() };
        if (replacement == null && !future)
        {
            string effect = original!.SeriesId == null ? "删除后无法直接撤销。" : "仅删除这一次，其他日期的安排保持不变。";
            return new(next, $"确定删除「{original.Title}」吗？\n{original.Date:yyyy-MM-dd}　{original.TimeRange}\n\n{effect}", next.Validate());
        }
        var change = replacement == null ? "停止这组重复安排。之前的日程和所有已完成记录都会保留。" :
            $"「{replacement.Title}」  {replacement.Date:yyyy-MM-dd}　{replacement.TimeRange}  ·  {replacement.Duration} 分钟\n{data.PathOf(replacement.GoalId)}";
        if (replacement?.Weekdays > 0)
            change += $"\n每周{Days(replacement.Weekdays)}" +
                (replacement.StopBefore is DateOnly end ? $"，{end:yyyy-MM-dd} 起停止" : "");
        if (!future && original?.SeriesId != null && replacement?.Date != original.Date)
            change += "\n跨日期移动后，这次将成为独立日程。";
        string previousText = original == null ? "" : $"原计划　{original.Date:yyyy-MM-dd}  {original.TimeRange}  {original.Title}\n";
        string protectedText = skipped.Count == 0 ? "" : $"\n\n已完成，跳过 {skipped.Count} 项\n" + string.Join("\n", skipped);
        return new(next, $"{scope}\n{previousText}{change}{protectedText}", next.Validate());
    }

    internal static Schedule Single(Schedule row, DateOnly date) => row with
    {
        Id = Guid.NewGuid(), Date = date, Weekdays = 0, StopBefore = null, Excluded = null
    };

    public static string Days(int mask) =>
        string.Join("、", Enumerable.Range(0, 7).Where(i => (mask & (1 << i)) != 0).Select(i => "一二三四五六日"[i]));

    public static Change Batch(CalendarData data, HashSet<Guid> selected, int? start, int? duration,
                               bool changeGoal, Guid? goal)
    {
        int skipped = 0, changed = 0;
        var rows = new List<Schedule>();
        var lines = new List<string>();
        foreach (var row in data.Items)
        {
            if (!selected.Contains(row.Id)) { rows.Add(row); continue; }
            if (row.SeriesId != null || row.Course != null || data.RecordFor(row) != null)
            {
                rows.Add(row);
                lines.Add($"跳过　{row.Date:yyyy-MM-dd}　{row.Title}（已完成或重复安排）");
                skipped++;
                continue;
            }
            var edited = row with { StartMinute = start ?? row.StartMinute, Duration = duration ?? row.Duration,
                                    GoalId = changeGoal ? goal : row.GoalId };
            rows.Add(edited);
            lines.Add($"{row.Date:MM-dd}　{row.Title}　{row.TimeRange} → {edited.TimeRange}" +
                      (changeGoal ? $"　→ {data.PathOf(goal)}" : ""));
            changed++;
        }
        var next = data with { Items = rows.ToArray() };
        return new(next, $"修改 {changed} 项，跳过 {skipped} 项\n\n" + string.Join("\n", lines),
            changed == 0 ? "没有可修改的单次日程。" : next.Validate());
    }
}
