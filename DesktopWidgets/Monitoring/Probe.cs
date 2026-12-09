using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace DesktopWidgets.Monitoring;

public record Program(string Name, double Cpu, long Memory);

// Percentages are 0–100, rates are bytes per second.
public record Sample(double Cpu, long MemoryUsed, long MemoryTotal, double Down, double Up,
    double[] Gpus, long[] GpuMemory, int[] GpuTemps, List<Program> TopCpu, List<Program> TopMemory);

// Reads the numbers straight from Windows. No admin rights, no extra packages.
public sealed class Probe : IDisposable
{
    public string[] GpuNames { get; }
    public long[] GpuMemoryTotals { get; } // dedicated video memory

    // Handles of the NVIDIA driver per card, zero where it knows nothing of the card.
    private IntPtr[] _nvml = [];

    private readonly List<string> _luids = []; // as they appear in the counter names
    private IntPtr _query, _counter, _memoryCounter;
    private IntPtr _buffer;
    private int _bufferSize;

    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private double _lastAt;
    private long _lastIdle, _lastBusy, _lastDown, _lastUp;
    private Dictionary<long, long> _lastTimes = []; // process id -> processor time

    private NetworkInterface[]? _adapters;
    private readonly NetworkAddressChangedEventHandler _networkChanged;

    public Probe()
    {
        var cards = GraphicsCards();
        GpuNames = cards.Select(c => c.Name).ToArray();
        GpuMemoryTotals = cards.Select(c => c.Memory).ToArray();
        _luids.AddRange(cards.Select(c => c.Luid));
        _nvml = Nvml.Open(GpuNames);
        if (PdhOpenQuery(null, IntPtr.Zero, out _query) == 0)
        {
            if (PdhAddEnglishCounter(_query, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out _counter) != 0)
                _counter = IntPtr.Zero;
            if (PdhAddEnglishCounter(_query, @"\GPU Adapter Memory(*)\Dedicated Usage", IntPtr.Zero, out _memoryCounter) != 0)
                _memoryCounter = IntPtr.Zero;
        }

        _networkChanged = (_, _) => _adapters = null;
        NetworkChange.NetworkAddressChanged += _networkChanged;
    }

    public void Dispose()
    {
        NetworkChange.NetworkAddressChanged -= _networkChanged;
        Nvml.Close(_nvml);
        _nvml = [];
        if (_query != IntPtr.Zero) PdhCloseQuery(_query);
        _query = _counter = _memoryCounter = IntPtr.Zero;
        Marshal.FreeHGlobal(_buffer);
        _buffer = IntPtr.Zero;
        _bufferSize = 0;
    }

    // Null while there is nothing to compare with: the first call and the one after a long gap (standby).
    public Sample? Read(bool gpu, bool network, bool programs)
    {
        var now = _clock.Elapsed.TotalSeconds;
        var seconds = now - _lastAt;
        var usable = _lastAt > 0 && seconds is > 0.2 and < 10;
        _lastAt = now;

        // Kernel time includes idle time.
        GetSystemTimes(out var idle, out var kernel, out var user);
        var busy = kernel + user;
        var cpu = busy > _lastBusy ? 100.0 * (busy - _lastBusy - (idle - _lastIdle)) / (busy - _lastBusy) : 0;
        (_lastIdle, _lastBusy) = (idle, busy);

        var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        GlobalMemoryStatusEx(ref memory);

        var (down, up) = network ? Traffic() : (0, 0);
        var downRate = down >= _lastDown && _lastDown > 0 ? (down - _lastDown) / seconds : 0;
        var upRate = up >= _lastUp && _lastUp > 0 ? (up - _lastUp) / seconds : 0;
        (_lastDown, _lastUp) = (down, up);

        var gpus = new double[GpuNames.Length];
        var gpuMemory = new long[GpuNames.Length];
        if (gpu) Graphics(gpus, gpuMemory);
        var gpuTemps = gpu ? Nvml.Temperatures(_nvml) : new int[GpuNames.Length];

        List<Program> topCpu = [], topMemory = [];
        if (programs) (topCpu, topMemory) = Programs(seconds);
        else _lastTimes = [];

        if (!usable) return null;
        return new Sample(Math.Clamp(cpu, 0, 100), (long)(memory.TotalPhys - memory.AvailPhys), (long)memory.TotalPhys,
            downRate, upRate, gpus, gpuMemory, gpuTemps, topCpu, topMemory);
    }

