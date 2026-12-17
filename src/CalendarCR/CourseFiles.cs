using ExcelDataReader;
using Microsoft.VisualBasic.FileIO;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace CalendarCR;

public sealed record CourseSheet(string Name, string[][] Cells, int Header, bool Matrix)
{
    public Dictionary<(int Row, int Column), int> Spans { get; init; } = [];
    public string[] Labels => Cells[Header];
    public string Key => string.Join("\u001f", Labels);
    public static CourseSheet Detect(string name, string[][] rows)
    {
        int best = 0, score = -1;
        bool matrix = false;
        for (int i = 0; i < Math.Min(40, rows.Length); i++)
        {
            int days = rows[i].Count(x => Regex.IsMatch(x, @"^(星期|周|礼拜)[一二三四五六日天1-7]$"));
            int hits = CourseFiles.Match(rows[i]).Count(x => x >= 0);
            int rank = days >= 3 ? days + 10 : hits;
            if (rank > score) (score, best, matrix) = (rank, i, days >= 3);
        }
        return new(name, rows, best, matrix);
    }
    public override string ToString() => Name + (Matrix ? "  ·  周课表" : "  ·  明细");
}

public sealed record CourseRow(string Title, string Day, string Weeks, string Time, string Slots,
    string Room, string Teacher, string Code, string ClassName, string Note, string Origin)
{
    public string Color { get; init; } = "";
    public string Summary => $"{Title}　{Day}　{(Time.Length > 0 ? Time : Slots)}　{Weeks}";
}

public static class CourseFiles
{
    public static readonly string[] Fields = ["课程名称", "星期", "周次", "时间", "开始时间", "结束时间", "节次",
        "教室", "教师", "课程代码", "教学班", "备注"];
    private static readonly string[] Names = [
        "课程名称|课程名|课程|科目|名称|科目名称|标题|course|subject|title", "星期|星期几|上课星期|上课日|周几|weekday|day",
        "周次|上课周|上课周次|教学周|教学周次|周数|weeks|week", "时间|上课时间段|时间段|起止时间|time",
        "开始时间|起始时间|上课时间|开始|start", "结束时间|下课时间|结束|end", "节次|上课节次|节数|节|periods",
        "教室|上课地点|上课教室|地点|场地|room|location", "教师|任课教师|教师姓名|授课教师|老师|teacher",
        "课程代码|课程号|课程编号|code", "教学班|教学班号|班级|教学班名称|class", "备注|说明|note|notes"];
    public static int[] Match(string[] labels) => Names.Select(list => Array.FindIndex(labels, x =>
        list.Split('|').Contains(x.Trim().ToLowerInvariant()))).ToArray();

    public static CourseSheet[] Read(string path)
    {
        if (new FileInfo(path).Length > 24 * 1024 * 1024) throw new FormatException("文件超过 24 MB，请先精简课表。");
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        if (Path.GetExtension(path).ToLowerInvariant() is ".csv" or ".tsv" or ".txt")
        {
            var bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
            string text;
            try { text = new UTF8Encoding(false, true).GetString(bytes); }
            catch (DecoderFallbackException) { text = Encoding.GetEncoding(54936).GetString(bytes); }
            if (bytes.AsSpan().StartsWith(Encoding.Unicode.Preamble)) text = Encoding.Unicode.GetString(bytes);
            return [Delimited(text)];
        }
        var tables = new List<CourseSheet>();
        using var reader = ExcelReaderFactory.CreateReader(stream, new ExcelReaderConfiguration
        {
            FallbackEncoding = Encoding.GetEncoding(936)
        });
        int cells = 0;
        do
        {
            if (reader.FieldCount > 256 || tables.Count > 30) throw new FormatException("课表列数或工作表过多，请只保留课表区域。");
            var rows = new List<string[]>();
            while (reader.Read())
            {
                if ((cells += reader.FieldCount) > 500000 || rows.Count >= 10000) throw new FormatException("课表过大，请只保留上课明细。");
                var row = new string[reader.FieldCount];
                for (int i = 0; i < row.Length; i++)
                    row[i] = reader.GetValue(i) switch
                    {
                        DateTime d => d.ToString("HH:mm", CultureInfo.InvariantCulture),
                        TimeSpan t => t.ToString(@"hh\:mm"),
                        var v => Convert.ToString(v, CultureInfo.InvariantCulture)?.Trim() ?? ""
                    };
                rows.Add(row);
            }
            // 保留纵向合并格的末行，按首尾节次还原整段上课时间。
            var spans = new Dictionary<(int, int), int>();
            foreach (var merge in reader.MergeCells ?? [])
                if (merge.FromColumn == merge.ToColumn && merge.FromRow >= 0 && merge.ToRow < rows.Count &&
                    merge.FromColumn >= 0 && merge.FromColumn < reader.FieldCount)
                    spans[(merge.FromRow, merge.FromColumn)] = merge.ToRow;
            if (rows.Count > 0 && reader.FieldCount > 0)
                tables.Add(CourseSheet.Detect(reader.Name, rows.ToArray()) with { Spans = spans });
        } while (reader.NextResult());
        if (tables.Count == 0) throw new FormatException("没有可读取的工作表。");
        return tables.OrderByDescending(t => !t.Matrix && Match(t.Labels).Take(3).All(x => x >= 0)).ToArray();
    }

