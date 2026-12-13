using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using DesktopWidgets.Clocks;
using DesktopWidgets.Weather;

namespace DesktopWidgets;

// The tree is built once per settings change; a tick only updates texts.
public class ClockWindow : WidgetWindow
{
    private static readonly CultureInfo De = L.Culture;

    private readonly DispatcherTimer _timer = new();
    private readonly List<Action<DateTime>> _updates = [];
    private StationView.Theme _theme = StationView.Modern;

    protected override double Corner => StationView.FrameCorner(ClockSettings.Current.Look);

    public ClockWindow() : base("position", defaultTop: 24)
    {
        Title = "Clock";

        var settings = new MenuItem { Header = L.T("Einstellungen …", "Settings …") };
        settings.Click += (_, _) => SettingsWindow.Open(SettingsWindow.ClockTab);
        ContextMenu!.Items.Insert(0, settings);

        _timer.Tick += (_, _) => Tick();
        ClockSettings.Current.Changed += Build;
        Appearance.Changed += Build;
        Closed += (_, _) =>
        {
            _timer.Stop();
            ClockSettings.Current.Changed -= Build;
            Appearance.Changed -= Build;
        };
        Build();
    }

    private void Tick()
    {
        var utc = DateTime.UtcNow;
        foreach (var update in _updates) update(utc);

        // Wake up only as often as something visible changes.
        var s = ClockSettings.Current;
        var ms = utc.Second * 1000 + utc.Millisecond;
        _timer.Interval = TimeSpan.FromMilliseconds(
            s.ShowStopwatch && Alerts.Stopwatch.IsRunning ? 100
            : s.ShowSeconds || (s.ShowTimer && Alerts.TimerRunning) ? 1000 - utc.Millisecond
            : 60_000 - ms);
        _timer.Start();
    }

    private void Build()
    {
        var s = ClockSettings.Current;
        _theme = StationView.ThemeFor(s.Look);
        _updates.Clear();

        var wide = s.Layout == Layout.Horizontal;
        var root = new StackPanel { Orientation = wide ? Orientation.Horizontal : Orientation.Vertical };
        root.Children.Add(TimeTile());
        if (s.Zones.Count > 0) root.Children.Add(ZonesTile());
        if (s.Countdown != Countdown.Off) root.Children.Add(CountdownTile());
        if (s.ShowStopwatch) root.Children.Add(StopwatchTile());
        if (s.ShowTimer) root.Children.Add(TimerTile());
        if (s.ShowAlarms) root.Children.Add(AlarmsTile());

        // Side by side the tiles need a common width and sit centred in the common height.
        if (wide)
        {
            foreach (Border tile in root.Children)
            {
                tile.MinWidth = 270;
                ((FrameworkElement)tile.Child).VerticalAlignment = VerticalAlignment.Center;
            }
        }

        var frame = new Border
        {
            Background = StationView.FrameBackground(_theme),
            BorderBrush = _theme.FrameBorder,
            BorderThickness = new Thickness(_theme.FrameBorder is null ? 0 : 1),
            CornerRadius = new CornerRadius(Corner),
            Padding = new Thickness(8),
            MinWidth = 260,
            Child = root,
        };
        if (!wide) frame.Width = StationView.VerticalWidth;
        ShowScaled(frame, s.Size);
        Tick();
    }

