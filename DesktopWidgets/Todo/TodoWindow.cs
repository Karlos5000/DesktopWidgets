using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DesktopWidgets.Agenda;
using DesktopWidgets.Weather;

namespace DesktopWidgets.Todos;

// One card per task list.
public class TodoWindow : WidgetWindow
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-AT");

    // "heute" and "überfällig" move on.
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMinutes(1) };

    private readonly Dictionary<string, double> _scrolled = [];
    private Cards _cards = new(Look.Modern);

    protected override double Corner => new Cards(TodoSettings.Current.Look).Corner;

    public TodoWindow() : base("position-todo", defaultTop: 24, defaultRight: 704)
    {
        Title = "Todo";

        var settings = new MenuItem { Header = "Einstellungen …" };
        settings.Click += (_, _) => SettingsWindow.Open(SettingsWindow.TodoTab);
        ContextMenu!.Items.Insert(0, settings);

        _timer.Tick += (_, _) => Render();
        TodoSettings.Current.Changed += Render;
        TodoService.Updated += Render;
        Appearance.Changed += Render;
        Closed += (_, _) =>
        {
            _timer.Stop();
            TodoSettings.Current.Changed -= Render;
            TodoService.Updated -= Render;
            Appearance.Changed -= Render;
        };
        Render();
        _timer.Start();
    }

    private void Render()
    {
        var s = TodoSettings.Current;
        _cards = new Cards(s.Look);
        var wide = s.Layout == Layout.Horizontal;

        var header = new DockPanel();
        var add = Flat("+ Aufgabe", () => TaskDialog.Open());
        add.FontSize = 11;
        add.Padding = new Thickness(0);
        add.Margin = new Thickness(12, 0, 0, 0);
        add.BorderBrush = _cards.Theme.Muted;
        add.Width = 72;
        DockPanel.SetDock(add, Dock.Right);
        header.Children.Add(add);
        header.Children.Add(_cards.Text("Aufgaben", 15));

        var footer = new StackPanel();
        if (TodoService.LastDone is { } last)
            footer.Children.Add(Footer($"✓ {last.Title}  ·  rückgängig", "Wieder als offen markieren",
                () => Try(() => TodoService.SetDoneAsync(last, false))));
        if (TodoService.Status != "")
            footer.Children.Add(Footer($"{TodoService.Status}  ⟳", "Jetzt aktualisieren",
                () => _ = TodoService.RefreshAsync()));

        var root = new DockPanel();
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);
        var title = _cards.Tile(header);
        DockPanel.SetDock(title, wide ? Dock.Left : Dock.Top);
        if (wide) title.VerticalAlignment = VerticalAlignment.Top;
        root.Children.Add(title);

        var lists = TodoService.Shown.ToList();
        if (wide)
        {
            var columns = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var group in lists.Where(g => g.Items.Count > 0))
            {
                var card = ListCard(group, _cards.Text(Label(group.List), 11, muted: true));
                card.Width = 300;
                columns.Children.Add(card);
            }
            if (columns.Children.Count == 0)
                columns.Children.Add(_cards.Tile(_cards.Text("Alles erledigt ✓", 13, muted: true)));
            root.Children.Add(columns);
        }
        else if (Current(lists) is { } current)
        {
            root.Children.Add(ListCard(current, Selector(lists, current)));
        }
        else
        {
            root.Children.Add(_cards.Tile(_cards.Text("Keine Liste ausgewählt.\nRechtsklick → Einstellungen", 13)));
        }

        var frame = _cards.Frame(root);
        frame.Height = s.Height;
        if (wide) frame.Width = double.NaN;
        ShowScaled(frame, s.Size);
    }

    // The chosen list, otherwise the first one with something in it.
    private static TaskGroup? Current(List<TaskGroup> lists) =>
        lists.FirstOrDefault(g => g.List.Key == TodoSettings.Current.CurrentList)
        ?? lists.FirstOrDefault(g => g.Items.Count > 0)
        ?? lists.FirstOrDefault();

    private static void Choose(TaskList list)
    {
        TodoSettings.Current.CurrentList = list.Key;
        TodoSettings.Current.LastList = list.Key; // new tasks go there
        TodoSettings.Current.Save();
    }

    // ‹ name › like the month in the calendar; a click on the name shows all lists.
    private DockPanel Selector(List<TaskGroup> lists, TaskGroup current)
    {
        var index = lists.FindIndex(g => g.List.Key == current.List.Key);
        var bar = new DockPanel();
        var back = Flat("‹", () => Choose(lists[(index + lists.Count - 1) % lists.Count].List));
        var next = Flat("›", () => Choose(lists[(index + 1) % lists.Count].List));
        back.Width = next.Width = 28;
        DockPanel.SetDock(back, Dock.Left);
        DockPanel.SetDock(next, Dock.Right);
        bar.Children.Add(back);
        bar.Children.Add(next);

        var label = _cards.Text($"{Label(current.List)} ({current.Items.Count})", 12);
        label.TextWrapping = TextWrapping.NoWrap; // a long name must not change the height
        label.TextTrimming = TextTrimming.CharacterEllipsis;
        label.MaxWidth = 210;
        var name = Flat(label, () => { });
        name.ToolTip = "Liste wählen";
        name.Click += (_, _) =>
        {
            var menu = new ContextMenu { PlacementTarget = name };
            foreach (var group in lists)
            {
                // A TextBlock, so "_" in a name is not taken as a shortcut.
                var item = new MenuItem
                {
                    Header = new TextBlock { Text = $"{Label(group.List)} ({group.Items.Count})" },
                    IsChecked = group.List.Key == current.List.Key,
                };
                item.Click += (_, _) => Choose(group.List);
                menu.Items.Add(item);
            }
            menu.IsOpen = true;
        };
        if (current.List.ReadOnly) name.ToolTip = "Liste wählen (Deck: nur lesen, ändern in Nextcloud)";
        bar.Children.Add(name);
        return bar;
    }

    private Button Footer(string text, string tip, Action action)
    {
        var label = _cards.Text(text, 10);
        label.Foreground = _cards.Theme.Footer;
        label.MaxWidth = 290; // a long message must not widen the widget
        var button = Flat(label, action);
        button.ToolTip = tip;
        button.Margin = new Thickness(6, 4, 6, 0);
        button.HorizontalAlignment = HorizontalAlignment.Left;
        return button;
    }

    public static string Label(TaskList list) => list.Source switch
    {
        "google" => $"{list.Name} · Google",
        "outlook" => $"{list.Name} · Outlook",
        "nextcloud" => $"{list.Name} · Nextcloud",
        _ => list.Name,
    };

    private Border ListCard(TaskGroup group, FrameworkElement heading)
    {
        var rows = new StackPanel { Margin = new Thickness(0, 0, 6, 0) };
        // Earliest due date first, tasks without one at the end.
        foreach (var item in group.Items.OrderBy(i => i.Due ?? DateTime.MaxValue)) rows.Children.Add(Row(item));
        if (group.Items.Count == 0) rows.Children.Add(_cards.Text("Alles erledigt ✓", 13, muted: true));

        var panel = new DockPanel();
        DockPanel.SetDock(heading, Dock.Top);
        panel.Children.Add(heading);
        panel.Children.Add(_cards.Scroll(rows, _scrolled, group.List.Key));
        return _cards.Tile(panel);
    }

    private DockPanel Row(TodoItem item)
    {
        var row = new DockPanel { Margin = new Thickness(0, 5, 0, 0) };

        var done = Flat("○", () => Try(() => TodoService.SetDoneAsync(item, true)));
        done.Width = done.Height = 22;
        done.FontSize = 15;
        done.ToolTip = "Erledigt";
        done.Margin = new Thickness(0, 0, 6, 0);
        done.VerticalAlignment = VerticalAlignment.Top;
        DockPanel.SetDock(done, Dock.Left);
        if (!item.ReadOnly) row.Children.Add(done);

        var remove = Flat("✕", () => Delete(item));
        remove.Width = remove.Height = 22;
        remove.ToolTip = "Löschen";
        remove.VerticalAlignment = VerticalAlignment.Top;
        DockPanel.SetDock(remove, Dock.Right);
        if (!item.ReadOnly) row.Children.Add(remove);

        var what = new StackPanel();
        what.Children.Add(_cards.Text(item.Title, 13));
        if (item.Note != "") what.Children.Add(_cards.Text(item.Note, 11, muted: true));
        if (item.Due is { } due)
        {
            var days = (due - DateTime.Today).Days;
            var text = _cards.Text(days < 0 ? $"überfällig · {due.ToString("d. MMMM", De)}"
                : days == 0 ? "heute"
                : days == 1 ? "morgen"
                : due.ToString("ddd, d. MMMM", De), 11, muted: days > 0);
            if (days < 0) text.Foreground = Brushes.Red;
            what.Children.Add(text);
        }
        row.Children.Add(what);
        return row;
    }

    private static void Delete(TodoItem item)
    {
        var where = item.Source switch { "google" => "aus Google Tasks", "outlook" => "aus Microsoft To Do", "nextcloud" => Nextcloud.IsCard(item.Id) ? "aus Deck" : "aus Nextcloud", _ => "auf diesem PC" };
        if (MessageBox.Show($"\"{item.Title}\" {where} löschen?", "Aufgabe löschen",
                MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            Try(() => TodoService.DeleteAsync(item));
    }

    private static async void Try(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception e)
        {
            MessageBox.Show($"Nicht gespeichert: {e.Message}", "Aufgaben");
        }
    }

    // Button without chrome; a click on it does not drag the widget.
    private Button Flat(object content, Action action)
    {
        var button = _cards.Button(content);
        button.Click += (_, _) => action();
        return button;
    }
}
