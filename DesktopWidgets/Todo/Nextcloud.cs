using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace DesktopWidgets.Agenda;

// The task lists of a Nextcloud account over CalDAV, signed in with an app password.
// List ids and task ids are the server's paths.
public sealed partial class Nextcloud(string server, string user, string password, HttpClient http) : ITaskAccount
{
    private static readonly XNamespace Dav = "DAV:";
    private static readonly XNamespace Cal = "urn:ietf:params:xml:ns:caldav";

    private string _home = "";

    // Short timeout, so a server that is switched off does not hold up the other accounts for long.
    // No redirects: .NET would follow without the password, which looks like a wrong one.
    // No cookies: after a request to the notes, Nextcloud rejects the tasks if the session comes along.
    public static HttpClient NewClient() =>
        new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }) { Timeout = TimeSpan.FromSeconds(10) };

    // "cloud.example.com/index.php/apps/..." and the like become the plain base address.
    public static string BaseAddress(string input)
    {
        var text = input.Trim();
        if (!text.Contains("://")) text = "https://" + text;
        text = Regex.Replace(text, @"/(remote\.php|index\.php|apps)(/.*)?$", "");
        return text.TrimEnd('/') + "/";
    }

    public async Task<List<TaskGroup>> ListTasksAsync()
    {
        var result = new List<TaskGroup>();
        foreach (var (href, name) in await ListsAsync())
        {
            var found = await QueryAsync("REPORT", href, "1",
                new XElement(Cal + "calendar-query",
                    new XElement(Dav + "prop", new XElement(Dav + "getetag"), new XElement(Cal + "calendar-data")),
                    new XElement(Cal + "filter",
                        new XElement(Cal + "comp-filter", new XAttribute("name", "VCALENDAR"),
                            new XElement(Cal + "comp-filter", new XAttribute("name", "VTODO"),
                                new XElement(Cal + "prop-filter", new XAttribute("name", "COMPLETED"),
                                    new XElement(Cal + "is-not-defined")))))));
            var todos = found
                .Select(f => (Id: f.Href, Todo: Todo(f.Prop.Element(Cal + "calendar-data")?.Value ?? "")))
                .Where(t => t.Todo.Count > 0).ToList();
            // Deck shows its boards here too. Each column comes as a task of its own.
            var deck = href.Contains("/app-generated--") || todos.Any(t => IsColumn(t.Todo));
            var columns = todos.Where(t => IsColumn(t.Todo)).ToDictionary(t => Value(t.Todo, "UID")!,
                t => Regex.Replace(Unescape(Value(t.Todo, "SUMMARY") ?? ""), "^List : ", ""));
            var board = Board(href);
            var readOnly = deck && board == "";
            var items = new List<TodoItem>();
            foreach (var (item, todo) in todos)
            {
                if (IsColumn(todo) || Value(todo, "STATUS") is "COMPLETED" or "CANCELLED") continue;
                var title = Unescape(Value(todo, "SUMMARY") ?? "").Trim();
                var stack = Value(todo, "RELATED-TO") ?? "";
                // A card is changed through Deck, which wants board, column and card.
                var card = board == "" ? "" : $"{CardPrefix}{board}/{Number(stack, "deck-stack-")}/{Number(Value(todo, "UID"), "deck-card-")}";
                var complete = card != "" && !card.Contains("//") && !card.EndsWith('/');
                items.Add(new TodoItem("nextcloud", href, complete ? card : item, title == "" ? L.T("(ohne Titel)", "(no title)") : title,
                    Due(Value(todo, "DUE")), deck && !complete, columns.GetValueOrDefault(stack) ?? ""));
            }
            result.Add(new TaskGroup(new TaskList("nextcloud", href, name, readOnly), items));
        }
        return result;
    }

    private static bool IsColumn(List<(string Name, string Value)> todo) =>
        Value(todo, "UID")?.StartsWith("deck-stack-") == true;

    // The board number of a Deck list, empty for other lists.
    private static string Board(string href) => Regex.Match(href, @"/app-generated--deck--board-(\d+)/").Groups[1].Value;

    private static string Number(string? uid, string prefix) =>
        Regex.Match(uid ?? "", $"^{prefix}(\\d+)$").Groups[1].Value;

    // Calendars that can hold tasks: path and name.
    private async Task<List<(string Href, string Name)>> ListsAsync()
    {
        if (_home == "")
        {
            var principal = await HrefAsync("remote.php/dav/", Dav + "current-user-principal");
            _home = await HrefAsync(principal, Cal + "calendar-home-set");
        }
        var found = await QueryAsync("PROPFIND", _home, "1",
            new XElement(Dav + "propfind", new XElement(Dav + "prop",
                new XElement(Dav + "resourcetype"), new XElement(Dav + "displayname"),
                new XElement(Cal + "supported-calendar-component-set"))));
        return found
            .Where(f => f.Prop.Element(Dav + "resourcetype")?.Element(Cal + "calendar") is not null)
            .Where(f => f.Prop.Element(Cal + "supported-calendar-component-set") is not { } set
                        || set.Elements(Cal + "comp").Any(c => (string?)c.Attribute("name") == "VTODO"))
            .Select(f => (f.Href, f.Prop.Element(Dav + "displayname")?.Value is { Length: > 0 } name ? name : L.T("Aufgaben", "Tasks")))
            .ToList();
    }

    private async Task<string> HrefAsync(string path, XName property)
    {
        var found = await QueryAsync("PROPFIND", path, "0",
            new XElement(Dav + "propfind", new XElement(Dav + "prop", new XElement(property))));
        return found.Select(f => f.Prop.Element(property)?.Element(Dav + "href")?.Value).FirstOrDefault(h => h is not null)
               ?? throw new InvalidOperationException(L.T("Das ist keine Nextcloud-Antwort. Adresse prüfen.", "That is not a Nextcloud answer. Check the address."));
    }

    // The properties the server found, per resource.
    private async Task<List<(string Href, XElement Prop)>> QueryAsync(string method, string path, string depth, XElement body)
    {
        using var request = Request(new HttpMethod(method), path);
        request.Headers.Add("Depth", depth);
        request.Content = new StringContent(body.ToString(), Encoding.UTF8, "application/xml");
        using var response = await SendAsync(request);
        var xml = XDocument.Parse(await response.Content.ReadAsStringAsync());
        return xml.Descendants(Dav + "response")
            .SelectMany(r => r.Elements(Dav + "propstat")
                .Where(p => p.Element(Dav + "status")?.Value.Contains(" 200 ") == true)
                .Select(p => (r.Element(Dav + "href")!.Value, p.Element(Dav + "prop")!)))
            .ToList();
    }

    public async Task AddTaskAsync(string listId, string title, DateTime? due)
    {
        if (Board(listId) is { Length: > 0 } board)
        {
            await AddCardAsync(board, title, due);
            return;
        }
        var id = Guid.NewGuid().ToString();
        var now = Stamp();
        var lines = new List<string>
        {
            "BEGIN:VCALENDAR", "VERSION:2.0", "PRODID:-//DesktopWidgets//EN", "BEGIN:VTODO",
            $"UID:{id}", $"DTSTAMP:{now}", $"CREATED:{now}", $"SUMMARY:{Escape(title)}", "STATUS:NEEDS-ACTION",
        };
        if (due is { } day) lines.Add($"DUE;VALUE=DATE:{day.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}");
        lines.AddRange(["END:VTODO", "END:VCALENDAR", ""]);

        using var request = Request(HttpMethod.Put, $"{listId.TrimEnd('/')}/{id}.ics");
        request.Headers.TryAddWithoutValidation("If-None-Match", "*");
        request.Content = Calendar(string.Join("\r\n", lines));
        using var response = await SendAsync(request);
    }

    // Changes only the lines about being done; everything else set on the phone stays.
    public async Task SetDoneAsync(string listId, string taskId, bool done)
    {
        if (IsCard(taskId))
        {
            await SetCardDoneAsync(taskId, done);
            return;
        }
        using var get = Request(HttpMethod.Get, taskId);
        using var current = await SendAsync(get);
        var ics = await current.Content.ReadAsStringAsync();
        if (Value(Todo(ics), "RRULE") is not null)
            throw new InvalidOperationException(L.T("Wiederkehrende Aufgabe bitte in Nextcloud abhaken.", "Please tick off recurring tasks in Nextcloud."));

        using var put = Request(HttpMethod.Put, taskId);
        if (current.Headers.ETag is { } tag) put.Headers.IfMatch.Add(tag);
        put.Content = Calendar(Marked(ics, done));
        using var response = await SendAsync(put);
    }

    public async Task DeleteTaskAsync(string listId, string taskId)
    {
        using var request = Request(HttpMethod.Delete, IsCard(taskId) ? CardUrl(taskId) : taskId);
        if (IsCard(taskId)) request.Headers.Add("OCS-APIRequest", "true");
        using var response = await SendAsync(request);
    }

    private static string Marked(string ics, bool done)
    {
        var now = Stamp();
        var result = new List<string>();
        var depth = 0; // 1 = directly inside the task, more = e.g. its alarm
        var skipping = false;
        foreach (var line in ics.Replace("\r\n", "\n").Split('\n'))
        {
            if (line.StartsWith(' ') || line.StartsWith('\t'))
            {
                if (!skipping) result.Add(line);
                continue;
            }
            skipping = false;
            if (line == "BEGIN:VTODO") depth = 1;
            else if (depth > 0 && line.StartsWith("BEGIN:")) depth++;
            else if (depth > 1 && line.StartsWith("END:")) depth--;
            else if (depth == 1 && line == "END:VTODO")
            {
                result.AddRange(done
                    ? ["STATUS:COMPLETED", $"COMPLETED:{now}", "PERCENT-COMPLETE:100", $"LAST-MODIFIED:{now}"]
                    : ["STATUS:NEEDS-ACTION", $"LAST-MODIFIED:{now}"]);
                depth = 0;
            }
            else if (depth == 1 && Name(line) is "STATUS" or "COMPLETED" or "PERCENT-COMPLETE" or "LAST-MODIFIED")
            {
                skipping = true;
                continue;
            }
            result.Add(line);
        }
        return string.Join("\r\n", result);
    }

    // Name (with parameters) and value of the task's own properties, long lines joined.
    private static List<(string Name, string Value)> Todo(string ics)
    {
        var result = new List<(string, string)>();
        var depth = 0;
        foreach (var line in Regex.Replace(ics, "\r?\n[ \t]", "").Split('\n').Select(l => l.TrimEnd('\r')))
        {
            if (line == "BEGIN:VTODO") depth = 1;
            else if (depth > 0 && line.StartsWith("BEGIN:")) depth++;
            else if (depth > 1 && line.StartsWith("END:")) depth--;
            else if (depth == 1 && line == "END:VTODO") break;
            else if (depth == 1 && line.IndexOf(':') is > 0 and var colon)
                result.Add((Name(line), line[(colon + 1)..]));
        }
        return result;
    }

    private static string Name(string line) => line.Split(':', ';')[0].ToUpperInvariant();

    private static string? Value(List<(string Name, string Value)> todo, string name) =>
        todo.Where(p => p.Name == name).Select(p => p.Value).FirstOrDefault();

    // "20261212", "20261212T120000" (local to some zone) or "...Z" (UTC).
    private static DateTime? Due(string? value)
    {
        if (value is { Length: 16 } && value.EndsWith('Z') && DateTime.TryParseExact(value, "yyyyMMdd'T'HHmmss'Z'",
                CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var utc))
            return utc.ToLocalTime().Date;
        return value is { Length: >= 8 } && DateTime.TryParseExact(value[..8], "yyyyMMdd",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;
    }

    private static string Escape(string text) =>
        text.Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,").Replace("\r", "").Replace("\n", "\\n");

    private static string Unescape(string text) =>
        Regex.Replace(text, @"\\(.)", m => m.Groups[1].Value is "n" or "N" ? " " : m.Groups[1].Value);

    private static string Stamp() => DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);

    private static StringContent Calendar(string ics) => new(ics, Encoding.UTF8, "text/calendar");

    private HttpRequestMessage Request(HttpMethod method, string path)
    {
        // Paths from the server are already encoded and start at the host.
        var request = new HttpRequestMessage(method, new Uri(new Uri(server), path));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes($"{user}:{password}")));
        return request;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request)
    {
        var response = await http.SendAsync(request);
        if (response.IsSuccessStatusCode) return response;
        var status = response.StatusCode;
        var elsewhere = response.Headers.Location;
        var method = request.Method;
        response.Dispose();
        throw new HttpRequestException(status switch
        {
            _ when (int)status is 301 or 302 or 307 or 308 && elsewhere is not null =>
                L.T($"Adresse leitet weiter auf {new Uri(new Uri(server), elsewhere)}. Bitte diese eintragen.", $"The address redirects to {new Uri(new Uri(server), elsewhere)}. Please enter that one."),
            HttpStatusCode.Unauthorized => L.T("Anmeldung abgelehnt. Benutzername und App-Passwort prüfen.", "Sign-in rejected. Check user name and app password."),
            HttpStatusCode.Forbidden => L.T("Keine Schreibrechte.", "No write permission."),
            HttpStatusCode.Locked => L.T("Gerade gesperrt, bitte später nochmal.", "Locked right now, please try again later."),
            HttpStatusCode.InsufficientStorage => L.T("Kein Speicherplatz mehr am Server.", "No space left on the server."),
            HttpStatusCode.PreconditionFailed => L.T("Inzwischen woanders geändert, bitte nochmal.", "Changed elsewhere meanwhile, please try again."),
            _ => L.T($"Fehler {(int)status} ({method})", $"Error {(int)status} ({method})"),
        }, null, status);
    }
}
