using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace CalendarCR;

// 使用与日程编辑器相同的主题和确认窗口。表单只返回草稿，调用者负责提交。
internal static class SchoolForms
{
    public static TextBlock Label(string text, bool muted = false)
    {
        var element = new TextBlock
        {
            Text = text,
            TextWrapping = TextWrapping.Wrap,
            FontSize = muted ? 12 : 13,
            Margin = new Thickness(0, 3, 0, 5),
            LineHeight = 19
        };
        element.SetResourceReference(TextBlock.ForegroundProperty, muted ? "Muted" : "Ink");
        return element;
    }

    public static TextBox Input(Panel parent, string title, string value)
    {
        parent.Children.Add(Label(title));
        var box = new TextBox { Text = value, Margin = new Thickness(0, 0, 0, 9) };
        System.Windows.Automation.AutomationProperties.SetName(box, title);
        parent.Children.Add(box);
        return box;
    }

    public static ComboBox Choice(Panel parent, string title, IEnumerable<object> choices, int selected)
    {
        parent.Children.Add(Label(title));
        var combo = new ComboBox { ItemsSource = choices.ToArray(), SelectedIndex = selected, Margin = new Thickness(0, 0, 0, 9) };
        System.Windows.Automation.AutomationProperties.SetName(combo, title);
        parent.Children.Add(combo);
        return combo;
    }

    private static StackPanel[] Split(Panel parent, int count)
    {
        var grid = new UniformGrid { Columns = count, Margin = new Thickness(-4, 0, -4, 0) };
        parent.Children.Add(grid);
        var columns = Enumerable.Range(0, count).Select(i => new StackPanel { Margin = new Thickness(4, 0, 4, 0) }).ToArray();
        foreach (var c in columns) grid.Children.Add(c);
        return columns;
    }

