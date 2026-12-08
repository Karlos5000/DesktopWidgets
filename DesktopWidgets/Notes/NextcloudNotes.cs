using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;

namespace DesktopWidgets.Agenda;

// One note without its text. ETag changes with every change of the note.
public record Note(long Id, string Title, string Category, bool Favorite, long Modified, string ETag, bool ReadOnly);

// The Nextcloud Notes app, with the same app password as the tasks.
public sealed partial class Nextcloud
{
    private const string NotesPath = "index.php/apps/notes/api/v1/notes";

    // Titles only; the text is fetched when a note is opened and never stored.
    public async Task<List<Note>> ListNotesAsync()
    {
        try
        {
            var notes = await NoteRequestAsync(HttpMethod.Get, $"{NotesPath}?exclude=content");
            return notes!.AsArray().OfType<JsonNode>().Select(ToNote).ToList();
        }
        catch (HttpRequestException e) when (e.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest)
        {
            throw new HttpRequestException(L.T("Notizen-App nicht installiert.", "The Notes app is not installed."), e, e.StatusCode);
        }
    }

    public async Task<(Note Note, string Content)> GetNoteAsync(long id)
    {
        var json = (await NoteRequestAsync(HttpMethod.Get, $"{NotesPath}/{id}"))!;
        return (ToNote(json), (string?)json["content"] ?? "");
    }

    public async Task<Note> CreateNoteAsync(string title, string content, string category) =>
        ToNote((await NoteRequestAsync(HttpMethod.Post, NotesPath,
            new JsonObject { ["title"] = title, ["content"] = content, ["category"] = category }))!);

    // Fails with 412 if the note was changed elsewhere since it was read; nothing is overwritten then.
    public async Task<Note> SaveNoteAsync(Note note, string title, string content)
    {
        var body = new JsonObject { ["content"] = content };
        if (title != note.Title) body["title"] = title; // renames the file
        return ToNote((await NoteRequestAsync(HttpMethod.Put, $"{NotesPath}/{note.Id}", body, note.ETag))!);
    }

    // Nextcloud keeps deleted files in its trash bin, if that app is on.
    public async Task DeleteNoteAsync(long id)
    {
        using var request = Request(HttpMethod.Delete, $"{NotesPath}/{id}");
        using var response = await SendAsync(request);
    }

    private async Task<JsonNode?> NoteRequestAsync(HttpMethod method, string path, JsonNode? body = null, string etag = "")
    {
        using var request = Request(method, path);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        // The server expects the quotes.
        if (etag != "") request.Headers.TryAddWithoutValidation("If-Match", $"\"{etag}\"");
        if (body is not null) request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        using var response = await SendAsync(request);
        return JsonNode.Parse(await response.Content.ReadAsStringAsync());
    }

    private static Note ToNote(JsonNode n) => new((long)n["id"]!, (string?)n["title"] ?? "", (string?)n["category"] ?? "",
        (bool?)n["favorite"] == true, (long?)n["modified"] ?? 0, (string?)n["etag"] ?? "",
        (bool?)n["readonly"] == true || (bool?)n["error"] == true);
}
