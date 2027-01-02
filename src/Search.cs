using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Winnow;

sealed class Item
{
    public required string Title;
    public bool? Switch;          // on or off, drawn as a switch at the right
    public string Key = "";       // keeps the selection on the same row when the list refreshes
    public string By = "";        // quiet text after the title
    public string Note = "";      // or under it, in settings
    public bool? Fold;            // a heading that opens and closes what's under it, and whether it's open
    public bool Inset;            // under one of those
    public Line? Cells;           // the columns of a command, in the table of them
    public string Right = "";     // quiet text at the right edge
    public bool Wraps;            // the title takes as many lines as it needs, up to eight
    public bool Rich;             // headings and bold in it are shown as that
    public bool Long;             // or as many as there are
    public bool Says;             // only tells you something, so it can't be picked. Drawn as quiet text
    public string Verb = "Open";  // what Enter does, shown in the footer
    public string? Glyph;         // drawn icon
    public Func<System.Windows.FrameworkElement>? Picture; // or one of its own
    public bool Opens;            // leads to a page with more
    public bool Sorted;           // can be moved among the others that can
    public bool Pinned;           // for things that are pinned from their row, and sorted there
    public Action? TogglePin;
    public string? IconPath;      // or the real icon of an app or file
    public bool Folder;           // that file is a folder, so there's something in it
    public string? AppId, FilePath, OutputId, VolumePath;
    public Func<AppEntry?>? AppOf; // the app a window belongs to
    public Scene? SceneOf;
    public Shortcut? LinkOf;
    public Can? CanOf;
    public Clip? ClipOf;          // what there is to see beside the list
    public Note? NoteOf;
    public (string a, string b)? Sides; // what you typed and the answer, next to each other
    public bool Chips;            // spelled out under the row, with this many done
    public int ChipsDone;
    public bool? Check;           // a checkbox in front
    public string? Heading;       // a quiet line above the row
    public Action? HeadRun;       // with a small button beside it, to change what's under it
    public bool Found;            // from the file search, so it goes under "Files"
    public string Kind = "";      // what it is, in the results: an application, a command, a window
    public bool Pref;             // one of Winnow's own settings
    public bool Dot;              // it's open right now
    public string? Lead;          // the letter this starts, in the list of all apps
    public int? Battery;
    public string? Learn;         // remembered as the pick for what was typed
    public string? Confirm;       // shown until Enter is pressed a second time
    public bool Tick, Gap, IsMedia;
    public bool Cell;             // only its picture, side by side with the others. Its name is in the footer
    public bool Big;              // an answer, large
    public bool Keys;             // the text at the right is a shortcut, drawn as keys
    public double? Full;          // how much of it is used, from 0 to 1
    public int? Level;            // shows a slider
    public Action<int>? SetLevel;
    public Func<int?>? ReadLevel;
    public string[] Options = []; // its choices, listed when the value at the right is clicked
    public int At;
    public Action<int>? Take;
    public Func<string>? ReadRight; // text at the right that keeps changing, like a countdown
    public (string text, Action run)[]? More; // extra actions behind Ctrl K
    public Func<string?>? Back;   // how it is now, in words that put it back like that. Asked right before it runs
    public Func<bool>? Run;       // returns true when the launcher should close
}

static class Glyphs
{
    /// The icons a sound output can have.
    public static readonly (string name, string path)[] Outputs =
    [
        ("Headphones", Output), ("Headset", "M4 14v-2a8 8 0 0 1 16 0v2M4 14h3v6H4zM17 14h3v6h-3zM18.500 20c0 1.500-1.500 2.500-5 2.500"),
        ("Earbuds", "M8 4a3.500 3.500 0 1 0 0 7v9M8 4v7M16 4a3.500 3.500 0 1 1 0 7v9M16 4v7"),
        ("Speaker", "M6 3h12v18H6zM12 11a3.500 3.500 0 1 0 0 7a3.500 3.500 0 0 0 0-7M12 6.500h.01"),
        ("Monitor", Screen), ("TV", "M3 8h18v12H3zM8 3l4 5 4-5"), ("Controller", Pad), ("Bluetooth", Bluetooth)
    ];

