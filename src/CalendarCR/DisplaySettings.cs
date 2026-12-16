using System.IO;
using System.Text.Json;

namespace CalendarCR;

// 显示偏好单独保存，调整时间范围无需改写任何日程。
public sealed class DisplaySettings(string directory)
{
    private readonly string path = Path.Combine(directory, "display.json");

    public DayRange Load()
    {
        try
        {
            var range = JsonSerializer.Deserialize<DayRange>(File.ReadAllBytes(path));
            return range is { IsValid: true } ? range : throw new JsonException("显示时段无效。");
        }
        catch (FileNotFoundException) { return DayRange.Default; }
        catch (DirectoryNotFoundException) { return DayRange.Default; }
    }

    public void Save(DayRange range)
    {
        if (!range.IsValid) throw new ArgumentOutOfRangeException(nameof(range));
        Directory.CreateDirectory(directory);
        string temp = path + "." + Guid.NewGuid() + ".tmp";
        try
        {
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(range));
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            File.Delete(temp);
        }
    }
}
