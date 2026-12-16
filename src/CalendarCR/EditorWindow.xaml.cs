using System.Globalization;
using System.Windows;

namespace CalendarCR;

public partial class EditorWindow : Window
{
    private readonly CalendarStore store;
    private readonly Schedule? original;
    public Schedule? Saved { get; private set; }

    public EditorWindow(CalendarStore store, DateOnly date, int start, Schedule? original)
    {
        InitializeComponent();
        this.store = store;
        this.original = original;
        if (original == null) Delete.Visibility = Visibility.Collapsed;
        else Title = "编辑日程";
        TitleInput.Text = original?.Title ?? "";
        DateInput.Text = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        TimeInput.Text = Schedule.Clock(start);
        MinutesInput.Text = (original?.Duration ?? Math.Min(30, 1439 - start)).ToString();
    }

    private void SaveItem(object sender, RoutedEventArgs e)
    {
        if (!DateOnly.TryParseExact(DateInput.Text.Trim(), "yyyy-M-d", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var date))
        {
            Feedback.Text = "请填写有效日期，例如 2026-12-16。";
            return;
        }
        if (!TimeOnly.TryParseExact(TimeInput.Text.Trim().Replace('：', ':'), "H:mm",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        {
            Feedback.Text = "请用 24 小时制填写开始时间，例如 19:30。";
            return;
        }
        if (!int.TryParse(MinutesInput.Text.Trim(), out int duration))
        {
            Feedback.Text = "持续分钟数必须是正整数。";
            return;
        }
        var item = new Schedule(original?.Id ?? Guid.NewGuid(), TitleInput.Text.Trim(),
            date, time.Hour * 60 + time.Minute, duration);
        if (store.Apply(item) is string error)
        {
            Feedback.Text = error;
            return;
        }
        Saved = item;
        DialogResult = true;
    }

    private void DeleteItem(object sender, RoutedEventArgs e)
    {
        if (original == null || MessageBox.Show(this, $"确定删除「{original.Title}」吗？", "删除日程",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;
        if (store.Apply(original, delete: true) is string error)
        {
            Feedback.Text = error;
            return;
        }
        DialogResult = true;
    }
}
