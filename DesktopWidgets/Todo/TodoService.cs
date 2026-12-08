using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Windows.Threading;
using DesktopWidgets.Agenda;
using DesktopWidgets.Clocks;

namespace DesktopWidgets.Todos;

// Collects own and account tasks and rings on the due day. Runs with the app, not with the widget.
public static class TodoService
{
    private static readonly TimeSpan Every = TimeSpan.FromMinutes(2);
    private static readonly DispatcherTimer Ticker = new() { Interval = TimeSpan.FromSeconds(30) };

    private static readonly string RemindedFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DesktopWidgets", "reminded-tasks.txt");

    private static readonly Dictionary<Service, List<TaskGroup>> Cloud = []; // last good answer per account
    private static List<TaskGroup> _nextcloud = [];
    private static NextcloudAccount.Data? _refused; // wrong password: no retries until connected again
    private static DateTime _fetched;
    private static TodoItem? _lastDone;
    private static DateTime _doneAt;
    private static Task _running = Task.CompletedTask;

    // All lists, hidden ones too.
    public static IReadOnlyList<TaskGroup> Groups { get; private set; } = [];
    public static IEnumerable<TaskGroup> Shown => Groups.Where(g => !TodoSettings.Current.HiddenLists.Contains(g.List.Key));
    public static string Status { get; private set; } = "";
    // Can be undone for a minute.
    public static TodoItem? LastDone => DateTime.UtcNow - _doneAt < TimeSpan.FromMinutes(1) ? _lastDone : null;
    public static event Action? Updated;

    public static void Start()
    {
        Ticker.Tick += async (_, _) =>
        {
            if (DateTime.UtcNow - _fetched >= Every) await RefreshAsync();
            Remind();
        };
        TodoSettings.Current.Changed += Merge;
        Accounts.Changed += async () => await RefreshAsync();
        NextcloudAccount.Changed += async () => await RefreshAsync();
        Ticker.Start();
        Merge();
        _ = RefreshAsync();
    }

    public static async Task AddAsync(TaskList list, string title, DateTime? due)
    {
        var settings = TodoSettings.Current;
        settings.LastList = list.Key;
        // Entered after today's reminder time: no ringing right away.
        if (due == DateTime.Today && ReminderPassed()) MarkReminded(ReminderKey(list.Key, title));

        if (list.Source == "local")
        {
            settings.Lists.First(l => l.Id == list.Id).Tasks
                .Add(new LocalTask { Id = Guid.NewGuid().ToString("N"), Title = title, Due = due });
            settings.Save();
            return;
        }
        await UseAsync(list.Source, a => a.AddTaskAsync(list.Id, title, due));
        settings.Save();
        await RefreshAsync();
    }

    public static async Task SetDoneAsync(TodoItem item, bool done)
    {
        _lastDone = done ? item : null;
        _doneAt = DateTime.UtcNow;
        if (item.Source == "local")
        {
            var list = TodoSettings.Current.Lists.FirstOrDefault(l => l.Id == item.ListId);
            if (list?.Tasks.FirstOrDefault(t => t.Id == item.Id) is not { } task) return;
            task.Done = done;
            // Only the last few done ones are kept.
            foreach (var old in list.Tasks.Where(t => t.Done).SkipLast(20).ToList()) list.Tasks.Remove(old);
            TodoSettings.Current.Save();
            return;
        }
        // Gone at once, the account follows.
        if (done) Forget(item);
        try
        {
            await UseAsync(item.Source, a => a.SetDoneAsync(item.ListId, item.Id, done));
        }
        catch
        {
            _lastDone = null;
            throw;
        }
        finally
        {
            await RefreshAsync();
        }
    }

    public static async Task DeleteAsync(TodoItem item)
    {
        if (item.Source == "local")
        {
            TodoSettings.Current.Lists.FirstOrDefault(l => l.Id == item.ListId)?.Tasks.RemoveAll(t => t.Id == item.Id);
            TodoSettings.Current.Save();
            return;
        }
        await UseAsync(item.Source, a => a.DeleteTaskAsync(item.ListId, item.Id));
        Forget(item);
        await RefreshAsync();
    }

    private static Task UseAsync(string source, Func<ITaskAccount, Task> call) => source == "nextcloud"
        ? call(NextcloudAccount.Client)
        : Accounts.UseAsync(source == "google" ? Service.Google : Service.Outlook,
            async c => { await call(c); return true; });

    private static void Forget(TodoItem item)
    {
        foreach (var groups in Cloud.Values.Append(_nextcloud))
            foreach (var group in groups)
                group.Items.RemoveAll(i => i.Source == item.Source && i.Id == item.Id);
        Merge();
    }

