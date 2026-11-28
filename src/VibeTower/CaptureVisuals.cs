using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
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

internal sealed class RegionOutline : FrameworkElement
{
    private static readonly Brush Tint = Ui.Brush("#269F81FF");
    private static readonly Pen CornerEdge = MakePen("#A47DFF", 1.5);
    private static readonly Brush Corner = Ui.Brush("#FFF1DAFF");
    private static readonly Pen Halo = MakePen("#449461F9", 8);
    private static readonly Pen Edge = MakePen("#FBF0FFFF", 1.8, dash: true);
    private Rect region;

    public void Update(Rect bounds)
    {
        region = bounds;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawing)
    {
        if (region.Width < 1 || region.Height < 1) return;
        drawing.DrawRectangle(Tint, Halo, region);
        drawing.DrawRectangle(null, Edge, region);
        drawing.DrawEllipse(Corner, CornerEdge, region.TopLeft, 5, 5);
        drawing.DrawEllipse(Corner, CornerEdge, region.TopRight, 5, 5);
        drawing.DrawEllipse(Corner, CornerEdge, region.BottomLeft, 5, 5);
        drawing.DrawEllipse(Corner, CornerEdge, region.BottomRight, 5, 5);
    }

    private static Pen MakePen(string color, double width, bool dash = false)
    {
        var pen = new Pen(Ui.Brush(color), width);
        if (dash) pen.DashStyle = new DashStyle([2.6, 2.2], 0);
        pen.Freeze();
        return pen;
    }
}
