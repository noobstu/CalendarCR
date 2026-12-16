namespace CalendarCR;

public sealed record Reminder(Schedule Task, bool IsStart)
{
    public string Message => IsStart ? $"现在开始  ·  {Task.Title}    {Task.TimeRange}"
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
        foreach (var s in data.On(date))
        {
            if (data.RecordFor(s) != null) continue;
            var start = date.ToDateTime(TimeOnly.MinValue).AddMinutes(s.StartMinute);
            var end = start.AddMinutes(s.Duration);
            if (start <= now && now < end && (!recent || start > previous || changed && now - start < TimeSpan.FromMinutes(1)) &&
                shown.Add((s.Id, date, s.StartMinute, true)))
                results.Add(new Reminder(s, true));
            if (recent && previous < end && end <= now && shown.Add((s.Id, date, s.EndMinute, false)))
                results.Add(new Reminder(s, false));
        }
        return results;
    }
}
