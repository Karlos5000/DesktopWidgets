using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DesktopWidgets.Weather;

namespace DesktopWidgets.Monitoring;

// CPU, memory, graphics cards, network, drives and the hungriest programs.
public class MonitorWindow : WidgetWindow
{
    private readonly Probe _probe = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly Dictionary<string, List<double>> _history = [];
    private List<(string Name, long Used, long Total)> _drives = [];
    private DateTime _drivesAt;
    private (long Size, long Items) _bin = (0, -1); // not read yet
    private bool _reading, _readingDrives, _closed;

    private Cards _cards = new(Look.Modern);
    private Action<Sample>? _show; // writes new numbers into the existing view
    private StackPanel? _driveList;
    private Sample? _last;

    protected override double Corner => new Cards(MonitorSettings.Current.Look).Corner;

    public MonitorWindow() : base("position-monitor", defaultTop: 24, defaultRight: 2064)
    {
        Title = "System";

        var settings = new MenuItem { Header = L.T("Einstellungen …", "Settings …") };
        settings.Click += (_, _) => SettingsWindow.Open(SettingsWindow.MonitorTab);
        ContextMenu!.Items.Insert(0, settings);

        MonitorSettings.Current.Changed += Render;
        Appearance.Changed += Render;
        _timer.Tick += (_, _) => Update();
        Closed += (_, _) =>
        {
            _closed = true;
            _timer.Stop();
            MonitorSettings.Current.Changed -= Render;
            Appearance.Changed -= Render;
            // A reading may still be running on another thread.
            Task.Run(() =>
            {
                lock (_probe) _probe.Dispose();
            });
        };
        Render();
        _timer.Start();
        Update();
    }

    private async void Update()
    {
        if ((MonitorSettings.Current.ShowDrives || MonitorSettings.Current.ShowSystem) && DateTime.UtcNow - _drivesAt > TimeSpan.FromSeconds(30)) UpdateDrives();
        if (_reading) return;
        _reading = true;
        var s = MonitorSettings.Current;
        var (gpu, network, programs) = (s.ShowGpu, s.ShowNetwork, s.ShowPrograms);
        var sample = await Task.Run(() =>
        {
            lock (_probe) return _closed ? null : _probe.Read(gpu, network, programs);
        });
        _reading = false;
        if (_closed || sample is null) return;

        Add("cpu", sample.Cpu);
        Add("memory", 100.0 * sample.MemoryUsed / sample.MemoryTotal);
        for (var i = 0; i < sample.Gpus.Length; i++)
        {
            Add("gpu" + i, sample.Gpus[i]);
            Add("vram" + i, 100.0 * sample.GpuMemory[i] / Math.Max(1, _probe.GpuMemoryTotals[i]));
        }
        Add("down", sample.Down);
        Add("up", sample.Up);
        _last = sample;
        _show?.Invoke(sample);
    }

    // Separate, because a network drive that does not answer can take many seconds.
    private async void UpdateDrives()
    {
        if (_readingDrives) return;
        _readingDrives = true;
        _drivesAt = DateTime.UtcNow;
        (_drives, _bin) = await Task.Run(() => (Probe.Drives(), Probe.RecycleBin()));
        _readingDrives = false;
        if (!_closed) ShowDrives();
    }

    private void Add(string key, double value)
    {
        var list = History(key);
        list.Add(value);
        if (list.Count > Meter.Points) list.RemoveAt(0);
    }

    private List<double> History(string key) =>
        _history.TryGetValue(key, out var list) ? list : _history[key] = [];

