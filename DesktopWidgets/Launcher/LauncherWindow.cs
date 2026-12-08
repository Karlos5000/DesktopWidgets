using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using DesktopWidgets.Weather;

namespace DesktopWidgets.Launcher;

// Icons that start programs, open folders, files and web pages. Does nothing until clicked.
public class LauncherWindow : WidgetWindow
{
    private static readonly FontFamily Glyphs = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    private readonly Dictionary<string, double> _scrolled = [];
    private Cards _cards = new(Look.Modern);
    private (string Target, DateTime At) _started;

    protected override double Corner => new Cards(LauncherSettings.Current.Look).Corner;

    public LauncherWindow() : base("position-launcher", defaultTop: 24, defaultRight: 1724)
    {
        Title = "Launcher";

        var settings = new MenuItem { Header = L.T("Einstellungen …", "Settings …") };
        settings.Click += (_, _) => SettingsWindow.Open(SettingsWindow.LauncherTab);
        ContextMenu!.Items.Insert(0, settings);

        // Files, folders and shortcuts from Explorer or the desktop, addresses from the browser.
        AllowDrop = true;
        DragOver += (_, e) =>
        {
            e.Effects = Dropped(e.Data).Count == 0 ? DragDropEffects.None
                : e.AllowedEffects.HasFlag(DragDropEffects.Link) ? DragDropEffects.Link : DragDropEffects.Copy;
            e.Handled = true;
        };
        Drop += (_, e) =>
        {
            var s = LauncherSettings.Current;
            foreach (var target in Dropped(e.Data)) s.Add(s.Shown, target);
            e.Handled = true;
        };

        LauncherSettings.Current.Changed += Render;
        Appearance.Changed += Render;
        Closed += (_, _) =>
        {
            LauncherSettings.Current.Changed -= Render;
            Appearance.Changed -= Render;
        };
        Render();
    }

    private static List<string> Dropped(IDataObject data)
    {
        if (data.GetData(DataFormats.FileDrop) is string[] files) return files.ToList();
        var text = (data.GetData(DataFormats.UnicodeText) as string ?? "").Trim();
        return LauncherSettings.IsWeb(text) ? [text] : [];
    }

    private void Render()
    {
        var s = LauncherSettings.Current;
        _cards = new Cards(s.Look);
        var wide = s.Layout == Layout.Horizontal;

        var heading = _cards.Text("Start", 15);
        var add = Flat(L.T("+ Neu", "+ New"), () => SettingsWindow.Open(SettingsWindow.LauncherTab));
        add.FontSize = 11;
        add.Padding = new Thickness(0);
        add.BorderBrush = _cards.Theme.Muted;
        add.Width = 72;

        FrameworkElement title, icons;
        // Room for the icons inside the card; horizontal is as long as set, and low icons shrink with it.
        var padding = s.BarHeight < 70 ? 2 : 8;
        var cell = wide ? Math.Min(52.0, s.BarHeight - 2 * padding - 2) : Math.Floor(268.0 / s.Columns);
        var across = wide ? s.Length : s.Columns;
        var grid = new WrapPanel { ItemWidth = cell, ItemHeight = cell, Width = cell * across, HorizontalAlignment = HorizontalAlignment.Left };
        var group = s.Shown;
        foreach (var item in group.Items) grid.Children.Add(IconButton(group, item, cell));
        FrameworkElement content = group.Items.Count > 0 ? grid
            : _cards.Text(L.T("Leer. Etwas hierher ziehen oder \"+ Neu\".", "Empty. Drag something here or use \"+ New\"."), 12, muted: true);
        var scroll = _cards.Scroll(content, _scrolled, group.Name);

        Panel root;
        if (wide)
        {
            // Title, button and groups above each other; in a low bar side by side, without the title.
            var low = s.BarHeight < 90;
            var head = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            if (low)
            {
                head.Orientation = Orientation.Horizontal;
                add.Content = "+";
                add.Width = 22;
                if (s.Groups.Count > 1)
                {
                    var selector = Selector(s);
                    selector.Margin = new Thickness(0, 0, 6, 0);
                    selector.Width = 120;
                    head.Children.Add(selector);
                }
                head.Children.Add(add);
            }
            else
            {
                add.Margin = new Thickness(0, 6, 0, 0);
                head.Children.Add(heading);
                head.Children.Add(add);
                if (s.Groups.Count > 1) head.Children.Add(Selector(s));
            }
            var titleTile = _cards.Tile(head);
            var iconTile = _cards.Tile(scroll);
            titleTile.Padding = iconTile.Padding = new Thickness(10, padding, 10, padding);
            title = titleTile;
            if (!low) title.MinWidth = 130;
            icons = iconTile;
            icons.Width = Math.Max(cell * across + 30, 180);
            title.Height = icons.Height = s.BarHeight;
            root = new StackPanel { Orientation = Orientation.Horizontal };
            root.Children.Add(title);
            root.Children.Add(icons);
        }
        else
        {
            var head = new DockPanel();
            add.Margin = new Thickness(12, 0, 0, 0);
            DockPanel.SetDock(add, Dock.Right);
            head.Children.Add(add);
            head.Children.Add(heading);
            title = _cards.Tile(head);

            var body = new DockPanel();
            if (s.Groups.Count > 1)
            {
                var selector = Selector(s);
                DockPanel.SetDock(selector, Dock.Top);
                body.Children.Add(selector);
            }
            body.Children.Add(scroll);
            icons = _cards.Tile(body);
            root = new DockPanel();
            DockPanel.SetDock(title, Dock.Top);
            root.Children.Add(title);
            root.Children.Add(icons);
        }

        var frame = _cards.Frame(root);
        if (wide)
        {
            frame.Width = double.NaN;
            frame.Padding = new Thickness(s.BarHeight < 70 ? 3 : 8);
        }
        else frame.Height = s.Height;
        ShowScaled(frame, s.Size);
    }

