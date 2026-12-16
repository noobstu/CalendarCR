namespace CalendarCR;

public sealed record Goal(Guid Id, string Name, Guid? ParentId, bool Archived = false, bool Folded = false);
public sealed record Completion(Guid TaskId, DateOnly Date, int Minutes, string Note);
public sealed record Totals(long Minutes, int Days)
{
    public override string ToString() => $"{Minutes} 分钟  ·  {Days} 天";
}

public sealed record CalendarData(int Version, Schedule[] Items, Completion[] Records, Goal[] Goals)
{
    public static CalendarData Empty => new(2, [], [], []);
    public bool Motion { get; init; } = true;
    public bool Reminders { get; init; } = true;
    public DateOnly[] Rewarded { get; init; } = [];

    // 每次仅展开指定日期。规则和发生日共同确定一条记录。
    public IEnumerable<Schedule> On(DateOnly date) =>
        Items.Where(s => s.Occurs(date)).Select(s => s with { Date = date }).OrderBy(s => s.StartMinute);

    public Schedule[] Week(DateOnly monday) => Enumerable.Range(0, 7).SelectMany(i => On(monday.AddDays(i))).ToArray();
    public Completion? RecordFor(Schedule s) => Records.FirstOrDefault(r => r.TaskId == s.Id && r.Date == s.Date);

    public bool Under(Guid? node, Guid? ancestor)
    {
        if (ancestor == null) return true;
        while (node != null)
        {
            if (node == ancestor) return true;
            node = Goals.First(g => g.Id == node).ParentId;
        }
        return false;
    }

    public string PathOf(Guid? id)
    {
        if (id == null) return "未归类";
        var path = new Stack<string>();
        while (id != null)
        {
            var node = Goals.First(g => g.Id == id);
            path.Push(node.Name + (node.Archived ? "（已归档）" : ""));
            id = node.ParentId;
        }
        return string.Join(" / ", path);
    }

    public IEnumerable<Completion> History(Guid? goal = null, DateOnly? monday = null)
    {
        var ids = Items.Where(x => Under(x.GoalId, goal)).Select(x => x.Id).ToHashSet();
        return Records.Where(r => ids.Contains(r.TaskId) && (monday == null ||
            (r.Date >= monday && r.Date.DayNumber - monday.Value.DayNumber < 7)));
    }

    public Totals Stats(Guid? goal = null, DateOnly? monday = null)
    {
        var entries = History(goal, monday).Where(r => r.Minutes > 0).ToArray();
        return new Totals(entries.Sum(r => (long)r.Minutes), entries.Select(r => r.Date).Distinct().Count());
    }

    public CalendarData Record(Schedule item, int? minutes, string note = "")
    {
        var remaining = Records.Where(x => x.TaskId != item.Id || x.Date != item.Date);
        if (minutes.HasValue)
            remaining = remaining.Append(new Completion(item.Id, item.Date, minutes.Value, note.Trim()));
        return this with
        {
            Records = remaining.ToArray(),
            Rewarded = minutes > 0 && !Rewarded.Contains(item.Date) ? [.. Rewarded, item.Date] : Rewarded
        };
    }

    public CalendarData WithGoal(Goal node) => this with
    {
        Goals = Goals.Any(x => x.Id == node.Id)
            ? Goals.Select(x => x.Id == node.Id ? node : x).ToArray() : [.. Goals, node]
    };

    public string? Validate()
    {
        if (Version != 2 || Items == null || Records == null || Goals == null || Rewarded == null)
            return "文件格式不受支持。";
        var parents = new Dictionary<Guid, Guid?>();
        foreach (var goal in Goals)
            if (goal == null || goal.Id == Guid.Empty || string.IsNullOrWhiteSpace(goal.Name) ||
                !parents.TryAdd(goal.Id, goal.ParentId)) return "目标名称或编号无效。";
        foreach (var goal in Goals)
        {
            var visited = new HashSet<Guid>();
            var parent = goal.ParentId;
            while (parent is Guid id)
            {
                if (!visited.Add(id)) return "不能将目标移到自身或自己的子项目下。";
                if (!parents.TryGetValue(id, out parent)) return "找不到上级目标。";
            }
        }
        var byId = new Dictionary<Guid, Schedule>();
        foreach (var item in Items)
        {
            if (item == null || item.Id == Guid.Empty || !byId.TryAdd(item.Id, item))
                return "日程编号无效或重复。";
            if (item.Validate([]) is string error) return error;
            if (item.GoalId is Guid id && !parents.ContainsKey(id)) return "找不到所属目标。";
            if (item.Weekdays is < 0 or > 127 || item.SeriesId == Guid.Empty ||
                item.Weekdays != 0 && item.SeriesId == null ||
                item.Weekdays == 0 && (item.StopBefore != null || item.Excluded != null) ||
                item.StopBefore <= item.Date) return "请检查重复星期和生效日期。";
        }
        var keys = new HashSet<(Guid, DateOnly)>();
        foreach (var r in Records)
            if (r == null || r.Note == null || r.Minutes < 0 || !keys.Add((r.TaskId, r.Date)) ||
                !byId.TryGetValue(r.TaskId, out var task) || !task.Occurs(r.Date))
                return "完成记录无效或对应的日程已被移除。";
        var conflicts = new List<string>();
        for (int i = 0; i < Items.Length; i++)
            for (int j = 0; j < i; j++)
                if (Items[i].Collision(Items[j]) is DateOnly day)
                {
                    conflicts.Add($"{day:yyyy-MM-dd}「{Items[j].Title}」{Items[j].TimeRange} 与「{Items[i].Title}」{Items[i].TimeRange} 重叠。");
                    if (conflicts.Count == 5) return string.Join("\n", conflicts) + "\n请先解决以上冲突。";
                }
        return conflicts.Count > 0 ? string.Join("\n", conflicts) : null;
    }
}
