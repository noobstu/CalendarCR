using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;

namespace CalendarCR;

public partial class MainWindow
{
    private Window? toast;

    private void RefreshSummary()
    {
        var totals = store.Data.Stats();
        TotalLabel.Text = $"累计投入   {totals}";
        Plant.Display(totals.Days);
        int due = week.Count(s => IsDue(s, store.Data));
        bool newlyVisible = due > 0 && Pending.Visibility != Visibility.Visible;
        PendingCount.Text = due.ToString();
        Pending.Visibility = due > 0 ? Visibility.Visible : Visibility.Collapsed;
        System.Windows.Automation.AutomationProperties.SetName(Pending, $"待记录 {due} 项");
        if (newlyVisible) Transitions.Enter(Pending, y: 4);
    }

    internal static bool IsDue(Schedule s, CalendarData data) =>
        data.NeedsRecord(s) && s.Date.ToDateTime(TimeOnly.MinValue).AddMinutes(s.EndMinute) <= DateTime.Now && data.RecordFor(s) == null;

    private void OpenSchool(object sender, RoutedEventArgs e)
    {
        if (!Add.IsEnabled) return;
        var school = new SchoolWindow(store,monday) { Owner=this };
        school.ShowDialog();
        ShowWeek(school.Monday);
    }

    private void Celebrate(CalendarData before)
    {
        if (store.Data.Motion && store.Data.Rewarded.Except(before.Rewarded).Any())
            Plant.Display(store.Data.Stats().Days, true);
    }

    private void ShowReminder(Reminder[] alerts)
    {
        toast?.Close();
        var popup = new Window
        {
            Width = 348, SizeToContent = SizeToContent.Height, ShowActivated = false,
            Style = (Style)FindResource("WindowBase"), WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize, Topmost = true, ShowInTaskbar = false,
            Title = "CalendarCR · 日程提醒"
        };
        var content = new StackPanel();
        content.Children.Add(new TextBlock { Text = "CalendarCR　·　日程提醒", Foreground = ColorOf("AccentInk"),
            FontWeight = FontWeights.SemiBold, Margin = new Thickness(0,0,0,8) });
        foreach (var alert in alerts)
            content.Children.Add(new TextBlock { Text = alert.Message, TextWrapping = TextWrapping.Wrap,
                MaxHeight = 65, Margin = new Thickness(0,2,0,4) });
        var close = new Button { Content = "知道了", HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0,8,0,0) };
        close.Click += (_, _) => popup.Close();
        content.Children.Add(close);
        popup.Content = new Border { Background = ColorOf("Surface"), BorderBrush = ColorOf("Accent"),
            BorderThickness = new Thickness(3,0,0,0), Padding = new Thickness(16), Child = content };
        popup.Loaded += (_, _) =>
        {
            popup.Left = SystemParameters.WorkArea.Right - popup.ActualWidth - 20;
            popup.Top = SystemParameters.WorkArea.Bottom - popup.ActualHeight - 20;
        };
        var timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        timeout.Tick += (_, _) => popup.Close();
        popup.Closed += (_, _) => { timeout.Stop(); toast = null; };
        toast = popup;
        Transitions.OnOpen(popup);
        popup.Show();
        timeout.Start();
    }

    private void Review(object sender, RoutedEventArgs e)
    {
        var before = store.Data;
        var page = sender == Pending ? ReviewPage.Pending : sender == Batch ? ReviewPage.Batch : ReviewPage.Week;
        var review = new ReviewWindow(store, monday, page) { Owner = this };
        review.ShowDialog();
        ShowWeek(review.Monday);
        Celebrate(before);
    }

    private void LoadGeneral()
    {
        Settings.Login.IsChecked = RunAtLogin;
        Settings.BackgroundMode.IsChecked = RunInBackground;
        Settings.Alerts.IsChecked = store.Data.Reminders;
        Settings.Animations.IsChecked = Transitions.Enabled = store.Data.Motion;
        Settings.OpenCourses.IsEnabled = Settings.Export.IsEnabled = Settings.Alerts.IsEnabled = Settings.Animations.IsEnabled = Add.IsEnabled;
        Settings.DataSummary.Text = Summary(store.Data);
        BackgroundHint.Visibility = RunInBackground ? Visibility.Visible : Visibility.Collapsed;
        if (!store.Data.Reminders) toast?.Close();
    }

    private void SaveGeneral(object sender, RoutedEventArgs e)
    {
        var error = sender == Settings.Login || sender == Settings.BackgroundMode
            ? SaveDesktop(Settings.Login.IsChecked == true, Settings.BackgroundMode.IsChecked == true)
            : store.Commit(store.Data with
            {
                Reminders = Settings.Alerts.IsChecked == true,
                Motion = Settings.Animations.IsChecked == true
            });
        LoadGeneral();
        if (error == null && sender is CheckBox option) Transitions.SlideSwitch(option);
        if (error != null) ActionDialog.Info(this, "无法保存设置", error);
    }

    private static string Summary(CalendarData d) =>
        $"个人单次与例外 {d.Items.Count(x => x.Weekdays == 0 && x.Course == null)} 项，重复规则 {d.Items.Count(x => x.Weekdays != 0)} 条\n" +
        $"学期 {d.Terms.Length} 个，课程 {d.Items.Count(s=>s.Course!=null)} 次\n" +
        $"目标 {d.Goals.Length} 个，完成 {d.Records.Length} 次　{d.Stats()}";

    private void ExportBackup(object sender, RoutedEventArgs e)
    {
        var picker = new SaveFileDialog { Filter = "CalendarCR 备份|*.json", FileName = $"CalendarCR-{DateTime.Now:yyyyMMdd-HHmmss}.json" };
        if (picker.ShowDialog(this) != true) return;
        try
        {
            store.Export(picker.FileName);
            ActionDialog.Info(this, "备份已导出", picker.FileName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { ActionDialog.Info(this, "导出失败", ex.Message); }
    }

    private void RestoreBackup(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFileDialog { Filter = "CalendarCR 备份|*.json" };
        if (picker.ShowDialog(this) != true) return;
        try
        {
            var data = CalendarStore.PreviewImport(picker.FileName);
            if (!ActionDialog.Ask(this, "预览恢复", $"当前数据\n{Summary(store.Data)}\n\n即将导入　{picker.SafeFileName}\n{Summary(data)}\n\n确认后将替换日历数据。原文件会先自动备份，外观和显示时段不变。", "确认恢复", true)) return;
            if (store.Commit(data, restore: true) is string error) { ActionDialog.Info(this, "恢复失败", error); return; }
            Add.IsEnabled = Batch.IsEnabled = Pending.IsEnabled = Goals.IsEnabled = true;
            ActionDialog.Info(this, "恢复完成", store.LastBackup == null ? "数据已导入。" : $"原数据已保存在\n{store.LastBackup}");
            LoadGeneral();
            ShowWeek(monday);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        { ActionDialog.Info(this, "无法读取备份", "文件无效或不可读。现有数据未更改。\n" + ex.Message); }
    }
}
