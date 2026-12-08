using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DesktopWidgets.Weather;

// Calculated locally from the mean lunar cycle (accurate to within about a day).
public static class MoonPhase
{
    private const double Cycle = 29.530588853;
    private static readonly DateTime KnownNewMoon = new(2000, 1, 6, 18, 14, 0, DateTimeKind.Utc);

    // 0 = new moon, 0.5 = full moon.
    public static double Fraction(DateTime utc) => (utc - KnownNewMoon).TotalDays % Cycle / Cycle;

    public static double Illumination(double fraction) => (1 - Math.Cos(2 * Math.PI * fraction)) / 2;

    public static string Name(double fraction) => ((int)Math.Floor(fraction * 8 + 0.5) % 8) switch
    {
        0 => L.T("Neumond", "New moon"),
        1 => L.T("Zunehmende Sichel", "Waxing crescent"),
        2 => L.T("Erstes Viertel", "First quarter"),
        3 => L.T("Zunehmender Mond", "Waxing gibbous"),
        4 => L.T("Vollmond", "Full moon"),
        5 => L.T("Abnehmender Mond", "Waning gibbous"),
        6 => L.T("Letztes Viertel", "Last quarter"),
        _ => L.T("Abnehmende Sichel", "Waning crescent"),
    };

    // Next time the cycle reaches the target (0 = new moon, 0.5 = full moon).
    public static DateTime Next(DateTime utc, double target) =>
        utc.AddDays((target - Fraction(utc) + 1) % 1 * Cycle);

    public static Image Icon(double fraction, bool southern, double size, Brush dark, Brush lit, Brush outline)
    {
        const double r = 28;
        var rx = r * Math.Abs(Math.Cos(2 * Math.PI * fraction));
        var waxing = fraction < 0.5;
        // Right limb from top to bottom, then back along the terminator.
        var crescent = waxing ? fraction < 0.25 : fraction > 0.75;
        var shape = Geometry.Parse(FormattableString.Invariant(
            $"M32,4 A{r},{r} 0 0 1 32,60 A{rx},{r} 0 0 {(crescent ? 0 : 1)} 32,4 Z")).Clone();
        // Waning moons are lit on the left; south of the equator everything is mirrored.
        if (waxing == southern) shape.Transform = new ScaleTransform(-1, 1, 32, 32);

        var drawing = new DrawingGroup();
        drawing.Children.Add(new GeometryDrawing(dark, new Pen(outline, 2), new EllipseGeometry(new Point(32, 32), r, r)));
        drawing.Children.Add(new GeometryDrawing(lit, null, shape));
        drawing.Freeze();
        return new Image { Source = new DrawingImage(drawing), Width = size, Height = size };
    }
}