    // Builds the view; only needed when settings change, the timer just fills in numbers.
    private void Render()
    {
        var s = MonitorSettings.Current;
        _cards = new Cards(s.Look);
        var updates = new List<Action<Sample>>();
        var tiles = new List<UIElement>();

        var load = new StackPanel();
        updates.Add(Value(load, "CPU", "cpu", x => $"{x.Cpu:0} %"));
        updates.Add(Value(load, "RAM", "memory", x => $"{Size(x.MemoryUsed)} / {Size(x.MemoryTotal)}"));
        tiles.Add(load);

        if (s.ShowGpu && _probe.GpuNames.Length > 0)
        {
            var cards = new StackPanel();
            for (var i = 0; i < _probe.GpuNames.Length; i++)
            {
                var card = i;
                var name = _probe.GpuNames[i].Replace("NVIDIA ", "").Replace("GeForce ", "").Replace("AMD ", "");
                updates.Add(Value(cards, name, "gpu" + card, x => x.GpuTemps[card] >= 0 ? $"{x.Gpus[card]:0} % | {x.GpuTemps[card]} °C" : $"{x.Gpus[card]:0} %"));
                updates.Add(Value(cards, "VRAM", "vram" + card,
                    x => $"{Size(x.GpuMemory[card])} / {Size(_probe.GpuMemoryTotals[card])}"));
            }
            tiles.Add(cards);
        }

        if (s.ShowNetwork)
        {
            var net = new StackPanel();
            // Without a fixed top, the meters scale to the busiest moment of the last minute.
            double Peak(string key) => Math.Max(100 * 1024, History(key).DefaultIfEmpty().Max());
            updates.Add(Value(net, "Download", "down", x => Size(x.Down) + "/s", () => Peak("down")));
            updates.Add(Value(net, "Upload", "up", x => Size(x.Up) + "/s", () => Peak("up")));
            tiles.Add(net);
        }

        _driveList = null;
        if (s.ShowDrives)
        {
            _driveList = new StackPanel();
            tiles.Add(_driveList);
        }

        if (s.ShowPrograms)
        {
            var programs = new StackPanel();
            updates.Add(Ranking(programs, "Top CPU", x => x.TopCpu, p => $"{p.Cpu:0} %"));
            updates.Add(Ranking(programs, "Top RAM", x => x.TopMemory, p => Size(p.Memory)));
            tiles.Add(programs);
        }

        if (s.ShowSystem)
        {
            var system = new StackPanel();
            var (_, up) = Line(system, L.T("Laufzeit", "Uptime"), "–");
            var (binName, bin) = Line(system, L.T("Papierkorb", "Recycle bin"), "–");
            var binRow = (DockPanel)binName.Parent;
            binRow.Background = Brushes.Transparent; // the empty gaps take the click as well
            binRow.Cursor = System.Windows.Input.Cursors.Hand;
            binRow.MouseLeftButtonUp += (_, _) => BinMenu(binRow);
            updates.Add(_ =>
            {
                var t = TimeSpan.FromMilliseconds(Environment.TickCount64);
                up.Text = t.TotalDays >= 1 ? $"{(int)t.TotalDays} d {t.Hours} h" : $"{t.Hours} h {t.Minutes} min";
                bin.Text = _bin.Items < 0 ? "–" : _bin.Items == 0 ? L.T("leer", "empty") : $"{Size(_bin.Size)} | {_bin.Items}";
            });
            tiles.Add(system);
        }

        _show = sample =>
        {
            foreach (var update in updates) update(sample);
        };
        ShowDrives();
        if (_last is not null) _show(_last);

        var wide = s.Layout == Layout.Horizontal;
        var root = new StackPanel { Orientation = wide ? Orientation.Horizontal : Orientation.Vertical };
        foreach (var content in tiles)
        {
            var tile = _cards.Tile(content);
            if (wide) tile.Width = 210;
            root.Children.Add(tile);
        }
        var frame = _cards.Frame(root);
        if (wide) frame.Width = double.NaN;
        ShowScaled(frame, s.Size);
    }

