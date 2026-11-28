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
        if (args.Contains("--install-media-engine"))
        {
            try { MediaSetup.Install().GetAwaiter().GetResult(); return 0; }
            catch (Exception error)
            {
                File.WriteAllText(Path.Combine(Path.GetTempPath(), "VibeTower-media-setup.log"), error.ToString());
                return 1;
            }
        }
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
        var badge = Ui.Frame(Ui.StarIcon(33), radius: 14);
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
        badge.MouseLeftButtonDown += (_, e) => { launcherOrigin = e.GetPosition(badge); badge.CaptureMouse(); };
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
        if (radial is not null) { CloseRadial(); return; }
        radial = Ui.Window(topmost: true);
        radial.Title = "VibeTower menu";
        radial.Width = 322;
        radial.Height = 358;
        radial.KeyDown += (_, e) => { if (e.Key == Key.Escape) CloseRadial(); };
        radial.Deactivated += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            if (radial is { IsActive: false } && !launcher.IsMouseOver) CloseRadial();
        });
        var surface = new Canvas { Width = 322, Height = 358 };
        var ring = new Shape.Ellipse { Width = 290, Height = 290, Fill = Ui.Glass(), Stroke = Ui.Brush("#CFE4D2FF"), StrokeThickness = 1.5,
            Effect = new DropShadowEffect { Color = Ui.Tint, Opacity = .75, BlurRadius = 24, ShadowDepth = 0 } };
        Canvas.SetTop(ring, 15);
        Canvas.SetLeft(ring, 16);
        surface.Children.Add(ring);

        var buttons = new (string Name, string Icon, int Start, int End, Action Click)[]
        {
            ("Screenshot", "\uE722", -125, -55, () => Capture(false)), ("Record", "\uE714", -55, 20, () => Capture(true)),
            ("Prompt", "\uE8BD", 20, 65, () => OpenCollection("Prompts")), ("Ideas", "\uEA80", 65, 112, () => OpenCollection("Ideas")),
            ("Manage\nSkill", "\uE9D5", 112, 154, () => OpenCollection("Skills")), ("Work\nPulse", "\uE95E", 154, 235, OpenPulse)
        };
        foreach (var button in buttons) AddWedge(surface, button.Name, button.Icon, button.Start, button.End, button.Click);
        var center = Ui.Frame(Ui.StarIcon(43), radius: 47);
        center.Width = center.Height = 88;
        Canvas.SetTop(center, 116);
        Canvas.SetLeft(center, 117);
        surface.Children.Add(center);

        var settings = Ui.Button("⚙  Settings", () => { CloseRadial(); OpenSettings(); }, "Settings");
        Canvas.SetTop(settings, 317);
        Canvas.SetLeft(settings, 112);
        surface.Children.Add(settings);
        radial.Content = surface;
        PositionRadial(radial);
        radial.Show();
        Ui.ExcludeFromCapture(radial);
        radial.Activate();
    }

    private void AddWedge(Canvas surface, string name, string glyph, int start, int end, Action action)
    {
        var geometry = new StreamGeometry();
        using (var drawing = geometry.Open())
        {
            drawing.BeginFigure(Pole(start, 46), true, true);
            drawing.LineTo(Pole(start, 143), true, false);
            drawing.ArcTo(Pole(end, 143), new Size(143, 143), 0, false, SweepDirection.Clockwise, true, false);
            drawing.LineTo(Pole(end, 46), true, false);
            drawing.ArcTo(Pole(start, 46), new Size(46, 46), 0, false, SweepDirection.Counterclockwise, true, false);
        }
        geometry.Freeze();
        var wedge = new Shape.Path { Data = geometry, Stroke = Ui.Brush(Ui.Dark ? "#727D68AA" : "#78AC9DDC"),
            StrokeThickness = .75, Fill = Brushes.Transparent, Cursor = Cursors.Hand, Focusable = true };
        System.Windows.Automation.AutomationProperties.SetName(wedge, name.Replace('\n', ' '));
        var label = Ui.Label(name, 12, true);
        label.TextAlignment = TextAlignment.Center;
        var display = Ui.Column(Ui.Symbol(glyph, 22), label);
        display.Width = 92;
        display.IsHitTestVisible = false;
        var position = Pole((start + end) / 2, 100);
        Canvas.SetLeft(display, position.X - 46);
        Canvas.SetTop(display, position.Y - (name.Contains('\n') ? 24 : 20));
        surface.Children.Add(wedge);
        surface.Children.Add(display);
        void Highlight(bool active)
        {
            wedge.Fill = active ? new RadialGradientBrush(Ui.Brush("#63C496FF").Color, Ui.Brush("#D6803BEC").Color) : Brushes.Transparent;
            label.Foreground = active ? Brushes.White : Ui.Ink;
            ((TextBlock)display.Children[0]).Foreground = label.Foreground;
        }
        wedge.MouseEnter += (_, _) => Highlight(true);
        wedge.MouseLeave += (_, _) => Highlight(false);
        wedge.GotKeyboardFocus += (_, _) => Highlight(true);
        wedge.LostKeyboardFocus += (_, _) => Highlight(false);
        void Choose() { CloseRadial(); action(); }
        wedge.MouseLeftButtonUp += (_, _) => Choose();
        wedge.KeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Space) Choose(); };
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

    private void CloseRadial()
    {
        Window? window = radial;
        if (window is null) return;
        radial = null;
        window.Close();
    }

    private void RebuildShelf()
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
        shelf.Height = 30 + cards.Length * 19;
        var canvas = new Canvas { Background = Brushes.Transparent };
        var target = Ui.Frame(Ui.Label(cards.Length > 0 ? "   Captures" : "   Drop here", 11), radius: 10);
        target.Opacity = cards.Length > 0 ? .94 : .62;
        target.Width = 105;
        target.Height = 23;
        Canvas.SetTop(target, 3 + cards.Length * 19);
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
            var transform = new TranslateTransform();
            item.RenderTransform = transform;
            item.MouseEnter += (_, _) =>
            {
                Panel.SetZIndex(item, 50);
                transform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-4, TimeSpan.FromMilliseconds(100)));
            };
            item.MouseLeave += (_, _) =>
            {
                Panel.SetZIndex(item, 0);
                transform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(100)));
            };
            item.MouseLeftButtonUp += (_, _) => OpenPreview(card);
            Ui.Draggable(item, async () => [await PrepareDrag(card)]);
            canvas.Children.Add(item);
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
        Dispatcher.BeginInvoke(() => RebuildShelf());
        foreach (var window in captureWindows.Where(x => Equals(x.Tag, card)).ToArray()) window.Close();
    }

    internal void RenderPreviews(string config, string target)
    {
        library = new Library(config);
        encoder = new Encoder(library);
        Ui.Dark = false;
        SetupLauncher();
        string folder = Path.GetDirectoryName(target)!;
        Directory.CreateDirectory(folder);
        ToggleRadial();
        SavePreview(radial!, Path.Combine(folder, "menu.png"));
        CloseRadial();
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
