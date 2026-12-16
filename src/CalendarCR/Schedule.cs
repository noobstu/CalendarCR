using System.Text.Json.Serialization;

namespace CalendarCR;

// 一天的零点是第 0 分钟。用整数分钟计算，不受夏令时或时区转换影响。
public sealed record Schedule(Guid Id, string Title, DateOnly Date, int StartMinute, int Duration)
{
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
        if (!CanShowWeek(Date))
            return "日期超出周历可显示的范围。";
        if (StartMinute is < 0 or >= 1440)
            return "开始时间应在 00:00 到 23:59 之间。";
        if (Duration <= 0)
            return "持续分钟数必须是正整数。";
        if (Duration >= 1440 - StartMinute)
            return "日程必须在当天结束，请缩短时长或提前开始。";

        // 两个区间只有在彼此的开始时间都早于对方的结束时间时才重叠。
        var conflict = others.FirstOrDefault(item =>
            item.Date == Date && StartMinute < item.EndMinute && item.StartMinute < EndMinute);
        return conflict == null ? null : $"与「{conflict.Title}」{conflict.TimeRange} 重叠，请调整时间。";
    }
}
