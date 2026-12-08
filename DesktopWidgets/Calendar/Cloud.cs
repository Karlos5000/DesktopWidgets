using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace DesktopWidgets.Agenda;

public enum Service { Google, Outlook }

// One appointment in local time. All-day appointments start and end at midnight (end exclusive).
// Source: "local", "google" or "outlook". Id is empty if it cannot be deleted (read-only calendar).
// Calendar is the CalendarInfo.Key it came from, empty for local ones.
public record Appointment(string Key, string Title, string Location, DateTime Start, DateTime End, bool AllDay,
    string Source, string Id, string Calendar = "");

// One calendar of an account.
public record CalendarInfo(string Key, string Name);

// A new appointment, in local time. All-day: End is the day after the last day.
public record NewEvent(string Title, string Location, DateTime Start, DateTime End, bool AllDay);

public record Endpoints(Service Service, string Authorize, string Token, string Api, string Tasks, string Scope,
    string RedirectHost)
{
    public static readonly Endpoints Google = new(Service.Google,
        "https://accounts.google.com/o/oauth2/v2/auth",
        "https://oauth2.googleapis.com/token",
        "https://www.googleapis.com/calendar/v3",
        "https://tasks.googleapis.com/tasks/v1",
        "https://www.googleapis.com/auth/calendar.events https://www.googleapis.com/auth/calendar.calendarlist.readonly "
        + "https://www.googleapis.com/auth/tasks",
        "127.0.0.1");

    // Private Microsoft accounts (outlook.com, hotmail.com, ...).
    public static readonly Endpoints Outlook = new(Service.Outlook,
        "https://login.microsoftonline.com/consumers/oauth2/v2.0/authorize",
        "https://login.microsoftonline.com/consumers/oauth2/v2.0/token",
        "https://graph.microsoft.com/v1.0/me",
        "https://graph.microsoft.com/v1.0/me/todo",
        "offline_access https://graph.microsoft.com/Calendars.ReadWrite https://graph.microsoft.com/Tasks.ReadWrite",
        "localhost");
}

// Sign-in (OAuth with PKCE, no password passes through the app) and the calendars of one account.
public sealed partial class CloudCalendar(Endpoints endpoints, string clientId, string clientSecret, string refreshToken, HttpClient http)
{
    private readonly SemaphoreSlim _renewing = new(1);
    private string _access = "";
    private DateTime _expires;

    // Microsoft hands out a new one with every use, so the caller has to store it again.
    public string RefreshToken { get; private set; } = refreshToken;

    // Filled by ListAsync.
    public List<CalendarInfo> Calendars { get; } = [];

    private bool Google => endpoints.Service == Service.Google;

