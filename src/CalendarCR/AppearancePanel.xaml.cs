using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CalendarCR;

public partial class AppearancePanel : UserControl
{
    private Appearance draft = new();
    private BitmapSource? photo;
    private bool updating;
    public event Action<Appearance, BitmapSource?>? Preview;
    public event Action<Appearance, BitmapSource?>? SaveRequested;
    public event Action? Cancelled;

    public AppearancePanel()
    {
        InitializeComponent();
        foreach (var theme in ThemePalette.Presets)
        {
            var button = ThemeButton(theme);
            button.Click += (_, _) => Display(draft with { Theme = theme.Id, Accent = null, EventColor = null }, photo);
            Themes.Children.Add(button);
        }
        CreateSwatches(Accents, AccentHex);
        CreateSwatches(Events, EventHex);
        AccentHex.TextChanged += (_, _) => UpdateColor(AccentHex, true);
        EventHex.TextChanged += (_, _) => UpdateColor(EventHex, false);
        Strength.ValueChanged += (_, _) => UpdateOptions();
        ImageOpacity.ValueChanged += (_, _) => UpdateOptions();
        foreach (var option in new[] { HalfHours, Weekends, Noon, Now, FitImage })
            option.Click += (_, _) =>
            {
                Transitions.SlideSwitch(option);
                UpdateOptions();
            };
    }

    private static SolidColorBrush Brush(string color) => new(ThemePalette.Parse(color));

    private static Button ThemeButton(ThemePalette theme)
    {
        var rows = new StackPanel();
        var sample = new Grid { Width = 48, Height = 32, Background = Brush(theme.Frame) };
        sample.Children.Add(new Border { Background = Brush(theme.Surface), Margin = new Thickness(3, 8, 3, 3) });
        sample.Children.Add(new Border { Background = Brush(theme.Accent), Margin = new Thickness(30, 2, 4, 26) });
        sample.Children.Add(new Border { Background = Brush(theme.Event), Margin = new Thickness(8, 12, 21, 16) });
        sample.Children.Add(new Border { Background = Brush(theme.Accent), Margin = new Thickness(22, 20, 6, 8) });
        rows.Children.Add(sample);
        rows.Children.Add(new TextBlock { Text = theme.Name, FontSize = 12, Margin = new Thickness(0, 5, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Center });
        return new Button { Tag = theme.Id, Content = rows, Height = 68, Padding = new Thickness(0),
            Margin = new Thickness(3, 0, 3, 0), ToolTip = theme.Name + " · 使用这套主题的配色" };
    }

    private static void CreateSwatches(Panel panel, TextBox input)
    {
        string[] colors = ["#3968DC", "#927BFA", "#D36ABE", "#E36378", "#E99447", "#60B381", "#48C6B5", "#37A6D6"];
        foreach (var color in colors)
        {
            var circle = new Border { Width = 19, Height = 19, CornerRadius = new CornerRadius(10), Background = Brush(color) };
            var button = new Button { Width = 28, Height = 28, Padding = new Thickness(0),
                Content = circle, Background = Brushes.Transparent, Tag = color, ToolTip = color };
            System.Windows.Automation.AutomationProperties.SetName(button, color);
            button.Click += (_, _) => input.Text = color;
            panel.Children.Add(button);
        }
    }

    private void UpdateColor(TextBox input, bool isAccent)
    {
        if (updating) return;
        var color = input.Text.Trim().ToUpperInvariant();
        if (!Appearance.ValidColor(color)) return;
        draft = isAccent ? draft with { Accent = color } : draft with { EventColor = color };
        RefreshPreview();
    }

    private void UpdateOptions()
    {
        if (updating) return;
        draft = draft with
        {
            GridStrength = (int)Strength.Value,
            Opacity = (int)ImageOpacity.Value,
            HalfHours = HalfHours.IsChecked == true, Weekends = Weekends.IsChecked == true,
            Noon = Noon.IsChecked == true, Now = Now.IsChecked == true, FitImage = FitImage.IsChecked == true
        };
        RefreshPreview();
    }

    public void Begin(Appearance saved, BitmapSource? image)
    {
        Scroll.ScrollToTop();
        Display(saved, image);
    }

    private void Display(Appearance value, BitmapSource? image)
    {
        updating = true;
        draft = value;
        photo = image;
        var theme = ThemePalette.For(value);
        AccentHex.Text = value.Accent ?? theme.Accent;
        EventHex.Text = value.EventColor ?? theme.Event;
        Strength.Value = value.GridStrength;
        ImageOpacity.Value = value.Opacity;
        FitImage.IsChecked = value.FitImage;
        Weekends.IsChecked = value.Weekends;
        HalfHours.IsChecked = value.HalfHours;
        Noon.IsChecked = value.Noon;
        Now.IsChecked = value.Now;
        ImageHint.Visibility = photo == null ? Visibility.Visible : Visibility.Collapsed;
        RemovePhoto.Visibility = ImageOptions.Visibility = photo == null ? Visibility.Collapsed : Visibility.Visible;
        ChoosePhoto.Content = photo == null ? "导入图片" : "更换图片";
        updating = false;
        RefreshPreview();
    }

    private void RefreshPreview()
    {
        Warning.Visibility = Visibility.Collapsed;
        GridValue.Text = draft.GridStrength + "%";
        OpacityValue.Text = draft.Opacity + "%";
        Preview?.Invoke(draft, photo);
        foreach (Button button in Themes.Children)
        {
            bool selected = (string)button.Tag == draft.Theme;
            button.SetResourceReference(BorderBrushProperty, selected ? "AccentInk" : "Stroke");
            button.SetResourceReference(BackgroundProperty, selected ? "Tint" : "Input");
        }
        MarkSelected(Accents, AccentHex.Text);
        MarkSelected(Events, EventHex.Text);
    }

    private static void MarkSelected(Panel panel, string selected)
    {
        foreach (Button b in panel.Children)
            b.BorderBrush = string.Equals((string)b.Tag, selected, StringComparison.OrdinalIgnoreCase)
                ? (Brush)b.FindResource("Ink") : Brushes.Transparent;
    }

    private void PickImage(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFileDialog { Title = "选择日历背景", Filter = "图片|*.png;*.jpg;*.jpeg;*.bmp" };
        if (picker.ShowDialog(Window.GetWindow(this)) != true) return;
        try
        {
            var bytes = Wallpaper.Read(picker.FileName);
            Display(draft with { Background = bytes }, Wallpaper.Decode(bytes));
        }
        catch (Exception ex) when (Wallpaper.IsReadError(ex))
        {
            Report(ex is InvalidDataException ? ex.Message : "图片读取失败，原背景已保留。请换一张图片。");
        }
    }

    public void Report(string message)
    {
        Warning.Text = message;
        Warning.Visibility = Visibility.Visible;
    }

    private void SaveChanges(object sender, RoutedEventArgs e)
    {
        if (!Appearance.ValidColor(AccentHex.Text.Trim()) || !Appearance.ValidColor(EventHex.Text.Trim()))
        {
            Report("颜色需要 # 和六位十六进制数字，例如 #4285F4。");
            return;
        }
        SaveRequested?.Invoke(draft, photo);
    }

    private void ClearImage(object sender, RoutedEventArgs e) => Display(draft with { Background = null }, null);
    private void UseDefaults(object sender, RoutedEventArgs e) => Display(new Appearance(), null);
    private void Cancel(object sender, RoutedEventArgs e) => Cancelled?.Invoke();
}
