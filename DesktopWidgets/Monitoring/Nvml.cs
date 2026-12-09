using System.Runtime.InteropServices;
using System.Text;

namespace DesktopWidgets.Monitoring;

// Temperature of NVIDIA cards from the driver's own library (nvml.dll, part of every driver, no admin rights).
// Other cards and the processor keep no temperature Windows would hand out without a kernel driver.
internal static class Nvml
{
    // One handle per name in the list, zero for cards the driver does not know.
    public static IntPtr[] Open(string[] names)
    {
        var handles = new IntPtr[names.Length];
        try
        {
            if (nvmlInit_v2() != 0) return handles;
            if (nvmlDeviceGetCount_v2(out var count) != 0) return handles;
            for (uint i = 0; i < count; i++)
            {
                if (nvmlDeviceGetHandleByIndex_v2(i, out var handle) != 0) continue;
                var text = new StringBuilder(96);
                if (nvmlDeviceGetName(handle, text, 96) != 0) continue;
                // Two cards of one model: the first free slot with that name.
                for (var j = 0; j < names.Length; j++)
                {
                    if (names[j] != text.ToString() || handles[j] != IntPtr.Zero) continue;
                    handles[j] = handle;
                    break;
                }
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            // No NVIDIA driver: no temperatures.
        }
        return handles;
    }

    // Degrees Celsius per card, -1 where unknown.
    public static int[] Temperatures(IntPtr[] handles)
    {
        var result = new int[handles.Length];
        for (var i = 0; i < handles.Length; i++)
            result[i] = handles[i] != IntPtr.Zero && nvmlDeviceGetTemperature(handles[i], 0, out var degrees) == 0 ? (int)degrees : -1;
        return result;
    }

    public static void Close(IntPtr[] handles)
    {
        if (handles.Any(h => h != IntPtr.Zero)) nvmlShutdown();
    }

    [DllImport("nvml.dll")] private static extern int nvmlInit_v2();
    [DllImport("nvml.dll")] private static extern int nvmlShutdown();
    [DllImport("nvml.dll")] private static extern int nvmlDeviceGetCount_v2(out uint count);
    [DllImport("nvml.dll")] private static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);
    [DllImport("nvml.dll", CharSet = CharSet.Ansi)] private static extern int nvmlDeviceGetName(IntPtr device, StringBuilder name, uint length);
    [DllImport("nvml.dll")] private static extern int nvmlDeviceGetTemperature(IntPtr device, int sensor, out uint degrees);
}
