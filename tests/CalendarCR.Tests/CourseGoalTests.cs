using CalendarCR;

internal static class CourseGoalTests
{
    public static void Run(string root, Action<bool, string> check)
    {
        var school = new Goal(Guid.NewGuid(), "学业", null);
        var math = new Goal(Guid.NewGuid(), "数学", school.Id);
        var data = CalendarData.Empty.WithGoal(school).WithGoal(math);
        var autumn = new Term(Guid.NewGuid(), "秋季", new DateOnly(2026, 9, 14), 16, Period.Example())
        { GoalId = school.Id, Track = true };
        var spring = autumn with { Id = Guid.NewGuid(), Name = "春季", Monday = autumn.Monday.AddDays(21 * 7) };
        var row = new CourseRow("高数", "周一", "1-2", "08:00-09:40", "", "东楼", "甲", "", "", "", "测试");
        var lab = row with { Day = "周三", Time = "14:00-15:40", Teacher = "乙", Room = "西楼" };
        var other = row with { Title = "物理", Day = "周五" };
        data = ImportPlan.Preview(data, autumn, [row, lab, other], "课表").Apply(data, autumn, false);
        data = ImportPlan.Preview(data, spring, [row], "课表").Apply(data, spring, false);
        Term Current() => data.Terms.Single(t => t.Id == autumn.Id);
        Schedule At(int week, int day) => data.On(autumn.Day(week, day)).Single(s => s.Course != null);
        check(data.CoursesFor(autumn).Select(g => g.Length).Order().SequenceEqual([2, 4]) &&
            data.CoursesFor(spring).Single().Length == 2, "同名课跨时段、星期和教师合并，区分学期");
        check(data.Items.All(s => s.GoalId == school.Id && !data.HasLessonOverride(s)), "新课自动采用学期默认目标");

        data = data.Record(At(1, 1), 60, "极限").Record(At(1, 3), 80).Record(At(2, 1), 75);
        data = data.WithCourseGoal(Current(), row.Title, math.Id, false);
        check(data.Stats(math.Id) == new Totals(215, 3) && At(1, 5).GoalId == school.Id &&
            data.On(spring.Monday).Single().GoalId == school.Id, "整门目标覆盖全部同名课次，保留其他课和学期");
        check(data.Stats(math.Id, autumn.Monday) == new Totals(140, 2) &&
            data.Stats(school.Id, autumn.Monday, true) == new Totals(60, 1) &&
            data.Stats(math.Id, autumn.Day(1, 3), true) == new Totals(80, 1) &&
            data.Stats(null, autumn.Day(1, 2), true) == new Totals(0, 0), "当天回顾独立筛选分钟和天数，含子目标");
        var term = Current();
        var overrideBatch = ImportPlan.Preview(data, term, [row with { Weeks = "4" }], "指定未归类", overrideGoal: true);
        var withBatch = overrideBatch.Apply(data, term, false).WithCourseGoal(term, row.Title, school.Id, false);
        var fourth = withBatch.On(term.Day(4, 1)).Single();
        check(withBatch.HasLessonOverride(fourth) && fourth.GoalId == null && withBatch.Stats(school.Id).Minutes == 215,
            "批次指定未归类不会修改整门课设置，之后仍作为例外保留");
        var extra = ImportPlan.Preview(data, term, [row with { Weeks = "3", Title = " 高数 " }], "补课");
        data = extra.Apply(data, term, false);
        check(data.CoursesFor(term).Length == 2 && At(3, 1).GoalId == math.Id && !data.HasLessonOverride(At(3, 1)),
            "追加同名课忽略首尾空格并继承整门目标");
        var renamed = Change.Plan(data, At(3, 1), At(3, 1) with { Title = other.Title });
        check(renamed.Error == null && renamed.Next.On(autumn.Day(3, 1)).Single().GoalId == school.Id,
            "课次改名后重新按新课名继承目标");

        var done = At(1, 1);
        data = data.UpdateDetails(done, done with
        {
            Course = done.Course! with { Teacher = "丙", Room = "南楼", Color = "#223344", GoalOverride = true }
        });
        var single = At(2, 3);
        data = Change.Plan(data, single, single with { GoalId = null, Course = single.Course! with { GoalOverride = true } }).Next;
        data = data.WithCourseGoal(Current(), row.Title, null, true);
        check(At(1, 1).GoalId == math.Id && At(2, 3).GoalId == null && At(2, 1).GoalId == school.Id &&
            data.InheritedGoal(At(1, 1)) == school.Id, "显式同值和未归类均为单节例外，整门恢复跟随时保留");
        data = data.WithCourseGoal(Current(), row.Title, null, false);
        data = data.WithTerm(Current() with { GoalId = math.Id });
        check(At(1, 3).GoalId == null && At(1, 5).GoalId == math.Id && At(1, 1).GoalId == math.Id,
            "修改学期默认目标保留整门未归类及单节例外");
        var reset = data.WithCourseGoal(Current(), row.Title, school.Id, false, true);
        check(reset.CoursesFor(Current()).Single(g => g.Length == 5)
            .All(s => !reset.HasLessonOverride(s) && s.GoalId == school.Id), "可明确重置该门课全部单节例外");
        check(data.WithCourseGoal(Current(), "未知课程", Guid.NewGuid(), false).Validate() != null,
            "即使课程暂时没有课次，其目标也必须存在");
        var legacyId = At(1, 5).Id;
        var legacy = data with { Items = data.Items.Select(s => s.Id == legacyId ? s with { GoalId = school.Id } : s).ToArray() };
        check(legacy.WithTerm(Current() with { GoalId = null }).On(autumn.Day(1, 5)).Single().GoalId == school.Id,
            "旧版单节目标与原默认值不同，修改学期时保留");

        var repeat = new Schedule(Guid.NewGuid(), "阅读", autumn.Monday, 1200, 30)
        { SeriesId = Guid.NewGuid(), Weekdays = 1 };
        var planned = Change.Plan(CalendarData.Empty, null, repeat).Next;
        var tint = Change.Plan(planned, repeat, repeat with { Weekdays = 0, BlockColor = "#EE4455" });
        check(tint.Error == null && tint.Next.On(autumn.Monday).Single().BlockColor == "#EE4455" &&
            tint.Next.On(autumn.Monday.AddDays(7)).Single().BlockColor == null, "未完成的重复安排支持单独改色");
        var series = Change.Plan(planned, repeat, repeat with { BlockColor = "#003344" }, true);
        check(series.Error == null && series.Next.On(autumn.Monday.AddDays(14)).Single().BlockColor == "#003344",
            "修改后续安排时继承新颜色");
        data = (data with { Items = [.. data.Items, repeat] }).Record(repeat, 15, "第一章");
        var occurrence = repeat with { Date = autumn.Day(2, 1) };
        data = data.Record(occurrence, 25, "第二章").UpdateDetails(occurrence, occurrence with { BlockColor = "#887766" });
        var store = new CalendarStore(Path.Combine(root, "course-goals"));
        store.Load();
        check(store.Commit(data) == null, "课程目标与已记录的单次颜色可保存");
        store.Load();
        data = store.Data;
        check(Current().GoalFor(row.Title) == null && data.HasLessonOverride(At(2, 3)) &&
            At(1, 1).Course is { Teacher: "丙", Room: "南楼", Color: "#223344", GoalOverride: true } &&
            data.RecordFor(At(1, 1))?.Note == "极限" && At(2, 1).Course!.Teacher == "甲", "重开保留课程设置、单节资料和原始笔记");
        var exception = data.On(occurrence.Date).Single(s => s.SeriesId == repeat.SeriesId);
        check(exception.Id != repeat.Id && exception.BlockColor == "#887766" && data.RecordFor(exception)?.Note == "第二章" &&
            data.RecordFor(repeat)?.Note == "第一章" && data.On(autumn.Day(3, 1)).Single(s => s.Id == repeat.Id).BlockColor == null,
            "已完成的重复日程仅单次改色，笔记仍关联正确日期");
        check((data with { Items = [.. data.Items, new Schedule(Guid.NewGuid(), "无效", autumn.Monday, 0, 15)
            { BlockColor = "#123" }] }).Validate() != null, "拒绝无效的个人日程色");
    }
}
