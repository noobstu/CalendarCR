using System.Windows;
using System.Windows.Controls;

namespace CalendarCR;

public partial class SlotPreview : Border
{
    public SlotPreview() => InitializeComponent();

    public void Place(DayRange range, DayRange? slot, double availableHeight)
    {
        if (slot == null)
        {
            Visibility = Visibility.Collapsed;
            return;
        }

        double top = range.Position(slot.StartMinute, availableHeight);
        Margin = new Thickness(1, top, 0, 0);
        Height = range.Position(slot.EndMinute, availableHeight) - top;
        Caption.Text = $"+  {Schedule.Clock(slot.StartMinute)}–{Schedule.Clock(slot.EndMinute)}";
        Visibility = Visibility.Visible;
    }
}