    private Border TimeTile()
    {
        var s = ClockSettings.Current;
        var time = Text(56, light: true);
        var seconds = Text(22, muted: true);
        seconds.VerticalAlignment = VerticalAlignment.Bottom;
        seconds.Margin = new Thickness(4, 0, 0, 11);
        var line = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        line.Children.Add(time);
        if (s.ShowSeconds) line.Children.Add(seconds);

        var date = Text(15, align: TextAlignment.Center);
        var week = Text(12, muted: true, align: TextAlignment.Center);
        var holiday = Text(12, muted: true, align: TextAlignment.Center);

        _updates.Add(utc =>
        {
            var now = utc.ToLocalTime();
            time.Text = now.ToString("HH:mm", De);
            seconds.Text = now.ToString("ss", De);
            date.Text = now.ToString(L.T("dddd, d. MMMM", "dddd, d MMMM"), De);

            var (day, name) = Dates.NextHoliday(now);
            week.Text = L.T($"KW {ISOWeek.GetWeekOfYear(now)}", $"Week {ISOWeek.GetWeekOfYear(now)}");
            holiday.Text = day == now.Date ? L.T($"Heute: {name}", $"Today: {name}") : $"{name}: {day.ToString("ddd d. MMM", De)}";
        });

        var panel = new StackPanel();
        panel.Children.Add(line);
        panel.Children.Add(date);
        if (s.ShowCalendar)
        {
            panel.Children.Add(week);
            panel.Children.Add(holiday);
        }
        return Tile(panel);
    }

    private Border ZonesTile()
    {
        var rows = new StackPanel();
        foreach (var zone in ClockSettings.Current.Zones)
        {
            if (!TimeZoneInfo.TryFindSystemTimeZoneById(zone.TimeZone, out var info)) continue;

            var offset = Text(11, muted: true);
            var time = Text(18, align: TextAlignment.Right);
            var name = new StackPanel();
            var label = Text(14);
            label.Text = zone.Name;
            label.MaxWidth = 140;
            label.HorizontalAlignment = HorizontalAlignment.Left; // MaxWidth would otherwise centre it
            label.TextTrimming = TextTrimming.CharacterEllipsis;
            name.Children.Add(label);
            name.Children.Add(offset);

            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            DockPanel.SetDock(time, Dock.Right);
            row.Children.Add(time);
            row.Children.Add(name);
            rows.Children.Add(row);

            _updates.Add(utc =>
            {
                var there = TimeZoneInfo.ConvertTimeFromUtc(utc, info);
                var here = utc.ToLocalTime();
                var difference = info.GetUtcOffset(utc) - TimeZoneInfo.Local.GetUtcOffset(utc);
                var sign = difference < TimeSpan.Zero ? "−" : "+";
                var hours = difference.Duration();
                var text = hours.Minutes == 0 ? $"{sign}{(int)hours.TotalHours} h" : $"{sign}{(int)hours.TotalHours}:{hours.Minutes:00} h";
                var day = there.Date > here.Date ? L.T(" · morgen", " · tomorrow") : there.Date < here.Date ? L.T(" · gestern", " · yesterday") : "";
                var night = there.Hour is < 6 or >= 20 ? "☾" : "☀";
                offset.Text = $"{night} {text}{day}";
                time.Text = there.ToString(ClockSettings.Current.ShowSeconds ? "HH:mm:ss" : "HH:mm", De);
            });
        }
        return Tile(rows);
    }

    private Border CountdownTile()
    {
        var s = ClockSettings.Current;
        // If a place of that country was added, count in its time zone, otherwise in the PC's.
        var place = s.Zones.FirstOrDefault(z => z.Country == s.CountdownCountry);
        var zone = place is not null && TimeZoneInfo.TryFindSystemTimeZoneById(place.TimeZone, out var found)
            ? found
            : TimeZoneInfo.Local;

        var rows = new StackPanel();
        void Add(Func<DateTime, (string Name, TimeSpan? Left)> event_, string greeting)
        {
            var name = Text(13, muted: true);
            var left = Text(15, align: TextAlignment.Right);
            var row = new DockPanel { Margin = new Thickness(0, 1, 0, 1) };
            DockPanel.SetDock(left, Dock.Right);
            row.Children.Add(left);
            row.Children.Add(name);
            rows.Children.Add(row);

            _updates.Add(utc =>
            {
                var (title, remaining) = event_(utc);
                name.Text = title;
                if (remaining is not { } r) left.Text = greeting;
                else if (s.ShowSeconds) left.Text = $"{r.Days} {L.T("T", "d")} {r:hh\\:mm\\:ss}";
                else left.Text = L.T($"{r.Days} T {r.Hours} h {r.Minutes} min", $"{r.Days} d {r.Hours} h {r.Minutes} min");
            });
        }

        if (s.Countdown is Countdown.Christmas or Countdown.Both)
            Add(utc => Dates.Christmas(s.CountdownCountry, zone, utc), L.T("Frohe Weihnachten!", "Merry Christmas!"));
        if (s.Countdown is Countdown.NewYear or Countdown.Both)
            Add(utc => Dates.NewYear(zone, utc), L.T("Prosit Neujahr!", "Happy New Year!"));
        return Tile(rows);
    }

