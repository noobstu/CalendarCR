namespace CalendarCR;

public sealed record Reminder(Schedule Task, bool IsStart, int Advance = 0)
{
    public string Message => Task.Course is Lesson c
        ? $"{(Advance>0 ? $"还有 {Advance} 分钟上课" : "现在上课")}  ·  {Task.Title}　{Task.TimeRange}　{c.Room}"
        : IsStart ? $"现在开始  ·  {Task.Title}    {Task.TimeRange}"
        : $"时间到了  ·  {Task.Title}    可以记录实际投入了";
}

// 只检查经过的时间段。冷启动或睡眠唤醒时不集中弹出旧提醒。
public sealed class ReminderClock
{
    private DateTime? last;
    private CalendarData? lastData;
    private readonly HashSet<(Guid Id, DateOnly Date, int Minute, bool Start)> shown = [];

    public IEnumerable<Reminder> Check(CalendarData data, DateTime now)
    {
        var date = DateOnly.FromDateTime(now);
        var previous = last;
        bool changed = !ReferenceEquals(lastData, data);
        lastData = data;
        last = now;
        if (!data.Reminders) return [];
        if (!changed && previous.HasValue && (previous.Value.Date == now.Date && previous.Value.Hour == now.Hour &&
            previous.Value.Minute == now.Minute)) return [];
        shown.RemoveWhere(k => k.Date < date);
        var results = new List<Reminder>();
        bool recent = previous != null && previous < now && now - previous.Value <= TimeSpan.FromMinutes(2);
        var events=data.On(date);
        if (date<DateOnly.MaxValue && now.Hour>=21)
            events=events.Concat(data.On(date.AddDays(1)).Where(x=>x.Course!=null));
        foreach (var s in events)
        {
            if (data.RecordFor(s) != null) continue;
            var start = s.Date.ToDateTime(TimeOnly.MinValue).AddMinutes(s.StartMinute);
            var end = start.AddMinutes(s.Duration);
            if (data.TermFor(s) is Term term)
            {
                if (term.Lead<0) continue;
                var alarm=start.AddMinutes(-term.Lead);
                if (now>=alarm && now<start.AddMinutes(1) &&
                    shown.Add((s.Id,s.Date,s.StartMinute,true)))
                    results.Add(new Reminder(s,true,Math.Max(0,(int)Math.Ceiling((start-now).TotalMinutes))));
                continue;
            }
            if (start <= now && now < end && (!recent || start > previous || changed && now - start < TimeSpan.FromMinutes(1)) &&
                shown.Add((s.Id, date, s.StartMinute, true)))
                results.Add(new Reminder(s, true));
            if (recent && previous < end && end <= now && shown.Add((s.Id, date, s.EndMinute, false)))
                results.Add(new Reminder(s, false));
        }
        return results;
    }
}
