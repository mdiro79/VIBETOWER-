using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Forms = System.Windows.Forms;
using PixelRect = System.Drawing.Rectangle;

namespace VibeTower;

internal static class Ui
{
    public static bool Dark { get; set; }
    public static Color Tint => Color.FromRgb(146, 96, 247);
    public static SolidColorBrush Ink => Brush(Dark ? "#F3EEFF" : "#211742");
    public static SolidColorBrush Muted => Brush(Dark ? "#CABEE8" : "#5A4D7A");
    public static SolidColorBrush Accent => Brush(Dark ? "#AD83FF" : "#6332CC");
    public static SolidColorBrush Brush(string value) => new((Color)ColorConverter.ConvertFromString(value));
    public static Brush Surface => Glass();
    public static string[] Colors => ["", "#8D5DF4", "#3C92EE", "#DF6BA8", "#46B6A2", "#F6AE60", "#7886B7"];

    public static Brush Glass(string color = "")
    {
        Color start = (Color)ColorConverter.ConvertFromString(Dark ? "#EB292651" : "#F7FCF9FF");
        Color stop = (Color)ColorConverter.ConvertFromString(Dark ? "#EB15132C" : "#DBD9D6FC");
        if (!string.IsNullOrEmpty(color))
        {
            var accent = (Color)ColorConverter.ConvertFromString(color);
            stop = Color.FromArgb(244, Blend(stop.R, accent.R), Blend(stop.G, accent.G), Blend(stop.B, accent.B));
        }
        return new LinearGradientBrush(start, stop, 115);
    }

    private static byte Blend(byte a, byte b) => (byte)((a * 3 + b * 2) / 5);

    public static Window Window(bool topmost = false)
    {
        var window = new Window
        {
            WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
            ShowInTaskbar = false, Topmost = topmost, WindowStartupLocation = WindowStartupLocation.Manual,
            ResizeMode = ResizeMode.NoResize, UseLayoutRounding = true, SnapsToDevicePixels = true,
            FontFamily = new FontFamily("Segoe UI"), FontSize = 13
        };
        window.Resources[SystemColors.ControlTextBrushKey] = Ink;
        return window;
    }

    public static Border Frame(UIElement child, string color = "", int radius = 18)
        => new()
        {
            Child = child, CornerRadius = new CornerRadius(radius), BorderThickness = new Thickness(1),
            BorderBrush = Brush(Dark ? "#BD9584DF" : "#F9FFFFFF"), Background = Glass(color),
            Effect = new DropShadowEffect { Color = Dark ? Color.FromRgb(96, 111, 255) : Tint, Opacity = .27, BlurRadius = 12, ShadowDepth = 2 }
        };

    public static TextBlock Label(string value, double size = 13, bool bold = false)
        => new() { Text = value, Foreground = Ink, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };

