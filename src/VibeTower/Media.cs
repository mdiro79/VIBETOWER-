using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Windows.Media.Imaging;
using NAudio.Wave;
using NAudio.CoreAudioApi;
using PixelRect = System.Drawing.Rectangle;

namespace VibeTower;

internal sealed class Encoder
{
    public static readonly string[] ImageFormats = ["PNG", "JPEG", "WebP"];
    public static readonly string[] VideoFormats = ["MP4", "WebM", "MKV"];
    private readonly Library library;

    public Encoder(Library library) => this.library = library;
    public static string Exe
    {
        get
        {
            string shipped = Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe");
            return File.Exists(shipped) ? shipped : "ffmpeg.exe";
        }
    }

    public static string Extension(string format) => format.Equals("JPEG", StringComparison.OrdinalIgnoreCase) ? "jpg" : format.ToLowerInvariant();

    public async Task<Card> Screenshot(PixelRect region)
    {
        var card = new Card { Name = Library.CaptureName(false), Files = ["source.png"], Category = "Image" };
        var folder = library.ItemFolder("Captures", card);
        await Task.Run(() =>
        {
            using var picture = new System.Drawing.Bitmap(region.Width, region.Height,
                System.Drawing.Imaging.PixelFormat.Format24bppRgb);
            using (var graphics = System.Drawing.Graphics.FromImage(picture))
                graphics.CopyFromScreen(region.X, region.Y, 0, 0, region.Size);
            using var data = new MemoryStream();
            picture.Save(data, System.Drawing.Imaging.ImageFormat.Png);
            library.CheckSpace("Captures", data.Length);
            Directory.CreateDirectory(folder);
            using var file = new FileStream(Path.Combine(folder, card.Files[0]), FileMode.CreateNew);
            data.WriteTo(file);
            file.Flush(true);
        });
        try { library.Add("Captures", card); }
        catch { Library.RemoveDirectory(folder); throw; }
        return card;
    }

    public string Source(Card card) => library.FilePath("Captures", card, card.Files[0]);

    public async Task<string> Output(Card card, string format, int level)
    {
        string partition = Path.Combine(library.ExportFolder(), $"{card.Id}-{level}");
        Directory.CreateDirectory(partition);
        string path = Path.Combine(partition, $"{Library.SafeName(card.Name)}.{Extension(format)}");
        if (File.Exists(path)) return path;

        string temporary = Path.Combine(partition, $"{Guid.NewGuid():N}.{Extension(format)}");
        try
        {
            string source = Source(card);
            if (card.Category == "Video")
            {
                if (level == card.DurationSeconds && format is "MP4" or "MKV")
                {
                    await Run(["-i", source, "-c", "copy", temporary]);
                }
                else
                {
                    string quality = (34 - level * 3).ToString(CultureInfo.InvariantCulture);
                    var options = format == "WebM"
                        ? new[] { "-c:v", "libvpx-vp9", "-deadline", "realtime", "-cpu-used", "5", "-b:v", "0", "-crf", quality, "-c:a", "libopus" }
                        : new[] { "-c:v", "libx264", "-preset", "veryfast", "-crf", quality, "-c:a", "aac" };
                    string scale = Scale(45 + level * 11, true);
                    await Run(["-i", source, "-vf", scale, .. options, temporary]);
                }
            }
            else if (format == "PNG" && level == 5)
            {
                await Task.Run(() => File.Copy(source, temporary));
            }
            else
            {
                string scale = Scale(40 + 12 * level, false);
                string[] quality = format switch
                {
                    "WebP" => ["-c:v", "libwebp", "-quality", (20 + level * 15).ToString(CultureInfo.InvariantCulture)],
                    "JPEG" => ["-q:v", (18 - 3 * level).ToString(CultureInfo.InvariantCulture)],
                    _ => []
                };
                await Run(["-i", source, "-vf", scale, "-frames:v", "1", .. quality, temporary]);
            }

            File.Move(temporary, path, overwrite: true);
            return path;
        }
        finally { File.Delete(temporary); }
    }

