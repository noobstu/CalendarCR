using System.Text.Json;
using CalendarCR;

static void Check(bool passed, string name)
{
    if (!passed) throw new Exception(name);
    Console.WriteLine("通过  " + name);
}

string directory = Directory.CreateTempSubdirectory("CalendarCR-").FullName;
string file = Path.Combine(directory, "calendar.json");
var wednesday = Schedule.Monday(DateOnly.FromDateTime(DateTime.Now)).AddDays(2);
var piano = new Schedule(Guid.NewGuid(), "练琴", wednesday, 19 * 60 + 30, 45);
var book = new Schedule(Guid.NewGuid(), "阅读", wednesday, 20 * 60 + 15, 30);
CalendarStore Open()
{
    var store = new CalendarStore(directory);
    store.Load();
    return store;
}

try
{
    Check(Schedule.Monday(new DateOnly(2027, 1, 3)) == new DateOnly(2026, 12, 28), "跨年周日归属");
    Check(piano.TimeRange == "19:30–20:15" && book.TimeRange == "20:15–20:45", "时间显示");
    var store = Open();
    Check(store.Items.Count == 0 && store.Apply(piano) == null && store.Apply(book) == null, "新增相邻日程");
    store = Open();
    Check(store.Items.SequenceEqual([piano, book]), "重新读取无重复");
    string before = File.ReadAllText(file);
    Check(store.Apply(book with { StartMinute = 1200 })?.Contains("重叠") == true, "修改时间冲突");
    Check(store.Apply(book with { Duration = 0 }) != null &&
          store.Apply(book with { Duration = -1 }) != null, "拒绝无效时长");
    Check(store.Apply(book with { StartMinute = 1410 }) != null &&
          store.Apply(book with { Duration = int.MaxValue }) != null, "拒绝到达或越过午夜");
    Check(store.Apply(book with { Title = " " }) != null && File.ReadAllText(file) == before, "无效输入不写盘");
    Check((book with { Date = wednesday.AddDays(1), StartMinute = 1200 }).Validate([piano]) == null, "不同日期互不冲突");

    var moved = book with { StartMinute = 1230 };
    using (File.OpenRead(file))
    {
        Check(store.Apply(moved)?.Contains("保存失败") == true, "模拟目标文件被占用");
    }
    Check(File.ReadAllText(file) == before && store.Items.SequenceEqual([piano, book]), "写入失败后磁盘和内存均保留");
    var stale = Open();
    Check(store.Apply(moved) == null && Open().Items.SequenceEqual([piano, moved]), "改到 20:30");
    Check(stale.Apply(book) != null && Open().Items.Contains(moved), "旧窗口不会覆盖其他窗口的修改");
    Check(store.Apply(moved, delete: true) == null && Open().Items.SequenceEqual([piano]), "删除阅读保留练琴");

    foreach (string invalid in new[] { "{", "null", "[{}]", "[null]", JsonSerializer.Serialize(new[] { piano, piano }) })
    {
        File.WriteAllText(file, invalid);
        bool rejected = false;
        try { store.Load(); }
        catch (JsonException) { rejected = true; }
        Check(rejected && store.Apply(book) != null && File.ReadAllText(file) == invalid, "读取失败保护原文件");
    }
}
finally
{
    Directory.Delete(directory, recursive: true);
}
