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
    public Term[] Terms { get; init; } = [];
    public Guid? SelectedTerm { get; init; }
    public bool ShowCourses { get; init; } = true;
    public Dictionary<string, int[]> ColumnMaps { get; init; } = new();

    public Term? TermFor(Schedule s) => s.Course == null ? null : Terms.First(t => t.Id == s.Course.TermId);
    public bool NeedsRecord(Schedule s) => TermFor(s)?.Pending ?? true;
    public bool Counts(Schedule s) => TermFor(s)?.Track ?? true;
    public Schedule[][] CoursesFor(Term term) => Items.Where(s => s.Course?.TermId == term.Id)
        .OrderBy(s => s.Date).ThenBy(s => s.StartMinute)
        .GroupBy(s => Term.CourseKey(s.Title)).Select(g => g.ToArray()).ToArray();

    public Guid? InheritedGoal(Schedule item) => TermFor(item)?.GoalFor(item.Title);

    // 旧版只有最终目标。和原默认值不同的课次应保留原选择。
    public bool HasLessonOverride(Schedule item) => item.Course != null &&
        (item.Course.GoalOverride || item.GoalId != InheritedGoal(item));

    public CalendarData WithCourseGoal(Term term, string title, Guid? goal, bool inherit, bool resetOverrides = false)
    {
        var key = Term.CourseKey(title);
        var rules = new Dictionary<string, Guid?>(term.CourseGoals);
        if (inherit) rules.Remove(key);
        else rules[key] = goal;
        return SaveTerm(term with { CourseGoals = rules }, resetOverrides ? key : null);
    }

    public CalendarData WithTerm(Term term) => SaveTerm(term, null);

    private CalendarData SaveTerm(Term term, string? resetCourse)
    {
        bool exists = Terms.Any(t => t.Id == term.Id);
        Schedule Resolve(Schedule item)
        {
            if (item.Course is not Lesson lesson || lesson.TermId != term.Id) return item;
            if (HasLessonOverride(item) && (resetCourse == null || Term.CourseKey(item.Title) != resetCourse))
                return lesson.GoalOverride ? item : item with { Course = lesson with { GoalOverride = true } };
            var goal = term.GoalFor(item.Title);
            if (!lesson.GoalOverride && goal == item.GoalId) return item;
            return item with { GoalId = goal, Course = lesson with { GoalOverride = false } };
        }
        return this with
        {
            Version = 3, SelectedTerm = term.Id,
            Terms = exists ? Terms.Select(t => t.Id == term.Id ? term : t).ToArray() : [.. Terms, term],
            Items = exists ? Items.Select(Resolve).ToArray() : Items
        };
    }

    // 已记录的日程只改资料。为重复安排的单次改色保留原规则和其他日期的记录。
    public CalendarData UpdateDetails(Schedule original, Schedule replacement)
    {
        var row = Items.Single(x => x.Id == original.Id);
        if (row.Course is Lesson course && replacement.Course is Lesson edit)
        {
            var updated = row with
            {
                Course = course with { Teacher = edit.Teacher, Room = edit.Room, Color = edit.Color, GoalOverride = edit.GoalOverride },
                GoalId = edit.GoalOverride ? replacement.GoalId : InheritedGoal(row)
            };
            return this with { Items = Items.Select(x => x.Id == row.Id ? updated : x).ToArray() };
        }
        if (row.BlockColor == replacement.BlockColor) return this;
        var changed = row with { BlockColor = replacement.BlockColor };
        if (row.Weekdays == 0)
            return this with { Items = Items.Select(x => x.Id == row.Id ? changed : x).ToArray() };
        var single = Change.Single(changed, original.Date);
        var rule = row with { Excluded = [.. row.Excluded ?? [], original.Date] };
        return this with
        {
            Items = [.. Items.Select(x => x.Id == row.Id ? rule : x), single],
            Records = Records.Select(r => r.TaskId == row.Id && r.Date == original.Date ? r with { TaskId = single.Id } : r).ToArray()
        };
    }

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

    public Totals Stats(Guid? goal = null, DateOnly? monday = null, bool singleDay = false)
    {
        var ignored = Items.Where(s => !Counts(s)).Select(s => s.Id).ToHashSet();
        var entries = History(goal, monday).Where(r => r.Minutes > 0 && !ignored.Contains(r.TaskId) &&
            (!singleDay || r.Date == monday)).ToArray();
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
            Rewarded = minutes > 0 && Counts(item) && !Rewarded.Contains(item.Date) ? [.. Rewarded, item.Date] : Rewarded
        };
    }

    public CalendarData WithGoal(Goal node) => this with
    {
        Goals = Goals.Any(x => x.Id == node.Id)
            ? Goals.Select(x => x.Id == node.Id ? node : x).ToArray() : [.. Goals, node]
    };

    public string? Validate()
    {
        if (Version is not (2 or 3) || Items == null || Records == null || Goals == null || Rewarded == null ||
            Terms == null || ColumnMaps == null || ColumnMaps.Values.Any(m => m == null))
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
        var termIds = new HashSet<Guid>();
        foreach (var term in Terms)
        {
            if (term == null || !termIds.Add(term.Id) || term.GoalId is Guid g && !parents.ContainsKey(g))
                return "学期数据无效。";
            if (term.Validate() is string problem) return problem;
            if (term.CourseGoals == null || term.CourseGoals.Any(pair => string.IsNullOrWhiteSpace(pair.Key) ||
                pair.Key != Term.CourseKey(pair.Key) || pair.Value is Guid id && !parents.ContainsKey(id)))
                return "课程名称或整门课的目标无效。";
        }
        if (SelectedTerm is Guid selected && !termIds.Contains(selected)) return "找不到选择的学期。";
        var byId = new Dictionary<Guid, Schedule>();
        foreach (var item in Items)
        {
            if (item == null || item.Id == Guid.Empty || !byId.TryAdd(item.Id, item))
                return "日程编号无效或重复。";
            if (item.Validate([]) is string error) return error;
            if (item.Course is Lesson c && (!termIds.Contains(c.TermId) || item.SeriesId != null || c.BatchId == Guid.Empty ||
                c.Room == null || c.Note == null || c.Code == null || c.Teacher == null || c.ClassName == null ||
                c.Source == null || c.Color == null || !Appearance.ValidColor(c.Color) || !TermFor(item)!.Contains(item.Date)))
                return "课程资料无效或上课日期不在学期内，请检查学期范围。";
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
        var rules = new List<Schedule>();
        var singles = new Dictionary<DateOnly, List<Schedule>>();
        foreach (var item in Items.OrderByDescending(s => s.Weekdays != 0))
        {
            if (!singles.TryGetValue(item.Date, out var today)) singles[item.Date] = today = [];
            foreach (var other in rules.Concat(today))
                if (item.Collision(other) is DateOnly day)
                {
                    conflicts.Add($"{day:yyyy-MM-dd}「{other.Title}」{other.TimeRange} 与「{item.Title}」{item.TimeRange} 重叠。");
                    if (conflicts.Count == 5) return string.Join("\n", conflicts) + "\n请先解决以上冲突。";
                }
            if (item.Weekdays != 0) rules.Add(item);
            else today.Add(item);
        }
        return conflicts.Count > 0 ? string.Join("\n", conflicts) : null;
    }
}