    public static TextBox Text(string value = "", string hint = "", bool multi = false)
        => new()
        {
            Text = value, ToolTip = hint,
            Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 3, 0, 4), Foreground = Ink,
            Background = Brush(Dark ? "#B51B1535" : "#BFFFFFFF"), BorderBrush = Brush(Dark ? "#7460A1" : "#BFB1E7"),
            AcceptsReturn = multi, TextWrapping = multi ? TextWrapping.Wrap : TextWrapping.NoWrap,
            VerticalScrollBarVisibility = multi ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled
        };

    public static Grid Search(TextBox input, string placeholder)
    {
        var icon = Symbol("\uE721", 13);
        icon.Margin = new Thickness(9, 0, 0, 0);
        icon.HorizontalAlignment = HorizontalAlignment.Left;
        icon.VerticalAlignment = VerticalAlignment.Center;
        icon.IsHitTestVisible = false;
        input.Padding = new Thickness(29, 5, 8, 5);
        var hint = Label(placeholder, 12);
        hint.Foreground = Muted;
        hint.Margin = new Thickness(30, 0, 0, 0);
        hint.IsHitTestVisible = false;
        void Update() => hint.Visibility = input.Text.Length == 0 && !input.IsKeyboardFocused
            ? Visibility.Visible : Visibility.Collapsed;
        input.TextChanged += (_, _) => Update();
        input.IsKeyboardFocusedChanged += (_, _) => Update();
        System.Windows.Automation.AutomationProperties.SetName(input, placeholder);
        Update();
        return new Grid { Children = { input, hint, icon } };
    }

    public static Button Button(string label, Action action, string? hint = null, bool primary = false)
    {
        var button = new Button
        {
            Content = Label(label, 13, primary), Padding = new Thickness(9, 4, 9, 4), MinHeight = 27,
            Margin = new Thickness(2), Cursor = Cursors.Hand, FocusVisualStyle = null,
            Foreground = Ink, Background = primary ? Brush(Dark ? "#7348C0" : "#D6C1FF") : Brush(Dark ? "#664E407B" : "#A9FFFFFF"),
            BorderBrush = Brush(Dark ? "#846CB3" : "#BCACE6"), BorderThickness = new Thickness(1),
            ToolTip = hint
        };
        var border = new FrameworkElementFactory(typeof(Border), "Chrome");
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
        foreach (var (property, name) in new[]
        {
            (Border.BackgroundProperty, Control.BackgroundProperty), (Border.BorderBrushProperty, Control.BorderBrushProperty),
            (Border.BorderThicknessProperty, Control.BorderThicknessProperty), (Border.PaddingProperty, Control.PaddingProperty)
        }) border.SetValue(property, new TemplateBindingExtension(name));
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(presenter);
        var template = new ControlTemplate(typeof(Button)) { VisualTree = border };
        var hovered = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hovered.Setters.Add(new Setter(Border.BackgroundProperty, Brush(Dark ? "#8660BF" : "#DCCBFF"), "Chrome"));
        template.Triggers.Add(hovered);
        var focused = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
        focused.Setters.Add(new Setter(Border.BorderBrushProperty, Accent, "Chrome"));
        focused.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(2), "Chrome"));
        template.Triggers.Add(focused);
        var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        disabled.Setters.Add(new Setter(UIElement.OpacityProperty, .45));
        template.Triggers.Add(disabled);
        button.Template = template;
        var scale = new ScaleTransform(1, 1);
        button.RenderTransformOrigin = new Point(.5, .5);
        button.RenderTransform = scale;
        var press = System.ComponentModel.DependencyPropertyDescriptor.FromProperty(ButtonBase.IsPressedProperty, typeof(Button));
        void Pressed(object? sender, EventArgs _)
        {
            double value = button.IsPressed && UiMotion.Enabled ? .958 : 1;
            UiMotion.To(scale, ScaleTransform.ScaleXProperty, value, 110);
            UiMotion.To(scale, ScaleTransform.ScaleYProperty, value, 110);
        }
        button.Loaded += (_, _) => press.AddValueChanged(button, Pressed);
        button.Unloaded += (_, _) => press.RemoveValueChanged(button, Pressed);
        System.Windows.Automation.AutomationProperties.SetName(button, hint ?? label);
        button.Click += (_, _) => Run(button, action);
        return button;
    }

    public static void Run(FrameworkElement element, Action action)
    {
        try { action(); }
        catch (Exception error) { Error(System.Windows.Window.GetWindow(element), error); }
    }

    public static void Error(Window? owner, Exception error) => Message(owner, error.Message, "VibeTower", MessageBoxButton.OK, MessageBoxImage.Warning);

    public static MessageBoxResult Message(Window? owner, string text, string title = "VibeTower", MessageBoxButton buttons = MessageBoxButton.OK,
        MessageBoxImage image = MessageBoxImage.Information) =>
        owner?.IsVisible == true ? MessageBox.Show(owner, text, title, buttons, image) : MessageBox.Show(text, title, buttons, image);

    public static StackPanel Row(params UIElement[] items) => Panel(Orientation.Horizontal, items);
    public static StackPanel Column(params UIElement[] items) => Panel(Orientation.Vertical, items);

    private static StackPanel Panel(Orientation orientation, IEnumerable<UIElement> elements)
    {
        var panel = new StackPanel { Orientation = orientation };
        foreach (UIElement item in elements) panel.Children.Add(item);
        return panel;
    }

    public static ScrollViewer Scroll(UIElement element) => new() { Content = element, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

    public static ComboBox Choices(IEnumerable<string> options, string value)
    {
        var selector = new ComboBox { MinWidth = 70, VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(3), Padding = new Thickness(6, 3, 6, 3) };
        foreach (string text in options) selector.Items.Add(text);
        selector.SelectedItem = value;
        return selector;
    }

    public static TextBlock Symbol(string id, double size = 19)
        => new()
        {
            Text = id, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = size,
            Foreground = Ink, TextAlignment = TextAlignment.Center
        };

    public static Geometry Star => Geometry.Parse("M 32,0 Q 36,27 64,32 Q 36,37 32,64 Q 27,37 0,32 Q 27,27 32,0 Z");

    public static System.Windows.Shapes.Path StarIcon(double size)
        => new() { Data = Star, Stretch = Stretch.Uniform, Width = size, Height = size,
            Fill = new LinearGradientBrush(Brush("#C9A2FF").Color, Brush("#5714C0").Color, 52),
            Effect = new DropShadowEffect { Color = Tint, BlurRadius = 11, ShadowDepth = 0, Opacity = .65 } };

    public static string Bytes(long size) => size >= 1024L * 1024 * 1024
        ? $"{size / (1024d * 1024 * 1024):N2} GB" : $"{size / (1024d * 1024):N1} MB";

    public static string Time(TimeSpan time) => time.ToString(time.TotalHours >= 1 ? @"h\:mm\:ss" : @"mm\:ss", CultureInfo.InvariantCulture);

    public static void FileDrop(UIElement element, Func<string[], bool> files, Action<string>? text = null)
    {
        element.AllowDrop = true;
        DropCue? cue = null;
        AdornerLayer? layer = null;
        void ClearCue()
        {
            if (cue is not null) layer?.Remove(cue);
            cue = null;
        }
        element.DragOver += (_, e) =>
        {
            bool accepted = e.Data.GetDataPresent(DataFormats.FileDrop) ||
                text != null && e.Data.GetDataPresent(DataFormats.UnicodeText);
            e.Effects = accepted ? DragDropEffects.Copy : DragDropEffects.None;
            if (accepted && cue is null && AdornerLayer.GetAdornerLayer(element) is { } adornerLayer)
            {
                layer = adornerLayer;
                cue = new DropCue(element) { IsHitTestVisible = false };
                layer.Add(cue);
                UiMotion.Fade(cue, 1, 140, 0);
            }
            else if (!accepted) ClearCue();
            e.Handled = true;
        };
        element.DragLeave += (_, _) => ClearCue();
        element.Drop += (_, e) =>
        {
            ClearCue();
            try
            {
                if (e.Data.GetData(DataFormats.FileDrop) is string[] paths && files(paths)) e.Handled = true;
                else if (text != null && e.Data.GetData(DataFormats.UnicodeText) is string value)
                { text(value); e.Handled = true; }
            }
            catch (Exception error) { Error(element is FrameworkElement visual ? System.Windows.Window.GetWindow(visual) : null, error); }
        };
    }

    public static void Draggable(FrameworkElement element, Func<Task<string[]>> files, UIElement? feedback = null)
    {
        var visual = feedback ?? element;
        Point? start = null;
        bool busy = false;
        element.PreviewMouseLeftButtonDown += (_, e) => start = e.GetPosition(element);
        element.PreviewMouseLeftButtonUp += (_, _) => start = null;
        element.MouseLeave += (_, e) => { if (e.LeftButton != MouseButtonState.Pressed) start = null; };
        element.MouseMove += async (_, e) =>
        {
            if (start is not Point origin || busy || e.LeftButton != MouseButtonState.Pressed) return;
            var delta = e.GetPosition(element) - origin;
            if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            start = null;
            busy = true;
            e.Handled = true;
            double rest = visual.Opacity;
            try
            {
                string[] output = await files();
                if (output.Length > 0 && Mouse.LeftButton == MouseButtonState.Pressed)
                {
                    if (UiMotion.Enabled) UiMotion.Fade(visual, rest * .74, 105);
                    DragDrop.DoDragDrop(element, new DataObject(DataFormats.FileDrop, output), DragDropEffects.Copy);
                }
            }
            catch (Exception error) { Error(System.Windows.Window.GetWindow(element), error); }
            finally { busy = false; UiMotion.Fade(visual, rest, 155); }
        };
    }

    public static void Pixels(Window window, PixelRect rectangle)
    {
        IntPtr handle = new WindowInteropHelper(window).EnsureHandle();
        SetWindowPos(handle, 0, rectangle.X, rectangle.Y, rectangle.Width, rectangle.Height, 0x0010 | 0x0004);
    }

    public static Rect WorkArea(Window? anchor)
    {
        if (anchor is null || !anchor.IsVisible) return SystemParameters.WorkArea;
        var point = anchor.PointToScreen(new Point(0, 0));
        var area = Forms.Screen.FromPoint(new System.Drawing.Point((int)point.X, (int)point.Y)).WorkingArea;
        var dpi = VisualTreeHelper.GetDpi(anchor);
        return new Rect(area.X / dpi.DpiScaleX, area.Y / dpi.DpiScaleY, area.Width / dpi.DpiScaleX, area.Height / dpi.DpiScaleY);
    }

    public static void KeepOnScreen(Window window, Window? anchor = null)
    {
        var area = WorkArea(anchor);
        window.Left = Math.Max(area.Left, Math.Min(window.Left, area.Right - window.Width));
        window.Top = Math.Max(area.Top, Math.Min(window.Top, area.Bottom - window.Height));
    }

    public static PixelRect UnderCursor()
    {
        var screen = Forms.Screen.FromPoint(Forms.Cursor.Position);
        return screen.Bounds;
    }

    public static void ExcludeFromCapture(Window window)
    {
        _ = SetWindowDisplayAffinity(new WindowInteropHelper(window).EnsureHandle(), 0x11);
    }

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")]
    private static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint flags);
}

