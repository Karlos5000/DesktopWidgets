using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text.Json.Nodes;

namespace DesktopWidgets.Agenda;

// One task list. Source: "local", "google", "outlook" or "nextcloud".
public record TaskList(string Source, string Id, string Name, bool ReadOnly = false)
{
    public string Key => $"{Source}|{Id}";
}

// An open task. Google and the widget only know a due date, no time.
// Note is shown under the title, e.g. the column of a Deck card.
public record TodoItem(string Source, string ListId, string Id, string Title, DateTime? Due,
    bool ReadOnly = false, string Note = "");

public record TaskGroup(TaskList List, List<TodoItem> Items);

// What the widget does with the tasks of an account.
public interface ITaskAccount
{
    Task<List<TaskGroup>> ListTasksAsync();
    Task AddTaskAsync(string listId, string title, DateTime? due);
    Task SetDoneAsync(string listId, string taskId, bool done);
    Task DeleteTaskAsync(string listId, string taskId);
}

// Google Tasks and Microsoft To Do, with the same sign-in as the calendar.
public sealed partial class CloudCalendar : ITaskAccount
{
    // All lists of the account with their open tasks.
    public async Task<List<TaskGroup>> ListTasksAsync()
    {
        var source = Google ? "google" : "outlook";
        var result = new List<TaskGroup>();
        var lists = await PagesAsync(Google
            ? $"{endpoints.Tasks}/users/@me/lists?maxResults=100"
            : $"{endpoints.Tasks}/lists");
        foreach (var list in lists)
        {
            var id = (string)list["id"]!;
            var name = (string?)list[Google ? "title" : "displayName"] ?? L.T("Aufgaben", "Tasks");
            var items = (await OpenTasksAsync(id))
                .Where(t => (string?)t["status"] != "completed")
                .Select(t => new TodoItem(source, id, (string)t["id"]!, Title(t), Due(t)))
                .ToList();
            result.Add(new TaskGroup(new TaskList(source, id, name), items));
        }
        return result;
    }

    private async Task<List<JsonNode>> OpenTasksAsync(string listId)
    {
        if (Google) return await PagesAsync($"{ListUrl(listId)}?maxResults=100&showCompleted=false");
        try
        {
            return await PagesAsync($"{ListUrl(listId)}?$top=100&$filter=status ne 'completed'");
        }
        catch (HttpRequestException e) when (e.StatusCode == HttpStatusCode.BadRequest)
        {
            // The docs do not promise the filter for every list; done tasks are dropped here anyway.
            return await PagesAsync(ListUrl(listId));
        }
    }

    public Task AddTaskAsync(string listId, string title, DateTime? due)
    {
        var body = new JsonObject { ["title"] = title };
        if (due is { } day)
        {
            var date = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (Google) body["due"] = $"{date}T00:00:00.000Z";
            else body["dueDateTime"] = new JsonObject { ["dateTime"] = $"{date}T00:00:00", ["timeZone"] = TimeZoneInfo.Local.Id };
        }
        return SendAsync(HttpMethod.Post, ListUrl(listId), body);
    }

    public Task SetDoneAsync(string listId, string taskId, bool done) => SendAsync(HttpMethod.Patch,
        $"{ListUrl(listId)}/{Uri.EscapeDataString(taskId)}",
        new JsonObject { ["status"] = done ? "completed" : Google ? "needsAction" : "notStarted" });

    public Task DeleteTaskAsync(string listId, string taskId) =>
        SendAsync(HttpMethod.Delete, $"{ListUrl(listId)}/{Uri.EscapeDataString(taskId)}");

    private string ListUrl(string listId) => $"{endpoints.Tasks}/lists/{Uri.EscapeDataString(listId)}/tasks";

    private static string Title(JsonNode task) =>
        (string?)task["title"] is { } title && !string.IsNullOrWhiteSpace(title) ? title.Trim() : L.T("(ohne Titel)", "(no title)");

    private DateTime? Due(JsonNode task)
    {
        if (Google)
        {
            // "2027-03-12T00:00:00.000Z": only the date counts, no time zone conversion.
            return (string?)task["due"] is { Length: >= 10 } due
                ? DateTime.ParseExact(due[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture)
                : null;
        }
        // Midnight of some zone given in UTC; the nearest midnight is the date.
        return (string?)task["dueDateTime"]?["dateTime"] is { } time
            ? DateTime.Parse(time, CultureInfo.InvariantCulture).AddHours(12).Date
            : null;
    }
}
