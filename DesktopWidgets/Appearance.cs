using System.Globalization;
using System.IO;
using System.Windows.Media;

namespace DesktopWidgets;

// Window background of all widgets.
public static class Appearance
{
    private const int DefaultTint = 80;

    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DesktopWidgets", "appearance.txt");

    private static readonly string AccentPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DesktopWidgets", "accent.txt");

    static Appearance()
    {
        if (File.Exists(AccentPath) && TryParse(File.ReadAllText(AccentPath), out var accent)) Accent = accent;
        if (File.Exists(FilePath) && File.ReadAllText(FilePath).Split(';') is [var blur, var tint]
            && int.TryParse(blur, out var b) && int.TryParse(tint, out var t))
        {
            Blur = Math.Clamp(b, 0, 100);
            Tint = Math.Clamp(t, 0, 100);
        }
    }

    // 0 = clear window, no blur.
    public static int Blur { get; private set; }

    // How much the frame darkens what is behind it.
    public static int Tint { get; private set; } = DefaultTint;

    // The base colour of all widgets; null keeps each look as designed.
    public static Color? Accent { get; private set; }

    public static event Action? Changed;

    public static void SetAccent(Color? color)
    {
        if (color == Accent) return;
        Accent = color;
        Directory.CreateDirectory(Path.GetDirectoryName(AccentPath)!);
        if (color is { } c) File.WriteAllText(AccentPath, Hex(c));
        else File.Delete(AccentPath);
        Changed?.Invoke();
    }

    public static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    // "#RRGGBB", "RRGGBB" or the short "#RGB".
    public static bool TryParse(string? text, out Color color)
    {
        color = default;
        var hex = (text ?? "").Trim().TrimStart('#');
        if (hex.Length == 3) hex = string.Concat(hex.Select(c => $"{c}{c}"));
        if (hex.Length != 6 || !int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb)) return false;
        color = Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        return true;
    }

    public static void Set(int blur, int tint)
    {
        Blur = blur;
        Tint = tint;
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, $"{blur};{tint}");
        Changed?.Invoke();
    }

    // The frame colour of a look with the chosen strength; the default keeps the look as designed.
    public static Brush Frame(Color color)
    {
        // Never fully transparent: such pixels would not receive mouse clicks.
        color.A = (byte)Math.Clamp(color.A * Tint / DefaultTint, 1, 255);
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
