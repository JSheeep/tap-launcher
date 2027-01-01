using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Winnow;

/// When something should happen. Unfinished is "in" or "at" without the rest: it was meant to have a time, so it can't be read as now.
readonly record struct When(DateTime? At, bool Steam, bool Unfinished)
{
    public bool Any => At != null || Steam || Unfinished;
}

/// Understands plain sentences, with fixed patterns: no guessing, nothing leaves the PC. What it's sure of it says back, and the rest it leaves alone.
static class Phrases
{
    const string Unit = "(hours|hour|hrs|hr|h|minutes|minute|mins|min|m|seconds|second|secs|sec|s)";
    const string Amount = @"(?:\d+(?:\.\d+)?\s*|\b(?:half an?|an?|one|two|three|five|ten|fifteen|twenty|thirty)\s+)";
    static readonly string Span = $@"(?:an? hour and a half|{Amount}{Unit.Replace("(", "(?:")}(?![a-z])(?:(?:\s+and)?\s*{Amount}{Unit.Replace("(", "(?:")}(?![a-z]))*)";
    const string Clock = @"(?:\d{1,2}(?::\d\d)?\s*(?:am|pm|a\.m\.|p\.m\.)?|noon|midnight)";
    static readonly Dictionary<string, double> numbers = new() { ["a"] = 1, ["an"] = 1, ["one"] = 1, ["two"] = 2, ["three"] = 3, ["five"] = 5, ["ten"] = 10, ["fifteen"] = 15, ["twenty"] = 20, ["thirty"] = 30, ["half a"] = 0.5, ["half an"] = 0.5 };

    static Match M(string s, string pattern) => Regex.Match(s, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static string Cut(string s, string pattern, string with = "") => Regex.Replace(s, pattern, with, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// Without what people say around it: "please", "can you", "my computer".
    public static string Plain(string s)
    {
        s = Regex.Replace(s.Trim(), @"\s+", " ");
        s = Cut(s, @"^(hey |ok |okay )?(can|could|would|will) you |^(hey |ok |okay )?please | please$|[.!?]+$");
        return s.Trim();
    }

    // ---------- time ----------
    public static TimeSpan? Length(string s)
    {
        s = s.Trim();
        if (M(s, "^an? hour and a half$").Success) return TimeSpan.FromMinutes(90);
        double total = 0;
        int at = 0;
        foreach (Match m in Regex.Matches(s, $@"({Amount}){Unit}(?![a-z])", RegexOptions.IgnoreCase))
        {
            if (Cut(s[at..m.Index], @"\s+|\band\b") != "") return null;
            at = m.Index + m.Length;
            string n = Regex.Replace(m.Groups[1].Value.Trim().ToLowerInvariant(), @"\s+", " ");
            double v = numbers.TryGetValue(n, out double word) ? word : double.Parse(n, CultureInfo.InvariantCulture);
            total += v * (char.ToLowerInvariant(m.Groups[2].Value[0]) switch { 'h' => 3600, 's' => 1, _ => 60 });
        }
        if (at == 0 || s[at..].Trim() != "" || total <= 0 || total > 7 * 86400) return null;
        return TimeSpan.FromSeconds(total);
    }

    /// The next time a clock says this. "11" without am or pm is whichever of the two comes first.
    static DateTime? Next(string clock, string day, DateTime now)
    {
        clock = clock.Trim().ToLowerInvariant().Replace(".", "");
        int h, min = 0;
        bool either = false;
        if (clock == "noon") h = 12;
        else if (clock == "midnight") h = 0;
        else
        {
            var m = M(clock, @"^(\d{1,2})(?::(\d\d))?\s*(am|pm)?$");
            if (!m.Success) return null;
            h = int.Parse(m.Groups[1].Value);
            if (m.Groups[2].Success) min = int.Parse(m.Groups[2].Value);
            string half = m.Groups[3].Value;
            if (h > 23 || min > 59 || half != "" && (h == 0 || h > 12)) return null;
            if (half != "") h = h % 12 + (half == "pm" ? 12 : 0);
            else either = h is > 0 and <= 12 && !clock.StartsWith('0');
        }
        var t = now.Date.AddHours(h).AddMinutes(min);
        if (either && day == "tonight") { h = h % 12 + (h % 12 is > 0 and < 5 ? 0 : 12); t = now.Date.AddHours(h).AddMinutes(min); if (h == 12) t = now.Date.AddDays(1).AddMinutes(min); }
        else if (either && day == "tomorrow") { t = now.Date.AddHours(h % 12 + (h % 12 < 6 ? 12 : 0)).AddMinutes(min); } // 7 is in the morning, 3 in the afternoon
        else if (either) { t = now.Date.AddHours(h % 12).AddMinutes(min); while (t <= now) t = t.AddHours(12); }
        if (day == "tomorrow") return t.Date == now.Date ? t.AddDays(1) : t;
        while (t <= now) t = t.AddDays(1);
        return t;
    }

    /// Takes the time off the end of a sentence, or the start. Bare: also without "in" or "at", for things that nearly always have one.
    public static (string rest, When when) Split(string s, DateTime now, bool bare = false)
    {
        s = s.Trim();
        const string day = @"(?<day>\s+(?:today|tonight|tomorrow))?";
        foreach (var p in new[] { $@"^(?<rest>.*?)\s*\b(?:in|after)\s+(?<span>{Span})$", $@"^(?:in|after)\s+(?<span>{Span}),?\s+(?<rest>.+)$", bare ? $@"^(?<rest>.*?\D)\s*(?:\bfor\s+)?(?<span>{Span})$" : "" })
            if (p != "" && M(s, p) is { Success: true } m && Length(m.Groups["span"].Value) is { } l) return (m.Groups["rest"].Value.Trim(), new(now + l, false, false));
        // "in 30" is minutes. Only a whole number, and only at the end, so it reads the same while it's being typed.
        if (M(s, $@"^(?<rest>.*?)\s*\b(?:in|after{(bare ? "|for" : "")})\s+(?<n>\d{{1,4}})$") is { Success: true } n && int.Parse(n.Groups["n"].Value) is > 0 and var mins) return (n.Groups["rest"].Value, new(now.AddMinutes(mins), false, false));
        if (bare && M(s, @"^(?<rest>\D+?)\s+(?<n>\d{1,3})$") is { Success: true } b && !M(b.Groups["rest"].Value, @"\bat$").Success && int.Parse(b.Groups["n"].Value) is > 0 and var some) return (b.Groups["rest"].Value, new(now.AddMinutes(some), false, false));
        foreach (var p in new[] { $@"^(?<rest>.*?){day}\s*\b(?:at|by)\s+(?<clock>{Clock})$", $@"^(?<rest>.*?)\s*\b(?:at|by)\s+(?<clock>{Clock}){day}$", $@"^(?:at|by)\s+(?<clock>{Clock}){day},?\s+(?<rest>\D.*)$", bare ? $@"^(?<rest>\D*?)\s+(?<clock>\d{{1,2}}(?::\d\d\s*(?:am|pm)?|\s*(?:am|pm))|noon|midnight){day}$" : "" })
            if (p != "" && M(s, p) is { Success: true } m && Next(m.Groups["clock"].Value, m.Groups["day"].Value.Trim().ToLowerInvariant(), now) is { } t) return (m.Groups["rest"].Value.Trim(), new(t, false, false));
        if (M(s, @"^(?<rest>.*?)\s*\b(?:when|once|after|as soon as)\s+(?<what>.+)$") is { Success: true } w)
        {
            bool steam = M(w.Groups["what"].Value, @"\b(steam|downloads?|downloading|games?|updates?|updating)\b").Success && M(w.Groups["what"].Value, @"\b(done|finish\w*|complete\w*|over|ready|installed|downloads?|downloaded)\b").Success;
            return (w.Groups["rest"].Value, new(null, steam, !steam));
        }
        // What's left after these was going to be a time.
        if (M(s, @"^(?<rest>.*?\S)\s+(?:in|at|after|when|once|by|as soon as)(?:\s+(?<bit>\S.*))?$") is { Success: true } u && (bare || !u.Groups["bit"].Success)) return (u.Groups["rest"].Value, new(null, false, true));
        return (s, default);
    }

    /// "11:29 AM", "tomorrow at 7:00 AM"
    public static string Say(DateTime t, DateTime now) => (t.Date == now.Date ? "at " : t.Date == now.Date.AddDays(1) && t - now > TimeSpan.FromHours(6) ? "tomorrow at " : "at ") + t.ToShortTimeString();

    // ---------- the PC itself ----------
    public static readonly string[] Powers = ["Shut down", "Restart", "Sleep", "Sign out", "Lock"];

    /// "shut down in 30m", "turn off my computer at 11pm". Null when it's about something else.
    public static (string what, When when)? Power(string s, DateTime now)
    {
        s = Plain(s);
        const string pc = @"(?:(?:my|the|this) )?(?:computer|pc|laptop|desktop|machine|windows)";
        s = Cut(s, $@"\b(?:turn|switch|power|shut) off {pc}\b|\b(?:turn|switch|power|shut) {pc} off\b|\bshut {pc} down\b|\bshut ?down {pc}\b", "shut down");
        s = Cut(s, $@"\bput {pc} to sleep\b|\bsleep {pc}\b|\b(?:go|goes) to sleep\b", "sleep");
        s = Cut(s, $@"\b(restart|reboot|lock) {pc}\b", "$1");
        // The time may come first, and then what's left has to be exactly one of these.
        foreach (var (words, what) in new[] { (@"shut ?-?down|power off|power down|shut off", 0), ("restart|reboot", 1), ("sleep", 2), ("sign out|log out|log off|logoff|logout|sign off", 3), ("lock", 4) })
        {
            var (rest, when) = Split(s, now, true);
            string core = Cut(rest, @"\s+(?:timer|now|it)$|^(?:set (?:a |the )?)");
            if (M(core, $"^(?:{words})$").Success) return (Powers[what], when);
        }
        return null;
    }

    // ---------- reminders and timers ----------
    /// "remind me to stretch in 20 min", "timer until 5pm", "wake me at 7". The words are what it's about.
    public static (When when, string about)? Remind(string s, DateTime now)
    {
        s = Plain(s);
        var m = M(s, @"^(?:remind me|reminder|remember)\b\s*(.*)$");
        string kind = "";
        if (!m.Success) { m = M(s, @"^(?:set (?:an? |the )?)?(alarm)\b\s*(?:for\s+)?(.*)$"); if (m.Success) kind = "Alarm"; }
        if (!m.Success) { m = M(s, @"^(?:wake me)(?: up)?\b\s*(.*)$"); if (m.Success) kind = "Wake up"; }
        if (!m.Success) { m = M(s, @"^(?:set (?:an? )?)?timer (?:until|till|til|at)\b\s*(.*)$"); if (m.Success) kind = "Timer"; }
        if (!m.Success) return null;
        string rest = m.Groups[^1].Value.Trim();
        if (kind is "Alarm" or "Timer" && M(rest, @"^\d|^noon|^midnight").Success) rest = "at " + rest;
        if (kind == "Alarm" && M(rest, @"^at\s+\d+\s*" + Unit + @"(?![a-z])").Success && !M(rest, @"^at\s+\d+\s*(am|pm)").Success) rest = "in " + rest[3..];
        var (about, when) = Split(rest, now);
        about = Cut(about, @"^(?:to|that|about|for)\b\s*").Trim();
        if (kind == "" && about == "" && !when.Any) when = new(null, false, true);
        if (when.Steam) when = new(null, false, true);
        if (!when.Any) when = new(null, false, true);
        if (about == "") about = kind == "Timer" ? "" : kind;
        return (when, about.Length > 0 ? char.ToUpper(about[0]) + about[1..] : "");
    }

    /// "set a timer for 10 min" and "start a 10 minute timer", as "timer 10 min"
    public static string Timer(string s)
    {
        string t = Cut(Plain(s), @"^(?:set|start|make|add|begin)\s+(?:(?:an?|the|my)\s+)?(?=(?:.*\s)?timer\b)");
        return t.Length > 0 && t != Plain(s) ? t : s;
    }

    // ---------- on, off, up and down ----------
    /// "turn off show music", "hdr on", "disable alerts"
    public static (string what, bool on)? Switched(string s)
    {
        s = Plain(s).ToLowerInvariant();
        var m = M(s, @"^(?:turn|switch) (on|off) (.+)$");
        if (m.Success) return (The(m.Groups[2].Value), m.Groups[1].Value == "on");
        m = M(s, @"^(?:(?:turn|switch) )?(.+) (on|off)$");
        if (m.Success && m.Groups[1].Value is not ("turn" or "switch")) return (The(m.Groups[1].Value), m.Groups[2].Value == "on");
        m = M(s, @"^(enable|disable|show(?! me )|hide|stop showing) (.+)$");
        return m.Success ? (The(m.Groups[2].Value), m.Groups[1].Value is "enable" or "show") : null;
    }

    static string The(string s) => Cut(s, "^(?:the|my) ");

    /// What a level should become: a number, or this much more or less.
    public static (string what, int? to, int by)? Level(string s)
    {
        s = Plain(s).ToLowerInvariant();
        const string what = "(?<w>volume|vol|sound|brightness)";
        if (s is "louder" or "quieter") return ("volume", null, s == "louder" ? 10 : -10);
        if (s is "brighter" or "dimmer") return ("brightness", null, s == "brighter" ? 10 : -10);
        var m = M(s, $@"^(?:turn |set |make )?(?:the )?{what}(?: to)? (?<n>\d{{1,3}})\s*%?$");
        if (m.Success) return int.Parse(m.Groups["n"].Value) is var n && n <= 100 ? (Kind(m), n, 0) : null;
        m = M(s, $@"^(?:set |turn )?(?:the )?{what}(?: to)? (?<e>max|full|maximum|half|min|minimum)$");
        if (!m.Success) m = M(s, $@"^(?<e>max|full|maximum|half|min|minimum) {what}$");
        if (m.Success) return (Kind(m), m.Groups["e"].Value is "half" ? 50 : m.Groups["e"].Value.StartsWith("min") ? 0 : 100, 0);
        m = M(s, $@"^(?:turn )?(?:the )?{what} (?<d>up|down)(?: (?:by )?(?<n>\d{{1,2}})\s*%?)?$");
        if (!m.Success) m = M(s, $@"^(?:turn )?(?<d>up|down) (?:the )?{what}(?: (?:by )?(?<n>\d{{1,2}})\s*%?)?$");
        if (!m.Success) m = M(s, $@"^(?<d>raise|increase|lower|decrease|reduce) (?:the )?{what}(?: (?:by )?(?<n>\d{{1,2}})\s*%?)?$");
        if (!m.Success) return null;
        int by = m.Groups["n"].Success ? int.Parse(m.Groups["n"].Value) : 10;
        return (Kind(m), null, m.Groups["d"].Value is "up" or "raise" or "increase" ? by : -by);
        static string Kind(Match m) => m.Groups["w"].Value == "brightness" ? "brightness" : "volume";
    }

    // ---------- something with an app ----------
    /// "quit chrome", "mute discord", "spotify volume 40", "spotify volume down"
    public static (string deed, string app, int level)? WithApp(string s)
    {
        s = Plain(s).ToLowerInvariant();
        var m = M(s, @"^(?:set |turn )?(.+?)(?:'s)? (?:volume|vol)(?: to)? (\d{1,3})\s*%?$");
        if (m.Success && int.Parse(m.Groups[2].Value) is <= 100 and var level && The(m.Groups[1].Value) is not ("the" or "set" or "turn")) return ("volume", The(m.Groups[1].Value), level);
        m = M(s, @"^(?:set |turn )?(.+?)(?:'s)? (?:volume|vol) (up|down)(?: (?:by )?(\d{1,2})\s*%?)?$");
        if (m.Success && The(m.Groups[1].Value) is not ("the" or "set" or "turn")) return ("shift", The(m.Groups[1].Value), (m.Groups[2].Value == "up" ? 1 : -1) * (m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 10));
        m = M(s, @"^(force quit|force close|restart|relaunch|hide|quit|close|exit|kill|mute|unmute|pin|unpin|open|launch|start|run|switch to|go to) (.+)$");
        if (!m.Success) return null;
        string deed = m.Groups[1].Value switch { "force quit" or "force close" => "end", "restart" or "relaunch" => "renew", "hide" => "down", "close" or "exit" or "kill" => "quit", "launch" or "start" or "run" or "switch to" or "go to" => "open", var d => d };
        return (deed, The(m.Groups[2].Value), 0);
    }
}
