using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DesktopWidgets.Weather;

namespace DesktopWidgets;

// A small colour picker in the style of the widgets: a field for saturation and brightness, a bar for the hue.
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
    private readonly Border _preview = new() { Width = 60, Height = 28, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, 10, 0) };
    private readonly TextBox _hex = new() { Width = 90, MaxLength = 7, BorderThickness = new Thickness(0), Background = Brushes.Transparent, VerticalContentAlignment = VerticalAlignment.Center };
    private readonly SolidColorBrush _hue = new(Colors.Red);

    private double _h, _s, _v;
    private bool _busy;

    private ColorPicker(Color start)
    {
        var cards = new Cards(StationSettings.Current.Look);
        var theme = cards.Theme;
        Title = L.T("Grundfarbe wählen", "Pick base colour");
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        // Saturation to the right, brightness upwards.
        _field.Background = _hue;
        _field.CornerRadius = new CornerRadius(theme.Corner);
        _field.Child = new Grid
        {
            Children =
            {
                new Border { Background = new LinearGradientBrush(Colors.White, Color.FromArgb(0, 255, 255, 255), 0) },
                new Border { Background = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, 90) },
                _fieldMarks,
            },
        };
        _bar.CornerRadius = new CornerRadius(theme.Corner);
        _bar.Background = new LinearGradientBrush(
        [
            new GradientStop(Color.FromRgb(255, 0, 0), 0), new GradientStop(Color.FromRgb(255, 255, 0), 1 / 6.0),
            new GradientStop(Color.FromRgb(0, 255, 0), 2 / 6.0), new GradientStop(Color.FromRgb(0, 255, 255), 3 / 6.0),
            new GradientStop(Color.FromRgb(0, 0, 255), 4 / 6.0), new GradientStop(Color.FromRgb(255, 0, 255), 5 / 6.0),
            new GradientStop(Color.FromRgb(255, 0, 0), 1),
        ], 90);
        _bar.Child = _barMarks;
        _barMarks.ClipToBounds = true;

        _fieldMarks.Children.Add(_dot);
        _field.MouseLeftButtonDown += (_, e) => { _field.CaptureMouse(); PickField(e); e.Handled = true; };
        _field.MouseMove += (_, e) => { if (_field.IsMouseCaptured) PickField(e); };
        _field.MouseLeftButtonUp += (_, _) => _field.ReleaseMouseCapture();
        _bar.MouseLeftButtonDown += (_, e) => { _bar.CaptureMouse(); PickBar(e); e.Handled = true; };
        _bar.MouseMove += (_, e) => { if (_bar.IsMouseCaptured) PickBar(e); };
        _bar.MouseLeftButtonUp += (_, _) => _bar.ReleaseMouseCapture();

        _hex.FontFamily = theme.Font;
        _hex.FontSize = 13;
        _hex.Foreground = theme.Text;
        _hex.CaretBrush = theme.Text;
        _hex.SelectionBrush = theme.Muted;
        _hex.TextChanged += (_, _) =>
        {
            if (_busy || !Appearance.TryParse(_hex.Text, out var typed)) return;
            ToHsv(typed, out _h, out _s, out _v);
            Show(false);
        };
        _preview.BorderBrush = theme.Muted;
        _preview.BorderThickness = new Thickness(1);

        Button Make(string text, bool primary)
        {
            var button = cards.Button(text);
            button.Width = 90;
            button.Height = 30;
            button.Margin = new Thickness(6, 0, 0, 0);
            button.Background = primary ? theme.Muted : theme.Tile;
            button.Foreground = primary ? (theme.Light ? Brushes.White : Brushes.Black) : theme.Text;
            button.BorderBrush = theme.Border ?? Brushes.Transparent;
            return button;
        }
        var ok = Make("OK", true);
        ok.Click += (_, _) => DialogResult = true;
        var cancel = Make(L.T("Abbrechen", "Cancel"), false);
        cancel.Click += (_, _) => DialogResult = false;
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) DialogResult = false;
            else if (e.Key == Key.Enter) DialogResult = true;
        };

        var pickers = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
        pickers.Children.Add(_field);
        pickers.Children.Add(_bar);
        var hexBox = new Border
        {
            Background = theme.Tile, BorderBrush = theme.Border, BorderThickness = new Thickness(theme.Border is null ? 0 : 1),
            CornerRadius = new CornerRadius(4), Padding = new Thickness(8, 3, 8, 3), Height = 30, Child = _hex,
        };
        var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        line.Children.Add(_preview);
        line.Children.Add(hexBox);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(cancel);
        buttons.Children.Add(ok);

        var content = new StackPanel { Width = FieldSize + BarWidth + 12 };
        content.Children.Add(cards.Text(L.T("Grundfarbe", "Base colour"), 15));
        content.Children.Add(pickers);
        content.Children.Add(line);
        content.Children.Add(buttons);
        var tile = cards.Tile(content);
        tile.Padding = new Thickness(14);

        // Nearly opaque: there is no blur behind this window to keep it readable.
        var frame = cards.Frame(tile);
        frame.Width = double.NaN;
        var color = ((SolidColorBrush)theme.Frame).Color;
        color.A = Math.Max(color.A, (byte)0xF0);
        frame.Background = new SolidColorBrush(color);
        frame.MouseLeftButtonDown += (_, e) => DragMove();
        Content = frame;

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
