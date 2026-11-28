using System.Globalization;
using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Shape = System.Windows.Shapes;
using System.Windows.Threading;

namespace VibeTower;

internal sealed partial class App
{
    private Action? refreshJobs;
    private readonly Dictionary<string, (TextBlock Text, Shape.Path Progress)> countdowns = new();

    private void OpenPulse()
    {
        if (switchingStorage) return;
        if (pulseWindow is not null) { pulseWindow.Activate(); return; }
        var panel = new PanelWindow("Work Pulse", 465, 420);
        pulseWindow = panel.Window;
        pulseWindow.Closed += (_, _) => { pulseWindow = null; refreshJobs = null; countdowns.Clear(); };
        var jobs = Ui.Column();
        jobs.Margin = new Thickness(8, 0, 8, 5);
        var name = Ui.Text(hint: "Job name");
        var duration = Ui.Text("25", "Minutes, or hh:mm:ss");
        duration.Width = 97;
        var add = Ui.Button("+ Add job", () =>
        {
            if (string.IsNullOrWhiteSpace(name.Text)) { name.Focus(); return; }
            var job = new Card { Name = name.Text.Trim(), DurationSeconds = ParseTime(duration.Text) };
            library.CheckSpace("Pulse", 512);
            library.Add("Pulse", job);
            name.Clear();
            Refresh();
        }, primary: true);
        var fields = new DockPanel { Margin = new Thickness(8, 0, 8, 4) };
        var durationBox = Ui.Column(Ui.Label("Time", 11, true), duration);
        var addArea = Ui.Column(Ui.Label(" ", 11), add);
        DockPanel.SetDock(addArea, Dock.Right);
        DockPanel.SetDock(durationBox, Dock.Right);
        fields.Children.Add(addArea);
        fields.Children.Add(durationBox);
        fields.Children.Add(Ui.Column(Ui.Label("Job", 11, true), name));
        DockPanel.SetDock(fields, Dock.Top);
        panel.Contents.Children.Add(fields);
        var help = Ui.Label("Set a time in minutes or hh:mm:ss. Press Start on a job to begin.", 11);
        help.Margin = new Thickness(10, 6, 8, 8);
        DockPanel.SetDock(help, Dock.Bottom);
        panel.Contents.Children.Add(help);
        panel.Contents.Children.Add(Ui.Scroll(jobs));
        refreshJobs = Refresh;
        Refresh();
        panel.PlaceNear(launcher);
        panel.Window.Show();

        void Refresh()
        {
            jobs.Children.Clear();
            countdowns.Clear();
            if (library.Items("Pulse").Count == 0) jobs.Children.Add(Ui.Label("Add a job to start its timer."));
            foreach (var job in library.Items("Pulse"))
            {
                var row = new DockPanel { LastChildFill = true };
                var status = Ui.Label(Reading(job), 22, true);
                status.Foreground = Ui.Brush(job.Alarm ? "#D74273" : Ui.Dark ? "#84E9CC" : "#16785E");
                var dial = new Grid { Width = 42, Height = 42, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
                var dialColor = status.Foreground;
                var track = new Shape.Ellipse { Margin = new Thickness(3), Stroke = dialColor, StrokeThickness = 3, Opacity = .2 };
                var progress = new Shape.Path { Stroke = dialColor, StrokeThickness = 3,
                    StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
                var pulseIcon = Ui.Symbol("\uE916", 13);
                pulseIcon.Foreground = dialColor;
                pulseIcon.VerticalAlignment = VerticalAlignment.Center;
                dial.Children.Add(track);
                dial.Children.Add(progress);
                dial.Children.Add(pulseIcon);
                countdowns[job.Id] = (status, progress);
                UpdateDial(job, progress);
                var start = Ui.Button(job.Alarm ? "Alarm" : job.Due is not null ? "Pause" : job.RemainingSeconds > 0 ? "Resume" : "Start", () =>
                {
                    if (job.Alarm) ShowAlarm(job);
                    else if (job.Due is DateTimeOffset until)
                    {
                        job.RemainingSeconds = Math.Max(1, (int)Math.Ceiling((until - DateTimeOffset.UtcNow).TotalSeconds));
                        job.Due = null;
                        library.Save("Pulse");
                        Refresh();
                    }
                    else StartPulse(job, job.RemainingSeconds > 0 ? job.RemainingSeconds : job.DurationSeconds);
                }, primary: true);
                var stop = Ui.Button("■", () =>
                {
                    job.Due = null;
                    job.RemainingSeconds = 0;
                    job.Alarm = false;
                    if (alarms.TryGetValue(job.Id, out var current)) current.Close();
                    notified.Remove(job.Id);
                    library.Save("Pulse");
                    Refresh();
                }, "Reset timer");
                var more = Ui.Button("…", () => EditPulse(job, panel.Window), "Edit or remove job");
                var buttons = Ui.Row(start, stop, more);
                DockPanel.SetDock(buttons, Dock.Right);
                row.Children.Add(buttons);
                DockPanel.SetDock(dial, Dock.Left);
                row.Children.Add(dial);
                row.Children.Add(Ui.Column(Ui.Label(job.Name, 14, true), status));
                var tile = Ui.Frame(row, job.Alarm ? "#F396AF" : "#65C8A7", 11);
                tile.Margin = new Thickness(1, 4, 1, 4);
                tile.Padding = new Thickness(8, 4, 5, 6);
                jobs.Children.Add(tile);
            }
        }
    }

    private void EditPulse(Card job, Window parent)
    {
        var panel = new PanelWindow("Edit job", 340, 245, resize: false);
        panel.Window.Owner = parent;
        var name = Ui.Text(job.Name, "Job name");
        var duration = Ui.Text(Ui.Time(TimeSpan.FromSeconds(job.DurationSeconds)), "Minutes or hh:mm:ss");
        var status = Ui.Label("", 11);
        bool dirty = false;
        bool deleted = false;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
        timer.Tick += (_, _) => { timer.Stop(); Ui.Run(name, Commit); };
        name.TextChanged += (_, _) => Changed();
        duration.TextChanged += (_, _) => Changed();
        panel.Window.Closing += (_, _) => { timer.Stop(); if (!deleted) Ui.Run(name, Commit); };

        void Changed()
        {
            dirty = true;
            timer.Stop();
            timer.Start();
        }

        void Commit()
        {
            if (!dirty) return;
            if (string.IsNullOrWhiteSpace(name.Text)) { status.Text = "Enter a job name."; return; }
            try { job.DurationSeconds = ParseTime(duration.Text); }
            catch (ArgumentException error) { status.Text = error.Message; return; }
            job.Name = name.Text.Trim();
            library.Save("Pulse");
            dirty = false;
            status.Text = "Saved";
            refreshJobs?.Invoke();
        }
        var delete = Ui.Button("Delete", () =>
        {
            if (Ui.Message(panel.Window, $"Delete {job.Name}?", buttons: MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            if (alarms.TryGetValue(job.Id, out var current)) current.Close();
            notified.Remove(job.Id);
            library.Delete("Pulse", job);
            deleted = true;
            refreshJobs?.Invoke();
            panel.Window.Close();
        });
        var content = Ui.Column(Ui.Label("Job", 11, true), name, Ui.Label("Timer", 11, true), duration, Ui.Row(delete, status));
        content.Margin = new Thickness(10);
        panel.Contents.Children.Add(content);
        panel.PlaceNear(parent);
        panel.Window.ShowDialog();
    }

    private static int ParseTime(string input)
    {
        input = string.Concat(input.Trim().Select(c => c is >= '۰' and <= '۹' ? (char)('0' + c - '۰')
            : c is >= '٠' and <= '٩' ? (char)('0' + c - '٠') : c));
        if (int.TryParse(input, out int minutes) && minutes is > 0 and <= 1440) return minutes * 60;
        if (input.Contains(':') && TimeSpan.TryParseExact(input, [@"h\:mm\:ss", @"hh\:mm\:ss", @"m\:ss", @"mm\:ss"], CultureInfo.InvariantCulture, out var time) &&
            time.TotalSeconds >= 1 && time.TotalDays <= 1) return (int)time.TotalSeconds;
        throw new ArgumentException("Enter a time from 1 second to 24 hours, in minutes or hh:mm:ss.");
    }

    private static string Reading(Card job) => job.Alarm ? "Time’s up" : Ui.Time(
        job.Due is DateTimeOffset until ? TimeSpan.FromSeconds(Math.Max(0, Math.Ceiling((until - DateTimeOffset.UtcNow).TotalSeconds)))
            : TimeSpan.FromSeconds(job.RemainingSeconds > 0 ? job.RemainingSeconds : job.DurationSeconds));

    private void StartPulse(Card job, int seconds)
    {
        job.Due = DateTimeOffset.UtcNow.AddSeconds(seconds);
        job.RemainingSeconds = 0;
        job.Alarm = false;
        notified.Remove(job.Id);
        library.Save("Pulse");
        refreshJobs?.Invoke();
    }

    private void CheckPulse()
    {
        if (switchingStorage) return;
        bool changed = false;
        foreach (var job in library.Items("Pulse"))
        {
            if (job.Due.HasValue && job.Due.Value <= DateTimeOffset.UtcNow)
            {
                job.Due = null;
                job.Alarm = true;
                changed = true;
            }
            if (countdowns.TryGetValue(job.Id, out var countdown))
            {
                var reading = Reading(job);
                if (countdown.Text.Text != reading)
                {
                    countdown.Text.Text = reading;
                    UpdateDial(job, countdown.Progress);
                }
            }
        }
        if (changed)
        {
            try { library.Save("Pulse"); }
            catch (Exception error) { Ui.Error(pulseWindow ?? launcher, error); }
            refreshJobs?.Invoke();
        }
        foreach (var job in library.Items("Pulse").Where(x => x.Alarm && notified.Add(x.Id)).ToArray())
        {
            SystemSounds.Exclamation.Play();
            ShowAlarm(job);
        }
    }

    private static void UpdateDial(Card job, Shape.Path path)
    {
        var remaining = job.Alarm ? 0 : job.Due is { } due ? (due - DateTimeOffset.UtcNow).TotalSeconds
            : job.RemainingSeconds > 0 ? job.RemainingSeconds : job.DurationSeconds;
        var fraction = Math.Clamp(remaining / Math.Max(1, job.DurationSeconds), 0, 1);
        if (fraction <= 0) { path.Data = null; return; }
        var angle = Math.Min(fraction, .999) * Math.PI * 2;
        var endpoint = new Point(21 + 18 * Math.Sin(angle), 21 - 18 * Math.Cos(angle));
        var arc = new StreamGeometry();
        using (var context = arc.Open())
        {
            context.BeginFigure(new Point(21, 3), false, false);
            context.ArcTo(endpoint, new Size(18, 18), 0, fraction > .5, SweepDirection.Clockwise, true, false);
        }
        arc.Freeze();
        path.Data = arc;
    }

    private void ShowAlarm(Card job)
    {
        if (alarms.TryGetValue(job.Id, out var existing)) { existing.Activate(); return; }
        var panel = new PanelWindow("Work Pulse", 318, 218, resize: false, color: "#E9789A", topmost: true);
        var alert = Ui.Label("Time’s up!", 26, true);
        var bell = Ui.Symbol("\uEA8F", 22);
        bell.Foreground = Ui.Brush(Ui.Dark ? "#FFAFCA" : "#9E2451");
        panel.Window.ContentRendered += (_, _) => UiMotion.Flash(bell, milliseconds: 350);
        var body = Ui.Column(Ui.Row(bell, Ui.Label("  "), alert), Ui.Label(job.Name, 15), Ui.Button("✓  I did it", () =>
        {
            StartPulse(job, job.DurationSeconds);
            panel.Window.Close();
        }, "Restart this job", true));
        body.Margin = new Thickness(16, 12, 16, 14);
        panel.Contents.Children.Add(body);
        alarms.Add(job.Id, panel.Window);
        panel.Window.Closed += (_, _) => alarms.Remove(job.Id);
        panel.PlaceNear(launcher, 18 * (alarms.Count - 1));
        panel.Window.Show();
    }
}