    public static BitmapImage Bitmap(string path, int thumbnailWidth = 0)
    {
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        if (thumbnailWidth > 0) bitmap.DecodePixelWidth = thumbnailWidth;
        bitmap.UriSource = new Uri(path);
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }

    public static string Scale(int percent, bool even)
    {
        int factor = even ? 2 : 1;
        string width = $"max({factor}\\,trunc(iw*{percent}/{100 * factor})*{factor})";
        string height = $"max({factor}\\,trunc(ih*{percent}/{100 * factor})*{factor})";
        return $"scale={width}:{height}";
    }

    public static Process Start(IEnumerable<string> arguments)
    {
        var info = new ProcessStartInfo(Exe)
        {
            RedirectStandardInput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (string arg in new[] { "-hide_banner", "-loglevel", "error", "-y" }.Concat(arguments))
            info.ArgumentList.Add(arg);
        return Process.Start(info) ?? throw new IOException("FFmpeg could not be started.");
    }

    public static async Task Run(string[] arguments)
    {
        using var process = Start(arguments);
        Task<string> error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        if (process.ExitCode != 0) throw new IOException(await error);
    }
}

internal sealed class Recorder
{
    public sealed class Recovery
    {
        public string Name { get; set; } = "";
        public string Id { get; set; } = "";
        public int Level { get; set; } = 3;
    }

    private readonly Library library;
    private readonly PixelRect region;
    private readonly Recovery identity;
    private readonly string root;
    private int pass;
    private Process? process;
    private Task<string>? processError;
    private AudioTrack? loopback;
    private AudioTrack? microphone;
    public bool Running => process is not null;
    public TimeSpan Elapsed => clock.Elapsed;
    private readonly Stopwatch clock = new();
    public string? AudioWarning { get; private set; }
    public int Level => identity.Level;

    public Recorder(Library library, PixelRect region, int level)
    {
        this.library = library;
        this.region = region;
        identity = new() { Name = Library.CaptureName(true), Id = Guid.NewGuid().ToString("N"), Level = level };
        root = Path.Combine(library.Location("Captures"), "Recovery", identity.Id);
        library.CheckSpace("Captures", 1);
        Library.Write(Path.Combine(root, "recording.json"), identity);
    }

    public async Task Resume()
    {
        var directory = Path.Combine(root, $"pass-{++pass:D5}");
        Directory.CreateDirectory(directory);
        int fps = new[] { 12, 18, 24, 30, 30 }[identity.Level - 1];
        int percent = 45 + identity.Level * 11;
        string forceInterval = "expr:gte(t,n_forced*3)";
        process = Encoder.Start([
            "-f", "gdigrab", "-framerate", fps.ToString(), "-draw_mouse", library.Settings.Cursor ? "1" : "0",
            "-offset_x", region.X.ToString(), "-offset_y", region.Y.ToString(), "-video_size", $"{region.Width}x{region.Height}",
            "-i", "desktop", "-an", "-vf", Encoder.Scale(percent, true), "-c:v", "libx264",
            "-preset", "ultrafast", "-threads", Math.Clamp(Environment.ProcessorCount / 2, 2, 8).ToString(), "-crf", (37 - identity.Level * 4).ToString(), "-pix_fmt", "yuv420p",
            "-force_key_frames", forceInterval, "-f", "segment", "-segment_format", "matroska",
            "-segment_time", "3", "-reset_timestamps", "1", Path.Combine(directory, "frame-%07d.mkv")
        ]);
        processError = process.StandardError.ReadToEndAsync();
        if (library.Settings.SystemAudio)
        {
            try { loopback = new AudioTrack(new WasapiLoopbackCapture(), Path.Combine(directory, "system.wav"), keepClock: true); }
            catch (Exception exception) { AudioWarning = $"System audio unavailable. {exception.Message}"; }
        }
        if (library.Settings.Microphone)
        {
            try { microphone = new AudioTrack(new WasapiCapture(), Path.Combine(directory, "mic.wav"), keepClock: false); }
            catch (Exception exception) { AudioWarning = $"Microphone unavailable. {exception.Message}"; }
        }
        clock.Start();
        await Task.Delay(300);
        if (process is { HasExited: true })
        {
            string error = await processError;
            await Pause();
            throw new IOException(error);
        }
    }

