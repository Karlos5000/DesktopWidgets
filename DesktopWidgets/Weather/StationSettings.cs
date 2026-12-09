using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DesktopWidgets.Weather;

public enum Layout { Horizontal, Vertical }
public enum Look { Modern, Lcd, Glass }
public enum IconStyle { Color, Lines }

// Saved choices. Only place and station affect what is downloaded.
public class StationSettings
{
    public const int MaxDays = 14;

    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DesktopWidgets", "weather.json");

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static StationSettings Current { get; } = Load();

    public event Action? Changed;

    public int Days { get; set; } = 5;
    public int Size { get; set; } = 100; // percent
    public Layout Layout { get; set; } = Layout.Horizontal;
    public Look Look { get; set; } = Look.Modern;
    public IconStyle Icons { get; set; } = IconStyle.Color;
    public bool ShowWarnings { get; set; } = true;
    public bool ShowStation { get; set; } = true;
    public bool ShowSun { get; set; } = true;
    public bool ShowHourly { get; set; } = true;
    public bool ShowAir { get; set; } = true;
    public bool ShowMoon { get; set; } = true;

    // Default: Wien, model data only.
    public string Place { get; set; } = L.T("Wien", "Vienna");
    public string Country { get; set; } = "AT";
    public double Latitude { get; set; } = 48.21;
    public double Longitude { get; set; } = 16.37;
    public string StationId { get; set; } = "";
    public string StationName { get; set; } = "";

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Options));
        Changed?.Invoke();
    }

    private static StationSettings Load()
    {
        try
        {
            if (File.Exists(FilePath)
                && JsonSerializer.Deserialize<StationSettings>(File.ReadAllText(FilePath), Options) is { } loaded)
            {
                loaded.Days = Math.Clamp(loaded.Days, 1, MaxDays);
                return loaded;
            }
        }
        catch (JsonException)
        {
            // Hand-edited or damaged file: fall back to the defaults.
        }
        return new StationSettings();
    }
}
