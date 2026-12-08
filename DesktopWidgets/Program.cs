using Velopack;

namespace DesktopWidgets;

public static class Program
{
    [STAThread]
    private static void Main()
    {
        // Must run first: handles install, update and uninstall calls of the setup.
        VelopackApp.Build()
            .OnBeforeUninstallFastCallback(_ => Autostart.Enabled = false)
            .Run();

        // A second start (autostart plus shortcut) would draw every widget twice.
        using var single = new Mutex(true, "DesktopWidgets.SingleInstance", out var first);
        if (!first) return;

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
