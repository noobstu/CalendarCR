using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace CalendarCR;

public partial class ScheduleBlock : Button
{
    private readonly Schedule item;
    private readonly string summary;

    public ScheduleBlock(Schedule item, Completion? record = null, string goal = "未归类")
    {
        InitializeComponent();
        this.item = item;
        string title = (record != null ? "✓ " : item.SeriesId != null ? "↻ " : "") + item.Title;
        summary = $"{title}  {item.TimeRange}";
        AutomationProperties.SetName(this, summary);
        if ((item.Course?.Color ?? item.BlockColor) is string color) ThemePalette.ApplyBlockColor(this, color);
        ToolTip = new TextBlock { Text = summary + "\n" + goal +
            (item.Course is Lesson course ? "\n"+course.Details : "") +
            (record == null ? "" : $"\n实际 {record.Minutes} 分钟  {record.Note}"), MaxWidth = 320, TextWrapping = TextWrapping.Wrap };
        Caption.Text = title;
        Range.Text = item.TimeRange;
        Room.Text=item.Course?.Room??"";
        SizeChanged += (_, _) =>
        {
            CompactText.MaxWidth = Math.Max(0, ActualWidth - 17);
            CompactText.Text = ActualWidth < 106 || Height < 14 ? title : summary;
        };
    }

    public void Place(DayRange range, double availableHeight)
    {
        double top = range.Position(item.StartMinute, availableHeight);
        Margin = new Thickness(3, top, 2, 0);
        Height = range.Position(item.EndMinute, availableHeight) - top;
        bool compact = Height < 38;
        Room.Visibility=Room.Text.Length>0 && Height>=58 ? Visibility.Visible:Visibility.Collapsed;
        Details.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        CompactBox.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
    }
}
