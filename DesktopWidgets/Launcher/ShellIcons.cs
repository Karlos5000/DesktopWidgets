using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace DesktopWidgets.Launcher;

// The icons Explorer shows, in a size that stays sharp. Works for files, shortcuts, folders and installed apps.
internal static class ShellIcons
{
    private static readonly Dictionary<string, BitmapSource?> Known = new(StringComparer.OrdinalIgnoreCase);

    public static BitmapSource? Get(string target)
    {
        if (Known.TryGetValue(target, out var icon)) return icon;
        icon = Load(target);
        if (icon is not null) Known[target] = icon; // a missing one may appear later
        return icon;
    }

    private static BitmapSource? Load(string target)
    {
        var id = typeof(IImageFactory).GUID;
        if (SHCreateItemFromParsingName(target, IntPtr.Zero, ref id, out var factory) != 0 || factory is null) return null;
        try
        {
            if (factory.GetImage(new Size32 { Width = 64, Height = 64 }, 4 /* icon only */, out var bitmap) != 0) return null;
            try
            {
                var source = Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                source.Freeze();
                return source;
            }
            finally
            {
                DeleteObject(bitmap);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(factory);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Size32 { public int Width, Height; }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IImageFactory
    {
        [PreserveSig] int GetImage(Size32 size, int flags, out IntPtr bitmap);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHCreateItemFromParsingName(string path, IntPtr context, ref Guid id, out IImageFactory? factory);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr handle);
}
