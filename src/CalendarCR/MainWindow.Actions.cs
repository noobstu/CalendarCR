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
        TotalLabel.Text = totals.ToString();
        Plant.Display(totals.Days);
        int due = week.Count(s => IsDue(s, store.Data));
        Pending.Content = due > 0 ? $"待记录  {due}" : "待记录";
        Pending.ToolTip = "查看所选周已结束、尚未记录的安排";
        Pending.Foreground = ColorOf(due > 0 ? "AccentInk" : "Muted");
    }

    internal static bool IsDue(Schedule s, CalendarData data) =>
        s.Date.ToDateTime(TimeOnly.MinValue).AddMinutes(s.EndMinute) <= DateTime.Now && data.RecordFor(s) == null;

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

    private void DataOptions(object sender, RoutedEventArgs e)
    {
        var controls = new StackPanel();
        var alerts = new CheckBox { Content = "开始和结束时提醒我", IsChecked = store.Data.Reminders };
        var motion = new CheckBox { Content = "小苗生长动效", IsChecked = store.Data.Motion };
        var buttons = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new Thickness(0,16,0,0) };
        var export = new Button { Content = "导出日历备份", Margin = new Thickness(0,0,6,0), IsEnabled = Add.IsEnabled };
        var import = new Button { Content = "从备份恢复", Margin = new Thickness(6,0,0,0) };
        controls.Children.Add(alerts);
        controls.Children.Add(motion);
        controls.Children.Add(buttons);
        buttons.Children.Add(export);
        buttons.Children.Add(import);
        var dialog = new ActionDialog("数据与提醒", "程序运行期间会在屏幕右下角提示。时间结束后需手动确认实际投入。\n备份包含日程、目标、笔记和提醒偏好。", "保存设置", fields: controls)
            { Owner = this };
        dialog.ValidateForm = () => store.Commit(store.Data with { Reminders = alerts.IsChecked == true, Motion = motion.IsChecked == true });
        export.Click += (_, _) =>
        {
            var picker = new SaveFileDialog { Filter = "CalendarCR 备份|*.json", FileName = $"CalendarCR-{DateTime.Now:yyyyMMdd-HHmmss}.json" };
            if (picker.ShowDialog(dialog) != true) return;
            try
            {
                store.Export(picker.FileName);
                ActionDialog.Info(dialog, "备份已导出", picker.FileName);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { ActionDialog.Info(dialog, "导出失败", ex.Message); }
        };
        import.Click += (_, _) =>
        {
            var picker = new OpenFileDialog { Filter = "CalendarCR 备份|*.json" };
            if (picker.ShowDialog(dialog) != true) return;
            try
            {
                var data = CalendarStore.PreviewImport(picker.FileName);
                string Summary(CalendarData d) => $"单次与例外 {d.Items.Count(x=>x.Weekdays==0)} 项，重复规则 {d.Items.Count(x=>x.Weekdays!=0)} 条\n目标 {d.Goals.Length} 个，完成 {d.Records.Length} 次　{d.Stats()}";
                if (!ActionDialog.Ask(dialog, "预览恢复", $"当前数据\n{Summary(store.Data)}\n\n即将导入　{picker.SafeFileName}\n{Summary(data)}\n\n确认后将替换日历数据。原文件会先自动备份，外观和显示时段不变。", "确认恢复", true)) return;
                if (store.Commit(data, restore: true) is string error) { ActionDialog.Info(dialog, "恢复失败", error); return; }
                Add.IsEnabled = Batch.IsEnabled = Pending.IsEnabled = Goals.IsEnabled = true;
                ActionDialog.Info(dialog, "恢复完成", store.LastBackup == null ? "数据已导入。" : $"原数据已保存在\n{store.LastBackup}");
                dialog.Close();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            { ActionDialog.Info(dialog, "无法读取备份", "文件无效或不可读。现有数据未更改。\n" + ex.Message); }
        };
        dialog.ShowDialog();
        if (!store.Data.Reminders) toast?.Close();
        ShowWeek(monday);
    }
}
