using System.Windows.Threading;
using Windows.Media.Control;

namespace DesktopWidgets.Music;

// What Spotify, the browser and other players report to Windows. Event driven, no polling.
public sealed class NowPlaying : IDisposable
{
    private readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _session;
    private bool _closed;

    public string App { get; private set; } = "";
    public string Title { get; private set; } = "";
    public string Artist { get; private set; } = "";
    public bool Playing { get; private set; }
    public bool CanToggle { get; private set; }
    public bool CanNext { get; private set; }
    public bool CanPrevious { get; private set; }
    public event Action? Changed;

    public async Task StartAsync()
    {
        try
        {
            _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            if (_closed) return;
            _manager.CurrentSessionChanged += SessionChanged;
            Attach();
        }
        catch (Exception)
        {
            // No media control on this Windows: the radio still works.
        }
    }

    public Task ToggleAsync() => SendAsync(s => s.TryTogglePlayPauseAsync().AsTask());
    public Task NextAsync() => SendAsync(s => s.TrySkipNextAsync().AsTask());
    public Task PreviousAsync() => SendAsync(s => s.TrySkipPreviousAsync().AsTask());

    private async Task SendAsync(Func<GlobalSystemMediaTransportControlsSession, Task> command)
    {
        try
        {
            if (_session is not null) await command(_session);
        }
        catch (Exception)
        {
            // The player closed in this moment.
        }
    }

    private void SessionChanged(GlobalSystemMediaTransportControlsSessionManager sender, CurrentSessionChangedEventArgs e) =>
        _ui.BeginInvoke(Attach);

    private void MediaChanged(GlobalSystemMediaTransportControlsSession sender, MediaPropertiesChangedEventArgs e) =>
        _ui.BeginInvoke(() => _ = ReadAsync());

    private void PlaybackChanged(GlobalSystemMediaTransportControlsSession sender, PlaybackInfoChangedEventArgs e) =>
        _ui.BeginInvoke(() => _ = ReadAsync());

    private void Attach()
    {
        if (_closed) return;
        Detach();
        try
        {
            _session = _manager!.GetCurrentSession();
            if (_session is not null)
            {
                _session.MediaPropertiesChanged += MediaChanged;
                _session.PlaybackInfoChanged += PlaybackChanged;
            }
        }
        catch (Exception)
        {
            _session = null;
        }
        _ = ReadAsync();
    }

    private async Task ReadAsync()
    {
        var session = _session;
        string app = "", title = "", artist = "";
        bool playing = false, toggle = false, next = false, previous = false;
        try
        {
            if (session is not null)
            {
                var media = await session.TryGetMediaPropertiesAsync();
                var info = session.GetPlaybackInfo();
                app = AppName(session.SourceAppUserModelId);
                title = media?.Title ?? "";
                artist = media?.Artist ?? "";
                playing = info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                toggle = info.Controls.IsPlayPauseToggleEnabled;
                next = info.Controls.IsNextEnabled;
                previous = info.Controls.IsPreviousEnabled;
            }
        }
        catch (Exception)
        {
            // The player closed while being read.
        }
        if (_closed || session != _session) return;
        (App, Title, Artist, Playing, CanToggle, CanNext, CanPrevious) = (app, title, artist, playing, toggle, next, previous);
        Changed?.Invoke();
    }

    // "Spotify.exe", "..._x!Spotify" and "electron.app.Name" become the plain name.
    private static string AppName(string id)
    {
        var name = id[(id.IndexOf('!') + 1)..];
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        return name[(name.LastIndexOf('.') + 1)..];
    }

    private void Detach()
    {
        try
        {
            if (_session is null) return;
            _session.MediaPropertiesChanged -= MediaChanged;
            _session.PlaybackInfoChanged -= PlaybackChanged;
        }
        catch (Exception)
        {
            // Already gone.
        }
        _session = null;
    }

    public void Dispose()
    {
        _closed = true;
        Detach();
        if (_manager is not null) _manager.CurrentSessionChanged -= SessionChanged;
    }
}
