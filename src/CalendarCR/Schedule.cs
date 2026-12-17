using System.Text.Json.Serialization;

namespace CalendarCR;

// 一天的零点是第 0 分钟。用整数分钟计算，不受夏令时或时区转换影响。
public sealed record Schedule(Guid Id, string Title, DateOnly Date, int StartMinute, int Duration)
{
    public Guid? GoalId { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? BlockColor { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Lesson? Course { get; init; }
    // 同一组规则、分段与例外共享 SeriesId。第 0 位是周一，零表示单次。
    public Guid? SeriesId { get; init; }
    public int Weekdays { get; init; }
    public DateOnly? StopBefore { get; init; }
    public DateOnly[]? Excluded { get; init; }

    public static int DayBit(DateOnly date) => 1 << (((int)date.DayOfWeek + 6) % 7);
    public bool Occurs(DateOnly date) => Weekdays == 0 ? date == Date :
        date >= Date && (StopBefore == null || date < StopBefore) &&
        (Weekdays & DayBit(date)) != 0 && Excluded?.Contains(date) != true;

    public DateOnly? FirstOccurrence()
    {
        for (var day = Date; CanShowWeek(day) && !(StopBefore <= day); day = day.AddDays(1))
            if (Occurs(day)) return day;
        return null;
    }

    // 两个周期都是七天，只需找共同的星期，再跳过明确排除的日期。
    public DateOnly? Collision(Schedule other)
    {
        if (StartMinute >= other.EndMinute || other.StartMinute >= EndMinute) return null;
        if (Weekdays == 0) return other.Occurs(Date) ? Date : null;
        if (other.Weekdays == 0) return Occurs(other.Date) ? other.Date : null;
        int shared = Weekdays & other.Weekdays;
        if (shared == 0) return null;
        int first = Math.Max(Date.DayNumber, other.Date.DayNumber);
        int last = Math.Min(StopBefore?.DayNumber ?? DateOnly.MaxValue.DayNumber + 1,
                            other.StopBefore?.DayNumber ?? DateOnly.MaxValue.DayNumber + 1);
        for (int n = first; n < last; n++)
        {
            var date = DateOnly.FromDayNumber(n);
            if ((shared & DayBit(date)) != 0 && Occurs(date) && other.Occurs(date)) return date;
        }
        return null;
    }

    [JsonIgnore]
    public int EndMinute => StartMinute + Duration;

    [JsonIgnore]
    public string TimeRange => $"{Clock(StartMinute)}–{Clock(EndMinute)}";

    public static string Clock(int minutes) => $"{minutes / 60:00}:{minutes % 60:00}";

    public static DateOnly Monday(DateOnly date) =>
        date.AddDays(-(((int)date.DayOfWeek + 6) % 7));

    // 屏幕需要显示完整的七天，最后一周的周日也必须是有效日期。
    public static bool CanShowWeek(DateOnly date) =>
        Monday(date).DayNumber <= DateOnly.MaxValue.DayNumber - 6;

    public string? Validate(IEnumerable<Schedule> others)
    {
        if (string.IsNullOrWhiteSpace(Title))
            return "请填写日程标题。";
        if (BlockColor != null && !Appearance.ValidColor(BlockColor))
            return "时间块颜色应为 # 和六位十六进制数字。";
        if (!CanShowWeek(Date))
            return "日期超出周历可显示的范围。";
        if (StartMinute is < 0 or >= 1440)
            return "开始时间应在 00:00 到 23:59 之间。";
        if (Duration <= 0)
            return "持续分钟数必须是正整数。";
        if (Duration >= 1440 - StartMinute)
            return "日程必须在当天结束，请缩短时长或提前开始。";

        // 两个区间只有在彼此的开始时间都早于对方的结束时间时才重叠。
        var conflict = others.FirstOrDefault(item => Collision(item) != null);
        return conflict == null ? null : $"与「{conflict.Title}」{conflict.TimeRange} 重叠，请调整时间。";
    }
}