    // ‹ name ›; a click on the name lists all groups.
    private DockPanel Selector(LauncherSettings s)
    {
        void Show(int index)
        {
            s.Group = (index + s.Groups.Count) % s.Groups.Count;
            s.Save();
        }

        var panel = new DockPanel { Margin = new Thickness(0, 2, 0, 4) };
        var previous = Flat("‹", () => Show(s.Group - 1));
        var next = Flat("›", () => Show(s.Group + 1));
        previous.Width = next.Width = 22;
        DockPanel.SetDock(previous, Dock.Left);
        DockPanel.SetDock(next, Dock.Right);
        panel.Children.Add(previous);
        panel.Children.Add(next);

        var menu = new ContextMenu();
        for (var i = 0; i < s.Groups.Count; i++)
        {
            var index = i;
            var entry = new MenuItem { Header = new TextBlock { Text = s.Groups[i].ToString() } };
            entry.Click += (_, _) => Show(index);
            menu.Items.Add(entry);
        }
        var text = _cards.Text(s.Shown.Name, 12);
        text.TextWrapping = TextWrapping.NoWrap;
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        Button name = null!;
        name = Flat(text, () =>
        {
            menu.PlacementTarget = name;
            menu.IsOpen = true;
        });
        panel.Children.Add(name);
        return panel;
    }

    private Button IconButton(LaunchGroup group, LaunchItem item, double cell)
    {
        var size = Math.Min(40, cell - 8);
        var web = LauncherSettings.IsWeb(item.Target);
        var picture = web ? null : ShellIcons.Get(item.Target);
        object face = picture is not null
            ? new Image { Source = picture, Width = size, Height = size }
            : new TextBlock
            {
                Text = web ? "" : "", // globe, or "not found"
                FontFamily = Glyphs,
                FontSize = size * 0.8,
                Foreground = web ? _cards.Theme.Text : _cards.Theme.Muted,
            };

        Button button = null!;
        button = Flat(face, () => Start(item, button));
        button.Width = button.Height = cell;
        button.ToolTip = item.Name;
        AutomationProperties.SetName(button, item.Name);
        button.ContextMenu = Menu(group, item);
        return button;
    }

    private void Start(LaunchItem item, Button button)
    {
        // A double click must not start it twice.
        if (_started.Target == item.Target && DateTime.UtcNow - _started.At < TimeSpan.FromSeconds(1.5)) return;
        _started = (item.Target, DateTime.UtcNow);
        try
        {
            var start = new ProcessStartInfo(item.Target) { UseShellExecute = true };
            if (File.Exists(item.Target)) start.WorkingDirectory = Path.GetDirectoryName(item.Target)!;
            Process.Start(start);
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223)
        {
            // The user said no to the administrator question.
        }
        catch (Exception e) when (e is Win32Exception or FileNotFoundException)
        {
            button.ToolTip = L.T($"{item.Name}: nicht gefunden", $"{item.Name}: not found");
            button.Opacity = 0.4;
        }
    }

    private static ContextMenu Menu(LaunchGroup group, LaunchItem item)
    {
        var s = LauncherSettings.Current;
        var menu = new ContextMenu();

        void Entry(ItemsControl parent, object header, Action action)
        {
            var entry = new MenuItem { Header = header };
            entry.Click += (_, _) => action();
            parent.Items.Add(entry);
        }

        void Move(int by)
        {
            var from = group.Items.IndexOf(item);
            var to = from + by;
            if (to < 0 || to >= group.Items.Count) return;
            (group.Items[from], group.Items[to]) = (group.Items[to], group.Items[from]);
            s.Save();
        }

        Entry(menu, new TextBlock { Text = item.Name, FontWeight = FontWeights.SemiBold }, () => { });
        Entry(menu, L.T("Umbenennen …", "Rename …"), () =>
        {
            if (NameDialog.Ask(L.T("Umbenennen", "Rename"), item.Name) is not { } name) return;
            item.Name = name;
            s.Save();
        });
        Entry(menu, L.T("Nach vorne", "Move forward"), () => Move(-1));
        Entry(menu, L.T("Nach hinten", "Move back"), () => Move(1));
        if (s.Groups.Count > 1)
        {
            var other = new MenuItem { Header = L.T("In Gruppe", "To group") };
            foreach (var target in s.Groups.Where(g => g != group))
                Entry(other, new TextBlock { Text = target.Name }, () =>
                {
                    group.Items.Remove(item);
                    target.Items.Add(item);
                    s.Save();
                });
            menu.Items.Add(other);
        }
        Entry(menu, L.T("Entfernen", "Remove"), () =>
        {
            group.Items.Remove(item);
            s.Save();
        });
        return menu;
    }

    // Button without chrome; a click on it does not drag the widget.
    private Button Flat(object content, Action action)
    {
        var button = _cards.Button(content);
        button.Click += (_, _) => action();
        return button;
    }
}
