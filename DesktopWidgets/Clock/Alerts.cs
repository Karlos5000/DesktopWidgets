using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace DesktopWidgets.Clocks;

// Alarms, countdown timer and stopwatch live here, not in the widget:
// they keep running (and ringing) while the clock widget is switched off.
public static class Alerts
{
    private static readonly DispatcherTimer Ticker = new() { Interval = TimeSpan.FromSeconds(1) };
    private static DateTime _checked = DateTime.Now;
    private static (DateTime At, string Text, string Sound, bool Loop)? _snoozed;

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
        Ticker.Tick += (_, _) => Check();
        Ticker.Start();
    }

    private static void Check()
    {
        var now = DateTime.Now;
        if (_timerEnd is { } end && DateTime.UtcNow >= end)
        {
            ResetTimer();
            Ring("Timer abgelaufen");
        }
        if (_snoozed is { } snooze && now >= snooze.At)
        {
            _snoozed = null;
            Ring(snooze.Text, snooze.Sound, snooze.Loop);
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
                Ring($"Wecker {alarm.Time}");
                if (!alarm.Daily)
                {
                    alarm.Enabled = false;
                    changed = true;
                }
            }
        }
        _checked = now;
        if (changed) ClockSettings.Current.Save();
    }

    internal static void Ring(string text, string soundName = "Alarm01.wav", bool loop = true)
    {
        var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Media", soundName);
        var sound = File.Exists(file) ? new SoundPlayer(file) : null;

        var stop = new Button { Content = "Stopp", Padding = new Thickness(24, 6, 24, 6), Margin = new Thickness(6), IsDefault = true };
        var later = new Button { Content = "5 Minuten später", Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(6) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        buttons.Children.Add(stop);
        buttons.Children.Add(later);
        var panel = new StackPanel { Margin = new Thickness(28) };
        panel.Children.Add(new TextBlock { Text = text, FontSize = 26, MaxWidth = 460, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 16) });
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
        // Give up after two minutes instead of ringing forever.
        var timeout = new DispatcherTimer { Interval = TimeSpan.FromMinutes(2) };
        timeout.Tick += (_, _) => window.Close();
        stop.Click += (_, _) => window.Close();
        later.Click += (_, _) =>
        {
            _snoozed = (DateTime.Now.AddMinutes(5), text, soundName, loop);
            window.Close();
        };
        window.Closed += (_, _) =>
        {
            timeout.Stop();
            sound?.Stop();
        };

#pragma warning disable WPF0001
        window.ThemeMode = ThemeMode.System;
#pragma warning restore WPF0001
        window.Show();
        window.Activate();
        timeout.Start();
        if (sound is null) SystemSounds.Exclamation.Play();
        else if (loop) sound.PlayLooping();
        else sound.Play();
    }
}
