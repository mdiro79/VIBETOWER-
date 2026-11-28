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
            var wpf = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var panel = new PanelWindow("Smoke test", 350, 220, resize: true);
            panel.Contents.Children.Add(Ui.Button("Test", () => { }));
            panel.Window.Show();
            panel.Window.UpdateLayout();
            panel.Window.Close();
            if (Environment.GetEnvironmentVariable("VIBETOWER_SETTINGS_PREVIEW") is { Length: > 0 } preview)
                wpf.RenderSettingsPreview(Path.Combine(workspace.FullName, "preview"), preview);
            wpf.Shutdown();
            Storage(workspace.FullName).GetAwaiter().GetResult();
            File.WriteAllText(log, "PASS: WPF window, storage recovery, file attachments, and library relocation.");
            return 0;
        }
        catch (Exception error)
        {
            File.WriteAllText(log, error.ToString());
            return 1;
        }
        finally { workspace.Delete(recursive: true); }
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
