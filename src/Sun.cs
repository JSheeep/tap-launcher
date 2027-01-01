using System;

namespace Winnow;

/// When the sun comes up and goes down, worked out here from the place and the date.
static class Sun
{
    /// In UTC, to about a minute. Null where it doesn't do either that day, and then Up says which.
    public static (DateTime rise, DateTime set)? Times(DateTime day, double lat, double lon, out bool up)
    {
        static double Sin(double d) => Math.Sin(d * Math.PI / 180);
        static double Cos(double d) => Math.Cos(d * Math.PI / 180);
        double j = (day.Date - new DateTime(2000, 1, 1)).Days - lon / 360, m = 357.5291 + 0.98560028 * j;
        double at = m + 1.9148 * Sin(m) + 0.02 * Sin(2 * m) + 0.0003 * Sin(3 * m) + 180 + 102.9372;
        double noon = j + 0.0053 * Sin(m) - 0.0069 * Sin(2 * at), tilt = Math.Asin(Sin(at) * Sin(23.44)) * 180 / Math.PI;
        double x = (Sin(-0.833) - Sin(lat) * Sin(tilt)) / (Cos(lat) * Cos(tilt));
        up = x < -1;
        if (x is < -1 or > 1) return null;
        double half = Math.Acos(x) / (2 * Math.PI);
        var start = new DateTime(2000, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        return (start.AddDays(noon - half), start.AddDays(noon + half));
    }

    /// The same by the clock of this PC.
    public static (DateTime rise, DateTime set)? Here(DateTime day, City c, out bool up) => Times(day, c.Lat, c.Lon, out up) is var (a, b) ? (a.ToLocalTime(), b.ToLocalTime()) : null;

    public static bool Dark(DateTime now, City c) => Here(now.Date, c, out bool up) is var (rise, set) ? now < rise || now >= set : !up;

    /// The next time it comes up. Where it doesn't for a while, tomorrow.
    public static DateTime NextRise(DateTime now, City c) => Here(now.Date, c, out _) is var (today, _) && today > now ? today : Here(now.Date.AddDays(1), c, out _) is var (next, _) ? next : now.Date.AddDays(1).AddHours(7);

    /// What to do now. Last is how this left it. When it's different from that, someone changed it by hand, and then it stays like that until the next day.
    public static (bool? to, bool last, DateTime hold) Step(DateTime now, bool dark, bool? last, DateTime hold, City c)
    {
        if (last is { } l && l != dark) hold = NextRise(now, c);
        if (now < hold) return (null, dark, hold);
        bool want = Dark(now, c);
        return (want != dark ? want : null, want, default);
    }
}
