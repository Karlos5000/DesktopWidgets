using System.ComponentModel;
using System.Net;
using System.Net.Http;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DesktopWidgets.Agenda;
using DesktopWidgets.Todos;

namespace DesktopWidgets.Notes;

// Reads, changes, creates or deletes one note. Saved only on request.
public sealed class NoteDialog : Window
{
    private readonly TextBox _title = new();
    private readonly ComboBox _category = new() { IsEditable = true };
    private readonly TextBox _text = new()
    {
        AcceptsReturn = true,
        AcceptsTab = true,
        TextWrapping = TextWrapping.Wrap,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        VerticalContentAlignment = VerticalAlignment.Top,
    };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _save = new() { Content = "Speichern", Padding = new Thickness(16, 4, 16, 4), Margin = new Thickness(8, 0, 0, 0) };
    private readonly Button _reload = new() { Content = "Neu laden", Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(8, 0, 0, 0), Visibility = Visibility.Collapsed };
    private readonly Button _delete = new() { Content = "Löschen", Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(8, 0, 0, 0), Visibility = Visibility.Collapsed };
    private readonly Action _saved;
    private Note? _note; // null = new
    private string _loadedTitle = "", _loadedText = "";

    private bool Changed => _title.Text != _loadedTitle || _text.Text != _loadedText;

    private NoteDialog(Note? note, IEnumerable<string> categories, Action saved)
    {
        _note = note;
        _saved = saved;
#pragma warning disable WPF0001
        ThemeMode = ThemeMode.System;
#pragma warning restore WPF0001
        Title = note is null ? "Neue Notiz" : "Notiz";
        Width = 560;
        Height = 520;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var panel = new DockPanel { Margin = new Thickness(14) };
        void Top(string label, Control control)
        {
            var caption = new TextBlock { Text = label, Margin = new Thickness(0, 0, 0, 4) };
            control.Margin = new Thickness(0, 0, 0, 8);
            AutomationProperties.SetName(control, label);
            DockPanel.SetDock(caption, Dock.Top);
            DockPanel.SetDock(control, Dock.Top);
            panel.Children.Add(caption);
            panel.Children.Add(control);
        }
        Top("Titel", _title);
        if (note is null)
        {
            _category.ItemsSource = categories.Where(c => c != "").Distinct().Order().ToList();
            Top("Kategorie (leer = ohne)", _category);
        }

        var copy = new Button { Content = "Kopieren", Padding = new Thickness(12, 4, 12, 4), ToolTip = "Markierten Text, sonst alles" };
        var close = new Button { Content = "Schließen", Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(8, 0, 0, 0) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var button in new[] { copy, _delete, _reload, _save, close }) buttons.Children.Add(button);
        var bottom = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        DockPanel.SetDock(buttons, Dock.Right);
        bottom.Children.Add(buttons);
        bottom.Children.Add(_status);
        DockPanel.SetDock(bottom, Dock.Bottom);
        panel.Children.Add(bottom);

        AutomationProperties.SetName(_text, "Text");
        panel.Children.Add(_text);
        Content = panel;

        copy.Click += (_, _) => Copy();
        close.Click += (_, _) => Close();
        _save.Click += async (_, _) => await SaveAsync();
        _delete.Click += async (_, _) => await DeleteAsync();
        _reload.Click += async (_, _) =>
        {
            if (!Changed || Ask("Eigene Änderungen verwerfen und neu laden?")) await LoadAsync();
        };
        Closing += OnClosing;
        Loaded += async (_, _) =>
        {
            if (_note is null) _title.Focus();
            else await LoadAsync();
        };
    }

    public static void Open(Note note, Action saved) => Show(new NoteDialog(note, [], saved));

    public static void Create(IEnumerable<Note> notes, Action saved) =>
        Show(new NoteDialog(null, notes.Select(n => n.Category), saved));

    private static void Show(NoteDialog dialog)
    {
        ((Window)dialog).Show();
        dialog.Activate();
    }

