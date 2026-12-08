using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DesktopWidgets;

// Live blur of the wallpaper behind one widget. Only reads from the wallpaper window,
// so whatever draws the desktop (also animated wallpapers) stays untouched.
// Taking that picture is the expensive part, so widgets above each other share one.
public sealed class Backdrop : IDisposable
{
    private static readonly TimeSpan Moving = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan Still = TimeSpan.FromSeconds(2);

    private static readonly DispatcherTimer Timer = new() { Interval = Moving };
    private static readonly List<Backdrop> Active = [];
    // Buffer for the shared picture, as large as the biggest column of widgets.
    private static IntPtr _dc, _dib, _oldDib, _pixels;
    private static int _shotWidth, _shotHeight;

    static Backdrop() => Timer.Tick += (_, _) => Tick();

    private readonly Window _window;
    private readonly Image _image;
    private readonly Func<double> _corner;

    private IntPtr _wallpaper;
    private byte[] _last = [], _current = [], _small = [], _scratch = [];
    private WriteableBitmap? _bitmap;
    private int _width, _height, _factor, _drawnStrength;
    private bool _animated;
    private Rect32 _self;
    private Rect _clip;
    private double _clipCorner;

    public Backdrop(Window window, Image image, Func<double> corner)
    {
        _window = window;
        _image = image;
        _corner = corner;
    }

    // Call after the blur setting changed and once the window exists.
    public void Apply()
    {
        if (Appearance.Blur == 0)
        {
            Dispose();
            _image.Source = null;
            return;
        }
        if (!Active.Contains(this)) Active.Add(this);
        Timer.Start();
        Tick();
    }

    private static void Tick()
    {
        var seen = Active.Where(b => b.Look()).ToList();
        // A still wallpaper needs only an occasional look (e.g. after it was changed or a widget moved).
        // While everything is covered, the pace stays as it was.
        if (seen.Count > 0) Timer.Interval = seen.Any(b => b._animated) ? Moving : Still;

        // One picture per column of widgets: a single one across the whole screen would be mostly waste.
        foreach (var group in seen.GroupBy(b => b._wallpaper))
        {
            List<Backdrop> column = [];
            var right = 0;
            foreach (var widget in group.OrderBy(b => b._self.Left))
            {
                if (column.Count > 0 && widget._self.Left > right + 100)
                {
                    Capture(group.Key, column);
                    column = [];
                }
                right = column.Count == 0 ? widget._self.Right : Math.Max(right, widget._self.Right);
                column.Add(widget);
            }
            Capture(group.Key, column);
        }
    }

