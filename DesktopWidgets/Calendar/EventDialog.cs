using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace DesktopWidgets.Agenda;

// Enter one appointment and choose where it is stored.
public sealed class EventDialog : Window
{
    private static readonly CultureInfo De = L.Culture;

    private readonly TextBox _title = new();
    private readonly TextBox _date = new();
    private readonly CheckBox _allDay = new() { Content = L.T("ganztägig", "all day"), Margin = new Thickness(0, 8, 0, 0) };
    private readonly TextBox _from = new() { Width = 80, Text = "09:00" };
    private readonly TextBox _to = new() { Width = 80, Text = "10:00" };
    private readonly TextBox _location = new();
    private readonly ComboBox _target = new();
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
    private readonly Button _save = new() { Content = L.T("Speichern", "Save"), Padding = new Thickness(16, 4, 16, 4), IsDefault = true };

    private EventDialog(DateTime day)
    {
#pragma warning disable WPF0001
        ThemeMode = ThemeMode.System;
#pragma warning restore WPF0001
        Title = L.T("Neuer Termin", "New event");
        Width = 360;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        _date.Text = day.ToString("dd.MM.yyyy", De);
        // Only signed-in accounts can be chosen; "this PC" always works.
        var targets = new List<KeyValuePair<string, string>> { new("local", L.T("Nur auf diesem PC", "Only on this PC")) };
        if (Accounts.IsConnected(Service.Google)) targets.Add(new("google", L.T("Google Kalender", "Google Calendar")));
        if (Accounts.IsConnected(Service.Outlook)) targets.Add(new("outlook", L.T("Outlook Kalender", "Outlook Calendar")));
        _target.ItemsSource = targets;
        _target.DisplayMemberPath = "Value";
        _target.SelectedValuePath = "Key";
        _target.SelectedValue = CalendarSettings.Current.LastTarget;
        if (_target.SelectedIndex < 0) _target.SelectedIndex = 0;

        var times = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        times.Children.Add(_from);
        times.Children.Add(new TextBlock { Text = L.T("bis", "to"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 10, 0) });
        times.Children.Add(_to);
        _allDay.Click += (_, _) => times.IsEnabled = _allDay.IsChecked != true;

        var cancel = new Button { Content = L.T("Abbrechen", "Cancel"), Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(8, 0, 0, 0), IsCancel = true };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0), HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(_save);
        buttons.Children.Add(cancel);

        var panel = new StackPanel { Margin = new Thickness(18) };
        void Add(string label, Control control)
        {
            panel.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 8, 0, 4) });
            AutomationProperties.SetName(control, label);
            panel.Children.Add(control);
        }
        Add(L.T("Titel", "Title"), _title);
        Add(L.T("Datum", "Date"), _date);
        panel.Children.Add(_allDay);
        AutomationProperties.SetName(_from, L.T("Von", "From"));
        AutomationProperties.SetName(_to, L.T("Bis", "To"));
        panel.Children.Add(times);
        Add(L.T("Ort (freiwillig)", "Place (optional)"), _location);
        Add(L.T("Speichern in", "Save to"), _target);
        panel.Children.Add(_status);
        panel.Children.Add(buttons);
        Content = panel;

        _save.Click += async (_, _) => await SaveAsync();
        // IsCancel only closes windows opened as dialogs.
        cancel.Click += (_, _) => Close();
        Loaded += (_, _) => _title.Focus();
    }

    public static void Open(DateTime day)
    {
        var dialog = new EventDialog(day);
        dialog.Show();
        dialog.Activate();
    }

    private async Task SaveAsync()
    {
        var allDay = _allDay.IsChecked == true;
        TimeOnly from = default, to = default;
        if (_title.Text.Trim() == ""
            || !DateTime.TryParseExact(_date.Text.Trim(), "d.M.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            || (!allDay && (!TimeOnly.TryParse(_from.Text, De, out from) || !TimeOnly.TryParse(_to.Text, De, out to))))
        {
            _status.Text = L.T("Bitte Titel, Datum (12.03.2027) und Uhrzeiten (14:30) ausfüllen.", "Please enter title, date (12.03.2027, day.month.year) and times (14:30).");
            return;
        }

        var start = allDay ? day : day + from.ToTimeSpan();
        var end = allDay ? day.AddDays(1) : day + to.ToTimeSpan();
        if (end <= start) end = end.AddDays(1); // e.g. 22:00 to 01:00

        _save.IsEnabled = false;
        _status.Text = L.T("Speichern …", "Saving …");
        try
        {
            await CalendarService.CreateAsync(
                new NewEvent(_title.Text.Trim(), _location.Text.Trim(), start, end, allDay), (string)_target.SelectedValue);
            Close();
        }
        catch (Exception e)
        {
            // Stays open, so nothing typed is lost.
            _status.Text = L.T($"Nicht gespeichert: {e.Message}", $"Not saved: {e.Message}");
            _save.IsEnabled = true;
        }
    }
}
