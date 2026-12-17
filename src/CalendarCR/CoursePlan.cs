namespace CalendarCR;

public sealed record ImportPlan(Schedule[] Items, int Merged, int Duplicates, string[] Errors, string[] Conflicts)
{
    public string Summary => $"{Items.Select(x => Term.CourseKey(x.Title)).Distinct().Count()} 门课　新增 {Items.Length} 次　合并 {Merged} 次　已有 {Duplicates} 次　冲突 {Conflicts.Length} 次";

    // 先在内存中按真实日期展开。教师分行不重复占用时间，地点、教学班不同则交给用户核对。
    public static ImportPlan Preview(CalendarData data, Term term, IEnumerable<CourseRow> source, string batchName,
        bool combine = false, Guid? goal = null, Guid? batchId = null, bool overrideGoal = false)
    {
        var batch = batchId ?? Guid.NewGuid();
        List<string> errors = [], conflicts = [];
        var unique = new Dictionary<(DateOnly, Period, string, string, string, string), Schedule>();
        var colors = data.Items.Where(s => s.Course?.TermId == term.Id).GroupBy(s => Term.CourseKey(s.Title))
            .ToDictionary(g => g.Key, g => g.First().Course!.Color);
        int merged = 0, duplicates = 0;
        foreach (var row in source)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(row.Title)) throw new FormatException("缺少课程名。");
                int day = TeachingWeeks.DayNumber(row.Day);
                var time = row.Time == "" ? TeachingWeeks.ResolvePeriod(row.Slots, term) : Period.Parse(row.Time);
                var color = row.Color;
                var courseKey = Term.CourseKey(row.Title);
                if (color == "" && !colors.TryGetValue(courseKey, out color))
                {
                    color = Lesson.Palette.FirstOrDefault(c => !colors.ContainsValue(c)) ?? Lesson.AutoColor(row.Title);
                    colors[courseKey] = color;
                }
                if (!Appearance.ValidColor(color)) throw new FormatException("颜色需填写 # 和六位十六进制数字。");
                var course = new Lesson(term.Id, batch, batchName, row.Code, row.ClassName, row.Room, row.Teacher, row.Note, color)
                { GoalOverride = overrideGoal || goal.HasValue };
                foreach (int week in TeachingWeeks.Parse(row.Weeks, term.Weeks))
                {
                    var date = term.Day(week, day);
                    var key = (date, time, row.Title, row.Code, row.ClassName, row.Room);
                    if (unique.TryGetValue(key, out var old))
                    {
                        string Union(string a, string b) => string.Join("、", (a + "、" + b).Split('、',
                            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct());
                        unique[key] = old with
                        {
                            Course = course with
                            {
                                Teacher = Union(old.Course!.Teacher, course.Teacher),
                                Note = Union(old.Course.Note, course.Note)
                            }
                        };
                        merged++;
                        continue;
                    }
                    if (unique.Count >= 5000) return new([], 0, 0, ["一次最多预览 5000 个时段，请分学期导入。"], []);
                    unique[key] = new(Guid.NewGuid(), row.Title, date, time.Start, time.End - time.Start)
                    { Course = course, GoalId = course.GoalOverride ? goal : term.GoalFor(row.Title) };
                }
            }
            catch (FormatException ex) { errors.Add($"{row.Origin}　{row.Title}　{ex.Message}"); }
        }

        List<Schedule> arranged = [];
        foreach (var s in unique.Values.OrderBy(x => x.Date).ThenBy(x => x.StartMinute))
        {
            var last = arranged.LastOrDefault();
            if (combine && last != null && s.Date == last.Date && last.Title == s.Title && last.Course == s.Course &&
                s.StartMinute >= last.EndMinute && s.StartMinute - last.EndMinute <= 30)
            {
                arranged[^1] = last with { Duration = s.EndMinute - last.StartMinute };
                merged++;
            }
            else arranged.Add(s);
        }
        List<Schedule> ready = [];
        foreach (var day in arranged.GroupBy(x => x.Date))
        {
            var occupied = data.On(day.Key).ToList();
            foreach (var s in day)
            {
                var overlap = occupied.FirstOrDefault(x => s.Collision(x) != null);
                if (overlap != null)
                {
                    if (overlap.Course is Lesson existing && existing.TermId == term.Id && s.Title == overlap.Title &&
                        s.StartMinute == overlap.StartMinute && s.Duration == overlap.Duration &&
                        existing.Code == s.Course!.Code && existing.Room == s.Course.Room && existing.ClassName == s.Course.ClassName &&
                        existing.Teacher == s.Course.Teacher && existing.Note == s.Course.Note) duplicates++;
                    else conflicts.Add($"{s.Date:yyyy-MM-dd} {s.TimeRange}「{s.Title}」{s.Course!.Room} 与 {overlap.TimeRange}「{overlap.Title}」{overlap.Course?.Room} 重叠");
                    continue;
                }
                ready.Add(s);
                occupied.Add(s);
            }
        }
        return new(ready.ToArray(), merged, duplicates, errors.ToArray(), conflicts.ToArray());
    }

    public CalendarData Apply(CalendarData data, Term term, bool skip)
    {
        if (Items.Length == 0 || Errors.Length != 0 || Conflicts.Length > 0 && !skip)
            throw new InvalidOperationException("请先修正错误或确认跳过冲突。");
        var next = data.WithTerm(term);
        return next with { Items = [.. next.Items, .. Items] };
    }

    public static Change Remove(CalendarData data, IEnumerable<Schedule> eventsToRemove, string description)
    {
        var events = eventsToRemove.ToArray();
        var ids = events.Select(s => s.Id).ToHashSet();
        var removed = data with { Items = data.Items.Where(s => !ids.Contains(s.Id)).ToArray() };
        string? error = data.Records.Any(r => ids.Contains(r.TaskId)) ? "包含已记录的课程，已阻止操作。请先备份并核对完成记录。" : null;
        return new(removed, $"{description}\n将移除 {events.Length} 次上课安排，其他日程不变。", error);
    }

    public static Change Adjust(CalendarData data, Term term, DateOnly from, DateOnly to, bool copy, bool cancel)
    {
        var items = data.Items.Where(x => x.Course?.TermId == term.Id && x.Date == from).ToArray();
        if (items.Length == 0 || !cancel && (!term.Contains(to) || from == to))
            return new(data, "调停课", "原日期无课、日期相同或目标日期超出学期。");
        if (cancel) return Remove(data, items, $"停课　{from:yyyy-MM-dd}");
        var target = data.Items.Where(x => x.Course?.TermId == term.Id && x.Date == to).ToArray();
        var remove = Remove(data, copy ? target : items, "调整课表");
        var added = items.Select(x => x with { Id = Guid.NewGuid(), Date = to }).ToArray();
        var next = remove.Next with { Items = [.. remove.Next.Items, .. added] };
        string description = copy ? $"按原日课表上课，替换目标日的 {target.Length} 次课程。原日保留。" : "将课程移至目标日，原日停课。";
        return new(next, $"{from:yyyy-MM-dd} → {to:yyyy-MM-dd}\n{description}\n\n" +
            string.Join("\n", items.Select(s => $"{s.TimeRange}　{s.Title}")), remove.Error ?? next.Validate());
    }
}
