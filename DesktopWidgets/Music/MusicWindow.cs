using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using DesktopWidgets.Clocks;
using DesktopWidgets.Weather;

namespace DesktopWidgets.Music;

// Controls whatever is playing on this PC and plays favourite radio stations itself.
public class MusicWindow : WidgetWindow
{
    private static readonly FontFamily Icons = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    private readonly RadioPlayer _radio = new();
    private readonly NowPlaying _other = new();
    private readonly Dictionary<string, double> _scrolled = [];
    private Cards _cards = new(Look.Modern);

    // Parts that change while playing; the rest is only redrawn when the settings change.
    private TextBlock _title = null!, _artist = null!, _radioText = null!, _song = null!;
    private Button _previous = null!, _toggle = null!, _next = null!, _stop = null!;
    private StackPanel _stations = null!;

    protected override double Corner => new Cards(MusicSettings.Current.Look).Corner;

    public MusicWindow() : base("position-music", defaultTop: 24, defaultRight: 1384)
    {
        Title = "Music";

        var settings = new MenuItem { Header = L.T("Einstellungen …", "Settings …") };
        settings.Click += (_, _) => SettingsWindow.Open(SettingsWindow.MusicTab);
        ContextMenu!.Items.Insert(0, settings);

        _radio.Volume = MusicSettings.Current.Volume;
        _radio.Changed += ShowRadio;
        _radio.TitleChanged += ShowSong;
        _other.Changed += ShowOther;
        Alerts.RadioAlarm += _radio.Stop;
        MusicSettings.Current.Changed += Render;
        Appearance.Changed += Render;
        Closed += (_, _) =>
        {
            _radio.Dispose(); // a closed widget plays nothing
            _other.Dispose();
            Alerts.RadioAlarm -= _radio.Stop;
            MusicSettings.Current.Changed -= Render;
            Appearance.Changed -= Render;
        };
        Render();
        _ = _other.StartAsync();
    }

    private void Render()
    {
        var s = MusicSettings.Current;
        _cards = new Cards(s.Look);
        var wide = s.Layout == Layout.Horizontal;

        var heading = _cards.Text(L.T("Musik", "Music"), 15);
        var add = Flat(L.T("+ Sender", "+ Station"), () => SettingsWindow.Open(SettingsWindow.MusicTab));
        add.FontSize = 11;
        add.Padding = new Thickness(0);
        add.BorderBrush = _cards.Theme.Muted;
        add.Width = 72;
        Panel header;
        if (wide)
        {
            add.Margin = new Thickness(0, 10, 0, 0);
            header = new StackPanel();
        }
        else
        {
            add.Margin = new Thickness(12, 0, 0, 0);
            header = new DockPanel();
            DockPanel.SetDock(add, Dock.Right);
        }
        header.Children.Add(wide ? heading : add);
        header.Children.Add(wide ? add : heading);

        var title = _cards.Tile(header);
        var other = _cards.Tile(Other());
        var (now, stations) = Radio(s);

        Panel root;
        if (wide)
        {
            // A low strip: four tiles side by side, only the favourites scroll.
            var radio = _cards.Tile(now);
            var list = _cards.Tile(stations);
            other.Width = 260;
            radio.Width = 270;
            list.Width = 260;
            root = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var tile in new[] { title, other, radio, list })
            {
                tile.Height = 100;
                root.Children.Add(tile);
            }
        }
        else
        {
            var panel = new DockPanel();
            DockPanel.SetDock(now, Dock.Top);
            panel.Children.Add(now);
            panel.Children.Add(stations);
            root = new DockPanel();
            DockPanel.SetDock(title, Dock.Top);
            DockPanel.SetDock(other, Dock.Top);
            root.Children.Add(title);
            root.Children.Add(other);
            root.Children.Add(_cards.Tile(panel));
        }

