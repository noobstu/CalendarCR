using System.Windows;
using System.Windows.Media;

namespace CalendarCR;

// 主题定义基础色。控件通过资源名称取色，切换主题时所有窗口一起更新。
public sealed record ThemePalette(string Id, string Name, string Frame, string Surface, string Input,
    string Ink, string Muted, string Accent, string Event, bool Dark)
{
    public static readonly ThemePalette[] Presets =
    [
        new("Graphite", "石墨", "#15171D", "#20232B", "#2D313C", "#EDF0F8", "#ADB5C7", "#4765DF", "#53D4BF", true),
        new("Midnight", "夜蓝", "#101626", "#192238", "#25314B", "#ECF1FF", "#A2B1D0", "#927BFA", "#73A7FF", true),
        new("Snow", "云白", "#EDEFF4", "#FFFFFF", "#F5F6FA", "#202639", "#616C81", "#3564D1", "#09887E", false),
        new("Linen", "暖砂", "#EDE6DC", "#FFFBF3", "#F6F0E6", "#382F2B", "#76685C", "#AB532D", "#70804A", false)
    ];

    public static ThemePalette For(Appearance value) => Presets.First(p => p.Id == value.Theme);

    public static Color Parse(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    private static Color Mix(Color a, Color b, double weight)
    {
        byte Channel(byte x, byte y) => (byte)Math.Round(x + (y - x) * weight);
        return Color.FromRgb(Channel(a.R, b.R), Channel(a.G, b.G), Channel(a.B, b.B));
    }

    private static double Luminance(Color c)
    {
        double Linear(byte v) => v <= 10 ? v / 3294.6 : Math.Pow((v / 255.0 + 0.055) / 1.055, 2.4);
        return 0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B);
    }

    // 保留用户选择的色相，必要时提高文字与底色的对比度。
    private static Color Readable(Color text, Color background, Color fallback)
    {
        double bg = Luminance(background) + 0.05;
        for (int i = 0; i <= 10; i++)
        {
            var candidate = Mix(text, fallback, i / 10.0);
            double fg = Luminance(candidate) + 0.05;
            if (Math.Max(bg, fg) / Math.Min(bg, fg) >= 4.5) return candidate;
        }
        return fallback;
    }

    public static void ApplyBlockColor(FrameworkElement block, string hex)
    {
        var background = ((SolidColorBrush)Application.Current.FindResource("Surface")).Color;
        var ink = ((SolidColorBrush)Application.Current.FindResource("Ink")).Color;
        var color = Parse(hex);
        var fill = Mix(background, color, 0.20);
        block.Resources["Event"] = new SolidColorBrush(fill);
        block.Resources["EventStripe"] = new SolidColorBrush(color);
        block.Resources["EventEdge"] = new SolidColorBrush(Readable(color, fill, ink));
        block.Resources["EventInk"] = new SolidColorBrush(Readable(Mix(color, ink, 0.55), fill, ink));
    }

    public void Apply(Appearance value)
    {
        var resources = Application.Current.Resources;
        void Set(string name, Color color)
        {
            if (resources[name] is SolidColorBrush old && old.Color == color) return;
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            resources[name] = brush;
        }
        var surface = Parse(Surface);
        var ink = Parse(Ink);
        var accent = Parse(value.Accent ?? Accent);
        var schedule = Parse(value.EventColor ?? Event);
        var eventBase = Mix(surface, schedule, Dark ? 0.19 : 0.14);
        var strength = value.GridStrength / 100.0;
        Set("Frame", Parse(Frame));
        Set("Surface", surface);
        Set("Input", Parse(Input));
        Set("Ink", ink);
        Set("Muted", Parse(Muted));
        Set("Stroke", Mix(surface, ink, 0.18));
        Set("Divider", Mix(surface, ink, 0.105));
        Set("Line", Mix(surface, ink, 0.115 * strength));
        Set("FaintLine", Mix(surface, ink, 0.062 * strength));
        Set("Accent", accent);
        Set("OnAccent", Luminance(accent) > 0.179 ? Colors.Black : Colors.White);
        Set("AccentInk", Readable(accent, surface, ink));
        Set("Tint", Mix(surface, accent, 0.16));
        Set("Today", Color.FromArgb(30, accent.R, accent.G, accent.B));
        var weekend = Parse(Dark ? "#C2A4FA" : "#7646A7");
        var header = Mix(surface, weekend, Dark ? 0.14 : 0.10);
        byte opacity = (byte)(value.Background != null && value.Opacity > 0 ? 44 : Dark ? 26 : 20);
        Set("Weekend", value.Weekends ? Color.FromArgb(opacity, weekend.R, weekend.G, weekend.B) : Colors.Transparent);
        Set("WeekendHeader", header);
        Set("WeekendInk", Readable(weekend, header, ink));
        Set("WeekendLine", Mix(surface, weekend, 0.50));
        Set("Event", eventBase);
        Set("EventStripe", schedule);
        Set("EventEdge", Readable(schedule, eventBase, ink));
        Set("EventInk", Readable(Mix(schedule, ink, 0.50), eventBase, ink));
        Set("Hover", Mix(surface, accent, 0.24));
        Set("HoverInk", Readable(accent, Mix(surface, accent, 0.24), ink));
        Set("Danger", Parse(Dark ? "#FF7588" : "#C4334B"));
        Set("Gold", Parse(Dark ? "#E8B869" : "#A8650C"));
        Set("GoldWash", Parse(Dark ? "#26E8B869" : "#2BE5AC4A"));
    }
}