    // Opens the browser, waits for the answer on this PC and returns the refresh token.
    public static async Task<string> SignInAsync(Endpoints endpoints, string clientId, string clientSecret,
        Action<string> openBrowser, HttpClient http, CancellationToken cancel)
    {
        var verifier = Random(48);
        var state = Random(16);
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var redirect = $"http://{endpoints.RedirectHost}:{((IPEndPoint)listener.LocalEndpoint).Port}";
            openBrowser(endpoints.Authorize + "?" + Query(
                ("client_id", clientId), ("redirect_uri", redirect), ("response_type", "code"),
                ("scope", endpoints.Scope), ("state", state),
                ("code_challenge", Base64(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)))),
                ("code_challenge_method", "S256"), ("access_type", "offline"), ("prompt", "consent")));

            var code = await ReceiveAsync(listener, state, cancel);
            var token = await TokenAsync(endpoints, clientId, clientSecret, http,
                ("grant_type", "authorization_code"), ("code", code), ("redirect_uri", redirect), ("code_verifier", verifier));
            return (string?)token["refresh_token"] ?? throw new InvalidOperationException(L.T("Keine Dauer-Anmeldung erhalten.", "No permanent sign-in received."));
        }
        finally
        {
            listener.Stop();
        }
    }

    private static async Task<string> ReceiveAsync(TcpListener listener, string state, CancellationToken cancel)
    {
        while (true)
        {
            using var client = await listener.AcceptTcpClientAsync(cancel);
            var stream = client.GetStream();
            var buffer = new byte[8192];
            int length;
            // Browsers may open a spare connection and send nothing; it must not block the real answer.
            using (var patience = CancellationTokenSource.CreateLinkedTokenSource(cancel))
            {
                patience.CancelAfter(TimeSpan.FromSeconds(3));
                try { length = await stream.ReadAsync(buffer, patience.Token); }
                catch (Exception e) when (!cancel.IsCancellationRequested && e is OperationCanceledException or System.IO.IOException)
                {
                    continue;
                }
            }
            // "GET /?code=...&state=... HTTP/1.1"
            var parts = Encoding.ASCII.GetString(buffer, 0, length).Split(' ');
            var target = parts.Length > 1 ? parts[1] : "";
            var query = target[(target.IndexOf('?') + 1)..]
                .Split('&')
                .Select(p => p.Split('=', 2))
                .Where(p => p.Length == 2)
                .ToDictionary(p => p[0], p => Uri.UnescapeDataString(p[1]));

            var ours = query.GetValueOrDefault("state") == state;
            var page = ours && query.ContainsKey("code")
                ? L.T("Angemeldet. Dieses Fenster kann geschlossen werden.", "Signed in. You can close this window.")
                : L.T("Anmeldung nicht abgeschlossen.", "Sign-in not completed.");
            var body = Encoding.UTF8.GetBytes($"<!doctype html><meta charset=utf-8><p>{page}</p>");
            await stream.WriteAsync(Encoding.ASCII.GetBytes(
                $"HTTP/1.1 200 OK\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n"), cancel);
            await stream.WriteAsync(body, cancel);

            if (!ours) continue; // e.g. a favicon request
            return query.GetValueOrDefault("code")
                   ?? throw new InvalidOperationException(L.T($"Abgelehnt: {query.GetValueOrDefault("error")}", $"Rejected: {query.GetValueOrDefault("error")}"));
        }
    }

    private static async Task<JsonNode> TokenAsync(Endpoints endpoints, string clientId, string clientSecret,
        HttpClient http, params (string, string)[] values)
    {
        var form = values.ToDictionary(v => v.Item1, v => v.Item2);
        form["client_id"] = clientId;
        if (clientSecret != "") form["client_secret"] = clientSecret;
        using var response = await http.PostAsync(endpoints.Token, new FormUrlEncodedContent(form));
        var json = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        if (!response.IsSuccessStatusCode)
            throw new UnauthorizedAccessException((string?)json["error_description"] ?? (string?)json["error"] ?? L.T("Anmeldung abgelehnt", "Sign-in rejected"));
        return json;
    }

    private async Task<JsonNode?> SendAsync(HttpMethod method, string url, JsonNode? body = null)
    {
        await _renewing.WaitAsync();
        try
        {
            if (_access == "" || DateTime.UtcNow >= _expires)
            {
                var token = await TokenAsync(endpoints, clientId, clientSecret, http,
                    ("grant_type", "refresh_token"), ("refresh_token", RefreshToken));
                _access = (string)token["access_token"]!;
                _expires = DateTime.UtcNow.AddSeconds(((int?)token["expires_in"] ?? 3600) - 60);
                RefreshToken = (string?)token["refresh_token"] ?? RefreshToken;
            }
        }
        finally
        {
            _renewing.Release();
        }

        using var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _access);
        if (!Google) request.Headers.Add("Prefer", "outlook.timezone=\"UTC\"");
        if (body is not null) request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");

        using var response = await http.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
        {
            string? message = null;
            try { message = (string?)JsonNode.Parse(text)?["error"]?["message"]; }
            catch (JsonException) { }
            throw new HttpRequestException(message ?? L.T($"Fehler {(int)response.StatusCode}", $"Error {(int)response.StatusCode}"), null, response.StatusCode);
        }
        return text == "" ? null : JsonNode.Parse(text);
    }

    // All items of a paged answer.
    private async Task<List<JsonNode>> PagesAsync(string first)
    {
        var items = new List<JsonNode>();
        for (var url = first; url is not null;)
        {
            var page = (await SendAsync(HttpMethod.Get, url))!;
            items.AddRange(page[Google ? "items" : "value"]?.AsArray().OfType<JsonNode>() ?? []);
            url = Google
                ? (string?)page["nextPageToken"] is { } next ? $"{first}&pageToken={Uri.EscapeDataString(next)}" : null
                : (string?)page["@odata.nextLink"];
        }
        return items;
    }

    // Every calendar of the account, recurrences already expanded by the server.
    public async Task<List<Appointment>> ListAsync(DateTime from, DateTime to)
    {
        var result = new List<Appointment>();
        Calendars.Clear();
        if (Google)
        {
            foreach (var calendar in await PagesAsync($"{endpoints.Api}/users/me/calendarList?maxResults=250"))
            {
                // Only calendars that are ticked in Google Calendar.
                if ((bool?)calendar["selected"] != true && (bool?)calendar["primary"] != true) continue;
                var id = (string)calendar["id"]!;
                var writable = (string?)calendar["accessRole"] is "owner" or "writer";
                var key = $"google|{id}";
                Calendars.Add(new CalendarInfo(key, (string?)calendar["summaryOverride"] ?? (string?)calendar["summary"] ?? id));
                var url = $"{endpoints.Api}/calendars/{Uri.EscapeDataString(id)}/events?singleEvents=true&maxResults=2500"
                          + $"&timeMin={Utc(from)}&timeMax={Utc(to)}";
                foreach (var item in await PagesAsync(url))
                    if (FromGoogle(item, id, writable) is { } a) result.Add(a with { Calendar = key });
            }
        }
        else
        {
            foreach (var calendar in await PagesAsync($"{endpoints.Api}/calendars?$top=100"))
            {
                var writable = (bool?)calendar["canEdit"] == true;
                var id = (string)calendar["id"]!;
                var key = $"outlook|{id}";
                Calendars.Add(new CalendarInfo(key, (string?)calendar["name"] ?? L.T("Kalender", "Calendar")));
                var url = $"{endpoints.Api}/calendars/{Uri.EscapeDataString(id)}/calendarView"
                          + "?$top=500&$select=id,subject,start,end,isAllDay,location,isCancelled"
                          + $"&startDateTime={Utc(from)}&endDateTime={Utc(to)}";
                foreach (var item in await PagesAsync(url))
                    if (FromOutlook(item, writable) is { } a) result.Add(a with { Calendar = key });
            }
        }
        return result;
    }

    private static Appointment? FromGoogle(JsonNode e, string calendar, bool writable)
    {
        if ((string?)e["status"] == "cancelled" || e["start"] is null) return null;
        var allDay = e["start"]!["date"] is not null;
        DateTime Read(JsonNode time) => allDay
            ? DateTime.ParseExact((string)time["date"]!, "yyyy-MM-dd", CultureInfo.InvariantCulture)
            : DateTimeOffset.Parse((string)time["dateTime"]!, CultureInfo.InvariantCulture).LocalDateTime;
        var id = (string)e["id"]!;
        return Make("google", id, writable ? $"{calendar}|{id}" : "", (string?)e["summary"], (string?)e["location"],
            Read(e["start"]!), Read(e["end"]!), allDay);
    }

    private static Appointment? FromOutlook(JsonNode e, bool writable)
    {
        if ((bool?)e["isCancelled"] == true) return null;
        var allDay = (bool?)e["isAllDay"] == true;
        DateTime Read(JsonNode time)
        {
            var utc = DateTime.Parse((string)time["dateTime"]!, CultureInfo.InvariantCulture);
            // All-day entries are midnight in some zone; the nearest midnight is the date.
            return allDay ? utc.AddHours(12).Date : DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToLocalTime();
        }
        var id = (string)e["id"]!;
        return Make("outlook", id, writable ? id : "", (string?)e["subject"], (string?)e["location"]?["displayName"],
            Read(e["start"]!), Read(e["end"]!), allDay);
    }

    private static Appointment Make(string source, string eventId, string deleteId, string? title, string? location,
        DateTime start, DateTime end, bool allDay) =>
        new($"{source}|{eventId}|{start:yyyyMMddHHmm}", string.IsNullOrWhiteSpace(title) ? L.T("(ohne Titel)", "(no title)") : title.Trim(),
            location?.Trim() ?? "", start, end, allDay, source, deleteId);

    // Into the main calendar of the account.
    public async Task CreateAsync(NewEvent e)
    {
        JsonNode body;
        if (Google)
        {
            JsonObject Time(DateTime t) => e.AllDay
                ? new() { ["date"] = t.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) }
                : new() { ["dateTime"] = new DateTimeOffset(DateTime.SpecifyKind(t, DateTimeKind.Local)).ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture) };
            body = new JsonObject { ["summary"] = e.Title, ["location"] = e.Location, ["start"] = Time(e.Start), ["end"] = Time(e.End) };
        }
        else
        {
            JsonObject Time(DateTime t) => new()
            {
                ["dateTime"] = t.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture),
                ["timeZone"] = TimeZoneInfo.Local.Id,
            };
            body = new JsonObject
            {
                ["subject"] = e.Title,
                ["location"] = new JsonObject { ["displayName"] = e.Location },
                ["isAllDay"] = e.AllDay,
                ["start"] = Time(e.Start),
                ["end"] = Time(e.End),
            };
        }
        await SendAsync(HttpMethod.Post, Google ? $"{endpoints.Api}/calendars/primary/events" : $"{endpoints.Api}/events", body);
    }

    // id as delivered by ListAsync. For a repeating appointment only this one date is removed.
    public Task DeleteAsync(string id)
    {
        if (!Google) return SendAsync(HttpMethod.Delete, $"{endpoints.Api}/events/{Uri.EscapeDataString(id)}");
        var parts = id.Split('|', 2);
        return SendAsync(HttpMethod.Delete,
            $"{endpoints.Api}/calendars/{Uri.EscapeDataString(parts[0])}/events/{Uri.EscapeDataString(parts[1])}");
    }

    private static string Utc(DateTime local) =>
        local.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    private static string Query(params (string Key, string Value)[] values) =>
        string.Join("&", values.Select(v => $"{v.Key}={Uri.EscapeDataString(v.Value)}"));

    private static string Random(int bytes) => Base64(RandomNumberGenerator.GetBytes(bytes));

    private static string Base64(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
