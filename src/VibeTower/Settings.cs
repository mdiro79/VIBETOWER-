using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace VibeTower;

internal sealed partial class App
{
    private bool switchingStorage;
    private Task? settingsUsage;
    private readonly Dictionary<Window, Action> regenerateFiles = new();
    private bool StorageBusy => selecting || processing || recorder is not null || pendingExports > 0 || IsImporting || switchingStorage;

    private void OpenSettings()
    {
        if (settingsWindow is not null) { settingsWindow.Activate(); return; }
        var panel = new PanelWindow("Settings", 560, 663, icon: "settings");
        settingsWindow = panel.Window;
        settingsWindow.Closed += (_, _) => settingsWindow = null;
        panel.PlaceNear(launcher);
        var body = Ui.Column();
        body.Margin = new Thickness(11, 2, 11, 11);
        panel.Contents.Children.Add(Ui.Scroll(body));

        var appearance = Ui.Choices(["Light", "Dark"], library.Settings.Dark ? "Dark" : "Light");
        appearance.SelectionChanged += (_, _) => Ui.Run(appearance, () =>
        {
            library.Settings.Dark = (string)appearance.SelectedItem == "Dark";
            library.SaveSettings();
            if (Ui.Dark == library.Settings.Dark) return;
            Ui.Dark = library.Settings.Dark;
            var reopen = collections.Select(x => (x.Section, x.Slot)).ToArray();
            foreach (var window in collections.ToArray()) window.Window.Close();
            DrawLauncher();
            CloseRadial();
            RebuildShelf();
            pulseWindow?.Close();
            panel.Window.Close();
            OpenSettings();
            foreach (var group in reopen.GroupBy(x => x.Section))
                for (int i = 0; i < group.Count(); i++)
                    OpenCollection(group.Key, i > 0 ? collections.Last(x => x.Section == group.Key) : null);
            settingsWindow?.Activate();
        });
        var reduceMotion = Toggle("Reduce motion", library.Settings.ReduceMotion, value =>
        {
            library.Settings.ReduceMotion = value;
            UiMotion.Reduced = value;
        });
        AddGroup("Appearance", Ui.Row(Ui.Label("Theme", 13), appearance, reduceMotion));

        var location = Ui.Label(library.Settings.Folder, 12);
        var storageButtons = Ui.Row(Ui.Button("Open folder", () =>
        {
            Process.Start(new ProcessStartInfo(library.Settings.Folder) { UseShellExecute = true });
        }));
        var choose = Ui.Button("Change folder…", () => { }, "Choose a library folder", true);
        storageButtons.Children.Add(choose);
        var description = Ui.Label("Choose an empty folder. VibeTower copies your library there and keeps the previous folder as a backup.", 11);
        description.Foreground = Ui.Muted;
        description.Margin = new Thickness(0, 4, 0, 0);
        AddGroup("Library location", location, storageButtons, description);

        var mic = Toggle("Microphone", library.Settings.Microphone, value => library.Settings.Microphone = value);
        var audio = Toggle("System audio", library.Settings.SystemAudio, value => library.Settings.SystemAudio = value);
        var cursor = Toggle("Mouse pointer", library.Settings.Cursor, value => library.Settings.Cursor = value);
        var quality = Ui.Choices(["1", "2", "3", "4", "5"], library.Settings.RecordingLevel.ToString());
        quality.SelectionChanged += (_, _) => Ui.Run(quality, () =>
        {
            if ((string)quality.SelectedItem == library.Settings.RecordingLevel.ToString()) return;
            library.Settings.RecordingLevel = int.Parse((string)quality.SelectedItem, CultureInfo.InvariantCulture);
            library.SaveSettings();
        });
        var recordingOptions = new WrapPanel
        {
            Children = { Ui.Row(Ui.Label("Capture quality"), quality), cursor, audio, mic }
        };
        foreach (CheckBox option in new[] { cursor, audio, mic })
            option.MinHeight = 26;
        AddGroup("New recordings", recordingOptions);

        var memory = Ui.Label("", 12);
        var usages = new Dictionary<string, TextBlock>();
        var entries = new Dictionary<string, TextBox>();
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        AddStorageRow("Section", Ui.Label("On disk", 11, true), Ui.Label("Limit (MiB)", 11, true), 0);
        for (int i = 0; i < Library.Sections.Length; i++)
        {
            string section = Library.Sections[i];
            var usage = Ui.Label("…");
            var limit = Ui.Text(library.Settings.LimitsMiB.GetValueOrDefault(section).ToString(), "0 means unlimited");
            usages.Add(section, usage);
            entries.Add(section, limit);
            AddStorageRow(section == "Pulse" ? "Work Pulse" : section, usage, limit, i + 1);
        }
        var refresh = Ui.Button("Refresh usage", () => { });
        refresh.Click += async (_, _) => await ReadUsage();
        var limitStatus = Ui.Label("", 11);
        var limitTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        foreach (TextBox entry in entries.Values)
            entry.TextChanged += (_, _) => { limitTimer.Stop(); limitTimer.Start(); };
        limitTimer.Tick += (_, _) => { limitTimer.Stop(); CommitLimits(); };
        panel.Window.Closing += (_, _) => { if (limitTimer.IsEnabled) { limitTimer.Stop(); CommitLimits(); } };
        void CommitLimits()
        {
            try
            {
                var limits = new Dictionary<string, long>();
                foreach (var (section, input) in entries)
                {
                    if (!long.TryParse(input.Text, out long size) || size < 0 || size > 10_000_000)
                        throw new ArgumentException($"Enter a whole number from 0 to 10,000,000 MiB for {section}.");
                    limits.Add(section, size);
                }
                library.Settings.LimitsMiB = limits;
                library.SaveSettings();
                if (!StorageBusy && captureWindows.Count == 0) library.CleanCacheIfOverLimit();
                limitStatus.Text = "Limits saved";
                if (panel.Window.IsVisible) _ = ReadUsage();
            }
            catch (Exception error) { limitStatus.Text = error.Message; }
        }
        var clear = Ui.Button("Clear export cache", () => { });
        clear.Click += async (_, _) =>
        {
            try
            {
                if (StorageBusy) throw new IOException("Wait for recording, capture or file preparation to finish.");
                library.ClearCache();
                foreach (Action refreshExport in regenerateFiles.Values.ToArray()) refreshExport();
                await ReadUsage();
            }
            catch (Exception error) { Ui.Error(panel.Window, error); }
        };
        AddGroup("Storage and memory", memory, Ui.Label("0 means unlimited. Limits preserve existing items. Cached exports can be regenerated.", 11),
            grid, Ui.Row(refresh, clear, limitStatus));
        choose.Click += async (_, _) =>
        {
            if (StorageBusy) { Ui.Message(panel.Window, "Wait for recording and file operations to finish."); return; }
            var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Choose an empty VibeTower library folder" };
            if (dialog.ShowDialog(panel.Window) != true) return;
            if (StorageBusy) return;
            switchingStorage = true;
            choose.IsEnabled = false;
            panel.Window.IsEnabled = false;
            try
            {
                pulseWindow?.Close();
                foreach (var view in timerWindows.Values.ToArray()) view.Window.Close();
                foreach (Window alarm in alarms.Values.ToArray()) alarm.Close();
                notified.Clear();
                var currentCollections = collections.Select(x => (x.Section, x.Slot)).ToArray();
                foreach (var collection in collections.ToArray()) collection.Window.Close();
                foreach (Window capture in captureWindows.ToArray())
                    if (captureWindows.Contains(capture)) capture.Close();
                await Task.Run(() => library.SwitchFolder(dialog.FolderName));
                location.Text = library.Settings.Folder;
                switchingStorage = false;
                RebuildShelf();
                foreach (var group in currentCollections.GroupBy(x => x.Section))
                    for (int i = 0; i < group.Count(); i++)
                        OpenCollection(group.Key, i > 0 ? collections.Last(x => x.Section == group.Key) : null);
                panel.Window.Activate();
            }
            catch (Exception error) { Ui.Error(panel.Window, error); }
            finally { switchingStorage = false; choose.IsEnabled = true; panel.Window.IsEnabled = true; }
            await ReadUsage();
        };
        panel.Window.Show();
        settingsUsage = ReadUsage();

        async Task ReadUsage()
        {
            refresh.IsEnabled = false;
            try
            {
                using var process = Process.GetCurrentProcess();
                memory.Text = $"VibeTower RAM  ·  {Ui.Bytes(process.WorkingSet64)}";
                var sizes = await Task.Run(() => Library.Sections.ToDictionary(section => section, library.UsedBytes));
                foreach (var (section, value) in sizes)
                    usages[section].Text = Ui.Bytes(value);
            }
            catch (Exception error) { memory.Text = error.Message; }
            finally { refresh.IsEnabled = true; }
        }

        void AddGroup(string title, params UIElement[] items)
        {
            var label = Ui.Label(title, 14, true);
            label.Margin = new Thickness(0, 0, 0, 5);
            var section = Ui.Column(label);
            foreach (var item in items) section.Children.Add(item);
            body.Children.Add(new Border
            {
                Child = section, Padding = new Thickness(11, 8, 11, 8), Margin = new Thickness(0, 5, 0, 4),
                Background = Ui.Brush(Ui.Dark ? "#77282C54" : "#A2FFFFFF"),
                BorderBrush = Ui.Brush(Ui.Dark ? "#575C8C" : "#D7D1EC"),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(11)
            });
        }

        void AddStorageRow(string section, UIElement usage, UIElement limit, int row)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            foreach (var (item, column) in new (UIElement, int)[] { (Ui.Label(section, 12), 0), (usage, 1), (limit, 2) })
            {
                Grid.SetRow(item, row);
                Grid.SetColumn(item, column);
                grid.Children.Add(item);
            }
        }

        CheckBox Toggle(string text, bool initial, Action<bool> update)
        {
            var check = new CheckBox { Content = text, IsChecked = initial, Foreground = Ui.Ink,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(7, 0, 4, 0) };
            void Changed()
            {
                update(check.IsChecked == true);
                library.SaveSettings();
            }
            check.Checked += (_, _) => Ui.Run(check, Changed);
            check.Unchecked += (_, _) => Ui.Run(check, Changed);
            return check;
        }
    }
}