    // Adapters with a gateway only: virtual switches would count the same traffic twice.
    private (long Down, long Up) Traffic()
    {
        long down = 0, up = 0;
        try
        {
            if (_adapters is null)
            {
                _adapters = NetworkInterface.GetAllNetworkInterfaces()
                    .Where(a => a.OperationalStatus == OperationalStatus.Up
                        && a.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                        && a.GetIPProperties().GatewayAddresses.Count > 0)
                    .ToArray();
                // Other adapters, other totals: do not show the difference as traffic.
                _lastDown = _lastUp = 0;
            }
            foreach (var adapter in _adapters)
            {
                var statistics = adapter.GetIPStatistics();
                down += statistics.BytesReceived;
                up += statistics.BytesSent;
            }
        }
        catch (NetworkInformationException)
        {
            _adapters = null; // an adapter just went away
        }
        return (down, up);
    }

    // As the task manager does it: per card the busiest kind of engine, each summed over all programs.
    private void Graphics(double[] load, long[] memory)
    {
        if (_query == IntPtr.Zero || PdhCollectQueryData(_query) != 0) return;

        var engines = new Dictionary<(int Card, string Engine), double>();
        foreach (var (name, value) in Instances(_counter)) // pid_1_luid_0x…_0x…_phys_0_eng_0_engtype_3D
        {
            var card = Card(name);
            var type = name.IndexOf("engtype_", StringComparison.Ordinal);
            if (card < 0 || type < 0) continue;
            var key = (card, name[type..]);
            engines[key] = engines.GetValueOrDefault(key) + value;
        }
        foreach (var ((card, _), value) in engines) load[card] = Math.Min(100, Math.Max(load[card], value));

        foreach (var (name, value) in Instances(_memoryCounter)) // luid_0x…_0x…_phys_0
        {
            var card = Card(name);
            if (card >= 0) memory[card] += (long)value;
        }
    }

    private int Card(string instance) => _luids.FindIndex(l => instance.Contains(l, StringComparison.OrdinalIgnoreCase));

    // All instances of a wildcard counter that are above zero.
    private List<(string Name, double Value)> Instances(IntPtr counter)
    {
        var result = new List<(string, double)>();
        if (counter == IntPtr.Zero) return result;

        var size = _bufferSize;
        var status = PdhGetFormattedCounterArray(counter, FormatDouble, ref size, out var count, _buffer);
        if (status == MoreData)
        {
            Marshal.FreeHGlobal(_buffer);
            _bufferSize = size * 2; // room for programs that start later
            _buffer = Marshal.AllocHGlobal(_bufferSize);
            size = _bufferSize;
            status = PdhGetFormattedCounterArray(counter, FormatDouble, ref size, out count, _buffer);
        }
        if (status != 0) return result;

        var step = Marshal.SizeOf<CounterItem>();
        for (var i = 0; i < count; i++)
        {
            var item = Marshal.PtrToStructure<CounterItem>(_buffer + i * step);
            if (item.Status <= 1 && item.Value > 0) result.Add((Marshal.PtrToStringUni(item.Name)!, item.Value));
        }
        return result;
    }

    // One call returns every process, protected ones included, without opening any of them.
    private (List<Program> Cpu, List<Program> Memory) Programs(double seconds)
    {
        var length = 512 * 1024;
        IntPtr data;
        while (true)
        {
            data = Marshal.AllocHGlobal(length);
            var status = NtQuerySystemInformation(5, data, length, out var needed);
            if (status == 0) break;
            Marshal.FreeHGlobal(data);
            if (status != unchecked((int)0xC0000004)) return ([], []); // anything but "too small"
            length = needed + 64 * 1024;
        }

        var times = new Dictionary<long, long>();
        var byName = new Dictionary<string, (long Time, long Memory)>();
        try
        {
            // Offsets of SYSTEM_PROCESS_INFORMATION in a 64 bit process.
            for (var entry = data; ; entry += Marshal.ReadInt32(entry))
            {
                var id = Marshal.ReadInt64(entry, 80);
                if (id != 0) // 0 is the idle process
                {
                    var time = Marshal.ReadInt64(entry, 40) + Marshal.ReadInt64(entry, 48);
                    times[id] = time;
                    var text = Marshal.ReadIntPtr(entry, 64);
                    var name = text == IntPtr.Zero ? "System"
                        : Marshal.PtrToStringUni(text, (ushort)Marshal.ReadInt16(entry, 56) / 2);
                    if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
                    var sum = byName.GetValueOrDefault(name);
                    var used = _lastTimes.TryGetValue(id, out var before) ? Math.Max(0, time - before) : 0;
                    byName[name] = (sum.Time + used, sum.Memory + Marshal.ReadInt64(entry, 8)); // private working set
                }
                if (Marshal.ReadInt32(entry) == 0) break;
            }
        }
        finally
        {
            Marshal.FreeHGlobal(data);
        }
        _lastTimes = times;

        var all = byName.Select(p => new Program(p.Key,
            p.Value.Time / (seconds * TimeSpan.TicksPerSecond * Environment.ProcessorCount) * 100, p.Value.Memory)).ToList();
        return (all.OrderByDescending(p => p.Cpu).Take(3).ToList(), all.OrderByDescending(p => p.Memory).Take(3).ToList());
    }

