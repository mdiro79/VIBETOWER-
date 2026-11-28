using System.Windows;

namespace VibeTower;

internal static class SmokeChecks
{
    public static int Run()
    {
        string log = Path.Combine(Path.GetTempPath(), "VibeTower-smoke.log");
        var workspace = Directory.CreateTempSubdirectory("vibetower-smoke-");
        try
        {
            var wpf = new App(smokeMode: true) { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            CheckMotionControls();
            var panel = new PanelWindow("Smoke test", 350, 220, resize: true);
            panel.Contents.Children.Add(Ui.Button("Test", () => { }));
            panel.Window.Show();
            panel.Window.UpdateLayout();
            panel.Window.Close();
            if (Environment.GetEnvironmentVariable("VIBETOWER_SETTINGS_PREVIEW") is { Length: > 0 } preview)
                wpf.RenderPreviews(Path.Combine(workspace.FullName, "preview"), preview);
            wpf.Shutdown();
            Storage(workspace.FullName).GetAwaiter().GetResult();
            File.WriteAllText(log, "PASS: WPF window, quality selection, reduced motion, storage recovery, file attachments, and library relocation.");
            return 0;
        }
        catch (Exception error)
        {
            File.WriteAllText(log, error.ToString());
            return 1;
        }
        finally { workspace.Delete(recursive: true); }
    }

    private static void CheckMotionControls()
    {
        UiMotion.Reduced = true;
        var quality = new QualityPicker(3);
        int changes = 0;
        quality.ValueChanged += (_, _) => changes++;
        var button = (System.Windows.Controls.Button)quality.Children[4];
        button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Require(quality.Value == 5 && changes == 1, "Quality changes must select the requested step once.");
        Require(System.Windows.Automation.AutomationProperties.GetItemStatus(button) == "Selected", "Selected quality must be exposed.");
        var surface = new System.Windows.Controls.Border();
        UiMotion.Enter(surface);
        UiMotion.Flash(surface);
        Require(!surface.HasAnimatedProperties && surface.Opacity == 1, "Reduced motion must settle feedback immediately.");
        UiMotion.Reduced = false;
    }

    public static int RunMedia()
    {
        string log = Path.Combine(Path.GetTempPath(), "VibeTower-media-smoke.log");
        var folder = Directory.CreateTempSubdirectory("vibetower-capture-");
        try
        {
            TestMedia(folder.FullName).GetAwaiter().GetResult();
            File.WriteAllText(log, "PASS: Windows region screenshot, image conversion, pause/resume recording, and video export.");
            return 0;
        }
        catch (Exception error)
        {
            File.WriteAllText(log, error.ToString());
            return 1;
        }
        finally { folder.Delete(recursive: true); }
    }

    private static async Task TestMedia(string folder)
    {
        var screen = System.Windows.Forms.Screen.PrimaryScreen ?? throw new InvalidOperationException("Windows has no capture display.");
        var library = new Library(folder);
        var encoder = new Encoder(library);
        var region = new System.Drawing.Rectangle(screen.Bounds.X + 80, screen.Bounds.Y + 80, 320, 192);
        var capture = await encoder.Screenshot(region);
        using (var bitmap = new System.Drawing.Bitmap(encoder.Source(capture)))
            Require(bitmap.Width == 320 && bitmap.Height == 192, "The screenshot dimensions did not match the region.");
        foreach (string format in Encoder.ImageFormats)
            Require(new FileInfo(await encoder.Output(capture, format, 4)).Length > 0, $"{format} conversion failed.");

        var recording = new Recorder(library, region, 3);
        try
        {
            await recording.Resume();
            await Task.Delay(1750);
            await recording.Pause();
            await recording.Resume();
            await Task.Delay(1300);
            var video = await recording.Stop() ?? throw new InvalidOperationException("The Windows recording had no frames.");
            foreach (string format in Encoder.VideoFormats)
            {
                var videoPath = await encoder.Output(video, format, 3);
                await Encoder.Run(["-i", videoPath, "-f", "null", "-"]);
            }
            Require(!Recorder.Pending(library).Any(), "The completed recording still appeared as pending.");
        }
        finally { await recording.Pause(); }
    }

    private static async Task Storage(string root)
    {
        string settings = Path.Combine(root, "config");
        var library = new Library(settings);
        var prompt = new Card { Name = "پرامپت", Text = "One" };
        library.Add("Prompts", prompt);
        string attachment = Path.Combine(root, "reference.txt");
        await File.WriteAllTextAsync(attachment, "attachment bytes").ConfigureAwait(false);
        await library.Import("Prompts", prompt, attachment).ConfigureAwait(false);
        prompt.Text = "دو";
        library.Save("Prompts");

        var job = new Card { Name = "Timer", Due = DateTimeOffset.UtcNow.AddMinutes(1) };
        library.Add("Pulse", job);
        library.SwitchFolder(Path.Combine(root, "moved library"));
        var reloaded = new Library(settings);
        Require(reloaded.Items("Prompts").Single().Text == "دو", "Prompt was not saved.");
        var item = reloaded.Items("Prompts").Single();
        Require(File.ReadAllText(reloaded.FilePath("Prompts", item, item.Files.Single())) == "attachment bytes", "Attachment lost during relocation.");
        Require(reloaded.Items("Pulse").Single().Due == job.Due, "Work Pulse timer was not saved.");
        File.WriteAllText(Path.Combine(reloaded.Location("Prompts"), "index.json"), "{");
        Require(new Library(settings).Items("Prompts").Single().Files.Count == 1, "The previous valid index could not be recovered.");
        library.Delete("Pulse", job);
        Require(new Library(settings).Items("Pulse").Count == 0, "Deletion was not persisted.");
        Require(Encoder.Scale(100, true).Contains("trunc"), "Video dimensions must be even.");
    }

    private static void Require(bool condition, string error)
    {
        if (!condition) throw new InvalidOperationException(error);
    }
}
