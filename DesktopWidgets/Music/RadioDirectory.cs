using System.Net.Http;
using System.Text.Json.Nodes;

namespace DesktopWidgets.Music;

// Station search in the free directory radio-browser.info; only the search words go there.
public static class RadioDirectory
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

    // What Windows plays without extra codecs.
    private static readonly string[] Playable = ["MP3", "AAC", "AAC+"];

    static RadioDirectory() => Http.DefaultRequestHeaders.UserAgent.ParseAdd(
        $"DesktopWidgets/{typeof(RadioDirectory).Assembly.GetName().Version!.ToString(3)}");

    // Most listened first. An empty name lists the popular stations of the country.
    public static async Task<List<RadioStation>> SearchAsync(string name, string country)
    {
        var url = "https://all.api.radio-browser.info/json/stations/search?limit=60&hidebroken=true&order=clickcount&reverse=true"
                  + $"&name={Uri.EscapeDataString(name)}&countrycode={Uri.EscapeDataString(country)}";
        var found = JsonNode.Parse(await Http.GetStringAsync(url))!.AsArray();
        return Read(found.OfType<JsonNode>());
    }

    internal static List<RadioStation> Read(IEnumerable<JsonNode> found) => found
        // url_resolved is the stream itself; url may only be a playlist file.
        .Select(s => (Name: ((string?)s["name"] ?? "").Trim(), Url: (string?)s["url_resolved"] ?? "",
            Codec: ((string?)s["codec"] ?? "").ToUpperInvariant(), Rate: (int?)s["bitrate"] ?? 0,
            Country: (string?)s["countrycode"] ?? "",
            Hls: (int?)s["hls"] == 1 || IsHls((string?)s["url_resolved"] ?? "")))
        .Where(s => s.Name != "" && Playable.Contains(s.Codec) && IsStream(s.Url))
        // HLS stations announce no song titles: after the others, and marked.
        .OrderBy(s => s.Hls)
        .Select(s => new RadioStation(s.Name, s.Url,
            string.Join(" · ", new[] { s.Codec, s.Rate > 0 ? $"{s.Rate} kbit" : "", s.Country, s.Hls ? L.T("ohne Titel", "no titles") : "" }.Where(t => t != ""))))
        .DistinctBy(s => s.Url)
        .ToList();

    public static bool IsHls(string url) => url.Contains("m3u8", StringComparison.OrdinalIgnoreCase);

    public static bool IsStream(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps);
}
