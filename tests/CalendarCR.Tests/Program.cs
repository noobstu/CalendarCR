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
    DesktopTests.Run(directory, Check);
    CourseTests.Run(directory, Check);
    CourseGoalTests.Run(directory, Check);
    ProductTests.Run(directory, Check);
    Check(Schedule.Monday(new DateOnly(2027, 1, 3)) == new DateOnly(2026, 12, 28), "跨年周日归属");
    Check(piano.TimeRange == "19:30–20:15" && book.TimeRange == "20:15–20:45", "时间显示");
    var store = Open();
    Check(store.Items.Count == 0 && store.Apply(piano) == null && store.Apply(book) == null, "新增相邻日程");
    store = Open();
    Check(store.Items.SequenceEqual([piano, book]), "重新读取无重复");
    string before = File.ReadAllText(file);
    var settings = new DisplaySettings(directory);
    Check(settings.Load() == new DayRange(420, 1380), "没有设置时显示 07:00–23:00");
    Check(DayRange.Parse("0:00", "24:00") == DayRange.FullDay, "允许查看全天");
    Check(DayRange.Parse("20:00", "20:00") == null && DayRange.Parse("22:00", "07:00") == null &&
          DayRange.Parse("07:03", "24:01") == null && DayRange.Parse("no", "12:00") == null,
          "拒绝零长度、倒序和无效显示时间");
    var range = new DayRange(495, 1305);
    Check(DayRange.Parse("8：15", "21:45") == range, "自定义非整点起止时间");
    settings.Save(range);
    Check(new DisplaySettings(directory).Load() == range && File.ReadAllText(file) == before,
          "重新读取偏好且不修改日程文件");
    foreach (int height in new[] { 240, 550, 900 })
    {
        double Y(int t) => range.Position(t, height);
        var ticks = range.Labels(height).ToArray();
        Check(ticks.First() == 495 && ticks.Last() == 1305 &&
              ticks.Zip(ticks.Skip(1)).All(pair => Y(pair.Second) - Y(pair.First) >= 20),
              $"高度 {height} 时刻度不重叠且包含首尾");
        Check(Y(495) == 0 && Y(1305) == height &&
              range.FreeSlot(0, height, []) == new DayRange(495, 510) &&
              range.FreeSlot(height - 0.01, height, []) == new DayRange(1290, 1305),
              $"高度 {height} 时首尾半小时格按时段裁剪");
        var slot = range.FreeSlot(Y(1185), height, [])!;
        Check(slot == new DayRange(1170, 1200) &&
              range.FreeSlot(Y(1170), height, []) == slot &&
              range.FreeSlot(Y(1199), height, []) == slot &&
              range.FreeSlot(Y(1200), height, []) == new DayRange(1200, 1230),
              $"高度 {height} 时仅在整点和半点切换预览");
        Check(Math.Abs((Y(slot.EndMinute) - Y(slot.StartMinute)) - height * 30.0 / 810) < 1e-6,
              $"高度 {height} 时色块高度对应 30 分钟");
        Check(Math.Abs(Y(DayRange.Noon) - height * 225.0 / 810) < 1e-6 &&
              ticks.Contains(720), $"高度 {height} 时午间分隔带对齐 12:00");
        Check(Math.Abs((Y(1215) - Y(1170)) / (Y(1245) - Y(1215)) - 1.5) < 1e-6,
              $"高度 {height} 时练琴和阅读比例保持 1.5");
    }
    Check(range.FreeSlot(705, 810, [piano]) == null &&
          range.FreeSlot(725, 810, [piano]) == new DayRange(1215, 1230),
          "日程内没有空白预览，练琴结束后仅预览 20:15–20:30");
    Check(range.FreeSlot(709, 810, [book]) == new DayRange(1200, 1215),
          "半小时内已有日程时预览止于该日程开始");
    Check(new DayRange(590, 600).FreeSlot(100, 300, []) == new DayRange(590, 600),
          "短时段也沿用半小时边界");
    Check(DayRange.FullDay.FreeSlot(1420, 1440, []) == new DayRange(1410, 1439) &&
          DayRange.FullDay.FreeSlot(1439, 1440, []) == null,
          "当天最后一个色块不预填跨午夜日程");
    var noon = wednesday.ToDateTime(new TimeOnly(12, 0));
    var monday = Schedule.Monday(wednesday);
    Check(range.CurrentTimeY(monday, noon, 810) == 225 &&
          range.CurrentTimeY(monday, noon.AddSeconds(30), 810) == 225.5,
          "红线以秒为精度移动，正午与分隔带重合");
    Check(range.CurrentTimeY(monday.AddDays(-7), noon, 810) == null &&
          range.CurrentTimeY(monday.AddDays(7), noon, 810) == null,
          "切换到其他周时隐藏红线");
    Check(range.CurrentTimeY(monday, noon.AddMinutes(-225), 810) == 0 &&
          range.CurrentTimeY(monday, noon.AddMinutes(-226), 810) == null &&
          range.CurrentTimeY(monday, noon.AddMinutes(585), 810) == null,
          "红线仅在显示时段内出现");
    var evening = new DayRange(1185, 1230);
    Check(evening.Intersects(piano) && evening.Intersects(book) &&
          evening.Position(1170, 450) == 0 && evening.Position(1215, 450) == 300 &&
          evening.Position(1245, 450) == 450, "跨边界日程只显示交集");
    Check(!new DayRange(0, 1170).Intersects(piano) && !new DayRange(1215, 1440).Intersects(piano),
          "仅贴着显示边界的日程不可见");
    string displayFile = Path.Combine(directory, "display.json");
    using (File.OpenRead(displayFile))
    {
        bool failed = false;
        try { settings.Save(DayRange.FullDay); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { failed = true; }
        Check(failed && settings.Load() == range, "偏好写入失败保留原时段");
    }
    File.WriteAllText(displayFile, "{");
    bool invalidSettings = false;
    try { settings.Load(); }
    catch (JsonException) { invalidSettings = true; }
    Check(invalidSettings && File.ReadAllText(displayFile) == "{" && Open().Items.Count == 2,
          "设置损坏时保留原文件，日程仍能读取");

    var styles = new AppearanceStore(directory);
    Check(styles.Load() == new Appearance(), "旧版本升级后默认使用石墨主题");
    var custom = new Appearance
    {
        Theme = "Snow", Accent = "#1234ef", EventColor = "#FA8D37", GridStrength = 145,
        Weekends = false, HalfHours = false, Noon = false, Now = false, Opacity = 25, FitImage = true
    };
    styles.Save(custom);
    Check(new AppearanceStore(directory).Load() == custom, "重新读取主题、颜色、网格和显示开关");
    string stylePath = Path.Combine(directory, "appearance.json");
    foreach (var bad in new[] { custom with { Theme = "Unknown" }, custom with { Accent = "#123" },
                 custom with { EventColor = "blue" }, custom with { Opacity = 100 }, custom with { GridStrength = 0 } })
    {
        bool rejected = false;
        try { styles.Save(bad); }
        catch (JsonException) { rejected = true; }
        Check(rejected && styles.Load() == custom, "无效外观不能覆盖已保存设置");
    }
    using (File.OpenRead(stylePath))
    {
        bool failed = false;
        try { styles.Save(new Appearance()); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { failed = true; }
        Check(failed && styles.Load() == custom, "外观写入失败仍保留原设置");
    }
    File.WriteAllText(stylePath, "{");
    bool brokenStyle = false;
    try { styles.Load(); }
    catch (JsonException) { brokenStyle = true; }
    Check(brokenStyle && File.ReadAllText(stylePath) == "{" && File.ReadAllText(file) == before &&
          File.ReadAllText(displayFile) == "{", "外观、显示时段与个人日程彼此独立");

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
