using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using DesktopWidgets.Music;
using DesktopWidgets.Weather;

namespace DesktopWidgets.Clocks;

public enum Countdown { Off, Christmas, NewYear, Both }

public record Zone(string Name, string Country, string TimeZone);

public class Alarm
{
    public string Time { get; set; } = "07:00";
    public bool Daily { get; set; } = true;
    public bool Enabled { get; set; } = true;
    public RadioStation? Radio { get; set; } // wakes with this station instead of the alarm sound

    public override string ToString() =>
        $"{Time}  {(Daily ? L.T("täglich", "daily") : L.T("einmal", "once"))}{(Enabled ? "" : L.T("  (aus)", "  (off)"))}{(Radio is null ? "" : $"  ♪ {Radio.Name}")}";
}

public class ClockSettings
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DesktopWidgets", "clock.json");

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static ClockSettings Current { get; } = Load();

    public event Action? Changed;

    public Layout Layout { get; set; } = Layout.Vertical;
    public int Size { get; set; } = 100; // percent
    public Look Look { get; set; } = Look.Modern;
    public bool ShowSeconds { get; set; } = true;
    public int AlarmVolume { get; set; } = 50; // radio alarm, percent
    public bool ShowCalendar { get; set; } = true;
    public bool ShowStopwatch { get; set; } = true;
    public bool ShowTimer { get; set; } = true;
    public bool ShowAlarms { get; set; } = true;
    public Countdown Countdown { get; set; } = Countdown.Both;
    public string CountdownCountry { get; set; } = "AT";
    public List<Zone> Zones { get; set; } = [];
    public List<Alarm> Alarms { get; set; } = [];

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Options));
        Changed?.Invoke();
    }

    private static ClockSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<ClockSettings>(File.ReadAllText(FilePath), Options) ?? new();
        }
        catch (JsonException)
        {
            // Hand-edited or damaged file: fall back to the defaults.
        }
        return new ClockSettings();
    }
}
