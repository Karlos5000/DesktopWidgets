using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using DesktopWidgets.Music;
using Windows.Foundation;
using Windows.Media.Devices;

namespace DesktopWidgets.Clocks;

// Alarms, countdown timer and stopwatch live here, not in the widget:
// they keep running (and ringing) while the clock widget is switched off.
public static class Alerts
{
    private static readonly DispatcherTimer Ticker = new() { Interval = TimeSpan.FromSeconds(1) };
    private static DateTime _checked = DateTime.Now;
    private static (DateTime At, string Text, string Sound, bool Loop, RadioStation? Radio)? _snoozed;

    private static int _ringing; // alarm windows that are open

    // A radio alarm is about to play: whatever else plays radio stops.
    public static event Action? RadioAlarm;

    public static Stopwatch Stopwatch { get; } = new();
    public static List<TimeSpan> Laps { get; } = [];

    private static DateTime? _timerEnd;
    private static TimeSpan _timerRest; // remaining time while the timer is not running

    public static bool TimerRunning => _timerEnd is not null;

    public static TimeSpan TimerLeft => _timerEnd is { } end ? end - DateTime.UtcNow : _timerRest;

    public static void ChangeTimer(int minutes)
    {
        if (TimerRunning) return;
        _timerRest = TimeSpan.FromMinutes(Math.Clamp(_timerRest.TotalMinutes + minutes, 0, 24 * 60));
    }

    public static void ToggleTimer()
    {
        if (_timerEnd is null)
        {
            if (_timerRest > TimeSpan.Zero) _timerEnd = DateTime.UtcNow + _timerRest;
        }
        else
        {
            _timerRest = TimerLeft;
            _timerEnd = null;
        }
    }

    public static void ResetTimer()
    {
        _timerEnd = null;
        _timerRest = TimeSpan.Zero;
    }

    public static void Start()
    {
        AlarmLog.Watch();
        Ticker.Tick += (_, _) => Check();
        Ticker.Start();
    }