    public bool EncoderExited => process?.HasExited == true;

    public async Task Pause()
    {
        if (process is null) return;
        var current = process;
        var error = processError;
        process = null;
        clock.Stop();
        loopback?.Dispose();
        microphone?.Dispose();
        loopback = microphone = null;
        try
        {
            if (!current.HasExited)
            {
                await current.StandardInput.WriteLineAsync("q");
                await current.StandardInput.FlushAsync();
                using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                try { await current.WaitForExitAsync(stop.Token); }
                catch (OperationCanceledException) { if (!current.HasExited) current.Kill(); await current.WaitForExitAsync(); }
            }
            if (error is not null) await error;
        }
        finally { current.Dispose(); }
    }

    public async Task<Card?> Stop()
    {
        await Pause();
        return await Finish(library, root);
    }

    public static IEnumerable<string> Pending(Library library)
    {
        string parent = Path.Combine(library.Location("Captures"), "Recovery");
        return Directory.Exists(parent) ? Directory.GetDirectories(parent) : [];
    }

    public static async Task<Card?> Finish(Library library, string root)
    {
        var state = Library.Read<Recovery>(Path.Combine(root, "recording.json"));
        if (state is null) return null;
        var already = library.Items("Captures").FirstOrDefault(item => item.Id == state.Id);
        if (already is not null)
        {
            Library.RemoveDirectory(root);
            return already;
        }
        var passes = new List<string>();
        foreach (string directory in Directory.GetDirectories(root, "pass-*").OrderBy(x => x, StringComparer.Ordinal))
        {
            var fragments = Directory.GetFiles(directory, "frame-*.mkv")
                .Where(path => new FileInfo(path).Length > 0).OrderBy(x => x, StringComparer.Ordinal).ToList();
            if (fragments.Count == 0) continue;

            var playlist = Path.Combine(directory, "video.txt");
            var joined = Path.Combine(directory, "joined.mkv");
            var concat = new[] { "-f", "concat", "-safe", "0", "-i", playlist };
            while (fragments.Count > 0)
            {
                WriteList(playlist, fragments);
                try
                {
                    await Encoder.Run(["-xerror", .. concat, "-map", "0:v:0", "-c", "copy", joined]);
                    if (new FileInfo(joined).Length > 768) break;
                }
                catch (IOException) when (fragments.Count > 1) { }
                fragments.RemoveAt(fragments.Count - 1);
            }
            if (fragments.Count == 0) continue;

            var tracks = new[] { Path.Combine(directory, "system.wav"), Path.Combine(directory, "mic.wav") }
                .Where(path => File.Exists(path) && new FileInfo(path).Length > 128).ToArray();
            string target = Path.Combine(directory, "pass.mp4");
            var trackArgs = tracks.SelectMany(path => new[] { "-i", path }).ToArray();
            var audioArgs = tracks.Length switch
            {
                2 => new[] { "-filter_complex", "[1:a][2:a]amix=inputs=2:duration=longest,apad[a]", "-map", "[a]" },
                1 => new[] { "-map", "1:a:0", "-af", "apad" },
                _ => new[] { "-f", "lavfi", "-i", "anullsrc=channel_layout=stereo:sample_rate=48000", "-map", "1:a:0" }
            };
            try
            {
                await Encoder.Run(["-i", joined, .. trackArgs, .. audioArgs, "-map", "0:v:0",
                    "-c:v", "copy", "-c:a", "aac", "-ar", "48000", "-ac", "2", "-shortest", target]);
            }
            catch (IOException) when (tracks.Length > 0)
            {
                await Encoder.Run(["-i", joined, "-f", "lavfi", "-i", "anullsrc=channel_layout=stereo:sample_rate=48000",
                    "-map", "0:v:0", "-map", "1:a:0", "-c:v", "copy", "-c:a", "aac", "-shortest", target]);
            }
            passes.Add(target);
        }
        if (passes.Count == 0)
        {
            Library.RemoveDirectory(root);
            return null;
        }

        var card = new Card
        {
            Id = state.Id, Name = state.Name, Category = "Video", Files = ["source.mp4"], DurationSeconds = state.Level
        };
        var folder = library.ItemFolder("Captures", card);
        Directory.CreateDirectory(folder);
        var list = Path.Combine(root, "passes.txt");
        WriteList(list, passes);
        string output = library.FilePath("Captures", card, card.Files[0]);
        string temporary = Path.Combine(folder, "source.pending.mp4");
        await Encoder.Run(["-f", "concat", "-safe", "0", "-i", list, "-c", "copy", "-movflags", "+faststart", temporary]);
        using (var file = new FileStream(temporary, FileMode.Open, FileAccess.Write)) file.Flush(true);
        File.Move(temporary, output, overwrite: true);
        library.Add("Captures", card);
        Library.RemoveDirectory(root);
        try
        {
            await Encoder.Run(["-i", output, "-vf", "scale=160:-2", "-frames:v", "1", "-threads", "1",
                library.FilePath("Captures", card, "poster.jpg")]);
        }
        catch (IOException) { /* The recording is available even if its thumbnail cannot be generated. */ }
        return card;
    }

