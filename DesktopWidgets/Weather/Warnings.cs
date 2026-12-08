using System.Globalization;
using System.Text.Json;

namespace DesktopWidgets.Weather;

// Official weather warning in local time. Level 1 yellow, 2 orange, 3 and more red.
public record Warning(int Level, string Title, string Text, DateTime Start, DateTime End);

// Austria: GeoSphere Austria. Germany: DWD via Bright Sky. Other countries have no source here.
public static class Warnings
{
    private static readonly CultureInfo De = L.Culture;

    public static bool Supported(string country) => country is "AT" or "DE";

    // Null if the source could not be read, which is not the same as "no warnings".
    public static Task<List<Warning>?> GetAsync(string country, double lat, double lon) => country switch
    {
        "AT" => WeatherApi.GetAsync(FormattableString.Invariant(
            $"https://warnungen.zamg.at/wsapp/api/getWarningsForCoords?lon={lon}&lat={lat}&lang={L.T("de", "en")}"), ParseGeoSphere),
        "DE" => WeatherApi.GetAsync(FormattableString.Invariant(
            $"https://api.brightsky.dev/alerts?lat={lat}&lon={lon}"), ParseDwd),
        _ => Task.FromResult<List<Warning>?>([]),
    };

    internal static List<Warning> ParseGeoSphere(JsonElement root) => root
        .GetProperty("properties").GetProperty("warnings").EnumerateArray()
        .Select(w =>
        {
            var p = w.GetProperty("properties");
            var raw = p.GetProperty("rawinfo");
            DateTime Time(string name) => DateTimeOffset.FromUnixTimeSeconds(
                long.Parse(raw.GetProperty(name).ToString(), CultureInfo.InvariantCulture)).LocalDateTime;
            // "Gelbe Glatteiswarnung von Di, 08.12.2026 11:00 bis ..."
            return new Warning(int.Parse(raw.GetProperty("wlevel").ToString(), CultureInfo.InvariantCulture),
                p.GetProperty("text").GetString()!.Split(L.T(" von ", " from "))[0],
                Optional(p, "meteotext"), Time("start"), Time("end"));
        })
        .ToList();

    internal static List<Warning> ParseDwd(JsonElement root) => root
        .GetProperty("alerts").EnumerateArray()
        .Where(a => Optional(a, "status") != "test")
        .Select(a =>
        {
            DateTime? Time(string name) => Optional(a, name) is { Length: > 0 } text
                ? DateTimeOffset.Parse(text, CultureInfo.InvariantCulture).LocalDateTime
                : null;
            var level = Optional(a, "severity") switch { "extreme" => 4, "severe" => 3, "moderate" => 2, _ => 1 };
            // The event comes in capitals, e.g. "SCHWERE STURMBÖEN".
            var title = De.TextInfo.ToTitleCase(Optional(a, L.T("event_de", "event_en")).ToLower(De));
            return new Warning(level, title, Optional(a, L.T("description_de", "description_en")),
                Time("onset") ?? DateTime.Now, Time("expires") ?? DateTime.MaxValue);
        })
        .ToList();

    private static string Optional(JsonElement e, string name) =>
        e.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : "";
}
