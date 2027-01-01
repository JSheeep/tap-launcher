using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Winnow;

/// Something to do whenever something else happens. On: open, close, plug or unplug.
sealed class Rule
{
    public string On { get; set; } = "";
    public string Id { get; set; } = "";    // the app, or the sound output
    public string Name { get; set; } = "";
    public string Does { get; set; } = "";  // in words, read again each time
    public bool Back { get; set; }          // and undone when it closes
    public bool Once { get; set; }
}

/// Which files are meant by "the pdf I downloaded yesterday".
sealed record FileAsk(string Words, string Kind, string[] Types, DateTime? From, DateTime? To, string Did, bool Latest, bool Sure);

/// Takes longer sentences apart: two things at once, for a while, every weekday, when something opens. Fixed patterns, like Phrases, which reads the pieces.
static class Sayings
{
    const RegexOptions Any = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    static Match M(string s, string pattern) => Regex.Match(s, pattern, Any);
    static string Cut(string s, string pattern, string with = "") => Regex.Replace(s, pattern, with, Any);
    static string Tidy(string s) => Regex.Replace(s, @"\s+", " ").Trim(' ', ',');
    static readonly CultureInfo en = CultureInfo.InvariantCulture;

    // ---------- numbers in words ----------
    static readonly string[] ones = ["zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen"];
    static readonly string[] tens = ["", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety"];
    static readonly string number = $@"\b(?:(?:{string.Join('|', ones[1..10])})[ -]hundred(?: and)?(?:[ -](?=(?:{string.Join('|', ones[1..])}|{string.Join('|', tens[2..])})\b))?)?(?:(?:{string.Join('|', tens[2..])})(?:[ -](?:{string.Join('|', ones[1..10])})\b)?|(?:{string.Join('|', ones.Reverse())}))?\b";

    /// "volume thirty five percent" becomes "volume 35%". A lone "one" is nearly always a word, like in "skip this one".
    public static string Digits(string s)
    {
        s = Regex.Replace(s, number, m =>
        {
            string t = m.Value.ToLowerInvariant();
            if (t.Trim() == "" || t == "one") return m.Value;
            int sum = 0;
            foreach (var w in t.Split([' ', '-'], StringSplitOptions.RemoveEmptyEntries))
                if (w == "hundred") sum *= 100;
                else if (Array.IndexOf(ones, w) is >= 0 and var o) sum += o;
                else if (Array.IndexOf(tens, w) is > 0 and var x) sum += x * 10;
            return sum + (m.Value.EndsWith(' ') ? " " : "");
        }, Any);
        return Cut(s, @"(\d) ?(?:percent|per cent)\b", "$1%");
    }

    // ---------- slips of the finger ----------
    static readonly HashSet<string> known = [.. ("turn switch volume brightness mute unmute pause play resume skip next previous song music track open close quit launch start stop remind reminder timer alarm every weekday tomorrow tonight today yesterday morning " +
        "louder quieter brighter dimmer darker lower raise increase decrease shut down restart reboot sleep lock sign dark light mode theme minute minutes hour hours second seconds until when while after before left right beside screen monitor " +
        "display sound audio headphones speakers headset notifications alerts battery bigger smaller size text show hide minimize maximize everything except window windows screenshot record translate settings undo files downloaded edited week month split " +
        "ways percent the for and off on up to of in at my me it is with from what how long much a an i you please").Split(' ')];

    /// "trun of hdr" as "turn off hdr". Only words close to one that's used for giving instructions. Null when there's nothing to mend.
    public static string? Mend(string s, Func<string, bool> isName)
    {
        var words = s.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length < 2) return null;
        bool any = false;
        for (int i = 0; i < words.Length; i++)
        {
            string w = words[i].ToLowerInvariant();
            if (w.Length < 4 && w is not ("trn" or "hte" or "teh" or "adn" or "opn") || known.Contains(w) || !w.All(char.IsLetter) || isName(w)) continue;
            string? near = known.Where(k => k.Length > 2 && Math.Abs(k.Length - w.Length) < 2 && (k[0] == w[0] || k[0] == w[1] && k[1] == w[0])).Select(k => (k, off: Slips(k, w))).Where(x => x.off == 1).OrderBy(x => x.k.Length == w.Length ? 0 : 1).Select(x => x.k).FirstOrDefault();
            if (near != null) (words[i], any) = (near, true);
        }
        string t = string.Join(' ', words), u = Cut(t, @"^(turn|switch|shut) of ", "$1 off ");
        return any || u != t ? u : null;
    }

