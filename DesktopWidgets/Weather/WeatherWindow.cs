using System.Windows.Controls;
using System.Windows.Threading;

namespace DesktopWidgets.Weather;

public class WeatherWindow : WidgetWindow
{
    private readonly DispatcherTimer _timer = new();
    private Forecast? _forecast;
    private Air? _air;
    private List<Warning> _warnings = [];
    private string _status = L.T("Lade …", "Loading …");
    private string _source = SourceKey();
    private int _generation;
    private bool _closed;

    protected override double Corner => StationView.FrameCorner(StationSettings.Current.Look);

    public WeatherWindow() : base("position-weather", defaultTop: 160)
    {
        Title = "Weather";

        var settings = new MenuItem { Header = L.T("Einstellungen …", "Settings …") };
        settings.Click += (_, _) => SettingsWindow.Open();
        ContextMenu!.Items.Insert(0, settings);

        Render();
        StationSettings.Current.Changed += OnSettingsChanged;
        Appearance.Changed += Render;
        _timer.Tick += async (_, _) => await RefreshAsync();
        Loaded += async (_, _) => await RefreshAsync();
        Closed += (_, _) =>
        {
            _closed = true;
            _timer.Stop();
            StationSettings.Current.Changed -= OnSettingsChanged;
            Appearance.Changed -= Render;
        };
    }

    // What the data depends on. Everything else only changes the display.
    private static string SourceKey()
    {
        var s = StationSettings.Current;
        return $"{s.Country};{s.Latitude};{s.Longitude};{s.StationId}";
    }

    private async void OnSettingsChanged()
    {
        if (_source == SourceKey())
        {
            Render();
            return;
        }
        // New place or station: never show old numbers under the new name.
        _source = SourceKey();
        _forecast = null;
        _air = null;
        _warnings = [];
        _status = L.T("Lade …", "Loading …");
        Render();
        await RefreshAsync();
    }

    private void Render() => ShowScaled(
        StationView.Build(StationSettings.Current, _forecast, _air, _warnings, _status), StationSettings.Current.Size);

    private async Task RefreshAsync()
    {
        // Stopped while requests are running, so they never pile up.
        _timer.Stop();
        var generation = ++_generation;
        var settings = StationSettings.Current;
        var (lat, lon, id, name) = (settings.Latitude, settings.Longitude, settings.StationId, settings.StationName);

        var forecastTask = WeatherApi.GetForecastAsync(lat, lon);
        var airTask = WeatherApi.GetAirAsync(lat, lon);
        var observationTask = Stations.ObserveAsync(id);
        var warningTask = Warnings.GetAsync(settings.Country, lat, lon);
        var forecast = await forecastTask;
        var air = await airTask;
        var observation = await observationTask;
        var warnings = await warningTask;

        // Switched off, or another place was chosen while the requests were running.
        if (_closed || generation != _generation) return;

        var status = L.T($"Stand {DateTime.Now:HH:mm} · Open-Meteo.com", $"Updated {DateTime.Now:HH:mm} · Open-Meteo.com");
        if (id != "")
        {
            // A station that stopped reporting must not pass as current.
            if (observation is not null && DateTime.UtcNow - observation.TimeUtc < TimeSpan.FromMinutes(90))
            {
                if (forecast is not null) forecast = forecast with { Now = Merge(forecast.Now, observation) };
                var credit = id.Split(':')[0] switch
                {
                    "GS" => "GeoSphere Austria",
                    "DWD" => "DWD (Bright Sky)",
                    _ => "METAR (NOAA)",
                };
                status += L.T($"\nMessung: {name}, {observation.TimeUtc.ToLocalTime():HH:mm} · {credit}", $"\nMeasured: {name}, {observation.TimeUtc.ToLocalTime():HH:mm} · {credit}");
            }
            else
            {
                status += L.T($"\nStation {name} liefert nichts, zeige Modellwerte", $"\nStation {name} sends nothing, showing model values");
            }
        }

        // "Not loaded" must be visible, otherwise it looks like there is nothing to warn about.
        if (warnings is null && settings.ShowWarnings) status += L.T("\nWarnungen nicht geladen", "\nWarnings not loaded");

        // Keep the last values on failure and retry soon (e.g. no network yet after boot).
        _forecast = forecast ?? _forecast;
        _air = air ?? _air;
        _warnings = warnings ?? _warnings;
        _status = forecast is null ? L.T("Abruf fehlgeschlagen, neuer Versuch in 1 min", "Download failed, next try in 1 min") : status;
        Render();
        _timer.Interval = TimeSpan.FromMinutes(forecast is null ? 1 : 15);
        _timer.Start();
    }

    // Measured values replace the model; gaps in the measurement keep the model value.
    private static Current Merge(Current model, Observation o) => model with
    {
        Temp = o.Temp ?? model.Temp,
        Humidity = o.Humidity ?? model.Humidity,
        DewPoint = o.DewPoint ?? model.DewPoint,
        Pressure = o.Pressure ?? model.Pressure,
        Wind = o.Wind ?? model.Wind,
        WindDirection = o.WindDirection ?? model.WindDirection,
        Gusts = o.Gusts ?? model.Gusts,
    };
}
