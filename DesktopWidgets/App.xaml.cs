using System.IO;
using System.Windows;
using DesktopWidgets.Clocks;
using DesktopWidgets.Weather;
using Forms = System.Windows.Forms;

namespace DesktopWidgets;

public partial class App : Application
{
    // Names of the widgets that are switched off, one per line.
    private static readonly string HiddenFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DesktopWidgets", "hidden.txt");

    private readonly (string Name, Func<WidgetWindow> Create)[] _widgets =
    [
        ("Uhr", () => new ClockWindow()),
        ("Wetter", () => new WeatherWindow()),
    ];

    private readonly Dictionary<string, WidgetWindow> _open = [];
    private Forms.NotifyIcon? _tray;

    private void OnStartup(object sender, StartupEventArgs e)
    {
        // Tray menu in the Windows light or dark colours.
        Forms.Application.SetColorMode(Forms.SystemColorMode.System);

        var hidden = File.Exists(HiddenFile) ? File.ReadAllLines(HiddenFile) : [];
        var menu = new Forms.ContextMenuStrip();

        foreach (var (name, create) in _widgets)
        {
            var item = new Forms.ToolStripMenuItem(name)
            {
                CheckOnClick = true,
                Tag = "widget",
                Checked = !hidden.Contains(name),
            };
            item.CheckedChanged += (_, _) =>
            {
                Toggle(name, create, item.Checked);
                SaveHidden(menu);
            };
            menu.Items.Add(item);
            Toggle(name, create, item.Checked);
        }

        Alerts.Start();

        menu.Items.Add(new Forms.ToolStripSeparator());
        var pin = new Forms.ToolStripMenuItem("Positionen fixieren") { CheckOnClick = true };
        pin.Click += (_, _) => WidgetWindow.Locked = pin.Checked;
        menu.Opening += (_, _) => pin.Checked = WidgetWindow.Locked;
        menu.Items.Add(pin);
        // The exe may have moved (installed instead of a build folder).
        if (Autostart.Enabled) Autostart.Enabled = true;
        var autostart = new Forms.ToolStripMenuItem("Mit Windows starten") { CheckOnClick = true };
        autostart.Click += (_, _) => Autostart.Enabled = autostart.Checked;
        menu.Opening += (_, _) => autostart.Checked = Autostart.Enabled;
        menu.Items.Add(autostart);
        menu.Items.Add("Einstellungen …", null, (_, _) => SettingsWindow.Open());
        menu.Items.Add("Nach Updates suchen", null, async (_, _) => await Updates.CheckAsync());
        menu.Items.Add("Beenden", null, (_, _) => Shutdown());

        // Pick the size that matches the tray at the current DPI, so it stays sharp.
        using var icon = GetResourceStream(new Uri("app.ico", UriKind.Relative)).Stream;
        _tray = new Forms.NotifyIcon
        {
            Icon = new System.Drawing.Icon(icon, Forms.SystemInformation.SmallIconSize),
            Text = "Desktop Widgets",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _tray.BalloonTipClicked += async (_, _) => await Updates.CheckAsync();
        _ = AnnounceUpdatesAsync();
    }

    // Once at start and then daily: only a hint, nothing is installed unasked.
    private async Task AnnounceUpdatesAsync()
    {
        while (true)
        {
            if (await Updates.NewVersionAsync() is { } version)
                _tray?.ShowBalloonTip(10_000, "Desktop Widgets", $"Version {version} ist verfügbar. Hier klicken.", Forms.ToolTipIcon.Info);
            await Task.Delay(TimeSpan.FromDays(1));
        }
    }

    // Switched off means closed, so a hidden widget costs no timer and no requests.
    private void Toggle(string name, Func<WidgetWindow> create, bool on)
    {
        if (on)
        {
            var window = create();
            window.Show();
            _open[name] = window;
        }
        else if (_open.Remove(name, out var window))
        {
            window.Close();
        }
    }

    private static void SaveHidden(Forms.ContextMenuStrip menu)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(HiddenFile)!);
        File.WriteAllLines(HiddenFile, menu.Items.OfType<Forms.ToolStripMenuItem>()
            .Where(item => item.Tag is "widget" && !item.Checked)
            .Select(item => item.Text!));
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose(); // otherwise a dead icon stays until hovered
        base.OnExit(e);
    }
}
