using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Winnow;

/// Rewrites a sentence said loosely as one that Phrases knows: "make spotify a bit quieter" becomes "spotify volume down 5".
/// Only asked when nothing understood it as it was. It never does anything itself: what comes out is read again, and shown before it's done.
static class Wishes
{
    const RegexOptions Plain = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    static Match M(string s, string pattern) => Regex.Match(s, pattern, Plain);
    static string Cut(string s, string pattern, string with = "") => Regex.Replace(s, pattern, with, Plain);

    const string Pc = @"(?:(?:my|the|this) )?(?:computer|pc|laptop|desktop|machine|thing)";
    const string Loudness = "volume|vol|sound|audio|noise", Light = "brightness|screen brightness|display brightness|screen|display|monitor|backlight", Tunes = "music|song|this song|the song|tunes|track|whatever's playing|what's playing";

    /// Without the words around what's asked: "hey, I want to", "for me", "right now".
    public static string Loosen(string s)
    {
        s = Regex.Replace(s.Trim().Replace('’', '\''), @"\s+", " ");
        for (string old = ""; old != s;)
        {
            old = s;
            s = Cut(s, @"^(?:hey|hi|ok|okay|yo|so|and|um|winnow)\b[,!]? +(?=\S)");
            s = Cut(s, @"^(?:please|just|can you|could you|would you|will you|can we|could we|can i|could i|i(?: would|'d)? (?:want|need|like)(?: you)? to|i wanna|i'm gonna|let'?s|let us|go ahead and|help me(?: to)?|try to|you can|you should|i want you to) +(?=\S)");
            s = Cut(s, @",? +(?:please|thanks|thank you|for me|right now|right away|immediately|already|real quick|quickly|asap|if you can|if possible|will you|would you|can you)$|[.!]+$").Trim();
        }
        return Regex.Replace(Cut(s, @"\b(?:please|just|really|kinda|kind of|sort of) "), @"\s+", " ").Trim();
    }

    /// The PC itself and reminders, which come with a time.
    public static string? Whole(string text)
    {
        string s = Loosen(text), t = s;
        s = Cut(s, @"\b(?:log|sign) (?:me|myself) (out|off)\b", "log $1");
        s = Cut(s, @"^lock (?:(?:my|the|this) )?(?:screen|display|account|session|it|everything|up)\b", "lock");
        s = Cut(s, $@"^(?:restart|reboot) (?:everything|it|{Pc})\b|^(?:give {Pc} a|do a) (?:restart|reboot)\b|^turn (?:it|{Pc}) off and (?:back )?on(?: again)?\b", "restart");
        s = Cut(s, "^shut it down\\b|^turn it off (?=(?:in|at|after|when)\\b)", "shut down ").Replace("  ", " ").Trim();
        s = Cut(s, $@"^(?:turn|shut|power|switch) (?:everything|it all|{Pc}) (?:off|down)\b|^(?:turn|shut|power|switch) (?:off|down) (?:everything|it all|{Pc})\b|^kill the power\b", "shut down");
        s = Cut(s, $@"^(?:put|send|make) {Pc} (?:to sleep|sleep|go to sleep)\b|^let {Pc} sleep\b", "sleep");
        // The time in front, and other ways to ask for a reminder.
        const string ask = @"(?:remind|tell|nudge|alert|notify|ping|warn) me(?: that| to| about| when it's time to| it's time to)?|don'?t let me forget(?: to| about| that)?|let me know(?: to| that| about)?|make sure i (?:remember to|don'?t forget to)?";
        if (M(s, $@"^(?<when>(?:in|at|by|after|tomorrow|tonight)\b.*?),? (?:{ask}) (?<what>.+)$") is { Success: true } m) s = $"remind me to {m.Groups["what"].Value.Trim()} {m.Groups["when"].Value}";
        else if (!M(s, "^remind me").Success) s = Cut(s, $"^(?:{ask}) +", "remind me to ");
        s = Cut(s, @"\b(?:when|once) it'?s (?=\d|noon|midnight)", "at ");
        s = Cut(s, @"^(?:get|wake) me up\b", "wake me up");
        return s != "" && !s.Equals(text.Trim(), StringComparison.OrdinalIgnoreCase) ? s : s != t ? s : null;
    }

