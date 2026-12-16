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
        WriteIndented = true,
        RespectRequiredConstructorParameters = true,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All)
    };

    private byte[]? snapshot;
    private bool loaded;
    public IReadOnlyList<Schedule> Items { get; private set; } = [];

    private byte[]? ReadBytes()
    {
        try { return File.ReadAllBytes(path); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    public void Load()
    {
        loaded = false;
        var bytes = ReadBytes();
        List<Schedule> items = [];
        if (bytes != null)
        {
            var data = JsonSerializer.Deserialize<Schedule[]>(bytes, Options)
                ?? throw new JsonException("日程列表为空值。");
            var ids = new HashSet<Guid>();
            foreach (var item in data)
            {
                if (item == null || item.Id == Guid.Empty || !ids.Add(item.Id) ||
                    item.Validate(items) != null)
                    throw new JsonException("文件包含无效或重复的日程。");
                items.Add(item);
            }
        }
        Items = items;
        snapshot = bytes;
        loaded = true;
    }

    // 编辑时先从候选列表排除原记录。只有整个文件写入成功才更新画面所用的列表。
    public string? Apply(Schedule item, bool delete = false)
    {
        if (!loaded)
            return "日程读取失败，已停止写入以保护原文件。";
        var next = Items.Where(x => x.Id != item.Id).ToList();
        if (!delete)
        {
            if (item.Validate(next) is string error)
                return error;
            next.Add(item);
        }

        try
        {
            Directory.CreateDirectory(directory);
            using var guard = new FileStream(path + ".lock", FileMode.OpenOrCreate,
                FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            var current = ReadBytes();
            if ((current == null) != (snapshot == null) || !current.AsSpan().SequenceEqual(snapshot))
                return "文件已被其他窗口修改，请重新打开程序再编辑。";

            var bytes = JsonSerializer.SerializeToUtf8Bytes(next, Options);
            string temp = path + ".tmp";
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temp, path, overwrite: true);
            snapshot = bytes;
            Items = next;
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return "保存失败，上次的日程仍保留。请检查磁盘空间、文件占用和写入权限后重试。";
        }
    }
}
