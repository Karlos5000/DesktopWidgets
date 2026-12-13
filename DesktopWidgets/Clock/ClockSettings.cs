using System.Globalization;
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
    public bool Daily { get; set; } = true; // repeats; false: once
    public List<DayOfWeek> Days { get; set; } = []; // repeating only on these; empty: every day
    public bool Enabled { get; set; } = true;
    public RadioStation? Radio { get; set; } // wakes with this station instead of the alarm sound

    public static readonly DayOfWeek[] Week =
        [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday];

    public static string DayName(DayOfWeek day) =>
        (L.English ? "Mon Tue Wed Thu Fri Sat Sun" : "Mo Di Mi Do Fr Sa So").Split(' ')[Array.IndexOf(Week, day)];

    public bool RingsOn(DayOfWeek day) => Days.Count == 0 || Days.Contains(day);

    // The next time it rings after now; null if the time cannot be read.
    public DateTime? NextDue(DateTime now)
    {
        if (!TimeOnly.TryParseExact(Time, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
            return null;
        for (var ahead = 0; ahead <= 7; ahead++)
        {
            var due = now.Date.AddDays(ahead) + time.ToTimeSpan();
            if (due > now && RingsOn(due.DayOfWeek)) return due;
        }
        return null;
    }

    // "täglich", "einmal", "Mo–Fr" or "Mo, Mi, Fr".
    public string Repeat()
    {
        if (!Daily) return L.T("einmal", "once");
        var days = Week.Where(Days.Contains).ToList();
        if (days.Count is 0 or 7) return L.T("täglich", "daily");
        var inARow = Array.IndexOf(Week, days[^1]) - Array.IndexOf(Week, days[0]) == days.Count - 1;
        return days.Count > 2 && inARow ? $"{DayName(days[0])}–{DayName(days[^1])}" : string.Join(", ", days.Select(DayName));
    }

    public override string ToString() =>
        $"{Time}  {Repeat()}{(Enabled ? "" : L.T("  (aus)", "  (off)"))}{(Radio is null ? "" : $"  ♪ {Radio.Name}")}";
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
