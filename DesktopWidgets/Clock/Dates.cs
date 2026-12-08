namespace DesktopWidgets.Clocks;

// Pure date rules, no UI.
public static class Dates
{
    private static readonly string[] Eve =
        ["AT", "DE", "CH", "LI", "PL", "CZ", "SK", "HU", "SI", "DK", "NO", "SE", "FI", "IS", "EE", "LV", "LT"];

    private static readonly string[] Orthodox = ["RU", "BY", "RS", "ME", "MK", "GE", "ET", "EG", "KZ"];

    private static (int Month, int Day, string Name) ChristmasIn(string country) =>
        Eve.Contains(country) ? (12, 24, "Heiligabend")
        : Orthodox.Contains(country) ? (1, 7, "Weihnachten")
        : (12, 25, "Weihnachten");

    // Time left in the given zone; null on the day itself.
    public static (string Name, TimeSpan? Left) Christmas(string country, TimeZoneInfo zone, DateTime utc)
    {
        var (month, day, name) = ChristmasIn(country);
        var local = TimeZoneInfo.ConvertTimeFromUtc(utc, zone);
        var target = new DateTime(local.Year, month, day);
        if (local.Date == target) return (name, null);
        if (local > target) target = target.AddYears(1);
        return (name, Until(target, zone, utc));
    }

    public static (string Name, TimeSpan? Left) NewYear(TimeZoneInfo zone, DateTime utc)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(utc, zone);
        return local is { Month: 1, Day: 1 }
            ? ("Neujahr", null)
            : ("Silvester", Until(new DateTime(local.Year + 1, 1, 1), zone, utc));
    }

    // Through UTC, so a daylight saving switch in between is counted correctly.
    private static TimeSpan Until(DateTime localTarget, TimeZoneInfo zone, DateTime utc) =>
        TimeZoneInfo.ConvertTimeToUtc(localTarget, zone) - utc;

    // Austrian public holidays.
    public static IEnumerable<(DateTime Date, string Name)> Holidays(int year)
    {
        var easter = Easter(year);
        return new (DateTime, string)[]
        {
            (new(year, 1, 1), "Neujahr"),
            (new(year, 1, 6), "Heilige Drei Könige"),
            (easter.AddDays(1), "Ostermontag"),
            (new(year, 5, 1), "Staatsfeiertag"),
            (easter.AddDays(39), "Christi Himmelfahrt"),
            (easter.AddDays(50), "Pfingstmontag"),
            (easter.AddDays(60), "Fronleichnam"),
            (new(year, 8, 15), "Mariä Himmelfahrt"),
            (new(year, 10, 26), "Nationalfeiertag"),
            (new(year, 11, 1), "Allerheiligen"),
            (new(year, 12, 8), "Mariä Empfängnis"),
            (new(year, 12, 25), "Christtag"),
            (new(year, 12, 26), "Stefanitag"),
        };
    }

    public static (DateTime Date, string Name) NextHoliday(DateTime today) =>
        Holidays(today.Year).Concat(Holidays(today.Year + 1))
            .Where(h => h.Date >= today.Date)
            .MinBy(h => h.Date);

    // Gregorian Easter Sunday (Meeus/Jones/Butcher).
    public static DateTime Easter(int year)
    {
        int a = year % 19, b = year / 100, c = year % 100;
        var h = (19 * a + b - b / 4 - (b - (b + 8) / 25 + 1) / 3 + 15) % 30;
        var l = (32 + 2 * (b % 4) + 2 * (c / 4) - h - c % 4) % 7;
        var m = (a + 11 * h + 22 * l) / 451;
        var month = (h + l - 7 * m + 114) / 31;
        return new DateTime(year, month, (h + l - 7 * m + 114) % 31 + 1);
    }
}
