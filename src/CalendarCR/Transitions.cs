using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace CalendarCR;

// 只移动内容的绘制位置，不改变日历网格的计算尺寸。
internal static class Transitions
{
    public static bool Enabled { get; set; } = true;
    private static bool Allowed => Enabled && SystemParameters.ClientAreaAnimation && SystemParameters.UIEffects;

    private static DoubleAnimation Ease(double from, double to, int milliseconds) =>
        new(from, to, TimeSpan.FromMilliseconds(milliseconds))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop
        };

    public static void Enter(UIElement view, double x = 0, double y = 0, int duration = 195)
    {
        view.BeginAnimation(UIElement.OpacityProperty, null);
        view.RenderTransform = Transform.Identity;
        if (!Allowed || !view.IsVisible) return;
        var offset = new TranslateTransform();
        view.RenderTransform = offset;
        if (x != 0) offset.BeginAnimation(TranslateTransform.XProperty, Ease(x, 0, duration));
        if (y != 0) offset.BeginAnimation(TranslateTransform.YProperty, Ease(y, 0, duration));
        view.BeginAnimation(UIElement.OpacityProperty, Ease(0.24, 1, duration));
    }

    public static void Exit(UIElement view, Action done)
    {
        if (!Allowed || !view.IsVisible) { done(); return; }
        var offset = new TranslateTransform();
        view.RenderTransform = offset;
        offset.BeginAnimation(TranslateTransform.XProperty, Ease(0, -22, 125));
        var fade = Ease(view.Opacity, 0, 125);
        fade.Completed += (_, _) => done();
        view.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    public static void OnOpen(Window window)
    {
        window.Loaded += (_, _) => Enter((UIElement)window.Content, y: 9);
    }

    public static void SlideSwitch(CheckBox control)
    {
        if (!Allowed || !control.IsVisible ||
            control.Template.FindName("Dot", control) is not UIElement thumb) return;
        var offset = new TranslateTransform();
        thumb.RenderTransform = offset;
        offset.BeginAnimation(TranslateTransform.XProperty, Ease(control.IsChecked == true ? -14 : 14, 0, 155));
    }
}