    // Calls run one after the other, so a refresh after saving sees the change.
    public static Task RefreshAsync() => _running = ChainAsync(_running);

    private static async Task ChainAsync(Task previous)
    {
        await Task.WhenAny(previous); // a failed run must not block the next one
        _fetched = DateTime.UtcNow;
        var failed = new List<string>();
        var connected = 0;
        foreach (var service in Enum.GetValues<Service>())
        {
            if (!Accounts.IsConnected(service))
            {
                Cloud.Remove(service);
                continue;
            }
            connected++;
            try
            {
                Cloud[service] = await Accounts.UseAsync(service, c => c.ListTasksAsync());
            }
            catch (UnauthorizedAccessException)
            {
                failed.Add(L.T($"{service} (neu anmelden)", $"{service} (sign in again)"));
            }
            catch (HttpRequestException e) when (e.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                // Google says so if the Tasks API is off; otherwise the sign-in is older than the tasks.
                failed.Add(e.Message.Contains("has not been used") || e.Message.Contains("disabled")
                    ? L.T($"{service} (Tasks-API aktivieren)", $"{service} (enable the Tasks API)")
                    : L.T($"{service} (für Aufgaben neu anmelden)", $"{service} (sign in again for tasks)"));
            }
            catch (Exception)
            {
                failed.Add(service.ToString());
                _fetched = DateTime.UtcNow - Every + TimeSpan.FromMinutes(1);
            }
        }
        if (!NextcloudAccount.IsConnected) _nextcloud = [];
        else
        {
            connected++;
            if (_refused == NextcloudAccount.Current) failed.Add(L.T("Nextcloud (App-Passwort prüfen)", "Nextcloud (check the app password)"));
            else
            {
                try
                {
                    _nextcloud = await NextcloudAccount.Client.ListTasksAsync();
                }
                catch (HttpRequestException e) when (e.StatusCode == HttpStatusCode.Unauthorized)
                {
                    // Nextcloud slows down a PC that keeps trying a wrong password.
                    _refused = NextcloudAccount.Current;
                    failed.Add(L.T("Nextcloud (App-Passwort prüfen)", "Nextcloud (check the app password)"));
                }
                catch (Exception)
                {
                    failed.Add("Nextcloud");
                }
            }
        }
        Status = connected == 0 ? ""
            : failed.Count > 0 ? L.T($"Nicht geladen: {string.Join(", ", failed)}", $"Not loaded: {string.Join(", ", failed)}")
            : L.T($"Stand {DateTime.Now:HH:mm}", $"Updated {DateTime.Now:HH:mm}");
        Merge();
        Remind();
    }

    private static void Merge()
    {
        var local = TodoSettings.Current.Lists.Select(l => new TaskGroup(
            new TaskList("local", l.Id, l.Name),
            l.Tasks.Where(t => !t.Done).Select(t => new TodoItem("local", l.Id, t.Id, t.Title, t.Due)).ToList()));
        Groups = local.Concat(Cloud.OrderBy(c => c.Key).SelectMany(c => c.Value)).Concat(_nextcloud).ToList();
        Updated?.Invoke();
    }

    private static string ReminderKey(string listKey, string title) => $"{listKey}|{DateTime.Today:yyyyMMdd}|{title}";

    private static bool ReminderPassed() =>
        TimeOnly.TryParseExact(TodoSettings.Current.ReminderTime, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
        && TimeOnly.FromDateTime(DateTime.Now) >= time;

    private static List<string> Reminded() => File.Exists(RemindedFile) ? File.ReadAllLines(RemindedFile).ToList() : [];

    private static void MarkReminded(params string[] keys)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(RemindedFile)!);
        File.WriteAllLines(RemindedFile, Reminded().Concat(keys).TakeLast(200));
    }

    // One window for all tasks that are due today.
    private static void Remind()
    {
        if (!ReminderPassed()) return;
        var today = Shown.SelectMany(g => g.Items.Where(i => i.Due == DateTime.Today)
            .Select(i => (Key: ReminderKey(g.List.Key, i.Title), i.Title))).ToList();
        if (today.Count == 0) return;

        var done = Reminded();
        var due = today.Where(t => !done.Contains(t.Key)).ToList();
        if (due.Count == 0) return;
        MarkReminded(due.Select(t => t.Key).ToArray());
        Alerts.Ring(L.T("Heute fällig:\n", "Due today:\n") + string.Join("\n", due.Select(t => $"• {t.Title}")),
            "Windows Notify Calendar.wav", loop: false);
    }
}
