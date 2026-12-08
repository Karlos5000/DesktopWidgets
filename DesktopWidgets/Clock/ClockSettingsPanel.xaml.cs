using System.Globalization;
using System.Windows.Controls;
using System.Windows.Input;
using DesktopWidgets.Weather;

namespace DesktopWidgets.Clocks;

public partial class ClockSettingsPanel : UserControl
{
    public ClockSettingsPanel()
    {
        InitializeComponent();
        var settings = ClockSettings.Current;

        // Index order matches the enums.
        LayoutBox.ItemsSource = new[] { "Horizontal", "Vertikal" };
        LookBox.ItemsSource = new[] { "Moderne Karten", "LCD-Station" };
        CountdownBox.ItemsSource = new[] { "Aus", "Weihnachten", "Silvester", "Beide" };
        CountryBox.ItemsSource = SettingsWindow.Countries().Where(c => c.Key != "").ToList();

        LayoutBox.SelectedIndex = (int)settings.Layout;
        LookBox.SelectedIndex = (int)settings.Look;
        CountdownBox.SelectedIndex = (int)settings.Countdown;
        CountryBox.SelectedValue = settings.CountdownCountry;
        SecondsBox.IsChecked = settings.ShowSeconds;
        CalendarBox.IsChecked = settings.ShowCalendar;
        StopwatchBox.IsChecked = settings.ShowStopwatch;
        TimerBox.IsChecked = settings.ShowTimer;
        AlarmsShownBox.IsChecked = settings.ShowAlarms;
        ShowLists();

        // Attached after the initial values, so opening the window saves nothing.
        LayoutBox.SelectionChanged += (_, _) => Apply();
        LookBox.SelectionChanged += (_, _) => Apply();
        CountdownBox.SelectionChanged += (_, _) => Apply();
        CountryBox.SelectionChanged += (_, _) => Apply();
        foreach (var box in new[] { SecondsBox, CalendarBox, StopwatchBox, TimerBox, AlarmsShownBox })
            box.Click += (_, _) => Apply();

        SearchButton.Click += async (_, _) => await SearchAsync();
        SearchBox.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter) await SearchAsync();
        };
        ResultsBox.SelectionChanged += (_, _) => AddZone();
        RemoveZoneButton.Click += (_, _) =>
        {
            if (ZonesBox.SelectedItem is not Zone zone) return;
            ClockSettings.Current.Zones.Remove(zone);
            Save();
        };

        AddAlarmButton.Click += (_, _) => AddAlarm();
        ToggleAlarmButton.Click += (_, _) =>
        {
            if (AlarmsBox.SelectedItem is not Alarm alarm) return;
            alarm.Enabled = !alarm.Enabled;
            Save();
        };
        RemoveAlarmButton.Click += (_, _) =>
        {
            if (AlarmsBox.SelectedItem is not Alarm alarm) return;
            ClockSettings.Current.Alarms.Remove(alarm);
            Save();
        };
        // A one-time alarm switches itself off after ringing.
        Loaded += (_, _) => ClockSettings.Current.Changed += ShowLists;
        Unloaded += (_, _) => ClockSettings.Current.Changed -= ShowLists;
    }

    private async Task SearchAsync()
    {
        var name = SearchBox.Text.Trim();
        if (name.Length < 2) return;

        SearchStatus.Text = "Suche …";
        var results = await Stations.SearchAsync(name, "");
        ResultsBox.ItemsSource = results?.Where(p => p.TimeZone != "").ToList();
        SearchStatus.Text = results is null ? "Suche fehlgeschlagen"
            : results.Count == 0 ? "Nichts gefunden"
            : "Anklicken zum Hinzufügen";
    }

    private void AddZone()
    {
        if (ResultsBox.SelectedItem is not Place place) return;

        var zone = new Zone(place.Name, place.CountryCode, place.TimeZone);
        if (!ClockSettings.Current.Zones.Contains(zone)) ClockSettings.Current.Zones.Add(zone);
        SearchStatus.Text = $"{place.Name} hinzugefügt";
        Save();
    }

    private void AddAlarm()
    {
        if (!TimeOnly.TryParse(AlarmTimeBox.Text.Trim(), CultureInfo.GetCultureInfo("de-AT"), out var time))
        {
            AlarmStatus.Text = "Uhrzeit bitte so eingeben: 07:30";
            return;
        }
        ClockSettings.Current.Alarms.Add(new Alarm
        {
            Time = time.ToString("HH:mm", CultureInfo.InvariantCulture),
            Daily = DailyBox.IsChecked == true,
        });
        Save();
    }

    private void Apply()
    {
        var settings = ClockSettings.Current;
        settings.Layout = (Layout)LayoutBox.SelectedIndex;
        settings.Look = (Look)LookBox.SelectedIndex;
        settings.Countdown = (Countdown)CountdownBox.SelectedIndex;
        settings.CountdownCountry = (string?)CountryBox.SelectedValue ?? settings.CountdownCountry;
        settings.ShowSeconds = SecondsBox.IsChecked == true;
        settings.ShowCalendar = CalendarBox.IsChecked == true;
        settings.ShowStopwatch = StopwatchBox.IsChecked == true;
        settings.ShowTimer = TimerBox.IsChecked == true;
        settings.ShowAlarms = AlarmsShownBox.IsChecked == true;
        settings.Save();
    }

    private void Save()
    {
        ClockSettings.Current.Save();
        ShowLists();
    }

    private void ShowLists()
    {
        ZonesBox.ItemsSource = ClockSettings.Current.Zones.ToList();
        AlarmsBox.ItemsSource = ClockSettings.Current.Alarms.ToList();
    }
}