    public static List<(string Name, long Used, long Total)> Drives()
    {
        var drives = new List<(string, long, long)>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (drive.DriveType is not (DriveType.Fixed or DriveType.Removable or DriveType.Network) || !drive.IsReady) continue;
                drives.Add((drive.Name.TrimEnd('\\'), drive.TotalSize - drive.TotalFreeSpace, drive.TotalSize));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Pulled out or unreachable: leave it out.
            }
        }
        return drives;
    }

    // Size and number of files in the recycle bin of all drives.
    public static (long Size, long Items) RecycleBin()
    {
        var info = new RecycleBinInfo { Size = (uint)Marshal.SizeOf<RecycleBinInfo>() };
        return SHQueryRecycleBinW(null, ref info) == 0 ? (info.Bytes, info.Items) : (0, 0);
    }

    // Windows shows its own confirmation and progress.
    public static void EmptyRecycleBin() => SHEmptyRecycleBinW(IntPtr.Zero, null, 0);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHEmptyRecycleBinW(IntPtr window, string? root, uint flags);

    [StructLayout(LayoutKind.Sequential)]
    private struct RecycleBinInfo
    {
        public uint Size;
        public long Bytes;
        public long Items;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHQueryRecycleBinW(string? root, ref RecycleBinInfo info);

    // Real graphics cards (no software renderer), with the id Windows uses in the counter names.
    private static List<(string Name, string Luid, long Memory)> GraphicsCards()
    {
        var cards = new List<(string, string, long)>();
        var id = typeof(IDxgiFactory1).GUID;
        if (CreateDXGIFactory1(ref id, out var factory) != 0) return cards;
        for (uint i = 0; factory.EnumAdapters1(i, out var adapter) == 0; i++)
        {
            if (adapter.GetDesc1(out var d) == 0 && (d.Flags & 2) == 0)
                cards.Add((d.Description, $"luid_0x{d.LuidHigh:X8}_0x{d.LuidLow:X8}", (long)d.DedicatedVideoMemory));
            Marshal.ReleaseComObject(adapter);
        }
        Marshal.ReleaseComObject(factory);
        return cards;
    }

    // Only the methods used are named; the others keep their places in the table.
    [ComImport, Guid("770aae78-f26f-4dba-a829-253c83d1b387"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDxgiFactory1
    {
        void _0(); void _1(); void _2(); void _3(); void _4(); void _5(); void _6(); void _7(); void _8();
        [PreserveSig] int EnumAdapters1(uint index, out IDxgiAdapter1 adapter);
    }

    [ComImport, Guid("29038f61-3839-4626-91fd-086879011a05"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDxgiAdapter1
    {
        void _0(); void _1(); void _2(); void _3(); void _4(); void _5(); void _6();
        [PreserveSig] int GetDesc1(out AdapterDescription description);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct AdapterDescription
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        public uint VendorId, DeviceId, SubSysId, Revision;
        public nuint DedicatedVideoMemory, DedicatedSystemMemory, SharedSystemMemory;
        public uint LuidLow;
        public int LuidHigh;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length, Load;
        public ulong TotalPhys, AvailPhys, TotalPage, AvailPage, TotalVirtual, AvailVirtual, AvailExtended;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CounterItem
    {
        public IntPtr Name;
        public uint Status;
        public double Value;
    }

    private const uint FormatDouble = 0x200;
    private const uint MoreData = 0x800007D2;

    [DllImport("dxgi.dll")]
    private static extern int CreateDXGIFactory1(ref Guid id, out IDxgiFactory1 factory);

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

    [DllImport("kernel32.dll")]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

    [DllImport("ntdll.dll")]
    private static extern int NtQuerySystemInformation(int kind, IntPtr data, int length, out int needed);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode, EntryPoint = "PdhOpenQueryW")]
    private static extern uint PdhOpenQuery(string? source, IntPtr user, out IntPtr query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode, EntryPoint = "PdhAddEnglishCounterW")]
    private static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr user, out IntPtr counter);

    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(IntPtr query);

    [DllImport("pdh.dll", EntryPoint = "PdhGetFormattedCounterArrayW")]
    private static extern uint PdhGetFormattedCounterArray(IntPtr counter, uint format, ref int size, out int count, IntPtr items);

    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(IntPtr query);
}
