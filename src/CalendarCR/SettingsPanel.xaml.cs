using System.Windows;
using System.Windows.Controls;

namespace CalendarCR;

public partial class SettingsPanel : UserControl
{
    private int current = -1;

    public SettingsPanel()
    {
        InitializeComponent();
        SelectPage(0);
    }

    private void Switch(object sender, RoutedEventArgs e) =>
        SelectPage(sender == GeneralTab ? 0 : sender == AppearanceTab ? 1 : 2);

    public void SelectPage(int index)
    {
        if (current == index) return;
        Button[] tabs = [GeneralTab, AppearanceTab, DataTab];
        FrameworkElement[] pages = [General, Look, DataPage];
        for (int i = 0; i < tabs.Length; i++)
        {
            tabs[i].SetResourceReference(BackgroundProperty, i == index ? "Input" : "Frame");
            tabs[i].SetResourceReference(ForegroundProperty, i == index ? "Ink" : "Muted");
            tabs[i].FontWeight = i == index ? FontWeights.SemiBold : FontWeights.Normal;
            pages[i].Visibility = i == index ? Visibility.Visible : Visibility.Collapsed;
        }
        if (current >= 0) Transitions.Enter(pages[index], Math.Sign(index - current) * 12);
        current = index;
    }
}