    /// What this could mean, likeliest first, each as something Phrases reads. "it" and nothing at all are the PC's own sound.
    public static IEnumerable<string> Of(string text)
    {
        string q = Loosen(text).ToLowerInvariant();
        if (q == "") yield break;
        yield return q;
        if (Question(q) || !q.Contains(' ') && !text.Trim().Contains(' ') && q is not ("silence" or "hush" or "shush" or "unpause")) yield break; // one word is far more often the start of a name

        // ---------- music ----------
        if (M(q, @"^(?:stop|pause|hold|halt)(?: playing)?(?: (?:it|playing|the song|this song|this|my music|the track|playback|the music|music|whatever's playing))?$").Success) yield return "pause";
        if (M(q, @"^(?:unpause|continue|keep playing|start playing|play|resume)(?: (?:it|the song|this song|the music|my music|music|playing|again|playback))?(?: again)?$").Success) yield return "resume";
        if (M(q, @"^(?:skip|next|change)(?: (?:this|the|that|to the next))?(?: (?:song|track|one))?$|^skip (?:ahead|forward)$|^(?:play|go to) (?:the )?next(?: (?:song|track|one))?$|^(?:i (?:don'?t like|hate) this song)$").Success) yield return "next song";
        if (M(q, @"^(?:go )?back (?:a|one) (?:song|track)$|^(?:play|go(?: back)? to) (?:that|the last|the previous|last|previous)(?: (?:song|track|one))?(?: again)?$|^previous(?: (?:song|one))?$").Success) yield return "previous song";

        // ---------- light and dark ----------
        if (M(q, $@"^(?:(?:make|turn|go|switch|set|change|use)\b ?)(?:(?:it|everything|windows|{Pc}|the theme|my theme)\b ?)?(?:to |look )?(?:the )?(?<w>dark|light|night|day)(?: ?(?:mode|theme|colou?rs))?$") is { Success: true } dm) yield return dm.Groups["w"].Value is "dark" or "night" ? "dark mode on" : "light mode on";
        if (q == "night mode") yield return "dark mode on";
        if (M(q, @"(?:\bto|\bat|^)? ?(?<n>\d{2,3}) ?(?:hz|hertz|fps)$") is { Success: true } hz && M(q, @"^(?:(?:set|make|put|change|switch|run|use|i want|i need|give me|go)\b|(?:my |the )?(?:screen|monitor|display|refresh))").Success) yield return hz.Groups["n"].Value + " hz";

        // ---------- sound off and on ----------
        if (M(q, $@"^(?:silence|hush|shush|quiet|shut up|mute|cut)(?: (?:it|everything|all|{Pc}|(?:the |all )?(?:{Loudness})))?$|^(?:turn|switch|cut|kill|stop) (?:off )?(?:the |all |my )?(?:{Loudness})(?: off)?$|^no (?:sound|noise|audio)$|^stop making (?:any )?(?:noise|sound)s?$").Success && q != "mute") yield return "mute";
        if (M(q, $@"^(?:turn|switch|bring|put) (?:back )?(?:on )?(?:the |my )?(?:{Loudness})(?: back)?(?: on)?$|^(?:sound|audio) (?:back )?on$|^unmute(?: (?:it|everything|{Pc}))$").Success && !M(q, @"\boff\b").Success) yield return "unmute";
        if (M(q, $@"^(?:silence|hush|shush|shut up|quiet|mute)(?: the (?:{Loudness}) (?:of|on|in|from))? (?<t>.+)$|^(?:turn off|switch off|cut|kill|stop|no)(?: the)? (?:{Loudness}) (?:of|on|in|from|for) (?<t>.+)$|^(?:turn|switch) (?:off )?(?<t>.+?)(?:'s)? (?:{Loudness})(?: off)?$") is { Success: true } sh && !M(q, @"\bon\b|\bup\b|\bdown\b").Success) yield return "mute " + Name(sh.Groups["t"].Value);
        if (M(q, "^shut (?<t>.+) up$") is { Success: true } su) yield return "mute " + Name(su.Groups["t"].Value);
        if (M(q, $@"^(?:let me hear|unsilence|unmute) (?<t>.+?)(?: again)?$|^(?:turn|switch) (?:on )?(?<t>.+?)(?:'s)? (?:{Loudness}) (?:back )?on$") is { Success: true } un) yield return "unmute " + Name(un.Groups["t"].Value);

        // ---------- louder, dimmer, up, down ----------
        foreach (var level in Levels(q)) yield return level;

        // ---------- size of the text, and the web search ----------
        if (M(q, @"^(?:make |get |have |use |increase |decrease |reduce )?(?:the |my )?(?:(?:winnow|text|font|letters|everything|it|bar|text size|font size|size)\b ?)?(?:size )?(?:to )?(?:be |a bit |a little )?(?<w>bigger|larger|smaller|tinier)(?: (?:text|font|letters|size))?$") is { Success: true } sz) yield return "size " + (sz.Groups["w"].Value is "bigger" or "larger" ? "bigger" : "smaller");
        if (M(q, @"^(?<w>increase|decrease|reduce) (?:the )?(?:text|font)(?: size)?$") is { Success: true } sw) yield return "size " + (sw.Groups["w"].Value == "increase" ? "bigger" : "smaller");
        if (M(q, @"^(?:the |this )?(?:text|font|winnow|it|everything|letters)(?:'s| is| are) (?:too|so|way too) (?<w>small|tiny|big|large|huge)$") is { Success: true } too) yield return "size " + (too.Groups["w"].Value is "small" or "tiny" ? "bigger" : "smaller");
        if (M(q, @"^(?:(?:change|set|make|turn) )?(?:the |my )?(?:text|font|winnow|letters|size|text size|font size)(?: size)?(?: to)? (?<w>small|normal|large|big|medium)$") is { Success: true } st) yield return "size " + st.Groups["w"].Value.Replace("big", "large").Replace("medium", "normal");
        if (M(q, @"^(?:use|search with|switch to|change to|search using|make) (?<e>[a-z]+)(?: (?:for|as) .*(?:search|engine).*| instead| to search(?: the web)?)?$") is { Success: true } en) yield return "web search " + en.Groups["e"].Value;

        // ---------- options ----------
        if (M(q, @"^(?:(?:stop|quit|don'?t|do not|never|no more|no|i don'?t (?:want|need|like)(?: to see)?|i'?m sick of|without|get rid of|remove|kill|lose|hide|disable|deactivate|turn off|switch off)\b)(?: (?:show(?:ing)?|us(?:e|ing)|display(?:ing)?|see(?:ing)?|giv(?:e|ing) me|send(?:ing)?|(?:alert|warn|notify|tell|bother|bug)(?:ing)? me (?:about|with|of|when)|me|any|the|my|all))* (?<t>.+)$") is { Success: true } off) yield return "turn off " + off.Groups["t"].Value;
        if (M(q, @"^(?<v>(?:start|always|i want|i'd like|allow|activate|enable|bring back|give me|let me have|keep|turn on|switch on)\b)(?: (?:show(?:ing)?|us(?:e|ing)|display(?:ing)?|see(?:ing)?|to see|me|the|my|all))* (?<t>.+)$") is { Success: true } on) yield return (on.Groups["v"].Value is "start" or "always" or "allow" or "activate" or "enable" or "turn on" or "switch on" ? "turn on " : "show ") + on.Groups["t"].Value;

        // ---------- apps ----------
        if (M(q, @"^(?:get rid of|get out of|shut (?:down|off)|shut|end|terminate|leave|stop|i'?m done with|done with|force quit|force close|x out(?: of)?|turn off|kill|close (?:out of|out|down)|quit out of|exit out of|close|quit|exit) (?<t>.+)$") is { Success: true } qt) yield return "quit " + Name(qt.Groups["t"].Value);
        if (M(q, @"^turn (?<t>.+) off$") is { Success: true } to) yield return "quit " + Name(to.Groups["t"].Value);
        if (M(q, @"^(?:bring|pull) (?<t>.+?)(?: back)? up$") is { Success: true } bu) yield return "open " + Name(bu.Groups["t"].Value);
        if (M(q, @"^(?:bring up|pull up|show me|show|take me(?: back)? to|go back to|get back to|fire up|load(?: up)?|get|start up|boot up|let me see|i want|i need|jump to|switch (?:over|back) to|hop (?:over |back )?to|open up|launch|open|find)(?: the| my| me)* (?<t>.+)$") is { Success: true } op) yield return "open " + Name(op.Groups["t"].Value);
    }