    public static CourseSheet Delimited(string text)
    {
        text = text.TrimStart('\uFEFF', '\n', '\r');
        var head = text.Split('\n', 2)[0];
        var delimiter = new[] { ",", "\t", ";" }.MaxBy(s => head.Count(c => c == s[0]))!;
        using var csv = new TextFieldParser(new StringReader(text));
        csv.SetDelimiters(delimiter);
        csv.HasFieldsEnclosedInQuotes = true;
        var rows = new List<string[]>();
        while (!csv.EndOfData)
        {
            var row = csv.ReadFields() ?? [];
            if (rows.Count >= 10000 || row.Length > 256) throw new FormatException("请只保留上课明细。");
            if (row.Length > 0) rows.Add(row);
        }
        if (rows.Count == 0) throw new FormatException("没有课程内容。");
        return CourseSheet.Detect("文本课表", rows.ToArray());
    }

    public static DateOnly? FirstMonday(IEnumerable<CourseSheet> sheets)
    {
        foreach (var sheet in sheets)
            foreach (var row in sheet.Cells.Take(6))
            {
                var m = Regex.Match(string.Join(" ", row), @"第\s*(1|一)\s*周(?:始于|周一|星期一|开始日期)[ ：:]*(\d{4}-\d{1,2}-\d{1,2})");
                if (m.Success && DateOnly.TryParse(m.Groups[2].Value, out var d) && d.DayOfWeek == DayOfWeek.Monday) return d;
            }
        return null;
    }

    public static List<CourseRow> Extract(CourseSheet table, int[] map, List<string> warnings)
    {
        var result = new List<CourseRow>();
        if (!table.Matrix && (map.Length != Fields.Length || map.Take(3).Any(i => i < 0) ||
            map[3] < 0 && (map[4] < 0 || map[5] < 0) && map[6] < 0))
            throw new FormatException("请匹配课程名称、星期、周次，并指定时间段、开始与结束时间或节次。");
        for (int r = table.Header + 1; r < table.Cells.Length; r++)
        {
            var row = table.Cells[r];
            if (row.All(string.IsNullOrWhiteSpace)) continue;
            string origin = $"{table.Name} 第 {r + 1} 行";
            if (table.Matrix)
            {
                if (row[0].Contains('休')) continue;
                if (!Regex.IsMatch(row[0], @"^第?\d"))
                {
                    warnings.Add($"{origin} 未排入日历，请核对备注或实践课。{string.Join(" ", row).Trim()}");
                    continue;
                }
                for (int c = 1; c < row.Length && c < table.Labels.Length; c++)
                {
                    if (!Regex.IsMatch(table.Labels[c], @"^(星期|周|礼拜)") || string.IsNullOrWhiteSpace(row[c])) continue;
                    string source = $"{origin} 第 {c + 1} 列";
                    string slots = row[0];
                    if (table.Spans.TryGetValue((r, c), out int endRow) && endRow > r)
                    {
                        var first = Regex.Match(row[0], @"\d+");
                        var last = Regex.Matches(table.Cells[endRow][0], @"\d+").LastOrDefault();
                        if (first.Success && last != null) slots = first.Value + "-" + last.Value;
                        else warnings.Add($"{source} 合并格的结束节次不明确，请核对。");
                    }
                    foreach (string cell in Regex.Split(row[c].Trim(), @"\r?\n\s*\r?\n"))
                    {
                        string[] lines = cell.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                        if (lines.Length == 0) continue;
                        var idx = Array.FindIndex(lines, 1, l => Regex.IsMatch(l, @"\d.*周|^(?:每|单|双)周$"));
                        string room = "", teacher = "", weeks = "";
                        if (idx > 0)
                        {
                            var split = lines[idx].Split('·', StringSplitOptions.TrimEntries);
                            weeks = split[^1];
                            room = split.Length > 1 ? split[0] : lines.ElementAtOrDefault(idx + 1) ?? "";
                            teacher = idx > 1 ? lines[1] : lines.ElementAtOrDefault(idx + 1)?.Replace("教师:", "").Trim() ?? "";
                        }
                        if (idx < 1 || lines.Length > 4) warnings.Add($"{source} 请核对原文　{cell}");
                        result.Add(new(lines[0], table.Labels[c], weeks, "", slots, room, teacher, "", "", "", source));
                    }
                }
                continue;
            }
            string Get(int i) => map[i] >= 0 && map[i] < row.Length ? row[map[i]].Trim() : "";
            string time = Get(3);
            if (time == "" && (Get(4) != "" || Get(5) != "")) time = Get(4) + "-" + Get(5);
            if (Get(0) == "" && Get(1) == "" && Get(2) == "")
            {
                warnings.Add($"{origin} 未匹配到课程，请核对。");
                continue;
            }
            result.Add(new(Get(0), Get(1), Get(2), time, Get(6), Get(7), Get(8), Get(9), Get(10), Get(11), origin));
        }
        return result;
    }
}
