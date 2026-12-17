using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace CalendarCR;

// 用本地浮动时间导出每次真实上课日期，保留停课、补课和不规则周次。
public static class CourseCalendar
{
    public static string Export(IEnumerable<Schedule> courses)
    {
        static string Escape(string text) => text.Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,")
            .Replace("\r", "").Replace("\n", "\\n");
        var output = new StringBuilder("BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//CalendarCR//School//ZH\r\n");
        void Line(string line)
        {
            int bytes = 0;
            foreach (var symbol in line.EnumerateRunes())
            {
                if (bytes + symbol.Utf8SequenceLength > 75) { output.Append("\r\n "); bytes = 1; }
                output.Append(symbol.ToString());
                bytes += symbol.Utf8SequenceLength;
            }
            output.Append("\r\n");
        }
        foreach (var s in courses)
        {
            string Stamp(int minute) => $"{s.Date:yyyyMMdd}T{minute / 60:00}{minute % 60:00}00";
            Line("BEGIN:VEVENT");
            Line($"UID:{s.Id:N}-{s.Date:yyyyMMdd}@calendarcr");
            Line($"DTSTAMP:{DateTime.UtcNow:yyyyMMddTHHmmss}Z");
            Line("DTSTART:" + Stamp(s.StartMinute));
            Line("DTEND:" + Stamp(s.EndMinute));
            Line("SUMMARY:" + Escape(s.Title));
            if (s.Course is Lesson c)
            {
                Line("LOCATION:" + Escape(c.Room));
                Line("DESCRIPTION:" + Escape(c.Note));
                Line("X-CALENDARCR-TEACHER:" + Escape(c.Teacher));
                Line("X-CALENDARCR-CODE:" + Escape(c.Code));
                Line("X-CALENDARCR-CLASS:" + Escape(c.ClassName));
            }
            Line("END:VEVENT");
        }
        return output.Append("END:VCALENDAR\r\n").ToString();
    }

