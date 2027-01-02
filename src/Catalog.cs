using System;
using System.Collections.Generic;
using System.Linq;

namespace Winnow;

/// Something Winnow can do. Try is what to type for it, and Words are other ways people think of it.
sealed record Can(string Group, string Title, string Try, string Words, string Glyph)
{
    /// How it opens. Page: a page of its own. Ask: an empty box, and what's to be typed there. Does: right away.
    public string Page { get; init; } = "";
    public string Ask { get; init; } = "";
    public string Does { get; init; } = "";
    public string[] Eg { get; init; } = [];     // things to type in that box
    public string About { get; init; } = "";    // what it does, in a sentence or two
    public string[] Also { get; init; } = [];   // other things to say
    public string Note { get; init; } = "";     // what to know before you count on it
    public string Extra { get; init; } = "";    // which extra it needs, if any
    public string Section { get; init; } = "";  // where the guide has more
    public string Anchor => string.Concat(Title.ToLowerInvariant().Where(c => char.IsLetterOrDigit(c) || c == ' ')).Replace(' ', '-'); // like GitHub makes them
}

/// Everything it can do, for the list of commands and to suggest while you type.
static class Catalog
{
    const string Daily = "Everyday", Capture = "Capture", Pc = "This PC", Ai = "AI", Files = "Apps and files", Own = "Winnow", More = "Extras";

    /// Names are one or two plain words. What people called these before is in Words, so it still finds them.
    public static readonly Can[] All = [.. Most.TakeWhile(c => c.Group is not Files), .. OfAi, .. Most.SkipWhile(c => c.Group is not Files)];

    /// Made from the list of what the AI does, so the two can't differ.
    static Can[] OfAi => [AskAi, .. AiJobs.All.Select(j => new Can(Ai, j.Title, j.Try, j.Words + " ai", j.Glyph) { Extra = "ai", Does = j.Ask == "" ? "ai:" + j.Does : "", Ask = j.Ask, Eg = j.Eg, About = j.About, Section = "ai-on-this-pc" })];

    static Can AskAi => new(Ai, "Ask AI", "ai why is the sky blue", "local private offline model chat llm question on this pc", Glyphs.Spark)
            { Extra = "ai", Page = "Ask AI", About = "Answers questions and works on your text, without sending it anywhere.", Also = ["sum up what i copied", "how ai answers", "ai commands", "ask ai"], Note = "An optional download of 2.5 to 5.7 GB. It can be wrong, so check what matters.", Section = "ai-on-this-pc" };

