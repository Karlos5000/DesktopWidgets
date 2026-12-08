using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using DesktopWidgets.Weather;

namespace DesktopWidgets.Music;

// A favourite or search result. Info is codec, bitrate and country.
public record RadioStation(string Name, string Url, string Info)
{
    public override string ToString() => Info == "" ? Name : $"{Name}   ({Info})";
}

public class MusicSettings
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DesktopWidgets", "music.json");

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static MusicSettings Current { get; } = Load();

    public event Action? Changed;

    public Layout Layout { get; set; } = Layout.Vertical;
    public Look Look { get; set; } = Look.Modern;
    public int Size { get; set; } = 100; // percent
    public int Height { get; set; } = 360; // the widget keeps it, more favourites scroll
    public int Volume { get; set; } = 40; // radio only, percent
    public List<RadioStation> Favorites { get; set; } = [];

    public void Save()
    {
        Write();
        Changed?.Invoke();
    }

    // Without redrawing the widget, e.g. while the volume slider is dragged.
    public void Write()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Options));
    }

    private static MusicSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<MusicSettings>(File.ReadAllText(FilePath), Options) ?? new();
        }
        catch (JsonException)
        {
            // Hand-edited or damaged file: keep a copy, the favourites in it are the user's.
            File.Copy(FilePath, FilePath + ".damaged", overwrite: true);
        }
        return new MusicSettings();
    }
}
