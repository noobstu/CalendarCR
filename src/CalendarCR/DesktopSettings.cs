using Microsoft.Win32;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CalendarCR;

// 开机启动以当前用户的 Windows 启动项为准。后台开关只属于这台电脑。
internal sealed class DesktopSettings(string directory)
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "CalendarCR";
    private static string UserDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Name);
    public static string DataDirectory => Environment.GetEnvironmentVariable("CALENDARCR_TEST_DIR") ?? UserDirectory;

    private readonly string preferences = Path.Combine(directory, "desktop.json");
    private readonly string? testStartup = Environment.GetEnvironmentVariable("CALENDARCR_TEST_DIR") != null ||
        directory != UserDirectory ? Path.Combine(directory, "test-startup.txt") : null;
    private static string Command => $"\"{Path.Combine(AppContext.BaseDirectory, "CalendarCR.exe")}\" --login";

    public bool AtLogin { get; private set; }
    public bool InBackground { get; private set; }
    private sealed record Options([property: System.Text.Json.Serialization.JsonRequired] bool InBackground);

    public void Load()
    {
        AtLogin = string.Equals(GetStartup(), Command, StringComparison.OrdinalIgnoreCase);
        if (File.Exists(preferences))
            InBackground = (JsonSerializer.Deserialize<Options>(File.ReadAllBytes(preferences))
                ?? throw new JsonException()).InBackground;
    }

    private string? GetStartup()
    {
        if (testStartup != null) return File.Exists(testStartup) ? File.ReadAllText(testStartup) : null;
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(Name)?.ToString();
    }

    private void SetStartup(string? value)
    {
        if (testStartup != null)
        {
            if (value == null) File.Delete(testStartup);
            else File.WriteAllText(testStartup, value);
            return;
        }
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (value == null) key.DeleteValue(Name, throwOnMissingValue: false);
        else key.SetValue(Name, value, RegistryValueKind.String);
    }

    public void Save(bool atLogin, bool inBackground)
    {
        if (atLogin == AtLogin && inBackground == InBackground) return;
        Directory.CreateDirectory(directory);
        string? previous = null;
        bool startupChanged = false;
        string temp = preferences + "." + Guid.NewGuid() + ".tmp";
        try
        {
            if (inBackground != InBackground)
                File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(new Options(inBackground)));
            if (atLogin != AtLogin)
            {
                previous = GetStartup();
                if (previous != null && !previous.EndsWith("\\CalendarCR.exe\" --login", StringComparison.OrdinalIgnoreCase))
                    throw new IOException("已有同名启动项，请先在 Windows 中检查。");
                SetStartup(atLogin ? Command : null);
                startupChanged = true;
            }
            if (inBackground != InBackground) File.Move(temp, preferences, overwrite: true);
            AtLogin = atLogin;
            InBackground = inBackground;
        }
        catch
        {
            if (startupChanged) SetStartup(previous);
            throw;
        }
        finally { File.Delete(temp); }
    }

    // 只允许同一用户、同一登录会话和同一数据目录下的窗口相互唤起。
    public static EventWaitHandle ActivationSignal(string path, out bool isFirst)
    {
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)).ToUpperInvariant();
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(root)));
        return new EventWaitHandle(false, EventResetMode.AutoReset, Name + "." + hash,
            new NamedWaitHandleOptions { CurrentUserOnly = true, CurrentSessionOnly = true }, out isFirst);
    }
}