        var frame = _cards.Frame(root);
        if (wide) frame.Width = double.NaN;
        else frame.Height = s.Height;
        ShowScaled(frame, s.Size);
        ShowOther();
        ShowRadio();
    }

    // The player of another program.
    private StackPanel Other()
    {
        _title = Line(13);
        _artist = Line(11);
        _artist.Foreground = _cards.Theme.Muted;
        _previous = Glyph("", L.T("Zurück", "Previous"), () => _ = _other.PreviousAsync());
        _toggle = Glyph("", L.T("Abspielen / Pause", "Play / pause"), () => _ = _other.ToggleAsync());
        _next = Glyph("", L.T("Weiter", "Next"), () => _ = _other.NextAsync());
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 4, 0, 0),
        };
        foreach (var button in new[] { _previous, _toggle, _next }) buttons.Children.Add(button);

        var panel = new StackPanel();
        panel.Children.Add(_title);
        panel.Children.Add(_artist);
        panel.Children.Add(buttons);
        return panel;
    }

    // The running station with volume, and the favourites.
    private (StackPanel Now, ScrollViewer Stations) Radio(MusicSettings s)
    {
        var now = new DockPanel();
        _stop = Glyph("", L.T("Radio aus", "Radio off"), _radio.Stop);
        DockPanel.SetDock(_stop, Dock.Right);
        now.Children.Add(_stop);
        _radioText = Line(12);
        _radioText.VerticalAlignment = VerticalAlignment.Center;
        now.Children.Add(_radioText);

        _song = Line(11);
        _song.Foreground = _cards.Theme.Muted;

        var volume = new Slider { Minimum = 0, Maximum = 100, Value = s.Volume, ToolTip = L.T("Lautstärke Radio", "Radio volume"), IsMoveToPointEnabled = true, Margin = new Thickness(0, 2, 0, 4) };
        AutomationProperties.SetName(volume, L.T("Lautstärke", "Volume"));
        volume.ValueChanged += (_, _) =>
        {
            s.Volume = (int)volume.Value;
            _radio.Volume = s.Volume;
            s.Write();
        };

        _stations = new StackPanel { Margin = new Thickness(0, 0, 6, 0) };

        var running = new StackPanel();
        running.Children.Add(now);
        running.Children.Add(_song);
        running.Children.Add(volume);
        return (running, _cards.Scroll(_stations, _scrolled, "stations"));
    }

    private void ShowOther()
    {
        var nothing = _other.App == "";
        _title.Text = nothing ? L.T("Kein anderer Player aktiv", "No other player active") : _other.Title == "" ? _other.App : _other.Title;
        _title.ToolTip = nothing ? null : _title.Text;
        _artist.Text = nothing ? L.T("Spotify, Browser …", "Spotify, browser …") : string.Join(" · ", new[] { _other.Artist, _other.App }.Where(t => t != ""));
        _toggle.Content = _other.Playing ? "" : "";
        Enable(_previous, _other.CanPrevious);
        Enable(_toggle, _other.CanToggle);
        Enable(_next, _other.CanNext);
    }

    private void ShowRadio()
    {
        var station = _radio.Station;
        _radioText.Text = _radio.State switch
        {
            RadioState.Connecting => L.T($"Verbindet … {station!.Name}", $"Connecting … {station!.Name}"),
            RadioState.Playing => $"▶ {station!.Name}",
            RadioState.Failed => L.T($"Nicht erreichbar: {station!.Name}", $"Not reachable: {station!.Name}"),
            _ => L.T("Radio aus", "Radio off"),
        };
        _radioText.ToolTip = station?.Name;
        var on = _radio.State is RadioState.Connecting or RadioState.Playing;
        Enable(_stop, on);
        ShowSong();

        _stations.Children.Clear();
        foreach (var favorite in MusicSettings.Current.Favorites)
        {
            var active = on && station?.Url == favorite.Url;
            var name = Line(13);
            name.Text = favorite.Name;
            name.MaxWidth = 250;
            name.FontWeight = active ? FontWeights.Bold : _cards.Theme.Weight;
            // A second click on the running station switches it off.
            var row = Flat(name, () =>
            {
                if (active) _radio.Stop();
                else _radio.Play(favorite);
            });
            row.HorizontalAlignment = HorizontalAlignment.Left;
            row.Margin = new Thickness(0, 5, 0, 0);
            row.ToolTip = favorite.ToString();
            _stations.Children.Add(row);
        }
        if (_stations.Children.Count == 0)
            _stations.Children.Add(_cards.Text(L.T("Noch keine Sender.\n\"+ Sender\" zum Suchen.", "No stations yet.\n\"+ Station\" to search."), 12, muted: true));
    }

    private void ShowSong()
    {
        var song = _radio.State is RadioState.Connecting or RadioState.Playing ? _radio.Title : "";
        // The line stays even when empty, so nothing jumps.
        _song.Text = song != "" ? song
            : _radio.State == RadioState.Playing && RadioDirectory.IsHls(_radio.Station!.Url) ? L.T("Kein Titel (HLS-Sender)", "No title (HLS station)")
            : " ";
        _song.ToolTip = song == "" ? null : song;
    }

    // One line only, so a long title does not change the height.
    private TextBlock Line(double size)
    {
        var text = _cards.Text("", size);
        text.TextWrapping = TextWrapping.NoWrap;
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        return text;
    }

    private Button Glyph(string glyph, string tip, Action action)
    {
        var button = Flat(glyph, action);
        button.FontFamily = Icons;
        button.FontSize = 15;
        button.Width = 40;
        button.Height = 28;
        button.ToolTip = tip;
        AutomationProperties.SetName(button, tip);
        return button;
    }

    private static void Enable(Button button, bool on)
    {
        button.IsEnabled = on;
        button.Opacity = on ? 1 : 0.35;
    }

    // Button without chrome; a click on it does not drag the widget.
    private Button Flat(object content, Action action)
    {
        var button = _cards.Button(content);
        button.Click += (_, _) => action();
        return button;
    }
}
