using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text.Json;

namespace DesktopWidgets.Weather;

public record Place(string Name, string Region, string Country, string CountryCode, double Latitude, double Longitude, string TimeZone)
{
    public override string ToString() => string.Join(", ", new[] { Name, Region, Country }.Where(s => s != ""));
}

public record Station(string Id, string Name, string Country, double Latitude, double Longitude, double Distance = 0)
{
    public override string ToString() => Id == "" ? Name : $"{Name} ({Distance:0} km)";
}

// Measured values; any of them may be missing.
public record Observation(DateTime TimeUtc, double? Temp, double? Humidity, double? DewPoint,
    double? Pressure, double? Wind, double? WindDirection, double? Gusts);

// Place search: Open-Meteo. Stations: GeoSphere (Austria), DWD via Bright Sky (Germany),
// elsewhere METAR (airports).
public static class Stations
{
    private const string GeoSphere = "https://dataset.api.hub.geosphere.at/v1/station/current/tawes-v1-10min";
    private const string Metar = "https://aviationweather.gov/api/data/";
    private const string MetarCache = "https://aviationweather.gov/data/cache/";
    private const string BrightSky = "https://api.brightsky.dev/";

    public static Task<List<Place>?> SearchAsync(string name, string country) => WeatherApi.GetAsync(
        "https://geocoding-api.open-meteo.com/v1/search?count=30&language=" + L.T("de", "en") + "&name=" + Uri.EscapeDataString(name)
        + (country == "" ? "" : "&countryCode=" + country),
        root => !root.TryGetProperty("results", out var results)
            ? []
            : results.EnumerateArray().Select(r => new Place(
                Text(r, "name"), Text(r, "admin1"), Text(r, "country"), Text(r, "country_code"),
                r.GetProperty("latitude").GetDouble(), r.GetProperty("longitude").GetDouble(), Text(r, "timezone"))
            ).ToList());

    // All reporting stations of the country, with the distance to the given point.
    // Without a country: the 200 airports nearest to that point.
    public static async Task<List<Station>?> ListAsync(string country, double lat, double lon)
    {
        var stations = country switch
        {
            "AT" => await ListAustriaAsync(),
            "DE" => await ListGermanyAsync(),
            _ => await ListAirportsAsync(country),
        };
        var near = stations?
            .Select(s => s with { Distance = Distance(lat, lon, s.Latitude, s.Longitude) })
            .OrderBy(s => s.Distance);
        return country == "" ? near?.Take(200).ToList() : near?.ToList();
    }

    private static Task<List<Station>?> ListAustriaAsync() => WeatherApi.GetAsync(GeoSphere + "/metadata",
        root => root.GetProperty("stations").EnumerateArray()
            .Where(s => s.GetProperty("is_active").GetBoolean())
            .Select(s => new Station("GS:" + Text(s, "id"), Text(s, "name"), "AT",
                s.GetProperty("lat").GetDouble(), s.GetProperty("lon").GetDouble()))
            .ToList());

    // 500 km around the middle of Germany; only German stations have a DWD id.
    private static Task<List<Station>?> ListGermanyAsync() => WeatherApi.GetAsync(
        BrightSky + "sources?lat=51.16&lon=10.45&max_dist=500000",
        root => root.GetProperty("sources").EnumerateArray()
            .Where(s => Text(s, "dwd_station_id") != "" && Text(s, "observation_type") is "synop" or "current"
                        && DateTimeOffset.TryParse(Text(s, "last_record"), CultureInfo.InvariantCulture, out var last)
                        && DateTimeOffset.UtcNow - last < TimeSpan.FromHours(3))
            .DistinctBy(s => Text(s, "dwd_station_id"))
            .Select(s => new Station("DWD:" + Text(s, "dwd_station_id"), Text(s, "station_name"), "DE",
                s.GetProperty("lat").GetDouble(), s.GetProperty("lon").GetDouble()))
            .ToList());

