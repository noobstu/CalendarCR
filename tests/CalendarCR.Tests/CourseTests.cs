using CalendarCR;

internal static class CourseTests
{
    public static void Run(string root, Action<bool, string> check)
    {
        var term = new Term(Guid.NewGuid(), "秋季", new DateOnly(2026, 9, 14), 18, Period.Example());
        var data = CalendarData.Empty;
        check(term.Validate() == null && term.Week(term.Day(18, 7)) == 18 && term.Day(18, 7).Year == 2027 &&
            !term.Contains(term.Monday.AddDays(-1)), "教学周跨年且按周一开始");
        check((term with { Monday = term.Monday.AddDays(1) }).Validate() != null &&
            (term with { Periods = [new(480, 530), new(500, 550)] }).Validate() != null, "拒绝非周一开学和重叠作息");
        check(TeachingWeeks.Parse("5-7周(单),10-12周,14-16周", 16).SequenceEqual([5, 7, 10, 11, 12, 14, 15, 16]),
            "单周限定只作用于所属区间");
        check(TeachingWeeks.Parse("3-18[单周]", 18).Length == 8 &&
            TeachingWeeks.Parse("1-16周（双）", 16).SequenceEqual([2, 4, 6, 8, 10, 12, 14, 16]), "中文括号、单双周兼容");
        check(TeachingWeeks.Format(TeachingWeeks.Parse("第6周、10周，14～15周,15", 16)) == "6,10,14-15",
            "离散周去重并压缩范围");
        check(TeachingWeeks.ResolvePeriod("01~02节", term) == new Period(480, 580), "根据作息计入连堂课间");
        bool Invalid(string weeks)
        {
            try { TeachingWeeks.Parse(weeks, 18); return false; }
            catch (FormatException) { return true; }
        }
        check(new[] { "", "19", "0-3周", "1-2周除外", "9-6周", "1,2," }.All(Invalid), "不猜测缺失、越界和含糊周次");
        var text = CourseAssistant.Header + "\r\n\"数理,基础\",周三,\"6,10,14-15\",16:00,17:40,9-10,东楼,甲,M101,01,\"第一行\n第二行\"";
        var csv = Path.Combine(root, "中文课表.csv");
        File.WriteAllText(csv, text, new System.Text.UTF8Encoding(true));
        var sheet = CourseFiles.Read(csv).Single();
        var lines = CourseFiles.Extract(sheet, CourseFiles.Match(sheet.Labels), []);
        var row = lines.Single();
        check(row.Title == "数理,基础" && row.Note.Contains("第二行") && row.Code == "M101", "CSV 支持 BOM、带逗号字段与多行备注");
        File.WriteAllText(csv, text, System.Text.Encoding.GetEncoding(936));
        check(CourseFiles.Read(csv).Single().Cells[1][0] == row.Title, "中文 GBK 文件读取");
        check(CourseAssistant.Prompt().Contains(CourseAssistant.Header), "内嵌 AI 提示词与 CSV 表头一致");
        var excel = Path.Combine(root, "模板.xlsx");
        using (var content = typeof(CourseAssistant).Assembly.GetManifestResourceStream("CourseTemplate.xlsx")!)
        using (var output = File.Create(excel)) content.CopyTo(output);
        var template = CourseFiles.Read(excel).Single();
        check(template.Header == 3 && string.Join(",", template.Labels) == CourseAssistant.Header &&
            CourseFiles.Extract(template, CourseFiles.Match(template.Labels), []).Count == 0, "内嵌 Excel 模板正确识别第 4 行表头，不导入示例");
        var raw = CourseFiles.Delimited("科目\t周几\t教学周\t节次\n高数\t星期天\t每周\t3-4");
        check(CourseFiles.Extract(raw, CourseFiles.Match(raw.Labels), []).Single().Title == "高数", "粘贴制表符和别名映射");
        var matrix = CourseSheet.Detect("表", [["节次", "星期一", "星期二", "星期三"], ["01~02节", "示例\n讲师\n3-18[单周]\n东楼", "", ""], ["中午休", "", "", ""], ["", "备注：待定", "", ""]]);
        var notes = new List<string>();
        var ma = CourseFiles.Extract(matrix, [], notes);
        check(ma.Count == 1 && ma[0].Teacher == "讲师" && ma[0].Room == "东楼" && notes.Count == 1, "矩阵读取、休息行跳过、备注单独核对");
        var merged = CourseSheet.Detect("表", [["节次", "周一", "周二", "周三"], ["1", "实验\n老师\n1-8周", "", ""], ["2", "", "", ""]])
            with
        { Spans = new() { [(1, 1)] = 2 } };
        check(CourseFiles.Extract(merged, [], []).Single().Slots == "1-2", "合并单元格覆盖首尾两节");
        var plan = ImportPlan.Preview(data, term, [row, row with { Teacher = "乙", Weeks = "6周" }], "CSV");
        check(plan.Merged == 1 && plan.Items.Length == 4 && plan.Items[0].Course!.Teacher == "甲、乙" &&
              plan.Items[1].Course!.Teacher == "甲" && plan.Items[^1].Date == new DateOnly(2026, 12, 23),
              "教师按实际课次合并，不串到其他周");
        var withCourses = plan.Apply(data, term, false);
        check(data.Items.Length == 0 && withCourses.Validate() == null && withCourses.Version == 3, "预览只生成草案，确认后升级");
        var again = ImportPlan.Preview(withCourses, term, [row, row with { Teacher = "乙", Weeks = "6周" }], "重复");
        check(again.Duplicates == 4 && again.Items.Length == 0, "同一课表重复导入不会重复写入");
        var conflict = ImportPlan.Preview(withCourses, term, [row with { Title = "另一个课", Weeks = "6,7" }], "冲突");
        check(conflict.Conflicts.Length == 1 && conflict.Items.Length == 1 && conflict.Apply(withCourses, term, true).Items.Length == 5,
            "只在重叠周次提示冲突，显式跳过后保留其他周");
        bool protectedPlan = false;
        try { conflict.Apply(withCourses, term, false); }
        catch (InvalidOperationException) { protectedPlan = true; }
        check(protectedPlan && withCourses.Items.Length == 4, "冲突未经确认不可提交");
        var personal = new Schedule(Guid.NewGuid(), "个人", term.Day(1, 3), 960, 15) { Weekdays = 4, SeriesId = Guid.NewGuid() };
        var personalData = data with { Items = [personal] };
        check(ImportPlan.Preview(personalData, term, [row], "新课").Conflicts.Length == 4, "对个人重复计划逐日检查");
        check(ImportPlan.Preview(withCourses, term, [row with { Time = "17:40-18:00" }], "新课").Conflicts.Length == 0,
            "首尾相接不冲突");
        check(ImportPlan.Preview(data, term, [row with { Weeks = "待定" }], "新课").Errors.Length == 1,
            "有疑问的行标错，保留供修正");
        var item = plan.Items[0];
        var logged = withCourses.Record(item, 75, "课堂笔记");
        check(!withCourses.NeedsRecord(item) && logged.Stats().Minutes == 0 && logged.Rewarded.Length == 0, "课程默认不催记录，不参与统计");
        var stats = logged.WithTerm(term with { Track = true });
        check(stats.Stats() == new Totals(75, 1) && !stats.NeedsRecord(item), "统计与待记录可独立选择");
        var early = new ReminderClock();
        DateTime alarm = item.Date.ToDateTime(new TimeOnly(15, 45));
        check(early.Check(withCourses, alarm).Single().Advance == 15 && !early.Check(withCourses, alarm.AddMinutes(1)).Any() &&
            !early.Check(withCourses, alarm.AddMinutes(15)).Any(), "课程提前十五分钟提醒，不重复弹出");
        check(!new ReminderClock().Check(withCourses.WithTerm(term with { Lead = -1 }), alarm).Any() &&
            !new ReminderClock().Check(withCourses with { Reminders = false }, alarm).Any(), "总开关和学期提醒开关");
        var shifted = ImportPlan.Adjust(withCourses, term, item.Date, item.Date.AddDays(1), false, false);
        check(shifted.Error == null && !shifted.Next.On(item.Date).Any() && shifted.Next.On(item.Date.AddDays(1)).Single().Course == item.Course,
            "移课后保留课程信息");
        check(ImportPlan.Adjust(withCourses, term, item.Date, item.Date.AddDays(1), true, false).Next.Items.Length == 5 &&
              ImportPlan.Adjust(withCourses, term, item.Date, item.Date, false, true).Next.Items.Length == 3, "指定日期补课和停课");
        check(ImportPlan.Remove(logged, plan.Items, "撤销").Error != null &&
            ImportPlan.Remove(withCourses, plan.Items, "撤销").Next.Items.Length == 0, "撤销整批保护已记录的课次");
        var ics = CourseCalendar.Export(withCourses.Items);
        var imported = CourseCalendar.Read(ics, term, notes);
        check(imported.Count == 4 && imported[0].Title == item.Title && imported[0].Teacher == item.Course!.Teacher &&
            ImportPlan.Preview(withCourses, term, imported, "ICS").Duplicates == 4, "ICS 导出回读保留日期、教师与转义字符");
        string repeat = "BEGIN:VCALENDAR\nBEGIN:VEVENT\nSUMMARY:实验\nDTSTART:20260914T080000\nDTEND:20260914T090000\nRRULE:FREQ=WEEKLY;INTERVAL=2;COUNT=4\nEXDATE:20260928T080000\nEND:VEVENT\nEND:VCALENDAR";
        check(CourseCalendar.Read(repeat, term, []).Select(x => x.Weeks).SequenceEqual(["1", "5", "7"]), "ICS 隔周、次数与排除日期");
        var dir = Path.Combine(root, "academic");
        var store = new CalendarStore(dir);
        store.Load();
        store.Commit(data);
        var tracked = stats with { ColumnMaps = new() { ["headers"] = [1, 2, 0] }, ShowCourses = false };
        check(store.Commit(tracked) == null && File.Exists(store.LastBackup), "首次写入学期时自动备份旧日历");
        var reopened = new CalendarStore(dir);
        reopened.Load();
        check(reopened.Data.Stats().Minutes == 75 && !reopened.Data.ShowCourses && reopened.Data.ColumnMaps["headers"][2] == 0 &&
              reopened.Data.Terms[0].Periods.Length == 12 && reopened.Data.Items[0].Course == item.Course, "重启保留课程、作息、表头与统计");
        var backup = Path.Combine(root, "timetable.json");
        store.Export(backup);
        check(CalendarStore.PreviewImport(backup).RecordFor(item)?.Note == "课堂笔记", "JSON 备份保留课表关联及笔记");
        var fileA = Environment.GetEnvironmentVariable("CALENDARCR_SAMPLE_XLSX");
        var fileB = Environment.GetEnvironmentVariable("CALENDARCR_SAMPLE_XLS");
        if (fileA != null && fileB != null)
        {
            foreach (var file in new[] { fileA, fileB })
            {
                var sheets = CourseFiles.Read(file);
                var table = sheets[0];
                var warnings = new List<string>();
                var rows = CourseFiles.Extract(table, CourseFiles.Match(table.Labels), warnings);
                var result = ImportPlan.Preview(data, term, rows, "测试");
                Console.WriteLine($"{rows.Count} 行，{result.Summary}，{result.Errors.Length} 处错误，{warnings.Count} 条备注");
                check(result.Errors.Length == 0 && result.Conflicts.Length == 0, "两种学校课表可按周次展开");
                var isolated = new CalendarStore(Path.Combine(root, file == fileA ? "schoolA" : "schoolB"));
                isolated.Load();
                check(isolated.Items.Count == 0 && isolated.Commit(result.Apply(isolated.Data, term, false)) == null,
                    "真实样本预览无写入，确认后一次提交到临时目录");
                isolated.Load();
                var groups = isolated.Data.CoursesFor(term);
                check(groups.Length == (file == fileA ? 12 : 10) && groups.Sum(g => g.Length) == result.Items.Length,
                    "学校样本按课程名归组，保留所有实际课次");
                var repeated = ImportPlan.Preview(isolated.Data, term, rows, "再次导入");
                check(repeated.Items.Length == 0 && repeated.Duplicates == result.Items.Length,
                    "学校样本重开后再导入全部识别为已有安排");
                if (file == fileA)
                {
                    check(CourseFiles.FirstMonday(sheets) == term.Monday && result.Items.Length == 274 && result.Merged == 60,
                        "优先明细页，合并同课多位教师");
                    check(result.Items.Count(x => x.Title == "形势与政策") == 4, "离散课次只排四次");
                }
                else
                {
                    check(result.Items.Length == 200 && warnings.Count > 0, "矩阵保留 200 个两节时段并提示备注");
                    check(ImportPlan.Preview(data, term, rows, "测试", true).Items.Length == 167, "连续同名课可选合并");
                }
            }
        }
    }
}