    static Can[] Most =>
    [
        new(Daily, "Calculate", "15% of 240", "work out math calculator sum percentage percent split bill tip share mortgage loan monthly payment salary raise wage hourly hours worked pay", Glyphs.Calc)
            { Ask = "Type a sum, or say it", Eg = ["15% of 240", "split 84.50 three ways with 20% tip", "8:30am to 5:15pm minus 30 min lunch"], About = "Any sum, as you type it, and the everyday ones in words: bills, loans, pay and hours. Start the next one with a sign to go on from the last answer.", Also = ["50 is what percent of 200", "split 84.50 three ways with 20% tip", "mortgage 400k at 6.5% for 30 years", "82k a year hourly", "15% raise on 82k", "8:30am to 5:15pm minus 30 min lunch"], Note = "Loans and pay are plain sums, without taxes, insurance or fees.", Section = "type-these" },
        new(Daily, "Convert", "180 lb in kg", "units money currency exchange rate foreign euros dollars usd eur conversion conversions weight length temperature distance pounds kilos miles", Glyphs.Swap)
            { Ask = "Like 180 lb in kg", Eg = ["180 lb in kg", "5'10 in cm", "150 euros in dollars"], About = "Weight, length, temperature, volume, speed and more, and one currency to another.", Also = ["72 f", "5'10 in cm", "how many cups in a gallon", "150 euros in dollars", "€40"], Note = "Money is at a reference rate from Frankfurter, once a day. Your bank or card will differ a little." },
        new(Daily, "Translate", "translate see you tomorrow", "translation language spanish french german", Glyphs.Swap)
            { Ask = "Type or paste something", Eg = ["see you tomorrow", "¿dónde está la salida?"], About = "Works out the language by itself and translates on your PC. Enter pastes the answer where you were typing.", Also = ["how do you say thank you in spanish", "translate good morning to french"], Note = "Each language is a download. For others there is the AI on this PC, or Google Translate, which does get your text.", Section = "translate" },
        new(Daily, "Weather", "weather", "forecast rain temperature umbrella sunset snow", Glyphs.Sun)
            { Ask = "Another place, or a day", Eg = ["tomorrow", "this week", "tokyo"], About = "The forecast for your city, or anywhere you name. It asks for your city once, or uses your location.", Also = ["do i need an umbrella tomorrow", "weather in tokyo this weekend", "weather this week", "when is sunset"], Note = "Comes from Open-Meteo, which only gets the place. Don't rely on it for storm warnings.", Section = "weather" },
        new(Daily, "Timer", "10m tea", "set countdown minutes alarm reminder reminders remind alert remember later wake clock repeat daily weekly every recurring", Glyphs.Clock)
            { Ask = "How long or when, and what for", Eg = ["10m tea", "5pm call mom", "every weekday at 9 stretch"], About = "Counts down in the bar, or waits for a time, and then tells you. Once it rings you can snooze it.", Also = ["timer 1h 30m laundry", "timer until 5pm", "remind me to call mom at 5pm", "remind me every weekday at 9 to stretch", "alarm 7am", "timers"], Note = "Your PC has to be on, with Winnow running. How long a snooze takes is in Settings.", Section = "type-these" },
        new(Daily, "Time zones", "3pm pst in est", "time zone timezone world clock city elsewhere", Glyphs.Web)
            { Ask = "A city, or like 3pm pst in est", Eg = ["tokyo", "3pm pst in est"], About = "Turns a time in one place into another, or tells you the time there now.", Also = ["3pm in tokyo", "time in london"] },
        new(Daily, "Count days", "90 days from today", "date dates until between weeks business calendar", Glyphs.Clock)
            { Ask = "A date, or like 90 days from today", Eg = ["90 days from today", "march 3", "10 business days from today"], About = "Finds a date, or how many days there are until one.", Also = ["days until march 3", "6 weeks from jan 5", "10 business days from today", "what day is july 4"], Note = "Business days skip weekends, not holidays." },
        new(Daily, "Notes", "note call the supplier back", "jot down remember write save idea memo", Glyphs.File)
            { Page = "Notes", About = "Notes, newest first. Type there to search them or to add one. Shift+Enter starts a new line, and Ctrl+P keeps one on top.", Also = ["notes", "what did i note about the supplier"], Note = "They're a plain text file on your PC. Deleted ones can be put back for 30 days.", Section = "notes" },
        new(Daily, "Clipboard history", "clipboard", "look through copied paste pictures", Glyphs.Clip)
            { Page = "Clipboard history", About = "Texts and pictures you copied. Enter pastes one where you were, and Ctrl+P keeps it at the top.", Also = ["what did i copy yesterday"], Note = "Kept until Winnow quits, unless you choose longer in Settings. Password managers are left out.", Section = "clipboard" },
        new(Daily, "Paste in order", "paste in order", "several things one after the other sequence sequential multiple next copied clipboard queue", Glyphs.Rows)
            { Does = "order", About = "Copy a name, an address and a phone number, then press its shortcut three times to paste each in turn.", Note = "Enter sets the shortcut. Things you copied within a minute of each other belong together. It starts over after a minute, or when you copy something new.", Section = "clipboard" },
        new(Daily, "Emoji", "emoji fire", "symbol symbols smiley special character arrow degree sign", Glyphs.Smile)
            { Page = "Emoji", About = "Finds an emoji or a symbol by name. Enter puts it where you were typing.", Also = ["emoji", "degree sign", "symbol arrow"] },
        new(Daily, "Snippets", "when i type ;addr write 12 Main Street", "snippet letters turn into text shortcuts expander shortcut abbreviation template signature", Glyphs.Caret)
            { Page = "Snippets", About = "Type a few letters in any app and they turn into the text you gave them.", Also = ["when i type omw say on my way", "snippets"], Note = "Doesn't work in full-screen games. Don't put passwords in them.", Section = "snippets" },

        new(Capture, "Screenshot", "screenshot", "take capture snip picture printscreen prtsc", Glyphs.Camera)
            { Does = "c:Screenshot", About = "Freezes the screen, so you can click a window or drag over a part. It's copied and saved.", Note = "Press Enter for the whole screen.", Section = "capture" },
        new(Capture, "Screenshots", "screenshots", "my pictures gallery find search words text in them", Glyphs.Picture)
            { Page = "Screenshots", About = "Your screenshots, side by side. Type part of what was on the screen to find one. Enter copies it, Ctrl+Enter copies the words in it, and you can drag it into an app. Select several with Ctrl+click to copy them together.", Note = "The words are read on your PC when it isn't busy, and only once you've opened this page.", Section = "capture" },
        new(Capture, "Record screen", "record", "video capture recording clip", Glyphs.Film)
            { Does = "c:Record screen", About = "Records a window or a part of the screen as a video, with sound.", Note = "Your microphone isn't recorded.", Section = "capture" },
        new(Capture, "Recordings", "recordings", "my videos clips gallery screen recorded", Glyphs.Film)
            { Page = "Recordings", About = "Your screen recordings, side by side. Enter copies one to paste anywhere, Ctrl+Enter plays it, and you can drag it into an app. Select several with Ctrl+click, and press Tab for your screenshots.", Section = "capture" },
        new(Capture, "Select text", "select text", "from the screen ocr read copy picture image capture scan", Glyphs.Scan)
            { Does = "c:Select text", About = "Reads the words in a picture, a video or an app that won't let you select, and copies them.", Note = "It's read on your PC, by Windows itself.", Section = "capture" },
        new(Capture, "Pick color", "pick color", "a hex eyedropper colour code", Glyphs.Half)
            { Does = "c:Pick color", About = "Copies the code of any color on your screen, like #E8744A.", Section = "capture" },

        new(Pc, "Sound", "sound", "volume louder quieter level mute unmute one app mixer speakers headset headphones output switch change audio device", Glyphs.Speaker)
            { Page = "Sound", About = "The volume of your PC and of each app, and where the sound goes. Enter switches to the speakers or headset you pick.", Also = ["volume 30", "mute", "mute discord", "spotify volume 40", "speakers", "volume 30 for an hour"], Note = "An app shows up once it has made sound. Ctrl+K gives an output a name or an icon of your own.", Section = "the-bar" },
        new(Pc, "Display", "display", "refresh rate hz brightness hdr monitor fps color screen bright dim darker", Glyphs.Screen)
            { Page = "Display", About = "Refresh rate, brightness and HDR. A new rate goes back by itself unless you choose to keep it.", Also = ["120 hz", "refresh rate", "brightness 60", "turn off hdr"], Note = "Only what your screen can do." },
        new(Pc, "Dark mode", "dark mode on", "light theme night appearance sunset sunrise", Glyphs.Moon)
            { Does = "dark", About = "Turns dark mode on or off for Windows and your apps.", Also = ["dark mode off", "dark mode at sunset", "dark mode at 8pm"], Note = "Dark mode at sunset goes by your weather city. Change it by hand, and it waits until the next day." },
        new(Pc, "System", "system", "busy warm cpu gpu memory ram temperature fan performance hot heat graphics card processor oven loud noisy using storage space left slow lag laggy freezing battery disk full", Glyphs.Chip)
            { Page = "System", About = "Your processor, graphics card, memory, fans and drives, and what takes the most of them. It keeps up while it's open.", Also = ["gpu temp", "cpu usage", "fan speed", "what's using my memory", "how much space is left"], Note = "The processor's temperature needs MSI Afterburner.", Section = "system" },
        new(Pc, "Devices", "devices", "battery batteries bluetooth headphones headset controller mouse keyboard connect pair", Glyphs.Devices)
            { Page = "Devices", About = "Your wireless things, how full they are, and a way to connect or disconnect them.", Also = ["how much battery does my mouse have"], Note = "Only what says how full it is." },
        new(Pc, "Clean up", "clean up", "free up disk storage space recycle bin temp junk delete empty", Glyphs.Trash)
            { Page = "Clean up", About = "Empties the Recycle Bin, or deletes temporary files no app touched for a week. It says how much that frees, and asks once more.", Note = "What it deletes can't be brought back." },
        new(Pc, "Eject drive", "eject", "unplug safely usb stick remove disk", Glyphs.Up)
            { Ask = "Your drives", About = "Lists your USB drives and cards. Enter gets one ready to unplug." },
        new(Pc, "Shut down later", "shut down in 30m", "power off turn off shutdown restart sleep schedule", Glyphs.Power)
            { Ask = "In how long, or at what time", Eg = ["30 min", "11pm", "restart tomorrow at 7am"], About = "Counts down in the bar, and warns you a minute before so you can cancel.", Also = ["turn off my computer at 11pm", "restart tomorrow at 7am", "sleep in 1 hour"], Note = "An app with unsaved work can still hold it up. Type cancel to stop it.", Section = "later-instead-of-now" },
        new(Pc, "Windows settings", "mouse acceleration", "control panel windows options", Glyphs.Gear)
            { Ask = "Search Windows' settings", About = "Every page of Windows' settings, and about sixty that are deep inside it, right where they are.", Also = ["screen timeout", "default browser", "environment variables", "device manager"] },

        new(Files, "Move window", "put chrome in the top right", "snap resize tile split half third corner left right layout position arrange", Glyphs.Tiles)
            { Ask = "Which window", About = "Moves a window to a part of the screen. Pick the window, then the spot, or say both.", Also = ["spotify top right", "spotify left third and discord right third", "put this on the left", "move chrome to the other monitor", "undo"], Note = "Programs that run as administrator can't be moved.", Section = "type-these" },
        new(Files, "Switch windows", "open windows", "alt tab open running", Glyphs.Windows)
            { Page = "Switch windows", About = "Everything that's open, also several windows of the same app." },
        new(Files, "Find files", "files i downloaded today", "file recent downloads yesterday pdf document date folder", Glyphs.File)
            { Ask = "A name, or like the pdf from yesterday", About = "What you opened last, and anything you look for by name, date or kind. Tab goes into a folder and Shift+Tab out again. Type newest or largest there to sort it.", Also = ["the pdf i downloaded yesterday", "screenshots from today", "files i edited last week"], Note = "It goes by names and dates, never by what's inside the files." },
        new(Files, "Search a site", "yt lofi beats", "one youtube maps amazon reddit website", Glyphs.Search)
            { Ask = "What to look for", About = "Goes straight to the results on YouTube, Maps, Amazon, Reddit, GitHub or Wikipedia.", Also = ["maps coffee near me", "wiki tide pools", "your commands"], Note = "Add other sites under Your commands.", Section = "your-own-commands" },

        new(Own, "Rules", "volume 20 while steam is open", "automations automation when something happens automatic rule whenever trigger by itself", Glyphs.Spark)
            { Page = "Rules", About = "Waits for an app to open or close, or for a device, and then does something.", Also = ["mute when my headphones disconnect", "next time i open chrome remind me to check my mail", "unmute discord when spotify closes"], Note = "Say one like these to add it.", Section = "when-something-happens" },
        new(Own, "Undo", "undo", "take back revert mistake go back", Glyphs.Again)
            { Does = "say:undo", About = "Puts back the last thing, up to an hour later. If it got you wrong, say what you meant.", Note = "Works for volume, mute, dark mode, HDR, settings, pins, timers, windows and apps you quit." },
        new(Own, "Back up", "back up", "backup settings setup restore export import save new computer another pc reinstall", Glyphs.Disk)
            { Page = "Back up", About = "Saves your settings, pins, commands, snippets, scenes and rules in one file, and loads them on another PC.", Also = ["restore settings"], Note = "It's a copy you make by hand, so later changes don't follow by themselves.", Section = "back-up-and-restore" },
        new(Own, "Add command", "add command", "a own custom new create make shortcut link script quicklink deeplink", Glyphs.Plus)
            { Page = "Add command", About = "A name of your own for a link, a file, a script or anything Winnow does.", Also = ["your commands"], Section = "your-own-commands" },

        new(More, "News", "news", "read headlines rss feeds articles stories today", Glyphs.Rows)
            { Extra = "news", Page = "News", About = "The latest headlines from sites you choose. Enter opens one in your browser.", Also = ["tech news", "news about nvidia", "news sites"], Note = "It only gets them when you ask. You can add any site or blog that has a feed.", Section = "news" },
        new(More, "Game overlay", "game overlay", "show frame rate over games fps counter monitor hud osd rivatuner afterburner stats temperature", Glyphs.Pulse)
            { Extra = "overlay", Page = "Game overlay", About = "A slim bar with the frame rate and whatever else you pick, over the game you're in. A shortcut opens the full view.", Also = ["fps cap"], Note = "Works by itself for temperatures and memory. The frame rate needs RivaTuner, a free download.", Section = "game-overlay" },
        new(More, "Scenes", "scenes", "start a scene gaming mode hdr refresh rate routine window layout layouts save where windows are", Glyphs.Layers)
            { Extra = "scenes", Page = "Scenes", About = "A scene sets HDR, refresh rate, sound, volume, dark mode, apps and where their windows are with one word. Type its name to start it, and again to put things back.", Also = ["add a scene", "save this layout as work"], Note = "An extra, so turn it on first. Apps it opened stay open when you put it back.", Section = "scenes" },

        new("Claude", "Ask Claude", "claude plan my week", "ai chat assistant question something", Glyphs.Chat)
            { Ask = "Ask Claude anything", About = "Opens Claude with your question already in it.", Also = ["claude"], Note = "Nothing is sent until you press Enter. Without the app, it opens in your browser.", Section = "commands-for-your-apps" },
        new("Spotify", "Search Spotify", "spotify daft punk", "song artist album music find", Glyphs.Note)
            { Extra = "spotify", Ask = "Song, artist or album", Eg = ["daft punk"], About = "Looks for a song, an artist or an album in Spotify. Before you type, it has play, pause and skip.", Section = "commands-for-your-apps" },
        new("Steam", "Search Steam", "steam", "games library store downloads friends find", Glyphs.Pad)
            { Extra = "steam", Ask = "A game you have, or one to find", About = "Starts a game you have or finds one in the store, and opens your library, downloads or friends.", Also = ["shut down when steam is done"], Section = "commands-for-your-apps" },
        new("RivaTuner", "Frame cap", "cap 60", "cap the frame rate of a game fps limit limiter frames rtss rivatuner gaming lock", Glyphs.Pad)
            { Extra = "rtss", Ask = "How many frames a second", About = "Holds the game you're in to that many frames a second. Outside a game, it's for all of them.", Also = ["cap off", "cap 60 for an hour", "cap 60 everywhere", "fps cap"], Note = "Turn on RivaTuner first, in Settings under Commands. It needs RivaTuner Statistics Server, which comes with MSI Afterburner.", Section = "commands-for-your-apps" },
        new("OBS", "Control OBS", "obs record", "record with obs studio recording stream scene replay clip live", Glyphs.Film)
            { Extra = "obs", Ask = "A scene, or something to do", About = "Starts and stops OBS, switches its scenes and saves a replay, without leaving your game.", Also = ["obs stop", "save replay", "obs scene gaming", "obs mute"], Note = "Turn on OBS first, in Settings under Commands. Then turn on OBS's own remote control once: Tools, WebSocket Server Settings.", Section = "commands-for-your-apps" },
        new("Todoist", "Add task", "todo call the dentist tomorrow at 9", "todoist to-do todo list new", Glyphs.Check)
            { Extra = "todoist", Ask = "Call the dentist tomorrow at 9", Eg = ["call the dentist tomorrow at 9"], About = "Adds a task to Todoist. Dates, #projects and p1 work.", Note = "It asks for your Todoist key once, and keeps it encrypted on this PC.", Section = "commands-for-your-apps" },
        new("Fantastical", "Add event", "event lunch with Ana friday at 1pm", "fantastical calendar appointment meeting new", Glyphs.Clock)
            { Extra = "fantastical", Ask = "Lunch with Ana Friday at 1pm", Eg = ["lunch with Ana friday at 1pm"], About = "Opens Fantastical and types the event for you to check.", Section = "commands-for-your-apps" },
        new("File Explorer", "Go to folder", "downloads folder", "file explorer open documents desktop pictures", Glyphs.Folder)
            { Extra = "files", Ask = "Folder or file name", About = "Opens one of your own folders, or searches your files in File Explorer.", Section = "commands-for-your-apps" },
        new("Browsers", "Search in browser", "private window", "chrome edge firefox zen brave web address page private incognito", Glyphs.Web)
            { Extra = "browsers", Ask = "Search or type an address", About = "Searches or goes to a page in the browser you use most, also in a private window. Type a browser's name to use that one.", Section = "commands-for-your-apps" },
    ];

