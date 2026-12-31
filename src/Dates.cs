using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Winnow;

/// "90 days from today", "days until march 3", "3pm pst in est", "time in tokyo".
static class Dates
{
    static readonly CultureInfo en = CultureInfo.InvariantCulture;
    static readonly string[] months = ["jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec"];
    static readonly string[] days = ["sunday", "monday", "tuesday", "wednesday", "thursday", "friday", "saturday"];
    const string month = "(?:jan(?:uary)?|feb(?:ruary)?|mar(?:ch)?|apr(?:il)?|may|june?|july?|aug(?:ust)?|sept?(?:ember)?|oct(?:ober)?|nov(?:ember)?|dec(?:ember)?)";

    enum Near { Any, Ahead, Behind }

    /// A day the way people write it. Without a year it's the nearest one, or the next or last when that's what is meant.
    static DateTime? Day(string s, DateTime today, Near near, bool dayFirst)
    {
        s = Regex.Replace(s.Trim(), "^(?:the|on) ", "").TrimEnd('?', '.');
        if (s is "today" or "now") return today;
        if (s == "tomorrow") return today.AddDays(1);
        if (s == "yesterday") return today.AddDays(-1);
        if (Regex.Match(s, "^(next |this |last )?(sun|mon|tues?|wed(?:nes)?|thu(?:rs)?|fri|sat(?:ur)?)(?:day)?$") is { Success: true } w)
        {
            int d = Array.FindIndex(days, x => x.StartsWith(w.Groups[2].Value[..3])), ahead = (d - (int)today.DayOfWeek + 7) % 7;
            if (near == Near.Behind || w.Groups[1].Value == "last ") return today.AddDays(ahead == 0 ? -7 : ahead - 7);
            return today.AddDays(ahead == 0 ? 7 : ahead);
        }
        if (Regex.Match(s, @"^(\d{4})-(\d{1,2})-(\d{1,2})$") is { Success: true } iso) return Make(iso.Groups[1].Value, iso.Groups[2].Value, iso.Groups[3].Value);
        string y = "", mo, da;
        if (Regex.Match(s, $@"^({month})\.? (\d{{1,2}})(?:st|nd|rd|th)?(?:,? (\d{{4}}))?$") is { Success: true } a) (mo, da, y) = (Number(a.Groups[1].Value), a.Groups[2].Value, a.Groups[3].Value);
        else if (Regex.Match(s, $@"^(\d{{1,2}})(?:st|nd|rd|th)?(?: of)? ({month})\.?(?:,? (\d{{4}}))?$") is { Success: true } b) (mo, da, y) = (Number(b.Groups[2].Value), b.Groups[1].Value, b.Groups[3].Value);
        else if (Regex.Match(s, @"^(\d{1,2})[/.](\d{1,2})(?:[/.](\d{4}|\d\d))?$") is { Success: true } c)
        {
            (mo, da, y) = dayFirst ? (c.Groups[2].Value, c.Groups[1].Value, c.Groups[3].Value) : (c.Groups[1].Value, c.Groups[2].Value, c.Groups[3].Value);
            if (y.Length == 2) y = "20" + y;
        }
        else return null;
        if (y != "") return Make(y, mo, da);
        var around = Enumerable.Range(today.Year - 4, 9).Select(n => Make(n.ToString(), mo, da)).OfType<DateTime>().ToList(); // February 29 isn't in every year
        if (near == Near.Ahead) around.RemoveAll(d => d < today);
        if (near == Near.Behind) around.RemoveAll(d => d > today);
        return around.Count == 0 ? null : around.MinBy(d => Math.Abs((d - today).TotalDays));

        static string Number(string name) => (Array.FindIndex(months, name.StartsWith) + 1).ToString();
        static DateTime? Make(string y, string m, string d) => int.Parse(m) is >= 1 and <= 12 and var mm && int.Parse(y) is > 0 and var yy && int.Parse(d) is >= 1 and var dd && dd <= DateTime.DaysInMonth(yy, mm) ? new(yy, mm, dd) : null;
    }

    static string Long(DateTime d) => d.ToString("dddd, MMMM d, yyyy", en);
    static string Many(int n, string what) => $"{n:#,0} {what}{(n == 1 ? "" : "s")}";

