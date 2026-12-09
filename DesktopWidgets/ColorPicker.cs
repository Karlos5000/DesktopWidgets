using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DesktopWidgets;

// A small colour picker: a field for saturation and brightness, a bar for the hue.
public sealed class ColorPicker : Window
{
    private const double FieldSize = 220, BarWidth = 24;

    private readonly Border _field = new() { Width = FieldSize, Height = FieldSize, ClipToBounds = true, Cursor = Cursors.Cross };
    private readonly Border _bar = new() { Width = BarWidth, Height = FieldSize, Margin = new Thickness(12, 0, 0, 0), Cursor = Cursors.Hand };
    private readonly Canvas _fieldMarks = new(), _barMarks = new();
    private readonly System.Windows.Shapes.Ellipse _dot = new()
    {
        Width = 14, Height = 14, Stroke = Brushes.White, StrokeThickness = 2, IsHitTestVisible = false,
        Effect = new System.Windows.Media.Effects.DropShadowEffect { ShadowDepth = 0, BlurRadius = 3, Opacity = 1 },
    };
    private readonly Border _preview = new() { Height = 28, CornerRadius = new CornerRadius(4), BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1) };
    private readonly TextBox _hex = new() { Width = 90, MaxLength = 7, VerticalContentAlignment = VerticalAlignment.Center };
    private readonly SolidColorBrush _hue = new(Colors.Red);

    private double _h, _s, _v;
    private bool _busy;

    private ColorPicker(Color start)
    {
        Title = L.T("Grundfarbe wählen", "Pick base colour");
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
#pragma warning disable WPF0001
        ThemeMode = ThemeMode.System;
#pragma warning restore WPF0001

        // Saturation to the right, brightness upwards.
        _field.Background = _hue;
        _field.Child = new Grid
        {
            Children =
            {
                new Border { Background = new LinearGradientBrush(Colors.White, Color.FromArgb(0, 255, 255, 255), 0) },
                new Border { Background = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, 90) },
                _fieldMarks,
            },
        };
        _bar.Background = new LinearGradientBrush(
        [
            new GradientStop(Color.FromRgb(255, 0, 0), 0), new GradientStop(Color.FromRgb(255, 255, 0), 1 / 6.0),
            new GradientStop(Color.FromRgb(0, 255, 0), 2 / 6.0), new GradientStop(Color.FromRgb(0, 255, 255), 3 / 6.0),
            new GradientStop(Color.FromRgb(0, 0, 255), 4 / 6.0), new GradientStop(Color.FromRgb(255, 0, 255), 5 / 6.0),
            new GradientStop(Color.FromRgb(255, 0, 0), 1),
        ], 90);
        _bar.Child = _barMarks;

        _fieldMarks.Children.Add(_dot);
        _field.MouseDown += (_, e) => { _field.CaptureMouse(); PickField(e); };
        _field.MouseMove += (_, e) => { if (_field.IsMouseCaptured) PickField(e); };
        _field.MouseUp += (_, _) => _field.ReleaseMouseCapture();
        _bar.MouseDown += (_, e) => { _bar.CaptureMouse(); PickBar(e); };
        _bar.MouseMove += (_, e) => { if (_bar.IsMouseCaptured) PickBar(e); };
        _bar.MouseUp += (_, _) => _bar.ReleaseMouseCapture();

        _hex.TextChanged += (_, _) =>
        {
            if (_busy || !Appearance.TryParse(_hex.Text, out var typed)) return;
            ToHsv(typed, out _h, out _s, out _v);
            Show(false);
        };

        var ok = new Button { Content = "OK", IsDefault = true, Padding = new Thickness(24, 4, 24, 4), Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = L.T("Abbrechen", "Cancel"), IsCancel = true, Padding = new Thickness(16, 4, 16, 4) };
        ok.Click += (_, _) => DialogResult = true;

        var pickers = new StackPanel { Orientation = Orientation.Horizontal };
        pickers.Children.Add(_field);
        pickers.Children.Add(_bar);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        _preview.Width = 60;
        _preview.Margin = new Thickness(0, 0, 10, 0);
        line.Children.Add(_preview);
        line.Children.Add(_hex);

        Content = new StackPanel { Margin = new Thickness(16), Children = { pickers, line, buttons } };

        ToHsv(start, out _h, out _s, out _v);
        Show(true);
    }

    // The colour picked, or null if the dialog was cancelled.
    public static Color? Ask(Window owner, Color start)
    {
        var dialog = new ColorPicker(start) { Owner = owner };
        return dialog.ShowDialog() == true ? dialog.Current : null;
    }

    private Color Current => FromHsv(_h, _s, _v);

    private void PickField(MouseEventArgs e)
    {
        var p = e.GetPosition(_field);
        _s = Math.Clamp(p.X / FieldSize, 0, 1);
        _v = 1 - Math.Clamp(p.Y / FieldSize, 0, 1);
        Show(true);
    }

    private void PickBar(MouseEventArgs e)
    {
        _h = Math.Clamp(e.GetPosition(_bar).Y / FieldSize, 0, 0.9999) * 360;
        Show(true);
    }

    private void Show(bool writeHex)
    {
        _hue.Color = FromHsv(_h, 1, 1);
        _preview.Background = new SolidColorBrush(Current);
        Canvas.SetLeft(_dot, _s * FieldSize - 7);
        Canvas.SetTop(_dot, (1 - _v) * FieldSize - 7);
        _barMarks.Children.Clear();
        var y = _h / 360 * FieldSize;
        _barMarks.Children.Add(new System.Windows.Shapes.Rectangle { Width = BarWidth, Height = 3, Fill = Brushes.White, Stroke = Brushes.Black, StrokeThickness = 1, Margin = new Thickness(0, y - 1.5, 0, 0) });
        if (!writeHex) return;
        _busy = true;
        _hex.Text = Appearance.Hex(Current);
        _busy = false;
    }

    private static Color FromHsv(double h, double s, double v)
    {
        var c = v * s;
        var x = c * (1 - Math.Abs(h / 60 % 2 - 1));
        var m = v - c;
        var (r, g, b) = (int)(h / 60) switch
        {
            0 => (c, x, 0.0), 1 => (x, c, 0.0), 2 => (0.0, c, x), 3 => (0.0, x, c), 4 => (x, 0.0, c), _ => (c, 0.0, x),
        };
        return Color.FromRgb((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
    }

    private static void ToHsv(Color color, out double h, out double s, out double v)
    {
        double r = color.R / 255.0, g = color.G / 255.0, b = color.B / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var d = max - Math.Min(r, Math.Min(g, b));
        h = d == 0 ? 0 : max == r ? 60 * ((g - b) / d % 6) : max == g ? 60 * ((b - r) / d + 2) : 60 * ((r - g) / d + 4);
        if (h < 0) h += 360;
        s = max == 0 ? 0 : d / max;
        v = max;
    }
}
