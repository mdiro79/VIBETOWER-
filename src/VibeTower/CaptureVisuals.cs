using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace VibeTower;

internal sealed class QualityPicker : StackPanel
{
    private readonly List<(Button Button, Ellipse Dot)> levels = [];
    private int value;
    private readonly bool media;
    public int Value => value;
    public event EventHandler? ValueChanged;

    public QualityPicker(int initial, bool media = false)
    {
        this.media = media;
        Orientation = Orientation.Horizontal;
        Margin = new Thickness(4, 0, 4, 0);
        VerticalAlignment = VerticalAlignment.Center;
        for (int index = 1; index <= 5; index++)
        {
            int level = index;
            var dot = new Ellipse { Width = 9, Height = 9 };
            var button = Ui.Button("", () => Select(level), $"Quality {level} of 5", tone: media ? PanelTone.Media : PanelTone.Library);
            button.Background = Brushes.Transparent;
            button.MinHeight = 18;
            button.Content = dot;
            button.Width = 18;
            button.Padding = new Thickness(0);
            button.Margin = new Thickness(0, 2, 1, 2);
            levels.Add((button, dot));
            Children.Add(button);
        }
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Left or Key.Right)) return;
            int next = Math.Clamp(value + (e.Key == Key.Left ? -1 : 1), 1, 5);
            Select(next);
            levels[next - 1].Button.Focus();
            e.Handled = true;
        };
        Select(Math.Clamp(initial, 1, 5));
    }

    private void Select(int next)
    {
        if (next == value) return;
        value = next;
        for (int i = 0; i < levels.Count; i++)
        {
            var (button, dot) = levels[i];
            dot.Fill = i < value ? Ui.Brush(media ? "#AA73FF" : Ui.Dark ? "#C3A4FF" : "#7044E4") : Ui.Brush(media ? "#6B6795" : Ui.Dark ? "#615980" : "#B1A5D0");
            button.BorderBrush = i + 1 == value ? (media ? Ui.Brush("#C2A7FE") : Ui.Accent) : Brushes.Transparent;
            System.Windows.Automation.AutomationProperties.SetItemStatus(button, i + 1 == value ? "Selected" : "");
            if (i + 1 == value && UiMotion.Enabled) UiMotion.Flash(dot, milliseconds: 145);
        }
        ValueChanged?.Invoke(this, EventArgs.Empty);
    }
}

internal sealed class CaptureNeon : FrameworkElement
{
    private readonly Pen edge;
    private readonly Pen halo;
    private readonly Pen highlight = new(Ui.Brush("#BFFFFFFF"), .65);
    private readonly bool selection;
    private readonly double radius;
    private Rect region;

    public CaptureNeon(bool selection = false, double radius = 0)
    {
        this.selection = selection;
        this.radius = radius;
        IsHitTestVisible = false;
        var sweep = new RotateTransform(0, .5, .5);
        var colors = new LinearGradientBrush
        {
            StartPoint = new Point(0, .15), EndPoint = new Point(1, .85), RelativeTransform = sweep,
            GradientStops = new GradientStopCollection
            {
                new(Ui.Brush("#63F3FF").Color, 0),
                new(Ui.Brush("#786DFF").Color, .36),
                new(Ui.Brush("#F18FFF").Color, .68),
                new(Ui.Brush("#FFE4FA").Color, 1)
            }
        };
        edge = new Pen(colors, selection ? 2.4 : 2);
        var soft = colors.Clone();
        soft.Opacity = .28;
        soft.RelativeTransform = sweep;
        halo = new Pen(soft, selection ? 9 : 6);
        void Motion()
        {
            var animation = IsVisible && IsLoaded && UiMotion.Enabled
                ? new DoubleAnimation(0, 360, TimeSpan.FromSeconds(5.5)) { RepeatBehavior = RepeatBehavior.Forever }
                : null;
            sweep.BeginAnimation(RotateTransform.AngleProperty, animation);
        }

        Loaded += (_, _) =>
        {
            UiMotion.PreferenceChanged += Motion;
            SystemParameters.StaticPropertyChanged += SystemAnimationChanged;
            Motion();
        };
        Unloaded += (_, _) =>
        {
            UiMotion.PreferenceChanged -= Motion;
            SystemParameters.StaticPropertyChanged -= SystemAnimationChanged;
            sweep.BeginAnimation(RotateTransform.AngleProperty, null);
        };
        IsVisibleChanged += (_, _) => Motion();
        void SystemAnimationChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(SystemParameters.ClientAreaAnimation))
                Dispatcher.BeginInvoke(Motion);
        }
    }

    public void Update(Rect bounds)
    {
        region = bounds;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawing)
    {
        var bounds = selection ? region : new Rect(1.5, 1.5, Math.Max(0, ActualWidth - 3), Math.Max(0, ActualHeight - 3));
        if (bounds.Width < 2 || bounds.Height < 2) return;
        drawing.DrawRoundedRectangle(null, halo, bounds, radius, radius);
        drawing.DrawRoundedRectangle(null, edge, bounds, radius, radius);
        drawing.DrawRoundedRectangle(null, highlight, bounds, radius, radius);
    }
}
