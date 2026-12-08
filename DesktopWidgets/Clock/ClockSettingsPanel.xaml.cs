using System.Globalization;
using System.Windows.Controls;
using System.Windows.Input;
using DesktopWidgets.Music;
using DesktopWidgets.Weather;

namespace DesktopWidgets.Clocks;

public partial class ClockSettingsPanel : UserControl
{
    private List<RadioStation> _radios = []; // what the sound box offers after the alarm sound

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
        AlarmVolumeSlider.Value = settings.AlarmVolume;
        ShowVolume();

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
        AlarmVolumeSlider.ValueChanged += (_, _) =>
        {
            ClockSettings.Current.AlarmVolume = (int)AlarmVolumeSlider.Value;
            ClockSettings.Current.Save();
            ShowVolume();
        };
        ToggleAlarmButton.Click += (_, _) =>
        {
            if (AlarmsBox.SelectedItem is not Alarm alarm) return;
            alarm.Enabled = !alarm.Enabled;
            Save();
        };
        AlarmSoundButton.Click += (_, _) =>
        {
            if (AlarmsBox.SelectedItem is not Alarm alarm)
            {
                AlarmStatus.Text = "Zuerst einen Wecker in der Liste anklicken.";
                return;
            }
            alarm.Radio = ChosenRadio();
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
        // Again on every visit: favourites are added on the music tab.
        Loaded += (_, _) => ShowSounds();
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
            Radio = ChosenRadio(),
        });
        Save();
    }

    // null for the normal alarm sound.
    private RadioStation? ChosenRadio() => AlarmSoundBox.SelectedIndex > 0 ? _radios[AlarmSoundBox.SelectedIndex - 1] : null;

    private void ShowSounds()
    {
        var chosen = AlarmSoundBox.SelectedItem as string;
        _radios = MusicSettings.Current.Favorites.ToList();
        var names = _radios.Select(r => "Radio: " + r.Name).Prepend("Normaler Weckton").ToList();
        AlarmSoundBox.ItemsSource = names;
        AlarmSoundBox.SelectedIndex = Math.Max(0, names.IndexOf(chosen ?? ""));
    }

    private void ShowVolume() => AlarmVolumeLabel.Text = $"Lautstärke Radiowecker: {ClockSettings.Current.AlarmVolume} %";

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