    // Is there anything to draw for this widget, and on which wallpaper?
    private bool Look()
    {
        var hwnd = new WindowInteropHelper(_window).Handle;
        if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out _self) || !IsSeen(hwnd, _self)) return false;

        var center = new Point32 { X = (_self.Left + _self.Right) / 2, Y = (_self.Top + _self.Bottom) / 2 };
        if (!Contains(_wallpaper, center)) _wallpaper = FindWallpaper(center, out _animated);
        return _wallpaper != IntPtr.Zero;
    }

    private static void Capture(IntPtr wallpaper, List<Backdrop> widgets)
    {
        var left = widgets.Min(b => b._self.Left);
        var top = widgets.Min(b => b._self.Top);
        AllocateShot(widgets.Max(b => b._self.Right) - left, widgets.Max(b => b._self.Bottom) - top);

        GetWindowRect(wallpaper, out var wall);
        SetViewportOrgEx(_dc, wall.Left - left, wall.Top - top, IntPtr.Zero);
        var ok = PrintWindow(wallpaper, _dc, 2 /* PW_RENDERFULLCONTENT */);
        SetViewportOrgEx(_dc, 0, 0, IntPtr.Zero);
        if (!ok)
        {
            foreach (var widget in widgets) widget._wallpaper = IntPtr.Zero;
            return;
        }
        GdiFlush();
        foreach (var widget in widgets) widget.Draw(widget._self.Left - left, widget._self.Top - top);
    }

    // x, y: where this widget is inside the shared picture.
    private void Draw(int x, int y)
    {
        // The picture is blurred at reduced size: much cheaper and just as soft.
        Allocate(_self.Right - _self.Left, _self.Bottom - _self.Top, Appearance.Blur <= 15 ? 2 : 4);
        for (var row = 0; row < _height; row++)
            Marshal.Copy(_pixels + ((y + row) * _shotWidth + x) * 4, _current, row * _width * 4, _width * 4);

        // Unchanged picture and strength: nothing to redraw.
        if (_image.Source is not null && _drawnStrength == Appearance.Blur && _current.AsSpan().SequenceEqual(_last)) return;
        (_last, _current) = (_current, _last);
        _drawnStrength = Appearance.Blur;

        int w = _bitmap!.PixelWidth, h = _bitmap.PixelHeight;
        Shrink(w, h);
        // Three box blurs come close to a Gaussian. Strength 100 means about 30 screen pixels.
        var radius = Math.Max(1, (int)Math.Round(Appearance.Blur * 0.3 / _factor));
        for (var pass = 0; pass < 3; pass++)
        {
            BoxBlur(_small, _scratch, h, w, 4, w * 4, radius); // rows
            BoxBlur(_scratch, _small, w, h, w * 4, 4, radius); // columns
        }
        _bitmap.WritePixels(new Int32Rect(0, 0, w, h), _small, w * 4, 0);
        _image.Source = _bitmap;
        Clip();
    }

    // Average of each factor x factor block.
    private void Shrink(int w, int h)
    {
        int f = _factor, stride = _width * 4;
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        for (var c = 0; c < 3; c++)
        {
            var sum = 0;
            for (var dy = 0; dy < f; dy++)
            for (var dx = 0; dx < f; dx++)
                sum += _last[Math.Min(y * f + dy, _height - 1) * stride + Math.Min(x * f + dx, _width - 1) * 4 + c];
            _small[(y * w + x) * 4 + c] = (byte)(sum / (f * f));
        }
    }

    // Moving average along lines; the edge pixels are repeated beyond the border.
    private static void BoxBlur(byte[] from, byte[] to, int lines, int length, int step, int lineStep, int radius)
    {
        var window = 2 * radius + 1;
        for (var line = 0; line < lines; line++)
        for (var c = 0; c < 3; c++)
        {
            var start = line * lineStep + c;
            var sum = 0;
            for (var i = -radius; i <= radius; i++) sum += from[start + Math.Clamp(i, 0, length - 1) * step];
            for (var i = 0; i < length; i++)
            {
                to[start + i * step] = (byte)(sum / window);
                sum += from[start + Math.Min(i + radius + 1, length - 1) * step]
                       - from[start + Math.Max(i - radius, 0) * step];
            }
        }
    }

    // Pixels to device independent units, corners rounded like the frame.
    private void Clip()
    {
        var scale = VisualTreeHelper.GetDpi(_window).DpiScaleX;
        var clip = new Rect(0, 0, _width / scale, _height / scale);
        var corner = _corner();
        if (clip == _clip && corner == _clipCorner && _image.Clip is not null) return;

        (_clip, _clipCorner) = (clip, corner);
        _image.Width = clip.Width;
        _image.Height = clip.Height;
        _image.Clip = new RectangleGeometry(clip, corner, corner);
    }

    // Skip the work while other windows cover the widget (games, full screen, lock screen).
    private static bool IsSeen(IntPtr hwnd, Rect32 r)
    {
        int w = r.Right - r.Left, h = r.Bottom - r.Top;
        (int X, int Y)[] points = [(w / 2, h / 2), (w / 5, h / 5), (w * 4 / 5, h / 5), (w / 5, h * 4 / 5), (w * 4 / 5, h * 4 / 5)];
        return points.Any(p => WindowFromPoint(new Point32 { X = r.Left + p.X, Y = r.Top + p.Y }) == hwnd);
    }

    // Wallpaper programs put their window below the desktop (Progman); without one, Windows draws it itself.
    private static IntPtr FindWallpaper(Point32 point, out bool animated)
    {
        var desktop = FindWindow("Progman", null);
        IntPtr program = IntPtr.Zero, windows = IntPtr.Zero;
        EnumChildWindows(desktop, (child, _) =>
        {
            var name = new StringBuilder(128);
            GetClassName(child, name, name.Capacity);
            if (!IsWindowVisible(child) || !Contains(child, point)) return true;
            if (name.ToString() == "WorkerW") windows = child;
            else if (name.ToString() is not ("SHELLDLL_DefView" or "SysListView32" or "SysHeader32")) program = child;
            return program == IntPtr.Zero;
        }, IntPtr.Zero);

        animated = program != IntPtr.Zero;
        return program != IntPtr.Zero ? program : windows != IntPtr.Zero ? windows : desktop;
    }

    private static bool Contains(IntPtr hwnd, Point32 p) =>
        hwnd != IntPtr.Zero && GetWindowRect(hwnd, out var r)
        && p.X >= r.Left && p.X < r.Right && p.Y >= r.Top && p.Y < r.Bottom;

    // Buffers are reused until the size changes.
    private void Allocate(int width, int height, int factor)
    {
        if (_bitmap is not null && width == _width && height == _height && factor == _factor) return;

        (_width, _height, _factor) = (width, height, factor);
        _last = new byte[width * height * 4];
        _current = new byte[width * height * 4];
        int w = (width + factor - 1) / factor, h = (height + factor - 1) / factor;
        _small = new byte[w * h * 4];
        _scratch = new byte[w * h * 4];
        _bitmap = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgr32, null);
        _image.Source = null;
        _image.Clip = null;
    }

    private static void AllocateShot(int width, int height)
    {
        // Only grows, so columns of different size do not reallocate every tick.
        if (_dc != IntPtr.Zero && width <= _shotWidth && height <= _shotHeight) return;

        (width, height) = (Math.Max(width, _shotWidth), Math.Max(height, _shotHeight));
        ReleaseShot();
        (_shotWidth, _shotHeight) = (width, height);
        var info = new BitmapInfoHeader
        {
            Size = Marshal.SizeOf<BitmapInfoHeader>(),
            Width = width,
            Height = -height, // top-down
            Planes = 1,
            BitCount = 32,
        };
        _dc = CreateCompatibleDC(IntPtr.Zero);
        _dib = CreateDIBSection(_dc, ref info, 0, out _pixels, IntPtr.Zero, 0);
        _oldDib = SelectObject(_dc, _dib);
    }

    private static void ReleaseShot()
    {
        if (_dc == IntPtr.Zero) return;
        SelectObject(_dc, _oldDib);
        DeleteObject(_dib);
        DeleteDC(_dc);
        _dc = IntPtr.Zero;
        _shotWidth = _shotHeight = 0;
    }

    public void Dispose()
    {
        Active.Remove(this);
        _bitmap = null;
        _last = _current = _small = _scratch = [];
        if (Active.Count > 0) return;
        Timer.Stop();
        ReleaseShot();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect32 { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point32 { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public int Size, Width, Height;
        public short Planes, BitCount;
        public int Compression, SizeImage, XPelsPerMeter, YPelsPerMeter, ClrUsed, ClrImportant;
    }

    private delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string className, string? windowName);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EnumProc callback, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Rect32 rect);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point32 point);
    [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr hwnd, IntPtr dc, uint flags);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfoHeader info, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern bool SetViewportOrgEx(IntPtr dc, int x, int y, IntPtr previous);
    [DllImport("gdi32.dll")] private static extern bool GdiFlush();
}