    private async Task LoadAsync()
    {
        // Nothing can be typed or saved before the text is there.
        _title.IsEnabled = _text.IsEnabled = _save.IsEnabled = false;
        _status.Text = "Laden …";
        try
        {
            var (note, content) = await NextcloudAccount.Client.GetNoteAsync(_note!.Id);
            _note = note;
            _title.Text = _loadedTitle = note.Title;
            _text.Text = _loadedText = content;
            _title.IsEnabled = _text.IsEnabled = true;
            _title.IsReadOnly = _text.IsReadOnly = note.ReadOnly;
            _save.IsEnabled = !note.ReadOnly;
            _delete.Visibility = note.ReadOnly ? Visibility.Collapsed : Visibility.Visible;
            _reload.Visibility = Visibility.Collapsed;
            _status.Text = note.ReadOnly ? "Nur lesen" : "";
        }
        catch (Exception e)
        {
            _status.Text = $"Nicht geladen: {NextcloudAccount.Explain(e)}";
            _reload.Visibility = Visibility.Visible;
        }
    }

    private async Task SaveAsync()
    {
        var title = _title.Text.Trim();
        var text = _text.Text;
        // New lines typed here are Windows ones; a note without them stays that way.
        var content = _loadedText.Contains("\r\n") ? text : text.Replace("\r\n", "\n");
        if (title == "")
            title = content.Split('\n').Select(l => l.Trim().TrimStart('#').Trim()).FirstOrDefault(l => l != "") ?? "Neue Notiz";

        _save.IsEnabled = false;
        _status.Text = "Speichern …";
        try
        {
            _note = _note is null
                ? await NextcloudAccount.Client.CreateNoteAsync(title, content, _category.Text.Trim())
                : await NextcloudAccount.Client.SaveNoteAsync(_note, title, content);
            _saved();
            _title.Text = _loadedTitle = _note.Title; // the server may have cleaned it up
            _loadedText = text;
            _category.IsEnabled = false;
            _delete.Visibility = Visibility.Visible;
            _status.Text = $"Gespeichert {DateTime.Now:HH:mm}";
        }
        catch (HttpRequestException e) when (e.StatusCode == HttpStatusCode.PreconditionFailed)
        {
            _status.Text = "Inzwischen woanders geändert. Text kopieren, dann neu laden.";
            _reload.Visibility = Visibility.Visible;
        }
        catch (Exception e)
        {
            // Stays open, so nothing typed is lost.
            _status.Text = $"Nicht gespeichert: {NextcloudAccount.Explain(e)}";
        }
        _save.IsEnabled = true;
    }

    private async Task DeleteAsync()
    {
        // "No" is preselected, so a stray Enter deletes nothing.
        if (MessageBox.Show(this, $"Notiz \"{_note!.Title}\" aus Nextcloud löschen?", "Notiz löschen",
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;

        _delete.IsEnabled = _save.IsEnabled = false;
        _status.Text = "Löschen …";
        try
        {
            await NextcloudAccount.Client.DeleteNoteAsync(_note.Id);
            _saved();
            _title.Text = _loadedTitle;
            _text.Text = _loadedText; // nothing left to ask about when closing
            Close();
        }
        catch (Exception e)
        {
            _status.Text = $"Nicht gelöscht: {NextcloudAccount.Explain(e)}";
            _delete.IsEnabled = _save.IsEnabled = true;
        }
    }

    private void Copy()
    {
        var text = _text.SelectionLength > 0 ? _text.SelectedText : _text.Text;
        if (text == "") return;
        try
        {
            Clipboard.SetText(text);
            _status.Text = "Kopiert";
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            _status.Text = "Zwischenablage gerade belegt, bitte nochmal.";
        }
    }

    private bool Ask(string question) =>
        MessageBox.Show(this, question, "Notiz", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (Changed && !Ask("Änderungen nicht gespeichert. Verwerfen?")) e.Cancel = true;
    }
}