    static DateTime? Move(DateTime d, int n, string unit)
    {
        try
        {
            if (unit.StartsWith("week") && !unit.StartsWith("weekday")) return d.AddDays(7 * n);
            if (unit.StartsWith("month")) return d.AddMonths(n);
            if (unit.StartsWith("year")) return d.AddYears(n);
            if (unit.StartsWith("day")) return d.AddDays(n);
            if (Math.Abs(n) > 5000) return null;
            for (int step = Math.Sign(n), left = Math.Abs(n); left > 0;) // Monday to Friday. Holidays aren't known here
            {
                d = d.AddDays(step);
                if (d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)) left--;
            }
            return d;
        }
        catch (ArgumentOutOfRangeException) { return null; }
    }

    public static (string answer, string from)? Read(string text, DateTime now, bool dayFirst = false)
    {
        string q = Regex.Replace(text.Trim().ToLowerInvariant(), @"\s+", " ").TrimEnd('?');
        q = Regex.Replace(q, "^(?:what is|what's|whats|when is|when's) (?=\\d|an? )", "");
        var today = now.Date;
        const string unit = "(?<u>(?:business |working |week ?)?days?|weeks?|months?|years?)";
        var m = Regex.Match(q, $@"^(?<n>\d{{1,5}}|an?) {unit} (?<w>from|after|before|ago)(?: (?<d>.+))?$");
        if (m.Success && (m.Groups["w"].Value == "ago") != m.Groups["d"].Success)
        {
            if (m.Groups["w"].Value != "ago" && Day(m.Groups["d"].Value, today, Near.Any, dayFirst) is null) return null;
            var start = m.Groups["w"].Value == "ago" ? today : Day(m.Groups["d"].Value, today, Near.Any, dayFirst)!.Value;
            int n = int.TryParse(m.Groups["n"].Value, out int x) ? x : 1;
            if (Move(start, m.Groups["w"].Value is "ago" or "before" ? -n : n, m.Groups["u"].Value) is not { } there) return null;
            return (Long(there), start == today ? "" : (m.Groups["w"].Value == "before" ? "Before " : "From ") + start.ToString("MMM d, yyyy", en));
        }
        m = Regex.Match(q, $@"^(?:how many )?(?<u>days?|weeks?|months?) (?<w>until|till|til|to|since|between|from)(?: it's| it is)? (?<d>.+?)(?: (?:and|to|until) (?<e>.+))?$");
        if (m.Success)
        {
            string w = m.Groups["w"].Value;
            bool two = m.Groups["e"].Success;
            if (two != w is "between" or "from" && !(two == (w is "between" or "from"))) return null;
            var near = two ? Near.Any : w == "since" ? Near.Behind : Near.Ahead;
            if (Day(m.Groups["d"].Value, today, near, dayFirst) is not { } a) return null;
            DateTime b = today;
            if (two)
            {
                if (Day(m.Groups["e"].Value, a, Near.Ahead, dayFirst) is not { } e) return null;
                b = e;
            }
            int n = Math.Abs((a - b).Days);
            string says = two ? $"{a.ToString("MMM d, yyyy", en)} to {b.ToString("MMM d, yyyy", en)}" : (w == "since" ? "Since " : "Until ") + Long(a);
            string weeks = n >= 7 ? n % 7 == 0 ? Many(n / 7, "week") : $"{Many(n / 7, "week")}, {Many(n % 7, "day")}" : Many(n, "day");
            return m.Groups["u"].Value.StartsWith("day") ? (Many(n, "day"), says) : (weeks, says);
        }
        m = Regex.Match(q, "^(?:what|which) (?:day|weekday)(?: of the week)? (?<t>is|was)(?: it on)? (?<d>.+)$");
        if (m.Success && Day(m.Groups["d"].Value, today, m.Groups["t"].Value == "is" ? Near.Ahead : Near.Behind, dayFirst) is { } on) return (Long(on), "");
        return null;
    }

    // ---------- time elsewhere ----------
    static readonly (string zone, string name, string words)[] places =
    [
        ("America/New_York", "Eastern Time", "est|edt|et|eastern"), ("America/Chicago", "Central Time", "cst|cdt|ct|central"), ("America/Denver", "Mountain Time", "mst|mdt|mt|mountain"), ("America/Los_Angeles", "Pacific Time", "pst|pdt|pt|pacific"),
        ("America/Anchorage", "Alaska", "akst|alaska|anchorage"), ("Pacific/Honolulu", "Hawaii", "hst|hawaii|honolulu"), ("UTC", "UTC", "utc|gmt|zulu"), ("Europe/London", "London", "bst|uk|england|london|scotland"), ("Europe/Paris", "Central Europe", "cet|cest"),
        ("Asia/Kolkata", "India", "ist|india|mumbai|delhi|new delhi|bangalore"), ("Asia/Tokyo", "Japan", "jst|japan"), ("Asia/Tokyo", "Tokyo", "tokyo"), ("Asia/Seoul", "Seoul", "kst|korea|south korea|seoul"), ("Asia/Shanghai", "China", "china|beijing|shanghai|shenzhen"), ("Australia/Sydney", "Sydney", "aest|aedt|sydney|melbourne|australia"),
        ("America/New_York", "New York", "new york|nyc|ny|new jersey|nj|boston|miami|atlanta|florida|philadelphia"), ("America/Chicago", "Chicago", "chicago|texas|dallas|houston|austin"), ("America/Denver", "Denver", "denver|colorado"), ("America/Phoenix", "Arizona", "phoenix|arizona"), ("America/Los_Angeles", "California", "la|los angeles|california|san francisco|sf|san diego|seattle|las vegas|vegas|portland"),
        ("America/Toronto", "Toronto", "toronto|montreal|ottawa"), ("America/Vancouver", "Vancouver", "vancouver"), ("America/Havana", "Cuba", "cuba|havana"), ("America/Santo_Domingo", "Dominican Republic", "dominican republic|santo domingo"), ("America/Puerto_Rico", "Puerto Rico", "puerto rico|san juan"), ("America/Mexico_City", "Mexico City", "mexico|mexico city"), ("America/Bogota", "Colombia", "colombia|bogota"), ("America/Sao_Paulo", "São Paulo", "brazil|sao paulo|rio"), ("America/Argentina/Buenos_Aires", "Buenos Aires", "argentina|buenos aires"),
        ("Europe/Dublin", "Dublin", "ireland|dublin"), ("Europe/Lisbon", "Lisbon", "portugal|lisbon"), ("Europe/Madrid", "Spain", "spain|madrid|barcelona"), ("Europe/Paris", "Paris", "france|paris"), ("Europe/Berlin", "Germany", "germany|berlin|munich"), ("Europe/Rome", "Italy", "italy|rome|milan"), ("Europe/Amsterdam", "Amsterdam", "netherlands|amsterdam"), ("Europe/Brussels", "Brussels", "belgium|brussels"), ("Europe/Zurich", "Zurich", "switzerland|zurich"), ("Europe/Stockholm", "Stockholm", "sweden|stockholm"), ("Europe/Oslo", "Oslo", "norway|oslo"), ("Europe/Copenhagen", "Copenhagen", "denmark|copenhagen"), ("Europe/Warsaw", "Warsaw", "poland|warsaw"), ("Europe/Athens", "Athens", "greece|athens"), ("Europe/Istanbul", "Istanbul", "turkey|istanbul"), ("Europe/Kiev", "Kyiv", "ukraine|kyiv|kiev"), ("Europe/Moscow", "Moscow", "moscow|russia"),
        ("Africa/Cairo", "Cairo", "egypt|cairo"), ("Africa/Lagos", "Lagos", "nigeria|lagos"), ("Africa/Nairobi", "Nairobi", "kenya|nairobi"), ("Africa/Johannesburg", "Johannesburg", "south africa|johannesburg|cape town"), ("Asia/Dubai", "Dubai", "dubai|uae|abu dhabi"), ("Asia/Jerusalem", "Israel", "israel|tel aviv|jerusalem"), ("Asia/Bangkok", "Bangkok", "thailand|bangkok"), ("Asia/Singapore", "Singapore", "singapore"), ("Asia/Hong_Kong", "Hong Kong", "hong kong"), ("Asia/Taipei", "Taiwan", "taiwan|taipei"), ("Asia/Manila", "Philippines", "philippines|manila"), ("Asia/Jakarta", "Jakarta", "indonesia|jakarta"), ("Asia/Ho_Chi_Minh", "Vietnam", "vietnam|hanoi|saigon"), ("Pacific/Auckland", "New Zealand", "new zealand|auckland")
    ];
    static readonly Dictionary<string, (string zone, string name)> byPlace = places.SelectMany(p => p.words.Split('|').Select(w => (w, p.zone, p.name))).GroupBy(x => x.w).ToDictionary(g => g.Key, g => (g.First().zone, g.First().name));

    public static IEnumerable<string> Places => byPlace.Keys;

    static (TimeZoneInfo zone, string name)? Place(string s)
    {
        s = Regex.Replace(s.Trim().TrimEnd('?'), @"(?<=.) time$", "");
        if (!byPlace.TryGetValue(s, out var p)) return null;
        try { return (TimeZoneInfo.FindSystemTimeZoneById(p.zone), p.name); } catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException) { return null; }
    }

    /// Turns a time over there into one here, or the other way around. Here is this PC's own zone.
    public static (string answer, string from)? Elsewhere(string text, DateTime now, TimeZoneInfo here)
    {
        string q = Regex.Replace(text.Trim().ToLowerInvariant(), @"\s+", " ").TrimEnd('?');
        q = Regex.Replace(q, "^(?:what is|what's|whats) ", "");
        var utc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(now, DateTimeKind.Unspecified), here);
        // The time there now
        var m = Regex.Match(q, "^(?:the )?(?:what )?(?:current )?(?:time(?: is it)?(?: now)?|now) in (?<p>.+)$");
        if (!m.Success) m = Regex.Match(q, "^(?<p>.+) time(?: now)?$");
        if (m.Success && Place(m.Groups["p"].Value) is { } p)
        {
            var there = TimeZoneInfo.ConvertTimeFromUtc(utc, p.zone);
            return (Clock(there), $"in {p.name}{Which(there, now)}");
        }
        m = Regex.Match(q, @"^(?<h>\d{1,2})(?::(?<m>\d\d))? ?(?<x>am|pm|a|p)?(?: (?<a>[a-z .]+?))??(?: (?:in|to) (?<b>[a-z .]+))?$");
        bool noon = false;
        if (!m.Success) { m = Regex.Match(q, @"^(?<n>noon|midnight)(?: (?<a>[a-z .]+?))??(?: (?:in|to) (?<b>[a-z .]+))?$"); noon = m.Success; }
        if (!m.Success || !m.Groups["a"].Success && !m.Groups["b"].Success) return null;
        int h, min = 0;
        if (noon) h = m.Groups["n"].Value == "noon" ? 12 : 0;
        else
        {
            if (!m.Groups["x"].Success && !m.Groups["m"].Success) return null; // "3 in tokyo" could be anything
            h = int.Parse(m.Groups["h"].Value);
            if (m.Groups["m"].Success) min = int.Parse(m.Groups["m"].Value);
            if (min > 59 || h > 23 || m.Groups["x"].Success && h is 0 or > 12 && m.Groups["x"].Success) return null;
            if (m.Groups["x"].Success) h = h % 12 + (m.Groups["x"].Value[0] == 'p' ? 12 : 0);
        }
        (TimeZoneInfo zone, string name)? a = m.Groups["a"].Success ? Place(m.Groups["a"].Value) : (here, "here"), b = m.Groups["b"].Success ? m.Groups["b"].Value is "here" or "my time" ? (here, "here") : Place(m.Groups["b"].Value) : (here, "here");
        if (a is not { } from || b is not { } to) return null;
        var day = TimeZoneInfo.ConvertTimeFromUtc(utc, from.zone).Date;
        var at = DateTime.SpecifyKind(day.AddHours(h).AddMinutes(min), DateTimeKind.Unspecified);
        if (from.zone.IsInvalidTime(at)) return null;
        var then = TimeZoneInfo.ConvertTime(at, from.zone, to.zone);
        return (Clock(then), $"{(to.name == "here" ? "here" : "in " + to.name)}{Which(then, at)}, when it's {Clock(at)} {(from.name == "here" ? "here" : "in " + from.name)}");
    }

    static string Clock(DateTime t) => t.ToString("h:mm tt", en);
    static string Which(DateTime there, DateTime then) => there.Date > then.Date ? " the next day" : there.Date < then.Date ? " the day before" : "";
}
