using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DesktopWidgets.Weather;

// Own vector icons on a 64x64 canvas. Static images, no animation.
public static class WeatherIcons
{
    // WMO weather codes as used by Open-Meteo.
    public static string Describe(int code) => code switch
    {
        0 => L.T("Klar", "Clear"),
        1 => L.T("Meist klar", "Mostly clear"),
        2 => L.T("Teils bewölkt", "Partly cloudy"),
        3 => L.T("Bedeckt", "Overcast"),
        45 or 48 => L.T("Nebel", "Fog"),
        51 or 53 or 55 => L.T("Nieselregen", "Drizzle"),
        56 or 57 or 66 or 67 => L.T("Gefrierender Regen", "Freezing rain"),
        61 or 63 or 65 => L.T("Regen", "Rain"),
        71 or 73 or 75 or 77 => L.T("Schnee", "Snow"),
        80 or 81 or 82 => L.T("Regenschauer", "Rain showers"),
        85 or 86 => L.T("Schneeschauer", "Snow showers"),
        95 or 96 or 99 => L.T("Gewitter", "Thunderstorm"),
        _ => L.T("Unbekannt", "Unknown"),
    };

    // lineBrush is used for the single-colour style; onLight darkens the colours for light backgrounds.
    public static Image Create(int code, bool day, double size, IconStyle style, Brush lineBrush, bool onLight)
    {
        var painter = new Painter(style == IconStyle.Color ? null : lineBrush, onLight ? 0.65 : 1);
        var drawing = new DrawingGroup();
        // Keeps every icon the same size, whatever it contains.
        drawing.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 64, 64))));

        switch (code)
        {
            case 0 or 1:
                if (day) painter.Sun(drawing, 32, 32, 13, null);
                else painter.Moon(drawing, 32, 32, 18, null);
                break;
            case 2:
                var front = Cloud(-4, 10);
                if (day) painter.Sun(drawing, 43, 21, 9, front);
                else painter.Moon(drawing, 43, 22, 13, front);
                painter.Shape(drawing, "#E3E9F0", front);
                break;
            case 3:
                painter.Shape(drawing, "#B9C4D1", Cloud(0, 3));
                break;
            case 45 or 48:
                painter.Shape(drawing, "#C5CDD8", Cloud(0, -8));
                painter.Line(drawing, "#AEB8C4", 10, 48, 50, 48);
                painter.Line(drawing, "#AEB8C4", 16, 57, 56, 57);
                break;
            case 51 or 53 or 55:
                painter.Shape(drawing, "#B9C4D1", Cloud(0, -6));
                foreach (var x in new[] { 20, 32, 44 }) painter.Line(drawing, "#4CA6FF", x, 49, x - 1, 52);
                break;
            case 56 or 57 or 66 or 67:
                painter.Shape(drawing, "#9FACBD", Cloud(0, -6));
                painter.Line(drawing, "#4CA6FF", 22, 48, 18, 58);
                painter.Flake(drawing, 42, 53);
                break;
            case 61 or 63 or 65 or 80 or 81 or 82:
                painter.Shape(drawing, "#9FACBD", Cloud(0, -6));
                foreach (var x in new[] { 23, 35, 47 }) painter.Line(drawing, "#4CA6FF", x, 48, x - 5, 59);
                break;
            case 71 or 73 or 75 or 77 or 85 or 86:
                painter.Shape(drawing, "#B9C4D1", Cloud(0, -6));
                painter.Flake(drawing, 22, 52);
                painter.Flake(drawing, 42, 55);
                break;
            case 95 or 96 or 99:
                painter.Shape(drawing, "#7F8DA3", Cloud(0, -6));
                painter.Shape(drawing, "#FFC83D", Geometry.Parse("M32,38 L23,52 L31,52 L27,63 L43,46 L34,46 L39,38 Z"));
                break;
        }

        drawing.Freeze();
        return new Image { Source = new DrawingImage(drawing), Width = size, Height = size };
    }

    private static Geometry Cloud(double dx, double dy)
    {
        Geometry shape = new RectangleGeometry(new Rect(10 + dx, 28 + dy, 44, 18), 9, 9);
        shape = Geometry.Combine(shape, new EllipseGeometry(new Point(25 + dx, 29 + dy), 11, 11), GeometryCombineMode.Union, null);
        return Geometry.Combine(shape, new EllipseGeometry(new Point(39 + dx, 27 + dy), 14, 14), GeometryCombineMode.Union, null);
    }

    // mono == null means colour style.
    private sealed class Painter(Brush? mono, double shade)
    {
        private Brush Color(string hex)
        {
            if (mono is not null) return mono;
            var c = (Color)ColorConverter.ConvertFromString(hex);
            return new SolidColorBrush(System.Windows.Media.Color.FromRgb(
                (byte)(c.R * shade), (byte)(c.G * shade), (byte)(c.B * shade)));
        }

        private static Pen Pen(Brush brush, double width) => new(brush, width)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round,
        };

        // Filled in colour style, outlined in line style.
        public void Shape(DrawingGroup target, string hex, Geometry geometry) =>
            target.Children.Add(mono is null
                ? new GeometryDrawing(Color(hex), null, geometry)
                : new GeometryDrawing(null, Pen(mono, 3), geometry));

        public void Line(DrawingGroup target, string hex, double x1, double y1, double x2, double y2) =>
            target.Children.Add(new GeometryDrawing(null, Pen(Color(hex), 3.5),
                new LineGeometry(new Point(x1, y1), new Point(x2, y2))));

        public void Flake(DrawingGroup target, double x, double y)
        {
            for (var i = 0; i < 3; i++)
            {
                var (sin, cos) = Math.SinCos(i * Math.PI / 3);
                Line(target, "#8FD0FF", x - 5 * cos, y - 5 * sin, x + 5 * cos, y + 5 * sin);
            }
        }

        public void Sun(DrawingGroup target, double x, double y, double radius, Geometry? hiddenBehind)
        {
            var rays = new GeometryGroup();
            for (var i = 0; i < 8; i++)
            {
                var (sin, cos) = Math.SinCos(i * Math.PI / 4);
                rays.Children.Add(new LineGeometry(
                    new Point(x + cos * (radius + 5), y + sin * (radius + 5)),
                    new Point(x + cos * (radius + 10), y + sin * (radius + 10))));
            }
            Behind(target, new EllipseGeometry(new Point(x, y), radius, radius), "#FFC83D", hiddenBehind);
            var brush = Color("#FFC83D");
            Add(target, rays.GetWidenedPathGeometry(Pen(brush, 3.5)), brush, hiddenBehind);
        }

        public void Moon(DrawingGroup target, double x, double y, double radius, Geometry? hiddenBehind)
        {
            var moon = Geometry.Combine(
                new EllipseGeometry(new Point(x, y), radius, radius),
                new EllipseGeometry(new Point(x + radius * 0.55, y - radius * 0.4), radius * 0.85, radius * 0.85),
                GeometryCombineMode.Exclude, null);
            Behind(target, moon, "#F5DE8A", hiddenBehind);
        }

        private void Behind(DrawingGroup target, Geometry shape, string hex, Geometry? front)
        {
            if (mono is null) Add(target, shape, Color(hex), front);
            else Add(target, shape.GetWidenedPathGeometry(Pen(mono, 3)), mono, front);
        }

        // Cuts away what the cloud covers (needed for outlines).
        private static void Add(DrawingGroup target, Geometry shape, Brush brush, Geometry? front)
        {
            if (front is not null)
            {
                var margin = Geometry.Combine(front, front.GetWidenedPathGeometry(Pen(Brushes.Black, 5)),
                    GeometryCombineMode.Union, null);
                shape = Geometry.Combine(shape, margin, GeometryCombineMode.Exclude, null);
            }
            target.Children.Add(new GeometryDrawing(brush, null, shape));
        }
    }
}
