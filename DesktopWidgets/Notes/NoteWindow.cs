using System.Net;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using DesktopWidgets.Agenda;
using DesktopWidgets.Todos;
using DesktopWidgets.Weather;

namespace DesktopWidgets.Notes;

// Titles of the Nextcloud notes; a click opens one.
public class NoteWindow : WidgetWindow
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMinutes(3) };
    private readonly Dictionary<string, double> _scrolled = [];
    private Cards _cards = new(Look.Modern);
    private List<Note> _notes = [];
    private NextcloudAccount.Data? _refused; // wrong password: no retries until connected again
    private string _status = "";
    private Task _running = Task.CompletedTask;

    protected override double Corner => new Cards(NoteSettings.Current.Look).Corner;

    public NoteWindow() : base("position-notes", defaultTop: 24, defaultRight: 1044)
    {
        Title = "Notes";

        var settings = new MenuItem { Header = L.T("Einstellungen …", "Settings …") };
        settings.Click += (_, _) => SettingsWindow.Open(SettingsWindow.NoteTab);
        ContextMenu!.Items.Insert(0, settings);

        _timer.Tick += (_, _) => _ = RefreshAsync();
        NoteSettings.Current.Changed += Render;
        Appearance.Changed += Render;
        NextcloudAccount.Changed += AccountChanged;
        Closed += (_, _) =>
        {
            _timer.Stop();
            NoteSettings.Current.Changed -= Render;
            Appearance.Changed -= Render;
            NextcloudAccount.Changed -= AccountChanged;
        };
        Render();
        _timer.Start();
        _ = RefreshAsync();
    }

    private void AccountChanged()
    {
        _notes = [];
        _status = "";
        Render();
        _ = RefreshAsync();
    }

    // Calls run one after the other, so a refresh after saving sees the change.
    private Task RefreshAsync() => _running = ChainAsync(_running);

    private async Task ChainAsync(Task previous)
    {
        await Task.WhenAny(previous);
        var account = NextcloudAccount.Current;
        if (!NextcloudAccount.IsConnected || _refused == account) return;
        try
        {
            var notes = await NextcloudAccount.Client.ListNotesAsync();
            if (account != NextcloudAccount.Current) return;
            _notes = notes;
            _status = L.T($"Stand {DateTime.Now:HH:mm}", $"Updated {DateTime.Now:HH:mm}");
        }
        catch (HttpRequestException e) when (e.StatusCode == HttpStatusCode.Unauthorized)
        {
            _refused = account;
            _status = L.T("App-Passwort prüfen", "Check the app password");
        }
        catch (Exception e)
        {
            _status = L.T($"Nicht geladen: {NextcloudAccount.Explain(e)}", $"Not loaded: {NextcloudAccount.Explain(e)}");
        }
        Render();
    }

    private void Render()
    {
        var s = NoteSettings.Current;
        _cards = new Cards(s.Look);
        var wide = s.Layout == Layout.Horizontal;

        var header = new DockPanel();
        var add = Flat(L.T("+ Notiz", "+ Note"), () => NoteDialog.Create(_notes, () => _ = RefreshAsync()));
        add.FontSize = 11;
        add.Padding = new Thickness(0);
        add.Margin = new Thickness(12, 0, 0, 0);
        add.BorderBrush = _cards.Theme.Muted;
        add.Width = 72;
        add.IsEnabled = NextcloudAccount.IsConnected;
        DockPanel.SetDock(add, Dock.Right);
        header.Children.Add(add);
        header.Children.Add(_cards.Text(L.T("Notizen", "Notes"), 15));

        var root = new DockPanel();
        if (_status != "")
        {
            var label = _cards.Text($"{_status}  ⟳", 10);
            label.Foreground = _cards.Theme.Footer;
            label.MaxWidth = 290; // a long message must not widen the widget
            var reload = Flat(label, () => _ = RefreshAsync());
            reload.ToolTip = L.T("Jetzt aktualisieren", "Refresh now");
            reload.Margin = new Thickness(6, 4, 6, 0);
            reload.HorizontalAlignment = HorizontalAlignment.Left;
            DockPanel.SetDock(reload, Dock.Bottom);
            root.Children.Add(reload);
        }
        var title = _cards.Tile(header);
        DockPanel.SetDock(title, wide ? Dock.Left : Dock.Top);
        if (wide) title.VerticalAlignment = VerticalAlignment.Top;
        root.Children.Add(title);

        // Named categories first, notes without one at the end.
        var categories = _notes.Select(n => n.Category).Distinct()
            .OrderBy(c => c == "").ThenBy(c => c, StringComparer.CurrentCultureIgnoreCase).ToList();

        if (!NextcloudAccount.IsConnected)
            root.Children.Add(_cards.Tile(_cards.Text(L.T("Nextcloud verbinden:\nRechtsklick → Einstellungen → Konten", "Connect Nextcloud:\nright-click → Settings → Accounts"), 13)));
        else if (_notes.Count == 0)
            root.Children.Add(_cards.Tile(_cards.Text(L.T("Keine Notizen", "No notes"), 13, muted: true)));
        else if (wide)
        {
            var columns = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var category in categories)
            {
                var card = Card(category, _cards.Text(Heading(category), 11, muted: true));
                card.Width = 260;
                columns.Children.Add(card);
            }
            root.Children.Add(columns);
        }
        else
        {
            var choices = categories.Prepend(NoteSettings.All).ToList();
            var current = choices.Contains(s.Category) ? s.Category : NoteSettings.All;
            root.Children.Add(Card(current, Selector(choices, current)));
        }

        var frame = _cards.Frame(root);
        frame.Height = s.Height;
        if (wide) frame.Width = double.NaN;
        ShowScaled(frame, s.Size);
    }

    private static string Heading(string category) =>
        category == NoteSettings.All ? L.T("Alle", "All") : category == "" ? L.T("Ohne Kategorie", "No category") : category;

    private IEnumerable<Note> In(string category) =>
        _notes.Where(n => category == NoteSettings.All || n.Category == category)
            .OrderByDescending(n => n.Favorite).ThenByDescending(n => n.Modified);

    private static void Choose(string category)
    {
        NoteSettings.Current.Category = category;
        NoteSettings.Current.Save();
    }

    // ‹ category › like the list in the to-do widget.
    private DockPanel Selector(List<string> choices, string current)
    {
        var index = choices.IndexOf(current);
        var bar = new DockPanel();
        var back = Flat("‹", () => Choose(choices[(index + choices.Count - 1) % choices.Count]));
        var next = Flat("›", () => Choose(choices[(index + 1) % choices.Count]));
        back.Width = next.Width = 28;
        DockPanel.SetDock(back, Dock.Left);
        DockPanel.SetDock(next, Dock.Right);
        bar.Children.Add(back);
        bar.Children.Add(next);

        var label = _cards.Text($"{Heading(current)} ({In(current).Count()})", 12);
        label.TextWrapping = TextWrapping.NoWrap;
        label.TextTrimming = TextTrimming.CharacterEllipsis;
        label.MaxWidth = 210;
        var name = Flat(label, () => { });
        name.ToolTip = L.T("Kategorie wählen", "Choose category");
        name.Click += (_, _) =>
        {
            var menu = new ContextMenu { PlacementTarget = name };
            foreach (var category in choices)
            {
                // A TextBlock, so "_" in a name is not taken as a shortcut.
                var item = new MenuItem
                {
                    Header = new TextBlock { Text = $"{Heading(category)} ({In(category).Count()})" },
                    IsChecked = category == current,
                };
                item.Click += (_, _) => Choose(category);
                menu.Items.Add(item);
            }
            menu.IsOpen = true;
        };
        bar.Children.Add(name);
        return bar;
    }

    private Border Card(string category, FrameworkElement heading)
    {
        var rows = new StackPanel { Margin = new Thickness(0, 0, 6, 0) };
        foreach (var note in In(category))
        {
            var text = _cards.Text((note.Favorite ? "★ " : "") + note.Title, 13);
            text.TextWrapping = TextWrapping.NoWrap;
            text.TextTrimming = TextTrimming.CharacterEllipsis;
            text.MaxWidth = 240;
            var row = Flat(text, () => NoteDialog.Open(note, () => _ = RefreshAsync()));
            row.HorizontalAlignment = HorizontalAlignment.Left;
            row.Margin = new Thickness(0, 5, 0, 0);
            row.ToolTip = L.T("Öffnen", "Open");
            rows.Children.Add(row);
        }

        var panel = new DockPanel();
        DockPanel.SetDock(heading, Dock.Top);
        panel.Children.Add(heading);
        panel.Children.Add(_cards.Scroll(rows, _scrolled, category));
        return _cards.Tile(panel);
    }

    // Button without chrome; a click on it does not drag the widget.
    private Button Flat(object content, Action action)
    {
        var button = _cards.Button(content);
        button.Click += (_, _) => action();
        return button;
    }
}
