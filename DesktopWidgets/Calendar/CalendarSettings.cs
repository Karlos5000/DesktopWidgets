using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using DesktopWidgets.Weather;

namespace DesktopWidgets.Agenda;

// An appointment that exists only on this PC.
public class LocalEvent
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Location { get; set; } = "";
    public DateTime Start { get; set; }
    public DateTime End { get; set; }
    public bool AllDay { get; set; }
}

public class Birthday
{
    public string Name { get; set; } = "";
    public int Day { get; set; }
    public int Month { get; set; }
    public int Year { get; set; } // 0 = unknown

    public override string ToString() => $"{Day:00}.{Month:00}.{(Year > 0 ? Year.ToString() : "")}  {Name}";

    // The next time this day comes, today included. 29 February falls back to the 28th.
    public DateTime Next(DateTime today)
    {
        DateTime In(int year) => new(year, Month, Math.Min(Day, DateTime.DaysInMonth(year, Month)));
        var date = In(today.Year);
        return date >= today.Date ? date : In(today.Year + 1);
    }
}

public class CalendarSettings
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DesktopWidgets", "calendar.json");

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static CalendarSettings Current { get; } = Load();

    public event Action? Changed;

    public Layout Layout { get; set; } = Layout.Vertical;
    public Look Look { get; set; } = Look.Modern;
    public int Size { get; set; } = 100; // percent
    public int Height { get; set; } = 600; // vertical layout: fixed, the lower part scrolls
    public bool ShowMonth { get; set; } = true;
    public bool ShowAppointments { get; set; } = true;
    public bool ShowBirthdays { get; set; } = true;
    public int Days { get; set; } = 14;
    public int ReminderMinutes { get; set; } = 15; // 0 = off
    public string LastTarget { get; set; } = "local"; // where the last new appointment went
    public List<LocalEvent> Events { get; set; } = [];
    public List<string> HiddenCalendars { get; set; } = []; // CalendarInfo.Key
    public List<Birthday> Birthdays { get; set; } = [];

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Options));
        Changed?.Invoke();
    }

    private static CalendarSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<CalendarSettings>(File.ReadAllText(FilePath), Options) ?? new();
        }
        catch (JsonException)
        {
            // Hand-edited or damaged file: fall back to the defaults.
        }
        return new CalendarSettings();
    }
}
