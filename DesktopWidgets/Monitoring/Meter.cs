using System.Windows;
using System.Windows.Media;

namespace DesktopWidgets.Monitoring;

// A bar for the newest value, or a curve of all of them. Drawn by hand, so an update costs next to nothing.
internal sealed class Meter : FrameworkElement
{
    public const int Points = 30; // one minute

    private readonly bool _curve;
    private readonly Brush _fill, _track;
    private readonly Pen _line;
    private IReadOnlyList<double> _values = [];
    private double _max = 100;

    public Meter(bool curve, Brush fill)
    {
        _curve = curve;
        _fill = fill;
        _track = fill.Clone();
        _track.Opacity = 0.18;
        _line = new Pen(fill, 1.2);
        Height = curve ? 26 : 5;
        Margin = new Thickness(0, 3, 0, 5);
    }

    // values: oldest first; max: what fills the meter.
    public void Show(IReadOnlyList<double> values, double max = 100)
    {
        _values = values;
        _max = Math.Max(max, 1e-9);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var (width, height) = (ActualWidth, ActualHeight);
        if (!_curve)
        {
            dc.DrawRoundedRectangle(_track, null, new Rect(0, 0, width, height), 2.5, 2.5);
            if (_values.Count > 0 && _values[^1] > 0)
                dc.DrawRoundedRectangle(_fill, null, new Rect(0, 0, width * Math.Min(1, _values[^1] / _max), height), 2.5, 2.5);
            return;
        }

        dc.DrawRectangle(_track, null, new Rect(0, height - 1, width, 1));
        if (_values.Count < 2) return;
        var line = new StreamGeometry();
        using (var path = line.Open())
        {
            // The newest value sits at the right edge.
            Point At(int i) => new(width * (Points - _values.Count + i) / (Points - 1),
                height - 1 - (height - 2) * Math.Clamp(_values[i] / _max, 0, 1));
            path.BeginFigure(At(0), false, false);
            for (var i = 1; i < _values.Count; i++) path.LineTo(At(i), true, true);
        }
        dc.DrawGeometry(null, _line, line);
    }
}
