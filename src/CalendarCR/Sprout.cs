using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace CalendarCR;

public sealed class Sprout : FrameworkElement
{
    private int days;
    public void Display(int count, bool animate = false)
    {
        days = count;
        ToolTip = $"累计投入 {count} 天，7 天开花";
        InvalidateVisual();
        if (!animate || !SystemParameters.ClientAreaAnimation || !SystemParameters.UIEffects) return;
        var scale = new ScaleTransform();
        RenderTransformOrigin = new Point(0.5, 0.9);
        RenderTransform = scale;
        var grow = new DoubleAnimation(0.65, 1, TimeSpan.FromMilliseconds(650))
            { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut } };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var green = new SolidColorBrush(Color.FromRgb(63, 176, 124));
        var gold = new SolidColorBrush(Color.FromRgb(230, 154, 75));
        dc.DrawRoundedRectangle(gold, null, new Rect(11, 28, 14, 6), 2, 2);
        dc.DrawRoundedRectangle(gold, null, new Rect(9, 26, 18, 3), 1, 1);
        int leaves = Math.Min(days, 7);
        dc.DrawLine(new Pen(green, 2), new Point(18, 26), new Point(18, 23 - leaves * 2.2));
        for (int i = 0; i < leaves; i++)
        {
            bool left = i % 2 == 0;
            var point = new Point(left ? 13 : 23, 21 - i * 2.15);
            dc.PushTransform(new RotateTransform(left ? 26 : -26, point.X, point.Y));
            dc.DrawEllipse(left ? green : Brushes.YellowGreen, null, point, 6, 2.45);
            dc.Pop();
        }
        if (days < 7) return;
        for (int i = 0; i < 5; i++)
        {
            dc.PushTransform(new RotateTransform(i * 72, 18, 6));
            dc.DrawEllipse(Brushes.LightCoral, null, new Point(18, 3), 2.3, 2.9);
            dc.Pop();
        }
        dc.DrawEllipse(Brushes.Gold, null, new Point(18, 6), 2, 2);
    }
}