    private static DateTime ParseMoment(string key, string text)
    {
        var value = text.TrimEnd('Z');
        if (!DateTime.TryParseExact(value, ["yyyyMMdd'T'HHmmss", "yyyyMMdd'T'HHmm", "yyyyMMdd"],
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) throw new FormatException("日期格式无法识别。");
        if (text.EndsWith('Z')) return DateTime.SpecifyKind(d, DateTimeKind.Utc).ToLocalTime();
        var zone = Regex.Match(key, @"TZID=([^;]+)", RegexOptions.IgnoreCase);
        if (zone.Success)
            return TimeZoneInfo.ConvertTime(d, TimeZoneInfo.FindSystemTimeZoneById(zone.Groups[1].Value.Trim('"')), TimeZoneInfo.Local);
        return d;
    }

    public static List<CourseRow> Read(string text, Term term, List<string> warnings)
    {
        List<CourseRow> rows = [];
        var lines = Regex.Replace(text, @"\r?\n[ \t]", "").Replace("\r", "");
        var names = new[] { "MO", "TU", "WE", "TH", "FR", "SA", "SU" };
        var blocks = lines.Split("BEGIN:VEVENT\n", StringSplitOptions.None).Skip(1);
        foreach (string block in blocks)
        {
            var fields = block.Split("END:VEVENT")[0].Split("BEGIN:VALARM")[0].Split('\n')
                .Select(l => l.Split(':', 2)).Where(p => p.Length == 2).ToArray();
            IEnumerable<string[]> All(string key) => fields.Where(p => p[0].Split(';')[0].Equals(key, StringComparison.OrdinalIgnoreCase));
            string Get(string key) => Regex.Replace(All(key).FirstOrDefault()?[1] ?? "", @"\\(.)",
                m => m.Groups[1].Value is "n" or "N" ? "\n" : m.Groups[1].Value);
            string title = Get("SUMMARY");
            try
            {
                if (Get("STATUS") == "CANCELLED") { warnings.Add($"{title} 已取消，请核对原系列。"); continue; }
                if (All("RECURRENCE-ID").Any() || All("RDATE").Any() || All("EXRULE").Any())
                    throw new FormatException("含例外规则，请核对原系列并手动调整。");
                var from = All("DTSTART").FirstOrDefault();
                var to = All("DTEND").FirstOrDefault();
                if (from == null || to == null || !from[1].Contains('T')) throw new FormatException("需提供具体起止时间。");
                var start = ParseMoment(from[0], from[1]);
                var end = ParseMoment(to[0], to[1]);
                if (end <= start || end.Date != start.Date) throw new FormatException("不支持跨天安排。");
                var first = DateOnly.FromDateTime(start);
                var stop = term.Day(term.Weeks, 7);
                var exceptions = All("EXDATE").SelectMany(x => x[1].Split(',').Select(d => DateOnly.FromDateTime(ParseMoment(x[0], d)))).ToHashSet();
                var days = new HashSet<int> { TeachingWeeks.DayNumber(((int)first.DayOfWeek == 0 ? 7 : (int)first.DayOfWeek).ToString()) };
                int count = 1, interval = 1;
                string rule = Get("RRULE");
                if (rule != "")
                {
                    var options = rule.Split(';').Select(x => x.Split('=', 2)).Where(p => p.Length == 2).ToDictionary(p => p[0], p => p[1]);
                    if (options.GetValueOrDefault("FREQ") != "WEEKLY" || options.Keys.Any(x => x is not ("FREQ" or "INTERVAL" or "UNTIL" or "COUNT" or "BYDAY" or "WKST"))
                        || options.GetValueOrDefault("WKST", "MO") != "MO") throw new FormatException("仅支持从周一计周的每周规则。");
                    if (!int.TryParse(options.GetValueOrDefault("INTERVAL", "1"), out interval) || interval < 1 ||
                        !int.TryParse(options.GetValueOrDefault("COUNT", "2147483647"), out count) || count < 1)
                        throw new FormatException("重复次数无效。");
                    if (options.TryGetValue("BYDAY", out string? list))
                        days = list.Split(',').Select(x => Array.IndexOf(names, x) + 1).ToHashSet();
                    if (days.Contains(0)) throw new FormatException("星期无效。");
                    if (options.TryGetValue("UNTIL", out string? until))
                    {
                        var expiry = ParseMoment("", until);
                        var limit = DateOnly.FromDateTime(expiry);
                        if (until.Contains('T') && expiry.TimeOfDay < start.TimeOfDay) limit = limit.AddDays(-1);
                        if (limit < stop) stop = limit;
                    }
                }
                if (stop.DayNumber - first.DayNumber > 36600) throw new FormatException("起始日期距离所选学期过远。");
                int before = rows.Count;
                for (int n = first.DayNumber; n <= stop.DayNumber && count > 0; n++)
                {
                    var date = DateOnly.FromDayNumber(n);
                    int day = n % 7 + 1;
                    if (!days.Contains(day) || (n - Schedule.Monday(first).DayNumber) / 7 % interval != 0) continue;
                    count--;
                    if (exceptions.Contains(date) || !term.Contains(date)) continue;
                    rows.Add(new(title, "周" + "一二三四五六日"[day - 1], term.Week(date).ToString(), $"{start:HH:mm}-{end:HH:mm}",
                        "", Get("LOCATION"), Get("X-CALENDARCR-TEACHER"), Get("X-CALENDARCR-CODE"), Get("X-CALENDARCR-CLASS"), Get("DESCRIPTION"), "ICS"));
                    if (rows.Count > 5000) throw new InvalidDataException("日历超过 5000 个时段。");
                }
                if (rows.Count == before) warnings.Add($"{title} 未在学期范围内排课。");
            }
            catch (Exception ex) when (ex is FormatException or ArgumentException or TimeZoneNotFoundException or InvalidTimeZoneException)
            { warnings.Add($"{title} 已略过　{ex.Message}"); }
        }
        return rows;
    }
}
