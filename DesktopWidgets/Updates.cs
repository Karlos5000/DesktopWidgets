using System.Windows;
using Velopack;
using Velopack.Sources;

namespace DesktopWidgets;

// Updates come from the GitHub releases. Only an installed copy can update itself.
public static class Updates
{
    private const string Repository = "https://github.com/Karlos5000/DesktopWidgets";

    private static readonly UpdateManager Manager = new(new GithubSource(Repository, null, false));
    private static bool _busy;

    public static bool IsInstalled => Manager.IsInstalled;

    public static string Version =>
        Manager.CurrentVersion?.ToString() ?? "Entwicklerversion";

    // Quiet look in the background: the new version number, or null.
    public static async Task<string?> NewVersionAsync()
    {
        if (!Manager.IsInstalled) return null;
        try
        {
            return (await Manager.CheckForUpdatesAsync())?.TargetFullRelease.Version.ToString();
        }
        catch (Exception)
        {
            return null; // offline or GitHub unreachable: try again later
        }
    }

    // Asked for by the user: always answers, and installs after confirmation.
    public static async Task CheckAsync()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            if (!Manager.IsInstalled)
            {
                Tell("Updates gibt es nur in der installierten Version (Setup von GitHub).");
                return;
            }
            var update = await Manager.CheckForUpdatesAsync();
            if (update is null)
            {
                Tell($"Du hast die neueste Version ({Version}).");
                return;
            }
            var answer = MessageBox.Show(
                $"Version {update.TargetFullRelease.Version} ist verfügbar (installiert: {Version}).\nJetzt laden und neu starten?",
                "Desktop Widgets", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer != MessageBoxResult.Yes) return;

            await Manager.DownloadUpdatesAsync(update);
            // The updater waits for the exit; a normal shutdown also removes the tray icon.
            Manager.WaitExitThenApplyUpdates(update);
            Application.Current.Shutdown();
        }
        catch (Exception e)
        {
            Tell($"Update nicht möglich:\n{e.Message}");
        }
        finally
        {
            _busy = false;
        }
    }

    private static void Tell(string text) => MessageBox.Show(text, "Desktop Widgets");
}
