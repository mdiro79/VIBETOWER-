using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace VibeTower;

internal static class UiMotion
{
    private static bool reduced;
    public static event Action? PreferenceChanged;

    public static bool Reduced
    {
        get => reduced;
        set
        {
            if (reduced == value) return;
            reduced = value;
            PreferenceChanged?.Invoke();
        }
    }
    public static bool Enabled => !Reduced && SystemParameters.ClientAreaAnimation;

    private static DoubleAnimation Tween(double from, double to, int milliseconds, bool entering = true) =>
        new(from, to, TimeSpan.FromMilliseconds(milliseconds))
        {
            EasingFunction = new CubicEase { EasingMode = entering ? EasingMode.EaseOut : EasingMode.EaseInOut },
            FillBehavior = FillBehavior.Stop
        };

    public static void To(Animatable target, DependencyProperty property, double value, int milliseconds = 150)
    {
        double from = (double)target.GetValue(property);
        target.SetValue(property, value);
        target.BeginAnimation(property, Enabled && from != value ? Tween(from, value, milliseconds) : null);
    }

    public static void Fade(UIElement element, double value, int milliseconds = 150, double? from = null)
    {
        double start = from ?? element.Opacity;
        element.Opacity = value;
        element.BeginAnimation(UIElement.OpacityProperty, Enabled && start != value ? Tween(start, value, milliseconds) : null);
    }

    public static void Enter(FrameworkElement element, double scale = .97, double offset = 6, int milliseconds = 210)
    {
        if (!Enabled) return;
        var size = new ScaleTransform(1, 1);
        var position = new TranslateTransform();
        element.RenderTransformOrigin = new Point(.5, .5);
        element.RenderTransform = new TransformGroup { Children = new TransformCollection([size, position]) };
        size.BeginAnimation(ScaleTransform.ScaleXProperty, Tween(scale, 1, milliseconds));
        size.BeginAnimation(ScaleTransform.ScaleYProperty, Tween(scale, 1, milliseconds));
        position.BeginAnimation(TranslateTransform.YProperty, Tween(offset, 0, milliseconds));
        Fade(element, 1, milliseconds, .12);
    }

    public static void Flash(UIElement element, double settled = 1, int milliseconds = 260) =>
        Fade(element, settled, milliseconds, settled * .55);

    public static void Leave(Window window, FrameworkElement element)
    {
        if (!Enabled || !window.IsVisible) { window.Close(); return; }
        window.IsHitTestVisible = false;
        var animation = Tween(element.Opacity, 0, 125, entering: false);
        element.Opacity = 0;
        animation.Completed += (_, _) => { if (window.IsVisible) window.Close(); };
        element.BeginAnimation(UIElement.OpacityProperty, animation);
    }
}

internal sealed class DropCue(UIElement target) : Adorner(target)
{
    protected override void OnRender(DrawingContext drawing)
    {
        var bounds = new Rect(new Point(1.5, 1.5), AdornedElement.RenderSize);
        bounds.Width = Math.Max(0, bounds.Width - 3);
        bounds.Height = Math.Max(0, bounds.Height - 3);
        if (bounds.IsEmpty) return;
        var highlight = new LinearGradientBrush(Ui.Brush("#C9946AFF").Color, Ui.Brush("#ECD8C2FF").Color, 110);
        drawing.DrawRoundedRectangle(Ui.Brush("#14956AFF"),
            new Pen(highlight, 2) { DashStyle = DashStyles.Dash }, bounds, 9, 9);
    }
}
