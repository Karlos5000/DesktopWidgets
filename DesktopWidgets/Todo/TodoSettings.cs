using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using DesktopWidgets.Weather;

namespace DesktopWidgets.Todos;

// A task that exists only on this PC.
public class LocalTask
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public DateTime? Due { get; set; }
    public bool Done { get; set; }
}

public class LocalList
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public List<LocalTask> Tasks { get; set; } = [];

    public override string ToString() => Name;
}

public class TodoSettings
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DesktopWidgets", "todo.json");

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static TodoSettings Current { get; } = Load();

    public event Action? Changed;

    public Layout Layout { get; set; } = Layout.Vertical;
    public Look Look { get; set; } = Look.Modern;
    public int Size { get; set; } = 100; // percent
    public int Height { get; set; } = 360; // the widget keeps it, longer lists scroll
    public string CurrentList { get; set; } = ""; // TaskList.Key shown in the vertical layout
    public string ReminderTime { get; set; } = "09:00"; // on the due day, empty = off
    public string LastList { get; set; } = ""; // TaskList.Key of the last new task
    public List<string> HiddenLists { get; set; } = []; // TaskList.Key
    public List<LocalList> Lists { get; set; } = [new() { Id = "default", Name = L.T("Persönlich", "Personal") }];

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Options));
        Changed?.Invoke();
    }

    private static TodoSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<TodoSettings>(File.ReadAllText(FilePath), Options) ?? new();
        }
        catch (JsonException)
        {
            // Hand-edited or damaged file: keep a copy, the tasks in it are the user's.
            File.Copy(FilePath, FilePath + ".damaged", overwrite: true);
        }
        return new TodoSettings();
    }
}
