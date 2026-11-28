using System.Text.Json;
using System.IO.Compression;

namespace VibeTower;

internal sealed class WindowLayout
{
    public string Color { get; set; } = "";
    public double Left { get; set; }
    public double Top { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
}

internal sealed class Preferences
{
    public string Folder { get; set; } = "";
    public bool Dark { get; set; }
    public bool ReduceMotion { get; set; }
    public bool SystemAudio { get; set; }
    public bool Microphone { get; set; }
    public bool Cursor { get; set; } = true;
    public int RecordingLevel { get; set; } = 4;
    public string LastExportFolder { get; set; } = "";
    public Dictionary<string, WindowLayout> Windows { get; set; } = new();
    public Dictionary<string, long> LimitsMiB { get; set; } = new();
}

internal sealed class Card
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";
    public string Text { get; set; } = "";
    public string Color { get; set; } = "";
    public string Icon { get; set; } = "✦";
    public List<string> Files { get; set; } = new();
    public bool Stacked { get; set; }
    public string OutputFormat { get; set; } = "";
    public int OutputQuality { get; set; }
    public int DurationSeconds { get; set; } = 1500;
    public DateTimeOffset? Due { get; set; }
    public bool Alarm { get; set; }
    public int RemainingSeconds { get; set; }
}

internal sealed class Library
{
    public static readonly string[] Sections = ["Captures", "Skills", "Prompts", "Ideas", "Pulse", "Cache"];
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private readonly Dictionary<string, List<Card>> lists = new();
    public string ConfigPath { get; }
    public Preferences Settings { get; }

    public Library(string? configRoot = null)
    {
        var root = configRoot ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VibeTower");
        ConfigPath = Path.Combine(root, "settings.json");
        Settings = Read<Preferences>(ConfigPath) ?? new();
        if (string.IsNullOrWhiteSpace(Settings.Folder))
            Settings.Folder = Path.Combine(root, "Library");
        Directory.CreateDirectory(Settings.Folder);
        foreach (var section in Sections.Where(s => s != "Cache"))
            lists.Add(section, Read<List<Card>>(Index(section)) ?? []);
        CleanCacheIfOverLimit();
    }

    private string Index(string section) => Path.Combine(Location(section), "index.json");
    public string Location(string section) => Path.Combine(Settings.Folder, section);
    public string ItemFolder(string section, Card card) => Path.Combine(Location(section), card.Id);
    public string FilePath(string section, Card card, string name) => Path.Combine(ItemFolder(section, card), name);
    public List<Card> Items(string section) => lists[section];
    public void Save(string section) => Write(Index(section), Items(section));
    public void SaveSettings() => Write(ConfigPath, Settings);

    public void CheckSpace(string section, long bytes)
    {
        if (Settings.LimitsMiB.GetValueOrDefault(section) is var maximum && maximum > 0 &&
            UsedBytes(section) + bytes > maximum * 1024L * 1024L)
            throw new IOException($"The {section} storage limit has been reached. Free space or change its limit in Settings.");
    }

    public long UsedBytes(string section)
    {
        var dir = Location(section);
        return Directory.Exists(dir) ? Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
            .Sum(path => new FileInfo(path).Length) : 0;
    }

    public void Delete(string section, Card card)
    {
        Items(section).Remove(card);
        try { Save(section); }
        catch { Items(section).Add(card); throw; }
        RemoveDirectory(ItemFolder(section, card));
    }

    public void Add(string section, Card card)
    {
        Items(section).Add(card);
        try { Save(section); }
        catch { Items(section).Remove(card); throw; }
    }