    public static Term? Configure(Window owner, CalendarData data, Term? original, DateOnly? suggested = null, int weeks = 18)
    {
        var current = original ?? new Term(Guid.NewGuid(), "新学期", suggested ?? Schedule.Monday(DateOnly.FromDateTime(DateTime.Now)),
            weeks, Period.Example());
        var fields = new StackPanel { Margin = new Thickness(0, 0, 7, 0) };
        var name = Input(fields, "学期名称", current.Name);
        var dates = Split(fields, 2);
        var start = Input(dates[0], "第 1 周的星期一", original == null && suggested == null ? "" : current.Monday.ToString("yyyy-MM-dd"));
        var count = Input(dates[1], "教学周数", current.Weeks.ToString());
        bool locked = original != null && data.Items.Any(x => x.Course?.TermId == current.Id);
        start.IsReadOnly = locked;
        if (locked) fields.Children.Add(Label("已有课程，第一周日期已锁定。更改作息只用于之后新增的课。", true));
        var templates = Choice(fields, "学校作息　·　可复用其他学期的设置", new object[] { "示例作息（请核对）" }.Concat(data.Terms),
            original == null ? 0 : Array.IndexOf(data.Terms, original) + 1);
        var times = Input(fields, "每行一节，从第 1 节开始，使用 24 小时制", string.Join("\n", current.Periods.AsEnumerable()));
        times.Height = 104;
        times.AcceptsReturn = true;
        times.VerticalContentAlignment = VerticalAlignment.Top;
        times.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        templates.SelectionChanged += (_, _) => times.Text = string.Join("\n", ((templates.SelectedItem as Term)?.Periods ?? Period.Example()).AsEnumerable());
        var opts = Split(fields, 2);
        var lead = Input(opts[0], "提前几分钟提醒（-1 关闭）", current.Lead.ToString());
        var goal = Choice(opts[1], "学期默认目标", [], 0);
        GoalChoice.Fill(goal, data, current.GoalId);
        fields.Children.Add(Label("修改默认目标会同步更新未单独指定目标的课次，含已记录的课次。", true));
        var pending = new CheckBox { Content = "下课后列入待记录", IsChecked = current.Pending };
        var track = new CheckBox { Content = "将实际记录计入投入统计与小苗成长", IsChecked = current.Track };
        fields.Children.Add(pending);
        fields.Children.Add(track);
        fields.Children.Add(Label("提前量为 0 时上课时提醒。课程提醒也受「设置 → 常规」的总开关控制。", true));
        var dialog = new ActionDialog(original == null ? "添加学期" : "学期设置",
            suggested == null && original == null ? "请填写校历第一周的周一，如 2026-09-14。请核对学校作息。" :
            "核对校历与作息后继续。每次连堂从首节开始到末节结束。", "确认", fields: fields)
        { Owner = owner, Width = 550 };
        Term? result = null;
        dialog.ValidateForm = () =>
        {
            if (!DateOnly.TryParseExact(start.Text.Trim(), "yyyy-M-d", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ||
                !int.TryParse(count.Text, out var n) || !int.TryParse(lead.Text, out var early))
                return "请检查第一周日期、教学周数和提醒分钟数。";
            try
            {
                result = current with
                {
                    Name = name.Text.Trim(),
                    Monday = date,
                    Weeks = n,
                    Lead = early,
                    Periods = times.Text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(Period.Parse).ToArray(),
                    GoalId = (goal.SelectedItem as GoalChoice)?.Id,
                    Track = track.IsChecked == true,
                    Pending = pending.IsChecked == true
                };
                return data.WithTerm(result).Validate();
            }
            catch (FormatException ex) { return ex.Message; }
        };
        return dialog.ShowDialog() == true ? result : null;
    }

    public static CourseRow? Edit(Window owner, Term term, CourseRow? old, string title = "手动添加课程")
    {
        var fields = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
        var top = Split(fields, 2);
        var name = Input(top[0], "课程名称", old?.Title ?? "");
        var room = Input(top[1], "教室 / 地点", old?.Room ?? "");
        var dates = Split(fields, 3);
        int weekday = 1;
        if (old != null) try { weekday = TeachingWeeks.DayNumber(old.Day); } catch (FormatException) { weekday = 0; }
        var day = Choice(dates[0], "星期", "一二三四五六日".Select(x => "周" + x), weekday - 1);
        var time = Input(dates[1], "时间　08:00-09:40", old?.Time ?? "");
        var slots = Input(dates[2], "或节次　1-2", old?.Slots ?? "");
        fields.Children.Add(Label("指定钟点时优先使用钟点。按节次排课请清空时间。", true));
        var actions = new DockPanel { Margin = new Thickness(0, 5, 0, 6) };
        fields.Children.Add(actions);
        var caption = Label("上课周次");
        actions.Children.Add(caption);
        var toolbar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        actions.Children.Add(toolbar);
        var grid = new UniformGrid { Columns = 8 };
        fields.Children.Add(grid);
        int[] initial = Enumerable.Range(1, term.Weeks).ToArray();
        if (old != null) try { initial = TeachingWeeks.Parse(old.Weeks, term.Weeks); } catch (FormatException) { initial = []; }
        var buttons = Enumerable.Range(1, term.Weeks).Select(i => new ToggleButton
        {
            Content = $"{i:00}",
            IsChecked = initial.Contains(i),
            Style = (Style)owner.FindResource("DayToggle"),
            Margin = new Thickness(2),
            Height = 30
        }).ToArray();
        int[] Selected() => Enumerable.Range(1, buttons.Length).Where(i => buttons[i - 1].IsChecked == true).ToArray();
        void Count() => caption.Text = $"上课周次　已选 {Selected().Length} 周";
        foreach (var b in buttons) { grid.Children.Add(b); b.Click += (_, _) => Count(); }
        foreach (string pick in new[] { "全部", "单周", "双周", "清空" })
        {
            var btn = new Button { Content = pick, Style = (Style)owner.FindResource("Quiet"), Height = 26 };
            btn.Click += (_, _) =>
            {
                for (int i = 0; i < buttons.Length; i++)
                    buttons[i].IsChecked = pick == "全部" || pick == "单周" && i % 2 == 0 || pick == "双周" && i % 2 == 1;
                Count();
            };
            toolbar.Children.Add(btn);
        }
        Count();
        if (old != null) fields.Children.Add(Label("原始周次　" + old.Weeks, true));
        var extra = Split(fields, 3);
        var teacher = Input(extra[0], "教师", old?.Teacher ?? "");
        var code = Input(extra[1], "课程代码", old?.Code ?? "");
        var group = Input(extra[2], "教学班", old?.ClassName ?? "");
        var note = Input(fields, "备注", old?.Note ?? "");
        var color = Input(fields, "课程色　可选色块或填写 #RRGGBB，留空自动分配", old?.Color ?? "");
        var palette = new UniformGrid { Columns = Lesson.Palette.Length };
        fields.Children.Add(palette);
        foreach (var hex in Lesson.Palette)
        {
            var swatch = new Button
            {
                Background = new SolidColorBrush(ThemePalette.Parse(hex)),
                Height = 21,
                Margin = new Thickness(3, 0, 3, 2),
                ToolTip = hex
            };
            swatch.Click += (_, _) => color.Text = hex;
            palette.Children.Add(swatch);
        }
        var dialog = new ActionDialog(title, term.Name + "　·　第一周 " + term.Monday.ToString("yyyy-MM-dd"),
            "确定", fields: fields)
        { Owner = owner, Width = 575 };
        CourseRow? result = null;
        dialog.ValidateForm = () =>
        {
            result = new CourseRow(name.Text.Trim(), day.SelectedItem as string ?? "", TeachingWeeks.Format(Selected()), time.Text.Trim(), slots.Text.Trim(),
                room.Text.Trim(), teacher.Text.Trim(), code.Text.Trim(), group.Text.Trim(), note.Text.Trim(), old?.Origin ?? "手动")
            { Color = color.Text.Trim() };
            return ImportPlan.Preview(CalendarData.Empty, term, [result], "预览").Errors.FirstOrDefault();
        };
        return dialog.ShowDialog() == true ? result : null;
    }
}
