using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Winnow;

sealed class City { public string Name { get; set; } = ""; public string Region { get; set; } = ""; public double Lat { get; set; } public double Lon { get; set; } }

/// What's asked about the weather. Kind: weather, rain, snow, jacket, sunset or sunrise. When: now, today, tonight, week, weekend, "day 2" or "hour 17" with the day after it.
sealed record WeatherAsk(string Kind, string When, string Place);

sealed record Hour(DateTime At, double Temp, int Rain, int Code);
sealed record Day(DateTime Date, double High, double Low, int Rain, int Code, DateTime Sunrise, DateTime Sunset);
sealed record Forecast(double Temp, double Feels, double Wind, int Code, bool Light, TimeSpan Offset, List<Hour> Hours, List<Day> Days);

/// Forecasts from Open-Meteo.com, only when you ask about the weather. It gets the place, rounded to about a kilometer, and nothing else you typed.
static class Weather
{
    const RegexOptions Any = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    static readonly CultureInfo en = CultureInfo.InvariantCulture;
    static readonly string[] days = ["sunday", "monday", "tuesday", "wednesday", "thursday", "friday", "saturday"];

    static readonly string[] about = ["weather", "forecast", "temp", "hot", "cold", "warm", "chilly", "nice", "windy", "sunny", "high", "low", "rain", "snow", "umbrella", "jacket", "coat", "sweater", "hoodie", "sun"];

