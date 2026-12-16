using System.IO;
using System.Text.Json;

namespace CalendarCR;

// 外观和日程分开保存。侧栏只修改预览副本，保存成功后才替换原设置。
public sealed record Appearance
{
    public string Theme { get; init; } = "Graphite";
    public string? Accent { get; init; }
    public string? EventColor { get; init; }
    public int GridStrength { get; init; } = 100;
    public bool HalfHours { get; init; } = true;
    public bool Noon { get; init; } = true;
    public bool Now { get; init; } = true;
    public bool Weekends { get; init; } = true;
    public byte[]? Background { get; init; }
    public int Opacity { get; init; } = 18;
    public bool FitImage { get; init; }

    public static bool ValidColor(string? value) =>
        value is { Length: 7 } && value[0] == '#' && value.Skip(1).All(Uri.IsHexDigit);

    public void Validate()
    {
        if (Theme is not ("Graphite" or "Midnight" or "Snow" or "Linen") ||
            (Accent != null && !ValidColor(Accent)) || (EventColor != null && !ValidColor(EventColor)) ||
            GridStrength is < 30 or > 180 || Opacity is < 0 or > 50 ||
            Background is { Length: 0 or > AppearanceStore.MaxImageBytes })
            throw new JsonException("外观设置中的值无效。");
    }
}

public sealed class AppearanceStore(string directory)
{
    public const int MaxImageBytes = 24 * 1024 * 1024;
    private readonly string path = Path.Combine(directory, "appearance.json");

    public Appearance Load()
    {
        try
        {
            using var input = File.OpenRead(path);
            if (input.Length > MaxImageBytes * 2) throw new JsonException("设置文件过大。");
            var value = JsonSerializer.Deserialize<Appearance>(input) ?? throw new JsonException();
            value.Validate();
            return value;
        }
        catch (FileNotFoundException) { return new Appearance(); }
        catch (DirectoryNotFoundException) { return new Appearance(); }
    }

    public void Save(Appearance value)
    {
        value.Validate();
        Directory.CreateDirectory(directory);
        string temp = path + "." + Guid.NewGuid() + ".tmp";
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(file, value);
                file.Flush(true);
            }
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            File.Delete(temp);
        }
    }
}
