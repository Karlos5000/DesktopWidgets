using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;

namespace DesktopWidgets;

// Shared widget behaviour: borderless, draggable, remembers its position, survives Win+D.
public class WidgetWindow : Window
{
    // The file's existence is the setting: widgets cannot be dragged while it is there.
    private static readonly string LockFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DesktopWidgets", "locked");

    public static bool Locked
    {
        get => File.Exists(LockFile);
        set
        {
            if (!value)
            {
                File.Delete(LockFile);
                return;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(LockFile)!);
            File.WriteAllText(LockFile, "");
        }
    }

    private static readonly ControlTemplate BackdropTemplate = (ControlTemplate)XamlReader.Parse(
        """
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                         xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Window">
            <Grid>
                <!-- In a Canvas, so the picture never influences the window size. -->
                <Canvas><Image x:Name="Blur" Stretch="Fill"/></Canvas>
                <ContentPresenter/>
            </Grid>
        </ControlTemplate>
        """);

    private Backdrop? _backdrop;
    private double _scale = 1;

    // Text, icons and buttons grow or shrink together and stay sharp.
    protected void ShowScaled(FrameworkElement view, int percent)
    {
        _scale = Math.Clamp(percent, 50, 150) / 100.0;
        view.LayoutTransform = new ScaleTransform(_scale, _scale);
        Content = view;
    }

    // Corner radius of the frame the subclass draws.
    protected virtual double Corner => 12;

    private readonly string _positionFile;
    private double _wantedTop; // where the user put it
    private readonly double _defaultTop;
    private readonly double _defaultRight;

    protected WidgetWindow(string positionName, double defaultTop, double defaultRight = 24)
    {
        _positionFile = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "DesktopWidgets", positionName + ".txt");
        _defaultTop = defaultTop;
        _defaultRight = defaultRight;

        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Template = BackdropTemplate;

        var exit = new MenuItem { Header = L.T("Beenden", "Exit") };
        exit.Click += (_, _) => Application.Current.Shutdown();
        var pin = new MenuItem { Header = L.T("Positionen fixieren", "Lock positions"), IsCheckable = true };
        pin.Click += (_, _) => Locked = pin.IsChecked;
        ContextMenu = new ContextMenu { Items = { pin, exit } };
        // The tray menu changes the same setting.
        ContextMenu.Opened += (_, _) => pin.IsChecked = Locked;

        // Needs the final size, so not before Loaded.
        Loaded += (_, _) =>
        {
            RestorePosition();
            KeepOnScreen();
        };
        SizeChanged += (_, _) =>
        {
            if (IsLoaded) KeepOnScreen();
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        // Owned by the desktop window, the widget survives Win+D ("show desktop").
        new WindowInteropHelper(this).Owner = FindWindow("Progman", null);

        ApplyTemplate();
        _backdrop = new Backdrop(this, (Image)Template.FindName("Blur", this), () => Corner * _scale);
        Appearance.Changed += _backdrop.Apply;
        Closed += (_, _) =>
        {
            Appearance.Changed -= _backdrop.Apply;
            _backdrop.Dispose();
        };
        // After the first rendering, when size and position are final.
        ContentRendered += (_, _) => _backdrop.Apply();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (Locked) return;
        DragMove(); // returns when the mouse button is released
        _wantedTop = Top;
        SavePosition();
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string className, string? windowName);

    private void RestorePosition()
    {
        if (TryReadPosition(out var left, out var top))
        {
            Left = left;
            Top = _wantedTop = top;
            return;
        }
        // Default: right edge of the primary screen.
        // Never off the left side: narrow screens have no room for the far default spots.
        Left = Math.Max(SystemParameters.WorkArea.Left + 24, SystemParameters.WorkArea.Right - ActualWidth - _defaultRight);
        Top = _wantedTop = SystemParameters.WorkArea.Top + _defaultTop;
    }

    private void KeepOnScreen()
    {
        var right = SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth;
        if (Left + ActualWidth > right) Left = right - ActualWidth - 24;
        // Bottom of the primary work area, unless the widget sits on another monitor above or below.
        // Counted from the chosen spot, so a widget that shrinks again moves back.
        var area = SystemParameters.WorkArea;
        Top = _wantedTop >= area.Top && _wantedTop < area.Bottom && _wantedTop + ActualHeight > area.Bottom
            ? Math.Max(area.Top, area.Bottom - ActualHeight)
            : _wantedTop;
    }

    // False if nothing is saved or the spot is off screen (e.g. monitor removed).
    private bool TryReadPosition(out double left, out double top)
    {
        left = top = 0;
        if (!File.Exists(_positionFile)) return false;

        var parts = File.ReadAllText(_positionFile).Split(';');
        if (parts.Length != 2
            || !double.TryParse(parts[0], CultureInfo.InvariantCulture, out left)
            || !double.TryParse(parts[1], CultureInfo.InvariantCulture, out top))
            return false;

        var screens = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        return screens.IntersectsWith(new Rect(left, top, ActualWidth, ActualHeight));
    }

    private void SavePosition()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_positionFile)!);
        File.WriteAllText(_positionFile, string.Create(CultureInfo.InvariantCulture, $"{Left};{Top}"));
    }
}
