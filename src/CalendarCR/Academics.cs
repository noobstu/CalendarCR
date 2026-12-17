using System.Globalization;
using System.Text.RegularExpressions;

namespace CalendarCR;

public sealed record Period(int Start, int End)
{
    public static int? ParseTime(string text) =>
        TimeOnly.TryParseExact(text.Trim().Replace('：', ':'), "H:mm", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var time) ? time.Hour * 60 + time.Minute : null;
    public override string ToString() => $"{Schedule.Clock(Start)}-{Schedule.Clock(End)}";

    public static Period Parse(string text)
    {
        var pair = Regex.Split(text.Trim(), @"\s*[-—–~～至]\s*");
        if (pair.Length != 2 || ParseTime(pair[0]) is not int a ||
            ParseTime(pair[1]) is not int b || a >= b)
            throw new FormatException($"时间「{text}」无效，应为 08:00-09:40，同一天内结束。");
        return new Period(a, b);
    }

    public static Period[] Example() => "08:00-08:45 08:55-09:40 10:00-10:45 10:55-11:40 12:00-12:45 12:55-13:40 14:00-14:45 14:55-15:40 16:00-16:45 16:55-17:40 18:00-18:45 18:55-19:40"
        .Split(' ').Select(Parse).ToArray();
}

public sealed record Term(Guid Id, string Name, DateOnly Monday, int Weeks, Period[] Periods)
{
    public bool Track { get; init; }
    public bool Pending { get; init; }
    public int Lead { get; init; } = 15;
    public Guid? GoalId { get; init; }
    // 没有对应项表示沿用学期设置，有键但值为空表示明确选择了未归类。
    public Dictionary<string, Guid?> CourseGoals { get; init; } = new();
    public static string CourseKey(string title) =>
        Regex.Replace(title.Normalize(System.Text.NormalizationForm.FormKC).Trim(), @"\s+", " ").ToUpperInvariant();
    public Guid? GoalFor(string title) => CourseGoals.GetValueOrDefault(CourseKey(title), GoalId);
    public int Week(DateOnly date) => date < Monday ? 0 : (date.DayNumber - Monday.DayNumber) / 7 + 1;
    public bool Contains(DateOnly date) => Week(date) >= 1 && Week(date) <= Weeks;
    public DateOnly Day(int week, int day) => Monday.AddDays(7 * (week - 1) + day - 1);
    public override string ToString() => Name;

    public string? Validate()
    {
        if (Id == Guid.Empty || string.IsNullOrWhiteSpace(Name) || Monday.DayOfWeek != DayOfWeek.Monday ||
            Weeks is < 1 or > 53 || Monday.DayNumber + Weeks * 7 > DateOnly.MaxValue.DayNumber + 1)
            return "请检查学期名称、第一周的周一和总周数（1–53）。";
        if (Lead is < -1 or > 180 || Periods == null || Periods.Length is < 1 or > 40)
            return "请设置 1–40 个节次和有效的提醒提前量。";
        int previous = 0;
        foreach (var p in Periods)
        {
            if (p == null || p.Start < previous || p.End <= p.Start || p.End >= 1440)
                return "各节次须按时间先后排列，不可重叠或跨天。";
            previous = p.End;
        }
        return null;
    }
}

public sealed record Lesson(Guid TermId, Guid BatchId, string Source, string Code, string ClassName,
    string Room, string Teacher, string Note, string Color)
{
    public bool GoalOverride { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string Details => string.Join("  ·  ", new[] { Room, Teacher, Code, ClassName, Note }
        .Where(x => !string.IsNullOrWhiteSpace(x)));
    public static readonly string[] Palette = ["#6794FA", "#42BFAF", "#A88AEC", "#E4A149", "#E67E97", "#56B7D8", "#99BD59", "#BD82D4"];
    public static string AutoColor(string title) => Palette[title.Aggregate(0, (h, c) => (h * 31 + c) % Palette.Length)];
}

// 教学周从校历第一周的周一开始计数，跨年也不重置。
public static class TeachingWeeks
{
    public static int[] Parse(string value, int count)
    {
        string text = Regex.Replace(value.Normalize(System.Text.NormalizationForm.FormKC), @"\s+", "")
            .Replace("至", "-").Replace('~', '-').Replace('—', '-').Replace('–', '-')
            .Replace('、', ',').Replace(';', ',').Replace('[', '(').Replace(']', ')');
        if (text is "每周" or "全部" or "单周" or "双周")
            text = "1-" + count + (text is "单周" or "双周" ? text : "");
        var result = new SortedSet<int>();
        foreach (var part in text.Split(','))
        {
            var match = Regex.Match(part, @"^第?(\d{1,2})(?:周)?(?:-第?(\d{1,2}))?(?:周)?(?:\((单|双)?周?\)|(单|双)周?)?$");
            if (!match.Success) throw new FormatException($"无法识别周次「{value}」，可填 1-6,9-12 或 3-18[单周]。");
            int first = int.Parse(match.Groups[1].Value);
            int last = match.Groups[2].Success ? int.Parse(match.Groups[2].Value) : first;
            string parity = match.Groups[3].Value + match.Groups[4].Value;
            if (first < 1 || last < first || last > count)
                throw new FormatException($"周次「{part}」超出此学期的 1–{count} 周或顺序错误。");
            for (int i = first; i <= last; i++)
                if (parity.Length == 0 || i % 2 == (parity == "单" ? 1 : 0)) result.Add(i);
        }
        if (result.Count == 0) throw new FormatException("没有有效的上课周次。");
        return result.ToArray();
    }

    public static string Format(IEnumerable<int> numbers)
    {
        var a = numbers.Distinct().Order().ToArray();
        List<string> ranges = [];
        for (int i = 0; i < a.Length; i++)
        {
            int start = a[i];
            while (i + 1 < a.Length && a[i + 1] == a[i] + 1) i++;
            ranges.Add(start == a[i] ? start.ToString() : $"{start}-{a[i]}");
        }
        return string.Join(",", ranges);
    }

    public static int DayNumber(string text)
    {
        var m = Regex.Match(text.Trim(), @"^(?:周|星期|礼拜)?([一二三四五六日天1-7])$");
        if (!m.Success) throw new FormatException($"星期「{text}」无效。");
        string s = m.Groups[1].Value;
        return int.TryParse(s, out int n) ? n : "一二三四五六日".IndexOf(s.Replace("天", "日"), StringComparison.Ordinal) + 1;
    }

    public static Period ResolvePeriod(string value, Term term)
    {
        var m = Regex.Match(value.Trim(), @"^第?(\d{1,2})(?:\s*[-~～—–至]\s*(\d{1,2}))?节?$");
        if (!m.Success) throw new FormatException($"节次「{value}」无效。");
        int first = int.Parse(m.Groups[1].Value);
        int last = m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : first;
        if (first < 1 || first > last || last > term.Periods.Length)
            throw new FormatException($"请在作息表中补齐第 {value} 的时间。");
        return new(term.Periods[first - 1].Start, term.Periods[last - 1].End);
    }
}
