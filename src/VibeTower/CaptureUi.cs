using Microsoft.Win32;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using PixelRect = System.Drawing.Rectangle;

namespace VibeTower;

internal sealed partial class App
{
    private Window? captureLibraryWindow;
    private Action? CaptureListChanged;

    private async void Capture(bool video)
    {
        if (selecting || processing || switchingStorage || recorder is not null) return;
        selecting = true;
        launcher.Hide();
        shelf?.Hide();
        Window[] hidden = captureWindows.Where(x => x.IsVisible).ToArray();
        foreach (Window window in hidden) window.Hide();
        try
        {
            var selection = new Selection();
            var region = await selection.Pick(video);
            if (region is null) return;
            await Task.Delay(70);
            if (video)
            {
                await Record(region.Value);
            }
            else
            {
                var card = await encoder.Screenshot(region.Value);
                card.OutputFormat = selection.Format;
                card.OutputQuality = selection.Quality;
                library.Save("Captures");
                OpenPreview(card, region.Value);
                CaptureListChanged?.Invoke();
            }
        }
        catch (Exception error) { Ui.Error(launcher, error); }
        finally
        {
            selecting = false;
            launcher.Show();
            shelf?.Show();
            foreach (Window window in hidden)
                if (captureWindows.Contains(window)) window.Show();
        }
    }

    private async Task Record(PixelRect region)
    {
        recorder = new Recorder(library, region, Math.Clamp(library.Settings.RecordingLevel, 1, 5));
        var current = recorder;
        try { await current.Resume(); }
        catch { recorder = null; throw; }

        Window[] outline =
        [
            Strip(new PixelRect(region.X - 3, region.Y - 3, region.Width + 6, 3)),
            Strip(new PixelRect(region.X - 3, region.Bottom, region.Width + 6, 3)),
            Strip(new PixelRect(region.X - 3, region.Y, 3, region.Height)),
            Strip(new PixelRect(region.Right, region.Y, 3, region.Height))
        ];
        var controls = Ui.Window(topmost: true);
        controls.Title = "Recording controls";
        controls.SizeToContent = SizeToContent.WidthAndHeight;
        var lamp = new System.Windows.Shapes.Ellipse { Width = 10, Height = 10, Fill = Ui.Brush("#FF4E71"),
            Margin = new Thickness(2, 0, 7, 0) };
        var status = GlassStyle.MediaLabel("Recording…", 13, true);
        var elapsed = GlassStyle.MediaLabel("00:00:00", 16, true);
        elapsed.Margin = new Thickness(13, 0, 12, 0);
        var info = GlassStyle.MediaLabel(current.AudioWarning ?? "", 11);
        info.Visibility = info.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        var format = GlassStyle.MediaChoices(Encoder.VideoFormats, "MP4");
        var quality = new QualityPicker(current.Level, media: true);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(340) };
        bool checkingQuota = false;
        long lastQuota = -5;
        bool transitioning = false;
        bool finishing = false;
        var pause = GlassStyle.IconButton("pause", "Pause or resume", () => { }, PanelTone.Media, 34);
        var stop = GlassStyle.IconButton("stop", "Stop recording", () => { }, PanelTone.Media, 34);
        var close = GlassStyle.IconButton("close", "Finish recording", controls.Close, PanelTone.Media, 30);
        pause.Click += async (_, _) =>
        {
            if (transitioning) return;
            transitioning = true;
            pause.IsEnabled = stop.IsEnabled = false;
            try
            {
                if (current.Running) await current.Pause();
                else await current.Resume();
                status.Text = current.Running ? "Recording…" : "Paused";
                pause.Content = GlassStyle.Icon(current.Running ? "pause" : "play", 15, GlassStyle.Ink(PanelTone.Media));
                lamp.Fill = Ui.Brush(current.Running ? "#FF4E71" : "#F5C067");
                foreach (Window edge in outline)
                    if (edge.Content is Border strip) UiMotion.Fade(strip, current.Running ? 1 : .48, 185);
            }
            catch (Exception error) { Ui.Error(controls, error); }
            finally { transitioning = false; pause.IsEnabled = stop.IsEnabled = true; }
        };
        stop.Click += async (_, _) => await Finish();
        timer.Tick += async (_, _) =>
        {
            if (quitting) { timer.Stop(); return; }
            elapsed.Text = current.Elapsed.ToString(@"hh\:mm\:ss");
            if (!transitioning && current.EncoderExited)
            {
                ShowInfo("Capture stopped. Recovering recording…");
                _ = Finish();
            }
            long quota = library.Settings.LimitsMiB.GetValueOrDefault("Captures");
            if (quota <= 0 || checkingQuota || transitioning || (long)current.Elapsed.TotalSeconds - lastQuota < 3) return;
            lastQuota = (long)current.Elapsed.TotalSeconds;
            checkingQuota = true;
            try
            {
                if (await Task.Run(() => library.UsedBytes("Captures")) >= quota * 1024L * 1024L && !transitioning)
                {
                    ShowInfo("Storage limit reached. Saving recording…");
                    _ = Finish();
                }
            }
            catch (Exception error) { ShowInfo(error.Message); }
            finally { checkingQuota = false; }
        };
        controls.Closing += (_, e) => { if (!finishing && !quitting) { e.Cancel = true; _ = Finish(); } };
        var options = Ui.Row(GlassStyle.MediaLabel("Format"), format, GlassStyle.MediaLabel("Quality"), quality);
        options.Margin = new Thickness(2, 3, 0, 0);
        var bar = Ui.Column(Ui.Row(lamp, status, elapsed, pause, stop, close), options, info);
        info.MaxWidth = 290;
        bar.Margin = new Thickness(9, 4, 8, 5);
        var frame = Ui.Frame(bar, radius: 16, tone: PanelTone.Media);
        frame.Margin = new Thickness(10);
        controls.Content = frame;
        UiMotion.Enter(frame, offset: 4);
        controls.Show();
        PlaceToolbar(controls, region);
        Ui.ExcludeFromCapture(controls);
        timer.Start();