    // The worldwide station list also contains dead stations, so keep only those with a current report.
    private static async Task<List<Station>?> ListAirportsAsync(string country)
    {
        try
        {
            var reports = await UnzipAsync(MetarCache + "metars.cache.csv.gz");
            // Lines look like: "raw report",ICAO,time,...
            var reporting = reports.Split('\n')
                .Where(line => line.StartsWith('"'))
                .Select(line => line[(line.IndexOf("\",", 1, StringComparison.Ordinal) + 2)..].Split(',')[0])
                .ToHashSet();

            using var json = JsonDocument.Parse(await UnzipAsync(MetarCache + "stations.cache.json.gz"));
            return json.RootElement.EnumerateArray()
                .Where(s => reporting.Contains(Text(s, "icaoId")) && (country == "" || Text(s, "country") == country))
                .Select(s => new Station("METAR:" + Text(s, "icaoId"), Text(s, "site"), Text(s, "country"),
                    s.GetProperty("lat").GetDouble(), s.GetProperty("lon").GetDouble()))
                .ToList();
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException
                                      or InvalidDataException or JsonException or InvalidOperationException
                                      or KeyNotFoundException)
        {
            return null;
        }
    }

    private static async Task<string> UnzipAsync(string url)
    {
        await using var zip = new GZipStream(await WeatherApi.Http.GetStreamAsync(url), CompressionMode.Decompress);
        using var reader = new StreamReader(zip);
        return await reader.ReadToEndAsync();
    }

    public static Task<Observation?> ObserveAsync(string id)
    {
        var (source, code) = id.Split(':') is [var s, var c] ? (s, Uri.EscapeDataString(c)) : ("", "");
        return source switch
        {
            "GS" => WeatherApi.GetAsync($"{GeoSphere}?parameters=TL,RF,TP,PRED,FF,DD,FFX&station_ids={code}", ParseGeoSphere),
            "METAR" => WeatherApi.GetAsync($"{Metar}metar?format=json&ids={code}", ParseMetar),
            "DWD" => WeatherApi.GetAsync($"{BrightSky}current_weather?dwd_station_id={code}", ParseDwd),
            _ => Task.FromResult<Observation?>(null),
        };
    }

    private static Observation ParseGeoSphere(JsonElement root)
    {
        var parameters = root.GetProperty("features")[0].GetProperty("properties").GetProperty("parameters");
        double? Value(string name) => WeatherApi.Number(parameters.GetProperty(name).GetProperty("data")[0]);

        var time = DateTimeOffset.Parse(root.GetProperty("timestamps")[0].GetString()!, CultureInfo.InvariantCulture);
        // Wind comes in m/s.
        return new Observation(time.UtcDateTime, Value("TL"), Value("RF"), Value("TP"), Value("PRED"),
            Value("FF") * 3.6, Value("DD"), Value("FFX") * 3.6);
    }

    private static Observation ParseMetar(JsonElement root)
    {
        var report = root[0];
        double? Value(string name) => report.TryGetProperty(name, out var e) ? WeatherApi.Number(e) : null;

        var temp = Value("temp");
        var dew = Value("dewp");
        // METAR has no humidity.
        var humidity = Humidity(temp, dew);

        var time = DateTimeOffset.FromUnixTimeSeconds(report.GetProperty("obsTime").GetInt64());
        // Wind comes in knots.
        return new Observation(time.UtcDateTime, temp, humidity, dew, Value("altim"),
            Value("wspd") * 1.852, Value("wdir"), Value("wgst") * 1.852);
    }

    // Bright Sky already delivers km/h and sea level pressure.
    private static Observation ParseDwd(JsonElement root)
    {
        var weather = root.GetProperty("weather");
        double? Value(string name) => weather.TryGetProperty(name, out var e) ? WeatherApi.Number(e) : null;

        var time = DateTimeOffset.Parse(weather.GetProperty("timestamp").GetString()!, CultureInfo.InvariantCulture);
        var temp = Value("temperature");
        var dew = Value("dew_point");
        return new Observation(time.UtcDateTime, temp, Value("relative_humidity") ?? Humidity(temp, dew), dew,
            Value("pressure_msl"), Value("wind_speed_10"), Value("wind_direction_10"), Value("wind_gust_speed_10"));
    }

    // Magnus formula.
    private static double? Humidity(double? temp, double? dew)
    {
        static double Saturation(double t) => Math.Exp(17.625 * t / (243.04 + t));
        return temp is { } t && dew is { } d ? 100 * Saturation(d) / Saturation(t) : null;
    }

    private static string Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : "";

    // Haversine, in km.
    private static double Distance(double lat1, double lon1, double lat2, double lon2)
    {
        static double Rad(double degrees) => degrees * Math.PI / 180;
        var a = Math.Pow(Math.Sin(Rad(lat2 - lat1) / 2), 2)
                + Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Pow(Math.Sin(Rad(lon2 - lon1) / 2), 2);
        return 12742 * Math.Asin(Math.Sqrt(a));
    }
}
