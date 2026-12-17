using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace CalendarCR;

public partial class EditorWindow : Window
{
    private readonly CalendarStore store;
    private readonly Schedule? original;
    private bool recording;
    private bool InSeries => original?.SeriesId != null;
    private bool Future => InSeries && Repeat.IsChecked == true;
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
            Title = "编辑日程";
            var entry = store.Data.RecordFor(original);
            ActualInput.Text = (entry?.Minutes ?? original.Duration).ToString();
            NoteInput.Text = entry?.Note ?? "";
            RecordTitle.Text = $"{original.Title}　{date:yyyy-MM-dd}   {original.TimeRange}\n{store.Data.PathOf(original.GoalId)}";
            if (entry != null) RecordTab.Content = "修改完成记录";
        }
        TitleInput.Text = original?.Title ?? "";
        DateInput.Text = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        TimeInput.Text = Schedule.Clock(start);
        int suggested = Math.Clamp(Math.Min(suggestedEnd, 1439) - start, 1, DayRange.SlotMinutes);
        MinutesInput.Text = (original?.Duration ?? suggested).ToString();
        GoalChoice.Fill(GoalInput, store.Data, original?.GoalId);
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
        Loaded += (_, _) => (recording ? ActualInput : TitleInput).Focus();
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
        Feedback.Text = "";
        Plan.Visibility = record ? Visibility.Collapsed : Visibility.Visible;
        Actual.Visibility = record ? Visibility.Visible : Visibility.Collapsed;
        PlanTab.Style = (Style)FindResource(record ? typeof(Button) : "Primary");
        RecordTab.Style = (Style)FindResource(record ? "Primary" : typeof(Button));
        UpdateScope();
    }

    private void RepeatChanged(object sender, RoutedEventArgs e) => UpdateScope();

    private void UpdateScope()
    {
        var done = original != null && store.Data.RecordFor(original) != null;
        Delete.Visibility = original == null || recording && !done ? Visibility.Collapsed : Visibility.Visible;
        Delete.Content = recording ? "撤销完成" : Future ? "从这次起停止" : InSeries ? "删除这次" : "删除";
        Save.Content = recording ? "确认记录" : InSeries || Repeat.IsChecked == true ? "预览更改" : "保存";
        if (InSeries) Repeat.Content = Future ? "修改范围　这次及以后" : "仅这一次　·　打开以修改或停止后续安排";
        Weekdays.Visibility = Repeat.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        DateLabel.Text = Repeat.IsChecked == true ? "生效日期　年-月-日" : "日期　年-月-日";
        DateInput.IsReadOnly = Future;
        if (Future) DateInput.Text = original!.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (!recording) Feedback.Text = done && !Future ? "已记录，请先撤销完成再修改这次计划。" : "";
    }

    internal static int? ParseTime(string text)
    {
        if (!TimeOnly.TryParseExact(text.Trim().Replace('：', ':'), "H:mm", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var time)) return null;
        return time.Hour * 60 + time.Minute;
    }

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
        var item = new Schedule(original?.Id ?? Guid.NewGuid(), TitleInput.Text.Trim(), date, start, duration)
            { Weekdays = days, GoalId = (GoalInput.SelectedItem as GoalChoice)?.Id };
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
        if (ActionDialog.Approve(this, proposal, Future ? "停止重复安排" : "删除日程",
                Future ? "确认停止" : "确认删除", true)) Finish(proposal.Next, null);
    }
}