    /// Ways to say more with any of them. Shown under the commands, since they aren't commands themselves.
    public static readonly (string what, string example, string glyph)[] Ways =
    [
        ("Two things at once", "dark mode and volume 20", Glyphs.Layers), ("For a while", "volume 20 for an hour", Glyphs.Clock), ("Later", "pause music in 30 min", Glyphs.Clock), ("Quit a lot", "close everything except spotify", Glyphs.Cross)
    ];

    public static Can Named(string title) => All.First(c => c.Title == title);

    /// docs/commands.md. The check on every build compares the two, so the page and the app always say the same.
    public static string Page()
    {
        var b = new System.Text.StringBuilder("# Commands\n\nEverything Winnow can do. In the app, type `?` for this same list. Press Ctrl+K on a command there, then About this command, to see what's written here.\n\n");
        b.Append("You don't have to say it exactly like this: Winnow understands [your own words](guide.md#type-these) too. And you can [add your own commands](guide.md#your-own-commands).\n\n<!-- Made from src/Catalog.cs. Change it there. -->\n\n**On this page:** ");
        var groups = All.GroupBy(c => c.Group).ToList();
        b.Append(string.Join(" · ", groups.Select(g => $"[{g.Key}](#{g.Key.ToLowerInvariant().Replace(' ', '-')})"))).Append('\n');
        foreach (var g in groups)
        {
            b.Append($"\n## {g.Key}\n");
            foreach (var c in g)
            {
                b.Append($"\n### {c.Title}\n\n{c.About}\n\n{string.Join(" · ", c.Also.Prepend(c.Try).Select(t => $"`{t}`"))}\n");
                if (c.Note != "" || c.Section != "") b.Append($"\n{c.Note}{(c.Section != "" ? $"{(c.Note != "" ? " " : "")}[More in the guide](guide.md#{c.Section})" : "")}\n");
            }
        }
        b.Append("\n## Put it together\n\nThese work with most of the commands above.\n\n");
        foreach (var (what, example, _) in Ways) b.Append($"- **{what}:** `{example}`\n");
        return b.ToString();
    }

    static Dictionary<string, int>? common; // in how many of them a word is
    static (Can c, HashSet<string> title, HashSet<string> all)[] about = [];
    static string Stem(string w) => w.Length > 4 && w.EndsWith("ing") ? w[..^3] : w.Length > 3 && w.EndsWith('s') && !w.EndsWith("ss") ? w[..^1] : w;
    static IEnumerable<string> Bits(string s) => System.Text.RegularExpressions.Regex.Matches(s.ToLowerInvariant().Replace("’", "'"), "[a-z][a-z']+").Select(m => m.Value.Split('\'')[0]).Where(w => w.Length > 1 && !small.Contains(w) && !idle.Contains(w)).Select(Stem);
    static readonly HashSet<string> idle = ["please", "want", "would", "like", "could", "should", "need", "some", "this", "that", "there", "with", "from", "and", "or", "but", "so", "make", "get", "let", "put", "set", "go", "be", "are", "was", "when", "where", "who", "why", "which", "one", "all", "now", "up", "out", "at", "by", "as", "if", "im", "its", "your", "them", "then", "than", "have", "has", "does", "did", "use", "using", "feels", "pc", "computer", "app", "apps", "thing", "things", "without", "really", "too", "very", "just", "turn", "time", "page", "show", "about", "again"];

    /// The ones that share the words that say the most, when nothing fits as a whole. Sure is when nearly all of it is about that.
    public static (List<Can> some, bool sure) Closest(string text, int max)
    {
        var typed = Bits(text).Distinct().ToArray();
        if (typed.Length is 0 or > 9 || text.Length < 4) return ([], false);
        if (common == null)
        {
            // Names in the examples, like an app or a city, say nothing about what it does.
            about = [.. All.Select(c => (c, Bits(c.Title).Concat(Bits(c.Try).Take(1)).ToHashSet(), Bits(c.Title + " " + c.Words).Concat(Bits(c.Try).Take(1)).Concat(c.Also.SelectMany(a => Bits(a).Take(1))).ToHashSet()))];
            common = about.SelectMany(a => a.all).GroupBy(w => w).ToDictionary(g => g.Key, g => g.Count());
        }
        var known = common;
        // A slip of the finger still counts.
        string? As(string w) => known.ContainsKey(w) ? w : w.Length < 5 ? null : known.Keys.FirstOrDefault(k => k.Length > 4 && k[0] == w[0] && Sayings.Slips(k, w) == 1);
        var words = typed.Select(As).ToArray();
        double Says(string? w) => w == null ? 2.2 : 1 + 1.0 / known[w]; // a word it doesn't know at all is probably what it's really about
        double whole = words.Sum(Says);
        bool asks = System.Text.RegularExpressions.Regex.IsMatch(text, @"^\s*(?:who|why|when|where|which|what|is|are|was|does|did|how (?:many|much|old|long|far|tall|big))\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        string first = typed[0];
        var fit = about.Select(a => (a.c, n: words.Where(w => w != null && a.all.Contains(w)).Sum(Says) / whole, lead: As(first) is { } f && a.title.Contains(f) ? 1 : 0, title: words.Count(w => w != null && a.title.Contains(w))))
            .Where(x => x.n >= (asks ? 0.75 : x.lead == 1 ? 0.35 : 0.5)).OrderByDescending(x => x.n + x.title * 0.1 + x.lead * 0.15).Take(max).ToList();
        return (fit.Select(x => x.c).ToList(), fit.Count > 0 && !text.Contains('?') && (fit[0].n >= 0.75 || fit[0].lead == 1 && fit[0].n >= 0.5));
    }

    static readonly HashSet<string> small = ["how", "to", "do", "i", "a", "an", "the", "my", "can", "what", "is", "in", "for", "you", "of", "it", "me", "on", "something", "command", "commands"];

    /// The ones these words are about, best first. Every word that matters has to fit.
    public static List<Can> Find(string text, int max)
    {
        string q = text.Trim().TrimEnd('?').ToLowerInvariant();
        var typed = q.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => !small.Contains(w)).ToArray();
        if (typed.Length == 0 || typed.Sum(w => w.Length) < 3) return [];
        int Fit(Can c)
        {
            if (c.Try.StartsWith(q) && q.Length > 3) return 3;
            string[] Of(string s) => s.ToLowerInvariant().Split([' ', ',', '’', '\''], StringSplitOptions.RemoveEmptyEntries);
            var title = Of(c.Title);
            var known = title.Concat(Of(c.Words)).ToArray();
            return typed.All(w => title.Any(k => k.StartsWith(w))) ? 2 : typed.All(w => known.Any(k => k.StartsWith(w))) ? 1 : 0;
        }
        return All.Select(c => (c, n: Fit(c))).Where(x => x.n > 0).OrderByDescending(x => x.n).Take(max).Select(x => x.c).ToList();
    }
}