    public static WeatherAsk? Read(string text, DateTime now)
    {
        if (!about.Any(w => text.Contains(w, StringComparison.OrdinalIgnoreCase))) return null; // most of what's typed, so the patterns below are never even read
        string q = " " + Regex.Replace(Wishes.Loosen(text).ToLowerInvariant().TrimEnd('?', ' ', '.'), @"\s+", " ") + " ";
        string when = "";
        bool Take(string pattern, Func<Match, string> to)
        {
            if (when != "" || Regex.Match(q, $" (?:{pattern})(?= )", Any) is not { Success: true } m) return false;
            when = to(m);
            q = q.Remove(m.Index, m.Length);
            return true;
        }
        int Ahead(string day) => ((Array.FindIndex(days, d => d.StartsWith(day[..3])) - (int)now.DayOfWeek + 7) % 7) is var n && n == 0 ? 7 : n;
        string clock = "";
        if (Regex.Match(q, @" (?:at|around|by) (?<h>\d{1,2})(?::\d\d)? ?(?<x>am|pm)(?= )| (?:at |around )?(?<n>noon|midnight)(?= )", Any) is { Success: true } c)
        {
            int h = c.Groups["n"].Success ? c.Groups["n"].Value == "noon" ? 12 : 0 : int.Parse(c.Groups["h"].Value) % 12 + (c.Groups["x"].Value == "pm" ? 12 : 0);
            clock = "hour " + h;
            q = q.Remove(c.Index, c.Length);
        }
        const string day = "(?:sun|mon|tues?|wed(?:nes)?|thu(?:rs)?|fri|sat(?:ur)?)day";
        _ = Take("tomorrow night", _ => "night 1") || Take("(?:tomorrow)(?: (?:morning|afternoon|evening))?", _ => "day 1") || Take("tonight", _ => "tonight") || Take("(?:right )?now|currently", _ => "now") || Take("(?:later )?today|this (?:morning|afternoon|evening)", _ => "today")
            || Take("(?:on |over |for )?(?:this |the )?weekend", _ => "weekend") || Take("(?:for )?(?:this |the |next )?(?:week|7 days|few days)|(?:next )?(?:7|five|5|10)[ -]days?", _ => "week") || Take($"(?:on |this |next )?(?<d>{day})", m => "day " + Ahead(m.Groups["d"].Value));
        if (clock != "") when = clock + " " + (when.StartsWith("day ") ? when[4..] : int.Parse(clock[5..]) <= now.Hour && when == "" ? "1" : "0");
        q = q.Trim();
        const string outside = "(?: (?:outside|out|like|there|gonna be|going to be))*", inPlace = "(?: (?:in|for|at|near) (?<p>.+?))?";
        string Place(Match m) => Regex.Replace(m.Groups["p"].Value.Trim(), "^(?:my (?:area|city|town)|here|me)$", "");
        bool There(Match m) => m.Success && !Regex.IsMatch(m.Groups["p"].Value, @"\d{3,4}[^\d]|^\d{1,3}$");
        Match M(string p) => Regex.Match(q, "^(?:" + p + ")$", Any);

        var m = M($"(?:what(?:'s|s| is| will)?(?: the)? |how(?:'s|s| is)(?: the)? |show(?: me)?(?: the)? |the )?(?:weather|forecast)(?: (?:forecast|report))?(?: be)?{outside}{inPlace}");
        if (There(m)) return new("weather", when == "" ? "now" : when, Place(m));
        m = M(@"weather (?<p>(?!app\b|city$|units?\b|settings\b|widget|channel|radar|icon|station|map|underground|update|alert|site|website|service|api|vane)[a-z][a-z .,'-]{2,})|(?<p>[a-z][a-z .,'-]{2,}?) (?:weather|forecast)");
        if (There(m) && !Regex.IsMatch(m.Groups["p"].Value, @"\b(?:the|is|my|of|and|sales|budget|like|google|open)\b")) return new("weather", when == "" ? "now" : when, Place(m));
        m = M($"(?:what(?:'s|s| is)(?: the)? |the )?(?:temperature|temp)(?: (?:outside|out|like))+{inPlace}|(?:what(?:'s|s| is)(?: the)? |the )?(?:temperature|temp) (?:in|for|at|near) (?<p>.+?)|how (?:cold|hot|warm|chilly)(?: is| will)? it(?: be)?{outside}{inPlace}|(?:is|will) it (?:be )?(?:cold|hot|warm|chilly|nice|windy|sunny){outside}{inPlace}");
        if (There(m) && !Regex.IsMatch(m.Groups["p"].Value, @"\b(?:cpu|gpu|pc|graphics|processor|computer)\b")) return new("weather", when == "" ? "now" : when, Place(m));
        if (when != "" && M("(?:what(?:'s|s| is) )?(?:the )?(?:temperature|temp|high|low)").Success) return new("weather", when, "");
        m = M($"(?:will|does|is) it(?: going to| gonna| supposed to| be)? (?<k>rain|snow)(?:ing|y)?{outside}{inPlace}|(?:what(?:'s|s| is)(?: the)? |the |any )?(?:chances? of |will there be |is there )(?<k>rain|snow){inPlace}|(?:do|will|should) i (?:need|bring|take)(?: an| a| my)? (?<k>umbrella){inPlace}|(?<k>umbrella)|when (?:will|is) it (?:going to |gonna )?(?<k>rain|snow){inPlace}");
        if (There(m)) return new(m.Groups["k"].Value.ToLowerInvariant() == "snow" ? "snow" : "rain", when == "" ? Regex.IsMatch(q, "^is it (?:rain|snow)ing") ? "now" : "today" : when, Place(m));
        m = M($"(?:do|will|should) i (?:need|bring|take|wear)(?: an| a| my)? (?:jacket|coat|sweater|hoodie){inPlace}|is it jacket weather");
        if (There(m)) return new("jacket", when == "" ? "today" : when, Place(m));
        m = M($"(?:when(?:'s|s| is)(?: the)? |what time is(?: the)? |what time does the |when does the )?(?<k>sunset|sunrise|sun set|sun rise|sun come up|sun go down){inPlace}");
        if (There(m)) return new(Regex.IsMatch(m.Groups["k"].Value, "rise|up") ? "sunrise" : "sunset", when == "" ? "today" : when, Place(m));
        return null;
    }

