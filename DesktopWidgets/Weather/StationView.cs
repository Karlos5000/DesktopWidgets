using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace DesktopWidgets.Weather;

// Builds the widget content. One layout for both looks, only the theme differs.
public class StationView
{
    internal record Theme(Brush Frame, Brush Tile, Brush Text, Brush Muted, Brush Footer, FontFamily Font,
        FontWeight Weight, double Corner, Brush? Border, Look Kind, bool Light, Brush? FrameBorder = null, Color? FrameTop = null);

    private static Brush Hex(string hex)
    {
        var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        brush.Freeze();
        return brush;
    }

    internal static readonly Theme Modern = new(
        Hex("#CC1E1E1E"), Hex("#18FFFFFF"), Brushes.White, Hex("#B3FFFFFF"), Hex("#80FFFFFF"),
        new FontFamily("Segoe UI"), FontWeights.Normal, 10, null, Look.Modern, false);

    internal static readonly Theme Lcd = new(
        Hex("#F22B2F2C"), Hex("#FFB4C4A4"), Hex("#FF17211A"), Hex("#FF41503F"), Hex("#FF9AA692"),
        new FontFamily("Cascadia Mono, Consolas"), FontWeights.SemiBold, 3, Hex("#FF6E7C66"), Look.Lcd, true);

    // Smoked glass: see-through, a lighter top, a bright edge. The blur behind it does the rest.
    internal static readonly Theme Glass = new(
        Hex("#660E1420"), Gradient("#2EFFFFFF", "#0AFFFFFF", 90), Brushes.White, Hex("#D0FFFFFF"), Hex("#99FFFFFF"),
        new FontFamily("Segoe UI Variable Display, Segoe UI"), FontWeights.Normal, 14, Hex("#38FFFFFF"), Look.Glass, false,
        Gradient("#B0FFFFFF", "#18FFFFFF", 45), (Color)ColorConverter.ConvertFromString("#702A3550"));

    private static Brush Gradient(string from, string to, double angle)
    {
        var brush = new LinearGradientBrush((Color)ColorConverter.ConvertFromString(from),
            (Color)ColorConverter.ConvertFromString(to), angle);
        brush.Freeze();
        return brush;
    }

    internal static Theme ThemeFor(Look look)
    {
        var theme = look switch { Look.Lcd => Lcd, Look.Glass => Glass, _ => Modern };
        return Appearance.Accent is { } accent ? Tinted(theme, accent) : theme;
    }

    private static Color Mix(Color a, Color b, double toB, byte alpha = 255) => Color.FromArgb(alpha,
        (byte)Math.Round(a.R + (b.R - a.R) * toB), (byte)Math.Round(a.G + (b.G - a.G) * toB), (byte)Math.Round(a.B + (b.B - a.B) * toB));

