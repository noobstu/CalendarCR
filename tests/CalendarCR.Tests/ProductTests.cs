using System.Text.Json;
using CalendarCR;

public static class ProductTests
{
    public static void Run(string root, Action<bool,string> check)
    {
        var dir = Directory.CreateDirectory(Path.Combine(root, "product")).FullName;
        string path = Path.Combine(dir, "calendar.json");
        var monday = new DateOnly(2026, 12, 28);
        var next = monday.AddDays(7);
        Schedule Task(string title, int day, int minute, int duration = 30) =>
            new(Guid.NewGuid(), title, monday.AddDays(day), minute, duration);
        var old = Task("阅读", 0, 1110);
        File.WriteAllText(path, JsonSerializer.Serialize(new[] {old}));
        var prior = File.ReadAllBytes(path);
        CalendarStore Open()
        {
            var result = new CalendarStore(dir);
            result.Load();
            return result;
        }
        var store = Open();
        check(store.Items.Single() == old && File.ReadAllBytes(path).SequenceEqual(prior), "旧版单次任务只读兼容");
        var plan = Task("听力", 0, 1080) with { Weekdays = 21 };
        var change = Change.Plan(store.Data, null, plan);
        check(change.Error == null && store.Commit(change.Next) == null &&
              File.ReadAllBytes(store.LastBackup!).SequenceEqual(prior), "升级前自动备份原文件");
        store = Open();
        var data = store.Data;
        var week = data.Week(monday);
        check(week.Count(x => x.SeriesId != null) == 3 && data.Week(next).Length == 3 &&
              week.Last().Date == new DateOnly(2027,1,1), "周一三五每周重复且跨年正确");
        check(data.Week(monday.AddDays(-7)).Length == 0 && store.Items.Count == 2 &&
              Open().Data.Week(next).Length == 3, "切换周次、重启不展开存储");
        var recurring = data.Items.Single(x => x.Weekdays != 0);
        check(Change.Plan(data,null,Task("远期",700,1085)).Error != null, "检查视图外的远期冲突");
        check(Change.Plan(data,null,Task("周二",1,1080) with {Weekdays=2}).Error == null, "不同星期互不冲突");
        check(Change.Plan(data,null,Task("交集",3,1080) with {Weekdays=17}).Error != null, "两个无限规则的交集");
        var wed = week.Single(x => x.Date == monday.AddDays(2));
        var moved = Change.Plan(data,wed,wed with { StartMinute=1140 });
        check(moved.Error==null && moved.Next.Week(monday).Single(x=>x.Date==wed.Date).StartMinute==1140 &&
            moved.Next.Week(monday).Last().StartMinute==1080 && data.Week(monday).Contains(wed), "只改周三，预览不影响现有数据");
        check(Change.Plan(moved.Next,null,Task("原空位",2,1080)).Error==null, "例外释放原时段");
        var across = Change.Plan(data,wed,wed with { Date=wed.Date.AddDays(1) });
        check(across.Error==null && !across.Next.On(wed.Date).Any() &&
            across.Next.On(wed.Date.AddDays(1)).Single().SeriesId==null && across.Next.Week(next).Length==3,
            "跨日移动后成为独立安排，其余日期不变");
        var late = recurring with {Date=monday.AddDays(6),Excluded=[next]};
        check(late.FirstOccurrence()==next.AddDays(2) && (late with {StopBefore=next}).FirstOccurrence()==null,
            "定位首个有效周次时跳过排除日期和空规则");
        var removed = Change.Plan(data,wed,null);
        check(removed.Next.On(wed.Date).Count()==0 && removed.Next.Week(next).Length==3, "仅删除这一次");
        var firstNext = data.Week(next).First();
        var stop = Change.Plan(data,firstNext,null,true);
        check(stop.Error==null && stop.Next.Week(next).Length==0 && stop.Next.Week(monday).Length==4,
            "下周一开始停止，以前的三次听力和单次阅读不变");
        var logged = data.Record(week[0],20,"听完第一课").Record(old,15,"笔记");
        check(logged.Validate()==null && logged.Stats()==new Totals(35,1) && logged.RecordFor(wed)==null,
            "同日两项投入 35 分钟只累计一天，周三独立");
        var third = logged.Record(wed,10);
        check(third.Stats()==new Totals(45,2) && third.Record(wed,5).Stats()==new Totals(40,2) &&
              third.Record(wed,null).Stats()==new Totals(35,1), "补记、修改和撤销重新统计");
        check(logged.Record(wed,0).Stats()==new Totals(35,1) && logged.Record(old,null).Rewarded.Length==1,
            "零分钟不计入天数，同一天只奖励一次");
        check(Change.Plan(logged,old,null).Error!=null && Change.Plan(logged,week[0],week[0]).Error!=null,
            "完成任务须先撤销才能删除或单独编辑");
        var historical = logged.Record(data.Week(next)[1],11,"保留未来已确认任务");
        var split = Change.Plan(historical,firstNext,firstNext with { Duration=40 },true);
        check(split.Error==null && split.Next.Week(next).Select(x=>x.Duration).SequenceEqual(new[]{40,30,40}) &&
              split.Next.RecordFor(week[0])?.Note=="听完第一课" && split.Next.Stats()==new Totals(46,2),
              "分段修改不影响过去，保护未来已确认记录");
        var stopLogged = Change.Plan(historical,firstNext,null,true);
        check(stopLogged.Error==null && stopLogged.Next.Week(next).Single().Duration==30 &&
              stopLogged.Next.Records.Length==3, "停止规则保留已确认实例");
        var tree = logged;
        Guid? parent = null;
        foreach (var name in new[]{"个人成长","英语","听力","第一课","第一段"})
        {
            var goal = new Goal(Guid.NewGuid(),name,parent);
            tree = tree.WithGoal(goal);
            parent=goal.Id;
        }
        tree = tree with { Items=tree.Items.Select(s=>s.Id==recurring.Id ? s with {GoalId=parent} : s).ToArray() };
        var rootGoal = tree.Goals[0];
        check(tree.Validate()==null && tree.Stats(rootGoal.Id)==new Totals(20,1) &&
              tree.Stats(tree.Goals[1].Id)==new Totals(20,1) && tree.Stats()==new Totals(35,1),
              "任意深度目标向上汇总，不重复计时");
        check(tree.WithGoal(rootGoal with {ParentId=parent}).Validate()!=null, "拒绝把父节点移到子节点下");
        tree=tree.WithGoal(rootGoal with {Name="学习",Archived=true,Folded=true});
        check(tree.Stats(rootGoal.Id).Minutes==20 && tree.PathOf(parent).Contains("学习"),"改名、折叠与归档保留历史");
        var a = Task("A",2,480);
        var b = Task("B",2,510);
        var c = Task("C",3,480);
        var batch = tree with { Items=[..tree.Items,a,b,c] };
        var ok = Change.Batch(batch,[a.Id,b.Id,old.Id],null,25,true,parent);
        check(ok.Error==null && ok.Next.Items.Count(x=>x.Duration==25)==2 &&
              ok.Next.Items.Contains(c) && ok.Next.Items.Contains(old) && ok.Next.Items.Single(x=>x.Id==a.Id).GoalId==parent,
              "批量修改 25 分钟和归属，跳过已完成和未选择的任务");
        var clash = Change.Batch(batch,[a.Id,b.Id],500,25,false,null);
        check(clash.Error!=null && batch.Items.Contains(a) && batch.Items.Contains(b), "批量冲突没有部分提交");
        check(store.Commit(ok.Next)==null, "写入目标、规则、笔记和例外");
        string backup = Path.Combine(root,"export.json");
        store.Export(backup);
        var fresh = new CalendarStore(Path.Combine(root,"fresh"));
        fresh.Load();
        var incoming = CalendarStore.PreviewImport(backup);
        check(fresh.Items.Count==0 && incoming.Records.Length==2 && incoming.Goals.Length==5, "导入预览不写入");
        check(fresh.Commit(incoming,true)==null && fresh.Data.Stats()==ok.Next.Stats() &&
              fresh.Data.RecordFor(week[0])?.Note=="听完第一课" && fresh.Data.Week(next).Length==3, "空白目录恢复完整数据");
        check(fresh.Commit(CalendarData.Empty,true)==null && CalendarStore.PreviewImport(fresh.LastBackup!).Records.Length==2,
              "恢复前自动保留原数据");
        bool prevented = false;
        try { store.Export(Path.Combine(dir, "appearance.json")); }
        catch (IOException) { prevented=true; }
        check(prevented, "导出不能覆盖本机外观配置");
        var bad = Path.Combine(root,"broken.json");
        File.WriteAllText(bad,JsonSerializer.Serialize(tree.WithGoal(rootGoal with { ParentId=parent })));
        bool rejected = false;
        try { CalendarStore.PreviewImport(bad); }
        catch (JsonException) { rejected=true; }
        check(rejected && Open().Data.Stats()==ok.Next.Stats(),"无效备份无法覆盖日历");
        var plant = data;
        foreach (var task in week.Concat(data.Week(next)).Concat(data.Week(next.AddDays(7)))) plant=plant.Record(task,10);
        check(plant.Stats().Days==9 && plant.Rewarded.Length==9 && plant.Record(week[0],12).Rewarded.Length==9,
              "超过 7 天开花，同一天不重复触发");
        var clock = new ReminderClock();
        DateTime At(int hour,int min)=>monday.ToDateTime(new TimeOnly(hour,min));
        check(!clock.Check(data,At(17,59)).Any() && clock.Check(data,At(18,0)).Single().IsStart &&
              !clock.Check(data,At(18,0).AddSeconds(1)).Any(),"开始提醒只发送一次");
        clock.Check(data,At(18,29));
        var alerts=clock.Check(data,At(18,30)).ToArray();
        check(alerts.Length==2 && !alerts[0].IsStart && alerts[1].IsStart && data.Records.Length==0,
              "相邻日程同时提醒结束和开始，不自动完成");
        check(!new ReminderClock().Check(logged,At(18,0)).Any() &&
              !new ReminderClock().Check(data with { Reminders=false },At(18,0)).Any(),
              "已记录或关闭提醒时不弹出");
        var immediate = new ReminderClock();
        immediate.Check(CalendarData.Empty,At(18,0));
        check(immediate.Check(data,At(18,0).AddSeconds(20)).Single().IsStart &&
              !immediate.Check(data with { Motion=false },At(18,0).AddSeconds(21)).Any(),
              "在开始当分钟保存日程也能提醒，改偏好不重复");
        var later = data with { Items=[recurring with { StartMinute=1140 }] };
        immediate.Check(later,At(18,59));
        check(immediate.Check(later,At(19,0)).Single().IsStart,"当天改期后按新时间提醒");
        check(!immediate.Check(later,At(21,0)).Any(),"唤醒后不集中补发过时的结束提醒");
    }
}
