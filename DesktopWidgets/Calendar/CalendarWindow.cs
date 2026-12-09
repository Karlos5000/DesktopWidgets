using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using DesktopWidgets.Clocks;
using DesktopWidgets.Weather;

namespace DesktopWidgets.Agenda;

// Month view, upcoming appointments and birthdays; each block can be switched off.
public class CalendarWindow : WidgetWindow
{
    private const int MaxAppointments = 30;
    private static readonly CultureInfo De = L.Culture;

    // Passed appointments disappear and "Heute" moves on.
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMinutes(1) };

    private readonly Dictionary<string, double> _scrolled = [];
    private Cards _cards = new(Look.Modern);
    private int _month;          // months away from the current one
    private DateTime? _selected; // day clicked in the month view

    protected override double Corner => new Cards(CalendarSettings.Current.Look).Corner;

    public CalendarWindow() : base("position-calendar", defaultTop: 24, defaultRight: 364)
    {
        Title = "Calendar";

        var settings = new MenuItem { Header = L.T("Einstellungen …", "Settings …") };
        settings.Click += (_, _) => SettingsWindow.Open(SettingsWindow.CalendarTab);
        ContextMenu!.Items.Insert(0, settings);

        _timer.Tick += (_, _) => Render();
        CalendarSettings.Current.Changed += Render;
        CalendarService.Updated += Render;
        Appearance.Changed += Render;
        Closed += (_, _) =>
        {
            _timer.Stop();
            CalendarSettings.Current.Changed -= Render;
            CalendarService.Updated -= Render;
            Appearance.Changed -= Render;
        };
        Render();
        _timer.Start();
    }

    private static bool IsBirthday(Appointment a) =>
        a.AllDay && (a.Title.Contains("Geburtstag", StringComparison.OrdinalIgnoreCase)
                     || a.Title.Contains("birthday", StringComparison.OrdinalIgnoreCase));

    // Austrian public holiday on that day, or null.
    private static string? HolidayOn(DateTime day) => Dates.Holidays(day.Year).FirstOrDefault(h => h.Date == day).Name;

    // Calendar entries on a day; birthdays are handled separately.
    private static IEnumerable<Appointment> AppointmentsOn(DateTime day) => CalendarService.Appointments
        .Where(a => !IsBirthday(a) && a.Start < day.AddDays(1) && (a.End > day || a.Start >= day));

    // Own list plus calendar entries whose title says it is a birthday, from a day on.
    private static IEnumerable<(DateTime Date, string Name, int Age)> BirthdaysFrom(DateTime day)
    {
        var own = CalendarSettings.Current.Birthdays.Select(b =>
        {
            var date = b.Next(day);
            return (Date: date, b.Name, Age: b.Year > 0 ? date.Year - b.Year : 0);
        });
        var fromCalendar = CalendarService.Appointments
            .Where(a => IsBirthday(a) && a.Start >= day)
            .Select(a => (Date: a.Start.Date, Name: a.Title, Age: 0))
            .OrderBy(b => b.Date)
            .DistinctBy(b => b.Name); // a yearly entry only once, with its next date
        return own.Concat(fromCalendar).DistinctBy(b => (b.Date, b.Name)).OrderBy(b => b.Date);
    }

    private void Render()
    {
        var s = CalendarSettings.Current;
        _cards = new Cards(s.Look);
        var wide = s.Layout == Layout.Horizontal;

        var month = s.ShowMonth ? MonthBlock() : null;
        var blocks = new StackPanel { Orientation = wide ? Orientation.Horizontal : Orientation.Vertical };
        if (month is not null && wide) blocks.Children.Add(month);
        // The clicked day: below the month, or first in the scrolling part.
        if (month is not null && _selected is { } chosen)
        {
            if (wide) ((StackPanel)month.Child).Children.Add(DayDetails(chosen));
            else blocks.Children.Add(_cards.Tile(DayDetails(chosen)));
        }
        if (s.ShowAppointments) blocks.Children.Add(AppointmentBlock());
        if (s.ShowBirthdays) blocks.Children.Add(BirthdayBlock());
        if (month is null && blocks.Children.Count == 0)
            blocks.Children.Add(_cards.Tile(_cards.Text(L.T("Alles ausgeblendet.\nRechtsklick → Einstellungen", "Everything is hidden.\nRight-click → Settings"), 13)));
        if (wide)
            foreach (Border tile in blocks.Children) tile.Width = 300;

        var root = new DockPanel();
        if (CalendarService.Status != "")
        {
            var status = _cards.Text($"{CalendarService.Status}  ⟳", 10);
            status.Foreground = _cards.Theme.Footer;
            status.MaxWidth = 300; // a long message must not widen the widget
            // A click loads the accounts right away.
            var reload = Flat(status, () => _ = CalendarService.RefreshAsync());
            reload.ToolTip = L.T("Jetzt aktualisieren", "Refresh now");
            reload.Margin = new Thickness(6, 4, 6, 0);
            reload.HorizontalAlignment = HorizontalAlignment.Left;
            DockPanel.SetDock(reload, Dock.Bottom);
            root.Children.Add(reload);
        }
        if (month is not null && !wide)
        {
            DockPanel.SetDock(month, Dock.Top);
            root.Children.Add(month);
        }
        root.Children.Add(wide ? blocks : _cards.Scroll(blocks, _scrolled, "calendar"));

        var frame = _cards.Frame(root);
        if (wide) frame.Width = double.NaN;
        else frame.Height = s.Height;
        ShowScaled(frame, s.Size);
    }

    private Border MonthBlock()
    {
        var s = CalendarSettings.Current;
        var today = DateTime.Today;
        var first = new DateTime(today.Year, today.Month, 1).AddMonths(_month);
        var monday = first.AddDays(-(((int)first.DayOfWeek + 6) % 7));
        var birthdays = s.ShowBirthdays ? BirthdaysFrom(monday).Select(b => b.Date).ToHashSet() : [];

        var header = new DockPanel();
        var back = Flat("‹", () => Turn(-1));
        var next = Flat("›", () => Turn(1));
        back.Width = next.Width = 28;
        DockPanel.SetDock(back, Dock.Left);
        DockPanel.SetDock(next, Dock.Right);
        header.Children.Add(back);
        header.Children.Add(next);
        // A click on the name returns to the current month.
        header.Children.Add(Flat(first.ToString("MMMM yyyy", De), () => Turn(-_month)));

        var grid = new UniformGrid { Columns = 8, Margin = new Thickness(0, 4, 0, 0) };
        foreach (var name in new[] { L.T("KW", "Wk"), "Mo", L.T("Di", "Tu"), L.T("Mi", "We"), L.T("Do", "Th"), "Fr", "Sa", L.T("So", "Su") })
            grid.Children.Add(_cards.Text(name, 10, muted: true, align: TextAlignment.Center));

        for (var day = monday; day < monday.AddDays(42); day = day.AddDays(1))
        {
            if (day.DayOfWeek == DayOfWeek.Monday)
            {
                var week = _cards.Text($"{ISOWeek.GetWeekOfYear(day)}", 10, muted: true, align: TextAlignment.Center);
                week.VerticalAlignment = VerticalAlignment.Center;
                grid.Children.Add(week);
            }
            grid.Children.Add(DayCell(day, day.Month == first.Month, day.DayOfWeek == DayOfWeek.Sunday || HolidayOn(day) is not null,
                s.ShowAppointments && AppointmentsOn(day).Any(), day.Month == first.Month && birthdays.Contains(day)));
        }

        var panel = new StackPanel();
        panel.Children.Add(header);
        panel.Children.Add(grid);
        return _cards.Tile(panel);
    }

    private void Turn(int months)
    {
        // Appointments are loaded for two months back and a year ahead.
        _month = Math.Clamp(_month + months, -2, 12);
        _selected = null;
        Render();
    }

    private Button DayCell(DateTime day, bool inMonth, bool holiday, bool appointment, bool birthday)
    {
        var isToday = day == DateTime.Today;
        var color = isToday ? (_cards.Theme.Kind == Look.Lcd ? _cards.Theme.Tile : _cards.Theme.Light ? Brushes.White : Brushes.Black) : _cards.Theme.Text;

        var number = _cards.Text($"{day.Day}", 12, muted: !inMonth, align: TextAlignment.Center);
        if (isToday) number.Foreground = color;
        // Dots below the number: Sundays and holidays in red, appointments in the text colour, birthdays in orange.
        var dots = new StackPanel { Orientation = Orientation.Horizontal, Height = 5, HorizontalAlignment = HorizontalAlignment.Center };
        if (holiday) dots.Children.Add(new Ellipse { Width = 5, Height = 5, Margin = new Thickness(1, 0, 1, 0), Fill = Brushes.Red });
        if (appointment) dots.Children.Add(new Ellipse { Width = 4, Height = 4, Margin = new Thickness(1, 0, 1, 0), Fill = color });
        if (birthday) dots.Children.Add(new Ellipse { Width = 5, Height = 5, Margin = new Thickness(1, 0, 1, 0), Fill = Brushes.Orange });

        var content = new StackPanel();
        content.Children.Add(number);
        content.Children.Add(dots);

        var cell = Flat(content, () =>
        {
            _selected = _selected == day ? null : day;
            _scrolled.Clear(); // the day appears at the top
            Render();
        });
        cell.Margin = new Thickness(1);
        if (isToday) cell.Background = _cards.Theme.Text;
        if (_selected == day) cell.BorderBrush = _cards.Theme.Text;
        return cell;
    }

    private StackPanel DayDetails(DateTime day)
    {
        var s = CalendarSettings.Current;
        var rows = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        rows.Children.Add(Header(day.ToString(L.T("dddd, d. MMMM", "dddd, d MMMM"), De), day));
        if (HolidayOn(day) is { } holiday)
        {
            var row = Row("●", holiday, "");
            ((TextBlock)row.Children[0]).Foreground = Brushes.Red;
            rows.Children.Add(row);
        }
        if (s.ShowBirthdays)
            foreach (var b in BirthdaysFrom(day).Where(b => b.Date == day))
                rows.Children.Add(Row("🎂", b.Name + (b.Age > 0 ? L.T($" (wird {b.Age})", $" (turns {b.Age})") : ""), ""));
        if (s.ShowAppointments)
            foreach (var a in AppointmentsOn(day).OrderByDescending(a => a.AllDay).ThenBy(a => a.Start))
                rows.Children.Add(Row(a.AllDay ? L.T("ganzt.", "all day") : a.Start.ToString("HH:mm", De), a.Title, a.Location,
                    a.Id == "" ? null : a));
        if (rows.Children.Count == 1) rows.Children.Add(_cards.Text(L.T("Nichts eingetragen", "Nothing entered"), 12, muted: true));
        return rows;
    }

    // Title line with a button for a new appointment.
    private DockPanel Header(string text, DateTime day)
    {
        var header = new DockPanel();
        var add = Flat(L.T("+ Termin", "+ Event"), () => EventDialog.Open(day));
        add.FontSize = 11;
        add.Padding = new Thickness(0);
        add.BorderBrush = _cards.Theme.Muted;
        add.Width = 66;
        DockPanel.SetDock(add, Dock.Right);
        header.Children.Add(add);
        header.Children.Add(_cards.Text(text, 11, muted: true));
        return header;
    }

    private DockPanel Row(string when, string title, string location, Appointment? deletable = null)
    {
        var row = new DockPanel { Margin = new Thickness(0, 3, 0, 0) };
        var time = _cards.Text(when, 13);
        time.Width = 52;
        DockPanel.SetDock(time, Dock.Left);
        row.Children.Add(time);

        if (deletable is not null)
        {
            var remove = Flat("✕", async () => await DeleteAsync(deletable));
            remove.Width = 22;
            remove.Height = 22;
            remove.VerticalAlignment = VerticalAlignment.Top;
            DockPanel.SetDock(remove, Dock.Right);
            row.Children.Add(remove);
        }

        var what = new StackPanel();
        what.Children.Add(_cards.Text(title, 13));
        if (location != "") what.Children.Add(_cards.Text(location, 11, muted: true));
        row.Children.Add(what);
        return row;
    }

    private static async Task DeleteAsync(Appointment a)
    {
        var where = a.Source switch { "google" => L.T("aus Google Kalender", "from Google Calendar"), "outlook" => L.T("aus Outlook", "from Outlook"), _ => L.T("auf diesem PC", "from this PC") };
        if (MessageBox.Show(L.T($"\"{a.Title}\" {where} löschen?\nBei Serien nur diesen einen Termin.", $"Delete \"{a.Title}\" {where}?\nFor a series only this one event."), L.T("Termin löschen", "Delete event"),
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        try
        {
            await CalendarService.DeleteAsync(a);
        }
        catch (Exception e)
        {
            MessageBox.Show(L.T($"Nicht gelöscht: {e.Message}", $"Not deleted: {e.Message}"), L.T("Termin löschen", "Delete event"));
        }
    }

    private Border AppointmentBlock()
    {
        var s = CalendarSettings.Current;
        var now = DateTime.Now;
        var upcoming = CalendarService.Appointments
            .Where(a => !IsBirthday(a) && a.End > now && a.Start < now.Date.AddDays(s.Days))
            .ToList();

        var rows = new StackPanel();
        rows.Children.Add(Header(L.T("Termine", "Events"), now.Date));
        if (upcoming.Count == 0 && !CalendarService.Status.StartsWith(L.T("Nicht", "Not")))
            rows.Children.Add(_cards.Text(L.T($"Keine Termine in den nächsten {s.Days} Tagen", $"No events in the next {s.Days} days"), 13));

        // A running multi-day appointment is listed under today.
        foreach (var day in upcoming.Take(MaxAppointments).GroupBy(a => a.Start < now.Date ? now.Date : a.Start.Date))
        {
            var title = _cards.Text(day.Key == now.Date ? L.T("Heute", "Today")
                : day.Key == now.Date.AddDays(1) ? L.T("Morgen", "Tomorrow")
                : day.Key.ToString(L.T("dddd, d. MMM", "dddd, d MMM"), De), 11, muted: true);
            title.Margin = new Thickness(0, 7, 0, 0);
            rows.Children.Add(title);
            foreach (var a in day.OrderByDescending(a => a.AllDay).ThenBy(a => a.Start))
                rows.Children.Add(Row(a.AllDay ? L.T("ganzt.", "all day") : a.Start.ToString("HH:mm", De), a.Title, a.Location));
        }
        if (upcoming.Count > MaxAppointments)
            rows.Children.Add(_cards.Text(L.T($"+ {upcoming.Count - MaxAppointments} weitere", $"+ {upcoming.Count - MaxAppointments} more"), 10, muted: true));
        return _cards.Tile(rows);
    }

    private Border BirthdayBlock()
    {
        var today = DateTime.Today;
        // All of the month shown above, also the ones already over.
        var first = new DateTime(today.Year, today.Month, 1).AddMonths(_month);
        var inMonth = BirthdaysFrom(first).Where(b => b.Date < first.AddMonths(1)).ToList();

        var rows = new StackPanel();
        rows.Children.Add(_cards.Text(L.T("Geburtstage im ", "Birthdays in ") + first.ToString("MMMM", De), 11, muted: true));
        if (inMonth.Count == 0) rows.Children.Add(_cards.Text(L.T("Keine in diesem Monat", "None this month"), 13));

        foreach (var (date, name, age) in inMonth)
        {
            var days = (date - today).Days;
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
            var when = _cards.Text(days < 0 ? L.T("vorbei", "passed") : days == 0 ? L.T("heute!", "today!") : days == 1 ? L.T("morgen", "tomorrow") : L.T($"in {days} Tagen", $"in {days} days"), 12,
                muted: days is < 0 or > 1, align: TextAlignment.Right);
            DockPanel.SetDock(when, Dock.Right);
            row.Children.Add(when);

            var who = new StackPanel();
            who.Children.Add(_cards.Text(name, days == 0 ? 16 : 13));
            who.Children.Add(_cards.Text(date.ToString(L.T("d. MMMM", "d MMMM"), De) + (age > 0 ? $" · {(days < 0 ? L.T("wurde", "turned") : L.T("wird", "turns"))} {age}" : ""), 11, muted: true));
            row.Children.Add(who);
            rows.Children.Add(row);
        }
        return _cards.Tile(rows);
    }

    // Button without chrome; a click on it does not drag the widget.
    private Button Flat(object content, Action action)
    {
        var button = _cards.Button(content);
        button.Click += (_, _) => action();
        return button;
    }
}