    /// Something to look up, or for someone else to answer. Not an instruction.
    public static bool Question(string q) => M(q, @"^(?:how|why|what|what's|who|who's|when|where|which|is|are|does|do|did|should|was|were)\b").Success;

    static IEnumerable<string> Levels(string q)
    {
        if (M(q, $@"^(?:(?:turn|crank|put|bring|set) )?(?<t>.*?) ?all the way (?<d>up|down)$|^max(?: out)? (?<t>.+)$") is { Success: true } full)
        {
            string t = Target(full.Groups["t"].Value), n = full.Groups["d"].Value == "down" ? "0" : "100";
            yield return t == "brightness" ? $"brightness {n}" : t == "" ? $"volume {n}" : $"{t} volume {n}";
            yield break;
        }
        string by = "";
        if (M(q, @" (?:a (?:little|tiny|small|wee)(?: bit)?|a bit|slightly|a touch|a notch|a tad)(?= |$)") is { Success: true } some) (by, q) = (" 5", q.Remove(some.Index, some.Length));
        else if (M(q, @" (?:a lot|a ton|way|much|a bunch|loads)(?= |$)") is { Success: true } lots) (by, q) = (" 25", q.Remove(lots.Index, lots.Length));
        q = q.Trim();

        // "spotify is too loud", "it's too dark"
        var m = M(q, @"^(?:(?<t>.*?)(?:'s| is| are| sounds?| looks?)? ?)?\b(?<n>too|so|not) (?<a>loud|noisy|quiet|silent|soft|low|high|bright|dark|dim)(?: enough)?$");
        if (m.Success)
        {
            string a = m.Groups["a"].Value;
            bool light = a is "bright" or "dark" or "dim", more = a is "quiet" or "silent" or "soft" or "low" or "dark" or "dim";
            if (m.Groups["n"].Value == "not") more = !more;
            yield return light ? "brightness " + (more ? "up" : "down") + by : Sound(m.Groups["t"].Value, more ? "up" : "down", by);
            yield break;
        }
        // "make the music quieter", "louder"
        m = M(q, @"^(?:(?:make|turn|get|set|play) )?(?<t>.*?) ?\b(?<a>louder|quieter|softer|brighter|dimmer|darker|less bright|less loud|not so loud|more quiet)$");
        if (m.Success)
        {
            string a = m.Groups["a"].Value;
            if (a is "brighter" or "dimmer" or "darker" or "less bright") yield return "brightness " + (a == "brighter" ? "up" : "down") + by;
            else yield return Sound(m.Groups["t"].Value, a == "louder" ? "up" : "down", by);
            yield break;
        }
        if (M(q, $@"^(?<d>dim|brighten)(?: up)?(?: (?:it|the lights?|(?:the |my )?(?:{Light})))$") is { Success: true } lit) { yield return "brightness " + (lit.Groups["d"].Value == "dim" ? "down" : "up") + by; yield break; }
        // "turn it down", "bring up discord by 20", "lower the brightness to 30"
        if (M(q, @"^i can(?:'?t|not)(?: even)? hear (?<t>.+)$") is { Success: true } deaf) { yield return Sound(deaf.Groups["t"].Value, "up", by == "" ? " 25" : by); yield break; }
        const string end = @"(?: (?<how>by|to|at) (?<n>\d{1,3}|half|max|full|maximum|minimum|min) ?(?:%|percent)?)?$";
        m = M(q, @"^(?:turn|crank|bump|put|drag|push|move|go) (?<t>.*?)(?: back)? ?\b(?<d>up|down)" + end);
        if (!m.Success) m = M(q, $@"^(?:bring|take|pull) (?<t>it|that|this|.*\b(?:{Loudness}|{Light}|{Tunes}))(?: back)? (?<d>up|down)" + end);
        if (!m.Success) m = M(q, @"^(?:turn|crank) (?<d>up|down) (?<t>.+?)" + end);
        if (!m.Success) m = M(q, $@"^(?:bring|pull|take) (?<d>up|down) (?<t>.*\b(?:{Loudness}|{Light}|{Tunes})\b.*?)" + end); // "pull up discord" is opening it
        if (!m.Success) m = M(q, @"^(?<d>raise|increase|boost|up|lower|reduce|decrease|drop|cut) (?<t>.+?)" + end);
        if (m.Success)
        {
            bool up = m.Groups["d"].Value is "up" or "raise" or "increase" or "boost";
            string n = Number(m.Groups["n"].Value);
            yield return m.Groups["how"].Value is "to" or "at" ? Target(m.Groups["t"].Value) is var at && at == "brightness" ? $"brightness {n}" : at == "" ? $"volume {n}" : $"{at} volume {n}"
                : Target(m.Groups["t"].Value) == "brightness" ? "brightness " + (up ? "up" : "down") + (n != "" ? " " + n : by) : Sound(m.Groups["t"].Value, up ? "up" : "down", n != "" ? " " + n : by);
            yield break;
        }
        // "put discord at 40%", "volume to half", "spotify on 30"
        m = M(q, @"^(?:(?:set|put|make|change|turn|bring|get|have|keep|i want) )?(?<t>.+?)(?: (?:to|on|at))? (?<n>\d{1,3}|half|max|full|maximum|minimum|min) ?(?<p>%|percent)?$");
        if (m.Success && (m.Groups["p"].Success || M(q, @"^(?:set|put|make|change|turn|bring|keep)\b|\b(?:to|on)\b").Success || Target(m.Groups["t"].Value) is "" or "brightness" or "music"))
        {
            string t = Target(m.Groups["t"].Value), n = Number(m.Groups["n"].Value);
            yield return t == "brightness" ? $"brightness {n}" : t == "" ? $"volume {n}" : $"{t} volume {n}";
        }
    }

