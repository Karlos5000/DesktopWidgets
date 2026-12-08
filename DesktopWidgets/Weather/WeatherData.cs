using System.Globalization;
using System.Net.Http;
using System.Text.Json;

namespace DesktopWidgets.Weather;

public record Current(double? Temp, double? Feels, int Code, bool IsDay, double? Humidity, double? DewPoint,
    double? Pressure, double? PressureChange3h, double? Wind, double? WindDirection, double? Gusts, double? Uv);

public record Hour(DateTime Time, double? Temp, double? Rain, int Code, bool IsDay);

public record Day(DateTime Date, int Code, double? Max, double? Min, double? Rain,
    DateTime? Sunrise, DateTime? Sunset, double? UvMax);

public record Forecast(Current Now, IReadOnlyList<Hour> Hours, IReadOnlyList<Day> Days);

public record Air(double? Aqi, double? Pm10, double? Pm25, IReadOnlyList<(string Name, double? Value)> Pollen);

// Data: open-meteo.com, free for non-commercial use, no API key.
public static class WeatherApi
{
    private const string ForecastUrl =
        "https://api.open-meteo.com/v1/forecast?timezone=auto" +
        "&current=temperature_2m,apparent_temperature,weather_code,is_day,relative_humidity_2m,dew_point_2m," +
        "pressure_msl,wind_speed_10m,wind_direction_10m,wind_gusts_10m,uv_index" +
        "&hourly=temperature_2m,precipitation_probability,weather_code,is_day,pressure_msl" +
        "&past_hours=3&forecast_hours=25" +
        "&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_probability_max," +
        "sunrise,sunset,uv_index_max&forecast_days=14";

    private const string AirUrl =
        "https://air-quality-api.open-meteo.com/v1/air-quality?timezone=auto" +
        "&current=european_aqi,pm10,pm2_5,alder_pollen,birch_pollen,grass_pollen,mugwort_pollen,ragweed_pollen";

    internal static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(15),
        DefaultRequestHeaders = { { "User-Agent", "DesktopWidgets/1.0" } },
    };

    // Null on any failure, so one broken endpoint never takes down the other.
    public static Task<Forecast?> GetForecastAsync(double lat, double lon) =>
        GetAsync(ForecastUrl + At(lat, lon), ParseForecast);

    public static Task<Air?> GetAirAsync(double lat, double lon) => GetAsync(AirUrl + At(lat, lon), ParseAir);

    private static string At(double lat, double lon) =>
        FormattableString.Invariant($"&latitude={lat}&longitude={lon}");

    internal static async Task<T?> GetAsync<T>(string url, Func<JsonElement, T> parse) where T : class
    {
        try
        {
            using var json = JsonDocument.Parse(await Http.GetStringAsync(url));
            return parse(json.RootElement);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException
                                      or KeyNotFoundException or InvalidOperationException or FormatException
                                      or IndexOutOfRangeException)
        {
            return null;
        }
    }

    private static Forecast ParseForecast(JsonElement root)
    {
        var current = root.GetProperty("current");
        var hourly = root.GetProperty("hourly");
        var daily = root.GetProperty("daily");

        var hours = Enumerable.Range(0, hourly.GetProperty("time").GetArrayLength()).Select(i => new Hour(
            Time(hourly.GetProperty("time")[i])!.Value,
            Number(hourly.GetProperty("temperature_2m")[i]),
            Number(hourly.GetProperty("precipitation_probability")[i]),
            (int)(Number(hourly.GetProperty("weather_code")[i]) ?? -1),
            Number(hourly.GetProperty("is_day")[i]) == 1)).ToList();

        // The list starts in the past: find the running hour.
        var now = Time(current.GetProperty("time"))!.Value;
        var index = hours.FindIndex(h => h.Time == now.Date.AddHours(now.Hour));
        if (index < 0) index = 0;

        var pressure = hourly.GetProperty("pressure_msl");
        double? change = index >= 3 ? Number(pressure[index]) - Number(pressure[index - 3]) : null;

        double? Value(string name) => Number(current.GetProperty(name));

        var days = Enumerable.Range(0, daily.GetProperty("time").GetArrayLength()).Select(i =>
        {
            JsonElement At(string name) => daily.GetProperty(name)[i];
            return new Day(Time(At("time"))!.Value, (int)(Number(At("weather_code")) ?? -1),
                Number(At("temperature_2m_max")), Number(At("temperature_2m_min")),
                Number(At("precipitation_probability_max")),
                Time(At("sunrise")), Time(At("sunset")), Number(At("uv_index_max")));
        }).ToList();

        return new Forecast(
            new Current(Value("temperature_2m"), Value("apparent_temperature"),
                (int)(Value("weather_code") ?? -1), Value("is_day") == 1,
                Value("relative_humidity_2m"), Value("dew_point_2m"), Value("pressure_msl"), change,
                Value("wind_speed_10m"), Value("wind_direction_10m"), Value("wind_gusts_10m"), Value("uv_index")),
            hours.Skip(index).ToList(),
            days);
    }

    private static Air ParseAir(JsonElement root)
    {
        var current = root.GetProperty("current");
        double? Value(string name) => Number(current.GetProperty(name));
        return new Air(Value("european_aqi"), Value("pm10"), Value("pm2_5"),
        [
            (L.T("Erle", "Alder"), Value("alder_pollen")),
            (L.T("Birke", "Birch"), Value("birch_pollen")),
            (L.T("Gräser", "Grass"), Value("grass_pollen")),
            (L.T("Beifuß", "Mugwort"), Value("mugwort_pollen")),
            ("Ragweed", Value("ragweed_pollen")),
        ]);
    }

    internal static double? Number(JsonElement e) => e.ValueKind == JsonValueKind.Number ? e.GetDouble() : null;

    private static DateTime? Time(JsonElement e) => e.ValueKind == JsonValueKind.String
        ? DateTime.Parse(e.GetString()!, CultureInfo.InvariantCulture)
        : null;
}