    private static void Check()
    {
        var now = DateTime.Now;
        if (_timerEnd is { } end && DateTime.UtcNow >= end)
        {
            ResetTimer();
            Ring(L.T("Timer abgelaufen", "Timer finished"));
        }
        if (_snoozed is { } snooze && now >= snooze.At)
        {
            _snoozed = null;
            Ring(snooze.Text, snooze.Sound, snooze.Loop, snooze.Radio);
        }

        var changed = false;
        foreach (var alarm in ClockSettings.Current.Alarms.Where(a => a.Enabled))
        {
            if (!TimeOnly.TryParseExact(alarm.Time, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
                continue;
            var due = now.Date + time.ToTimeSpan();
            // Passed since the last check. After a long sleep only recent alarms still ring.
            if (_checked < due && due <= now && now - due < TimeSpan.FromMinutes(10))
            {
                AlarmLog.Write($"alarm {alarm.Time} is due, {(now - due).TotalSeconds:0} s late, radio: {alarm.Radio?.Name ?? "none"}");
                Ring(L.T($"Wecker {alarm.Time}", $"Alarm {alarm.Time}"), radio: alarm.Radio);
                if (!alarm.Daily)
                {
                    alarm.Enabled = false;
                    changed = true;
                }
            }
        }
        _checked = now;
        if (changed) ClockSettings.Current.Save();
        PlanWake(now);
    }

    // Out of standby a minute before the next alarm, so the network is back when it rings.
    private static void PlanWake(DateTime now)
    {
        var next = _snoozed?.At;
        foreach (var alarm in ClockSettings.Current.Alarms.Where(a => a.Enabled))
        {
            if (!TimeOnly.TryParseExact(alarm.Time, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
                continue;
            var due = now.Date + time.ToTimeSpan();
            if (due <= now) due = due.AddDays(1);
            if (next is null || due < next) next = due;
        }
        // Sent to sleep within that last minute: wake at the alarm itself.
        Wake.At(next?.AddMinutes(-1) is { } early && early > now ? early : next);
        Wake.Hold(_ringing > 0 || _snoozed is not null || next - now <= TimeSpan.FromMinutes(2));
    }

    internal static void Ring(string text, string soundName = "Alarm01.wav", bool loop = true, RadioStation? radio = null)
    {
        var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Media", soundName);
        var sound = File.Exists(file) ? new SoundPlayer(file) : null;

        var stop = new Button { Content = L.T("Stopp", "Stop"), Padding = new Thickness(24, 6, 24, 6), Margin = new Thickness(6), IsDefault = true };
        var later = new Button { Content = L.T("5 Minuten später", "Snooze 5 minutes"), Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(6) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        buttons.Children.Add(stop);
        buttons.Children.Add(later);
        var panel = new StackPanel { Margin = new Thickness(28) };
        panel.Children.Add(new TextBlock { Text = text, FontSize = 26, MaxWidth = 460, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 16) });
        var song = new TextBlock { MaxWidth = 460, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 14) };
        if (radio is not null)
        {
            song.Text = radio.Name;
            panel.Children.Add(song);
        }
        panel.Children.Add(buttons);

        var window = new Window
        {
            Title = text,
            Content = panel,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Topmost = true,
        };
        // Give up instead of ringing forever: the sound after two minutes, the radio after an hour.
        var timeout = new DispatcherTimer { Interval = TimeSpan.FromMinutes(radio is null ? 2 : 60) };
        timeout.Tick += (_, _) => window.Close();
        stop.Click += (_, _) => window.Close();
        later.Click += (_, _) =>
        {
            _snoozed = (DateTime.Now.AddMinutes(5), text, soundName, loop, radio);
            window.Close();
        };
        RadioPlayer? player = null;
        var rise = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        window.Closed += (_, _) =>
        {
            timeout.Stop();
            rise.Stop();
            sound?.Stop();
            player?.Dispose();
            RadioAlarm -= window.Close;
        };

        void PlaySound()
        {
            AlarmLog.Write("playing the alarm sound");
            if (sound is null) SystemSounds.Exclamation.Play();
            else if (loop) sound.PlayLooping();
            else sound.Play();
        }

#pragma warning disable WPF0001
        window.ThemeMode = ThemeMode.System;
#pragma warning restore WPF0001
        _ringing++;
        window.Closed += (_, _) =>
        {
            _ringing--;
            AlarmLog.Write("window closed");
        };
        _ = LogStateAsync($"ring: {text}");
        Wake.Hold(true);
        Wake.ScreenOn();
        window.Show();
        window.Activate();
        timeout.Start();
        if (radio is null)
        {
            PlaySound();
            return;
        }

        RadioAlarm?.Invoke();
        RadioAlarm += window.Close;
        var radioPlayer = player = new RadioPlayer();
        // From quiet to the set volume within half a minute.
        var step = 0;
        void Louder() => player.Volume = (int)Math.Ceiling(ClockSettings.Current.AlarmVolume * Math.Min(++step, 30) / 30.0);
        rise.Tick += (_, _) => Louder();
        radioPlayer.TitleChanged += () => song.Text = $"{radio.Name} · {radioPlayer.Title}";
        radioPlayer.Changed += () =>
        {
            AlarmLog.Write($"radio: {radioPlayer.State}");
            if (radioPlayer.State != RadioState.Failed) return;
            // No internet or station gone: never oversleep, ring the usual way.
            rise.Stop();
            song.Text = L.T($"{radio.Name} nicht erreichbar", $"{radio.Name} not reachable");
            timeout.Stop();
            timeout.Interval = TimeSpan.FromMinutes(2);
            timeout.Start();
            PlaySound();
        };
        Louder();
        rise.Start();

        // Just out of standby the network and the speakers may need a moment.
        var started = false;
        void Begin()
        {
            started = true;
            radioPlayer.Play(radio);
        }
        // A sound device that appears or changes while it rings: the stream starts again on it.
        TypedEventHandler<object, DefaultAudioRenderDeviceChangedEventArgs> moved = (_, _) => window.Dispatcher.BeginInvoke(() =>
        {
            if (started && radioPlayer.State != RadioState.Failed) Begin();
        });
        MediaDevice.DefaultAudioRenderDeviceChanged += moved;
        window.Closed += (_, _) => MediaDevice.DefaultAudioRenderDeviceChanged -= moved;
        _ = WaitAndBeginAsync();

        async Task WaitAndBeginAsync()
        {
            for (var waited = 0; waited < 30 && !(AlarmLog.HasNetwork && AlarmLog.HasSoundDevice); waited++)
            {
                if (waited == 0) AlarmLog.Write("waiting for network and sound device");
                await Task.Delay(1000);
            }
            if (window.IsLoaded && !started) Begin();
        }
    }

    private static async Task LogStateAsync(string what) => AlarmLog.Write($"{what} ({await AlarmLog.StateAsync()})");
}