    // ---------- saying it ----------
    public static bool Celsius;
    static string Deg(double v) => Math.Round(v, MidpointRounding.AwayFromZero).ToString("0", en).Replace("-0", "0") + "°";
    static string Clock(DateTime t) => t.Minute == 0 ? t.ToString("h tt", en) : t.ToString("h:mm tt", en);
    static bool Snowy(int c) => c is >= 71 and <= 77 or 85 or 86;
    static bool Wet(int c) => c is >= 51 and <= 67 or >= 80 and <= 82 or >= 95;

    public static string Sky(int code, bool light = true) => code switch
    {
        0 => light ? "sunny" : "clear", 1 => light ? "mostly sunny" : "mostly clear", 2 => "partly cloudy", 3 => "cloudy", 45 or 48 => "foggy", >= 51 and <= 55 => "drizzle", 56 or 57 => "freezing drizzle", 61 => "light rain", 63 => "rain", 65 => "heavy rain", 66 or 67 => "freezing rain",
        71 => "light snow", 73 => "snow", 75 => "heavy snow", 77 => "light snow", 80 or 81 => "showers", 82 => "heavy showers", 85 or 86 => "snow showers", 95 => "thunderstorms", 96 or 99 => "thunderstorms with hail", _ => "mixed"
    };

    public static string Glyph(int code, bool light = true) => code switch { 0 or 1 => light ? Icons.Sun : Icons.Moon, 45 or 48 => Icons.Fog, 2 or 3 => Icons.Cloud, >= 95 => Icons.Storm, _ => Snowy(code) ? Icons.Snow : Icons.Rain };

    static class Icons
    {
        const string cloud = "M7 14h10a4 4 0 0 0 0.500-8A6 6 0 0 0 6 7a3.500 3.500 0 0 0 1 7z";
        public const string Sun = "M12 8a4 4 0 1 0 0 8a4 4 0 0 0 0-8M12 2v2M12 20v2M2 12h2M20 12h2M5 5l1.500 1.500M17.500 17.500L19 19M5 19l1.500-1.500M17.500 6.500L19 5", Moon = "M20 14A8 8 0 1 1 10 4a7 7 0 0 0 10 10z",
            Cloud = "M7 18h10a4 4 0 0 0 0.500-8A6 6 0 0 0 6 11a3.500 3.500 0 0 0 1 7z", Rain = cloud + "M8 18l-1 3M12.500 18l-1 3M17 18l-1 3", Snow = cloud + "M8 18h0.010M12 18h0.010M16 18h0.010M10 21h0.010M14 21h0.010", Storm = cloud + "M13 14l-3 4h4l-3 4", Fog = "M4 8h16M6 12h12M4 16h16";
    }

