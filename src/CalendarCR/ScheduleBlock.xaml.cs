using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace CalendarCR;

public partial class ScheduleBlock : Button
{
    public ScheduleBlock(Schedule item, double perMinute)
    {
        InitializeComponent();
        Margin = new Thickness(3, item.StartMinute * perMinute, 2, 0);
        Height = item.Duration * perMinute;
        var summary = $"{item.Title}  {item.TimeRange}";
        AutomationProperties.SetName(this, summary);
        ToolTip = new TextBlock { Text = summary, MaxWidth = 320, TextWrapping = TextWrapping.Wrap };
        Caption.Text = item.Title;
        Range.Text = item.TimeRange;
        if (Height < 38)
        {
            RangeBox.Visibility = Visibility.Collapsed;
            Caption.FontSize = 12;
            Caption.Text = summary;
        }
    }
}