    public const string
        Gift = "M4 9h16v4H4zM6 13v7h12v-7M12 9v11M12 9c-5 0-5-5-2-5 2 0 2 5 2 5zM12 9c5 0 5-5 2-5-2 0-2 5-2 5z", Bolt = "M13 3L5 14h6l-1 7 8-11h-6z", Trans = "M4 6h9M8.500 4v2M11 6c-.6 3.500-3 6.500-6.500 8M6.500 9.500c1.200 2.200 3 3.700 5 4.500M12 20l4-10 4 10M13.400 17h5.200", Days = "M5 6h14v14H5zM5 10h14M9 3v5M15 3v5", Less = "M6 12h12", Stop = "M8 3h8l5 5v8l-5 5H8l-5-5V8zM9.500 9.500l5 5M14.500 9.500l-5 5", Cut = "M6 15a3 3 0 1 0 0 6a3 3 0 0 0 0-6M18 15a3 3 0 1 0 0 6a3 3 0 0 0 0-6M7.500 15.500L17 3M16.500 15.500L7 3",
        Dusk = "M3 18h18M7 18a5 5 0 0 1 10 0M12 6v3M5 10l2 2M19 10l-2 2", Marker = "M7 4h10v16l-5-4-5 4z", Bulb = "M9.500 18h5M10.500 21h3M9 15a6 6 0 1 1 6 0v3h-6z", Layers = "M12 4l9 5-9 5-9-5zM3 14l9 5 9-5", Smile = "M12 3a9 9 0 1 0 0 18a9 9 0 0 0 0-18M8.500 14.500a4.200 4.200 0 0 0 7 0M9 9.500h.01M15 9.500h.01",
        Target = "M12 6a6 6 0 1 0 0 12a6 6 0 0 0 0-12M12 2v4M12 18v4M2 12h4M18 12h4", Pencil = "M4 20l1-4L16 5l3 3L8 19zM14 7l3 3", Link = "M10 14a4 4 0 0 0 6 0l3-3a4 4 0 0 0-6-6l-1 1M14 10a4 4 0 0 0-6 0l-3 3a4 4 0 0 0 6 6l1-1", Bar = "M3 8h18v8H3zM7 12h5", Rows = "M9 6h11M9 12h11M9 18h11M4 6h.01M4 12h.01M4 18h.01", Battery = "M3 8h15v8H3zM21 11v2M6 11v2M9 11v2", Pulse = "M3 12h4l3-7 4 14 3-7h4", Half = "M12 3a9 9 0 1 0 0 18a9 9 0 0 0 0-18M12 3v18M12 8h5M12 12h7M12 16h5",
        Out = "M8 16L17 7M9 7h8v8", Devices = "M3 5h13v9H3zM2 18h10M16 9h5v11h-5zM18.500 17h.01", Caret = "M9 4c2 0 3 1 3 3c0-2 1-3 3-3M12 7v10M9 20c2 0 3-1 3-3c0 2 1 3 3 3", Scan = "M4 8V4h4M16 4h4v4M20 16v4h-4M8 20H4v-4M8 10h8M8 14h5", Chip = "M7 7h10v10H7zM10 3v4M14 3v4M10 17v4M14 17v4M3 10h4M3 14h4M17 10h4M17 14h4", Fan = "M12 10a2 2 0 1 0 0 4a2 2 0 0 0 0-4M12 10c-3-7 4-8 4-4c0 2-2 3-4 4M14 12c7-3 8 4 4 4c-2 0-3-2-4-4M12 14c3 7-4 8-4 4c0-2 2-3 4-4M10 12c-7 3-8-4-4-4c2 0 3 2 4 4",
        Up = "M5 4h14M12 20V9M7 13l5-5 5 5", Film = "M3 7h12v10H3zM15 11l6-4v10l-6-4", Drive = "M5 5h14l2 9v5H3v-5zM3 14h18M17 16.500h.01",
        Bell = "M6 16V11a6 6 0 0 1 12 0v5l2 2H4zM10 21h4", Person = "M12 4a4 4 0 1 0 0 8a4 4 0 0 0 0-8M4 20c1-8 15-8 16 0", Mic = "M12 3a3 3 0 0 0-3 3v5a3 3 0 0 0 6 0V6a3 3 0 0 0-3-3M5 11a7 7 0 0 0 14 0M12 18v3", Info = "M12 3a9 9 0 1 0 0 18a9 9 0 0 0 0-18M12 11v5M12 8h.01",
        Picture = "M4 5h16v14H4zM4 16l5-5 4 4 3-3 4 4M15 9h.01", Camera = "M4 8h4l2-3h4l2 3h4v11H4zM12 10a3.500 3.500 0 1 0 0 7a3.500 3.500 0 0 0 0-7", Printer = "M7 9V4h10v5M7 17H4V9h16v8h-3M7 14h10v6H7z", Key = "M8 11a4 4 0 1 0 0 8a4 4 0 0 0 0-8M11 12l9-8M17 7l2 2", Disk = "M4 5h16v14H4zM4 14h16M16 16.500h.01", Tool = "M14 6a4 4 0 0 1 5-1l-3 3 1 2 3-3a4 4 0 0 1-6 5l-7 8-3-3 8-7a4 4 0 0 1 2-4",
        Chat = "M4 5h16v11H11l-4 4v-4H4z", Code = "M8 8l-4 4 4 4M16 8l4 4-4 4",
        Case = "M4 8h16v11H4zM9 8V5h6v3M4 13h16", Spark = "M12 3l2 7 7 2-7 2-2 7-2-7-7-2 7-2z",
        Mouse = "M12 3a6 6 0 0 0-6 6v6a6 6 0 0 0 12 0V9a6 6 0 0 0-6-6M12 7v3", Keys = "M3 7h18v10H3zM7 10.500h.01M11 10.500h.01M15 10.500h.01M8 14h8",
        Clock = "M12 3a9 9 0 1 0 0 18a9 9 0 0 0 0-18M12 7v5l3 3", Windows = "M3 5h13v10H3zM8 15v4h13V9h-5", Clip = "M7 5h10v15H7zM10 3h4v4h-4zM10 11h4M10 15h4", Swap = "M4 8h14M14 4l4 4-4 4M20 16H6M10 12l-4 4 4 4",
        More = "M6 9l6 6 6-6", Tiles = "M4 4h6v6H4zM14 4h6v6h-6zM4 14h6v6H4zM14 14h6v6h-6z", Lock = "M6 11h12v9H6zM8.500 11V8a3.500 3.500 0 0 1 7 0v3", Again = "M19 12a7 7 0 1 1-2-5M17 3v4h-4", Leave = "M10 4H5v16h5M14 8l4 4-4 4M18 12H9",
        Trash = "M5 7h14M9 7V4h6v3M7 7l1 13h8l1-13", Pin = "M9 4h6l-1 6 3 3H7l3-3zM12 13v7", Plus = "M12 5v14M5 12h14", Cross = "M6 6l12 12M18 6L6 18", Shield = "M12 3l7 3v5c0 5-3 8-7 10-4-2-7-5-7-10V6z", Folder = "M3 6h7l2 2h9v11H3z", Copy = "M8 8h12v12H8zM4 16V4h12", Letter = "M5 20L12 4l7 16M8 14h8", Down = "M12 4v11M7 11l5 5 5-5M5 20h14", Back = "M15 5l-7 7 7 7", Check = "M5 12l5 5 9-10", Screen = "M3 5h18v11H3zM8 20h8M12 16v4", Pad = "M7 8h10a5 5 0 0 1 0 9l-2-2H9l-2 2a5 5 0 0 1 0-9zM8 11v3M6.500 12.500h3M16 12.500h.01",
        Search = "M11 4a7 7 0 1 0 0 14a7 7 0 0 0 0-14M16 16l5 5",
        Web = "M12 3a9 9 0 1 0 0 18a9 9 0 0 0 0-18M3 12h18M12 3c3.500 4 3.500 14 0 18M12 3c-3.500 4-3.500 14 0 18",
        Wifi = "M3 9a13 13 0 0 1 18 0M6 12.500a8.500 8.500 0 0 1 12 0M9 16a4 4 0 0 1 6 0M12 19h.01",
        Bluetooth = "M7 8l10 8-5 4V4l5 4-10 8",
        Moon = "M20 14A8 8 0 1 1 10 4a7 7 0 0 0 10 10z",
        Sun = "M12 8a4 4 0 1 0 0 8a4 4 0 0 0 0-8M12 2v2M12 20v2M2 12h2M20 12h2M5 5l1.500 1.500M17.500 17.500L19 19M5 19l1.500-1.500M17.500 6.500L19 5",
        Gear = "M4 7h9M17 7h3M15 5a2 2 0 1 0 0 4a2 2 0 0 0 0-4M4 17h3M11 17h9M9 15a2 2 0 1 0 0 4a2 2 0 0 0 0-4",
        Power = "M12 3v9M6 7a8 8 0 1 0 12 0",
        Calc = "M5 3h14v18H5zM8 7h8M8 12h.01M12 12h.01M16 12h.01M8 16h.01M12 16h.01M16 16h.01",
        Speaker = "M4 9h4l5-4v14l-5-4H4zM16 9a4 4 0 0 1 0 6",
        Muted = "M4 9h4l5-4v14l-5-4H4zM16 9l5 6M21 9l-5 6",
        Output = "M4 14v-2a8 8 0 0 1 16 0v2M4 14h3v6H4zM17 14h3v6h-3z",
        File = "M6 3h9l4 4v14H6zM9 11h7M9 15h7",
        Shuffle = "M3 7h4l10 10h4M18 14l3 3-3 3M3 17h4l3-3M14 10l3-3h4M18 4l3 3-3 3", Repeat = "M4 12V9a3 3 0 0 1 3-3h13M17 3l3 3-3 3M20 12v3a3 3 0 0 1-3 3H4M7 21l-3-3 3-3", RepeatOne = Repeat + "M11 11l1.5-1v4.5",
        Prev = "M18 6v12l-9-6zM6 6v12", Next = "M6 6v12l9-6zM18 6v12",
        Play = "M8 6v12l10-6z", Pause = "M9 6v12M15 6v12",
        Note = "M9 18V5l11-2v13M9 18a3 3 0 1 1-6 0a3 3 0 0 1 6 0M20 16a3 3 0 1 1-6 0a3 3 0 0 1 6 0";
}

