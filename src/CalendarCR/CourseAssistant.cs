using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace CalendarCR;

public static class CourseAssistant
{
    public const string Header = "课程名称,星期,周次,开始时间,结束时间,节次,教室,教师,课程代码,教学班,备注";
    public static string Prompt()
    {
        using var reader = new StreamReader(typeof(CourseAssistant).Assembly.GetManifestResourceStream("CoursePrompt.md")!);
        return reader.ReadToEnd();
    }

    private sealed record Word(double X, double Y, double Height, string Text);

    // 先按星期标题划列，再按左侧节次匹配。识别结果始终交给用户核对。
    public static async Task<(List<CourseRow> Rows, string Text)> Scan(string path)
    {
        if (new FileInfo(path).Length > 24 * 1024 * 1024) throw new FormatException("图片不能超过 24 MB。");
        var lang = OcrEngine.AvailableRecognizerLanguages.FirstOrDefault(x => x.LanguageTag.StartsWith("zh"));
        var engine = lang == null ? null : OcrEngine.TryCreateFromLanguage(lang);
        if (engine == null) throw new FormatException("Windows 未提供中文 OCR。请安装中文基本输入与文字识别，或复制 AI 提示词配合截图整理。");
        using var stream = new InMemoryRandomAccessStream();
        using (var writer = new DataWriter(stream))
        {
            writer.WriteBytes(await File.ReadAllBytesAsync(path));
            await writer.StoreAsync();
            writer.DetachStream();
        }
        stream.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(stream);
        if (decoder.PixelWidth > OcrEngine.MaxImageDimension || decoder.PixelHeight > OcrEngine.MaxImageDimension)
            throw new FormatException("图片分辨率过大，请裁剪至课表区域。");
        double scale = Math.Min(1.8, (double)OcrEngine.MaxImageDimension / Math.Max(decoder.PixelWidth, decoder.PixelHeight));
        using var bitmap = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
            new BitmapTransform
            {
                ScaledWidth = (uint)(decoder.PixelWidth * scale),
                ScaledHeight = (uint)(decoder.PixelHeight * scale),
                InterpolationMode = BitmapInterpolationMode.Cubic
            }, ExifOrientationMode.RespectExifOrientation, ColorManagementMode.DoNotColorManage);
        var scan = await engine.RecognizeAsync(bitmap);
        var words = scan.Lines.SelectMany(l => l.Words).Select(w => new Word(w.BoundingRect.X + w.BoundingRect.Width / 2,
            w.BoundingRect.Y + w.BoundingRect.Height / 2, w.BoundingRect.Height, w.Text)).ToArray();
        var bands = new List<List<Word>>();
        // 横杠常被中文 OCR 识别为一个高度很小的「一」，按行高聚合后只在数字间替换。
        double lineHeight = words.Select(w => w.Height).Order().ElementAtOrDefault(words.Length / 2);
        foreach (var w in words.OrderBy(w => w.Y))
        {
            if (bands.Count == 0 || w.Y - bands[^1][0].Y > Math.Max(lineHeight, w.Height) * 0.60) bands.Add([]);
            bands[^1].Add(w);
        }
        string Join(IEnumerable<Word> group) => Regex.Replace(string.Concat(group.OrderBy(w => w.X).Select(w => w.Text)), @"(?<=\d)一(?=\d)", "-");
        var lines = bands.Select(Join).ToArray();
        var raw = string.Join("\n", lines);
        var head = bands.FirstOrDefault(b => Regex.Matches(Join(b), @"(?:星期|周)[一二三四五六日天]").Count >= 3);
        List<CourseRow> rows = [];
        if (head == null) return (rows, raw);
        var columns = new List<(string Day, double X)>();
        var sorted = head.OrderBy(x => x.X).ToList();
        string buffer = "";
        for (int i = 0; i < sorted.Count; i++)
        {
            buffer += sorted[i].Text;
            var day = Regex.Match(buffer, @"(?:星期|周)[一二三四五六日天]$");
            if (!day.Success) continue;
            columns.Add((day.Value, sorted[i].X));
            buffer = "";
        }
        if (columns.Count < 3) return (rows, raw);
        double width = (columns[^1].X - columns[0].X) / (columns.Count - 1);
        var labels = bands.Select(b => (Y: b[0].Y, Text: Join(b.Where(w => w.X < columns[0].X - width * 0.53))))
            .Where(l => l.Y > head[0].Y && Regex.IsMatch(l.Text, @"^第?\d{1,2}([-~～至]\d{1,2})?节?$")).ToArray();
        foreach (var col in columns)
        {
            var data = bands.Select(b => (Y: b[0].Y, Text: Join(b.Where(w => Math.Abs(w.X - col.X) < width * 0.49))))
                .Where(x => x.Y > head[0].Y && x.Text != "").ToList();
            for (int i = 0; i < data.Count; i++)
            {
                var m = Regex.Match(data[i].Text, @"第?\d+(?:[-~～,，]\d+)*(?:周(?:[（(][单双][)）])?|\[[单双]?周\])");
                if (!m.Success || labels.Length == 0 || i == 0) continue;
                var label = labels.MinBy(x => Math.Abs(x.Y - data[i].Y));
                var text = data.Skip(Math.Max(0, i - 2)).Take(Math.Min(i, 2)).Select(x => x.Text).ToArray();
                rows.Add(new(text[0], col.Day, m.Value, "", label.Text, "", text.ElementAtOrDefault(1) ?? "", "", "", "截图识别，请核对", "截图"));
            }
        }
        return (rows, raw);
    }
}
