using System.Globalization;
using System.Windows;
using System.Windows.Input;
using DesktopWidgets.Agenda;
using DesktopWidgets.Clocks;

namespace DesktopWidgets.Weather;

public partial class SettingsWindow : Window
{
    private static SettingsWindow? _open;
    private bool _loadingStations;
    private int _stationRequest;

    public const int WeatherTab = 0, ClockTab = 1, CalendarTab = 2, TodoTab = 3, NoteTab = 4, MusicTab = 5, LauncherTab = 6, MonitorTab = 7;

    public static void Open(int tab = WeatherTab)
    {
        if (_open is null)
        {
            _open = new SettingsWindow();
            _open.Closed += (_, _) => _open = null;
            _open.Show();
        }
        _open.Tabs.SelectedIndex = tab;
        _open.Activate();
    }

    private SettingsWindow()
    {
        // Windows light or dark mode and accent colour.
#pragma warning disable WPF0001
        ThemeMode = ThemeMode.System;
#pragma warning restore WPF0001
        InitializeComponent();
        var settings = StationSettings.Current;

        // Index order matches the enums.
        LayoutBox.ItemsSource = new[] { "Horizontal", "Vertikal" };
        LookBox.ItemsSource = new[] { "Moderne Karten", "LCD-Station" };
        IconsBox.ItemsSource = new[] { "Farbig", "Linien (einfarbig)" };

        DaysSlider.Maximum = StationSettings.MaxDays;
        DaysSlider.Value = settings.Days;
        DaysLabel.Text = $"Vorschau-Tage: {settings.Days}";
        LayoutBox.SelectedIndex = (int)settings.Layout;
        LookBox.SelectedIndex = (int)settings.Look;
        IconsBox.SelectedIndex = (int)settings.Icons;
        WarningBox.IsChecked = settings.ShowWarnings;
        StationBox.IsChecked = settings.ShowStation;
        SunBox.IsChecked = settings.ShowSun;
        MoonBox.IsChecked = settings.ShowMoon;
        HourlyBox.IsChecked = settings.ShowHourly;
        AirBox.IsChecked = settings.ShowAir;

        // Attached after the initial values, so opening the window saves nothing.
        DaysSlider.ValueChanged += (_, _) => Apply();
        LayoutBox.SelectionChanged += (_, _) => Apply();
        LookBox.SelectionChanged += (_, _) => Apply();
        IconsBox.SelectionChanged += (_, _) => Apply();
        foreach (var box in new[] { WarningBox, StationBox, SunBox, MoonBox, HourlyBox, AirBox })
            box.Click += (_, _) => Apply();

        BlurSlider.Value = Appearance.Blur;
        TintSlider.Value = Appearance.Tint;
        ShowAppearance();
        BlurSlider.ValueChanged += (_, _) => SetAppearance();
        TintSlider.ValueChanged += (_, _) => SetAppearance();

        ClockSizeSlider.Value = ClockSettings.Current.Size;
        WeatherSizeSlider.Value = settings.Size;
        CalendarSizeSlider.Value = CalendarSettings.Current.Size;
        TodoSizeSlider.Value = Todos.TodoSettings.Current.Size;
        NoteSizeSlider.Value = Notes.NoteSettings.Current.Size;
        MusicSizeSlider.Value = Music.MusicSettings.Current.Size;
        LauncherSizeSlider.Value = Launcher.LauncherSettings.Current.Size;
        MonitorSizeSlider.Value = Monitoring.MonitorSettings.Current.Size;
        MonitorSizeSlider.ValueChanged += (_, _) =>
        {
            Monitoring.MonitorSettings.Current.Size = (int)MonitorSizeSlider.Value;
            Monitoring.MonitorSettings.Current.Save();
            ShowSizes();
        };
        LauncherSizeSlider.ValueChanged += (_, _) =>
        {
            Launcher.LauncherSettings.Current.Size = (int)LauncherSizeSlider.Value;
            Launcher.LauncherSettings.Current.Save();
            ShowSizes();
        };
        MusicSizeSlider.ValueChanged += (_, _) =>
        {
            Music.MusicSettings.Current.Size = (int)MusicSizeSlider.Value;
            Music.MusicSettings.Current.Save();
            ShowSizes();
        };
        ShowSizes();
        NoteSizeSlider.ValueChanged += (_, _) =>
        {
            Notes.NoteSettings.Current.Size = (int)NoteSizeSlider.Value;
            Notes.NoteSettings.Current.Save();
            ShowSizes();
        };
        TodoSizeSlider.ValueChanged += (_, _) =>
        {
            Todos.TodoSettings.Current.Size = (int)TodoSizeSlider.Value;
            Todos.TodoSettings.Current.Save();
            ShowSizes();
        };
        CalendarSizeSlider.ValueChanged += (_, _) =>
        {
            CalendarSettings.Current.Size = (int)CalendarSizeSlider.Value;
            CalendarSettings.Current.Save();
            ShowSizes();
        };
        ClockSizeSlider.ValueChanged += (_, _) =>
        {
            ClockSettings.Current.Size = (int)ClockSizeSlider.Value;
            ClockSettings.Current.Save();
            ShowSizes();
        };
        WeatherSizeSlider.ValueChanged += (_, _) =>
        {
            StationSettings.Current.Size = (int)WeatherSizeSlider.Value;
            StationSettings.Current.Save();
            ShowSizes();
        };

        AutostartBox.IsChecked = Autostart.Enabled;
        AutostartBox.Click += (_, _) => Autostart.Enabled = AutostartBox.IsChecked == true;
        UpdateButton.Click += async (_, _) => await Updates.CheckAsync();
        VersionLabel.Text = $"Version: {Updates.Version}";
        // The tray menu can change autostart while this window is open.
        Activated += (_, _) => AutostartBox.IsChecked = Autostart.Enabled;

        CountryBox.ItemsSource = Countries();
        CountryBox.SelectedValue = settings.Country;
        // The station list always follows the chosen country.
        CountryBox.SelectionChanged += async (_, _) => await LoadStationsAsync();
        // Search only on request, not on every key stroke.
        SearchButton.Click += async (_, _) => await SearchAsync();
        SearchBox.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter) await SearchAsync();
        };
        ResultsBox.SelectionChanged += async (_, _) => await SelectPlaceAsync();
        SourceBox.SelectionChanged += (_, _) => SelectStation();

        ShowPlace();
        Loaded += async (_, _) => await LoadStationsAsync();
    }

    private void ShowSizes()
    {
        ClockSizeLabel.Text = $"Uhr: {ClockSettings.Current.Size} %";
        WeatherSizeLabel.Text = $"Wetter: {StationSettings.Current.Size} %";
        CalendarSizeLabel.Text = $"Kalender: {CalendarSettings.Current.Size} %";
        TodoSizeLabel.Text = $"Aufgaben: {Todos.TodoSettings.Current.Size} %";
        NoteSizeLabel.Text = $"Notizen: {Notes.NoteSettings.Current.Size} %";
        MusicSizeLabel.Text = $"Musik: {Music.MusicSettings.Current.Size} %";
        LauncherSizeLabel.Text = $"Schnellstarter: {Launcher.LauncherSettings.Current.Size} %";
        MonitorSizeLabel.Text = $"System-Monitor: {Monitoring.MonitorSettings.Current.Size} %";
    }

    private void SetAppearance()
    {
        Appearance.Set((int)BlurSlider.Value, (int)TintSlider.Value);
        ShowAppearance();
    }

    private void ShowAppearance()
    {
        BlurLabel.Text = Appearance.Blur == 0 ? "Blur: aus (klar)" : $"Blur: {Appearance.Blur} %";
        TintLabel.Text = $"Abdunkelung: {Appearance.Tint} %";
    }

    internal static List<KeyValuePair<string, string>> Countries()
    {
        var countries = CultureInfo.GetCultures(CultureTypes.SpecificCultures)
            .Select(culture => new RegionInfo(culture.Name))
            .Where(region => region.TwoLetterISORegionName.Length == 2 && char.IsLetter(region.TwoLetterISORegionName[0]))
            .DistinctBy(region => region.TwoLetterISORegionName)
            .Select(region => KeyValuePair.Create(region.TwoLetterISORegionName, region.DisplayName))
            .OrderBy(pair => pair.Value)
            .ToList();
        countries.Insert(0, KeyValuePair.Create("", "Alle Länder"));
        return countries;
    }

    private void ShowPlace() => PlaceLabel.Text = $"Aktueller Ort: {StationSettings.Current.Place}";

    private async Task SearchAsync()
    {
        var name = SearchBox.Text.Trim();
        if (name.Length < 2) return;

        SearchStatus.Text = "Suche …";
        var results = await Stations.SearchAsync(name, (string?)CountryBox.SelectedValue ?? "");
        ResultsBox.ItemsSource = results;
        SearchStatus.Text = results is null ? "Suche fehlgeschlagen"
            : results.Count == 0 ? "Nichts gefunden"
            : "Ort anklicken";
    }

    private async Task SelectPlaceAsync()
    {
        if (ResultsBox.SelectedItem is not Place place) return;

        var settings = StationSettings.Current;
        settings.Place = place.Name;
        settings.Country = place.CountryCode;
        settings.Latitude = place.Latitude;
        settings.Longitude = place.Longitude;
        // The old station belongs to the old place.
        settings.StationId = "";
        settings.StationName = "";
        settings.Save();

        ShowPlace();
        // Changing the country reloads the list by itself.
        if (BrowsedCountry != place.CountryCode) CountryBox.SelectedValue = place.CountryCode;
        else await LoadStationsAsync();
    }

    private string BrowsedCountry => (string?)CountryBox.SelectedValue ?? "";

    private async Task LoadStationsAsync()
    {
        var settings = StationSettings.Current;
        var request = ++_stationRequest;
        SourceStatus.Text = "Stationen werden geladen …";

        var country = BrowsedCountry;
        var stations = await Stations.ListAsync(country, settings.Latitude, settings.Longitude);
        if (request != _stationRequest) return; // another country or place was chosen meanwhile

        // Distances only help in the own country; abroad the list is alphabetical.
        var abroad = country != "" && country != settings.Country;
        if (abroad) stations = stations?.OrderBy(s => s.Name).ToList();

        var items = new List<Station> { new("", "Keine (nur Wettermodell)", "", 0, 0) };
        items.AddRange(stations ?? []);

        _loadingStations = true;
        SourceBox.ItemsSource = items;
        SourceBox.SelectedItem = items.FirstOrDefault(s => s.Id == settings.StationId);
        _loadingStations = false;

        var kind = country switch
        {
            "AT" => "Stationen von GeoSphere Austria",
            "DE" => "Stationen des Deutschen Wetterdienstes",
            "" => "nächstgelegene Flughafen-Stationen",
            _ => "Flughafen-Stationen (METAR)",
        };
        SourceStatus.Text = stations is null ? "Stationsliste nicht erreichbar" : $"{stations.Count} {kind}";
    }

    private void SelectStation()
    {
        if (_loadingStations || SourceBox.SelectedItem is not Station station) return;

        var settings = StationSettings.Current;
        settings.StationId = station.Id;
        settings.StationName = station.Id == "" ? "" : station.ToString();
        // A station far from the current place moves the place there, so the forecast fits.
        if (station.Id != "" && (station.Country != settings.Country || station.Distance > 50))
        {
            settings.Place = station.Name;
            settings.Country = station.Country;
            settings.Latitude = station.Latitude;
            settings.Longitude = station.Longitude;
            settings.StationName = station.Name;
            ShowPlace();
        }
        settings.Save();
    }

    private void Apply()
    {
        var settings = StationSettings.Current;
        settings.Days = (int)DaysSlider.Value;
        settings.Layout = (Layout)LayoutBox.SelectedIndex;
        settings.Look = (Look)LookBox.SelectedIndex;
        settings.Icons = (IconStyle)IconsBox.SelectedIndex;
        settings.ShowWarnings = WarningBox.IsChecked == true;
        settings.ShowStation = StationBox.IsChecked == true;
        settings.ShowSun = SunBox.IsChecked == true;
        settings.ShowMoon = MoonBox.IsChecked == true;
        settings.ShowHourly = HourlyBox.IsChecked == true;
        settings.ShowAir = AirBox.IsChecked == true;
        DaysLabel.Text = $"Vorschau-Tage: {settings.Days}";
        settings.Save();
    }
}
