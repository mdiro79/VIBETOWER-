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
            var region = await new Selection().Pick(video);
            if (region is null) return;
            await Task.Delay(70);
            if (video)
            {
                await Record(region.Value);
            }
            else
            {
                var card = await encoder.Screenshot(region.Value);
                OpenPreview(card, region.Value);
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
        var status = Ui.Label("●  Recording", 13, true);
        status.Foreground = Ui.Brush(Ui.Dark ? "#FF92AB" : "#8C2151");
        var elapsed = Ui.Label("00:00", 16, true);
        var info = Ui.Label(current.AudioWarning ?? $"Capture quality  {current.Level}/5", 11);
        var format = Ui.Choices(Encoder.VideoFormats, "MP4");
        var quality = new Slider { Minimum = 1, Maximum = 5, TickFrequency = 1, IsSnapToTickEnabled = true,
            TickPlacement = System.Windows.Controls.Primitives.TickPlacement.BottomRight, Value = current.Level, Width = 72, Margin = new Thickness(5, 0, 3, 0), ToolTip = "Export quality (1–5)" };
        System.Windows.Automation.AutomationProperties.SetName(quality, "Export quality");
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(340) };
        bool checkingQuota = false;
        long lastQuota = -5;
        bool transitioning = false;
        bool finishing = false;
        var pause = Ui.Button("Pause", () => { }, "Pause or resume");
        var stop = Ui.Button("■  Stop", () => { }, "Stop recording", true);
        pause.Click += async (_, _) =>
        {
            if (transitioning) return;
            transitioning = true;
            pause.IsEnabled = stop.IsEnabled = false;
            try
            {
                if (current.Running) await current.Pause();
                else await current.Resume();
                status.Text = current.Running ? "●  Recording" : "Ⅱ  Paused";
                pause.Content = Ui.Label(current.Running ? "Pause" : "Resume");
            }
            catch (Exception error) { Ui.Error(controls, error); }
            finally { transitioning = false; pause.IsEnabled = stop.IsEnabled = true; }
        };
        stop.Click += async (_, _) => await Finish();
        timer.Tick += async (_, _) =>
        {
            if (quitting) { timer.Stop(); return; }
            elapsed.Text = Ui.Time(current.Elapsed);
            if (!transitioning && current.EncoderExited)
            {
                info.Text = "Capture stopped. Recovering recording…";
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
                    info.Text = "Storage limit reached. Saving recording…";
                    _ = Finish();
                }
            }
            catch (Exception error) { info.Text = error.Message; }
            finally { checkingQuota = false; }
        };
        controls.Closing += (_, e) => { if (!finishing && !quitting) { e.Cancel = true; _ = Finish(); } };
        var bar = Ui.Column(Ui.Row(status, Ui.Label("   "), elapsed, Ui.Label("    "), pause, stop),
            Ui.Row(Ui.Label("Format"), format, Ui.Label("Export quality"), quality, info));
        bar.Margin = new Thickness(8);
        var frame = Ui.Frame(bar, radius: 14);
        frame.Margin = new Thickness(7);
        controls.Content = frame;
        controls.Show();
        PlaceToolbar(controls, region);
        Ui.ExcludeFromCapture(controls);
        timer.Start();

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
        window.Content = new Border { Background = new LinearGradientBrush(Ui.Brush("#AB72FF").Color, Ui.Brush("#F4D4FF").Color, 45) };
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
        var item = new PanelWindow(video ? "Recording" : "Screenshot", 456, 365, topmost: true);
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
        var format = Ui.Choices(formats, currentFormat);
        var quality = new Slider { Minimum = 1, Maximum = 5, TickFrequency = 1, IsSnapToTickEnabled = true,
            Value = level, TickPlacement = System.Windows.Controls.Primitives.TickPlacement.BottomRight,
            Width = 73, Margin = new Thickness(4, 0, 5, 0), ToolTip = "File quality (1–5)" };
        System.Windows.Automation.AutomationProperties.SetName(quality, "File quality");
        var status = Ui.Label("Preparing file…", 11);
        var stash = Ui.Button("⇩ Shelf", () => Stack(card), "Add to capture shelf");
        var save = Ui.Button("Save", () => { }, "Save a copy", true);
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
            }
            catch (Exception error) { Ui.Error(window, error); }
            finally { pendingExports--; save.IsEnabled = prepared is not null; }
        };
        var actions = Ui.Row(Ui.Label("Format"), format, Ui.Label("Quality"), quality, save, stash);
        var toolbar = Ui.Column(actions, status);
        toolbar.Margin = new Thickness(8, 3, 8, 6);
        var visual = new Border
        {
            Background = Ui.Brush("#1A1330"), BorderBrush = Ui.Brush("#C19AFF"), BorderThickness = new Thickness(1.5),
            CornerRadius = new CornerRadius(6), ClipToBounds = true,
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
                var play = Ui.Button("▶  Play", () =>
                {
                    if (playing) media.Pause(); else media.Play();
                    playing = !playing;
                }, "Play or pause");
                var reset = Ui.Button("↺", () => { media.Position = TimeSpan.Zero; }, "Restart video");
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
            Ui.Draggable(frame, () => Task.FromResult(prepared is null ? Array.Empty<string>() : new[] { prepared }));
        }

        if (region is PixelRect pixels && !video)
        {
            var imageWindow = Ui.Window(topmost: true);
            imageWindow.Title = card.Name;
            imageWindow.Tag = card;
            captureWindows.Add(imageWindow);
            imageWindow.Width = pixels.Width + 6;
            imageWindow.Height = pixels.Height + 6;
            visual.Margin = new Thickness(1);
            imageWindow.Content = visual;
            Populate(visual);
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
            item.Contents.Children.Add(visual);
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

    private void OpenCaptureLibrary()
    {
        if (switchingStorage) return;
        var panel = new PanelWindow("Capture Library", 435, 420);
        var list = Ui.Column();
        list.Margin = new Thickness(10);
        panel.Contents.Children.Add(Ui.Scroll(list));
        void Render()
        {
            list.Children.Clear();
            if (library.Items("Captures").Count == 0)
                list.Children.Add(Ui.Label("Capture something to see it here.", 13));
            foreach (var card in library.Items("Captures").AsEnumerable().Reverse())
            {
                var name = Ui.Button($"{(card.Category == "Video" ? "▶" : "▧")}  {card.Name}", () => OpenPreview(card));
                Ui.Draggable(name, async () => [await PrepareDrag(card)]);
                var row = Ui.Row(name,
                    Ui.Button(card.Stacked ? "Unshelf" : "Shelf", () => { if (switchingStorage) return; card.Stacked = !card.Stacked; library.Save("Captures"); RebuildShelf(); Render(); }),
                    Ui.Button("Delete", () =>
                    {
                        if (StorageBusy) return;
                        if (Ui.Message(panel.Window, $"Delete {card.Name} from VibeTower?", buttons: MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                        foreach (var window in captureWindows.Where(x => Equals(x.Tag, card)).ToArray()) window.Close();
                        library.Delete("Captures", card);
                        RebuildShelf();
                        Render();
                    }));
                list.Children.Add(row);
            }
        }
        Render();
        panel.PlaceNear(launcher);
        panel.Window.Show();
    }
}
