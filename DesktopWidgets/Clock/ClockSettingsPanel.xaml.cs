using System.Globalization;
using System.Windows;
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
        LayoutBox.ItemsSource = new[] { "Horizontal", L.T("Vertikal", "Vertical") };
        LookBox.ItemsSource = new[] { L.T("Moderne Karten", "Modern cards"), L.T("LCD-Station", "LCD station"), L.T("Glas", "Glass") };
        CountdownBox.ItemsSource = new[] { L.T("Aus", "Off"), L.T("Weihnachten", "Christmas"), L.T("Silvester", "New Year"), L.T("Beide", "Both") };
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
        foreach (var day in Alarm.Week)
            DaysPanel.Children.Add(new CheckBox { Content = Alarm.DayName(day), Tag = day, IsChecked = true, Margin = new Thickness(0, 0, 10, 2) });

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
                AlarmStatus.Text = L.T("Zuerst einen Wecker in der Liste anklicken.", "Click an alarm in the list first.");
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

        SearchStatus.Text = L.T("Suche …", "Searching …");
        var results = await Stations.SearchAsync(name, "");
        ResultsBox.ItemsSource = results?.Where(p => p.TimeZone != "").ToList();
        SearchStatus.Text = results is null ? L.T("Suche fehlgeschlagen", "Search failed")
            : results.Count == 0 ? L.T("Nichts gefunden", "Nothing found")
            : L.T("Anklicken zum Hinzufügen", "Click to add");
    }

    private void AddZone()
    {
        if (ResultsBox.SelectedItem is not Place place) return;

        var zone = new Zone(place.Name, place.CountryCode, place.TimeZone);
        if (!ClockSettings.Current.Zones.Contains(zone)) ClockSettings.Current.Zones.Add(zone);
        SearchStatus.Text = L.T($"{place.Name} hinzugefügt", $"{place.Name} added");
        Save();
    }

    private void AddAlarm()
    {
        if (!TimeOnly.TryParse(AlarmTimeBox.Text.Trim(), L.Culture, out var time))
        {
            AlarmStatus.Text = L.T("Uhrzeit bitte so eingeben: 07:30", "Please enter the time like 07:30");
            return;
        }
        var days = DaysPanel.Children.OfType<CheckBox>().Where(b => b.IsChecked == true).Select(b => (DayOfWeek)b.Tag).ToList();
        ClockSettings.Current.Alarms.Add(new Alarm
        {
            Time = time.ToString("HH:mm", CultureInfo.InvariantCulture),
            Daily = days.Count > 0,
            Days = days.Count < 7 ? days : [],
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
        var names = _radios.Select(r => L.T("Radio: ", "Radio: ") + r.Name).Prepend(L.T("Normaler Weckton", "Normal alarm sound")).ToList();
        AlarmSoundBox.ItemsSource = names;
        AlarmSoundBox.SelectedIndex = Math.Max(0, names.IndexOf(chosen ?? ""));
    }

    private void ShowVolume() => AlarmVolumeLabel.Text = L.T($"Lautstärke Radiowecker: {ClockSettings.Current.AlarmVolume} %", $"Radio alarm volume: {ClockSettings.Current.AlarmVolume} %");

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