    static string Number(string n) => n is "half" ? "50" : n is "max" or "full" or "maximum" ? "100" : n is "min" or "minimum" ? "0" : n;
    static string Sound(string t, string way, string by) => Target(t) is { Length: > 0 } app && app != "brightness" ? $"{app} volume {way}{by}" : (Target(t) == "brightness" ? "brightness " : "volume ") + way + by;

    /// What it's about: "" for the PC's own sound, brightness, music, or the name of an app.
    static string Target(string t)
    {
        t = Name(t);
        t = Cut(t, $@"^(?:{Loudness})(?: level)? (?:of|on|for|in) (?:the |my )?");
        if (M(t, $"^(?:{Light})$").Success) return "brightness";
        t = Cut(t, $@"(?:'s)? ?\b(?:{Loudness})(?: level)?$").Trim();
        if (M(t, $"^(?:{Tunes})$").Success) return "music";
        return M(t, $"^(?:|it|this|that|everything|all|things|{Pc}|system|windows|master|main|speakers?|headphones|headset)$").Success ? "" : t;
    }

    static string Name(string t) => Cut(t.Trim(), @"^(?:(?:the|my|all|that|this) )+(?=\S)| (?:app|application|program|window|windows)$").Trim();

    /// "open my downloads folder", "where are the bluetooth settings", "how do I change my wallpaper": what to look for.
    public static string? Sought(string text)
    {
        string q = Loosen(text).TrimEnd('?', ' ');
        var m = M(q, @"^(?:open(?: up)?|show(?: me)?|go to|take me to|bring up|pull up|find(?: me)?|get to|look for|search for|change|adjust|edit|see|view|check|manage|set up|configure|where(?:'s| is| are| (?:can|do) i (?:find|change|see|set|get to|turn on|turn off))|how (?:do|can) i (?:change|set|get to|find|open|see|adjust|turn on|turn off|set up|configure|connect|add|remove|manage|check)|turn on|turn off|enable|disable|connect(?: to)?|pair|add|i want to (?:see|change)|let me (?:see|change)) (?:(?:the|my|me|a|an|all|some|to) )*(?<t>.+)$");
        string t = Cut(m.Success ? m.Groups["t"].Value : q, @"(?: on| in)? (?:(?:on|in) )?(?:my |this |the )?(?:computer|pc|laptop|windows)$");
        t = Cut(t, @" (?:settings?|options?|page|folder|app|window|screen|website|site|preferences|menu)$").Trim();
        return t.Length > 1 && !t.Equals(text.Trim(), StringComparison.OrdinalIgnoreCase) ? t : null;
    }

