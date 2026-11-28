using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using PixelRect = System.Drawing.Rectangle;

namespace VibeTower;

internal sealed class Selection
{
    private readonly Window window = Ui.Window(topmost: true);
    private readonly Canvas canvas = new() { Background = new SolidColorBrush(Color.FromArgb(53, 19, 8, 44)), Cursor = Cursors.Cross };
    private readonly RegionOutline border = new()
    {
        Visibility = Visibility.Hidden, IsHitTestVisible = false
    };
    private readonly TaskCompletionSource<PixelRect?> completion = new();
    private System.Windows.Point? start;
    private PixelRect? selected;
    private Border? toolbar;
    private Border? release;

    public string Format { get; private set; } = "PNG";
    public int Quality { get; private set; } = 5;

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
        canvas.SizeChanged += (_, e) =>
        {
            border.Width = e.NewSize.Width;
            border.Height = e.NewSize.Height;
        };
        var message = GlassStyle.MediaLabel(video ? "Drag to record" : "Drag to capture", 13, true);
        var icon = GlassStyle.Icon(video ? "video" : "camera", 23, GlassStyle.Ink(PanelTone.Media));
        icon.Margin = new Thickness(4, 0, 8, 0);
        var tools = Ui.Row(icon, message);
        if (!video)
        {
            var formats = GlassStyle.MediaChoices(Encoder.ImageFormats, Format);
            formats.SelectionChanged += (_, _) => Format = (string)formats.SelectedItem;
            var quality = new QualityPicker(Quality, media: true);
            quality.ValueChanged += (_, _) => Quality = quality.Value;
            message.Margin = new Thickness(0, 0, 7, 0);
            tools.Children.Add(formats);
            tools.Children.Add(quality);
        }
        tools.Children.Add(GlassStyle.IconButton("close", "Cancel selection", window.Close, PanelTone.Media, 27));
        var hint = toolbar = Ui.Frame(tools, radius: 13, tone: PanelTone.Media);
        hint.Padding = new Thickness(8, 5, 6, 5);
        hint.MouseLeftButtonDown += (_, e) => e.Handled = true;
        Canvas.SetLeft(hint, 23);
        Canvas.SetTop(hint, 23);
        canvas.Children.Add(hint);
        var releaseLabel = Ui.Label(video ? "Release to record" : "Release to capture", 12, true);
        release = Ui.Frame(releaseLabel, radius: 10);
        release.Padding = new Thickness(10, 6, 10, 6);
        release.IsHitTestVisible = false;
        release.Visibility = Visibility.Hidden;
        canvas.Children.Add(release);

        window.KeyDown += (_, e) => { if (e.Key == Key.Escape) window.Close(); };
        window.Closed += (_, _) => completion.TrySetResult(selected);
        canvas.MouseLeftButtonDown += (_, e) =>
        {
            start = e.GetPosition(canvas);
            canvas.CaptureMouse();
        };
        canvas.MouseMove += (_, e) =>
        {
            if (start is not System.Windows.Point from) return;
            var rect = new Rect(from, Clamp(e.GetPosition(canvas)));
            if (rect.Width < 1 || rect.Height < 1) return;
            ShowRegion(rect);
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
                release.Visibility = Visibility.Hidden;
                Canvas.SetLeft(hint, 23);
                Canvas.SetTop(hint, 23);
                return;
            }
            selected = new PixelRect((int)Math.Round(pixels.Left), (int)Math.Round(pixels.Top),
                (int)Math.Round(pixels.Width), (int)Math.Round(pixels.Height));
            window.Close();
        };
        UiMotion.Enter(hint, scale: 1, offset: -6);
        window.Show();
        Ui.Pixels(window, screen);
        window.Activate();
        return completion.Task;
    }

    private void ShowRegion(Rect rect)
    {
        border.Update(rect);
        if (border.Visibility != Visibility.Visible)
        {
            border.Visibility = Visibility.Visible;
            UiMotion.Fade(border, 1, 115, .35);
        }
        if (toolbar is not { } tools || release is not { } badge) return;
        Canvas.SetLeft(tools, Math.Clamp(rect.Left, 0, Math.Max(0, canvas.ActualWidth - tools.ActualWidth)));
        double above = rect.Top - tools.ActualHeight - 11;
        Canvas.SetTop(tools, above >= 4 ? above : Math.Max(4, Math.Min(rect.Bottom + 11, canvas.ActualHeight - tools.ActualHeight)));
        badge.Visibility = Visibility.Visible;
        double toRight = rect.Right + 14;
        Canvas.SetLeft(badge, toRight + badge.ActualWidth <= canvas.ActualWidth ? toRight : Math.Max(4, rect.Left - badge.ActualWidth - 14));
        Canvas.SetTop(badge, Math.Max(4, Math.Min(rect.Top + 14, canvas.ActualHeight - badge.ActualHeight)));
    }

    private System.Windows.Point Clamp(System.Windows.Point p) =>
        new(Math.Clamp(p.X, 0, canvas.ActualWidth), Math.Clamp(p.Y, 0, canvas.ActualHeight));
}
