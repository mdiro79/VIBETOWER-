using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;
using Shape = System.Windows.Shapes;

namespace VibeTower;

internal sealed partial class App : Application
{
    private Library library = null!;
    private Encoder encoder = null!;
    private Window launcher = null!;
    private Window? radial;
    private Window? shelf;
    private int shelfOffset;
    private Window? settingsWindow;
    private Window? pulseWindow;
    private readonly List<CollectionWindow> collections = [];
    private Forms.NotifyIcon? tray;
    private Recorder? recorder;
    private bool selecting;
    private bool processing;
    private bool quitting;
    private int pendingExports;
    private readonly HashSet<Window> captureWindows = [];
    private readonly DispatcherTimer pulseTick = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly HashSet<string> notified = [];
    private Point launcherOrigin;
    private readonly bool smokeMode;

    public App(bool smokeMode = false) => this.smokeMode = smokeMode;
    private readonly Dictionary<string, Window> alarms = new();

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Contains("--smoke-media")) return SmokeChecks.RunMedia();
        if (args.Contains("--smoke-test")) return SmokeChecks.Run();
        using var singleton = new Mutex(true, @"Local\VibeTower.App", out bool first);
        if (!first) return 0;
        var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        return app.Run();
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (smokeMode) return;
        try { library = new(); }
        catch (Exception error) { Ui.Error(null, error); Shutdown(1); return; }
        encoder = new(library);
        Ui.Dark = library.Settings.Dark;
        UiMotion.Reduced = library.Settings.ReduceMotion;
        SetupLauncher();
        SetupTray();
        pulseTick.Tick += (_, _) => CheckPulse();
        pulseTick.Start();
        processing = true;
        try
        {
            foreach (string pending in Recorder.Pending(library))
            {
                try
                {
                    var card = await Recorder.Finish(library, pending);
                    if (card is null) continue;
                    card.Stacked = true;
                    library.Save("Captures");
                }
                catch (Exception error)
                { tray?.ShowBalloonTip(5000, "Recording recovery", error.Message, Forms.ToolTipIcon.Warning); }
            }
        }
        finally { processing = false; RebuildShelf(); }
    }

    private void SetupTray()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Show launcher", null, (_, _) => Dispatcher.Invoke(() => { launcher.Show(); launcher.Activate(); RebuildShelf(); }));
        menu.Items.Add("Settings", null, (_, _) => Dispatcher.Invoke(OpenSettings));
        menu.Items.Add("Capture library", null, (_, _) => Dispatcher.Invoke(OpenCaptureLibrary));
        menu.Items.Add("Exit VibeTower", null, async (_, _) => await Dispatcher.InvokeAsync(Quit).Task.Unwrap());
        tray = new Forms.NotifyIcon
        {
            Icon = Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!),
            Visible = true, Text = "VibeTower", ContextMenuStrip = menu
        };
        tray.DoubleClick += (_, _) => Dispatcher.Invoke(() => { launcher.Show(); launcher.Activate(); ToggleRadial(); });
    }

    private void SetupLauncher()
    {
        launcher = Ui.Window(topmost: true);
        launcher.Title = "VibeTower";
        launcher.Width = 66;
        launcher.Height = 66;
        var area = SystemParameters.WorkArea;
        launcher.Left = area.Right - 100;
        launcher.Top = Math.Max(area.Top + 30, area.Top + area.Height * .28);
        DrawLauncher();
        launcher.LocationChanged += (_, _) =>
        {
            if (radial is not null) PositionRadial(radial);
            if (shelf is not null) PositionShelf(shelf);
        };
        launcher.Show();
        Ui.ExcludeFromCapture(launcher);
    }

    private void DrawLauncher()
    {
        var star = Ui.StarIcon(33);
        var lift = new TranslateTransform();
        star.RenderTransform = lift;
        var badge = Ui.Frame(star, radius: 14);
        badge.MouseEnter += (_, _) => UiMotion.To(lift, TranslateTransform.YProperty, UiMotion.Enabled ? -2 : 0);
        badge.MouseLeave += (_, _) => UiMotion.To(lift, TranslateTransform.YProperty, 0);
        badge.LostMouseCapture += (_, _) => UiMotion.To(lift, TranslateTransform.YProperty, badge.IsMouseOver && UiMotion.Enabled ? -2 : 0);
        badge.Margin = new Thickness(8);
        badge.Cursor = Cursors.Hand;
        badge.ToolTip = "VibeTower · Click to open · Drag to move";
        var context = new ContextMenu();
        foreach (var command in new (string, Action)[]
        {
            ("Settings", OpenSettings), ("Capture library", OpenCaptureLibrary),
            ("Hide launcher", () => { CloseRadial(); launcher.Hide(); RebuildShelf(); }),
            ("Exit", async () => await Quit())
        })
        {
            var item = new MenuItem { Header = command.Item1 };
            item.Click += (_, _) => command.Item2();
            context.Items.Add(item);
        }
        badge.ContextMenu = context;
        badge.MouseLeftButtonDown += (_, e) => { launcherOrigin = e.GetPosition(badge); badge.CaptureMouse(); UiMotion.To(lift, TranslateTransform.YProperty, UiMotion.Enabled ? 1 : 0, 100); };
        badge.MouseLeftButtonUp += (_, _) =>
        {
            if (!badge.IsMouseCaptured) return;
            badge.ReleaseMouseCapture();
            ToggleRadial();
        };
        badge.MouseMove += (_, e) =>
        {
            if (!badge.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed ||
                (e.GetPosition(badge) - launcherOrigin).Length < 5) return;
            badge.ReleaseMouseCapture();
            launcher.DragMove();
        };
        Ui.FileDrop(badge, StackFiles);
        launcher.Content = badge;
    }

    private void ToggleRadial()
    {
        if (switchingStorage) return;
        if (radial is not null) { CloseRadial(animate: true); return; }
        radial = Ui.Window(topmost: true);
        radial.Title = "VibeTower menu";
        radial.Width = 322;
        radial.Height = 358;
        radial.KeyDown += (_, e) => { if (e.Key == Key.Escape) CloseRadial(animate: true); };
        radial.Deactivated += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            if (radial is { IsActive: false } && !launcher.IsMouseOver) CloseRadial(animate: true);
        });
        var surface = new Canvas { Width = 322, Height = 358 };
        var rim = new LinearGradientBrush { StartPoint = new Point(.18, 0), EndPoint = new Point(.82, 1) };
        rim.GradientStops.Add(new(Ui.Brush(Ui.Dark ? "#E0B4D7FF" : "#FFFFFFFF").Color, 0));
        rim.GradientStops.Add(new(Ui.Brush(Ui.Dark ? "#778999FF" : "#A7ADB1F1").Color, .53));
        rim.GradientStops.Add(new(Ui.Brush(Ui.Dark ? "#E39A97FF" : "#F7E3D8FF").Color, 1));
        var ring = new Shape.Ellipse { Width = 292, Height = 292, Fill = Ui.Glass(), Stroke = rim, StrokeThickness = 1.8,
            Effect = new DropShadowEffect { Color = Ui.Brush(Ui.Dark ? "#7198FF" : "#9983EF").Color,
                Opacity = .48, BlurRadius = 19, ShadowDepth = 0 } };
        Canvas.SetTop(ring, 14);
        Canvas.SetLeft(ring, 15);
        surface.Children.Add(ring);
        var inset = new Shape.Ellipse { Width = 282, Height = 282, Stroke = Ui.Brush(Ui.Dark ? "#40B8C9FF" : "#7CFFFFFF"),
            StrokeThickness = 1, IsHitTestVisible = false };
        Canvas.SetTop(inset, 19);
        Canvas.SetLeft(inset, 20);
        surface.Children.Add(inset);

        var buttons = new (string Name, string Icon, int Start, int End, Action Click)[]
        {
            ("Screenshot", "\uE722", -125, -55, () => Capture(false)), ("Record", "\uE714", -55, 20, () => Capture(true)),
            ("Prompt", "\uE8BD", 20, 65, () => OpenCollection("Prompts")), ("Ideas", "\uEA80", 65, 112, () => OpenCollection("Ideas")),
            ("Manage\nSkill", "\uE9D9", 112, 154, () => OpenCollection("Skills")), ("Work\nPulse", "\uE95E", 154, 235, OpenPulse)
        };
        foreach (var button in buttons) AddWedge(surface, button.Name, button.Icon, button.Start, button.End, button.Click);
        var center = Ui.Frame(Ui.StarIcon(45), radius: 51);
        center.Width = center.Height = 100;
        center.BorderThickness = new Thickness(2);
        center.BorderBrush = rim;
        center.Background = new RadialGradientBrush(Ui.Brush(Ui.Dark ? "#4C457A" : "#FFFFFFFF").Color,
            Ui.Brush(Ui.Dark ? "#19162F" : "#E8DFFC").Color);
        Canvas.SetTop(center, 110);
        Canvas.SetLeft(center, 111);
        surface.Children.Add(center);

        var settings = Ui.Button("⚙  Settings", () => { CloseRadial(); OpenSettings(); }, "Settings");
        Canvas.SetTop(settings, 317);
        Canvas.SetLeft(settings, 112);
        surface.Children.Add(settings);
        radial.Content = surface;
        PositionRadial(radial);
        UiMotion.Enter(surface, scale: .89, offset: 2, milliseconds: 220);
        radial.Show();
        Ui.ExcludeFromCapture(radial);
        radial.Activate();
    }

    private void AddWedge(Canvas surface, string name, string glyph, int start, int end, Action action)
    {
        var geometry = new StreamGeometry();
        using (var drawing = geometry.Open())
        {
            drawing.BeginFigure(Pole(start, 50), true, true);
            drawing.LineTo(Pole(start, 143), true, false);
            drawing.ArcTo(Pole(end, 143), new Size(143, 143), 0, false, SweepDirection.Clockwise, true, false);
            drawing.LineTo(Pole(end, 50), true, false);
            drawing.ArcTo(Pole(start, 50), new Size(50, 50), 0, false, SweepDirection.Counterclockwise, true, false);
        }
        geometry.Freeze();
        var wedge = new Shape.Path { Data = geometry, Stroke = Ui.Brush(Ui.Dark ? "#777F86BA" : "#7F9692CD"),
            StrokeThickness = .85, Fill = Brushes.Transparent, Cursor = Cursors.Hand, Focusable = true };
        var glow = new Shape.Path
        {
            Data = geometry, IsHitTestVisible = false, Opacity = 0,
            Fill = new RadialGradientBrush(Ui.Brush("#B5C4A2FF").Color,
                Ui.Brush(name.StartsWith("Work", StringComparison.Ordinal) ? "#E415846C" : "#E46F32DB").Color)
        };
        System.Windows.Automation.AutomationProperties.SetName(wedge, name.Replace('\n', ' '));
        var label = Ui.Label(name, 12, true);
        label.TextAlignment = TextAlignment.Center;
        var icon = name.StartsWith("Work", StringComparison.Ordinal)
            ? RadialIcon("M 0,11 L 6,11 9,3 12,19 16,8 19,11 25,11")
            : name.StartsWith("Manage", StringComparison.Ordinal)
                ? RadialIcon("M 4,20 L 4,13 M 11,20 L 11,6 M 18,20 L 18,10")
                : Ui.Symbol(glyph, 23);
        var display = Ui.Column(icon, label);
        display.Width = 92;
        display.IsHitTestVisible = false;
        var shift = new TranslateTransform();
        display.RenderTransform = shift;
        var position = Pole((start + end) / 2, 103);
        Canvas.SetLeft(display, position.X - 46);
        Canvas.SetTop(display, position.Y - (name.Contains('\n') ? 24 : 20));
        surface.Children.Add(wedge);
        surface.Children.Add(glow);
        surface.Children.Add(display);
        void Highlight()
        {
            bool active = wedge.IsMouseOver || wedge.IsKeyboardFocused;
            UiMotion.Fade(glow, active ? 1 : 0, active ? 145 : 175);
            UiMotion.To(shift, TranslateTransform.YProperty, active && UiMotion.Enabled ? -2 : 0);
            wedge.Stroke = wedge.IsKeyboardFocused ? Ui.Accent : Ui.Brush(Ui.Dark ? "#777F86BA" : "#7F9692CD");
            wedge.StrokeThickness = wedge.IsKeyboardFocused ? 2 : .85;
            label.Foreground = active ? Brushes.White : Ui.Ink;
            if (icon is TextBlock glyphText) glyphText.Foreground = label.Foreground;
            else if (icon is Shape.Path path) path.Stroke = label.Foreground;
        }
        wedge.MouseEnter += (_, _) => Highlight();
        wedge.MouseLeave += (_, _) => Highlight();
        wedge.GotKeyboardFocus += (_, _) => Highlight();
        wedge.LostKeyboardFocus += (_, _) => Highlight();
        void Choose() { CloseRadial(); action(); }
        wedge.MouseLeftButtonDown += (_, _) => wedge.CaptureMouse();
        wedge.MouseLeftButtonUp += (_, _) =>
        {
            bool pressedHere = wedge.IsMouseCaptured;
            wedge.ReleaseMouseCapture();
            // With capture active, IsMouseOver alone is not a reliable hit test.
            if (pressedHere && geometry.FillContains(Mouse.GetPosition(wedge))) Choose();
        };
        wedge.KeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Enter or Key.Space)) return;
            e.Handled = true;
            Choose();
        };

        static FrameworkElement RadialIcon(string data) => new Shape.Path
        {
            Data = Geometry.Parse(data), Width = 25, Height = 24, Stretch = Stretch.Uniform,
            Stroke = Ui.Ink, StrokeThickness = 2.5, StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round, HorizontalAlignment = HorizontalAlignment.Center
        };
    }

    private static Point Pole(int degrees, double radius)
    {
        var t = degrees * Math.PI / 180;
        return new Point(161 + Math.Cos(t) * radius, 160 + Math.Sin(t) * radius);
    }

    private void PositionRadial(Window window)
    {
        var area = Ui.WorkArea(launcher);
        window.Left = launcher.Left - window.Width + 10 >= area.Left ? launcher.Left - window.Width + 10 : launcher.Left + launcher.Width - 10;
        window.Top = launcher.Top + launcher.Height / 2 - 160;
        Ui.KeepOnScreen(window, launcher);
    }

    private void CloseRadial(bool animate = false)
    {
        Window? window = radial;
        if (window is null) return;
        radial = null;
        if (animate && window.Content is FrameworkElement element) UiMotion.Leave(window, element);
        else window.Close();
    }

    private void RebuildShelf(bool newCapture = false)
    {
        shelf?.Close();
        shelf = null;
        if (!launcher.IsVisible) return;
        var stacked = library.Items("Captures").Where(x => x.Stacked).Reverse().ToArray();
        shelfOffset = Math.Clamp(shelfOffset, 0, Math.Max(0, stacked.Length - 5));
        var cards = stacked.Skip(shelfOffset).Take(5).ToArray();
        shelf = Ui.Window(topmost: true);
        shelf.Title = "VibeTower capture shelf";
        shelf.ShowActivated = false;
        shelf.Width = 119;
        shelf.Height = 45 + cards.Length * 19;
        var canvas = new Canvas { Background = Brushes.Transparent };
        var target = Ui.Frame(Ui.Label(cards.Length > 0 ? "   Captures" : "   Drop here", 11), radius: 10);
        target.Opacity = cards.Length > 0 ? .94 : .62;
        target.Width = 105;
        target.Height = 23;
        Canvas.SetTop(target, 18 + cards.Length * 19);
        Canvas.SetLeft(target, 7);
        target.MouseLeftButtonUp += (_, _) => OpenCaptureLibrary();
        target.ToolTip = stacked.Length > 5 ? "Scroll to see older captures" : "Open Capture Library";
        canvas.MouseWheel += (_, e) =>
        {
            int offset = Math.Clamp(shelfOffset + (e.Delta < 0 ? 1 : -1), 0, Math.Max(0, stacked.Length - 5));
            if (offset == shelfOffset) return;
            shelfOffset = offset;
            Dispatcher.BeginInvoke(() => RebuildShelf());
        };
        canvas.Children.Add(target);

        for (int i = cards.Length - 1; i >= 0; i--)
        {
            var card = cards[i];
            var thumbnail = Thumbnail(card);
            var item = Ui.Frame(thumbnail, radius: 6);
            item.Width = 94;
            item.Height = 34;
            item.ClipToBounds = true;
            item.Cursor = Cursors.Hand;
            item.ToolTip = card.Name;
            Canvas.SetTop(item, i * 19 + 3);
            Canvas.SetLeft(item, 12);
            Panel.SetZIndex(item, cards.Length - i);
            var hit = new Border { Width = 94, Height = i == cards.Length - 1 ? 34 : 19, Background = Brushes.Transparent, Cursor = Cursors.Hand,
                ToolTip = card.Name };
            item.VerticalAlignment = VerticalAlignment.Top;
            Canvas.SetTop(hit, i * 19 + 3);
            Canvas.SetLeft(hit, 12);
            var cardLift = new TranslateTransform();
            item.RenderTransform = cardLift;
            item.IsHitTestVisible = false;
            int depth = cards.Length - i;
            Panel.SetZIndex(hit, 30);
            hit.MouseEnter += (_, _) =>
            {
                Panel.SetZIndex(item, 20);
                UiMotion.To(cardLift, TranslateTransform.YProperty, UiMotion.Enabled ? -6 : 0, 170);
            };
            hit.MouseLeave += (_, _) =>
            {
                Panel.SetZIndex(item, depth);
                UiMotion.To(cardLift, TranslateTransform.YProperty, 0, 175);
            };
            hit.MouseLeftButtonUp += (_, _) => OpenPreview(card);
            Ui.Draggable(hit, async () => [await PrepareDrag(card)], item);
            canvas.Children.Add(item);
            canvas.Children.Add(hit);
            if (newCapture && i == 0) UiMotion.Fade(item, 1, 200, .2);
        }

        Ui.FileDrop(canvas, StackFiles);
        shelf.Content = canvas;
        PositionShelf(shelf);
        shelf.Show();
        Ui.ExcludeFromCapture(shelf);
    }

    private void PositionShelf(Window window)
    {
        window.Left = launcher.Left + (launcher.Width - window.Width) / 2;
        window.Top = launcher.Top + 61;
        Ui.KeepOnScreen(window, launcher);
    }

    private UIElement Thumbnail(Card card)
    {
        string path = card.Category == "Image" ? encoder.Source(card) : library.FilePath("Captures", card, "poster.jpg");
        if (File.Exists(path))
        {
            try { return new Image { Source = Encoder.Bitmap(path, 160), Stretch = Stretch.UniformToFill }; }
            catch (Exception) when (card.Category == "Video") { }
        }
        return Ui.Label(card.Category == "Video" ? "     ▶  Video" : "     Image", 11, true);
    }

    private bool StackFiles(string[] files)
    {
        if (selecting || processing || switchingStorage || recorder is not null) return false;
        var cards = library.Items("Captures");
        foreach (string file in files)
        {
            var card = cards.FirstOrDefault(x => string.Equals(encoder.Source(x), file, StringComparison.OrdinalIgnoreCase) ||
                Path.GetFileNameWithoutExtension(file) == Library.SafeName(x.Name) &&
                Path.GetFullPath(file).StartsWith(library.Location("Cache") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
            if (card is not null) Stack(card);
        }
        return true;
    }

    private void Stack(Card card)
    {
        card.Stacked = true;
        shelfOffset = 0;
        library.Save("Captures");
        Dispatcher.BeginInvoke(() => RebuildShelf(newCapture: true));
        foreach (var window in captureWindows.Where(x => Equals(x.Tag, card)).ToArray()) window.Close();
    }

    internal void RenderPreviews(string config, string target)
    {
        library = new Library(config);
        encoder = new Encoder(library);
        Ui.Dark = false;
        UiMotion.Reduced = true;
        SetupLauncher();
        string folder = Path.GetDirectoryName(target)!;
        Directory.CreateDirectory(folder);
        ToggleRadial();
        SavePreview(radial!, Path.Combine(folder, "menu.png"));
        CloseRadial();
        Ui.Dark = true;
        DrawLauncher();
        ToggleRadial();
        SavePreview(radial!, Path.Combine(folder, "menu-dark.png"));
        CloseRadial();
        Ui.Dark = false;
        DrawLauncher();
        library.Add("Skills", new Card { Name = "Design review", Category = "UI" });
        library.Add("Prompts", new Card { Name = "Character concept", Category = "Illustration",
            Icon = "✎", Text = "Describe the character’s silhouette, material, and lighting." });
        library.Add("Ideas", new Card { Name = "Floating workshop", Category = "Projects",
            Icon = "✷", Text = "Sketch a compact workspace with a window overlooking the city." });
        library.Add("Pulse", new Card { Name = "Review layout", DurationSeconds = 1500,
            Due = DateTimeOffset.UtcNow.AddMinutes(18) });
        foreach (string section in new[] { "Skills", "Prompts", "Ideas" })
        {
            var panel = new CollectionWindow(this, library, section);
            panel.Show(launcher, 1, null, library.Items(section)[0]);
            SavePreview(panel.Window, Path.Combine(folder, $"{section.ToLowerInvariant()}.png"));
            panel.Window.Close();
        }
        OpenPulse();
        SavePreview(pulseWindow!, Path.Combine(folder, "pulse.png"));
        pulseWindow!.Close();
        OpenSettings();
        if (settingsUsage is { IsCompleted: false } reading)
        {
            var frame = new DispatcherFrame();
            _ = reading.ContinueWith(_ => Dispatcher.Invoke(() => frame.Continue = false), TaskScheduler.Default);
            Dispatcher.PushFrame(frame);
        }
        var window = settingsWindow!;
        SavePreview(window, target);
        window.Close();
        launcher.Close();

        static void SavePreview(Window window, string name)
        {
            window.UpdateLayout();
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)window.ActualWidth,
                (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render((Visual)window.Content);
            var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
            png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
            using var file = File.Create(name);
            png.Save(file);
        }
    }

    private async Task Quit()
    {
        if (quitting) return;
        if (selecting || processing || pendingExports != 0 || IsImporting || switchingStorage)
        {
            Ui.Message(launcher, "VibeTower is saving. Try again when the operation finishes.");
            return;
        }
        quitting = true;
        if (recorder is not null)
        {
            try { await recorder.Stop(); }
            catch (Exception e) { Ui.Error(launcher, e); }
        }
        pulseTick.Stop();
        tray?.Dispose();
        Shutdown();
    }
}