    private Border StopwatchTile()
    {
        var value = Text(24, align: TextAlignment.Center);
        var laps = Text(12, muted: true, align: TextAlignment.Center);
        var watch = Alerts.Stopwatch;
        Button? start = null;

        void Refresh()
        {
            start!.Content = watch.IsRunning ? L.T("Stopp", "Stop") : "Start";
            laps.Text = string.Join("\n", Alerts.Laps.Select((lap, i) => $"{i + 1}.  {Format(lap)}").TakeLast(5));
            laps.Visibility = Alerts.Laps.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            Tick();
        }

        start = Command("Start", () =>
        {
            if (watch.IsRunning) watch.Stop();
            else watch.Start();
            Refresh();
        });
        var lapButton = Command(L.T("Runde", "Lap"), () =>
        {
            if (watch.IsRunning) Alerts.Laps.Add(watch.Elapsed);
            Refresh();
        });
        var reset = Command("Reset", () =>
        {
            watch.Reset();
            Alerts.Laps.Clear();
            Refresh();
        });

        _updates.Add(_ => value.Text = Format(watch.Elapsed));
        start.Content = watch.IsRunning ? L.T("Stopp", "Stop") : "Start";
        laps.Text = string.Join("\n", Alerts.Laps.Select((lap, i) => $"{i + 1}.  {Format(lap)}").TakeLast(5));
        laps.Visibility = Alerts.Laps.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        return Tile(Section(L.T("Stoppuhr", "Stopwatch"), value, Buttons(start, lapButton, reset), laps));

        static string Format(TimeSpan t) => $"{(int)t.TotalHours:00}:{t:mm\\:ss\\.f}";
    }

    private Border TimerTile()
    {
        var value = Text(24, align: TextAlignment.Center);
        Button? start = null;

        void Change(int minutes)
        {
            Alerts.ChangeTimer(minutes);
            Tick();
        }

        start = Command("Start", () =>
        {
            Alerts.ToggleTimer();
            Tick();
        });

        _updates.Add(_ =>
        {
            var left = Alerts.TimerLeft;
            // Round up, so 5:00 stays until a full second has passed.
            var shown = TimeSpan.FromSeconds(Math.Max(0, Math.Ceiling(left.TotalSeconds)));
            value.Text = $"{(int)shown.TotalHours:00}:{shown:mm\\:ss}";
            start.Content = Alerts.TimerRunning ? "Pause" : "Start";
        });

        return Tile(Section("Timer", value, Buttons(
            Command("−5", () => Change(-5)), Command("−1", () => Change(-1)), Command("+1", () => Change(1)), Command("+5", () => Change(5)),
            start, Command("Reset", () => { Alerts.ResetTimer(); Tick(); }))));
    }

