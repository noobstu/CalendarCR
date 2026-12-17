using System.ComponentModel;
using System.IO;
using System.Security;
using System.Text.Json;
using System.Windows;
using Forms = System.Windows.Forms;

namespace CalendarCR;

public partial class MainWindow
{
    private DesktopSettings desktop = null!;
    private Forms.NotifyIcon? tray;
    private bool exiting;
    private string? desktopError;
    private bool RunAtLogin => desktop.AtLogin;
    private bool RunInBackground => desktop.InBackground && tray != null;

    private static bool DesktopFailure(Exception ex) => ex is IOException or UnauthorizedAccessException
        or SecurityException or JsonException or Win32Exception;

    private void InitializeDesktop(string directory)
    {
        desktop = new DesktopSettings(directory);
        try
        {
            desktop.Load();
            if (desktop.InBackground) CreateTray();
        }
        catch (Exception ex) when (DesktopFailure(ex))
        {
            RemoveTray();
            desktopError = "请检查 Windows 启动项权限和 desktop.json，原设置已保留。\n" + ex.Message;
            Loaded += (_, _) => ActionDialog.Info(this, "启动设置读取失败", desktopError);
        }
        Closing += (_, e) =>
        {
            if (exiting || !RunInBackground || Application.Current is App { IsSessionEnding: true }) return;
            e.Cancel = true;
            Hide();
        };
        Closed += (_, _) =>
        {
            exiting = true;
            RemoveTray();
        };
    }

    private string? SaveDesktop(bool atLogin, bool inBackground)
    {
        if (desktopError != null) return desktopError;
        try
        {
            if (inBackground && tray == null) CreateTray();
            desktop.Save(atLogin, inBackground);
            if (!inBackground) RemoveTray();
            return null;
        }
        catch (Exception ex) when (DesktopFailure(ex))
        {
            if (!desktop.InBackground) RemoveTray();
            return "无法保存启动设置。请检查 Windows 启动项和本地目录的写入权限。\n" + ex.Message;
        }
    }

    internal void StartDesktop(bool login)
    {
        if (login && RunInBackground)
        {
            // 触发正常的 Loaded 数据加载与提醒计时器，同时避免登录时抢占焦点。
            ShowInTaskbar = false;
            ShowActivated = false;
            WindowState = WindowState.Minimized;
            Loaded += HideOnLogin;
        }
        Show();
    }

    private void HideOnLogin(object sender, RoutedEventArgs args)
    {
        Loaded -= HideOnLogin;
        Hide();
    }

    internal void RestoreDesktop()
    {
        if (exiting) return;
        bool wasHidden = !IsVisible;
        ShowInTaskbar = true;
        ShowActivated = true;
        if (wasHidden) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        if (wasHidden) Transitions.Enter(Shell, y: 6);
        Window target = this;
        while (target.OwnedWindows.OfType<Window>().FirstOrDefault(w => w.IsVisible) is Window dialog)
            target = dialog;
        target.Activate();
    }

    private void ExitDesktop()
    {
        if (exiting) return;
        exiting = true;
        Close();
    }

    private void CreateTray()
    {
        using var stream = typeof(App).Assembly.GetManifestResourceStream("CalendarCR.ico")!;
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("打开日历", null, (_, _) => Dispatcher.BeginInvoke(RestoreDesktop));
        menu.Items.Add("退出 CalendarCR", null, (_, _) => Dispatcher.BeginInvoke(ExitDesktop));
        tray = new Forms.NotifyIcon
        {
            Text = "CalendarCR · 点击打开日历，右键退出",
            Icon = new System.Drawing.Icon(stream, 32, 32),
            ContextMenuStrip = menu
        };
        tray.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left) RestoreDesktop();
        };
        tray.Visible = true;
    }

    private void RemoveTray()
    {
        if (tray == null) return;
        tray.Visible = false;
        tray.ContextMenuStrip?.Dispose();
        tray.Icon?.Dispose();
        tray.Dispose();
        tray = null;
    }
}
