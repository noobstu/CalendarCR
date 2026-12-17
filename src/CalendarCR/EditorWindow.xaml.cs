using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;

namespace CalendarCR;

public partial class EditorWindow : Window
{
    private readonly CalendarStore store;
    private readonly Schedule? original;
    private readonly bool completed;
    private bool recording;
    private bool InSeries => original?.SeriesId != null;
    private bool Future => InSeries && Repeat.IsChecked == true;
    private bool DetailsOnly => completed && !Future;
    public Schedule? Saved { get; private set; }

    public EditorWindow(CalendarStore store, DateOnly date, int start, Schedule? original, int suggestedEnd, bool record = false)
    {
        InitializeComponent();
        Transitions.OnOpen(this);
        MaxHeight = Math.Max(360, SystemParameters.WorkArea.Height - 28);
        this.store = store;
        this.original = original;
        if (original == null) Tabs.Visibility = Visibility.Collapsed;
        else
        {
            Title = "个人日程";
            var entry = store.Data.RecordFor(original);
            completed = entry != null;
            ActualInput.Text = (entry?.Minutes ?? original.Duration).ToString();
            NoteInput.Text = entry?.Note ?? "";
            RecordTitle.Text = $"{original.Title}　{date:yyyy-MM-dd}   {original.TimeRange}\n{store.Data.PathOf(original.GoalId)}";
            if (completed) RecordTab.Content = "修改完成记录";
        }
        TitleInput.Text = original?.Title ?? "";
        DateInput.Text = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        TimeInput.Text = Schedule.Clock(start);
        int suggested = Math.Clamp(Math.Min(suggestedEnd, 1439) - start, 1, DayRange.SlotMinutes);
        MinutesInput.Text = (original?.Duration ?? suggested).ToString();
        GoalChoice.Fill(GoalInput, store.Data, original?.GoalId);
        if (original?.Course is Lesson course) ShowLesson(original, course);
        InitializeColors();
        int mask = InSeries ? store.Items.FirstOrDefault(r => r.SeriesId == original!.SeriesId &&
            r.Weekdays != 0 && r.Date <= date && !(r.StopBefore <= date))?.Weekdays ?? Schedule.DayBit(date)
            : Schedule.DayBit(date);
        for (int i = 0; i < 7; i++)
            Weekdays.Children.Add(new ToggleButton { Content = "一二三四五六日"[i].ToString(),
                Style = (Style)FindResource("DayToggle"), IsChecked = (mask & (1 << i)) != 0 });
        if (!InSeries)
            DateInput.TextChanged += (_, _) =>
            {
                if (Repeat.IsChecked == true || !DateOnly.TryParseExact(DateInput.Text.Trim(), "yyyy-M-d",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) return;
                for (int i = 0; i < 7; i++)
                    ((ToggleButton)Weekdays.Children[i]).IsChecked = Schedule.DayBit(day) == 1 << i;
            };
        SetTab(record && original != null);
        Loaded += (_, _) =>
        {
            var firstField = DetailsOnly ? original?.Course == null ? ColorInput : TeacherInput : TitleInput;
            (recording ? ActualInput : firstField).Focus();
        };
    }

    private void ShowLesson(Schedule item, Lesson lesson)
    {
        Title = "本次课程";
        TitleLabel.Text = "课程名称";
        AutomationProperties.SetName(TitleInput, TitleLabel.Text);
        PlanTab.Content = "课程安排";
        IconTile.SetResourceReference(Border.BackgroundProperty, "GoldWash");
        CalendarIcon.Visibility = Repeat.Visibility = Visibility.Collapsed;
        CourseIcon.Visibility = LessonFields.Visibility = Visibility.Visible;
        TeacherInput.Text = lesson.Teacher;
        RoomInput.Text = lesson.Room;
        ColorHint.Text = "#RRGGBB";
        DefaultColor.Content = "还原";
        DefaultColor.ToolTip = "还原打开本次课程时的颜色";
        if (lesson.Details.Length > 0) RecordTitle.Text += "\n" + lesson.Details;
        var term = store.Data.TermFor(item)!;
        GoalLabel.Text = term.Track ? "本节目标" : "本节目标（本学期未开启投入统计）";
        if (!term.Track) RecordTitle.Text += "\n本学期已关闭课程投入统计。";
        void UpdateWeek()
        {
            TermInfo.Text = DateOnly.TryParseExact(DateInput.Text.Trim(), "yyyy-M-d",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) && term.Contains(day)
                ? $"{term.Name}  ·  第 {term.Week(day)} 周" : term.Name;
        }
        UpdateWeek();
        DateInput.TextChanged += (_, _) => UpdateWeek();

        // 第一项跟随整门课，第二项显式设为未归类。即使两者当前指向相同目标，也要区分。
        var goals = GoalInput.Items.Cast<GoalChoice>().ToArray();
        void RefreshInheritance(int index)
        {
            var goal = store.Data.InheritedGoal(item with { Title = TitleInput.Text.Trim() });
            GoalInput.ItemsSource = goals.Prepend(new GoalChoice(goal, $"跟随整门课  ·  {store.Data.PathOf(goal)}")).ToArray();
            GoalInput.SelectedIndex = index;
        }
        RefreshInheritance(store.Data.HasLessonOverride(item) ? GoalInput.SelectedIndex + 1 : 0);
        TitleInput.TextChanged += (_, _) => RefreshInheritance(GoalInput.SelectedIndex);
    }

    private void InitializeColors()
    {
        foreach (string hex in Lesson.Palette)
        {
            var choice = new Button
            {
                Width = 28, Height = 28, Padding = new Thickness(0),
                Background = Brushes.Transparent, Tag = hex, ToolTip = hex,
                Content = new Ellipse { Width = 19, Height = 19, Fill = new SolidColorBrush(ThemePalette.Parse(hex)) }
            };
            AutomationProperties.SetName(choice, "选择颜色 " + hex);
            choice.Click += (_, _) => ColorInput.Text = hex;
            ColorsPanel.Children.Add(choice);
        }
        ColorInput.Text = original?.Course?.Color ?? original?.BlockColor ?? "";
        ColorInput.TextChanged += (_, _) => PreviewColor();
        ColorInput.IsKeyboardFocusedChanged += (_, _) => PreviewColor();
        PreviewColor();
    }

    private void PreviewColor()
    {
        string hex = ColorInput.Text.Trim().ToUpperInvariant();
        foreach (Button choice in ColorsPanel.Children)
            choice.SetResourceReference(BorderBrushProperty, Equals(choice.Tag, hex) ? "Ink" : "Surface");
        if (Appearance.ValidColor(hex)) ColorPreview.Fill = new SolidColorBrush(ThemePalette.Parse(hex));
        else ColorPreview.SetResourceReference(Shape.FillProperty,
            hex.Length == 0 && original?.Course == null ? "EventEdge" : "Danger");
        ColorHint.Visibility = hex.Length == 0 && !ColorInput.IsKeyboardFocused ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ResetColor(object sender, RoutedEventArgs e)
    {
        ColorInput.Text = original?.Course?.Color ?? "";
    }

    private void SwitchTab(object sender, RoutedEventArgs e)
    {
        bool record = sender == RecordTab;
        if (record == recording) return;
        SetTab(record);
        Transitions.Enter(record ? Actual : Plan, record ? 12 : -12);
    }

    private void SetTab(bool record)
    {
        recording = record;
        Plan.Visibility = record ? Visibility.Collapsed : Visibility.Visible;
        Actual.Visibility = record ? Visibility.Visible : Visibility.Collapsed;
        PlanTab.Style = (Style)FindResource(record ? "Tab" : "SelectedTab");
        RecordTab.Style = (Style)FindResource(record ? "SelectedTab" : "Tab");
        UpdateScope();
    }

    private void RepeatChanged(object sender, RoutedEventArgs e)
    {
        Transitions.SlideSwitch(Repeat);
        UpdateScope();
    }

    private void UpdateScope()
    {
        Delete.Visibility = (recording ? completed : original != null && !DetailsOnly) ? Visibility.Visible : Visibility.Collapsed;
        Delete.Content = recording ? "撤销完成" : Future ? "从这次起停止" : InSeries ? "删除这次" :
            original?.Course != null ? "删除本节" : "删除";
        Save.Content = recording ? "确认记录" : !DetailsOnly && (InSeries || Repeat.IsChecked == true) ? "预览更改" : "保存";
        if (InSeries) Repeat.Content = "同时修改后续安排";
        else if (completed) Repeat.Visibility = Visibility.Collapsed;
        Weekdays.Visibility = Repeat.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        DateLabel.Text = Repeat.IsChecked == true ? "生效日期" : "日期";
        LockedNotice.Visibility = DetailsOnly ? Visibility.Visible : Visibility.Collapsed;
        GoalInput.IsEnabled = !DetailsOnly || original?.Course != null;
        GoalInput.Opacity = GoalInput.IsEnabled ? 1 : 0.65;
        TitleInput.IsReadOnly = TimeInput.IsReadOnly = MinutesInput.IsReadOnly = DetailsOnly;
        DateInput.IsReadOnly = Future || DetailsOnly;
        if (DateInput.IsReadOnly) DateInput.Text = original!.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (DetailsOnly)
        {
            TitleInput.Text = original!.Title;
            TimeInput.Text = Schedule.Clock(original.StartMinute);
            MinutesInput.Text = original.Duration.ToString();
            if (original.Course == null)
            {
                LockedNotice.Text = "已记录完成。本次仍可改色，撤销记录后可修改其他安排。";
                GoalInput.SelectedItem = GoalInput.Items.Cast<GoalChoice>().First(c => c.Id == original.GoalId);
            }
        }
        Feedback.Text = "";
    }

    internal static int? ParseTime(string text) => Period.ParseTime(text);

    private void SaveItem(object sender, RoutedEventArgs e)
    {
        if (recording)
        {
            if (!int.TryParse(ActualInput.Text, out int actual) || actual < 0)
            {
                Feedback.Text = "实际分钟数应为非负整数。";
                return;
            }
            Finish(store.Data.Record(original!, actual, NoteInput.Text), original);
            return;
        }
        if (!DateOnly.TryParseExact(DateInput.Text.Trim(), "yyyy-M-d", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var date))
        {
            Feedback.Text = "请填写有效日期，例如 2026-12-16。";
            return;
        }
        if (ParseTime(TimeInput.Text) is not int start)
        {
            Feedback.Text = "请用 24 小时制填写开始时间，例如 19:30。";
            return;
        }
        if (!int.TryParse(MinutesInput.Text.Trim(), out int duration))
        {
            Feedback.Text = "持续分钟数必须是正整数。";
            return;
        }
        int days = 0;
        if (Repeat.IsChecked == true)
        {
            for (int i = 0; i < 7; i++)
                if (((ToggleButton)Weekdays.Children[i]).IsChecked == true) days |= 1 << i;
            if (days == 0) { Feedback.Text = "每周重复至少需要选择一天。"; return; }
        }
        string color = ColorInput.Text.Trim().ToUpperInvariant();
        if ((color.Length > 0 || original?.Course != null) && !Appearance.ValidColor(color))
        {
            Feedback.Text = "请点选颜色，或输入 # 和六位十六进制数字，例如 #6794FA。";
            ColorInput.Focus();
            return;
        }
        var item = new Schedule(original?.Id ?? Guid.NewGuid(), TitleInput.Text.Trim(), date, start, duration)
        {
            Weekdays = days,
            GoalId = (GoalInput.SelectedItem as GoalChoice)?.Id,
            BlockColor = original?.Course == null && color.Length > 0 ? color : null,
            Course = original?.Course is Lesson course ? course with
            {
                Teacher = TeacherInput.Text.Trim(), Room = RoomInput.Text.Trim(),
                Color = color, GoalOverride = GoalInput.SelectedIndex != 0
            } : null
        };
        if (DetailsOnly)
        {
            Finish(store.Data.UpdateDetails(original!, item), item);
            return;
        }
        var proposal = Change.Plan(store.Data, original, item, Future);
        if (InSeries || days != 0)
        {
            if (!ActionDialog.Approve(this, proposal, "确认安排", "保存安排")) return;
        }
        else if (proposal.Error != null) { Feedback.Text = proposal.Error; return; }
        Finish(proposal.Next, item);
    }

    private void Finish(CalendarData next, Schedule? saved)
    {
        if (store.Commit(next) is string error) { Feedback.Text = error; return; }
        Saved = saved;
        DialogResult = true;
    }

    private void DeleteItem(object sender, RoutedEventArgs e)
    {
        if (original == null) return;
        if (recording)
        {
            if (ActionDialog.Ask(this, "撤销完成", $"将移除「{original.Title}」在 {original.Date:yyyy-MM-dd} 的实际分钟数和笔记，保留日程。", "撤销完成", true))
                Finish(store.Data.Record(original, null), original);
            return;
        }
        var proposal = Change.Plan(store.Data, original, null, Future);
        if (ActionDialog.Approve(this, proposal, Future ? "停止重复安排" : original.Course != null ? "删除本节课程" : "删除日程",
                Future ? "确认停止" : "确认删除", true)) Finish(proposal.Next, null);
    }
}
