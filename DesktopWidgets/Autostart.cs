using Microsoft.Win32;

namespace DesktopWidgets;

// Start with Windows: one entry in the current user's Run key, no admin rights needed.
public static class Autostart
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "DesktopWidgets";

    public static bool Enabled
    {
        get
        {
            using var run = Registry.CurrentUser.OpenSubKey(Key);
            return run?.GetValue(Name) is not null;
        }
        set
        {
            using var run = Registry.CurrentUser.CreateSubKey(Key);
            if (value) run.SetValue(Name, $"\"{Environment.ProcessPath}\"");
            else run.DeleteValue(Name, throwOnMissingValue: false);
        }
    }
}