    public async Task Import(string section, Card card, string source)
    {
        if (!File.Exists(source) && !Directory.Exists(source)) return;
        bool directory = Directory.Exists(source);
        await Task.Run(() => CheckSpace(section, directory
            ? Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories).Sum(x => new FileInfo(x).Length)
            : new FileInfo(source).Length));
        string folder = ItemFolder(section, card);
        Directory.CreateDirectory(folder);
        string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(source));
        string destination = UniqueFile(folder, name);
        string temporary = destination + ".pending";
        try
        {
            await Task.Run(() =>
            {
                if (directory) ZipFile.CreateFromDirectory(source, temporary, CompressionLevel.Fastest, includeBaseDirectory: true);
                else File.Copy(source, temporary);
                using (var stream = new FileStream(temporary, FileMode.Open, FileAccess.Write)) stream.Flush(true);
                File.Move(temporary, destination);
            });
            card.Files.Add(Path.GetFileName(destination));
            try { Save(section); }
            catch { card.Files.Remove(Path.GetFileName(destination)); File.Delete(destination); throw; }
        }
        finally { File.Delete(temporary); }
    }

    public string ExportFolder()
    {
        var folder = Path.Combine(Location("Cache"), "Export");
        Directory.CreateDirectory(folder);
        return folder;
    }

    public void ClearCache()
    {
        RemoveDirectory(Path.Combine(Location("Cache"), "Export"));
    }

    public void CleanCacheIfOverLimit()
    {
        var limit = Settings.LimitsMiB.GetValueOrDefault("Cache");
        if (limit > 0 && UsedBytes("Cache") > limit * 1024L * 1024L) ClearCache();
    }

    public void SwitchFolder(string destination)
    {
        string source = Path.GetFullPath(Settings.Folder);
        destination = Path.GetFullPath(destination);
        if (string.Equals(Path.TrimEndingDirectorySeparator(source), Path.TrimEndingDirectorySeparator(destination), StringComparison.OrdinalIgnoreCase)) return;
        if (IsInside(source, destination) || IsInside(destination, source))
            throw new IOException("Choose a folder outside the current library.");
        string program = Path.GetFullPath(AppContext.BaseDirectory);
        if (IsInside(program, destination) || string.Equals(Path.TrimEndingDirectorySeparator(program), Path.TrimEndingDirectorySeparator(destination), StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose a library folder outside the VibeTower installation.");
        Directory.CreateDirectory(destination);
        if (Directory.EnumerateFileSystemEntries(destination).Any())
            throw new IOException("Choose an empty folder for the library.");
        var created = new List<string>();
        try
        {
            foreach (string section in Sections)
            {
                var current = Location(section);
                if (!Directory.Exists(current)) continue;
                var target = Path.Combine(destination, section);
                created.Add(target);
                CopyTree(current, target);
            }
            Settings.Folder = destination;
            SaveSettings();
        }
        catch
        {
            Settings.Folder = source;
            foreach (string folder in created) RemoveDirectory(folder);
            throw;
        }

        // The previous library stays available as a backup after the switch.
    }

    public static void CopyTree(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (string file in Directory.EnumerateFiles(source))
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
        foreach (string dir in Directory.EnumerateDirectories(source))
            CopyTree(dir, Path.Combine(destination, Path.GetFileName(dir)));
    }

    private static bool IsInside(string root, string path) =>
        path.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    public static string UniqueFile(string directory, string name)
    {
        var destination = Path.Combine(directory, name);
        for (int n = 2; File.Exists(destination) || Directory.Exists(destination); n++)
            destination = Path.Combine(directory, $"{Path.GetFileNameWithoutExtension(name)}-{n}{Path.GetExtension(name)}");
        return destination;
    }

    public static string SafeName(string name)
    {
        string value = new(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).Take(75).ToArray());
        value = value.Trim(' ', '.');
        if (string.IsNullOrEmpty(value)) return "VibeTower";
        string first = value.Split('.')[0].ToUpperInvariant();
        bool reserved = first is "CON" or "NUL" or "AUX" or "PRN" ||
            first.Length == 4 && (first.StartsWith("COM") || first.StartsWith("LPT")) && char.IsDigit(first[3]);
        return reserved ? $"_{value}" : value;
    }

    public static string CaptureName(bool video) =>
        $"{(video ? "Recording" : "Screenshot")}-{DateTime.Now:yyyy-MM-dd_HH-mm-ss-fff}";

    public static T? Read<T>(string path) where T : class
    {
        if (!File.Exists(path)) return null;
        try { return JsonSerializer.Deserialize<T>(File.ReadAllText(path), Json); }
        catch (JsonException) when (File.Exists(path + ".bak"))
        { return JsonSerializer.Deserialize<T>(File.ReadAllText(path + ".bak"), Json); }
    }

    public static void Write<T>(string path, T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(stream, value, Json);
            stream.Flush(flushToDisk: true);
        }
        if (File.Exists(path)) File.Replace(temporary, path, path + ".bak");
        else File.Move(temporary, path);
    }

    public static void RemoveDirectory(string path)
    {
        if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
    }
}
