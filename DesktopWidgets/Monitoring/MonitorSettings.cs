using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using DesktopWidgets.Weather;

namespace DesktopWidgets.Monitoring;

public class MonitorSettings
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DesktopWidgets", "monitor.json");

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static MonitorSettings Current { get; } = Load();

    public event Action? Changed;

    public Layout Layout { get; set; } = Layout.Vertical;
    public Look Look { get; set; } = Look.Modern;
    public int Size { get; set; } = 100; // percent
    public bool Curves { get; set; } // the last minute instead of bars
    public bool ShowGpu { get; set; } = true;
    public bool ShowNetwork { get; set; } = true;
    public bool ShowDrives { get; set; } = true;
    public bool ShowSystem { get; set; } = true;
    public bool ShowPrograms { get; set; } = true;

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Options));
        Changed?.Invoke();
    }

    private static MonitorSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<MonitorSettings>(File.ReadAllText(FilePath), Options) ?? new();
        }
        catch (JsonException)
        {
            // Damaged file: start with the defaults.
        }
        return new MonitorSettings();
    }
}
