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
            Country: (string?)s["countrycode"] ?? ""))
        .Where(s => s.Name != "" && Playable.Contains(s.Codec) && IsStream(s.Url))
        .Select(s => new RadioStation(s.Name, s.Url,
            string.Join(" · ", new[] { s.Codec, s.Rate > 0 ? $"{s.Rate} kbit" : "", s.Country }.Where(t => t != ""))))
        .DistinctBy(s => s.Url)
        .ToList();

    public static bool IsStream(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps);
}
