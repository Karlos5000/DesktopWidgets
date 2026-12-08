using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Threading;
using DesktopWidgets.Clocks;

namespace DesktopWidgets.Agenda;

// Collects own and account appointments and rings reminders. Runs with the app, not with the widget,
// so reminders also come while the calendar widget is switched off.
public static class CalendarService
{
    private static readonly TimeSpan Every = TimeSpan.FromMinutes(2);
    private static readonly DispatcherTimer Ticker = new() { Interval = TimeSpan.FromSeconds(30) };

    // Appointments already announced, so a restart does not ring them again.
    private static readonly string RemindedFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DesktopWidgets", "reminded.txt");

    private static readonly Dictionary<Service, List<Appointment>> Cloud = []; // last good answer per account
    private static readonly Dictionary<Service, List<CalendarInfo>> Names = [];
    // "Kalenderwoche 51 2026" entries of week number calendars; the month view has its own KW column.
    private static readonly Regex WeekNumber = new(@"^(Kalenderwoche|KW) ?\d{1,2}( \d{4})?$");
    // Other names that holiday calendars use for Austrian holidays.
    private static readonly string[] HolidayNames =
        ["Neujahrstag", "Tag der Arbeit", "Maria Empfängnis", "Weihnachten", "Stephanstag",
         "Neujahr", "Heilige Drei Könige", "Ostermontag", "Staatsfeiertag", "Christi Himmelfahrt", "Pfingstmontag",
         "Fronleichnam", "Mariä Himmelfahrt", "Nationalfeiertag", "Allerheiligen", "Mariä Empfängnis", "Christtag", "Stefanitag"];
    private static DateTime _fetched;
    private static Task _running = Task.CompletedTask;

    // Two months back (for the month view) up to a year ahead.
    public static IReadOnlyList<Appointment> Appointments { get; private set; } = [];
    public static string Status { get; private set; } = "";
    public static event Action? Updated;

    public static IReadOnlyList<CalendarInfo> CalendarsOf(Service service) => Names.GetValueOrDefault(service) ?? [];

    public static void Start()
    {
        Ticker.Tick += async (_, _) =>
        {
            if (DateTime.UtcNow - _fetched >= Every) await RefreshAsync();
            Remind();
        };
        // Own appointments live in the settings, no network needed.
        CalendarSettings.Current.Changed += Merge;
        Accounts.Changed += async () => await RefreshAsync();
        Ticker.Start();
        Merge();
        _ = RefreshAsync();
    }

    public static async Task CreateAsync(NewEvent e, string target)
    {
        var settings = CalendarSettings.Current;
        settings.LastTarget = target;
        if (target == "local")
        {
            settings.Events.Add(new LocalEvent
            {
                Id = Guid.NewGuid().ToString("N"),
                Title = e.Title,
                Location = e.Location,
                Start = e.Start,
                End = e.End,
                AllDay = e.AllDay,
            });
            settings.Save();
            return;
        }
        var service = target == "google" ? Service.Google : Service.Outlook;
        await Accounts.UseAsync(service, async c => { await c.CreateAsync(e); return true; });
        settings.Save();
        await RefreshAsync();
    }

    public static async Task DeleteAsync(Appointment a)
    {
        if (a.Source == "local")
        {
            CalendarSettings.Current.Events.RemoveAll(e => e.Id == a.Id);
            CalendarSettings.Current.Save();
            return;
        }
        var service = a.Source == "google" ? Service.Google : Service.Outlook;
        await Accounts.UseAsync(service, async c => { await c.DeleteAsync(a.Id); return true; });
        await RefreshAsync();
    }

    // Calls run one after the other, so a refresh after saving sees the new appointment.
    public static Task RefreshAsync() => _running = ChainAsync(_running);

    private static async Task ChainAsync(Task previous)
    {
        await Task.WhenAny(previous); // a failed run must not block the next one
        _fetched = DateTime.UtcNow;
        var today = DateTime.Today;
        var failed = new List<string>();
        var connected = 0;
        foreach (var service in Enum.GetValues<Service>())
        {
            if (!Accounts.IsConnected(service))
            {
                Cloud.Remove(service);
                Names.Remove(service);
                continue;
            }
            connected++;
            try
            {
                Cloud[service] = await Accounts.UseAsync(service, async c =>
                {
                    var list = await c.ListAsync(today.AddDays(1 - today.Day).AddMonths(-2), today.AddMonths(13));
                    Names[service] = [.. c.Calendars];
                    return list;
                });
            }
            catch (UnauthorizedAccessException)
            {
                failed.Add(L.T($"{service} (neu anmelden)", $"{service} (sign in again)"));
            }
            catch (Exception)
            {
                failed.Add(service.ToString());
                // Tried again after a minute (e.g. no network yet after boot).
                _fetched = DateTime.UtcNow - Every + TimeSpan.FromMinutes(1);
            }
        }
        Status = connected == 0 ? ""
            : failed.Count > 0 ? L.T($"Nicht geladen: {string.Join(", ", failed)} ({DateTime.Now:HH:mm})", $"Not loaded: {string.Join(", ", failed)} ({DateTime.Now:HH:mm})")
            : L.T($"Stand {DateTime.Now:HH:mm}", $"Updated {DateTime.Now:HH:mm}");
        Merge();
        Remind();
    }

    private static void Merge()
    {
        var own = CalendarSettings.Current.Events.Select(e => new Appointment(
            $"local|{e.Id}|{e.Start:yyyyMMddHHmm}", e.Title, e.Location, e.Start, e.End, e.AllDay, "local", e.Id));
        // The same appointment in two accounts is shown once; the deletable one wins.
        var hidden = CalendarSettings.Current.HiddenCalendars;
        Appointments = own.Concat(Cloud.Values.SelectMany(list => list))
            .Where(a => !hidden.Contains(a.Calendar) && !(a.AllDay && WeekNumber.IsMatch(a.Title)) && !IsHoliday(a))
            .GroupBy(a => (a.Title, a.Start, a.End))
            .Select(g => g.OrderByDescending(a => a.Id != "").First())
            .OrderBy(a => a.Start)
            .ToList();
        Updated?.Invoke();
    }

    // Holidays from an account are left out; the month view marks and names them itself.
    // Outlook gives them the country as location.
    private static bool IsHoliday(Appointment a) =>
        a.AllDay && a.Source != "local"
        && Dates.Holidays(a.Start.Year).FirstOrDefault(h => h.Date == a.Start).Name is { } name
        && (a.Title == name || a.Location == "Österreich" || a.Location == "Austria" || HolidayNames.Contains(a.Title));

    private static void Remind()
    {
        var minutes = CalendarSettings.Current.ReminderMinutes;
        if (minutes <= 0) return;

        var now = DateTime.Now;
        var due = Appointments
            .Where(a => !a.AllDay && a.Start.AddMinutes(-minutes) <= now && now < a.Start.AddMinutes(5))
            .ToList();
        if (due.Count == 0) return;

        var done = File.Exists(RemindedFile) ? File.ReadAllLines(RemindedFile).ToList() : [];
        foreach (var a in due.Where(a => !done.Contains(a.Key)))
        {
            done.Add(a.Key);
            Directory.CreateDirectory(Path.GetDirectoryName(RemindedFile)!);
            File.WriteAllLines(RemindedFile, done.TakeLast(200));
            Alerts.Ring($"{a.Start:HH:mm}  {a.Title}", "Windows Notify Calendar.wav", loop: false);
        }
    }
}
