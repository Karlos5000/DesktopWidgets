using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using DesktopWidgets.Weather;

namespace DesktopWidgets.Launcher;

// Target: a program, shortcut, folder or file, an installed app (shell:AppsFolder\…) or a web address.
public class LaunchItem
{
    public string Name { get; set; } = "";
    public string Target { get; set; } = "";

    public override string ToString() => Name;
}

public class LaunchGroup
{
    public string Name { get; set; } = "Start";
    public List<LaunchItem> Items { get; set; } = [];

    public override string ToString() => $"{Name} ({Items.Count})";
}

public class LauncherSettings
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DesktopWidgets", "launcher.json");

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static LauncherSettings Current { get; } = Load();

    public event Action? Changed;

    public Layout Layout { get; set; } = Layout.Vertical;
    public Look Look { get; set; } = Look.Modern;
    public int Size { get; set; } = 100; // percent
    public int Height { get; set; } = 220; // vertical only; more icons scroll
    public int Columns { get; set; } = 5; // icons side by side, vertical
    public int Length { get; set; } = 8; // icons side by side, horizontal
    public int BarHeight { get; set; } = 100; // horizontal; low makes it a bar
    public int Group { get; set; } // the one the widget shows
    public List<LaunchGroup> Groups { get; set; } = [];

    public LaunchGroup Shown => Groups[Math.Clamp(Group, 0, Groups.Count - 1)];

    public static bool IsWeb(string target) =>
        Uri.TryCreate(target, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps);

    // Adds to a group unless it is there already. Without a name one is taken from the target.
    public void Add(LaunchGroup group, string target, string name = "")
    {
        if (group.Items.Any(i => string.Equals(i.Target, target, StringComparison.OrdinalIgnoreCase))) return;
        if (name == "")
            name = IsWeb(target) ? new Uri(target).Host
                : Directory.Exists(target) ? new DirectoryInfo(target).Name
                : Path.GetFileNameWithoutExtension(target);
        group.Items.Add(new LaunchItem { Name = name, Target = target });
        Save();
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Options));
        Changed?.Invoke();
    }

    private static LauncherSettings Load()
    {
        LauncherSettings? settings = null;
        try
        {
            if (File.Exists(FilePath))
                settings = JsonSerializer.Deserialize<LauncherSettings>(File.ReadAllText(FilePath), Options);
        }
        catch (JsonException)
        {
            // Hand-edited or damaged file: keep a copy, the entries in it are the user's.
            File.Copy(FilePath, FilePath + ".damaged", overwrite: true);
        }
        settings ??= new LauncherSettings();
        if (settings.Groups.Count == 0) settings.Groups.Add(new LaunchGroup());
        return settings;
    }
}