    private Border AlarmsTile()
    {
        var rows = new StackPanel();
        foreach (var alarm in ClockSettings.Current.Alarms.OrderBy(a => a.Time))
        {
            var time = Text(18, muted: !alarm.Enabled);
            time.Text = alarm.Time;
            time.Width = 62;
            var kind = Text(12, muted: true);
            kind.Text = alarm.Repeat() + (alarm.Radio is null ? "" : " ♪");
            kind.ToolTip = alarm.Radio?.Name;
            var left = Text(12, muted: true, align: TextAlignment.Right);
            // Filled while the alarm is on. Saving rebuilds the widget.
            var power = Command(alarm.Enabled ? L.T("An", "On") : L.T("Aus", "Off"), () =>
            {
                alarm.Enabled = !alarm.Enabled;
                ClockSettings.Current.Save();
            });
            power.Width = 40;
            power.Margin = new Thickness(8, 1, 0, 1);
            if (alarm.Enabled)
            {
                power.Background = _theme.Text;
                power.Foreground = _theme.Kind == Look.Lcd ? _theme.Tile : _theme.Light ? Brushes.White : _theme.Kind == Look.Glass ? Brushes.Black : _theme.Frame;
            }
            var row = new DockPanel();
            DockPanel.SetDock(time, Dock.Left);
            DockPanel.SetDock(power, Dock.Right);
            DockPanel.SetDock(left, Dock.Right);
            row.Children.Add(time);
            row.Children.Add(power);
            row.Children.Add(left);
            row.Children.Add(kind);
            rows.Children.Add(row);

            _updates.Add(utc =>
            {
                var now = utc.ToLocalTime();
                if (!alarm.Enabled || alarm.NextDue(now) is not { } due)
                {
                    left.Text = "";
                    return;
                }
                // Whole minutes, rounded up.
                var minutes = (int)Math.Ceiling((due - now).TotalMinutes);
                left.Text = minutes < 24 * 60
                    ? $"in {minutes / 60} h {minutes % 60} min"
                    : $"in {minutes / (24 * 60)} {L.T("T", "d")} {minutes / 60 % 24} h";
            });
        }
        if (rows.Children.Count == 0)
        {
            var none = Text(12, muted: true, align: TextAlignment.Center);
            none.Text = L.T("Kein Wecker · Rechtsklick → Einstellungen", "No alarm · right-click → Settings");
            rows.Children.Add(none);
        }
        return Tile(Section(L.T("Wecker", "Alarm"), rows));
    }

    private StackPanel Section(string title, params UIElement[] children)
    {
        var panel = new StackPanel();
        var header = Text(10, muted: true);
        header.Text = title;
        panel.Children.Add(header);
        foreach (var child in children) panel.Children.Add(child);
        return panel;
    }

    private static UniformGrid Buttons(params Button[] buttons)
    {
        var grid = new UniformGrid { Rows = 1, Margin = new Thickness(0, 4, 0, 2) };
        foreach (var button in buttons) grid.Children.Add(button);
        return grid;
    }

    // Flat button in the colours of the look.
    private static readonly ControlTemplate Flat = (ControlTemplate)XamlReader.Parse(
        """
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                         xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
            <Border x:Name="Face" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding Foreground}"
                    BorderThickness="1" CornerRadius="4" Padding="2,3">
                <ContentPresenter HorizontalAlignment="Center"/>
            </Border>
            <ControlTemplate.Triggers>
                <Trigger Property="IsMouseOver" Value="True">
                    <Setter TargetName="Face" Property="Opacity" Value="0.7"/>
                </Trigger>
            </ControlTemplate.Triggers>
        </ControlTemplate>
        """);

    private Button Command(string text, Action action)
    {
        var button = new Button
        {
            Content = text,
            Template = Flat,
            Background = _theme.Tile,
            Foreground = _theme.Text,
            FontFamily = _theme.Font,
            FontSize = 12,
            Margin = new Thickness(2, 0, 2, 0),
            Focusable = false,
        };
        button.Click += (_, _) => action();
        return button;
    }

    private TextBlock Text(double size, bool muted = false, bool light = false,
        TextAlignment align = TextAlignment.Left) => new()
    {
        FontSize = size,
        FontFamily = _theme.Font,
        FontWeight = light && _theme == StationView.Modern ? FontWeights.Light : _theme.Weight,
        Foreground = muted ? _theme.Muted : _theme.Text,
        TextAlignment = align,
        VerticalAlignment = VerticalAlignment.Center,
    };

    private Border Tile(UIElement child) => new()
    {
        Background = _theme.Tile,
        BorderBrush = _theme.Border,
        BorderThickness = new Thickness(_theme.Border is null ? 0 : 1),
        CornerRadius = new CornerRadius(_theme.Corner),
        Padding = new Thickness(10, 8, 10, 8),
        Margin = new Thickness(3),
        Child = child,
    };
}