    static readonly HashSet<string> small = ["a", "an", "the", "my", "me", "of", "in", "on", "to", "for", "with", "when", "that", "this", "and", "or", "at", "from", "i", "it", "is", "are", "so", "thing", "things", "stuff", "winnow", "app", "apps", "all", "any", "option", "setting", "settings", "feature", "up", "out", "those", "these", "showing", "popping"];

    /// Which of these are meant, by name or by the other words for them. Endings don't matter: "alerts", "alert", "alerting".
    public static List<int> Fits(string said, IReadOnlyList<(string name, string words)> all)
    {
        var typed = Split(said).Where(w => !small.Contains(w)).ToList();
        if (typed.Count == 0) return [];
        var fit = new List<(int at, double s)>();
        for (int i = 0; i < all.Count; i++)
        {
            List<string> name = Split(all[i].name), words = Split(all[i].words);
            double s = 0;
            foreach (var t in typed) { if (name.Any(n => Same(n, t))) s += 1; else if (words.Any(w => Same(w, t))) s += 0.5; else { s = 0; break; } }
            if (s > 0) fit.Add((i, s - 0.02 * name.Count(n => !small.Contains(n))));
        }
        if (fit.Count == 0) return [];
        double best = fit.Max(f => f.s);
        return fit.Where(f => f.s > best - 0.3).OrderByDescending(f => f.s).Select(f => f.at).ToList();
    }

    static List<string> Split(string s) => [.. s.ToLowerInvariant().Split([' ', '-', ',', '?', '.'], StringSplitOptions.RemoveEmptyEntries)];

    static bool Same(string a, string b)
    {
        if (a == b) return true;
        static string Stem(string w) => w.Length < 5 ? w.Length == 4 && w.EndsWith('s') ? w[..3] : w : Regex.Replace(w, "(?:ies|ings?|ers?|ed|es|s|e|y)$", "");
        return Stem(a) == Stem(b) && Stem(a).Length > 2;
    }
}
