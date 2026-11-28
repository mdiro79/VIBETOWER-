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
    private readonly Dictionary<string, (Window Window, Action Refresh)> timerWindows = new();

    private void OpenPulse()
    {
        if (switchingStorage) return;
        if (pulseWindow is not null) { pulseWindow.Activate(); return; }
        var name = Ui.Text(hint: "Job name");
        var duration = Ui.Text("00:25:00", "Minutes, or hh:mm:ss");
        duration.Width = 89;
        var jobs = Ui.Column();
        Action? addJob = null;
        var panel = new PanelWindow("Work Pulse", 464, 357, icon: "pulse", tone: PanelTone.Pulse,
            headerAction: () => addJob?.Invoke(), headerLabel: "+  Add Job");
        addJob = () => AddJob(false);
        pulseWindow = panel.Window;
        pulseWindow.Closed += (_, _) => { pulseWindow = null; refreshJobs = null; jobReadings.Clear(); };
        jobs.Margin = new Thickness(11, 5, 11, 4);
        var fields = new DockPanel { Margin = new Thickness(10, 5, 10, 10) };
        var start = PulseButton("Start", () => AddJob(true), green: true);
        var play = GlassStyle.Icon("play", 14, Brushes.White);
        play.Margin = new Thickness(0, 0, 5, 0);
        var startLabel = Ui.Label("Start", 13, true);
        startLabel.Foreground = Brushes.White;
        start.Content = Ui.Row(play, startLabel);
        var durationBox = Ui.Column(Ui.Label("Custom Time", 11, true), duration);
        durationBox.Margin = new Thickness(7, 0, 6, 0);
        DockPanel.SetDock(start, Dock.Right);
        DockPanel.SetDock(durationBox, Dock.Right);
        fields.Children.Add(start);
        fields.Children.Add(durationBox);
        fields.Children.Add(Ui.Column(Ui.Label("Job", 11, true), name));
        var footer = new Border { Child = fields, Margin = new Thickness(8, 0, 8, 8), CornerRadius = new CornerRadius(13),
            Background = Ui.Brush(Ui.Dark ? "#424D6D" : "#B8F8FBFF"),
            BorderThickness = new Thickness(1), BorderBrush = Ui.Brush(Ui.Dark ? "#6E7798" : "#DCE3F0") };
        fields.Margin = new Thickness(7, 4, 7, 3);
        DockPanel.SetDock(footer, Dock.Bottom);
        panel.Contents.Children.Add(footer);
        panel.Contents.Children.Add(Ui.Scroll(jobs));
        refreshJobs = Refresh;
        Refresh();
        panel.PlaceNear(launcher);
        panel.Window.Show();

        void AddJob(bool begin)
        {
            if (string.IsNullOrWhiteSpace(name.Text)) { name.Focus(); return; }
            var job = new Card { Name = name.Text.Trim(), DurationSeconds = ParseTime(duration.Text) };
            library.CheckSpace("Pulse", 512);
            library.Add("Pulse", job);
            name.Clear();
            if (begin) { StartPulse(job, job.DurationSeconds); ShowPulseTimer(job); }
            else Refresh();
        }

        void Refresh()
        {
            jobs.Children.Clear();
            jobReadings.Clear();
            if (library.Items("Pulse").Count == 0)
            {
                var empty = Ui.Label("Add a job to start its timer.", 13);
                empty.Foreground = Ui.Muted;
                empty.Margin = new Thickness(8, 14, 8, 0);
                jobs.Children.Add(empty);
            }
            foreach (var job in library.Items("Pulse"))
            {
                bool running = job.Due is not null;
                var color = Ui.Brush(job.Alarm ? "#F53961" : running ? "#0DC75B" : "#8790AD");
                var indicator = new Shape.Ellipse { Width = 9, Height = 9, Fill = color, Margin = new Thickness(3, 0, 9, 0) };
                var open = Ui.Button(job.Name, () => ShowPulseTimer(job));
                open.BorderThickness = new Thickness(0);
                open.Background = Brushes.Transparent;
                open.HorizontalContentAlignment = HorizontalAlignment.Left;
                var reading = Ui.Label(Reading(job), 13, true);
                reading.Margin = new Thickness(4, 0, 7, 0);
                var run = GlassStyle.IconButton(job.Alarm ? "alert" : running ? "pause" : "play",
                    job.Alarm ? "Show alarm" : running ? "Pause timer" : job.RemainingSeconds > 0 ? "Resume timer" : "Start timer",
                    () => { TogglePulse(job); if (job.Due is not null) ShowPulseTimer(job); }, PanelTone.Pulse);
                var stop = GlassStyle.IconButton("stop", "Reset timer", () => ResetPulse(job), PanelTone.Pulse);
                var more = GlassStyle.IconButton("more", "Edit or remove job", () => EditPulse(job, panel.Window), PanelTone.Pulse);
                var actions = Ui.Row(reading, run, stop, more);
                var row = new DockPanel { Children = { indicator, actions, open } };
                DockPanel.SetDock(indicator, Dock.Left);
                DockPanel.SetDock(actions, Dock.Right);
                var tile = Ui.Frame(row, radius: 11, tone: PanelTone.Pulse);
                tile.Background = Ui.Dark
                    ? GlassStyle.Gradient(("#213943", 0), (job.Alarm ? "#62304A" : "#182936", 1))
                    : GlassStyle.Gradient(("#FCFFFFFF", 0), (job.Alarm ? "#FFF1F4" : running ? "#EEFFF8" : "#F2F3FA", 1));
                tile.BorderBrush = color;
                tile.BorderThickness = new Thickness(3, 1, 1, 1);
                tile.Margin = new Thickness(0, 3, 0, 5);
                tile.Padding = new Thickness(5, 4, 4, 4);
                tile.Effect = GlassStyle.Glow(job.Alarm ? "#F17A91" : "#879AB5", .23, 8, 2);
                jobReadings[job.Id] = reading;
                jobs.Children.Add(tile);
            }
        }
    }

    private readonly Dictionary<string, TextBlock> jobReadings = new();

    private void TogglePulse(Card job)
    {
        if (job.Alarm) { ShowAlarm(job); return; }
        if (job.Due is not DateTimeOffset until)
        {
            StartPulse(job, job.RemainingSeconds > 0 ? job.RemainingSeconds : job.DurationSeconds);
            return;
        }
        job.RemainingSeconds = Math.Max(1, (int)Math.Ceiling((until - DateTimeOffset.UtcNow).TotalSeconds));
        job.Due = null;
        library.Save("Pulse");
        refreshJobs?.Invoke();
        if (timerWindows.TryGetValue(job.Id, out var view)) view.Refresh();
    }

    private void ResetPulse(Card job)
    {
        job.Due = null;
        job.RemainingSeconds = 0;
        job.Alarm = false;
        if (alarms.TryGetValue(job.Id, out var alarm)) alarm.Close();
        notified.Remove(job.Id);
        library.Save("Pulse");
        refreshJobs?.Invoke();
        if (timerWindows.TryGetValue(job.Id, out var view)) view.Refresh();
    }

    private static Brush PulseFill(bool green) => green
        ? GlassStyle.Gradient(("#137358", 0), ("#08533E", .66), ("#073F35", 1))
        : GlassStyle.Gradient(("#BE2D50", 0), ("#9F1741", .45), ("#78233F", 1));

    private static Button PulseButton(string label, Action action, bool green)
    {
        var button = Ui.Button(label, action, primary: true, tone: PanelTone.Pulse, round: true);
        button.MinHeight = 35;
        button.Background = PulseFill(green);
        button.BorderBrush = Ui.Brush(green ? "#86F8BA" : "#FF9FAE");
        if (button.Content is TextBlock text) text.Foreground = Brushes.White;
        return button;
    }

    private void ShowPulseTimer(Card job)
    {
        if (timerWindows.TryGetValue(job.Id, out var open)) { open.Window.Activate(); return; }
        var panel = new PanelWindow(job.Name, 313, 365, resize: false, icon: "pulse", tone: PanelTone.Pulse, headline: PulseFill(true));
        var reading = Ui.Label("", 39, true);
        reading.TextAlignment = TextAlignment.Center;
        var caption = Ui.Label("", 14, true);
        caption.TextAlignment = TextAlignment.Center;
        var text = Ui.Column(reading, caption);
        text.VerticalAlignment = VerticalAlignment.Center;
        var dial = new Grid { Width = 206, Height = 206, Margin = new Thickness(0, 7, 0, 4) };
        var track = new Shape.Ellipse { Margin = new Thickness(6), Stroke = Ui.Brush(Ui.Dark ? "#516887" : "#D9E5EB"), StrokeThickness = 12 };
        var arc = new Shape.Path { Stroke = GlassStyle.Gradient(("#52F889", 0), ("#11D842", .42), ("#00BD34", 1)), StrokeThickness = 12, StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round };
        dial.Children.Add(track);
        dial.Children.Add(arc);
        dial.Children.Add(text);
        var toggle = GlassStyle.IconButton("play", "Start or pause timer", () => TogglePulse(job), PanelTone.Pulse, 43);
        var reset = GlassStyle.IconButton("stop", "Reset timer", () => ResetPulse(job), PanelTone.Pulse, 43);
        var edit = GlassStyle.IconButton("settings", "Edit job", () => EditPulse(job, panel.Window), PanelTone.Pulse, 43);
        var controls = Ui.Row(toggle, reset, edit);
        controls.HorizontalAlignment = HorizontalAlignment.Center;
        var body = Ui.Column(dial, controls);
        body.HorizontalAlignment = HorizontalAlignment.Center;
        body.VerticalAlignment = VerticalAlignment.Center;
        body.Margin = new Thickness(6);
        panel.Contents.Children.Add(body);
        timerWindows.Add(job.Id, (panel.Window, Refresh));
        panel.Window.Closed += (_, _) => timerWindows.Remove(job.Id);
        panel.PlaceNear(pulseWindow ?? launcher);
        panel.Window.Show();
        Refresh();

        void Refresh()
        {
            string value = Reading(job);
            reading.Text = job.Alarm ? "00:00:00" : value;
            caption.Text = job.Alarm ? "Time’s up" : job.Due is not null ? "Left" : job.RemainingSeconds > 0 ? "Paused" : "Ready";
            toggle.Content = GlassStyle.Icon(job.Alarm ? "alert" : job.Due is not null ? "pause" : "play", 18);
            UpdateDial(job, arc);
        }
    }

    private void EditPulse(Card job, Window parent)
    {
        var panel = new PanelWindow("Edit job", 340, 245, resize: false, icon: "pulse", tone: PanelTone.Pulse);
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
            if (timerWindows.TryGetValue(job.Id, out var view)) view.Refresh();
        }
        var delete = Ui.Button("Delete", () =>
        {
            if (Ui.Message(panel.Window, $"Delete {job.Name}?", buttons: MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            if (alarms.TryGetValue(job.Id, out var current)) current.Close();
            notified.Remove(job.Id);
            library.Delete("Pulse", job);
            if (timerWindows.TryGetValue(job.Id, out var view)) view.Window.Close();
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

    private static string Reading(Card job) => job.Alarm ? "Time’s up" : Clock(
        job.Due is DateTimeOffset until ? Math.Max(0, (int)Math.Ceiling((until - DateTimeOffset.UtcNow).TotalSeconds))
            : job.RemainingSeconds > 0 ? job.RemainingSeconds : job.DurationSeconds);

    private static string Clock(int seconds)
    {
        var time = TimeSpan.FromSeconds(seconds);
        return $"{(int)time.TotalHours:00}:{time.Minutes:00}:{time.Seconds:00}";
    }

    private void StartPulse(Card job, int seconds)
    {
        job.Due = DateTimeOffset.UtcNow.AddSeconds(seconds);
        job.RemainingSeconds = 0;
        job.Alarm = false;
        notified.Remove(job.Id);
        library.Save("Pulse");
        refreshJobs?.Invoke();
        if (timerWindows.TryGetValue(job.Id, out var view)) view.Refresh();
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
            if (jobReadings.TryGetValue(job.Id, out var reading)) reading.Text = Reading(job);
            if (timerWindows.TryGetValue(job.Id, out var timer)) timer.Refresh();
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
        var endpoint = new Point(103 + 97 * Math.Sin(angle), 103 - 97 * Math.Cos(angle));
        var arc = new StreamGeometry();
        using (var context = arc.Open())
        {
            context.BeginFigure(new Point(103, 6), false, false);
            context.ArcTo(endpoint, new Size(97, 97), 0, fraction > .5, SweepDirection.Clockwise, true, false);
        }
        arc.Freeze();
        path.Data = arc;
    }

    private void ShowAlarm(Card job)
    {
        if (alarms.TryGetValue(job.Id, out var existing)) { existing.Activate(); return; }
        var panel = new PanelWindow("Work Pulse alarm", 348, 244, resize: false, topmost: true,
            tone: PanelTone.Alarm, showCaption: false);
        var alert = Ui.Label("Time’s up!", 30, true);
        alert.TextAlignment = TextAlignment.Center;
        var name = Ui.Label(job.Name, 16);
        name.TextAlignment = TextAlignment.Center;
        var bell = GlassStyle.Icon("ringing", 51, PulseFill(false));
        bell.Effect = GlassStyle.Glow("#F83F62", .62, 13, 3);
        panel.Window.ContentRendered += (_, _) => UiMotion.Flash(bell, milliseconds: 350);
        var done = PulseButton("✓  I did it", () =>
        {
            StartPulse(job, job.DurationSeconds);
            panel.Window.Close();
            ShowPulseCompletion(job);
        }, green: false);
        done.Margin = new Thickness(41, 11, 41, 0);
        var body = Ui.Column(bell, alert, name, done);
        body.Margin = new Thickness(12, 6, 12, 10);
        panel.Contents.Children.Add(body);
        alarms.Add(job.Id, panel.Window);
        panel.Window.Closed += (_, _) => alarms.Remove(job.Id);
        panel.PlaceNear(launcher, 18 * (alarms.Count - 1));
        panel.Window.Show();
    }

    private void ShowPulseCompletion(Card job)
    {
        var panel = new PanelWindow("Work Pulse", 410, 224, resize: false, topmost: true, icon: "pulse", tone: PanelTone.Pulse);
        var heading = Ui.Label("Job Completed!", 23, true);
        var name = Ui.Label(job.Name, 15);
        heading.TextAlignment = name.TextAlignment = TextAlignment.Center;
        var mark = new Border { Width = 54, Height = 54, CornerRadius = new CornerRadius(27), Background = PulseFill(true),
            Child = GlassStyle.Icon("check", 35, Brushes.White), Effect = GlassStyle.Glow("#19E670", .55, 13, 0) };
        var buttons = Ui.Row();
        var next = library.Items("Pulse").SkipWhile(item => item != job).Skip(1).FirstOrDefault();
        void StartNext()
        {
            if (switchingStorage || next is null || !library.Items("Pulse").Contains(next)) { panel.Window.Close(); return; }
            if (next.Due is null && !next.Alarm)
                StartPulse(next, next.RemainingSeconds > 0 ? next.RemainingSeconds : next.DurationSeconds);
            ShowPulseTimer(next);
            panel.Window.Close();
        }

        if (next is not null) buttons.Children.Add(Ui.Button("Start next job  ▶", StartNext));
        buttons.Children.Add(Ui.Button("Later", panel.Window.Close));
        buttons.HorizontalAlignment = HorizontalAlignment.Center;
        buttons.Margin = new Thickness(0, 7, 0, 0);
        var body = new DockPanel { Margin = new Thickness(10, 4, 10, 8) };
        if (next is not null)
        {
            var nextLabel = Ui.Label("Next Job", 11, true);
            nextLabel.Foreground = Ui.Muted;
            var nextName = Ui.Label(next.Name, 13, true);
            var nextTime = Ui.Label(Clock(next.DurationSeconds), 13);
            var play = GlassStyle.IconButton("play", "Start next job", StartNext, PanelTone.Pulse, 35);
            play.HorizontalAlignment = HorizontalAlignment.Left;
            var details = Ui.Column(nextLabel, nextName, nextTime, play);
            details.VerticalAlignment = VerticalAlignment.Center;
            details.Margin = new Thickness(12, 0, 5, 0);
            nextName.Margin = new Thickness(0, 5, 0, 3);
            play.Margin = new Thickness(0, 8, 0, 0);
            var rail = new Border { Width = 126, Child = details, BorderThickness = new Thickness(1, 0, 0, 0),
                BorderBrush = Ui.Brush(Ui.Dark ? "#665C92" : "#D4DEEA"), Margin = new Thickness(8, 4, 0, 4) };
            DockPanel.SetDock(rail, Dock.Right);
            body.Children.Add(rail);
        }
        var confirmation = Ui.Column(mark, heading, name, buttons);
        confirmation.VerticalAlignment = VerticalAlignment.Center;
        body.Children.Add(confirmation);
        panel.Contents.Children.Add(body);
        panel.PlaceNear(launcher);
        panel.Window.Show();
    }
}