    /// The rows that answer it: the first is the answer. Now is the time over there.
    public static List<(string title, string by, string glyph, string right)> Say(WeatherAsk ask, Forecast f, DateTime now)
    {
        var res = new List<(string, string, string, string)>();
        string Name(DateTime d) => d.Date == now.Date ? "Today" : d.Date == now.Date.AddDays(1) ? "Tomorrow" : d.ToString("dddd", en);
        string[] parts = ask.When.Split(' ');
        int ahead = parts[0] is "day" or "night" ? int.Parse(parts[1]) : parts[0] == "hour" ? int.Parse(parts[2]) : 0;
        var day = f.Days.FirstOrDefault(d => d.Date == now.Date.AddDays(ahead));
        if (day == null) return [("No forecast for that far ahead", "", Icons.Cloud, "")];
        // The hours it's about. During the day unless the night is what's asked about.
        DateTime from = now.Date.AddDays(ahead), to = from.AddDays(1);
        if (ask.When is "tonight" || parts[0] == "night") (from, to) = (from.AddHours(18), from.AddHours(30));
        if (from < now) from = now.AddMinutes(-59);
        var hours = f.Hours.Where(h => h.At >= from && h.At < to).ToList();
        string Rain(List<Hour> of)
        {
            if (of.Count == 0 || of.Max(h => h.Rain) is not (>= 20 and var most)) return "";
            var at = of.First(h => h.Rain == most);
            return $"{most}% chance of {(of.Where(h => h.Rain >= most - 15).Count(h => Snowy(h.Code)) * 2 > of.Count(h => h.Rain >= most - 15) ? "snow" : "rain")}" + (of.Count > 2 && of.Count(h => h.Rain >= most - 10) < of.Count * 0.7 ? " around " + Clock(at.At) : "");
        }
        void Row(Day d) => res.Add((Name(d.Date), First(Sky(d.Code)) + (d.Rain < 20 ? "" : Wet(d.Code) || Snowy(d.Code) ? $", {d.Rain}%" : $", {d.Rain}% chance of {(d.High <= 33 ? "snow" : "rain")}"), Glyph(d.Code), $"{Deg(d.High)} / {Deg(d.Low)}"));

        if (ask.Kind is "sunset" or "sunrise")
        {
            var at = ask.Kind == "sunset" ? day.Sunset : day.Sunrise;
            var left = at - now;
            res.Add((Clock(at), $"{First(ask.Kind)} {Name(day.Date).ToLowerInvariant()}{(left > TimeSpan.FromMinutes(1) && left < TimeSpan.FromHours(18) ? $", in {(left.TotalHours >= 1 ? (int)left.TotalHours + " h " : "")}{left.Minutes} min" : "")}", ask.Kind == "sunset" ? Icons.Moon : Icons.Sun, ""));
            return res;
        }
        if (ask.Kind is "rain" or "snow" && ask.When is not ("week" or "weekend"))
        {
            bool snow = ask.Kind == "snow";
            string at = ask.When == "tonight" ? "tonight" : parts[0] == "night" ? "tomorrow night" : Name(day.Date).ToLowerInvariant();
            if (parts[0] == "hour") hours = f.Hours.Where(h => h.At == now.Date.AddDays(ahead).AddHours(int.Parse(parts[1]))).ToList();
            if (ask.When == "now") { bool yes = snow ? Snowy(f.Code) : Wet(f.Code); res.Add((yes ? "Yes" : "No", $"It's {Sky(f.Code, f.Light)} and {Deg(f.Temp)}", Glyph(f.Code, f.Light), "")); return res; }
            var fits = hours.Where(h => snow ? Snowy(h.Code) : !Snowy(h.Code)).ToList();
            int most = snow && fits.Count == 0 || hours.Count == 0 ? 0 : (snow ? fits : hours).Max(h => h.Rain);
            res.Add((most >= 60 ? "Yes, probably" : most >= 30 ? "Maybe" : "Probably not", $"{(most < 20 ? snow && fits.Count == 0 ? "No snow in the forecast" : $"{most}% chance" : Rain(hours))} {at}", most >= 30 ? snow ? Icons.Snow : Icons.Rain : Glyph(day.Code), ""));
            return res;
        }
        if (ask.Kind == "jacket")
        {
            var awake = hours.Where(h => h.At.Hour is >= 7 and <= 21).ToList();
            if (awake.Count == 0) awake = hours;
            double low = awake.Count == 0 ? day.Low : awake.Min(h => h.Temp), high = awake.Count == 0 ? day.High : awake.Max(h => h.Temp), warm = Celsius ? 16 : 61;
            string rain = Rain(hours);
            res.Add((low < warm ? "Yes" : "No", $"{Deg(low)} to {Deg(high)} {Name(day.Date).ToLowerInvariant()}{(rain != "" ? ", " + rain : "")}", Glyph(day.Code), ""));
            return res;
        }
        if (ask.When is "week" or "weekend")
        {
            foreach (var d in f.Days.Where(d => d.Date >= now.Date && (ask.When == "week" || d.Date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)).Take(ask.When == "week" ? 7 : now.DayOfWeek == DayOfWeek.Sunday ? 1 : 2)) Row(d);
            return res;
        }
        if (parts[0] == "hour")
        {
            var h = f.Hours.FirstOrDefault(h => h.At == now.Date.AddDays(ahead).AddHours(int.Parse(parts[1])));
            if (h == null) return [("No forecast for that far ahead", "", Icons.Cloud, "")];
            bool light = h.At > day.Sunrise && h.At < day.Sunset;
            res.Add(($"{Deg(h.Temp)} and {Sky(h.Code, light)}", $"{Name(h.At)} at {Clock(h.At)}{(h.Rain >= 10 ? $", {h.Rain}% chance of {(Snowy(h.Code) ? "snow" : "rain")}" : "")}", Glyph(h.Code, light), ""));
            return res;
        }
        if (ask.When == "tonight" || parts[0] == "night")
        {
            double low = hours.Count > 0 ? hours.Min(h => h.Temp) : day.Low;
            int code = hours.Count > 0 ? hours.GroupBy(h => h.Code).OrderByDescending(g => g.Count()).First().Key : day.Code;
            string rain = Rain(hours);
            res.Add(($"{Deg(low)} and {Sky(code, false)}", (ahead == 0 ? "Tonight's low" : "Tomorrow night's low") + (rain != "" ? ", " + rain : ""), Glyph(code, false), ""));
            return res;
        }
        if (ahead > 0)
        {
            string rain = Rain(hours);
            res.Add(($"{Deg(day.High)} and {Sky(day.Code)}", $"{Name(day.Date)}, low {Deg(day.Low)}{(rain != "" ? ", " + rain : "")}", Glyph(day.Code), ""));
            return res;
        }
        {
            string rain = Rain(hours), feels = Math.Abs(f.Feels - f.Temp) >= (Celsius ? 2 : 3) ? $"Feels like {Deg(f.Feels)}, h" : "H";
            res.Add(($"{Deg(f.Temp)} and {Sky(f.Code, f.Light)}", $"{feels}igh {Deg(day.High)}, low {Deg(day.Low)}{(rain != "" ? ", " + rain : f.Wind >= (Celsius ? 30 : 20) ? ", windy" : "")}", Glyph(f.Code, f.Light), ""));
            foreach (var d in f.Days.Where(d => d.Date > now.Date).Take(3)) Row(d);
        }
        return res;
        static string First(string s) => char.ToUpper(s[0]) + s[1..];
    }