    private static void WriteList(string path, IEnumerable<string> names) =>
        File.WriteAllLines(path, names.Select(name => "file '" + name.Replace("'", "'\\''") + "'"), new UTF8Encoding(false));

    private sealed class AudioTrack : IDisposable
    {
        private readonly WasapiCapture capture;
        private readonly WaveFileWriter file;
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly object gate = new();
        private readonly bool keepClock;
        private readonly byte[] silence = new byte[16384];
        private bool closed;
        private long lastFlush;

        public AudioTrack(WasapiCapture capture, string path, bool keepClock)
        {
            this.capture = capture;
            this.keepClock = keepClock;
            file = new WaveFileWriter(path, capture.WaveFormat);
            try
            {
                capture.DataAvailable += OnData;
                capture.StartRecording();
            }
            catch { file.Dispose(); capture.Dispose(); throw; }
        }

        private void OnData(object? sender, WaveInEventArgs args)
        {
            lock (gate)
            {
                if (closed) return;
                Pad(args.BytesRecorded);
                file.Write(args.Buffer, 0, args.BytesRecorded);
                if (clock.ElapsedMilliseconds - lastFlush >= 500)
                {
                    file.Flush();
                    lastFlush = clock.ElapsedMilliseconds;
                }
            }
        }

        private void Pad(int incoming)
        {
            if (!keepClock) return;
            var format = capture.WaveFormat;
            var expected = (long)(clock.Elapsed.TotalSeconds * format.AverageBytesPerSecond);
            long difference = (expected - file.Length - incoming) / format.BlockAlign * format.BlockAlign;
            if (incoming != 0 && difference < format.AverageBytesPerSecond / 5) return;
            while (difference > 0)
            {
                int length = (int)Math.Min(difference, silence.Length / format.BlockAlign * format.BlockAlign);
                file.Write(silence, 0, length);
                difference -= length;
            }
        }

        public void Dispose()
        {
            capture.StopRecording();
            lock (gate)
            {
                if (closed) return;
                closed = true;
                Pad(0);
                file.Dispose();
            }
            capture.Dispose();
        }
    }
}
