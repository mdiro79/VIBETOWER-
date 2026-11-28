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
        var badge = Ui.Frame(new Border
        {
            Child = star, CornerRadius = new CornerRadius(15), Margin = new Thickness(4),
            BorderBrush = GlassStyle.Rim(PanelTone.Media), BorderThickness = new Thickness(1),
            Background = GlassStyle.Gradient(("#A4A3EC", 0), ("#3D326F", .28), ("#1B1543", .73), ("#48219E", 1))
        }, radius: 19);
        badge.MouseEnter += (_, _) => UiMotion.To(lift, TranslateTransform.YProperty, UiMotion.Enabled ? -2 : 0);
        badge.MouseLeave += (_, _) => UiMotion.To(lift, TranslateTransform.YProperty, 0);
        badge.LostMouseCapture += (_, _) => UiMotion.To(lift, TranslateTransform.YProperty, badge.IsMouseOver && UiMotion.Enabled ? -2 : 0);
        badge.Margin = new Thickness(8);
        badge.Cursor = Cursors.Hand;
        badge.Focusable = true;
        System.Windows.Automation.AutomationProperties.SetName(badge, "Open VibeTower menu");
        badge.KeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Enter or Key.Space)) return;
            e.Handled = true;
            ToggleRadial();
        };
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
        var rim = Ui.Dark
            ? GlassStyle.Gradient(("#E7F4FF", 0), ("#83A7FF", .44), ("#AD87F9", .77), ("#ECDBFF", 1))
            : GlassStyle.Gradient(("#FFFFFF", 0), ("#F4F7FF", .46), ("#E4CBFF", .84), ("#FFFFFF", 1));
        var disc = new RadialGradientBrush { GradientOrigin = new Point(.44, .42), RadiusX = .51, RadiusY = .51 };
        foreach (var (color, offset) in Ui.Dark
            ? new[] { ("#F41D2249", 0d), ("#F41A214F", .77), ("#F03C54A0", .98), ("#FFA5BFFF", 1d) }
            : new[] { ("#F2CCCDF5", 0d), ("#F2D4D8F6", .74), ("#FCF5F7FF", .98), ("#FFFFFFFF", 1d) })
            disc.GradientStops.Add(new(Ui.Brush(color).Color, offset));
        var ring = new Shape.Ellipse { Width = 292, Height = 292, Fill = disc, Stroke = rim, StrokeThickness = 2,
            Effect = GlassStyle.Glow(Ui.Dark ? "#7198FF" : "#8D76ED", .65, 20, 0) };
        Canvas.SetTop(ring, 14);
        Canvas.SetLeft(ring, 15);
        surface.Children.Add(ring);

        var buttons = new (string Name, string Icon, int Start, int End, Action Click)[]
        {
            ("Screenshot", "camera", -119, -61, () => Capture(false)),
            ("Record", "video", -59, -1, () => Capture(true)),
            ("Prompt", "prompt", 1, 59, () => OpenCollection("Prompts")),
            ("Ideas", "ideas", 61, 119, () => OpenCollection("Ideas")),
            ("Skills", "skills", 121, 179, () => OpenCollection("Skills")),
            ("Work Pulse", "pulse", 181, 239, OpenPulse)
        };
        foreach (var button in buttons) AddWedge(surface, button.Name, button.Icon, button.Start, button.End, button.Click);
        var centerFill = new RadialGradientBrush { GradientOrigin = new Point(.3, .2), RadiusX = .62, RadiusY = .62 };
        foreach (var (color, offset) in Ui.Dark
            ? new[] { ("#7772A4", 0d), ("#201B49", .62), ("#161533", .92), ("#7774C2", 1d) }
            : new[] { ("#FFFFFF", 0d), ("#F5EBFF", .46), ("#E2DCF8", .82), ("#FFFFFF", 1d) })
            centerFill.GradientStops.Add(new(Ui.Brush(color).Color, offset));
        var center = Ui.Frame(Ui.StarIcon(49), radius: 51);
        center.Width = center.Height = 100;
        center.BorderThickness = new Thickness(1.7);
        center.BorderBrush = rim;
        center.Background = centerFill;
        center.Effect = GlassStyle.Glow(Ui.Dark ? "#7771D5" : "#9580D8", .55, 12, 1);
        Canvas.SetTop(center, 110);
        Canvas.SetLeft(center, 111);
        surface.Children.Add(center);

        var settings = GlassStyle.IconButton("settings", "Settings", () => { CloseRadial(); OpenSettings(); }, size: 27);
        settings.Opacity = .84;
        Canvas.SetTop(settings, 318);
        Canvas.SetLeft(settings, 145);
        surface.Children.Add(settings);
        radial.Content = surface;
        PositionRadial(radial);
        UiMotion.Enter(surface, scale: .90, offset: 5, milliseconds: 340);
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
        var (color, ink) = glyph switch
        {
            "camera" => ("#1672AC", "#63F3FF"),
            "video" => ("#8141BA", "#F6A4FF"),
            "pulse" => ("#087B63", "#79F5C6"),
            "prompt" => ("#414BC2", "#A7BAFF"),
            "ideas" => ("#8750B8", "#E3BAFF"),
            _ => ("#5246B2", "#C5BCFF")
        };
        var restEdge = Ui.Brush(Ui.Dark ? "#787E98D7" : "#778373AE");
        var wedge = new Shape.Path { Data = geometry, Stroke = restEdge, StrokeThickness = 1,
            Fill = GlassStyle.Gradient((Ui.Dark ? "#275E72B7" : "#84FFFFFF", 0), ("#163C327B", 1)),
            Cursor = Cursors.Hand, Focusable = true };
        var glow = new Shape.Path
        {
            Data = geometry, IsHitTestVisible = false, Opacity = 0,
            Stroke = Ui.Brush(ink), StrokeThickness = 1.5,
            Fill = GlassStyle.Gradient(("#345783", 0), (color, .7), ("#282758", 1)),
            Effect = GlassStyle.Glow(color, .68, 13, 0)
        };
        System.Windows.Automation.AutomationProperties.SetName(wedge, name.Replace('\n', ' '));
        var label = Ui.Label(name, 14, true);
        label.TextAlignment = TextAlignment.Center;
        var idleInk = Ui.Dark ? Ui.Brush(ink) : Ui.Ink;
        var iconHost = new ContentControl { Content = GlassStyle.Icon(glyph, 25, idleInk), Margin = new Thickness(0, 0, 0, 4) };
        var display = Ui.Column(iconHost, label);
        display.Width = 92;
        display.IsHitTestVisible = false;
        var shift = new TranslateTransform();
        display.RenderTransform = shift;
        var position = Pole((start + end) / 2, 102);
        Canvas.SetLeft(display, position.X - 46);
        Canvas.SetTop(display, position.Y - (name.Contains('\n') ? 27 : 23));
        surface.Children.Add(wedge);
        surface.Children.Add(glow);
        surface.Children.Add(display);
        void Highlight()
        {
            bool active = wedge.IsMouseOver || wedge.IsKeyboardFocused;
            UiMotion.Fade(glow, active ? 1 : 0, active ? 220 : 260);
            UiMotion.To(shift, TranslateTransform.YProperty, active && UiMotion.Enabled ? -3 : 0, 230);
            wedge.Stroke = wedge.IsKeyboardFocused ? Ui.Accent : restEdge;
            wedge.StrokeThickness = wedge.IsKeyboardFocused ? 2 : .85;
            label.Foreground = active ? Brushes.White : Ui.Ink;
            iconHost.Content = GlassStyle.Icon(glyph, 25, active ? Ui.Brush(ink) : idleInk);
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
        if (cards.Length == 0) return;
        shelf = Ui.Window(topmost: true);
        shelf.Title = "VibeTower capture shelf";
        shelf.ShowActivated = false;
        shelf.Width = 158;
        shelf.Height = 35 + cards.Length * 59 + 6;
        var list = Ui.Column();
        list.Background = Brushes.Transparent;
        var shelfIcon = GlassStyle.Icon("shelf", 15, Ui.Accent);
        shelfIcon.Margin = new Thickness(0, 0, 6, 0);
        var target = Ui.Button("", OpenCaptureLibrary, "Open Capture Library");
        target.Height = 29;
        target.Content = Ui.Row(shelfIcon, Ui.Label("Captures", 12, true));
        target.Margin = new Thickness(4, 2, 4, 4);
        list.Children.Add(target);
        list.MouseWheel += (_, e) =>
        {
            int offset = Math.Clamp(shelfOffset + (e.Delta < 0 ? 1 : -1), 0, Math.Max(0, stacked.Length - 5));
            if (offset == shelfOffset) return;
            shelfOffset = offset;
            e.Handled = true;
            Dispatcher.BeginInvoke(() => RebuildShelf());
        };

        for (int i = 0; i < cards.Length; i++)
        {
            var card = cards[i];
            var picture = Thumbnail(card);
            var pictogram = new Border
            {
                Width = 22, Height = 22, CornerRadius = new CornerRadius(6),
                Background = Ui.Brush("#E421224A"), Margin = new Thickness(6),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
                Child = GlassStyle.Icon(card.Category == "Video" ? "play" : "image", 13, Brushes.White)
            };
            var thumbnail = new Grid { ClipToBounds = true, IsHitTestVisible = false, Children = { picture, pictogram } };
            var preview = Ui.Button("", () => OpenPreview(card), $"Open {card.Name}", tone: PanelTone.Media);
            preview.Content = thumbnail;
            preview.Height = 54;
            preview.Margin = new Thickness(0);
            preview.Padding = new Thickness(1);
            preview.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            preview.VerticalContentAlignment = VerticalAlignment.Stretch;
            Ui.Draggable(preview, async () => [await PrepareDrag(card)]);

            var remove = GlassStyle.IconButton("close", $"Delete {card.Name}", () => DeleteCapture(card, shelf), PanelTone.Media, 28);
            remove.HorizontalAlignment = HorizontalAlignment.Right;
            remove.VerticalAlignment = VerticalAlignment.Top;
            remove.Margin = new Thickness(0, 4, 4, 0);
            remove.Background = Ui.Brush("#F0361938");
            remove.BorderBrush = Ui.Brush("#F790B7");
            var tile = new Grid { Margin = new Thickness(4, 0, 4, 5), Children = { preview, remove } };
            list.Children.Add(tile);
            if (newCapture && i == 0) UiMotion.Enter(tile, offset: -5, milliseconds: 300);
        }

        Ui.FileDrop(list, StackFiles);
        shelf.Content = list;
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

    private Action ShowCaptureDropTarget(Card card, string[] files)
    {
        if (!launcher.IsVisible || files.Length != 1) return () => { };
        var drop = Ui.Window(topmost: true);
        drop.Title = "Dock capture";
        drop.ShowActivated = false;
        drop.Width = 158;
        drop.Height = 45;

        var caption = GlassStyle.MediaLabel("Drop here", 13, true);
        var icon = GlassStyle.Icon("shelf", 16, Ui.Brush("#63F3FF"));
        icon.Margin = new Thickness(0, 0, 7, 0);
        var content = Ui.Row(icon, caption);
        content.HorizontalAlignment = HorizontalAlignment.Center;
        var frame = Ui.Frame(content, radius: 11, tone: PanelTone.Media);
        frame.Margin = new Thickness(4);
        frame.BorderThickness = new Thickness(2);
        frame.BorderBrush = GlassStyle.Gradient(("#63F3FF", 0), ("#AA89FF", .5), ("#F18FFF", 1));
        frame.Effect = GlassStyle.Glow("#AA89FF", .76, 10, 0);
        Ui.FileDrop(frame, paths =>
        {
            if (paths.Length != 1 || !string.Equals(paths[0], files[0], StringComparison.OrdinalIgnoreCase) ||
                !library.Items("Captures").Contains(card))
                return false;
            Stack(card);
            return true;
        });
        drop.Content = frame;
        PositionShelf(drop);
        drop.Show();
        Ui.ExcludeFromCapture(drop);
        return drop.Close;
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
        Dispatcher.BeginInvoke(() =>
        {
            CloseCapturePreviews(card);
            RebuildShelf(newCapture: true);
            CaptureListChanged?.Invoke();
        });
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