    // ---------- getting it ----------
    static readonly HttpClient web = Client();
    static HttpClient Client() { var c = new HttpClient { Timeout = TimeSpan.FromSeconds(12) }; c.DefaultRequestHeaders.UserAgent.ParseAdd("Winnow"); return c; }
    static readonly Dictionary<string, (Forecast f, DateTime at)> had = [];

    /// From the last twenty minutes, or null.
    public static Forecast? Known(City c) => had.TryGetValue(Key(c), out var h) && DateTime.UtcNow - h.at < TimeSpan.FromMinutes(20) ? h.f : null;
    static string Key(City c) => FormattableString.Invariant($"latitude={c.Lat:0.##}&longitude={c.Lon:0.##}{(Celsius ? "" : "&temperature_unit=fahrenheit&wind_speed_unit=mph")}");

    public static async Task<Forecast> Get(City c)
    {
        string key = Key(c);
        var f = Parse(await web.GetStringAsync($"https://api.open-meteo.com/v1/forecast?{key}&current=temperature_2m,apparent_temperature,weather_code,wind_speed_10m,is_day&hourly=temperature_2m,precipitation_probability,weather_code&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_probability_max,sunrise,sunset&timezone=auto&forecast_days=9").ConfigureAwait(false));
        lock (had) had[key] = (f, DateTime.UtcNow);
        return f;
    }

