using System.IO;
using System.Net.NetworkInformation;
using Microsoft.Win32;
using Windows.Devices.Enumeration;
using Windows.Media.Devices;

namespace DesktopWidgets.Clocks;

// A few lines per alarm in alarm.log, to see what happened when a PC rang in the morning without anybody there.
internal static class AlarmLog
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DesktopWidgets", "alarm.log");

    public static void Write(string text)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {text}{Environment.NewLine}");
            // Keeps the file small: only the last 300 lines survive.
            if (new FileInfo(FilePath).Length > 64 * 1024)
                File.WriteAllLines(FilePath, File.ReadLines(FilePath).TakeLast(300).ToList());
        }
        catch (IOException)
        {
            // A log must never stop an alarm.
        }
    }

    // Power, lock and sound device changes: they explain a silent morning.
    public static void Watch()
    {
        SystemEvents.PowerModeChanged += (_, e) => Write($"power: {e.Mode}");
        SystemEvents.SessionSwitch += (_, e) => Write($"session: {e.Reason}");
        MediaDevice.DefaultAudioRenderDeviceChanged += async (_, e) => Write($"sound device changed: {await NameAsync(e.Id)} ({e.Role})");
    }

    public static bool HasSoundDevice => !string.IsNullOrEmpty(MediaDevice.GetDefaultAudioRenderId(AudioDeviceRole.Default));

    public static bool HasNetwork => NetworkInterface.GetIsNetworkAvailable();

    public static async Task<string> NameAsync(string id)
    {
        try
        {
            return string.IsNullOrEmpty(id) ? "none" : (await DeviceInformation.CreateFromIdAsync(id)).Name;
        }
        catch (Exception)
        {
            return "unknown";
        }
    }

    public static async Task<string> StateAsync() =>
        $"sound: {await NameAsync(MediaDevice.GetDefaultAudioRenderId(AudioDeviceRole.Default))}, network: {(HasNetwork ? "yes" : "no")}";
}
