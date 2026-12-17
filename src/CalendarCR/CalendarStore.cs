using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;

namespace CalendarCR;

public sealed class CalendarStore(string directory)
{
    private readonly string path = Path.Combine(directory, "calendar.json");
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true, RespectRequiredConstructorParameters = true,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All)
    };
    private byte[]? snapshot;
    private bool loaded;
    private bool legacy;
    public CalendarData Data { get; private set; } = CalendarData.Empty;
    public IReadOnlyList<Schedule> Items => Data.Items;
    public string? LastBackup { get; private set; }

    private byte[]? ReadBytes()
    {
        try { return File.ReadAllBytes(path); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    private static CalendarData Parse(byte[] bytes, out bool legacy)
    {
        int offset = bytes.AsSpan().StartsWith(System.Text.Encoding.UTF8.Preamble) ? 3 : 0;
        using var doc = JsonDocument.Parse(bytes.AsMemory(offset));
        legacy = doc.RootElement.ValueKind == JsonValueKind.Array;
        var result = legacy
            ? CalendarData.Empty with { Items = doc.RootElement.Deserialize<Schedule[]>(Options)! }
            : doc.RootElement.Deserialize<CalendarData>(Options) ?? throw new JsonException("文件为空。");
        if (result.Validate() is string error) throw new JsonException(error);
        return result;
    }

    public void Load()
    {
        loaded = false;
        snapshot = ReadBytes();
        Data = snapshot == null ? CalendarData.Empty : Parse(snapshot, out legacy);
        loaded = true;
    }

    public static CalendarData PreviewImport(string filename) => Parse(File.ReadAllBytes(filename), out _);

    public void Export(string filename)
    {
        if (!loaded) throw new IOException("当前日程尚未成功读取。");
        if (new[] { "calendar.json", "appearance.json", "display.json", "desktop.json" }.Any(name =>
            Path.GetFullPath(filename).Equals(Path.GetFullPath(Path.Combine(directory, name)), StringComparison.OrdinalIgnoreCase)))
            throw new IOException("请另选一个备份文件。");
        WriteAtomic(filename, JsonSerializer.SerializeToUtf8Bytes(Data, Options));
    }

    private static void WriteAtomic(string target, byte[] bytes)
    {
        string temp = target + "." + Guid.NewGuid() + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temp, target, overwrite: true);
        }
        finally { File.Delete(temp); }
    }

    public string? Apply(Schedule item, bool delete = false)
    {
        var next = Items.Where(x => x.Id != item.Id).ToList();
        if (!delete) next.Add(item);
        return Commit(Data with { Items = next.ToArray() });
    }

    public string? Commit(CalendarData next, bool restore = false)
    {
        if (!loaded && (!restore || snapshot == null))
            return "日程读取失败，已停止写入以保护原文件。";
        if (next.Validate() is string error) return error;
        try
        {
            Directory.CreateDirectory(directory);
            using var guard = new FileStream(path + ".lock", FileMode.OpenOrCreate,
                FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            var current = ReadBytes();
            if ((current == null) != (snapshot == null) || !current.AsSpan().SequenceEqual(snapshot))
                return "文件已被其他窗口修改，请重新打开程序再编辑。";
            var bytes = JsonSerializer.SerializeToUtf8Bytes(next, Options);
            LastBackup = null;
            if ((legacy || restore || Data.Version < next.Version) && current != null)
            {
                string kind = restore ? "before-restore" : "before-upgrade";
                LastBackup = Path.Combine(directory, $"{kind}-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.json");
                WriteAtomic(LastBackup, current);
            }
            WriteAtomic(path, bytes);
            snapshot = bytes;
            legacy = false;
            loaded = true;
            Data = next;
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return "保存失败，上次的日程仍保留。请检查磁盘空间、文件占用和写入权限后重试。";
        }
    }
}
