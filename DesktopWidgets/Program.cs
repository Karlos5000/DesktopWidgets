using Velopack;

namespace DesktopWidgets;

public static class Program
{
    // Set before shutting down to come up again, e.g. in another language.
    public static bool Restart { get; set; }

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

        // Days, months and numbers in English too; German keeps the Windows settings.
        if (L.English)
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.DefaultThreadCurrentCulture =
                System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = L.Culture;

        var app = new App();
        app.InitializeComponent();
        app.Run();

        if (!Restart) return;
        single.Dispose(); // the new process must find the name free
        System.Diagnostics.Process.Start(Environment.ProcessPath!);
    }
}
