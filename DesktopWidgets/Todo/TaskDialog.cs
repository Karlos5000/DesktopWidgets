using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DesktopWidgets.Agenda;

namespace DesktopWidgets.Todos;

// Enter one task and choose its list.
public sealed class TaskDialog : Window
{
    private readonly TextBox _title = new();
    private readonly TextBox _due = new();
    private readonly ComboBox _list = new();
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
    private readonly Button _save = new() { Content = L.T("Speichern", "Save"), Padding = new Thickness(16, 4, 16, 4), IsDefault = true };

    private TaskDialog()
    {
#pragma warning disable WPF0001
        ThemeMode = ThemeMode.System;
#pragma warning restore WPF0001
        Title = L.T("Neue Aufgabe", "New task");
        Width = 360;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var lists = TodoService.Groups.Select(g => g.List).Where(l => !l.ReadOnly).ToList();
        _list.ItemsSource = lists.Select(l => new KeyValuePair<TaskList, string>(l, TodoWindow.Label(l))).ToList();
        _list.DisplayMemberPath = "Value";
        _list.SelectedIndex = Math.Max(0, lists.FindIndex(l => l.Key == TodoSettings.Current.LastList));

        var today = new Button { Content = L.T("Heute", "Today"), Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(0, 6, 6, 0) };
        var tomorrow = new Button { Content = L.T("Morgen", "Tomorrow"), Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(0, 6, 0, 0) };
        today.Click += (_, _) => _due.Text = DateTime.Today.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
        tomorrow.Click += (_, _) => _due.Text = DateTime.Today.AddDays(1).ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
        var quick = new StackPanel { Orientation = Orientation.Horizontal };
        quick.Children.Add(today);
        quick.Children.Add(tomorrow);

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
        Add(L.T("Aufgabe", "Task"), _title);
        Add(L.T("Fällig am (leer = ohne)", "Due on (empty = none)"), _due);
        panel.Children.Add(quick);
        Add(L.T("Liste", "List"), _list);
        panel.Children.Add(_status);
        panel.Children.Add(buttons);
        Content = panel;

        _save.Click += async (_, _) => await SaveAsync();
        // IsCancel only closes windows opened as dialogs.
        cancel.Click += (_, _) => Close();
        Loaded += (_, _) => _title.Focus();
    }

    public static void Open()
    {
        var dialog = new TaskDialog();
        dialog.Show();
        dialog.Activate();
    }

    // "12.03.2027" or short "12.03.", which means the next time that day comes.
    private static bool TryReadDate(string text, out DateTime? date)
    {
        date = null;
        text = text.Trim().TrimEnd('.');
        if (text == "") return true;
        var withYear = text.Count(c => c == '.') == 2;
        if (!DateTime.TryParseExact(withYear ? text : $"{text}.{DateTime.Today.Year}", "d.M.yyyy",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
            return false;
        date = !withYear && day < DateTime.Today ? day.AddYears(1) : day;
        return true;
    }

    private async Task SaveAsync()
    {
        if (_title.Text.Trim() == "" || !TryReadDate(_due.Text, out var due)
            || _list.SelectedItem is not KeyValuePair<TaskList, string> list)
        {
            _status.Text = L.T("Bitte Aufgabe eingeben, Datum wie 12.03.2027 oder leer.", "Please enter a task; date like 12.03.2027 (day.month.year) or empty.");
            return;
        }

        _save.IsEnabled = false;
        _status.Text = L.T("Speichern …", "Saving …");
        try
        {
            await TodoService.AddAsync(list.Key, _title.Text.Trim(), due);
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