    /// Letters missing, added, changed or swapped.
    internal static int Slips(string a, string b)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (int j = 0; j <= b.Length; j++) d[0, j] = j;
        for (int i = 1; i <= a.Length; i++)
            for (int j = 1; j <= b.Length; j++)
            {
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1]) d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
            }
        return d[a.Length, b.Length];
    }

    // ---------- two things at once ----------
    const string Verb = @"^(?:please )?(?<v>(?:turn|switch) (?:on|off)|enable|disable|open(?: up)?|launch|start|quit|close|kill|exit|mute|unmute|pin|unpin|minimi[sz]e)\b";

    /// The pieces of "mute spotify and pause the music", each with a second way to read it: in "open spotify and discord" the last one means "open discord".
    public static List<(string said, string? also)>? Parts(string s)
    {
        var all = Regex.Split(s.Trim(), @"\s*[,;]\s*(?:and\s+)?(?:then\s+)?|\s+(?:and then|and also|and|then|&)\s+", Any).Select(p => p.Trim()).Where(p => p != "").ToList();
        if (all.Count is < 2 or > 5) return null;
        string verb = "";
        var res = new List<(string, string?)>();
        foreach (var p in all)
        {
            if (M(p, Verb) is { Success: true } v) verb = v.Groups["v"].Value;
            res.Add((p, verb != "" && !M(p, Verb).Success ? verb + " " + p : null));
        }
        return res;
    }

    // ---------- for a while ----------
    /// "volume 30 for an hour", "dark mode until 7am". App: until that one closes.
    public static (string does, DateTime? until, string app)? While(string s, DateTime now)
    {
        s = Tidy(s);
        if (M(s, @"^(?<d>.+?),? (?:until|till|til) (?:i(?:'m done with| am done with| close| quit| leave| exit)|(?=\S+ (?:closes|quits|is closed))) ?(?<a>.+?)(?: closes| quits| is closed)?$") is { Success: true } a) return (a.Groups["d"].Value, null, a.Groups["a"].Value);
        var m = M(s, @"^(?<d>.+?),? (?:(?<f>for)(?: the next| about| like)?|until|till|til) (?<t>.+)$");
        if (!m.Success) m = M(s, @"^(?<f>for)(?: the next)? (?<t>.+?),? (?<d>(?:turn|set|mute|make|put|pause|dim|volume|brightness|dark|light|no|stop|silence)\b.+)$");
        if (!m.Success) return null;
        string t = m.Groups["t"].Value;
        if (!m.Groups["f"].Success) t = Cut(t, "^(?:tomorrow morning|tomorrow|the morning|morning)$", "8am tomorrow");
        var (rest, when) = Phrases.Split($"x {(m.Groups["f"].Success ? "in" : "at")} {t}", now);
        return rest == "x" && when.At is { } at && !M(t, @"^\d+$").Success ? (m.Groups["d"].Value, at, "") : null;
    }

    // ---------- again and again ----------
    static readonly string[] days = ["sunday", "monday", "tuesday", "wednesday", "thursday", "friday", "saturday"];
    const string OneDay = "(?:sun|mon|tues?|wed(?:nes)?|thu(?:rs)?|fri|sat(?:ur)?)(?:day)?s?";

    /// What's left without "every weekday at 9", how often that is, and the first time. The time is null when it isn't said yet.
    /// How often: "d:12345" for days of the week, with Sunday as 0, or "m:30" for minutes.
    public static (string rest, string every, DateTime? first)? Every(string s, DateTime now)
    {
        s = Tidy(s);
        string? every = null, usual = null;
        bool night = false;
        string rest = Regex.Replace(s, $@"\b(?:(?:every|each)(?: single)? (?:(?<n>\d+|other|half an?|half|couple of)? ?(?<u>minutes?|mins?|hours?|hrs?)|(?<w>day|weekday|week ?day|weekend|morning|afternoon|evening|night)|(?<d>{OneDay}(?:(?:, | and |, and | & ){OneDay})*))|(?<w>daily|weekdays|hourly|nightly|on weekdays|on weekends)|on (?<d>{OneDay.Replace("s?", "s")}(?:(?:, | and |, and ){OneDay.Replace("s?", "s")})*))\b", m =>
        {
            if (every != null) return m.Value;
            if (m.Groups["u"].Success)
            {
                string n = m.Groups["n"].Value.ToLowerInvariant();
                bool hours = m.Groups["u"].Value.StartsWith("h", StringComparison.OrdinalIgnoreCase);
                double many = n switch { "" => 1, "other" or "couple of" => 2, "half" or "half a" or "half an" => 0.5, _ => double.Parse(n, en) };
                every = "m:" + Math.Clamp((int)(many * (hours ? 60 : 1)), 1, 10080);
            }
            else if (m.Groups["w"].Success)
            {
                string w = m.Groups["w"].Value.ToLowerInvariant();
                every = w is "hourly" ? "m:60" : w.Contains("weekend") ? "d:06" : w.Contains("week") ? "d:12345" : "d:0123456";
                (usual, night) = w switch { "morning" => ("8am", false), "afternoon" => ("2pm", false), "evening" => ("6pm", true), "night" or "nightly" => ("9pm", true), _ => (null, false) };
            }
            else every = "d:" + string.Concat(Regex.Matches(m.Groups["d"].Value, OneDay, Any).Select(d => Array.FindIndex(days, x => x.StartsWith(d.Value[..3], StringComparison.OrdinalIgnoreCase))).Distinct().Order());
            return "";
        }, Any);
        if (every == null) return null;
        rest = Tidy(rest);
        if (every[0] == 'm') return (Cut(rest, @"^(remind me) (?:that|to) ", "$1 to "), every, now.AddMinutes(int.Parse(every[2..])));
        const string clock = @"\b(?:at|by|around)? ?(?<c>\d{1,2}(?::\d\d)? ?(?:am|pm)|noon|midnight|(?<=\b(?:at|by|around) )\d{1,2}(?::\d\d)?)\b";
        string? time = usual;
        if (M(rest, clock) is { Success: true } t) { time = t.Groups["c"].Value; rest = Tidy(rest.Remove(t.Index, t.Length)); }
        if (time == null) return (rest, every, null);
        var (_, when) = Phrases.Split($"x at {time} {(night ? "tonight" : "tomorrow")}", now.Date.AddHours(1)); // 9 is in the morning, 3 in the afternoon
        return when.At is { } at ? (rest, every, Next(every, now.Date.AddDays(-1) + at.TimeOfDay, now)) : (rest, every, null);
    }

    public static DateTime Next(string every, DateTime last, DateTime now)
    {
        if (every[0] == 'm') { int step = Math.Max(1, int.Parse(every[2..])); var t = last.AddMinutes(step); return t > now ? t : t.AddMinutes(Math.Ceiling((now - t).TotalMinutes / step + 0.0001) * step); }
        var d = last.AddDays(1);
        for (int i = 0; i < 5000 && (d <= now || !every[2..].Contains((char)('0' + (int)d.DayOfWeek))); i++) d = d.AddDays(1);
        return d;
    }

    /// "every weekday at 9:00 AM"
    public static string Often(string every, DateTime at)
    {
        if (every[0] == 'm') return int.Parse(every[2..]) is var n && n == 60 ? "every hour" : n % 60 == 0 ? $"every {n / 60} hours" : n == 1 ? "every minute" : $"every {n} minutes";
        string which = every[2..] switch
        {
            "0123456" => "day", "12345" => "weekday", "06" => "weekend",
            var d => d.Select(c => char.ToUpper(days[c - '0'][0]) + days[c - '0'][1..]).ToList() is { Count: > 1 } many ? string.Join(", ", many.SkipLast(1)) + " and " + many[^1] : char.ToUpper(days[d[0] - '0'][0]) + days[d[0] - '0'][1..]
        };
        return $"every {which} at {at.ToString("t", CultureInfo.CurrentCulture)}";
    }

    // ---------- when something happens ----------
    const string Opened = "opens?|starts?|launch(?:es)?|is open(?:ed)?|is running|is on", Closed = "closes?|quits?|exits?|is closed|stops running", In = "(?:gets? )?connects?(?:ed)?|is connected|is plugged in|turns? on", Gone = "(?:gets? )?disconnects?(?:ed)?|is disconnected|is unplugged|turns? off";

    /// The ways to read "turn it down when I open Steam", likeliest first. The caller knows which apps there are.
    public static IEnumerable<Rule> When(string s)
    {
        s = Tidy(s);
        const string start = "whenever|when|every time|each time|next time|the next time|as soon as|once|if|while|as long as|as";
        var m = M(s, $@"^(?<does>.+?),? (?<w>{start}) (?<c>.+)$");
        if (m.Success && !M(m.Groups["does"].Value, $"^(?:{start})\\b").Success && Read(m.Groups["c"].Value) is { } c) yield return Make(m, c.on, c.x, m.Groups["does"].Value);
        m = M(s, $@"^(?<w>{start}) (?<c>.+)$");
        if (!m.Success) yield break;
        // Without a comma it isn't clear where the first half ends: "when i open steam turn it down".
        var words = m.Groups["c"].Value.Split(' ');
        for (int n = 2; n < words.Length; n++)
            if ((!m.Groups["c"].Value.Contains(',') || words[n - 1].EndsWith(',')) && Read(string.Join(' ', words[..n]).TrimEnd(',')) is { } d) yield return Make(m, d.on, d.x, Cut(string.Join(' ', words[n..]), "^then "));

        static Rule Make(Match m, string on, string x, string does)
        {
            string w = m.Groups["w"].Value.ToLowerInvariant();
            return new() { On = on, Name = x, Does = does.Trim(), Back = on is "open" or "plug" && w is "while" or "as long as" or "as", Once = w is "next time" or "the next time" or "as soon as" or "once" };
        }

        static (string on, string x)? Read(string c)
        {
            var i = M(c, @"^i(?:'m| am)? (?<v>open|opening|start|starting|launch|play|playing|use|using|in|close|closing|quit|exit|leave|stop playing|connect|plug in|put on|disconnect|unplug|take off)(?: up)? (?:the |my )?(?<x>.+)$");
            if (i.Success) return (i.Groups["v"].Value.ToLowerInvariant() switch { "close" or "closing" or "quit" or "exit" or "leave" or "stop playing" => "close", "connect" or "plug in" or "put on" => "plug", "disconnect" or "unplug" or "take off" => "unplug", _ => "open" }, i.Groups["x"].Value);
            foreach (var (on, p) in new[] { ("unplug", Gone), ("plug", In), ("open", Opened), ("close", Closed) })
                if (M(c, $"^(?:the |my )?(?<x>.+?) (?:{p})$") is { Success: true } o && o.Groups["x"].Value.ToLowerInvariant() is not ("i" or "my" or "the" or "it" or "i'm")) return (on, o.Groups["x"].Value);
            return null;
        }
    }

    /// "When Steam opens", "While Steam is open"
    public static string Says(Rule r) => r.Back ? $"While {r.Name} is {(r.On == "plug" ? "connected" : "open")}" : $"{(r.Once ? "Next time" : "When")} {r.Name} {r.On switch { "open" => "opens", "close" => "closes", "plug" => "connects", _ => "disconnects" }}";

    // ---------- letters that turn into text ----------
    /// "when i type ;addr write 214 Harbor Street"
    public static (string word, string text)? Snip(string s)
    {
        var m = Regex.Match(s.Trim(), @"^(?:when(?:ever)? i (?:type|write)|if i type|turn|expand) [""“']?(?<w>\S+?)[""”']?,? (?:then )?(?:(?:it )?(?:should )?(?:write|type|insert|put(?: in)?|say|become|expand to|turn into|make it)|to|into) (?<t>\S.*)$|^(?<w>\S+) (?:=>|->|expands to|turns into|should become) (?<t>\S.*)$", Any | RegexOptions.Singleline);
        if (!m.Success) return null;
        string w = m.Groups["w"].Value;
        // "turn volume to 30" is something else, so there it has to look like one.
        if (!M(s, "^(?:when(?:ever)?|if) ").Success && char.IsLetterOrDigit(w[0]) && char.IsLetterOrDigit(w[^1]) && !s.Contains("->") && !s.Contains("=>")) return null;
        return (w, m.Groups["t"].Value.Trim());
    }

    public static string? Forgets(string s) => M(s.Trim(), @"^(?:remove|delete|forget)(?: the)? (?:text shortcut|shortcut|snippet) (?<w>\S+)$|^stop (?:expanding|turning) (?<w>\S+)$") is { Success: true } m ? m.Groups["w"].Value : null;

    // ---------- windows ----------
    /// pair, left, right, max, min, other: with the apps they're about. all: every app except these. each: all of one kind.
    public static (string deed, string[] names)? Windows(string s)
    {
        s = Tidy(Cut(s, @"\b(?:app|window)\b(?= (?:on|to|beside|next|and|left|right))", ""));
        if (Spots(s) is { } spots && spots.Any(x => x.spot is not ("left" or "right"))) return ("spots", [.. spots.Select(x => x.name + "=" + x.spot)]);
        const string put = "(?:put|move|snap|place|show|have|arrange|dock|stick|send|open) ", side = @"(?:,? ?(?:on|to|at|in))?(?: the| my)? (?<{0}>left|right)(?: side| half)?", side2 = @"(?:(?:,? ?(?:on|to|at|in))?(?: the| my)? (?<{0}>left|right)(?: side| half)?|,? on the other(?: side| half| one)?)";
        var m = M(s, $"^(?:{put})?(?<a>.+?){string.Format(side, "l")}(?:,| and| with|, and)? (?:{put})?(?<b>.+?){string.Format(side2, "r")}$");
        if (m.Success && m.Groups["l"].Value != m.Groups["r"].Value) return ("pair", m.Groups["l"].Value.Equals("left", StringComparison.OrdinalIgnoreCase) ? [Name(m, "a"), Name(m, "b")] : [Name(m, "b"), Name(m, "a")]);
        m = M(s, $"^{put}(?<a>.+?) (?:beside|next to|alongside|side by side with) (?<b>.+)$");
        if (!m.Success) m = M(s, $"^(?:{put})?(?<a>.+?) and (?<b>.+?) (?:side by side|next to each other|beside each other)$");
        if (!m.Success) m = M(s, "^side by side:? (?<a>.+?) and (?<b>.+)$");
        if (m.Success) return ("pair", [Name(m, "a"), Name(m, "b")]);
        m = M(s, $"^{put}(?<a>.+?){string.Format(side, "l")}(?: of (?:the |my )?(?:screen|monitor|display))?$");
        if (m.Success) return (m.Groups["l"].Value.ToLowerInvariant(), [Name(m, "a")]);
        m = M(s, "^(?:move|put|send) (?<a>.+?) (?:to|on|onto) (?:the |my )?(?:other|second|next) (?:monitor|screen|display)$");
        if (m.Success) return ("other", [Name(m, "a")]);
        if (M(s, @"^(?:minimi[sz]e|hide) (?:everything|all(?: (?:the |my )?(?:windows|apps))?)$|^(?:show|clear) (?:the )?desktop$").Success) return ("down", []);
        if (M(s, @"^(?:restore|bring back|unminimi[sz]e) (?:everything|(?:all )?(?:the |my )?windows)$").Success) return ("up", []);
        m = M(s, "^(?:maximi[sz]e|fullscreen|full screen) (?<a>.+)$|^make (?<a>.+?) (?:full ?screen|maximi[sz]ed|fill the screen)$");
        if (m.Success) return ("max", [Name(m, "a")]);
        m = M(s, "^minimi[sz]e (?<a>.+)$");
        if (m.Success) return ("min", [Name(m, "a")]);
        m = M(s, @"^(?:close|quit|exit|kill|shut)(?: down)? (?:everything|every(?: open)? (?:app|window)|all(?:(?: of)? (?:my|the))?(?: open| other)*(?: (?:apps|windows|programs))?)(?: (?:except|but|besides|apart from|other than|and keep)(?: for)? (?<x>.+))?$");
        if (m.Success) return ("all", m.Groups["x"].Success ? [.. Regex.Split(m.Groups["x"].Value, @"\s*,\s*(?:and\s+)?|\s+and\s+", Any).Select(x => Bare(x)).Where(x => x != "")] : []);
        m = M(s, @"^(?:close|quit|exit|kill) (?:all|every)(?:(?: of)? (?:my|the))?(?: open)? (?<x>.+?)(?: windows?| apps?)?$");
        if (m.Success) return ("each", [Name(m, "x")]);
        return null;
        static string Name(Match m, string g) => Bare(m.Groups[g].Value);
        static string Bare(string x) => Cut(x.Trim(' ', ','), "^(?:the|my) |(?: window| app)$");
    }

    const string Spot = @"(?<v>top|upper|bottom|lower)[ -](?<h>left|right)|(?<t>left|right|middle|center|centre|first|last)[ -]third|(?<d>left|right) (?:two|2)[ -]thirds|(?:two|2)[ -]thirds (?:on |to |at )?(?:the )?(?<d>left|right)|(?<b>top|bottom) half|(?<=(?:at|to) the )(?<b>top|bottom)|(?<c>middle|center|centre)|(?<s>left|right)";

    /// "chrome left third, slack in the top right": each with its spot, in Layouts' words. One alone needs a word like "put".
    public static List<(string name, string spot)>? Spots(string s)
    {
        var res = new List<(string, string)>();
        string rest = Tidy(s);
        bool said = M(rest, "^(?:put|move|snap|place|have|arrange|dock|stick|send) ").Success;
        while (rest != "")
        {
            var m = M(rest, $@"^(?:(?:put|move|snap|place|have|arrange|dock|stick|send) )?(?<a>\S.*?),?(?: (?:on|to|at|in|into|as|takes?|gets?|using))?(?: (?:the|my))? (?:{Spot})(?: (?:corner|half|side|quarter))?(?: of (?:the |my )?(?:screen|monitor|display))?(?:$|,? and |, ?| with )(?<rest>.*)$");
            if (!m.Success) return null;
            string G(string g) => m.Groups[g].Value.ToLowerInvariant();
            string spot = G("v") != "" ? (G("v") is "top" or "upper" ? "top " : "bottom ") + G("h") : G("t") != "" ? G("t") switch { "left" or "first" => "left", "right" or "last" => "right", _ => "middle" } + " third"
                : G("d") != "" ? G("d") + " two thirds" : G("b") != "" ? G("b") : G("c") != "" ? "middle" : G("s");
            string name = Cut(G("a").Trim(' ', ','), "^(?:the|my) |(?: window| app)$");
            if (name == "" || M(name, @"\b(?:left|right|third|thirds)\b").Success) return null;
            res.Add((name, spot));
            rest = m.Groups["rest"].Value.Trim();
        }
        return res.Count == 0 || res.Count == 1 && !said ? null : res;
    }

    /// "save this layout as work". Nothing after it yet: an empty name.
    public static string? Layout(string s)
    {
        var m = M(Tidy(s), "^(?:save|remember|keep|store) (?:(?:this|my|the|these|current|window|windows) )*(?:layout|arrangement|positions|windows(?= as| for| like)|window layout)(?: like this)?(?: (?:as|for|called|named)(?: (?:a )?(?:scene|layout)(?: called| named)?)? (?<n>.+))?$");
        return m.Success ? m.Groups["n"].Value.Trim() : null;
    }

    // ---------- never mind ----------
    public static bool Undoes(string s) => M(s, @"^(?:undo|never ?mind|revert|scratch|take|put|change|switch|turn|set|go|cancel)(?: (?:that|this|it|the last (?:one|thing)|last))?(?: back)?(?: (?:to )?(?:how|the way|what) (?:it|they|things) (?:was|were)(?: before)?)?$").Success
        && !M(s, @"^(?:take|put|change|switch|turn|set|go|cancel|scratch)(?: (?:this|last|that|it))?$").Success || M(s, "^scratch that$|^cancel that$|^undo ").Success && !M(s, "^undo (?!that|this|it|the last)").Success;

    /// "no, i meant discord": what was meant.
    public static string? Meant(string s)
    {
        var m = M(s, @"^(?:(?:no|nope|wait|sorry|oops|actually|hmm)\b[,.]? ?)*(?:i )?(?:meant|mean|wanted)(?: to say)? (?<x>.+)$|^(?:no|nope|oops|sorry|actually)\b[,.]? (?:make (?:it|that) )?(?<x>.+)$|^not .+?,? (?:but|i meant) (?<x>.+)$");
        return m.Success ? m.Groups["x"].Value.Trim() : null;
    }

    /// The last sentence again, about something else: "mute spotify" and "discord" give "mute discord".
    public static IEnumerable<string> Instead(string last, string meant)
    {
        yield return meant;
        if (M(meant, @"^(?:at |to |in )?(?<n>\d+(?::\d\d)?(?: ?(?:am|pm))?%?)(?: \w+)?$") is { Success: true } n && Regex.IsMatch(last, @"\d")) yield return Regex.Replace(last, @"\d+(?::\d\d)?(?: ?(?:am|pm)\b)?%?", n.Groups["n"].Value + (M(n.Groups["n"].Value, "[ap]m$").Success ? "" : M(last, @"\d ?(am|pm)\b") is { Success: true } half ? half.Groups[1].Value : ""), Any);
        foreach (var way in Wishes.Of(last).Prepend(last))
        {
            if (Phrases.Switched(way) == null && Phrases.WithApp(way) == null && Phrases.Level(way) == null) continue;
            if (Phrases.WithApp(way) is { } a) yield return a.deed switch { "volume" => $"{meant} volume {a.level}", "shift" => $"{meant} volume {(a.level > 0 ? "up" : "down")} {Math.Abs(a.level)}", var d => $"{d} {meant}" };
            if (Phrases.Switched(way) is { } w) yield return $"turn {(w.on ? "on" : "off")} {meant}";
            if (Phrases.Level(way) is { what: "volume" } l) yield return l.to is { } to ? $"{meant} volume {to}" : $"{meant} volume {(l.by > 0 ? "up" : "down")} {Math.Abs(l.by)}";
            break;
        }
        if (M(last, "^(?<v>.+?) (?:to|on|through) .+$") is { Success: true } v) yield return $"{v.Groups["v"].Value} to {meant}";
    }

    // ---------- files, by when and what ----------
    static readonly string[] pictures = ["png", "jpg", "jpeg", "heic", "webp", "gif", "bmp", "tif", "tiff"], videos = ["mp4", "mov", "mkv", "avi", "webm", "m4v"];
    static readonly (string words, string kind, string[] types)[] kinds =
    [
        ("pdfs?(?: files?)?", "PDF", ["pdf"]), ("screen ?shots?|screen captures?", "screenshot", pictures), ("(?:screen )?recordings?", "recording", videos), ("word (?:docs?|documents?|files?)|docx", "Word document", ["doc", "docx"]),
        ("spreadsheets?|excel(?: files?| sheets?)?|csvs?|workbooks?", "spreadsheet", ["xls", "xlsx", "xlsm", "csv", "ods"]), ("presentations?|powerpoints?|slide ?decks?|slides", "presentation", ["ppt", "pptx", "odp", "key"]),
        ("documents?|docs?", "document", ["pdf", "doc", "docx", "odt", "rtf", "txt", "md", "pages"]), ("pictures?|photos?|images?|pics?|gifs?", "picture", pictures), ("videos?|clips?", "video", videos),
        ("audio files?|songs?|mp3s?", "audio file", ["mp3", "wav", "flac", "m4a", "ogg"]), ("zips?(?: files?)?|archives?", "zip file", ["zip", "7z", "rar"]), ("installers?", "installer", ["exe", "msi"]), ("text files?", "text file", ["txt", "md"]), ("downloads?", "download", []), ("files?", "file", [])
    ];
    const string DidIt = @"(?:(?:that |which )?(?:i|i've|ive|we)(?: have| had| was| were)?(?: just| last| recently)? )?(?<did>downloaded|saved|edited|changed|modified|updated|worked on|working on|made|created|wrote|took|recorded|opened|got|scanned|exported)\b";

    public static FileAsk? Files(string s, DateTime now)
    {
        string q = " " + Cut(Tidy(Wishes.Loosen(s).TrimEnd('?')).ToLowerInvariant(), @"^(?:(?:find|show|open(?: up)?|get|where(?:'s| is| are)|look for|search for|locate|bring up|pull up|list|see|give|what(?:'s| is| are)?|which)(?: me)? )?(?:(?:the|my|that|those|all|any|a|an|some|of) )*") + " ";
        string did = "";
        if (Regex.Match(q, "^ did i (?<did>download|save|edit|change|make|create|take|record|open|scan|export|work on)(?= )", Any) is { Success: true } asked) { did = asked.Groups["did"].Value switch { "download" => "downloaded", "take" => "took", "make" => "made", var d => d }; q = q.Remove(asked.Index, asked.Length); }
        else if (Regex.Match(q, " " + DidIt, Any) is { Success: true } v) { did = v.Groups["did"].Value; q = q.Remove(v.Index, v.Length); }
        (DateTime from, DateTime to)? span = null;
        var today = now.Date;
        var week = today.AddDays(-(((int)today.DayOfWeek + 6) % 7)); // from Monday
        const string between = "(?: from| on| in| of| since)?(?: the)? ";
        bool Take(string pattern, Func<Match, (DateTime, DateTime)> range)
        {
            if (span != null || Regex.Match(q, $"{between}(?:{pattern})(?= )", Any) is not { Success: true } m) return false;
            span = range(m);
            q = q.Remove(m.Index, m.Length);
            return true;
        }
        var ever = now.AddDays(1);
        Take("(?:earlier )?today", _ => (today, ever)); Take("this morning", _ => (today, today.AddHours(12))); Take("last night", _ => (today.AddHours(-7), today.AddHours(6))); Take("yesterday", _ => (today.AddDays(-1), today));
        Take(@"(?:last|past) (?<n>\d+|few|couple(?: of)?) (?<u>minutes?|hours?|days?|weeks?|months?)", m => (Back(m), ever));
        Take(@"(?<n>\d+|a few|a couple(?: of)?|a|an) (?<u>minutes?|hours?|days?|weeks?|months?) ago", m => m.Groups["u"].Value.StartsWith("day") && int.TryParse(m.Groups["n"].Value, out int d) ? (today.AddDays(-d), today.AddDays(1 - d)) : (Back(m).AddDays(m.Groups["u"].Value[0] is 'w' ? -4 : m.Groups["u"].Value.StartsWith("mo") ? -15 : 0), ever));
        Take("this week", _ => (week, ever)); Take("last week", _ => (week.AddDays(-7), week)); Take("(?:past|previous) week", _ => (now.AddDays(-7), ever));
        Take("this month", _ => (today.AddDays(1 - today.Day), ever)); Take("last month", _ => (today.AddDays(1 - today.Day).AddMonths(-1), today.AddDays(1 - today.Day))); Take("this year", _ => (new(now.Year, 1, 1), ever)); Take("last year", _ => (new(now.Year - 1, 1, 1), new(now.Year, 1, 1)));
        Take($"(?:last |this )?(?<d>(?:sun|mon|tues?|wed(?:nes)?|thu(?:rs)?|fri|sat(?:ur)?)day)", m => { int back = ((int)today.DayOfWeek - Array.FindIndex(days, x => x.StartsWith(m.Groups["d"].Value[..3])) + 7) % 7; var day = today.AddDays(back == 0 ? -7 : -back); return (day, day.AddDays(1)); });
        Take("recently|lately", _ => (now.AddDays(-7), ever));
        DateTime Back(Match m)
        {
            int n = int.TryParse(m.Groups["n"].Value, out int x) ? Math.Min(x, 5000) : m.Groups["n"].Value.Contains("few") ? 4 : m.Groups["n"].Value.Contains("couple") ? 3 : 1;
            string u = m.Groups["u"].Value;
            return u.StartsWith("min") ? now.AddMinutes(-n) : u[0] == 'h' ? now.AddHours(-n) : u[0] == 'd' ? now.AddDays(-n) : u[0] == 'w' ? now.AddDays(-7 * n) : now.AddMonths(-n);
        }
        bool latest = false;
        if (Regex.Match(q, " (?:the )?(?:last|latest|newest|most recent|recent)(?= )", Any) is { Success: true } l) { latest = true; q = q.Remove(l.Index, l.Length); }
        string kind = "";
        string[] types = [];
        foreach (var k in kinds)
            if (Regex.Match(q, $" (?:{k.words})(?= )", Any) is { Success: true } t) { (kind, types) = (k.kind, k.types); q = q.Remove(t.Index, t.Length); break; }
        if (kind == "download") did = "downloaded";
        string words = Tidy(Regex.Replace(q, @"\b(?:the|my|a|an|that|which|i|from|on|in|of|for|one|ones|thing|things|stuff|named|called|about|with|file|files|it|was|were|is|are|at)\b", "", Any));
        if (span == null && !latest || kind == "" && did == "") return null;
        if (span == null && did == "" && words != "") return null; // "latest pictures of mars"
        if (words.Split(' ').Length > 4) return null;
        return new(words, kind, types, span?.from, span?.to, did, latest, did != "" || kind is "file" or "screenshot" or "download" or "PDF");
    }

    /// "PDFs you downloaded yesterday", for when there are none.
    public static string Describe(FileAsk f) => $"{(f.Kind == "" ? "files" : f.Kind + (f.Kind.EndsWith('s') ? "" : "s"))}{(f.Words != "" ? $" with “{f.Words}”" : "")} from then";

    // ---------- everyday sums ----------
    /// "split 84.50 three ways with 20% tip". Calculate does plain math, and gives null when it isn't that.
    public static (string answer, string by)? Sum(string s, Func<string, string?> calculate)
    {
        string q = Tidy(Digits(s).ToLowerInvariant().TrimEnd('?'));
        q = Cut(q, @"^(?:what(?:'s|s| is| would be)|how much is|how much would|calculate|work out|figure out) ");
        bool dollars = q.Contains('$') || Regex.IsMatch(q, @"\b(?:tip|bill|check|tax|bucks|dollars)\b") || Regex.IsMatch(q, @"\d\.\d\d(?!\d)") && q.StartsWith("split");
        q = Cut(q, @"\$|\b(?:dollars|bucks)\b").Replace(",", q.Contains("average") || q.Contains("sum") ? "," : "");
        q = Tidy(q);
        const string n = @"\d+(?:\.\d+)?";
        string Money(double v) => dollars ? "$" + v.ToString(Math.Abs(v % 1) < 0.004 ? "#,0" : "#,0.00", en) : Math.Round(v, 4).ToString("#,0.####", en);
        double? Of(string t) => double.TryParse(t, NumberStyles.Float, en, out double d) ? d : calculate(t) is { } c && double.TryParse(c.Replace(",", ""), NumberStyles.Float, en, out d) ? d : null;

        // A bill
        if (M(q, @"^(?:split|divide|share)\b").Success)
        {
            double tip = 0, ways = 0;
            if (M(q, $@",? ?(?:with|plus|and|including|incl|adding)?(?: an?)? (?<t>{n})% ?(?:tip|gratuity)?(?: included)?") is { Success: true } t) { tip = double.Parse(t.Groups["t"].Value, en); q = Tidy(q.Remove(t.Index, t.Length)); }
            if (M(q, $@"\b(?:between|among|by|with|for)? ?(?:(?<me>me and|myself and) )?(?<w>\d+)(?: other)? (?:ways|people|persons|friends|guys|of us)\b|\b(?:between|among|by) (?:(?<me>me and) )?(?<w>\d+)$") is { Success: true } w) { ways = double.Parse(w.Groups["w"].Value, en) + (w.Groups["me"].Success ? 1 : 0); q = Tidy(q.Remove(w.Index, w.Length)); }
            if (ways < 2 || ways > 1000 || M(q, $@"^(?:split|divide|share)(?: (?:the|a|my|our))?(?: (?:bill|check|tab|total|dinner))?(?: of)? (?<a>{n})(?: (?:bill|check|tab))?$") is not { Success: true } a) return null;
            double sum = double.Parse(a.Groups["a"].Value, en) * (1 + tip / 100);
            dollars = true;
            return (Money(sum / ways) + " each", $"{Money(sum)} in all{(tip > 0 ? $", with a {tip.ToString(en)}% tip" : "")}, {ways} ways");
        }
        if (M(q, $@"^(?:an? )?(?<p>{n})% tip (?:on|for|of) (?:an? )?(?<a>{n})(?: (?:bill|check|tab))?$") is { Success: true } g)
        {
            double a = double.Parse(g.Groups["a"].Value, en), t = a * double.Parse(g.Groups["p"].Value, en) / 100;
            return (Money(t), Money(a + t) + " in all");
        }
        if (M(q, $@"^(?:the |how much )?tip (?:on|for|of) (?:an? )?(?<a>{n})(?: (?:bill|check|tab))?$") is { Success: true } h)
        {
            double a = double.Parse(h.Groups["a"].Value, en);
            return (Money(a * 0.2), $"20%. {Money(a * 0.18)} is 18%, {Money(a * 0.15)} is 15%");
        }
        // A part of something
        if (M(q, $@"^(?<a>{n}) (?:is|as) (?:what|a) (?:%|percent(?:age)?) of (?<b>{n})$|^what (?:%|percent(?:age)?) (?:of (?<b>{n}) is (?<a>{n})|is (?<a>{n}) (?:out )?of (?<b>{n}))$") is { Success: true } r && double.Parse(r.Groups["b"].Value, en) is > 0 and var whole)
            return (Math.Round(double.Parse(r.Groups["a"].Value, en) / whole * 100, 2).ToString("#,0.##", en) + "%", $"{r.Groups["a"].Value} of {r.Groups["b"].Value}");
        if (M(q, $@"^(?:percent(?:age)? |% )?(?:change|increase|decrease|difference) from (?<a>{n}) to (?<b>{n})$") is { Success: true } c && double.Parse(c.Groups["a"].Value, en) is > 0 and var old)
            return (((double.Parse(c.Groups["b"].Value, en) - old) / old * 100).ToString("+#,0.##;-#,0.##;0", en) + "%", $"{c.Groups["a"].Value} to {c.Groups["b"].Value}");
        if (M(q, $@"^(?<w>average|mean|avg|sum|total) of (?<l>{n}(?:(?: ?, ?(?:and )?| and | ){n})+)$") is { Success: true } many)
        {
            var all = Regex.Matches(many.Groups["l"].Value, n).Select(x => double.Parse(x.Value, en)).ToList();
            return (Money(many.Groups["w"].Value is "sum" or "total" ? all.Sum() : all.Average()), $"{many.Groups["w"].Value} of {all.Count} numbers");
        }
        if (M(q, $@"^(?:the )?(?:square root|sqrt|root) of (?<a>{n})$") is { Success: true } root) return (Math.Round(Math.Sqrt(double.Parse(root.Groups["a"].Value, en)), 6).ToString("#,0.######", en), "Square root of " + root.Groups["a"].Value);

        // In words
        string p = Cut(q, $@"^(?:(?<h>half)|an? (?<h>third|quarter|half)) of ", "§${h}§");
        p = p.Replace("§half§", "0.5*").Replace("§quarter§", "0.25*").Replace("§third§", "1/3*");
        p = Cut(p, $@"({n}) squared", "$1^2"); p = Cut(p, $@"({n}) cubed", "$1^3");
        if (M(p, $@"^(?<b>.*\d.*?) (?<how>plus|with|and|\+|minus|less|-) (?<p>{n})% ?(?<w>(?:sales )?tax|tip|vat|gst|discount|off)?$") is { Success: true } add && Of(Spell(add.Groups["b"].Value)) is { } from)
        {
            double part = double.Parse(add.Groups["p"].Value, en), to = from * (1 + (add.Groups["how"].Value is "minus" or "less" or "-" || add.Groups["w"].Value is "discount" or "off" ? -part : part) / 100);
            return (Money(to), $"{Money(from)} {(to < from ? "less" : "plus")} {part.ToString(en)}%{(add.Groups["w"].Success && add.Groups["w"].Value is not ("off" or "discount") ? " " + add.Groups["w"].Value : "")}");
        }
        if (M(p, @"^(?<b>.*\d.*?) (?:plus|with|and|\+) (?:sales )?tax$") is { Success: true } tax && Of(Spell(tax.Groups["b"].Value)) is { } bare) return (Money(bare), "Before tax. Add the rate, like plus 6.6% tax");
        string plain = Spell(p);
        if (plain != Tidy(s.ToLowerInvariant()) && calculate(plain) is { } answer) return (dollars && Of(answer) is { } d ? Money(d) : answer, Regex.Replace(plain, @"(?<=[\d)%])\s*([*/+-])\s*(?=[\d(])", m => $" {(m.Groups[1].Value switch { "*" => "×", "/" => "÷", var c => c })} "));
        return null;

        static string Spell(string t)
        {
            foreach (var (w, sign) in new[] { ("multiplied by|times", "*"), ("divided by|over", "/"), ("plus", "+"), ("minus|less", "-"), ("to the power of", "^") }) t = Cut(t, $@"(?<=\d|\)|%) (?:{w}) (?=\d|\()", sign);
            return t;
        }
    }

    // ---------- questions about time ----------
    /// "what time is it in tokyo when it's 9am here" as "9am in tokyo", which Dates reads.
    public static string? Zone(string s)
    {
        s = Tidy(s.TrimEnd('?'));
        var m = M(s, @"^what(?:'s the| is the)? time (?:is it |will it be |would it be |is it going to be )?in (?<p>.+?) (?:when|if|at) (?:it'?s |it is )?(?<t>\d.*?|noon|midnight)(?: here| my time| for me)?$");
        if (m.Success) return $"{m.Groups["t"].Value} in {m.Groups["p"].Value}";
        m = M(s, @"^(?:when|if) (?:it'?s |it is )?(?<t>\d\S*(?: ?[ap]m)?|noon|midnight) in (?<p>.+?),? what(?:'s the)? time (?:is it |will it be )?(?:here|for me)$|^what time is (?<t>\d\S*(?: ?[ap]m)?|noon|midnight) (?:in )?(?<p>.+?)(?: time)? (?:here|for me|my time)$");
        return m.Success ? $"{m.Groups["t"].Value} {m.Groups["p"].Value} in here" : null;
    }

    public static (TimeSpan left, DateTime at)? Until(string s, DateTime now)
    {
        var m = M(Tidy(s.TrimEnd('?')), @"^(?:how (?:long|much time|many (?:hours|minutes))(?: is it| do i have| is there| left)?|time) (?:until|till|til|to|before|left until) (?:it'?s )?(?<t>.+)$");
        return m.Success && Phrases.Split("x at " + m.Groups["t"].Value, now) is ("x", { At: { } at }) ? (at - now, at) : null;
    }
}