    private static Brush Solid(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    // The same look in the chosen colour. Text turns dark on a light colour.
    private static Theme Tinted(Theme theme, Color accent)
    {
        var white = Colors.White;
        var black = Colors.Black;
        if (theme.Kind == Look.Lcd)
        {
            return theme with
            {
                Frame = Solid(Mix(accent, black, 0.35, 0xF2)),
                Tile = Solid(Mix(accent, white, 0.6)),
                Text = Solid(Mix(accent, black, 0.85)),
                Muted = Solid(Mix(accent, black, 0.6)),
                Footer = Solid(Mix(accent, white, 0.35)),
                Border = Solid(Mix(accent, black, 0.4)),
            };
        }

        var light = (0.299 * accent.R + 0.587 * accent.G + 0.114 * accent.B) / 255 > 0.6;
        var alpha = ((SolidColorBrush)theme.Frame).Color.A;
        var glass = theme.Kind == Look.Glass;
        return theme with
        {
            Light = light,
            Frame = Solid(Color.FromArgb(alpha, accent.R, accent.G, accent.B)),
            FrameTop = glass ? Mix(accent, white, 0.2, 0x70) : null,
            Tile = glass
                ? (light ? Gradient("#26000000", "#08000000", 90) : theme.Tile)
                : Hex(light ? "#14000000" : "#18FFFFFF"),
            Text = light ? Hex("#FF111111") : Brushes.White,
            Muted = Hex(light ? "#B3000000" : glass ? "#D0FFFFFF" : "#B3FFFFFF"),
            Footer = Hex(light ? "#80000000" : glass ? "#99FFFFFF" : "#80FFFFFF"),
            Border = glass ? Hex(light ? "#38000000" : "#38FFFFFF") : null,
            FrameBorder = glass ? (light ? Hex("#50000000") : theme.FrameBorder) : null,
        };
    }

    // Corner of the window frame, also what the blur behind it is cut to.
    internal static double FrameCorner(Look look) => look switch { Look.Lcd => 7, Look.Glass => 18, _ => 14 };

    internal static Brush FrameBackground(Theme theme)
    {
        var color = ((SolidColorBrush)theme.Frame).Color;
        if (theme.FrameTop is not { } top) return Appearance.Frame(color);
        var brush = new LinearGradientBrush(((SolidColorBrush)Appearance.Frame(top)).Color,
            ((SolidColorBrush)Appearance.Frame(color)).Color, 90);
        brush.Freeze();
        return brush;
    }

    internal const double VerticalWidth = 316;

    private static readonly CultureInfo De = L.Culture;

    private readonly StationSettings _settings;
    private readonly Theme _theme;
    private readonly bool _wide;

    private StationView(StationSettings settings)
    {
        _settings = settings;
        _theme = ThemeFor(settings.Look);
        _wide = settings.Layout == Layout.Horizontal;
    }

    public static FrameworkElement Build(StationSettings settings, Forecast? forecast, Air? air,
        IReadOnlyList<Warning> warnings, string status) =>
        new StationView(settings).BuildView(forecast, air, warnings, status);

    private FrameworkElement BuildView(Forecast? forecast, Air? air, IReadOnlyList<Warning> warnings, string status)
    {
        var root = new StackPanel();

        var active = warnings.Where(w => w.End > DateTime.Now)
            .OrderByDescending(w => w.Level).ThenBy(w => w.Start).ToList();
        if (_settings.ShowWarnings && active.Count > 0) root.Children.Add(WarningBlock(active));

        if (forecast is null)
        {
            root.Children.Add(Tile(Text(L.T("Wetter wird geladen …", "Loading weather …"), 15)));
        }
        else
        {
            var top = new StackPanel { Orientation = _wide ? Orientation.Horizontal : Orientation.Vertical };
            top.Children.Add(NowBlock(forecast.Now));
            if (_settings.ShowStation) top.Children.Add(StationBlock(forecast.Now));
            if (_settings.ShowSun) top.Children.Add(SunBlock(forecast));
            if (_settings.ShowMoon) top.Children.Add(MoonBlock());
            if (_settings.ShowAir) top.Children.Add(AirBlock(air));
            root.Children.Add(top);

            if (_settings.ShowHourly) root.Children.Add(HourlyBlock(forecast.Hours));
            root.Children.Add(DaysBlock(forecast.Days.Take(_settings.Days).ToList()));
        }

        var footer = Text(status, 10);
        footer.Foreground = _theme.Footer;
        footer.Margin = new Thickness(6, 4, 6, 0);
        // Must not widen the widget in the horizontal layout.
        footer.TextWrapping = TextWrapping.Wrap;
        root.Children.Add(footer);

        var frame = new Border
        {
            Background = FrameBackground(_theme),
            BorderBrush = _theme.FrameBorder,
            BorderThickness = new Thickness(_theme.FrameBorder is null ? 0 : 1),
            CornerRadius = new CornerRadius(_theme.Corner + 4),
            Padding = new Thickness(8),
            Child = root,
        };
        // Vertical: fixed width. Horizontal: as wide as the content needs.
        if (!_wide) frame.Width = VerticalWidth;
        return frame;
    }

    // One line in the warning colour of the strongest warning, so the widget grows as little
    // as possible. All warnings with their details are in the tooltip.
    private FrameworkElement WarningBlock(IReadOnlyList<Warning> warnings)
    {
        var first = warnings[0];
        var color = first.Level >= 3 ? Hex("#FFC62828") : first.Level == 2 ? Hex("#FFF57C00") : Hex("#FFFFD600");
        var text = first.Level >= 3 ? Brushes.White : Brushes.Black;

        string When(DateTime t) => t.Date == DateTime.Today ? $"{t:HH:mm}" : t.ToString("ddd HH:mm", De);
        var time = first.Start > DateTime.Now ? L.T($"ab {When(first.Start)}", $"from {When(first.Start)}")
            : first.End == DateTime.MaxValue ? ""
            : L.T($"bis {When(first.End)}", $"until {When(first.End)}");
        if (warnings.Count > 1) time += $" · +{warnings.Count - 1}";

        var title = Text($"⚠ {first.Title}", 13);
        var when = Text(time, 11);
        title.Foreground = when.Foreground = text;
        title.FontWeight = FontWeights.SemiBold;
        title.Margin = new Thickness(0, 0, 8, 0);

        var line = new WrapPanel();
        line.Children.Add(title);
        line.Children.Add(when);
        var tile = Tile(line, minWidth: 190);
        tile.Background = color;
        tile.Padding = new Thickness(10, 4, 10, 4);
        if (_wide) tile.HorizontalAlignment = HorizontalAlignment.Left;

        var details = warnings.Select(w =>
            $"{w.Title}\n{w.Start.ToString("ddd d.M. HH:mm", De)}" +
            (w.End == DateTime.MaxValue ? "" : $" – {w.End.ToString("ddd d.M. HH:mm", De)}") +
            (w.Text == "" ? "" : $"\n{w.Text}"));
        var source = _settings.Country == "DE" ? "DWD (Bright Sky)" : "GeoSphere Austria";
        tile.ToolTip = new TextBlock
        {
            Text = L.T($"{string.Join("\n\n", details)}\n\nQuelle: {source}", $"{string.Join("\n\n", details)}\n\nSource: {source}"),
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 320,
        };
        return tile;
    }

    private FrameworkElement NowBlock(Current now)
    {
        var line = Row(Icon(now.Code, now.IsDay, 64), Text($"{Format(now.Temp)}°", 46, light: true));
        line.HorizontalAlignment = HorizontalAlignment.Center;
        return Tile(Column(
            Text(_settings.Place, 12, muted: true),
            line,
            Text(WeatherIcons.Describe(now.Code), 14, align: TextAlignment.Center),
            Text(L.T($"Gefühlt {Format(now.Feels)}°", $"Feels like {Format(now.Feels)}°"), 12, muted: true, align: TextAlignment.Center)), minWidth: 190);
    }

    private FrameworkElement StationBlock(Current now)
    {
        var trend = now.PressureChange3h switch
        {
            null => "",
            > 1 => " ↗",
            < -1 => " ↘",
            _ => " →",
        };
        return Tile(Pairs(2,
            (L.T("Feuchte", "Humidity"), $"{Format(now.Humidity)} %"),
            (L.T("Taupunkt", "Dew point"), $"{Format(now.DewPoint)}°"),
            (L.T("Luftdruck", "Pressure"), $"{Format(now.Pressure)} hPa{trend}"),
            ("Wind", $"{Format(now.Wind)} km/h"),
            (L.T("Böen", "Gusts"), $"{Format(now.Gusts)} km/h"),
            (L.T("Windrichtung", "Wind direction"), Compass(now.WindDirection))), minWidth: 230);
    }

    private FrameworkElement SunBlock(Forecast forecast)
    {
        var today = forecast.Days[0];
        return Tile(Pairs(_wide ? 1 : 3,
            (L.T("Aufgang", "Sunrise"), today.Sunrise?.ToString("HH:mm") ?? "–"),
            (L.T("Untergang", "Sunset"), today.Sunset?.ToString("HH:mm") ?? "–"),
            (L.T("UV jetzt/max", "UV now/max"), $"{Format(forecast.Now.Uv)} / {Format(today.UvMax)}")), minWidth: 110);
    }

    private FrameworkElement MoonBlock()
    {
        var now = DateTime.UtcNow;
        var phase = MoonPhase.Fraction(now);
        var color = _settings.Icons == IconStyle.Color;
        var lit = !color ? _theme.Text : _theme.Kind == Look.Lcd ? Hex("#FF8A7B3A") : _theme.Light ? Hex("#FF8A7B3A") : Hex("#FFF5DE8A");
        var dark = !color ? Brushes.Transparent : _theme.Kind == Look.Lcd ? Hex("#FF8E9A86") : _theme.Light ? Hex("#FF9AA3B0") : Hex("#FF4A5568");
        var icon = MoonPhase.Icon(phase, _settings.Latitude < 0, 56, dark, lit, color ? dark : _theme.Text);
        icon.Margin = new Thickness(0, 2, 0, 4);

        string Date(double target) => MoonPhase.Next(now, target).ToLocalTime().ToString(L.T("d. MMM", "d MMM"), De);

        return Tile(Column(
            icon,
            Text(MoonPhase.Name(phase), 12, align: TextAlignment.Center),
            Text(L.T($"{Format(MoonPhase.Illumination(phase) * 100)} % beleuchtet", $"{Format(MoonPhase.Illumination(phase) * 100)} % lit"), 10, muted: true, align: TextAlignment.Center),
            Text(L.T($"Vollmond {Date(0.5)}", $"Full moon {Date(0.5)}"), 10, muted: true, align: TextAlignment.Center),
            Text(L.T($"Neumond {Date(0)}", $"New moon {Date(0)}"), 10, muted: true, align: TextAlignment.Center)), minWidth: 140);
    }

    private FrameworkElement AirBlock(Air? air)
    {
        if (air is null) return Tile(Text(L.T("Luftdaten fehlen", "No air data"), 12, muted: true), minWidth: 150);

        // European Air Quality Index bands.
        var quality = air.Aqi switch
        {
            null => "–",
            <= 20 => L.T("Gut", "Good"),
            <= 40 => L.T("Ok", "Fair"),
            <= 60 => L.T("Mäßig", "Moderate"),
            <= 80 => L.T("Schlecht", "Poor"),
            <= 100 => L.T("Sehr schlecht", "Very poor"),
            _ => L.T("Extrem", "Extreme"),
        };

        var known = air.Pollen.Where(p => p.Value is not null).ToList();
        var active = known.Where(p => p.Value >= 1).OrderByDescending(p => p.Value).ToList();
        var pollen = known.Count == 0 ? L.T("keine Daten", "no data")
            : active.Count == 0 ? L.T("keine Belastung", "none")
            : string.Join("\n", active.Select(p => $"{p.Name} {Format(p.Value)}/m³"));

        return Tile(Pairs(1,
            (L.T("Luftqualität", "Air quality"), $"{quality} ({Format(air.Aqi)})"),
            (L.T("PM2,5 / PM10", "PM2.5 / PM10"), $"{Format(air.Pm25)} / {Format(air.Pm10)}"),
            (L.T("Pollen", "Pollen"), pollen)), minWidth: 150);
    }

    // Every third hour of the next 24.
    private FrameworkElement HourlyBlock(IReadOnlyList<Hour> hours)
    {
        var cells = new UniformGrid { Rows = 1 };
        for (var i = 3; i <= 24 && i < hours.Count; i += 3)
        {
            var hour = hours[i];
            cells.Children.Add(Column(
                Text($"{hour.Time:HH}h", 11, muted: true, align: TextAlignment.Center),
                Icon(hour.Code, hour.IsDay, _wide ? 34 : 28),
                Text($"{Format(hour.Temp)}°", 14, align: TextAlignment.Center),
                Text($"{Format(hour.Rain)}%", 10, muted: true, align: TextAlignment.Center)));
        }
        return Tile(cells);
    }

    private FrameworkElement DaysBlock(IReadOnlyList<Day> days)
    {
        string Name(Day day) => day == days[0] ? L.T("Heute", "Today") : day.Date.ToString(L.T("ddd d.", "ddd d"), De);

        if (_wide)
        {
            var columns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            foreach (var day in days)
            {
                var column = Column(
                    Text(Name(day), 12, muted: true, align: TextAlignment.Center),
                    Icon(day.Code, true, 36),
                    Text($"{Format(day.Max)}°", 15, align: TextAlignment.Center),
                    Text($"{Format(day.Min)}°", 13, muted: true, align: TextAlignment.Center),
                    Text($"{Format(day.Rain)}%", 10, muted: true, align: TextAlignment.Center));
                column.Width = 58;
                columns.Children.Add(column);
            }
            return Tile(columns);
        }

        var rows = new StackPanel();
        foreach (var day in days)
        {
            var row = new Grid();
            foreach (var width in new[] { 80, 40, 50, 50, 50 })
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width) });
            FrameworkElement[] parts =
            [
                Text(Name(day), 13),
                Icon(day.Code, true, 28),
                Text($"{Format(day.Max)}°", 14, align: TextAlignment.Right),
                Text($"{Format(day.Min)}°", 14, muted: true, align: TextAlignment.Right),
                Text($"{Format(day.Rain)}%", 11, muted: true, align: TextAlignment.Right),
            ];
            for (var i = 0; i < parts.Length; i++)
            {
                Grid.SetColumn(parts[i], i);
                row.Children.Add(parts[i]);
            }
            rows.Children.Add(row);
        }
        return Tile(rows);
    }

    private static string Format(double? value) =>
        value is { } v ? Math.Round(v, MidpointRounding.AwayFromZero).ToString("0", De) : "–";

    private static string Compass(double? degrees) => degrees is { } d
        ? new[] { "N", L.T("NO", "NE"), L.T("O", "E"), L.T("SO", "SE"), "S", "SW", "W", "NW" }[(int)Math.Round(d / 45) % 8]
        : "–";

    private Image Icon(int code, bool day, double size) =>
        WeatherIcons.Create(code, day, size, _settings.Icons, _theme.Text, onLight: _theme.Light);

    private TextBlock Text(string text, double size, bool muted = false,
        TextAlignment align = TextAlignment.Left, bool light = false) => new()
    {
        Text = text,
        FontSize = size,
        FontFamily = _theme.Font,
        FontWeight = light && _theme.Kind != Look.Lcd ? FontWeights.Light : _theme.Weight,
        Foreground = muted ? _theme.Muted : _theme.Text,
        TextAlignment = align,
        VerticalAlignment = VerticalAlignment.Center,
    };

    private Border Tile(UIElement child, double minWidth = 0) => new()
    {
        Background = _theme.Tile,
        BorderBrush = _theme.Border,
        BorderThickness = new Thickness(_theme.Border is null ? 0 : 1),
        CornerRadius = new CornerRadius(_theme.Corner),
        Padding = new Thickness(10, 8, 10, 8),
        Margin = new Thickness(3),
        MinWidth = _wide ? minWidth : 0,
        Child = child,
    };

    // Label above value, arranged in a grid with the given number of columns.
    private UniformGrid Pairs(int columns, params (string Label, string Value)[] pairs)
    {
        var grid = new UniformGrid { Columns = columns, VerticalAlignment = VerticalAlignment.Center };
        foreach (var (label, value) in pairs)
        {
            var cell = Column(Text(label, 10, muted: true), Text(value, 14));
            cell.Margin = new Thickness(0, 2, 6, 2);
            grid.Children.Add(cell);
        }
        return grid;
    }

    private static StackPanel Column(params UIElement[] children) => Stack(Orientation.Vertical, children);

    private static StackPanel Row(params UIElement[] children) => Stack(Orientation.Horizontal, children);

    private static StackPanel Stack(Orientation orientation, UIElement[] children)
    {
        var panel = new StackPanel { Orientation = orientation };
        foreach (var child in children) panel.Children.Add(child);
        return panel;
    }
}