        void ShowInfo(string message)
        {
            info.Text = message;
            info.Visibility = Visibility.Visible;
        }

        async Task Finish()
        {
            if (transitioning || finishing) return;
            transitioning = true;
            processing = true;
            timer.Stop();
            pause.IsEnabled = stop.IsEnabled = false;
            status.Text = "Saving…";
            foreach (Window bar in outline) bar.Close();
            string selection = (string)format.SelectedItem;
            int level = (int)quality.Value;
            try
            {
                var result = await current.Stop();
                if (result is not null)
                {
                    result.OutputFormat = selection;
                    result.OutputQuality = level;
                    library.Save("Captures");
                    OpenPreview(result, region);
                    CaptureListChanged?.Invoke();
                }
                else Ui.Message(controls, "The recording did not contain any frames.");
            }
            catch (Exception error) { Ui.Error(controls, error); }
            finally
            {
                recorder = null;
                processing = false;
                finishing = true;
                controls.Close();
            }
        }
    }

    private static Window Strip(PixelRect rectangle)
    {
        var window = Ui.Window(topmost: true);
        window.ShowActivated = false;
        window.IsHitTestVisible = false;
        window.Width = rectangle.Width;
        window.Height = rectangle.Height;
        var horizontal = rectangle.Width > rectangle.Height;
        var tile = new Rect(0, 0, horizontal ? 14 : 3, horizontal ? 3 : 14);
        var band = new Rect(0, 0, horizontal ? 8 : 3, horizontal ? 3 : 8);
        var drawing = new DrawingGroup();
        drawing.Children.Add(new GeometryDrawing(Ui.Brush("#7957BAFD"), null, new RectangleGeometry(tile)));
        drawing.Children.Add(new GeometryDrawing(Ui.Brush("#FFF9EEFF"), null, new RectangleGeometry(band)));
        var ink = new DrawingBrush(drawing) { ViewportUnits = BrushMappingMode.Absolute, Viewport = tile, TileMode = TileMode.Tile };
        var strip = new Border { Background = ink };
        window.Content = strip;
        UiMotion.Flash(strip, milliseconds: 230);
        window.Show();
        Ui.Pixels(window, rectangle);
        Ui.ExcludeFromCapture(window);
        return window;
    }

    private static void PlaceToolbar(Window window, PixelRect region)
    {
        var area = System.Windows.Forms.Screen.FromRectangle(region).WorkingArea;
        var dpi = VisualTreeHelper.GetDpi(window);
        int width = (int)Math.Ceiling(window.ActualWidth * dpi.DpiScaleX);
        int height = (int)Math.Ceiling(window.ActualHeight * dpi.DpiScaleY);
        int x = Math.Max(area.Left, Math.Min(region.Right - width, area.Right - width));
        int y = region.Top - height - 4;
        if (y < area.Top) y = Math.Min(region.Bottom + 4, Math.Max(area.Bottom - height, area.Top));
        Ui.Pixels(window, new PixelRect(x, y, width, height));
    }

    private async Task<string> PrepareDrag(Card card)
    {
        if (switchingStorage) throw new IOException("The library is changing location.");
        var formats = card.Category == "Video" ? Encoder.VideoFormats : Encoder.ImageFormats;
        string format = formats.Contains(card.OutputFormat) ? card.OutputFormat : formats[0];
        int quality = card.OutputQuality > 0 ? card.OutputQuality : card.Category == "Video" ? card.DurationSeconds : 5;
        pendingExports++;
        try { return await encoder.Output(card, format, quality); }
        finally { pendingExports--; }
    }

    private void OpenPreview(Card card, PixelRect? region = null)
    {
        if (switchingStorage) return;
        bool video = card.Category == "Video";
        var item = new PanelWindow(video ? "Recording" : "Screenshot", 466, 353, topmost: true,
            icon: video ? "video" : "camera", tone: PanelTone.Media);
        var window = item.Window;
        window.Tag = card;
        captureWindows.Add(window);
        window.Closed += (_, _) => captureWindows.Remove(window);
        window.MinHeight = 180;
        var formats = video ? Encoder.VideoFormats : Encoder.ImageFormats;
        string currentFormat = formats.Contains(card.OutputFormat) ? card.OutputFormat : formats[0];
        int level = card.OutputQuality > 0 ? card.OutputQuality : video ? card.DurationSeconds : 5;
        string? prepared = null;
        bool isClosed = false;
        window.Closed += (_, _) => isClosed = true;
        int revision = 0;
        var format = GlassStyle.MediaChoices(formats, currentFormat);
        var quality = new QualityPicker(level, media: true);
        var status = GlassStyle.MediaLabel("Preparing file…", 11);
        status.Opacity = .84;
        var stash = GlassStyle.IconButton("shelf", "Add to capture shelf", () => Stack(card), PanelTone.Media, 31);
        var save = GlassStyle.IconButton("save", "Save a copy", () => { }, PanelTone.Media, 31);
        save.IsEnabled = false;
        save.Click += async (_, _) =>
        {
            if (prepared is not { } path) return;
            var dialog = new OpenFolderDialog { Title = "Save a copy to this folder", InitialDirectory = library.Settings.LastExportFolder };
            if (dialog.ShowDialog(window) != true) return;
            string target = Library.UniqueFile(dialog.FolderName, Path.GetFileName(path));
            save.IsEnabled = false;
            pendingExports++;
            try
            {
                await Task.Run(() => File.Copy(path, target));
                library.Settings.LastExportFolder = dialog.FolderName;
                library.SaveSettings();
                status.Text = $"Saved {Path.GetFileName(target)}";
                if (UiMotion.Enabled) UiMotion.Flash(status);
            }
            catch (Exception error) { Ui.Error(window, error); }
            finally { pendingExports--; save.IsEnabled = prepared is not null; }
        };
        var tools = Ui.Row(GlassStyle.MediaLabel("Format"), format, GlassStyle.MediaLabel("Quality"), quality);
        var commands = Ui.Row(stash, save);
        var actions = new DockPanel { Children = { commands, tools } };
        DockPanel.SetDock(commands, Dock.Right);
        var toolbar = Ui.Column(actions, status);
        toolbar.Margin = new Thickness(8, 3, 8, 6);
        var visual = new Border
        {
            Background = Ui.Brush("#1A1330"), BorderBrush = Ui.Brush("#C19AFF"), BorderThickness = new Thickness(1.5),
            CornerRadius = new CornerRadius(8), ClipToBounds = true,
            Effect = new DropShadowEffect { Color = Ui.Tint, BlurRadius = 13, ShadowDepth = 0, Opacity = .75 },
            Margin = new Thickness(8, 3, 8, 3)
        };

        void Populate(Border frame)
        {
            if (video)
            {
                var media = new MediaElement
                {
                    Source = new Uri(encoder.Source(card)), LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Close,
                    Stretch = Stretch.Uniform, ScrubbingEnabled = true
                };
                bool playing = false;
                var play = GlassStyle.IconButton("play", "Play or pause", () =>
                {
                    if (playing) media.Pause(); else media.Play();
                    playing = !playing;
                }, PanelTone.Media);
                var reset = GlassStyle.IconButton("reset", "Restart video", () => media.Position = TimeSpan.Zero, PanelTone.Media);
                media.MediaEnded += (_, _) => { playing = false; media.Position = TimeSpan.Zero; media.Pause(); };
                media.MediaFailed += (_, e) => status.Text = $"Playback unavailable. {e.ErrorException.Message}";
                media.Loaded += (_, _) => { media.Play(); media.Pause(); };
                var player = new DockPanel();
                var playerControls = Ui.Row(play, reset);
                DockPanel.SetDock(playerControls, Dock.Bottom);
                player.Children.Add(playerControls);
                player.Children.Add(media);
                frame.Child = player;
                window.Closed += (_, _) => media.Close();
            }
            else
            {
                frame.Child = new Image { Source = Encoder.Bitmap(encoder.Source(card)), Stretch = Stretch.Uniform };
            }
            Ui.Draggable(frame, () => Task.FromResult(prepared is null ? Array.Empty<string>() : new[] { prepared }),
                beginDrag: files => ShowCaptureDropTarget(card, files));
        }

        if (region is PixelRect pixels && !video)
        {
            var imageWindow = Ui.Window(topmost: true);
            imageWindow.Title = card.Name;
            imageWindow.Tag = card;
            captureWindows.Add(imageWindow);
            imageWindow.Width = pixels.Width + 6;
            imageWindow.Height = pixels.Height + 6;
            visual.BorderThickness = new Thickness(0);
            visual.Effect = null;
            visual.Background = Brushes.Transparent;
            visual.CornerRadius = new CornerRadius(0);
            void SetImageInset()
            {
                var dpi = VisualTreeHelper.GetDpi(imageWindow);
                visual.Margin = new Thickness(3 / dpi.DpiScaleX, 3 / dpi.DpiScaleY, 3 / dpi.DpiScaleX, 3 / dpi.DpiScaleY);
            }
            imageWindow.SourceInitialized += (_, _) => SetImageInset();
            imageWindow.DpiChanged += (_, _) => SetImageInset();
            Populate(visual);
            imageWindow.Content = new Grid { ClipToBounds = true, Children = { visual, new CaptureNeon() } };
            imageWindow.Closed += (_, _) => { captureWindows.Remove(imageWindow); if (!isClosed) window.Close(); };
            imageWindow.Show();
            Ui.Pixels(imageWindow, new PixelRect(pixels.X - 3, pixels.Y - 3, pixels.Width + 6, pixels.Height + 6));
            Ui.ExcludeFromCapture(imageWindow);
            window.Height = 115;
            window.MinHeight = 95;
            window.Closed += (_, _) => { if (captureWindows.Contains(imageWindow)) imageWindow.Close(); };
            item.Contents.Children.Add(toolbar);
        }
        else
        {
            Populate(visual);
            DockPanel.SetDock(toolbar, Dock.Bottom);
            item.Contents.Children.Add(toolbar);
            if (video) item.Contents.Children.Add(visual);
            else
            {
                visual.Margin = new Thickness(4);
                visual.BorderThickness = new Thickness(0);
                visual.Effect = null;
                item.Contents.Children.Add(new Grid
                {
                    Margin = new Thickness(9, 3, 9, 4), Children = { visual, new CaptureNeon(radius: 8) }
                });
            }
        }
        item.PlaceNear(launcher);
        window.Show();
        Ui.ExcludeFromCapture(window);
        if (region is PixelRect near)
        {
            if (!video) PlaceToolbar(window, near);
            else
            {
                var area = System.Windows.Forms.Screen.FromRectangle(near).WorkingArea;
                var dpi = VisualTreeHelper.GetDpi(window);
                int w = (int)(window.Width * dpi.DpiScaleX);
                int h = (int)(window.Height * dpi.DpiScaleY);
                Ui.Pixels(window, new PixelRect(Math.Max(area.Left, Math.Min(near.X, area.Right - w)),
                    Math.Max(area.Top, Math.Min(near.Y, area.Bottom - h)), w, h));
            }
        }

        var debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
        var exportGate = new SemaphoreSlim(1, 1);
        debounce.Tick += async (_, _) => { debounce.Stop(); await Prepare(); };
        format.SelectionChanged += (_, _) => UpdateOutput();
        quality.ValueChanged += (_, _) => UpdateOutput();
        window.Closed += (_, _) => { debounce.Stop(); revision++; };
        regenerateFiles[window] = Queue;
        window.Closed += (_, _) => regenerateFiles.Remove(window);
        _ = Prepare();

        void UpdateOutput()
        {
            Ui.Run(toolbar, () =>
            {
                card.OutputFormat = (string)format.SelectedItem;
                card.OutputQuality = (int)quality.Value;
                library.Save("Captures");
                Queue();
            });
        }

        void Queue()
        {
            revision++;
            prepared = null;
            save.IsEnabled = false;
            status.Text = "Preparing file…";
            debounce.Stop();
            debounce.Start();
        }

        async Task Prepare()
        {
            int version = ++revision;
            string target = (string)format.SelectedItem;
            int qualityLevel = (int)quality.Value;
            pendingExports++;
            await exportGate.WaitAsync();
            try
            {
                if (version != revision) return;
                string path = await encoder.Output(card, target, qualityLevel);
                if (isClosed || revision != version) return;
                prepared = path;
                save.IsEnabled = true;
                status.Text = $"{target}   ·   Quality {qualityLevel}/5   ·   Drag the preview to copy the file";
            }
            catch (Exception error) { if (!isClosed && revision == version) status.Text = error.Message; }
            finally { exportGate.Release(); pendingExports--; }
        }
    }

    private void CloseCapturePreviews(Card card)
    {
        foreach (var window in captureWindows.Where(x => Equals(x.Tag, card)).ToArray())
            if (captureWindows.Contains(window)) window.Close();
    }

    private void DeleteCapture(Card card, Window? owner)
    {
        if (StorageBusy)
        {
            Ui.Message(owner, "Wait for capture and file operations to finish.");
            return;
        }
        if (Ui.Message(owner, $"Delete {card.Name} from VibeTower?",
            buttons: MessageBoxButton.YesNo, image: MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        if (StorageBusy || !library.Items("Captures").Contains(card)) return;
        CloseCapturePreviews(card);
        try { library.Delete("Captures", card); }
        finally
        {
            RebuildShelf();
            CaptureListChanged?.Invoke();
        }
    }

    private void OpenCaptureLibrary()
    {
        if (switchingStorage) return;
        if (captureLibraryWindow is not null) { captureLibraryWindow.Activate(); return; }
        var panel = new PanelWindow("Capture Library", 470, 430, icon: "shelf");
        captureLibraryWindow = panel.Window;
        panel.Window.Closed += (_, _) => { captureLibraryWindow = null; CaptureListChanged = null; };
        var list = Ui.Column();
        list.Margin = new Thickness(11);
        panel.Contents.Children.Add(Ui.Scroll(list));
        void Render()
        {
            list.Children.Clear();
            if (library.Items("Captures").Count == 0)
                list.Children.Add(Ui.Label("Capture something to see it here.", 13));
            foreach (var card in library.Items("Captures").AsEnumerable().Reverse())
            {
                var icon = GlassStyle.Icon(card.Category == "Video" ? "video" : "image", 17, Ui.Accent);
                icon.Margin = new Thickness(0, 0, 7, 0);
                var title = Ui.Label(card.Name, 13, true);
                title.TextWrapping = TextWrapping.NoWrap;
                title.TextTrimming = TextTrimming.CharacterEllipsis;
                var caption = new DockPanel { Children = { icon, title } };
                var name = Ui.Button("", () => OpenPreview(card), $"Open {card.Name}");
                name.Content = caption;
                name.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                Ui.Draggable(name, async () => [await PrepareDrag(card)]);
                var actions = Ui.Row(
                    Ui.Button(card.Stacked ? "Unshelf" : "Shelf", () =>
                    {
                        if (switchingStorage) return;
                        card.Stacked = !card.Stacked;
                        library.Save("Captures");
                        RebuildShelf();
                        Render();
                    }),
                    GlassStyle.IconButton("close", $"Delete {card.Name}", () => DeleteCapture(card, panel.Window)));
                DockPanel.SetDock(actions, Dock.Right);
                var row = new DockPanel { Margin = new Thickness(0, 0, 0, 5), Children = { actions, name } };
                list.Children.Add(row);
            }
        }
        CaptureListChanged = Render;
        Render();
        panel.PlaceNear(launcher);
        panel.Window.Show();
    }
}
