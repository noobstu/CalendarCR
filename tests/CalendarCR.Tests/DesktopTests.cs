using CalendarCR;
using System.Text.Json;

internal static class DesktopTests
{
    public static void Run(string root, Action<bool, string> check)
    {
        string directory = Path.Combine(root, "desktop");
        string settingsFile = Path.Combine(directory, "desktop.json");
        string startupFile = Path.Combine(directory, "test-startup.txt");
        DesktopSettings Open()
        {
            var item = new DesktopSettings(directory);
            item.Load();
            return item;
        }

        var state = Open();
        check(!state.AtLogin && !state.InBackground && !Directory.Exists(directory),
            "首次启动两个开关都关闭，不写配置");
        state.Save(true, false);
        check(Open() is { AtLogin: true, InBackground: false } &&
            File.ReadAllText(startupFile) == $"\"{Path.Combine(AppContext.BaseDirectory, "CalendarCR.exe")}\" --login",
            "隔离启动项正确引用含空格的路径，单独开启登录启动");
        state.Save(true, true);
        check(Open() is { AtLogin: true, InBackground: true }, "两个开关可同时保存");
        state.Save(false, true);
        check(!File.Exists(startupFile) && Open() is { AtLogin: false, InBackground: true },
            "关闭登录启动不影响后台选项");
        state.Save(false, false);
        check(!Open().InBackground && !File.Exists(Path.Combine(directory, "calendar.json")),
            "切换后台不改动日程文件");
        bool failed = false;
        using (var locked = File.OpenRead(settingsFile))
        {
            try { state.Save(true, true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { failed = true; }
        }
        check(failed && !File.Exists(startupFile) && Open() is { AtLogin: false, InBackground: false },
            "后台设置写入失败时回退登录启动项");
        File.WriteAllText(startupFile, "different app");
        failed = false;
        try { state.Save(true, true); }
        catch (IOException) { failed = true; }
        check(failed && File.ReadAllText(startupFile) == "different app" && !Open().InBackground,
            "不覆盖重名的其他启动项");
        File.WriteAllText(settingsFile, "{}");
        bool rejected = false;
        try { Open(); }
        catch (JsonException) { rejected = true; }
        check(rejected && File.ReadAllText(settingsFile) == "{}", "保留损坏的桌面配置");

        using var first = DesktopSettings.ActivationSignal(directory, out bool created);
        using var second = DesktopSettings.ActivationSignal(directory + Path.DirectorySeparatorChar, out bool duplicate);
        using var other = DesktopSettings.ActivationSignal(root, out bool isolated);
        second.Set();
        check(created && !duplicate && isolated && first.WaitOne(100) && !other.WaitOne(0),
            "重复启动只唤起同一数据目录的实例");

        System.Drawing.Icon icon;
        using (var stream = typeof(DesktopSettings).Assembly.GetManifestResourceStream("CalendarCR.ico")!)
            icon = new System.Drawing.Icon(stream, 32, 32);
        using (icon)
            check(icon.Width == 32 && icon.Height == 32 && icon.Handle != IntPtr.Zero,
                "托盘图标支持从内嵌资源读取，关闭资源流后仍然可用");
    }
}
