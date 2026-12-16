using System.Globalization;
using System.Text.Json.Serialization;

namespace CalendarCR;

// 两个端点都是从零点算起的分钟数。24:00 只用作显示范围的结束边界。
public sealed record DayRange([property: JsonRequired] int StartMinute, [property: JsonRequired] int EndMinute)
{
    public const int Noon = 12 * 60;
    public const int SlotMinutes = 30;
    public static DayRange Default { get; } = new(7 * 60, 23 * 60);
    public static DayRange FullDay { get; } = new(0, 1440);

    [JsonIgnore]
    public bool IsValid => StartMinute >= 0 && StartMinute < EndMinute && EndMinute <= 1440;

    public static DayRange? Parse(string start, string end)
    {
        static int ReadTime(string text)
        {
            text = text.Trim().Replace('：', ':');
            if (text == "24:00") return 1440;
            return TimeOnly.TryParseExact(text, "H:mm", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var time) ? time.Hour * 60 + time.Minute : -1;
        }

        var range = new DayRange(ReadTime(start), ReadTime(end));
        return range.IsValid ? range : null;
    }

    public bool Intersects(Schedule item) => item.StartMinute < EndMinute && item.EndMinute > StartMinute;

    // 将显示范围映射到整个可用高度。超出边界的部分截在顶端或底端。
    public double Position(double minute, double height) =>
        height * (Math.Clamp(minute, StartMinute, EndMinute) - StartMinute) / (EndMinute - StartMinute);

    // 悬浮和点击使用同一个半小时格。只保留光标所在的连续空闲部分。
    public DayRange? FreeSlot(double y, double height, IEnumerable<Schedule> dayItems)
    {
        if (height <= 0 || y < 0 || y >= height) return null;
        int minute = StartMinute + (int)Math.Floor(y / height * (EndMinute - StartMinute) + 1e-8);
        if (minute >= 1439) return null; // 日程最晚只能在当天 23:59 结束。
        int boundary = minute / SlotMinutes * SlotMinutes;
        int start = Math.Max(boundary, StartMinute);
        int end = Math.Min(boundary + SlotMinutes, Math.Min(EndMinute, 1439));
        foreach (var item in dayItems)
        {
            if (item.EndMinute <= minute) start = Math.Max(start, item.EndMinute);
            else if (item.StartMinute > minute) end = Math.Min(end, item.StartMinute);
            else return null;
        }
        return new DayRange(start, end);
    }

    // 保留秒的小数部分，以免红线只在整分时跳动。
    public double? CurrentTimeY(DateOnly monday, DateTime now, double height)
    {
        double minute = now.TimeOfDay.TotalMinutes;
        if (Schedule.Monday(DateOnly.FromDateTime(now)) != monday ||
            minute < StartMinute || minute >= EndMinute) return null;
        return Position(minute, height);
    }

    // 首尾时间始终可见。小窗口里减少中间刻度，留出文字高度。
    public IEnumerable<int> Labels(double height)
    {
        yield return StartMinute;
        double minGap = 21 * (EndMinute - StartMinute) / height;
        int step = new[] { 1, 5, 10, 15, 30, 60, 120, 180, 240, 360, 720, 1440 }
            .FirstOrDefault(interval => interval >= minGap, 1440);
        for (int minute = (StartMinute / step + 1) * step; minute < EndMinute; minute += step)
        {
            if (minute - StartMinute >= minGap && EndMinute - minute >= minGap)
                yield return minute;
        }
        yield return EndMinute;
    }
}
