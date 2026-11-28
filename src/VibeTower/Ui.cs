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
    public static SolidColorBrush Ink => Brush(Dark ? "#F5F3FF" : "#1A1C39");
    public static SolidColorBrush Muted => Brush(Dark ? "#C7C3DF" : "#4D5273");
    public static SolidColorBrush Accent => Brush(Dark ? "#AA89FF" : "#6034C5");
    public static SolidColorBrush Brush(string value) => new((Color)ColorConverter.ConvertFromString(value));
    public static Brush Surface => Glass();
    public static string[] Colors => ["", "#8043F3", "#315DF2", "#E478CD", "#3BAD91", "#F5AF68", "#34477F"];

    public static Brush Glass(string color = "")
    {
        if (color.Length == 0)
            return GlassStyle.Gradient((Dark ? "#242849" : "#FAFAFF", 0),
                (Dark ? "#171936" : "#F0EEFC", .55), (Dark ? "#211938" : "#E2DEFA", 1));

        Color accent = Brush(color).Color;
        Color baseColor = Brush(Dark ? "#111229" : "#FFFFFF").Color;
        return new LinearGradientBrush(
            Mix(baseColor, accent, Dark ? .36 : .32),
            Mix(baseColor, accent, Dark ? .55 : .58), 110);
    }

    private static Color Mix(Color surface, Color accent, double weight) => Color.FromRgb(
        (byte)(surface.R * (1 - weight) + accent.R * weight),
        (byte)(surface.G * (1 - weight) + accent.G * weight),
        (byte)(surface.B * (1 - weight) + accent.B * weight));

    public static Window Window(bool topmost = false)
    {
        var window = new Window
        {
            WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
            ShowInTaskbar = false, Topmost = topmost, WindowStartupLocation = WindowStartupLocation.Manual,
            ResizeMode = ResizeMode.NoResize, UseLayoutRounding = true, SnapsToDevicePixels = true,
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"), FontSize = 13
        };
        window.Resources[SystemColors.ControlTextBrushKey] = Ink;
        TextOptions.SetTextFormattingMode(window, TextFormattingMode.Display);
        return window;
    }

    public static Border Frame(UIElement child, string color = "", int radius = 18, PanelTone tone = PanelTone.Library)
        => new()
        {
            Child = child, CornerRadius = new CornerRadius(radius), BorderThickness = new Thickness(1.2),
            BorderBrush = GlassStyle.Rim(tone), Background = GlassStyle.Surface(tone, color),
            Effect = tone switch
            {
                PanelTone.Media => GlassStyle.Glow("#7264F5", .54, 19, 1),
                PanelTone.Pulse => GlassStyle.Glow("#476E80", .27, 20, 4),
                PanelTone.Alarm => GlassStyle.Glow("#FF536D", .55, 22, 4),
                _ => GlassStyle.Glow(Dark ? "#605AE8" : "#7465C4", .37, 17, 3)
            }
        };

    public static TextBlock Label(string value, double size = 13, bool bold = false)
        => new() { Text = value, Foreground = Ink, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };

    public static TextBox Text(string value = "", string hint = "", bool multi = false)
    {
        var input = new TextBox
        {
            Text = value, ToolTip = hint, Style = TextEntry,
            Padding = new Thickness(9, 5, 9, 5), Margin = new Thickness(0, 3, 0, 4), Foreground = Ink,
            Background = Brush(Dark ? "#B51B1535" : "#ABFFFFFF"), BorderBrush = Brush(Dark ? "#7460A1" : "#BFB1E7"),
            AcceptsReturn = multi, TextWrapping = multi ? TextWrapping.Wrap : TextWrapping.NoWrap,
            VerticalContentAlignment = multi ? VerticalAlignment.Top : VerticalAlignment.Center,
            VerticalScrollBarVisibility = multi ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled
        };
        if (hint.Length > 0) System.Windows.Automation.AutomationProperties.SetName(input, hint);
        return input;
    }

    private static Style TextEntry => textEntry ??= (Style)System.Windows.Markup.XamlReader.Parse("""
        <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
               xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="TextBox">
          <Setter Property="BorderThickness" Value="1"/>
          <Setter Property="Template">
            <Setter.Value>
              <ControlTemplate TargetType="TextBox">
                <Border x:Name="Field" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}"
                        BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="8">
                  <ScrollViewer x:Name="PART_ContentHost" Margin="1"/>
                </Border>
                <ControlTemplate.Triggers>
                  <Trigger Property="IsKeyboardFocused" Value="True">
                    <Setter TargetName="Field" Property="BorderBrush" Value="#8962EF"/>
                  </Trigger>
                </ControlTemplate.Triggers>
              </ControlTemplate>
            </Setter.Value>
          </Setter>
        </Style>
        """);

    private static Style? textEntry;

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

    public static Button Button(string label, Action action, string? hint = null, bool primary = false, PanelTone tone = PanelTone.Library, bool round = false)
    {
        var text = Label(label, 13, primary);
        text.Foreground = GlassStyle.Ink(tone);
        var button = new Button
        {
            Content = text, HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(9, 4, 9, 4), MinHeight = 27,
            Margin = new Thickness(2), Cursor = Cursors.Hand, FocusVisualStyle = null,
            Foreground = text.Foreground, Background = tone == PanelTone.Media
                ? Brush(primary ? "#7466AD" : "#40788BC4")
                : primary ? GlassStyle.Gradient((Dark ? "#7552C7" : "#F1E9FF", 0), (Dark ? "#50358C" : "#CEB9FF", 1))
                    : Brush(Dark ? "#664E407B" : "#9FFFFFFF"),
            BorderBrush = Brush(tone == PanelTone.Media ? "#8189C7" : Dark ? "#846CB3" : "#BFB6E5"), BorderThickness = new Thickness(1),
            ToolTip = hint
        };
        var border = new FrameworkElementFactory(typeof(Border), "Chrome");
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(round ? 50 : 12));
        foreach (var (property, name) in new[]
        {
            (Border.BackgroundProperty, Control.BackgroundProperty), (Border.BorderBrushProperty, Control.BorderBrushProperty),
            (Border.BorderThicknessProperty, Control.BorderThicknessProperty), (Border.PaddingProperty, Control.PaddingProperty)
        }) border.SetValue(property, new TemplateBindingExtension(name));
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
        presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, new TemplateBindingExtension(Control.VerticalContentAlignmentProperty));
        border.AppendChild(presenter);
        var template = new ControlTemplate(typeof(Button)) { VisualTree = border };
        var hovered = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hovered.Setters.Add(new Setter(Border.BorderBrushProperty, tone == PanelTone.Media ? Brushes.White : Accent, "Chrome"));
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
            Fill = GlassStyle.Gradient(("#FFF1FF", 0), ("#DA82FF", .26), ("#8739F8", .51), ("#5726E0", .71), ("#280C86", 1)),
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

    public static void Draggable(FrameworkElement element, Func<Task<string[]>> files, UIElement? feedback = null,
        Func<string[], Action>? beginDrag = null)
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
            Action? endDrag = null;
            try
            {
                string[] output = await files();
                if (output.Length > 0 && Mouse.LeftButton == MouseButtonState.Pressed)
                {
                    endDrag = beginDrag?.Invoke(output);
                    if (UiMotion.Enabled) UiMotion.Fade(visual, rest * .74, 105);
                    DragDrop.DoDragDrop(element, new DataObject(DataFormats.FileDrop, output), DragDropEffects.Copy);
                }
            }
            catch (Exception error) { Error(System.Windows.Window.GetWindow(element), error); }
            finally
            {
                endDrag?.Invoke();
                busy = false;
                UiMotion.Fade(visual, rest, 155);
            }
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
    private readonly Border titleBar;
    private readonly PanelTone tone;
    private readonly Brush defaultHeading;
    private readonly DockPanel contents = new();
    public Window Window { get; }
    public DockPanel Contents => contents;

    public PanelWindow(string title, double width, double height, Action? clone = null, bool resize = true,
        string color = "", bool topmost = false, string? icon = null, PanelTone tone = PanelTone.Library,
        Action? headerAction = null, string? headerLabel = null, Brush? headline = null, bool showCaption = true)
    {
        this.tone = tone;
        defaultHeading = headline ?? GlassStyle.Heading(tone);
        Window = Ui.Window(topmost);
        Window.Title = title;
        Window.Width = width;
        Window.Height = height;
        Window.MinWidth = Math.Min(330, width);
        Window.MinHeight = Math.Min(260, height);
        var header = new DockPanel { Margin = new Thickness(10, 4, 8, 4), LastChildFill = true, MinHeight = tone == PanelTone.Media ? 34 : 39 };
        var buttons = Ui.Row();
        if (headerAction is not null && headerLabel is not null)
        {
            var command = Ui.Button(headerLabel, headerAction, primary: true, tone: tone);
            if (tone == PanelTone.Pulse)
            {
                command.Background = Ui.Brush(Ui.Dark ? "#244F46" : "#DFF6EB");
                command.BorderBrush = Ui.Brush(Ui.Dark ? "#4F8B73" : "#BCE5D6");
                if (command.Content is TextBlock text) text.Foreground = Ui.Brush(Ui.Dark ? "#B1FFCD" : "#087E38");
            }
            buttons.Children.Add(command);
        }
        if (clone is not null) buttons.Children.Add(GlassStyle.IconButton("plus", $"Open another {title} window", clone, tone, 26));
        var close = GlassStyle.IconButton("close", $"Close {title}", Window.Close, headline is null ? tone : PanelTone.Media, 26);
        if (tone == PanelTone.Media && headline is null) { close.Background = Brushes.Transparent; close.BorderThickness = new Thickness(0); }
        buttons.Children.Add(close);
        DockPanel.SetDock(buttons, Dock.Right);
        header.Children.Add(buttons);
        var caption = Ui.Label(title, 15, true);
        caption.Foreground = headline is null ? GlassStyle.Ink(tone) : Brushes.White;
        var captionRow = Ui.Row();
        captionRow.Background = Brushes.Transparent;
        if (icon is not null)
        {
            var iconColor = headline is not null ? Brushes.White : tone == PanelTone.Pulse ? Ui.Brush("#12B944")
                : icon == "ideas" ? Ui.Accent : tone == PanelTone.Alarm ? Ui.Brush("#EF3055") : caption.Foreground;
            var badge = new Border { Width = 28, Height = 28, Margin = new Thickness(0, 0, 5, 0),
                CornerRadius = new CornerRadius(8), Background = Ui.Brush(Ui.Dark || tone == PanelTone.Media
                    ? "#29AA89FF" : "#176034C5"), Child = GlassStyle.Icon(icon, 17, iconColor) };
            captionRow.Children.Add(badge);
        }
        if (showCaption) captionRow.Children.Add(caption);
        header.Children.Add(captionRow);
        captionRow.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) Window.DragMove(); };
        titleBar = new Border { Child = header, CornerRadius = new CornerRadius(18, 18, 0, 0),
            Background = defaultHeading, BorderBrush = Ui.Brush(Ui.Dark || tone == PanelTone.Media
                ? "#477971AF" : "#CFC8EA"), BorderThickness = new Thickness(0, 0, 0, 1) };
        DockPanel.SetDock(titleBar, Dock.Top);
        contents.Children.Add(titleBar);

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

        frame = Ui.Frame(body, color, 20, tone);
        frame.Margin = new Thickness(9);
        Window.Content = frame;
        Window.ContentRendered += (_, _) => UiMotion.Enter(frame, offset: 8, milliseconds: 320);
        if (color.Length > 0) Tint(color);
    }

    public void Tint(string color)
    {
        frame.Background = Ui.Glass(color);
        frame.BorderBrush = color.Length == 0 ? GlassStyle.Rim(tone) : Ui.Brush(color);
        titleBar.Background = color.Length == 0 ? defaultHeading : Brushes.Transparent;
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
