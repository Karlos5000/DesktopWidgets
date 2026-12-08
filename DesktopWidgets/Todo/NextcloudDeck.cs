using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;

namespace DesktopWidgets.Agenda;

// Changing Deck cards. They are read over CalDAV like tasks, but only Deck's own interface can write.
public sealed partial class Nextcloud
{
    private const string DeckPath = "index.php/apps/deck/api/v1.0/boards";
    private const string CardPrefix = "deck:"; // task id of a card: "deck:board/stack/card"

    public static bool IsCard(string taskId) => taskId.StartsWith(CardPrefix);

    private static string CardUrl(string taskId)
    {
        var ids = taskId[CardPrefix.Length..].Split('/');
        return $"{DeckPath}/{ids[0]}/stacks/{ids[1]}/cards/{ids[2]}";
    }

    // New cards go into the first column of the board.
    private async Task AddCardAsync(string board, string title, DateTime? due)
    {
        var stacks = (await DeckAsync(HttpMethod.Get, $"{DeckPath}/{board}/stacks"))!.AsArray().OfType<JsonNode>();
        var first = stacks.OrderBy(s => (long?)s["order"] ?? 0).ThenBy(s => (long)s["id"]!).FirstOrDefault()
                    ?? throw new InvalidOperationException(L.T("Das Board hat noch keine Spalte.", "The board has no column yet."));
        var card = new JsonObject { ["title"] = title, ["type"] = "plain", ["order"] = 999 };
        if (due is { } day)
            card["duedate"] = new DateTimeOffset(DateTime.SpecifyKind(day.Date.AddHours(12), DateTimeKind.Local))
                .ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);
        await DeckAsync(HttpMethod.Post, $"{DeckPath}/{board}/stacks/{(long)first["id"]!}/cards", card);
    }

    private async Task SetCardDoneAsync(string taskId, bool done)
    {
        var url = CardUrl(taskId);
        var card = (await DeckAsync(HttpMethod.Get, url))!.AsObject();
        // Older Deck versions know no "done"; there a finished card is archived.
        if (!card.ContainsKey("done"))
        {
            await DeckAsync(HttpMethod.Put, $"{url}/{(done ? "archive" : "unarchive")}");
            return;
        }

        // Deck empties whatever is not sent along, so everything goes back as it was.
        var body = new JsonObject();
        foreach (var field in new[] { "title", "type", "description", "order", "duedate", "startdate", "archived", "color" })
            if (card.ContainsKey(field)) body[field] = card[field]?.DeepClone();
        var owner = card["owner"];
        body["owner"] = owner is JsonObject o ? (string?)o["uid"] : (string?)owner;
        body["done"] = done ? DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture) : null;
        await DeckAsync(HttpMethod.Put, url, body);
    }

    private async Task<JsonNode?> DeckAsync(HttpMethod method, string path, JsonNode? body = null)
    {
        using var request = Request(method, path);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Add("OCS-APIRequest", "true");
        if (body is not null) request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        using var response = await SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        return text == "" ? null : JsonNode.Parse(text);
    }
}