static class Search
{
    /// Without names that only have the typed letters somewhere, in that order: "scenes" is in "Show recent files" that way.
    [ThreadStatic] public static bool Strict;

    /// 0 means no match; higher is better.
    public static int Score(string text, string q)
    {
        if (q.Length == 0) return 0;
        string t = text.ToLowerInvariant();
        if (t == q) return 1000;
        if (t.StartsWith(q)) return 900 - Math.Min(100, t.Length);
        var words = t.Split(' ', '-', '_', '.', '(', ')').Where(w => w.Length > 0).ToArray();
        if (words.Any(w => w.StartsWith(q))) return 700 - Math.Min(100, t.Length);
        if (string.Concat(words.Select(w => w[0])).StartsWith(q) && q.Length > 1) return 600 - Math.Min(100, t.Length);
        var parts = q.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length > 1 && parts.All(p => words.Any(w => w.StartsWith(p)))) return 550 - Math.Min(100, t.Length);
        if (t.Contains(q)) return 400 - Math.Min(100, t.Length);
        if (Strict || q.Length < 4 || t[0] != q[0]) return 0;
        int i = 0;
        foreach (char c in t) if (i < q.Length && c == q[i]) i++;
        return i == q.Length ? 150 - Math.Min(100, t.Length) : 0;
    }

    /// "slk" for Slack, "vsc" for Visual Studio Code: the letters in order, from the first one on. Closer together and at the start of words is better.
    public static int Loose(string name, string q)
    {
        string t = name.ToLowerInvariant();
        if (q.Length is < 3 or > 12 || t.Length < q.Length || t[0] != q[0] || !q.All(char.IsLetterOrDigit)) return 0;
        int at = 0, starts = 1;
        for (int i = 1; i < q.Length; i++)
        {
            int next = t.IndexOf(q[i], at + 1);
            // The start of a word is a better guess than the same letter earlier on.
            for (int j = at + 1; j < t.Length; j++) if (t[j] == q[i] && !char.IsLetterOrDigit(t[j - 1])) { if (next < 0 || j < next + 6) next = j; break; }
            if (next < 0) return 0;
            if (!char.IsLetterOrDigit(t[next - 1])) starts++;
            at = next;
        }
        int gaps = at + 1 - q.Length;
        return gaps > q.Length * 2 + starts * 3 ? 0 : Math.Max(20, 200 + starts * 25 - gaps * 12 - Math.Min(40, t.Length));
    }

    /// Like Score, but every word typed may also match one of the keywords.
    public static int Words(string name, string words, string q)
    {
        int s = Score(name, q);
        var typed = q.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (typed.Length == 0 || typed.Length == 1 && q.Length < 3) return s;
        var known = (name + " " + words).ToLowerInvariant().Split([' ', '-', '&'], StringSplitOptions.RemoveEmptyEntries);
        return typed.All(t => known.Any(k => k.StartsWith(t))) ? Math.Max(s, typed.Length > 1 ? 450 : 350) : s;
    }

    /// For when nothing matched: how close a typed word is to one in the name, allowing a slip or two.
    public static int Near(string name, string q)
    {
        if (q.Length < 4) return 0;
        int allowed = q.Length > 7 ? 2 : 1, best = 0;
        foreach (var w in name.ToLowerInvariant().Split([' ', '-', '_', '.', '&'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (w.Length < 3 || w[0] != q[0] && !(w[0] == q[1] && w[1] == q[0])) continue;
            // Against the start of the word too, since people stop typing early.
            for (int n = Math.Max(3, q.Length - allowed); n <= Math.Min(w.Length, q.Length + allowed); n++)
            {
                int off = Slips(w[..n], q);
                if (off <= allowed) best = Math.Max(best, 100 - off * 20 - (w.Length - n));
            }
        }
        return best;
    }

    /// Letters missing, added, changed or swapped.
    static int Slips(string a, string b)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (int j = 0; j <= b.Length; j++) d[0, j] = j;
        for (int i = 1; i <= a.Length; i++)
            for (int j = 1; j <= b.Length; j++)
            {
                d[i, j] = Math.Min(Math.Min(d[i - 1, j], d[i, j - 1]) + 1, d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1]) d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
            }
        return d[a.Length, b.Length];
    }

    /// What a page of Windows settings is about, at a glance.
    public static string GlyphOf(string uri) => uri switch
    {
        "bluetooth" => Glyphs.Bluetooth, "network-wifi" or "network-mobilehotspot" => Glyphs.Wifi, "network-status" => Glyphs.Web, "display" or "display-advancedgraphics" => Glyphs.Screen, "nightlight" => Glyphs.Dusk, "quiethours" => Glyphs.Moon,
        "sound" or "apps-volume" => Glyphs.Speaker, "notifications" => Glyphs.Bell, "powersleep" => Glyphs.Battery, "storagesense" => Glyphs.Disk, "appsfeatures" or "defaultapps" or "optionalfeatures" => Glyphs.Tiles, "startupapps" => Glyphs.Power,
        "windowsupdate" => Glyphs.Again, "personalization" or "personalization-background" => Glyphs.Picture, "colors" or "themes" => Glyphs.Half, "lockscreen" => Glyphs.Lock, "signinoptions" => Glyphs.Key, "taskbar" => Glyphs.Bar, "fonts" => Glyphs.Letter,
        "mousetouchpad" => Glyphs.Mouse, "typing" or "regionlanguage" => Glyphs.Keys, "printers" => Glyphs.Printer, "camera" => Glyphs.Camera, "clipboard" => Glyphs.Clip, "multitasking" => Glyphs.Windows, "gaming-gamemode" => Glyphs.Pad, "dateandtime" => Glyphs.Clock,
        "yourinfo" or "easeofaccess" => Glyphs.Person, "privacy" or "windowsdefender" or "network-vpn" => Glyphs.Shield, "privacy-microphone" => Glyphs.Mic, "about" => Glyphs.Info, "recovery" => Glyphs.Back, "troubleshoot" => Glyphs.Tool, "crossdevice" => Glyphs.Swap, _ => Glyphs.Gear
    };

    public static readonly (string name, string uri, string words)[] Settings =
    [
        ("Bluetooth & devices", "bluetooth", "pair headphones controller"), ("Wi-Fi", "network-wifi", "internet wireless"), ("Network & internet", "network-status", "ethernet"),
        ("Display", "display", "monitor resolution scale refresh hdr brightness"), ("Night light", "nightlight", "blue light warm"), ("Sound", "sound", "audio output input microphone speakers"),
        ("Volume mixer", "apps-volume", "audio per app"), ("Notifications", "notifications", "do not disturb focus"), ("Focus", "quiethours", "do not disturb timer"),
        ("Power & battery", "powersleep", "sleep screen timeout"), ("Storage", "storagesense", "disk space cleanup"), ("Installed apps", "appsfeatures", "uninstall remove program"),
        ("Default apps", "defaultapps", "browser"), ("Startup apps", "startupapps", "boot login"), ("Windows Update", "windowsupdate", "check for updates"),
        ("Personalization", "personalization", "theme"), ("Background", "personalization-background", "wallpaper"), ("Colors", "colors", "dark mode accent"),
        ("Lock screen", "lockscreen", ""), ("Taskbar settings", "taskbar", ""), ("Themes", "themes", ""), ("Fonts", "fonts", ""),
        ("Mouse", "mousetouchpad", "pointer speed cursor"), ("Keyboard typing", "typing", "autocorrect"), ("Printers & scanners", "printers", "print"), ("Camera", "camera", "webcam"),
        ("Clipboard", "clipboard", "history copy paste"), ("Multitasking", "multitasking", "snap windows desktops"), ("Game Mode", "gaming-gamemode", "gaming"),
        ("Graphics settings", "display-advancedgraphics", "gpu vrr"), ("Date & time", "dateandtime", "clock time zone"), ("Language & region", "regionlanguage", "keyboard layout"),
        ("Accounts", "yourinfo", "profile user"), ("Sign-in options", "signinoptions", "pin password fingerprint hello"), ("Privacy & security", "privacy", "permissions"),
        ("Microphone privacy", "privacy-microphone", "mic"), ("Windows Security", "windowsdefender", "antivirus defender firewall"), ("VPN", "network-vpn", ""), ("Mobile hotspot", "network-mobilehotspot", ""),
        ("Accessibility", "easeofaccess", "text size magnifier"), ("About this PC", "about", "specs system name ram"), ("Recovery", "recovery", "reset restore"), ("Troubleshoot", "troubleshoot", "fix"),
        ("Optional features", "optionalfeatures", ""), ("Nearby sharing", "crossdevice", "share"), ("Settings home", "", "settings control panel")
    ];

    /// Single settings deep inside Windows, by the name people know them by. Either a page of its settings, or with a dot in it, a program.
    public static readonly (string name, string run, string words)[] Deep =
    [
        ("Mouse speed", "mousetouchpad", "pointer sensitivity"), ("Mouse acceleration", "control.exe main.cpl,,2", "pointer precision enhance"), ("Mouse pointer size", "easeofaccess-mousepointer", "cursor color big"),
        ("Touchpad", "devices-touchpad", "gestures scroll"), ("Scroll direction", "mousetouchpad", "wheel reverse"), ("Text size", "easeofaccess-display", "font bigger scale"), ("Magnifier", "easeofaccess-magnifier", "zoom"),
        ("Sticky keys", "easeofaccess-keyboard", "filter keys accessibility"), ("Live captions", "easeofaccess-closedcaptioning", "subtitles"), ("Speech and voice typing", "speech", "dictation"),
        ("Default browser", "defaultapps", "chrome edge firefox set"), ("Default PDF app", "defaultapps", "open with file types"), ("Proxy", "network-proxy", ""), ("Ethernet", "network-ethernet", "wired ip dns"),
        ("DNS settings", "network-status", "ip address"), ("Airplane mode", "network-airplanemode", ""), ("Network adapters", "control.exe ncpa.cpl", "connections ip"), ("Firewall", "control.exe firewall.cpl", "allow app block"),
        ("Screen timeout", "powersleep", "turn off sleep minutes"), ("Power plan", "control.exe powercfg.cpl", "high performance balanced"),
        ("Lid and power button", "control.exe /name Microsoft.PowerOptions /page pageGlobalSettings", "close laptop fast startup"), ("Screen saver", "control.exe desk.cpl,,1", "wait"),
        ("Advanced display", "display-advanced", "refresh rate hz monitor info"), ("Screen resolution", "display", "scale"), ("Control Panel", "control.exe", "classic old settings"), ("Sound control panel", "control.exe mmsys.cpl", "playback recording devices classic microphone level"),
        ("Sound input", "sound", "microphone volume test"), ("AutoPlay", "autoplay", "usb drive"), ("Time zone", "dateandtime", "clock"), ("Date and number format", "regionformatting", "region week"),
        ("Keyboard layout", "regionlanguage", "input language add"), ("Touch keyboard", "personalization-touchkeyboard", "on screen"), ("RGB lighting", "personalization-lighting", "dynamic keyboard led"),
        ("Start menu settings", "personalization-start", "recommended"), ("Update history", "windowsupdate-history", "installed patches"), ("Pause updates", "windowsupdate", ""),
        ("Active hours", "windowsupdate-activehours", "restart update"), ("Activation", "activation", "license product key"), ("For developers", "developers", "mode"), ("Find my device", "findmydevice", ""),
        ("Device encryption", "deviceencryption", "bitlocker"), ("Location privacy", "privacy-location", "gps"), ("Camera privacy", "privacy-webcam", "webcam permission apps"),
        ("Email and accounts", "emailandaccounts", "work school add"), ("Other users", "otherusers", "family add account"), ("Windows backup", "backup", "sync settings"), ("Game Bar", "gaming-gamebar", "xbox overlay"),
        ("Game captures", "gaming-gamedvr", "record clips"), ("Device Manager", "devmgmt.msc", "drivers hardware"), ("Disk Management", "diskmgmt.msc", "partition drive format letter"),
        ("Programs and Features", "control.exe appwiz.cpl", "uninstall classic"), ("Windows features", "optionalfeatures.exe", "turn on off hyper-v wsl"),
        ("Environment variables", "rundll32.exe sysdm.cpl,EditEnvironmentVariables", "path"), ("Performance options", "SystemPropertiesPerformance.exe", "visual effects virtual memory animations"),
        ("Restore point", "SystemPropertiesProtection.exe", "create system protection"), ("System Restore", "rstrui.exe", "undo go back"), ("Rename this PC", "about", "computer name"),
        ("Internet Options", "control.exe inetcpl.cpl", ""), ("Credential Manager", "control.exe /name Microsoft.CredentialManager", "saved passwords windows"), ("Task Manager", "taskmgr.exe", "processes cpu memory startup"),
        ("Resource Monitor", "resmon.exe", "cpu disk network memory"), ("DirectX diagnostics", "dxdiag.exe", "graphics gpu info"), ("System Information", "msinfo32.exe", "specs hardware bios"),
        ("Reliability history", "perfmon.exe /rel", "crashes problems errors")
    ];

    public static string? Calculate(string s)
    {
        s = s.Trim().TrimEnd('=').Replace('×', '*').Replace('÷', '/').Replace("−", "-");
        if (!s.Any(char.IsDigit) || !s.Any(c => "+-*/^%x(".Contains(c))) return null;
        try
        {
            s = System.Text.RegularExpressions.Regex.Replace(s, @"(\d+(?:\.\d+)?)\s*%\s*of\s+", "$1/100*", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            s = System.Text.RegularExpressions.Regex.Replace(s, @"^(\d+(?:\.\d+)?)\s*%\s*off\s+(.+)$", "($2)*(1-$1/100)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            // 50 + 20% is 60, like on any calculator.
            s = System.Text.RegularExpressions.Regex.Replace(s, @"^(.*[\d)])\s*([+-])\s*(\d+(?:\.\d+)?)\s*%$", "($1)*(1$2$3/100)");
            var p = new Parser(s.Replace(" ", "").Replace(",", "").ToLowerInvariant());
            double v = p.All();
            if (p.Operations == 0 || double.IsNaN(v) || double.IsInfinity(v)) return null;
            return Math.Round(v, 10).ToString("#,0.##########", CultureInfo.InvariantCulture);
        }
        catch (FormatException) { return null; }
    }

    sealed class Parser(string s)
    {
        int i;
        public int Operations;
        char Cur => i < s.Length ? s[i] : '\0';
        bool Eat(char c) { if (Cur != c) return false; i++; return true; }
        public double All() { double v = Sum(); if (i != s.Length) throw new FormatException(); return v; }
        double Sum()
        {
            double v = Product();
            while (true)
            {
                if (Eat('+')) { Operations++; v += Product(); }
                else if (Eat('-')) { Operations++; v -= Product(); }
                else return v;
            }
        }
        double Product()
        {
            double v = Unary();
            while (true)
            {
                if (Eat('*') || Eat('x')) { Operations++; v *= Unary(); }
                else if (Eat('/')) { Operations++; v /= Unary(); }
                else if (Cur == '(') { Operations++; v *= Unary(); }
                else return v;
            }
        }
        double Unary() => Eat('-') ? -Unary() : Eat('+') ? Unary() : Power();
        double Power()
        {
            double v = Atom();
            while (Cur == '%') { i++; Operations++; v /= 100; }
            if (Eat('^')) { Operations++; v = Math.Pow(v, Unary()); }
            return v;
        }
        double Atom()
        {
            if (Eat('(')) { double v = Sum(); if (!Eat(')') && i != s.Length) throw new FormatException(); return v; }
            int a = i;
            while (char.IsDigit(Cur) || Cur == '.') i++;
            if (!double.TryParse(s.AsSpan(a, i - a), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double n)) throw new FormatException();
            return n;
        }
    }
}