internal sealed class PanelWindow
{
    private readonly Border frame;
    private readonly DockPanel contents = new();
    public Window Window { get; }
    public DockPanel Contents => contents;

    public PanelWindow(string title, double width, double height, Action? clone = null, bool resize = true,
        string color = "", bool topmost = false)
    {
        Window = Ui.Window(topmost);
        Window.Title = title;
        Window.Width = width;
        Window.Height = height;
        Window.MinWidth = Math.Min(330, width);
        Window.MinHeight = Math.Min(260, height);
        var header = new DockPanel { Margin = new Thickness(10, 6, 8, 3), Background = Brushes.Transparent, LastChildFill = true };
        var buttons = Ui.Row();
        if (clone is not null) buttons.Children.Add(Ui.Button("+", clone, $"Open another {title} window"));
        buttons.Children.Add(Ui.Button("×", Window.Close, $"Close {title}"));
        DockPanel.SetDock(buttons, Dock.Right);
        header.Children.Add(buttons);
        var caption = Ui.Label(title, 15, true);
        header.Children.Add(caption);
        caption.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) Window.DragMove(); };
        DockPanel.SetDock(header, Dock.Top);
        contents.Children.Add(header);

        var body = new Grid();
        body.Children.Add(contents);
        if (resize)
        {
            Window.ResizeMode = ResizeMode.CanResizeWithGrip;
            var grip = new ResizeGrip { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
                Width = 20, Height = 20, Margin = new Thickness(0, 0, 3, 3), Cursor = Cursors.SizeNWSE };
            grip.PreviewMouseLeftButtonDown += (_, _) =>
            {
                IntPtr hwnd = new WindowInteropHelper(Window).Handle;
                SendMessage(hwnd, 0x0112, 0xF008, 0);
            };
            body.Children.Add(grip);
        }

        frame = Ui.Frame(body, color);
        frame.Margin = new Thickness(9);
        Window.Content = frame;
        Window.ContentRendered += (_, _) => UiMotion.Enter(frame);
    }

    public void Tint(string color)
    {
        frame.Background = Ui.Glass(color);
        if (Window.IsVisible && UiMotion.Enabled) UiMotion.Flash(frame, milliseconds: 175);
    }

    public void PlaceNear(Window? launcher, double offset = 0)
    {
        var area = Ui.WorkArea(launcher);
        Window.Left = launcher is null ? area.Left + (area.Width - Window.Width) / 2 : launcher.Left + launcher.Width + 10 + offset;
        Window.Top = launcher is null ? area.Top + (area.Height - Window.Height) / 2 : launcher.Top - 15 + offset * .035;
        Ui.KeepOnScreen(Window, launcher);
    }

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);
}