    internal static Forecast Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;
        double N(JsonElement e) => e.ValueKind == JsonValueKind.Number ? e.GetDouble() : 0; // the last days can have gaps
        DateTime T(JsonElement e) => DateTime.Parse(e.GetString()!, en);
        var (now, h, d) = (r.GetProperty("current"), r.GetProperty("hourly"), r.GetProperty("daily"));
        JsonElement[] A(JsonElement of, string name) => [.. of.GetProperty(name).EnumerateArray()];
        var (ht, hn, hr, hc) = (A(h, "time"), A(h, "temperature_2m"), A(h, "precipitation_probability"), A(h, "weather_code"));
        var (dt, dc, dh, dl, dr, up, down) = (A(d, "time"), A(d, "weather_code"), A(d, "temperature_2m_max"), A(d, "temperature_2m_min"), A(d, "precipitation_probability_max"), A(d, "sunrise"), A(d, "sunset"));
        return new(N(now.GetProperty("temperature_2m")), N(now.GetProperty("apparent_temperature")), N(now.GetProperty("wind_speed_10m")), (int)N(now.GetProperty("weather_code")), N(now.GetProperty("is_day")) > 0, TimeSpan.FromSeconds(N(r.GetProperty("utc_offset_seconds"))),
            ht.Select((t, i) => new Hour(T(t), N(hn[i]), (int)N(hr[i]), (int)N(hc[i]))).ToList(), dt.Select((t, i) => new Day(T(t), N(dh[i]), N(dl[i]), (int)N(dr[i]), (int)N(dc[i]), T(up[i]), T(down[i]))).ToList());
    }

    const string states = "al alabama ak alaska az arizona ar arkansas ca california co colorado ct connecticut de delaware fl florida ga georgia hi hawaii id idaho il illinois in indiana ia iowa ks kansas ky kentucky la louisiana me maine md maryland ma massachusetts mi michigan mn minnesota ms mississippi mo missouri mt montana ne nebraska nv nevada nh new_hampshire nj new_jersey nm new_mexico ny new_york nc north_carolina nd north_dakota oh ohio ok oklahoma or oregon pa pennsylvania ri rhode_island sc south_carolina sd south_dakota tn tennessee tx texas ut utah vt vermont va virginia wa washington wv west_virginia wi wisconsin wy wyoming dc district_of_columbia";
    static readonly Dictionary<string, string> state = states.Split(' ').Chunk(2).ToDictionary(x => x[0], x => x[1].Replace('_', ' '));

    /// "portland, maine" and "newark nj": the name, and where it should be.
    internal static (string name, string where) Split(string place)
    {
        place = Regex.Replace(place.Trim(), @"\s+", " ");
        if (place.Split(',', 2) is [var a, var b]) return (a.Trim(), state.GetValueOrDefault(b.Trim().ToLowerInvariant()) ?? b.Trim());
        if (place.LastIndexOf(' ') is > 0 and var at && state.TryGetValue(place[(at + 1)..].ToLowerInvariant(), out var s)) return (place[..at], s);
        return (place, "");
    }

    public static async Task<List<City>> Find(string place)
    {
        var (name, where) = Split(place);
        // Other countries have five-digit codes too, and 07010 is also in Spain.
        string only = Regex.IsMatch(name, @"^\d{5}$") && where == "" && RegionInfo.CurrentRegion.TwoLetterISORegionName == "US" ? "&countryCode=US" : "";
        using var doc = JsonDocument.Parse(await web.GetStringAsync($"https://geocoding-api.open-meteo.com/v1/search?name={Uri.EscapeDataString(name)}&count=10&language=en&format=json{only}").ConfigureAwait(false));
        if (!doc.RootElement.TryGetProperty("results", out var all)) return [];
        string S(JsonElement e, string p) => e.TryGetProperty(p, out var v) ? v.GetString() ?? "" : "";
        var res = all.EnumerateArray().Select(e => (city: new City { Name = S(e, "name"), Region = string.Join(", ", new[] { S(e, "admin1"), S(e, "country") }.Where(x => x != "")), Lat = Math.Round(e.GetProperty("latitude").GetDouble(), 2), Lon = Math.Round(e.GetProperty("longitude").GetDouble(), 2) }, code: S(e, "country_code"))).ToList();
        if (where != "" && res.Where(c => c.city.Region.Contains(where, StringComparison.OrdinalIgnoreCase) || c.code.Equals(where, StringComparison.OrdinalIgnoreCase)).ToList() is { Count: > 0 } there) res = there;
        return res.Select(c => c.city).DistinctBy(c => (c.Name, c.Region)).Take(6).ToList();
    }
}
