using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace DesktopWidgets.Clocks;

// Wakes the PC from standby for an alarm and keeps it up while it rings.
// Windows only does this if wake timers are allowed in the power options.
internal static class Wake
{
    private const uint Continuous = 0x80000000, SystemRequired = 1, DisplayRequired = 2;

    private static readonly SafeWaitHandle Timer = CreateWaitableTimerW(IntPtr.Zero, true, null);
    private static DateTime? _at;
    private static bool _holding;

    // When to wake up; null for never.
    public static void At(DateTime? at)
    {
        if (at == _at) return;
        _at = at;
        if (at is not { } time)
        {
            CancelWaitableTimer(Timer);
            return;
        }
        var due = time.ToFileTimeUtc(); // positive means a point in time
        SetWaitableTimer(Timer, ref due, 0, IntPtr.Zero, IntPtr.Zero, resume: true);
    }

    // Without this Windows goes back to sleep two minutes after waking by itself.
    public static void Hold(bool on)
    {
        if (on == _holding) return;
        _holding = on;
        SetThreadExecutionState(on ? Continuous | SystemRequired : Continuous);
    }

    // The screen stays dark after waking by timer; speakers in the monitor would be silent.
    public static void ScreenOn()
    {
        SetThreadExecutionState(DisplayRequired);
        mouse_event(1, 0, 0, 0, UIntPtr.Zero); // a mouse move by nothing
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern SafeWaitHandle CreateWaitableTimerW(IntPtr attributes, bool manualReset, string? name);

    [DllImport("kernel32.dll")]
    private static extern bool SetWaitableTimer(SafeWaitHandle timer, ref long due, int period, IntPtr routine, IntPtr argument, bool resume);

    [DllImport("kernel32.dll")]
    private static extern bool CancelWaitableTimer(SafeWaitHandle timer);

    [DllImport("kernel32.dll")]
    private static extern uint SetThreadExecutionState(uint flags);

    [DllImport("user32.dll")]
    private static extern void mouse_event(uint flags, int x, int y, uint data, UIntPtr extra);
}
