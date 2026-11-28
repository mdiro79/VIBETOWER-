using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using PixelRect = System.Drawing.Rectangle;

namespace VibeTower;

internal sealed class Selection
{
    private readonly Window window = Ui.Window(topmost: true);
    private readonly Canvas canvas = new() { Background = new SolidColorBrush(Color.FromArgb(53, 19, 8, 44)), Cursor = Cursors.Cross };
    private readonly Rectangle border = new()
    {
        Stroke = Ui.Brush("#F3D7FF"), StrokeThickness = 2, Fill = Ui.Brush("#26935EFF"),
        StrokeDashArray = new DoubleCollection([4, 2]),
        Effect = new DropShadowEffect { BlurRadius = 15, Color = Ui.Tint, ShadowDepth = 0, Opacity = .95 },
        Visibility = Visibility.Hidden,
        IsHitTestVisible = false
    };
    private readonly TaskCompletionSource<PixelRect?> completion = new();
    private System.Windows.Point? start;
    private PixelRect? selected;

    public Task<PixelRect?> Pick(bool video)
    {
        var screen = Ui.UnderCursor();
        window.Title = video ? "Select recording region" : "Select screenshot region";
        window.Content = canvas;
        window.Width = screen.Width;
        window.Height = screen.Height;
        window.Left = screen.Left;
        window.Top = screen.Top;
        canvas.Children.Add(border);
        var hint = Ui.Frame(Ui.Label(video ? "Drag to record  ·  Esc to cancel" : "Drag to capture  ·  Esc to cancel", 14, true));
        hint.Padding = new Thickness(14, 7, 14, 7);
        hint.IsHitTestVisible = false;
        Canvas.SetLeft(hint, 20);
        Canvas.SetTop(hint, 20);
        canvas.Children.Add(hint);

        window.KeyDown += (_, e) => { if (e.Key == Key.Escape) window.Close(); };
        window.Closed += (_, _) => completion.TrySetResult(selected);
        canvas.MouseLeftButtonDown += (_, e) => { start = e.GetPosition(canvas); canvas.CaptureMouse(); };
        canvas.MouseMove += (_, e) =>
        {
            if (start is not System.Windows.Point from) return;
            var rect = new Rect(from, Clamp(e.GetPosition(canvas)));
            Canvas.SetLeft(border, rect.Left);
            Canvas.SetTop(border, rect.Top);
            border.Width = rect.Width;
            border.Height = rect.Height;
            border.Visibility = Visibility.Visible;
        };
        canvas.MouseLeftButtonUp += (_, e) =>
        {
            if (start is not System.Windows.Point from) return;
            canvas.ReleaseMouseCapture();
            var pixels = new Rect(canvas.PointToScreen(from), canvas.PointToScreen(Clamp(e.GetPosition(canvas))));
            if (pixels.Width < 12 || pixels.Height < 12)
            {
                start = null;
                border.Visibility = Visibility.Hidden;
                return;
            }
            selected = new PixelRect((int)Math.Round(pixels.Left), (int)Math.Round(pixels.Top),
                (int)Math.Round(pixels.Width), (int)Math.Round(pixels.Height));
            window.Close();
        };
        window.Show();
        Ui.Pixels(window, screen);
        window.Activate();
        return completion.Task;
    }

    private System.Windows.Point Clamp(System.Windows.Point p) =>
        new(Math.Clamp(p.X, 0, canvas.ActualWidth), Math.Clamp(p.Y, 0, canvas.ActualHeight));
}
