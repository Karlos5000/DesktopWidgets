using System.IO;
using System.Windows;
using DesktopWidgets.Agenda;
using DesktopWidgets.Clocks;
using DesktopWidgets.Launcher;
using DesktopWidgets.Monitoring;
using DesktopWidgets.Music;
using DesktopWidgets.Notes;
using DesktopWidgets.Todos;
using DesktopWidgets.Weather;
using Forms = System.Windows.Forms;

namespace DesktopWidgets;

public partial class App : Application
{
    // Names of the widgets that are switched off, one per line.
    private static readonly string HiddenFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DesktopWidgets", "hidden.txt");

    // Newer widgets start switched off, so an update does not put new windows on the desktop.
    private static readonly string ShownFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DesktopWidgets", "shown.txt");

    private readonly (string Name, bool Optional, Func<WidgetWindow> Create)[] _widgets =
    [
        ("Uhr", false, () => new ClockWindow()),
        ("Wetter", false, () => new WeatherWindow()),
        ("Kalender", true, () => new CalendarWindow()),
        ("Aufgaben", true, () => new TodoWindow()),
        ("Notizen", true, () => new NoteWindow()),
        ("Musik", true, () => new MusicWindow()),
        ("Schnellstarter", true, () => new LauncherWindow()),
        ("System-Monitor", true, () => new MonitorWindow()),
    ];

    private readonly Dictionary<string, WidgetWindow> _open = [];
    private Forms.NotifyIcon? _tray;

    private void OnStartup(object sender, StartupEventArgs e)
    {
        // Tray menu in the Windows light or dark colours.
        Forms.Application.SetColorMode(Forms.SystemColorMode.System);

        var hidden = File.Exists(HiddenFile) ? File.ReadAllLines(HiddenFile) : [];
        var menu = new Forms.ContextMenuStrip();

        var shown = File.Exists(ShownFile) ? File.ReadAllLines(ShownFile) : [];
        foreach (var (name, optional, create) in _widgets)
        {
            var item = new Forms.ToolStripMenuItem(Label(name))
            {
                Name = name,
                CheckOnClick = true,
                Tag = optional ? "optional" : "widget",
                Checked = optional ? shown.Contains(name) : !hidden.Contains(name),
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
        CalendarService.Start();
        TodoService.Start();

        menu.Items.Add(new Forms.ToolStripSeparator());
        var pin = new Forms.ToolStripMenuItem(L.T("Positionen fixieren", "Lock positions")) { CheckOnClick = true };
        pin.Click += (_, _) => WidgetWindow.Locked = pin.Checked;
        menu.Opening += (_, _) => pin.Checked = WidgetWindow.Locked;
        menu.Items.Add(pin);
        // The exe may have moved (installed instead of a build folder).
        // Only the installed app, so a test build never takes over the autostart entry.
        if (Updates.IsInstalled && Autostart.Enabled) Autostart.Enabled = true;
        var autostart = new Forms.ToolStripMenuItem(L.T("Mit Windows starten", "Start with Windows")) { CheckOnClick = true };
        autostart.Click += (_, _) => Autostart.Enabled = autostart.Checked;
        menu.Opening += (_, _) => autostart.Checked = Autostart.Enabled;
        menu.Items.Add(autostart);
        menu.Items.Add(L.T("Einstellungen …", "Settings …"), null, (_, _) => SettingsWindow.Open());
        menu.Items.Add(L.T("Nach Updates suchen", "Check for updates"), null, async (_, _) => await Updates.CheckAsync());
        menu.Items.Add(L.T("Beenden", "Exit"), null, (_, _) => Shutdown());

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
                _tray?.ShowBalloonTip(10_000, "Desktop Widgets", L.T($"Version {version} ist verfügbar. Hier klicken.", $"Version {version} is available. Click here."), Forms.ToolTipIcon.Info);
            await Task.Delay(TimeSpan.FromDays(1));
        }
    }

    private static string Label(string widget) => widget switch
    {
        "Uhr" => L.T(widget, "Clock"),
        "Wetter" => L.T(widget, "Weather"),
        "Kalender" => L.T(widget, "Calendar"),
        "Aufgaben" => L.T(widget, "Tasks"),
        "Notizen" => L.T(widget, "Notes"),
        "Musik" => L.T(widget, "Music"),
        "Schnellstarter" => L.T(widget, "Launcher"),
        "System-Monitor" => L.T(widget, "System monitor"),
        _ => widget,
    };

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
        var items = menu.Items.OfType<Forms.ToolStripMenuItem>().ToList();
        File.WriteAllLines(HiddenFile, items.Where(item => item.Tag is "widget" && !item.Checked).Select(item => item.Name!));
        File.WriteAllLines(ShownFile, items.Where(item => item.Tag is "optional" && item.Checked).Select(item => item.Name!));
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose(); // otherwise a dead icon stays until hovered
        base.OnExit(e);
    }
}
