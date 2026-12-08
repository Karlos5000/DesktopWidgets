using System.Windows.Threading;
using Windows.Media.Core;
using Windows.Media.Playback;

namespace DesktopWidgets.Music;

public enum RadioState { Stopped, Connecting, Playing, Failed }

// Plays one stream. The player exists only while the radio is on.
public sealed class RadioPlayer : IDisposable
{
    private readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;
    // A dead server often just never answers, without any error.
    private readonly DispatcherTimer _patience = new() { Interval = TimeSpan.FromSeconds(15) };
    private MediaPlayer? _player;
    private MediaSource? _source;
    private IcyRelay? _relay;
    private int _volume;

    public RadioStation? Station { get; private set; }
    public RadioState State { get; private set; }
    public event Action? Changed;
    // The song the station announces, "" if it does not.
    public string Title { get; private set; } = "";
    public event Action? TitleChanged;

    public RadioPlayer() => _patience.Tick += (_, _) => Fail();

    public int Volume
    {
        set
        {
            _volume = value;
            if (_player is not null) _player.Volume = value / 100.0;
        }
    }

    public void Play(RadioStation station)
    {
        Close();
        Station = station;
        try
        {
            var player = new MediaPlayer { Volume = _volume / 100.0, AutoPlay = true };
            // Without this the radio would show up as "another player" in this very widget.
            player.CommandManager.IsEnabled = false;
            player.PlaybackSession.PlaybackStateChanged += (_, _) => _ui.BeginInvoke(() => Follow(player));
            player.MediaFailed += (_, _) => _ui.BeginInvoke(() => { if (player == _player) Fail(); });
            player.MediaEnded += (_, _) => _ui.BeginInvoke(() => { if (player == _player) Fail(); });
            _source = MediaSource.CreateFromUri(Source(station.Url));
            player.Source = _source;
            _player = player;
            _patience.Start();
            Set(RadioState.Connecting);
        }
        catch (Exception)
        {
            Fail();
        }
    }

    // HLS comes in pieces and has no titles of this kind: the player fetches it itself.
    private Uri Source(string url)
    {
        if (url.Contains("m3u8", StringComparison.OrdinalIgnoreCase)) return new Uri(url);
        IcyRelay? relay = null;
        relay = new IcyRelay(url, title => _ui.BeginInvoke(() =>
        {
            if (relay != _relay) return; // a station that was left meanwhile
            Title = title;
            TitleChanged?.Invoke();
        }));
        _relay = relay;
        return relay.Address;
    }

    public void Stop()
    {
        Close();
        Set(RadioState.Stopped);
    }

    private void Follow(MediaPlayer player)
    {
        if (player != _player) return; // an old one that was stopped meanwhile
        if (player.PlaybackSession.PlaybackState == MediaPlaybackState.Playing)
        {
            _patience.Stop();
            Set(RadioState.Playing);
        }
        else
        {
            _patience.Start();
            Set(RadioState.Connecting);
        }
    }

    private void Fail()
    {
        Close();
        Set(RadioState.Failed);
    }

    private void Set(RadioState state)
    {
        State = state;
        Changed?.Invoke();
    }

    private void Close()
    {
        _patience.Stop();
        // Disposing the player alone keeps the connection to the station open.
        if (_player is not null) _player.Source = null;
        _source?.Dispose();
        _source = null;
        _player?.Dispose();
        _player = null;
        _relay?.Dispose();
        _relay = null;
        Title = "";
    }

    public void Dispose() => Close();
}
