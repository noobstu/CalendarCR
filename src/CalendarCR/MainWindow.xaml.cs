using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace CalendarCR;

public partial class MainWindow : Window
{
    private const double HourHeight = 88;
    private const double PerMinute = HourHeight / 60;
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);
    private DateOnly monday = Schedule.Monday(Today);
    private DateOnly markedDay = Today;
    private readonly CalendarStore store;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMinutes(1) };

    public MainWindow()
    {
        InitializeComponent();
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        var directory = Environment.GetEnvironmentVariable("CALENDARCR_TEST_DIR")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CalendarCR");
        store = new CalendarStore(directory);
        Loaded += (_, _) =>
        {
            try { store.Load(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                Add.IsEnabled = false;
                MessageBox.Show(this, $"无法读取日程，已保留原文件并暂停编辑。请检查文件或恢复备份后重新打开。\n{directory}\\calendar.json",
                    "读取失败", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            DrawHours();
            ShowWeek(monday);
            var first = store.Items.Where(x => Schedule.Monday(x.Date) == monday)
                .OrderBy(x => x.StartMinute).FirstOrDefault();
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => FocusTime(first?.StartMinute ?? 19 * 60));
            timer.Start();
        };
        timer.Tick += (_, _) => { if (markedDay != Today) ShowWeek(monday); };
        Closed += (_, _) => timer.Stop();
    }

    private Brush ColorOf(string name) => (Brush)FindResource(name);

    private void DrawHours()
    {
        Body.Height = HourHeight * 24;
        for (int hour = 0; hour <= 24; hour++)
        {
            var label = new TextBlock
            {
                Text = Schedule.Clock(hour * 60), FontSize = 13,
                Foreground = ColorOf("Muted"), LineHeight = 18,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight
            };
            Canvas.SetTop(label, hour * HourHeight - 9);
            Canvas.SetLeft(label, 16);
            Times.Children.Add(label);
        }
    }

    private void ShowWeek(DateOnly start)
    {
        monday = start;
        markedDay = Today;
        var sunday = monday.AddDays(6);
        MonthLabel.Text = $"{monday:yyyy} 年 {monday:%M} 月";
        if (monday.Year != sunday.Year)
            MonthLabel.Text = $"{monday:yyyy.MM} – {sunday:yyyy.MM}";
        else if (monday.Month != sunday.Month)
            MonthLabel.Text += $" – {sunday:%M} 月";

        Previous.IsEnabled = monday.DayNumber >= 7;
        Next.IsEnabled = sunday.DayNumber <= DateOnly.MaxValue.DayNumber - 7;
        Headers.Children.Clear();
        Days.Children.Clear();
        for (int i = 0; i < 7; i++)
        {
            var date = monday.AddDays(i);
            Headers.Children.Add(MakeHeader(date, i));
            Days.Children.Add(MakeColumn(date));
        }
    }

    private StackPanel MakeHeader(DateOnly date, int index)
    {
        bool today = date == markedDay;
        var header = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        header.Children.Add(new TextBlock
        {
            Text = "周" + "一二三四五六日"[index],
            Foreground = ColorOf(today ? "Accent" : "Muted"),
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0)
        });
        header.Children.Add(new Border
        {
            Width = 36, Height = 36, CornerRadius = new CornerRadius(18),
            Background = today ? ColorOf("Accent") : Brushes.Transparent,
            ToolTip = today ? "今天" : date.ToString("yyyy-MM-dd"),
            Child = new TextBlock
            {
                Text = date.Day.ToString(), FontSize = 18, FontWeight = FontWeights.SemiBold,
                Foreground = today ? Brushes.White : ColorOf("Ink"),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            }
        });
        return header;
    }

    private Grid MakeColumn(DateOnly date)
    {
        var column = new Grid
        {
            Background = date == markedDay ? BrushOf("#F0FAF8") : Brushes.White,
            ClipToBounds = true
        };
        var lines = new System.Windows.Controls.Primitives.UniformGrid { Columns = 1 };
        for (int i = 0; i < 48; i++)
        {
            lines.Children.Add(new Border
            {
                BorderBrush = i % 2 == 0 ? ColorOf("Line") : BrushOf("#EDF1F4"),
                BorderThickness = new Thickness(0, 1, 0, 0)
            });
        }
        column.Children.Add(new Border
        {
            BorderBrush = ColorOf("Line"), BorderThickness = new Thickness(1, 0, 0, 0), Child = lines
        });
        if (Add.IsEnabled)
        {
            int Slot(double y) => Math.Clamp((int)(y / PerMinute / 15) * 15, 0, 1425);
            var hint = new TextBlock
            {
                IsHitTestVisible = false, Visibility = Visibility.Hidden, TextAlignment = TextAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top, FontSize = 13,
                Height = HourHeight / 4, Background = BrushOf("#DCF2EE"), Foreground = ColorOf("Accent")
            };
            column.Children.Add(hint);
            column.MouseMove += (_, e) =>
            {
                int minute = Slot(e.GetPosition(column).Y);
                hint.Text = "+  " + Schedule.Clock(minute);
                hint.Margin = new Thickness(1, minute * PerMinute, 0, 0);
                hint.Visibility = column.Children.OfType<ScheduleBlock>().Any(block => block.IsMouseOver)
                    ? Visibility.Hidden : Visibility.Visible;
            };
            column.MouseLeave += (_, _) => hint.Visibility = Visibility.Hidden;
            column.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;
                Edit(date, Slot(e.GetPosition(column).Y));
            };
        }
        foreach (var item in store.Items.Where(x => x.Date == date))
        {
            var block = new ScheduleBlock(item, PerMinute);
            block.Click += (_, _) => Edit(date, item.StartMinute, item);
            column.Children.Add(block);
        }
        return column;
    }

    private static SolidColorBrush BrushOf(string hex) =>
        new((Color)ColorConverter.ConvertFromString(hex));

    private void FocusTime(int minute)
    {
        Scroller.UpdateLayout();
        Scroller.ScrollToVerticalOffset(12 + minute * PerMinute - Scroller.ViewportHeight * 0.4);
    }

    private void Edit(DateOnly date, int minute, Schedule? item = null)
    {
        var editor = new EditorWindow(store, date, minute, item) { Owner = this };
        if (editor.ShowDialog() != true) return;
        if (editor.Saved is Schedule saved)
        {
            ShowWeek(Schedule.Monday(saved.Date));
            FocusTime(saved.StartMinute);
        }
        else ShowWeek(monday);
    }

    private void AddItem(object sender, RoutedEventArgs e) =>
        Edit(Schedule.Monday(Today) == monday ? Today : monday, 19 * 60);

    private void PreviousWeek(object sender, RoutedEventArgs e) => ShowWeek(monday.AddDays(-7));
    private void NextWeek(object sender, RoutedEventArgs e) => ShowWeek(monday.AddDays(7));
    private void CurrentWeek(object sender, RoutedEventArgs e) => ShowWeek(Schedule.Monday(Today));
}
