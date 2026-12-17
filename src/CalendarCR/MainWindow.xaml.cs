using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using System.Windows.Threading;

namespace CalendarCR;

public partial class MainWindow : Window
{
    private AppearancePanel Sidebar => Settings.Look;
    private bool settingsOpen;
    private readonly DisplaySettings settings;
    private bool canSaveSettings = true;
    private DayRange preferred = DayRange.Default;
    private DayRange range = DayRange.Default;
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);
    private DateOnly monday = Schedule.Monday(Today);
    private DateOnly markedDay = Today;
    private readonly CalendarStore store;
    private Schedule[] week = [];
    private readonly ReminderClock reminders = new();
    private DateTime lastRefresh;
    private readonly AppearanceStore appearanceStore;
    private Appearance saved = new();
    private Appearance current = new();
    private BitmapSource? savedImage;
    private bool canSaveAppearance = true;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };

    public MainWindow()
    {
        ThemePalette.For(current).Apply(current);
        InitializeComponent();
        StateChanged += (_, _) =>
        {
            bool maximized = WindowState == WindowState.Maximized;
            Shell.Margin = maximized ? SystemParameters.WindowResizeBorderThickness : new Thickness(0);
            Zoom.Content = maximized ? "\uE923" : "\uE922";
        };
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        var directory = DesktopSettings.DataDirectory;
        store = new CalendarStore(directory);
        settings = new DisplaySettings(directory);
        appearanceStore = new AppearanceStore(directory);
        InitializeDesktop(directory);
        Settings.Dismiss.Click += (_, _) => CancelAppearance();
        Settings.Quit.Click += (_, _) => ExitDesktop();
        Settings.Login.Click += SaveGeneral;
        Settings.BackgroundMode.Click += SaveGeneral;
        Settings.Alerts.Click += SaveGeneral;
        Settings.Animations.Click += SaveGeneral;
        Settings.Export.Click += ExportBackup;
        Settings.OpenCourses.Click += OpenSchool;
        Settings.Import.Click += RestoreBackup;
        Sidebar.Preview += PreviewAppearance;
        Sidebar.Cancelled += CancelAppearance;
        Sidebar.SaveRequested += SaveAppearance;
        StartInput.ItemsSource = Enumerable.Range(0, 48).Select(i => Schedule.Clock(i * 30));
        EndInput.ItemsSource = Enumerable.Range(1, 48).Select(i => Schedule.Clock(i * 30));
        Loaded += (_, _) =>
        {
            try { store.Load(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                Add.IsEnabled = Batch.IsEnabled = Pending.IsEnabled = Goals.IsEnabled = false;
                ActionDialog.Info(this, "读取失败", $"无法读取日程，已保留原文件并暂停编辑。可通过「设置 → 数据」恢复备份。\n{directory}\\calendar.json");
            }
            try { preferred = settings.Load(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                ActionDialog.Info(this, "显示设置读取失败", $"无法读取显示时段，已保留原文件。暂用 07:00–23:00，本次调整仅在当前窗口有效。\n{directory}\\display.json");
                canSaveSettings = false;
            }
            try
            {
                var value = appearanceStore.Load();
                savedImage = value.Background == null ? null : Wallpaper.Decode(value.Background);
                saved = value;
            }
            catch (Exception ex) when (ex is JsonException || Wallpaper.IsReadError(ex))
            {
                canSaveAppearance = false;
                ActionDialog.Info(this, "外观读取失败", $"外观文件无法读取，已保留原文件。暂用默认主题，日程不受影响。\n{directory}\\appearance.json");
            }
            PreviewAppearance(saved, savedImage);
            LoadGeneral();
            SetRange(preferred);
            Transitions.Enter(Shell, y: 8, duration: 240);
            lastRefresh = DateTime.Now;
            timer.Start();
        };
        timer.Tick += (_, _) =>
        {
            var now = DateTime.Now;
            if (markedDay != Today)
                ShowWeek(Schedule.Monday(markedDay) == monday ? Schedule.Monday(Today) : monday);
            else UpdateClock(now);
            if (lastRefresh.Minute != now.Minute || now - lastRefresh >= TimeSpan.FromMinutes(1)) RefreshSummary();
            lastRefresh = now;
            var alerts = reminders.Check(store.Data, now).ToArray();
            if (alerts.Length > 0 && (IsVisible || RunInBackground)) ShowReminder(alerts);
        };
        Closed += (_, _) => { timer.Stop(); toast?.Close(); };
    }

    private Brush ColorOf(string name) => (Brush)FindResource(name);

    private void Minimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void ToggleMaximize(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void CloseApp(object sender, RoutedEventArgs e) => Close();

    private void PreviewAppearance(Appearance value, BitmapSource? image)
    {
        var old = current;
        current = value;
        Photo.Source = image;
        Photo.Opacity = value.Opacity / 100.0;
        Photo.Stretch = value.FitImage ? Stretch.Uniform : Stretch.UniformToFill;
        if (old == current) return;
        ThemePalette.For(value).Apply(value);
        if (Days.Children.Count > 0)
        {
            if (old.Theme != value.Theme || old.Accent != value.Accent || old.Weekends != value.Weekends ||
                old.GridStrength != value.GridStrength ||
                (old.Background != null && old.Opacity > 0) != (value.Background != null && value.Opacity > 0))
                ShowWeek(monday);
            else if (old.Now != value.Now || old.Noon != value.Noon || old.HalfHours != value.HalfHours)
                DrawHours();
        }
    }

    private void SaveAppearance(Appearance value, BitmapSource? image)
    {
        if (!canSaveAppearance)
        {
            Sidebar.Report("原外观文件读取失败。请先备份并移走 appearance.json，再重启程序。");
            return;
        }
        try { appearanceStore.Save(value); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Sidebar.Report("保存失败，已保留原设置。请检查磁盘空间和写入权限。");
            return;
        }
        saved = value;
        savedImage = image;
        HideSidebar();
    }

    private void CancelAppearance()
    {
        PreviewAppearance(saved, savedImage);
        HideSidebar();
    }

    private void HideSidebar()
    {
        if (!settingsOpen) return;
        settingsOpen = false;
        Settings.IsHitTestVisible = false;
        Customize.ClearValue(BackgroundProperty);
        Customize.ClearValue(ForegroundProperty);
        CalendarView.SetResourceReference(BackgroundProperty, "Tint");
        CalendarView.SetResourceReference(ForegroundProperty, "AccentInk");
        Customize.Focus();
        Transitions.Exit(Settings, () =>
        {
            if (settingsOpen) return;
            Settings.Visibility = Visibility.Collapsed;
            bool wasDocked = CalendarPane.Margin.Left > 0;
            UpdatePanelLayout();
            if (wasDocked) Transitions.Enter(CalendarPane, x: 16);
        });
    }

    private void OpenCalendar(object sender, RoutedEventArgs e)
    {
        if (settingsOpen) CancelAppearance();
        else CurrentWeek(sender, e);
    }

    private void ToggleSettings(object sender, RoutedEventArgs e)
    {
        if (settingsOpen) { CancelAppearance(); return; }
        settingsOpen = true;
        LoadGeneral();
        Sidebar.Begin(saved, savedImage);
        Settings.SelectPage(0);
        Settings.IsHitTestVisible = true;
        Settings.Visibility = Visibility.Visible;
        Customize.SetResourceReference(BackgroundProperty, "Tint");
        Customize.SetResourceReference(ForegroundProperty, "AccentInk");
        CalendarView.ClearValue(BackgroundProperty);
        CalendarView.ClearValue(ForegroundProperty);
        UpdatePanelLayout();
        if (CalendarPane.Margin.Left > 0) Transitions.Enter(CalendarPane, x: -16);
        Transitions.Enter(Settings, x: -34, duration: 235);
    }

    private void HandleKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        if (settingsOpen) CancelAppearance();
        else if (RangePanel.IsVisible && !StartInput.IsDropDownOpen && !EndInput.IsDropDownOpen) ToggleRange(sender, e);
        else return;
        e.Handled = true;
    }

    private void DismissOverlay(object sender, MouseButtonEventArgs e) => CancelAppearance();
    private void ArrangePanel(object sender, SizeChangedEventArgs e) => UpdatePanelLayout();

    private void UpdatePanelLayout()
    {
        bool open = Settings.Visibility == Visibility.Visible;
        bool overlay = open && Workspace.ActualWidth < 1060;
        CalendarPane.Margin = new Thickness(open && !overlay ? Settings.Width + 10 : 0, 0, 0, 0);
        Shade.Visibility = overlay ? Visibility.Visible : Visibility.Collapsed;
    }

    private void FitToolbar(object sender, SizeChangedEventArgs e)
    {
        RangeText.Visibility = e.NewSize.Width < 805 ? Visibility.Collapsed : Visibility.Visible;
        MonthLabel.FontSize = e.NewSize.Width < 740 ? 16 : 19;
    }

    private void ToggleRange(object sender, RoutedEventArgs e)
    {
        RangeError.Text = "";
        StartInput.Text = Schedule.Clock(range.StartMinute);
        EndInput.Text = Schedule.Clock(range.EndMinute);
        bool show = RangePanel.Visibility != Visibility.Visible;
        RangePanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (show) Transitions.Enter(RangePanel, y: -5);
    }

    private void ShowHidden(object sender, RoutedEventArgs e)
    {
        if (week.Any(x => (store.Data.ShowCourses || x.Course == null) && !range.Intersects(x)) || range != preferred)
            ToggleFullDay(sender, e);
        else OpenSchool(sender, e);
    }

    private void ApplyDisplay(object sender, RoutedEventArgs e)
    {
        var requested = DayRange.Parse(StartInput.Text, EndInput.Text);
        if (requested == null)
        {
            RangeError.Text = "请按 07:00 的格式填写，结束须晚于开始，最晚 24:00。";
            return;
        }
        try
        {
            if (canSaveSettings) settings.Save(requested);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            RangeError.Text = "无法保存显示时段，请检查文件权限后重试。";
            return;
        }
        preferred = requested;
        SetRange(preferred);
    }

    private void ToggleFullDay(object sender, RoutedEventArgs e) =>
        SetRange(range == DayRange.FullDay ? preferred : DayRange.FullDay);

    private void SetRange(DayRange selected)
    {
        bool changed = selected != range;
        range = selected;
        RangePanel.Visibility = Visibility.Collapsed;
        StartInput.Text = Schedule.Clock(range.StartMinute);
        EndInput.Text = Schedule.Clock(range.EndMinute);
        RangeText.Text = $"{StartInput.Text} – {EndInput.Text}";
        AllDay.Visibility = preferred == DayRange.FullDay ? Visibility.Collapsed : Visibility.Visible;
        AllDay.Content = range == DayRange.FullDay ? "返回原时段" : "查看全天";
        ShowWeek(monday);
        if (changed) Transitions.Enter(Body, y: 6);
    }

    private void LayoutTimeAxis(object sender, SizeChangedEventArgs e) => DrawHours();

    private void UpdateClock(DateTime now)
    {
        if (!current.Now || range.CurrentTimeY(monday, now, Body.ActualHeight) is not double y)
        {
            NowMarker.Visibility = ClockText.Visibility = Visibility.Collapsed;
            ClockIcon.Visibility = Visibility.Visible;
            return;
        }

        int day = DateOnly.FromDateTime(now).DayNumber - monday.DayNumber;
        NowMarker.Width = Days.ActualWidth / 7;
        NowOffset.X = day * NowMarker.Width;
        NowOffset.Y = y - NowMarker.Height / 2;
        ClockText.Text = now.ToString("HH:mm");
        ClockIcon.Visibility = Visibility.Collapsed;
        NowMarker.Visibility = ClockText.Visibility = Visibility.Visible;
    }

    private void DrawHours()
    {
        double height = Body.ActualHeight;
        if (height <= 0) return;
        UpdateClock(DateTime.Now);
        NoonBand.Visibility = current.Noon && range.StartMinute <= DayRange.Noon && DayRange.Noon <= range.EndMinute
            ? Visibility.Visible : Visibility.Collapsed;
        NoonOffset.Y = range.Position(DayRange.Noon, height) - NoonBand.Height / 2;
        Times.Children.Clear();
        void DrawLine(int minute, Brush brush)
        {
            var line = new Border { Height = 1, Width = Math.Max(0, Body.ActualWidth - 70), Background = brush };
            Canvas.SetTop(line, range.Position(minute, height));
            Canvas.SetLeft(line, 70);
            Times.Children.Add(line);
        }

        var labels = range.Labels(height).Where(t => current.HalfHours ||
            t % 60 == 0 || t == range.StartMinute || t == range.EndMinute).ToHashSet();
        for (int t = (range.StartMinute / 30 + 1) * 30; t < range.EndMinute; t += 30)
        {
            if (!labels.Contains(t) && (t % 60 == 0 || current.HalfHours && height * 30 / (range.EndMinute - range.StartMinute) >= 14))
                DrawLine(t, ColorOf("FaintLine"));
        }
        foreach (int minute in labels)
        {
            bool minor = minute % 60 != 0 && minute != range.StartMinute && minute != range.EndMinute;
            DrawLine(minute, ColorOf(minor ? "FaintLine" : "Line"));
            var label = new TextBlock
            {
                Text = Schedule.Clock(minute), FontSize = minor ? 12 : 13, Opacity = minor ? 0.78 : 1,
                Foreground = ColorOf(current.Noon && minute == DayRange.Noon ? "Gold" : "Muted"),
                FontWeight = current.Noon && minute == DayRange.Noon ? FontWeights.Bold : FontWeights.Normal,
                LineHeight = 18,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight
            };
            Canvas.SetTop(label, range.Position(minute, height) - 9);
            Canvas.SetLeft(label, minor ? 18 : 16);
            Times.Children.Add(label);
        }
        foreach (Grid day in Days.Children)
            foreach (var block in day.Children.OfType<ScheduleBlock>())
                block.Place(range, height);
    }

    private void ShowWeek(DateOnly start)
    {
        int direction = start.CompareTo(monday);
        monday = start;
        markedDay = Today;
        var sunday = monday.AddDays(6);
        WeekLabel.Text = $"第 {System.Globalization.ISOWeek.GetWeekOfYear(monday.ToDateTime(TimeOnly.MinValue)):00} 周";
        var term = store.Data.Terms.Where(t=>t.Contains(monday)).OrderByDescending(t=>t.Id==store.Data.SelectedTerm).FirstOrDefault();
        if (term!=null) WeekLabel.Text = $"教学第 {term.Week(monday)} 周";
        WeekLabel.ToolTip = term?.Name;
        MonthLabel.Text = $"{monday:yyyy} 年 {monday:%M} 月";
        if (monday.Year != sunday.Year)
            MonthLabel.Text = $"{monday:yyyy.MM} – {sunday:yyyy.MM}";
        else if (monday.Month != sunday.Month)
            MonthLabel.Text += $" – {sunday:%M} 月";

        Previous.IsEnabled = monday.DayNumber >= 7;
        Next.IsEnabled = sunday.DayNumber <= DateOnly.MaxValue.DayNumber - 7;
        week = store.Data.Week(monday);
        RefreshSummary();
        Headers.Children.Clear();
        Days.Children.Clear();
        for (int i = 0; i < 7; i++)
        {
            var date = monday.AddDays(i);
            Headers.Children.Add(MakeHeader(date, i));
            Days.Children.Add(MakeColumn(date));
        }
        DrawHours();
        if (direction != 0)
        {
            Transitions.Enter(Headers, direction * 18);
            Transitions.Enter(Days, direction * 18);
        }
        if (settingsOpen) Settings.DataSummary.Text = Summary(store.Data);
        int hidden = week.Count(x => (store.Data.ShowCourses || x.Course==null) && !range.Intersects(x));
        int courses = week.Count(x=>x.Course!=null);
        RangeButton.ToolTip = $"调整显示时段  ·  {RangeText.Text}\n本周共 {week.Length} 项日程";
        Status.Text = hidden > 0 ? $"有 {hidden} 项在显示时段外　查看全天 →"
            : range != preferred ? "正在查看全天　返回原时段 →"
            : !store.Data.ShowCourses && courses > 0 ? $"已隐藏 {courses} 次课程，仍检查冲突　查看课表 →" : "";
        StatusButton.Visibility = Status.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private Border MakeHeader(DateOnly date, int index)
    {
        bool today = date == markedDay;
        bool weekend = index >= 5 && current.Weekends;
        var header = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        header.Children.Add(new TextBlock
        {
            Text = "周" + "一二三四五六日"[index],
            Foreground = ColorOf(weekend ? "WeekendInk" : today ? "AccentInk" : "Muted"),
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0)
        });
        header.Children.Add(new Border
        {
            Width = 33, Height = 33, CornerRadius = new CornerRadius(9),
            Background = today ? ColorOf("Accent") : Brushes.Transparent,
            ToolTip = today ? "今天" : date.ToString("yyyy-MM-dd"),
            Child = new TextBlock
            {
                Text = date.Day.ToString(), FontSize = 18, FontWeight = FontWeights.SemiBold,
                Foreground = ColorOf(today ? "OnAccent" : weekend ? "WeekendInk" : "Ink"),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            }
        });
        return new Border { Background = weekend ? ColorOf("WeekendHeader") : Brushes.Transparent, Child = header };
    }

    private Grid MakeColumn(DateOnly date)
    {
        var column = new Grid
        {
            Background = date == markedDay ? ColorOf("Today")
                : date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? ColorOf("Weekend") : Brushes.Transparent,
            ClipToBounds = true
        };
        column.Children.Add(new Border
        {
            BorderBrush = ColorOf(current.Weekends && date.DayOfWeek == DayOfWeek.Saturday ? "WeekendLine" : "Line"),
            BorderThickness = new Thickness(1, 0, 0, 0)
        });
        var dayItems = week.Where(x => x.Date == date && range.Intersects(x)).ToArray();
        if (Add.IsEnabled)
        {
            var hint = new SlotPreview();
            column.Children.Add(hint);
            DayRange? Slot(double y) => range.FreeSlot(y, column.ActualHeight, dayItems);
            void Preview(double y) => hint.Place(range, Slot(y), column.ActualHeight);
            column.MouseMove += (_, e) => Preview(e.GetPosition(column).Y);
            column.SizeChanged += (_, _) =>
            {
                if (column.IsMouseOver) Preview(System.Windows.Input.Mouse.GetPosition(column).Y);
            };
            column.MouseLeave += (_, _) => hint.Visibility = Visibility.Collapsed;
            column.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;
                if (Slot(e.GetPosition(column).Y) is DayRange slot)
                    Edit(date, slot.StartMinute, suggestedEnd: slot.EndMinute);
            };
        }
        foreach (var item in dayItems.Where(s => s.Course==null || store.Data.ShowCourses))
        {
            var block = new ScheduleBlock(item, store.Data.RecordFor(item), store.Data.PathOf(item.GoalId));
            block.Click += (_, _) => Edit(date, item.StartMinute, item);
            column.Children.Add(block);
        }
        return column;
    }

    private void Edit(DateOnly date, int minute, Schedule? item = null, int? suggestedEnd = null)
    {
        var before = store.Data;
        var editor = new EditorWindow(store, date, minute, item, suggestedEnd ?? range.EndMinute) { Owner = this };
        if (editor.ShowDialog() != true) return;
        ShowWeek(editor.Saved is Schedule saved ? Schedule.Monday(saved.FirstOccurrence() ?? saved.Date) : monday);
        Celebrate(before);
    }

    private void AddItem(object sender, RoutedEventArgs e) =>
        Edit(Schedule.Monday(Today) == monday ? Today : monday,
            range.StartMinute <= 19 * 60 && 19 * 60 < range.EndMinute ? 19 * 60 : range.StartMinute);

    private void PreviousWeek(object sender, RoutedEventArgs e) => ShowWeek(monday.AddDays(-7));
    private void NextWeek(object sender, RoutedEventArgs e) => ShowWeek(monday.AddDays(7));
    private void CurrentWeek(object sender, RoutedEventArgs e) => ShowWeek(Schedule.Monday(Today));
}
