using System.Globalization;
using System.Windows.Controls;
using DesktopWidgets.Weather;

namespace DesktopWidgets.Agenda;

public partial class CalendarSettingsPanel : UserControl
{
    private static readonly int[] Days = [3, 7, 14, 30, 90];
    private static readonly int[] Reminders = [0, 5, 10, 15, 30, 60, 1440];

    public CalendarSettingsPanel()
    {
        InitializeComponent();
        var settings = CalendarSettings.Current;

        // Index order matches the enums.
        LayoutBox.ItemsSource = new[] { "Horizontal", L.T("Vertikal", "Vertical") };
        LookBox.ItemsSource = new[] { L.T("Moderne Karten", "Modern cards"), L.T("LCD-Station", "LCD station"), L.T("Glas", "Glass") };
        DaysBox.ItemsSource = Days.Select(d => L.T($"{d} Tage", $"{d} days")).ToList();
        ReminderBox.ItemsSource = Reminders.Select(m => m switch
        {
            0 => L.T("Aus", "Off"),
            60 => L.T("1 Stunde", "1 hour"),
            1440 => L.T("1 Tag", "1 day"),
            _ => L.T($"{m} Minuten", $"{m} minutes"),
        }).ToList();
        LayoutBox.SelectedIndex = (int)settings.Layout;
        LookBox.SelectedIndex = (int)settings.Look;
        MonthBox.IsChecked = settings.ShowMonth;
        AppointmentsBox.IsChecked = settings.ShowAppointments;
        BirthdaysShownBox.IsChecked = settings.ShowBirthdays;
        DaysBox.SelectedIndex = Math.Max(0, Array.IndexOf(Days, settings.Days));
        ReminderBox.SelectedIndex = Math.Max(0, Array.IndexOf(Reminders, settings.ReminderMinutes));
        HeightSlider.Value = settings.Height;
        HeightLabel.Text = L.T($"Höhe (vertikal): {settings.Height}", $"Height (vertical): {settings.Height}");
        ShowLists();

        // Attached after the initial values, so opening the window saves nothing.
        LayoutBox.SelectionChanged += (_, _) => Apply();
        LookBox.SelectionChanged += (_, _) => Apply();
        foreach (var box in new[] { MonthBox, AppointmentsBox, BirthdaysShownBox })
            box.Click += (_, _) => Apply();
        DaysBox.SelectionChanged += (_, _) => Apply();
        ReminderBox.SelectionChanged += (_, _) => Apply();

        HeightSlider.ValueChanged += (_, _) =>
        {
            CalendarSettings.Current.Height = (int)HeightSlider.Value;
            HeightLabel.Text = L.T($"Höhe (vertikal): {CalendarSettings.Current.Height}", $"Height (vertical): {CalendarSettings.Current.Height}");
            CalendarSettings.Current.Save();
        };

        AddBirthdayButton.Click += (_, _) => AddBirthday();
        RemoveBirthdayButton.Click += (_, _) =>
        {
            if (BirthdaysBox.SelectedItem is not Birthday birthday) return;
            CalendarSettings.Current.Birthdays.Remove(birthday);
            Save();
        };
    }

    private void AddBirthday()
    {
        var name = BirthdayNameBox.Text.Trim();
        var text = BirthdayDateBox.Text.Trim().TrimEnd('.');
        var withYear = text.Count(c => c == '.') == 2;
        // Without a year, a leap year is assumed so that 29.02. is accepted.
        if (name == "" || !DateTime.TryParseExact(withYear ? text : text + ".2000", "d.M.yyyy",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            BirthdayStatus.Text = L.T("Bitte Name und Datum wie 12.03. eingeben.", "Please enter a name and a date like 12.03. (day.month)");
            return;
        }
        CalendarSettings.Current.Birthdays.Add(new Birthday
        {
            Name = name,
            Day = date.Day,
            Month = date.Month,
            Year = withYear ? date.Year : 0,
        });
        BirthdayNameBox.Clear();
        BirthdayDateBox.Clear();
        BirthdayStatus.Text = "";
        Save();
    }

    private void Apply()
    {
        var settings = CalendarSettings.Current;
        settings.Layout = (Layout)LayoutBox.SelectedIndex;
        settings.Look = (Look)LookBox.SelectedIndex;
        settings.ShowMonth = MonthBox.IsChecked == true;
        settings.ShowAppointments = AppointmentsBox.IsChecked == true;
        settings.ShowBirthdays = BirthdaysShownBox.IsChecked == true;
        settings.Days = Days[DaysBox.SelectedIndex];
        settings.ReminderMinutes = Reminders[ReminderBox.SelectedIndex];
        settings.Save();
    }

    private void Save()
    {
        CalendarSettings.Current.Save();
        ShowLists();
    }

    private void ShowLists()
    {
        BirthdaysBox.ItemsSource = CalendarSettings.Current.Birthdays.OrderBy(b => (b.Month, b.Day)).ToList();
    }
}