    // Name left, number right, meter below.
    private Action<Sample> Value(Panel parent, string name, string key, Func<Sample, string> text, Func<double>? max = null)
    {
        var (_, value) = Line(parent, name, "–");
        var meter = new Meter(MonitorSettings.Current.Curves, _cards.Theme.Text);
        parent.Children.Add(meter);
        meter.Show(History(key), max?.Invoke() ?? 100);
        return sample =>
        {
            value.Text = text(sample);
            meter.Show(History(key), max?.Invoke() ?? 100);
        };
    }

    private Action<Sample> Ranking(Panel parent, string title, Func<Sample, List<Program>> list, Func<Program, string> text)
    {
        parent.Children.Add(_cards.Text(title, 11, muted: true));
        var rows = new (TextBlock Name, TextBlock Value)[3];
        for (var i = 0; i < rows.Length; i++)
        {
            rows[i] = Line(parent, " ", "");
        }
        return sample =>
        {
            var programs = list(sample);
            for (var i = 0; i < rows.Length; i++)
            {
                rows[i].Name.Text = i < programs.Count ? programs[i].Name : " ";
                rows[i].Value.Text = i < programs.Count ? text(programs[i]) : "";
            }
        };
    }

    // One row of fixed height: name and number.
    private (TextBlock Name, TextBlock Value) Line(Panel parent, string name, string value)
    {
        var right = _cards.Text(value, 12, align: TextAlignment.Right);
        right.TextWrapping = TextWrapping.NoWrap;
        right.Margin = new Thickness(6, 0, 0, 0);
        var left = _cards.Text(name, 12);
        left.TextWrapping = TextWrapping.NoWrap;
        left.TextTrimming = TextTrimming.CharacterEllipsis;
        var row = new DockPanel();
        DockPanel.SetDock(right, Dock.Right);
        row.Children.Add(right);
        row.Children.Add(left);
        parent.Children.Add(row);
        return (left, right);
    }

    // A full bin asks what to do, an empty one just opens.
    private void BinMenu(UIElement row)
    {
        if (_bin.Items <= 0)
        {
            OpenBin();
            return;
        }
        var open = new MenuItem { Header = L.T("Öffnen", "Open") };
        open.Click += (_, _) => OpenBin();
        var empty = new MenuItem { Header = L.T("Leeren …", "Empty …") };
        empty.Click += (_, _) => EmptyBin();
        new ContextMenu { Items = { open, empty }, PlacementTarget = row, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom, IsOpen = true };
    }

    private static void OpenBin() =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", "shell:RecycleBinFolder") { UseShellExecute = true });

    // Windows asks for confirmation itself.
    private async void EmptyBin()
    {
        await Task.Run(() => Probe.EmptyRecycleBin());
        _drivesAt = DateTime.MinValue; // read the bin again at the next tick
    }

    private void ShowDrives()
    {
        if (_driveList is null) return;
        _driveList.Children.Clear();
        if (_drives.Count == 0) _driveList.Children.Add(_cards.Text(L.T("Laufwerke …", "Drives …"), 12, muted: true));
        foreach (var (name, used, total) in _drives)
        {
            // The narrow horizontal tile has no room for the total.
            var wide = MonitorSettings.Current.Layout == Layout.Horizontal;
            Line(_driveList, name, wide ? L.T($"{Size(total - used)} frei", $"{Size(total - used)} free") : L.T($"{Size(total - used)} frei von {Size(total)}", $"{Size(total - used)} free of {Size(total)}"));
            // Nearly full drives stand out.
            var meter = new Meter(false, used > total * 0.9 ? Brushes.OrangeRed : _cards.Theme.Text);
            meter.Show([100.0 * used / total]);
            _driveList.Children.Add(meter);
        }
    }

    private static string Size(double bytes) => bytes switch
    {
        >= 1L << 40 => $"{bytes / (1L << 40):0.0} TB",
        >= 1 << 30 => $"{bytes / (1 << 30):0.0} GB",
        >= 1 << 20 => $"{bytes / (1 << 20):0.0} MB",
        _ => $"{bytes / 1024:0} KB",
    };
}
