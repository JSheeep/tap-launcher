using System;
using System.Collections.Generic;
using System.Linq;

namespace Winnow;

/// Something Winnow can do. Try is what to type for it, and Words are other ways people think of it.
sealed record Can(string Group, string Title, string Try, string Words, string Glyph)
{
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
    const string Apps = "Apps and windows", Pc = "Your PC", Sounds = "Sound and screen", Time = "Time", Answers = "Answers", Writing = "Text and notes", Look = "Files and the web", Auto = "By itself";

    public static readonly Can[] All =
    [
        new(Apps, "Quit an app", "quit chrome", "close exit end kill stop program all everything except only", Glyphs.Cross)
            { About = "Closes every window of that app, the way its X would. If something isn't saved, the app still asks you.", Also = ["close slack in 30 min", "close everything except spotify", "minimize everything"], Note = "Only works on apps that have a window open. Windows asks you first for one that runs as administrator." },
        new(Apps, "Reopen what you closed", "reopen", "undo bring back restore last closed window app", Glyphs.Again)
            { About = "Shows the apps and folders you closed since Winnow started. Enter opens the one you pick.", Note = "Ctrl+Shift+T opens the last one. The list is never saved." },
        new(Apps, "Put a window in a corner or a third", "put chrome in the top right", "snap move resize tile split half left right layout position", Glyphs.Tiles)
            { About = "Moves a window to that part of the screen. Name several apps to place them all at once.", Also = ["spotify left third and discord right third", "put this on the left", "move chrome to the other monitor", "undo"], Note = "Programs that run as administrator can't be moved.", Section = "window-layouts" },
        new(Apps, "Save where your windows are", "save this layout as work", "remember arrange positions window layouts", Glyphs.Tiles)
            { About = "Remembers which apps are open and where. Type the name you gave it to put them all back, also after they were closed.", Also = ["work"], Note = "Games aren't saved in a layout.", Section = "window-layouts" },
        new(Apps, "Start a scene, like one for a game", "scenes", "scene gaming mode hdr refresh rate routine", Glyphs.Pad)
            { About = "A scene sets HDR, refresh rate, sound, volume, dark mode and apps with one word. Type its name to start it, and again to put things back.", Also = ["add a scene"], Note = "Apps it opened stay open when you put it back.", Section = "scenes" },

        new(Sounds, "Set the volume", "volume 30", "louder quieter sound level turn up down", Glyphs.Speaker)
            { About = "Sets the volume of your PC, up, down or to a number.", Also = ["turn volume down", "it's too loud", "mute", "volume 30 for an hour"] },
        new(Sounds, "Mute one app, or set its volume", "mute discord", "silence quiet app volume mixer", Glyphs.Muted)
            { About = "Changes the sound of one app and leaves the rest alone.", Also = ["spotify volume 40", "make spotify a bit quieter", "unmute discord"], Note = "The app has to be making sound, or have made some.", Section = "the-bar" },
        new(Sounds, "Switch between speakers and headset", "speakers", "output headphones audio device change", Glyphs.Output)
            { About = "Shows where your sound can go. Enter switches to the one you pick.", Also = ["sound"], Note = "Ctrl+K gives an output a name or an icon of your own." },
        new(Sounds, "Play, pause or skip", "skip this song", "music next track previous", Glyphs.Play)
            { About = "Controls whatever is playing, in an app or in the browser.", Also = ["pause music", "next song", "what song is this", "pause in 30 min"] },
        new(Sounds, "Dark or light mode", "dark mode on", "theme night appearance", Glyphs.Moon)
            { About = "Turns dark mode on or off for Windows and your apps.", Also = ["dark mode off", "dark mode on every night at 8", "dark mode at 8pm"] },
        new(Sounds, "Change the refresh rate, brightness or HDR", "120 hz", "monitor fps display hz color screen bright dim darker", Glyphs.Screen)
            { About = "Switches your screen to that rate, and goes back by itself unless you choose to keep it. Brightness and HDR change right away.", Also = ["refresh rate", "brightness 60", "turn off hdr", "hdr on"], Note = "Only what your screen can do." },

        new(Time, "Set a timer", "10m tea", "countdown minutes alarm", Glyphs.Clock)
            { About = "Counts down in the bar. When it's done it rings and slides up at the bottom of the screen, where you can add 5 more minutes.", Also = ["timer 1h 30m laundry", "20 min timer", "timer until 5pm"], Note = "Type cancel to stop one." },
        new(Time, "Set a reminder", "remind me to stretch in 20 min", "reminder reminders alert remember later alarm wake clock repeat daily weekly every recurring", Glyphs.Bell)
            { About = "Shows your words again at the time you say.", Also = ["remind me to call mom at 5pm", "remind me every weekday at 9 to stretch", "alarm 7am", "reminders"], Note = "Your PC has to be on, with Winnow running." },
        new(Time, "Count days", "90 days from today", "date dates until between weeks business", Glyphs.Clock)
            { About = "Finds a date, or how many days there are until one.", Also = ["days until march 3", "6 weeks from jan 5", "10 business days from today", "what day is july 4"], Note = "Business days skip weekends, not holidays." },
        new(Time, "See what time it is elsewhere", "3pm pst in est", "time zone timezone world clock city convert", Glyphs.Web)
            { About = "Turns a time in one place into another, or tells you the time there now.", Also = ["3pm in tokyo", "time in london"] },

        new(Answers, "See the weather", "weather", "forecast rain temperature umbrella sunset snow", Glyphs.Sun)
            { About = "The forecast for your city, or anywhere you name. It asks for your city once, or uses your location.", Also = ["do i need an umbrella tomorrow", "weather in tokyo this weekend", "weather this week", "when is sunset"], Note = "Comes from Open-Meteo, which only gets the place. Don't rely on it for storm warnings.", Section = "weather" },
        new(Answers, "Work something out", "15% of 240", "math calculator calculate sum percentage percent split bill tip share mortgage loan monthly payment salary raise wage hourly hours worked pay", Glyphs.Calc)
            { About = "Any sum, as you type it, and the everyday ones in words: bills, loans, pay and hours. Start the next one with a sign to go on from the last answer.", Also = ["50 is what percent of 200", "split 84.50 three ways with 20% tip", "mortgage 400k at 6.5% for 30 years", "82k a year hourly", "15% raise on 82k", "8:30am to 5:15pm minus 30 min lunch"], Note = "Loans and pay are plain sums, without taxes, insurance or fees.", Section = "type-these" },
        new(Answers, "Convert units or money", "180 lb in kg", "currency exchange rate foreign euros dollars usd eur conversion conversions weight length temperature distance pounds kilos miles", Glyphs.Swap)
            { About = "Weight, length, temperature, volume, speed and more, and one currency to another.", Also = ["72 f", "5'10 in cm", "how many cups in a gallon", "150 euros in dollars", "€40"], Note = "Money is at a reference rate from Frankfurter, once a day. Your bank or card will differ a little." },
        new(Answers, "Translate", "translate see you tomorrow", "translation language spanish french german", Glyphs.Swap)
            { About = "Works out the language by itself and translates on your PC. Enter pastes the answer where you were typing.", Also = ["how do you say thank you in spanish", "translate good morning to french"], Note = "Each language is a download. Others open in Google Translate, which does get your text.", Section = "translate" },

        new(Writing, "Jot something down", "note call the supplier back", "notes remember write save idea", Glyphs.File)
            { About = "Saves a short note. Type notes to see them all, newest first.", Also = ["notes", "what did i note about the supplier"], Note = "They're a plain text file on your PC, and stay when you shut down.", Section = "notes" },
        new(Writing, "Look through what you copied", "clipboard", "clipboard history paste copied pictures", Glyphs.Clip)
            { About = "Texts and pictures you copied. Enter pastes one where you were, and Ctrl+P keeps it at the top.", Also = ["what did i copy yesterday"], Note = "Kept until Winnow quits, unless you choose longer in Settings. Password managers are left out.", Section = "clipboard" },
        new(Writing, "Add a snippet, letters that turn into text", "when i type ;addr write 12 Main Street", "snippet snippets text shortcuts expander shortcut abbreviation template signature", Glyphs.Caret)
            { About = "Type a few letters in any app and they turn into the text you gave them.", Also = ["when i type omw say on my way", "snippets"], Note = "Doesn't work in full-screen games. Don't put passwords in them.", Section = "snippets" },
        new(Writing, "Put in an emoji or a symbol", "emoji fire", "smiley special character arrow degree sign", Glyphs.Smile)
            { About = "Finds one by name. Enter puts it where you were typing.", Also = ["emoji", "degree sign", "symbol arrow"] },

        new(Look, "Take a screenshot", "screenshot", "capture snip picture printscreen prtsc", Glyphs.Camera)
            { About = "Freezes the screen, so you can click a window or drag over a part. It's copied and saved.", Note = "Press Enter for the whole screen.", Section = "capture" },
        new(Look, "Select text from the screen", "select text", "ocr read copy picture image capture scan", Glyphs.Scan)
            { About = "Reads the words in a picture, a video or an app that won't let you select, and copies them.", Note = "It's read on your PC, by Windows itself.", Section = "capture" },
        new(Look, "Record the screen", "record", "video capture recording clip", Glyphs.Film)
            { About = "Records a window or a part of the screen as a video, with sound.", Note = "Your microphone isn't recorded.", Section = "capture" },
        new(Look, "Pick a color", "pick a color", "hex eyedropper colour code", Glyphs.Bulb)
            { About = "Copies the code of any color on your screen, like #E8744A.", Section = "capture" },
        new(Look, "Find a file by when you had it", "files i downloaded today", "downloads yesterday recent pdf document date", Glyphs.File)
            { About = "Looks through your own folders by date and kind.", Also = ["the pdf i downloaded yesterday", "screenshots from today", "files i edited last week"], Note = "It goes by names and dates, never by what's inside the files." },
        new(Look, "Ask Claude something", "claude plan my week", "ai chat assistant question", Glyphs.Chat)
            { About = "Opens Claude with your question already in it.", Also = ["claude"], Note = "Tab after a few letters of its name goes inside it. Nothing is sent until you press Enter.", Section = "inside-an-app" },
        new(Look, "Read the news", "news", "headlines rss feeds articles stories today", Glyphs.Rows)
            { Extra = "news", About = "The latest headlines from sites you choose. Enter opens one in your browser.", Also = ["tech news", "news about nvidia", "news sites"], Note = "It only gets them when you ask. You can add any site or blog that has a feed.", Section = "news" },
        new(Look, "Ask an AI on this PC", "ai why is the sky blue", "local private offline model chat llm question", Glyphs.Spark)
            { Extra = "ai", About = "Answers questions and works on your text, without sending it anywhere.", Also = ["sum up what i copied", "fix what i copied", "reply to what i copied", "ask ai"], Note = "An optional download of 2.5 to 5.7 GB. It can be wrong, so check what matters.", Section = "ai-on-this-pc" },
        new(Look, "Search one site", "yt lofi beats", "youtube maps amazon reddit website", Glyphs.Search)
            { About = "Goes straight to the results on YouTube, Maps, Amazon, Reddit, GitHub or Wikipedia.", Also = ["maps coffee near me", "wiki tide pools", "your commands"], Note = "Add other sites under Your commands.", Section = "your-own-commands" },

        new(Pc, "Shut down later", "shut down in 30m", "power off turn off shutdown restart sleep schedule", Glyphs.Power)
            { About = "Counts down in the bar, and warns you a minute before so you can cancel.", Also = ["turn off my computer at 11pm", "restart tomorrow at 7am", "sleep in 1 hour"], Note = "An app with unsaved work can still hold it up. Type cancel to stop it.", Section = "later-instead-of-now" },
        new(Pc, "See how busy and how warm it is", "system", "cpu gpu memory ram temperature fan performance hot heat graphics card processor oven warm loud noisy", Glyphs.Chip)
            { About = "Your processor, graphics card, memory, fans and drives. It keeps up while it's open.", Also = ["gpu temp", "cpu usage", "fan speed"], Note = "The processor's temperature needs MSI Afterburner.", Section = "system" },
        new(Pc, "Cap the frame rate of a game", "cap 60", "fps limit limiter frames rtss rivatuner gaming lock", Glyphs.Pad)
            { Extra = "rtss", About = "Holds the game you're in to that many frames a second. Outside a game, it's for all of them.", Also = ["cap off", "cap 60 for an hour", "cap 60 everywhere", "fps cap"], Note = "An extra, so turn on RivaTuner first. It needs RivaTuner Statistics Server, which comes with MSI Afterburner.", Section = "extras" },
        new(Pc, "Show the frame rate over games", "game overlay", "fps counter monitor hud osd rivatuner afterburner stats temperature", Glyphs.Pulse)
            { Extra = "overlay", About = "A slim bar with the frame rate and whatever else you pick, over the game you're in. A shortcut opens the full view.", Also = ["fps cap"], Note = "Works by itself for temperatures and memory. The frame rate needs RivaTuner, a free download.", Section = "game-overlay" },
        new(Pc, "Record with OBS", "obs record", "obs studio recording stream scene replay clip live", Glyphs.Film)
            { Extra = "obs", About = "Starts and stops OBS, switches its scenes and saves a replay, without leaving your game.", Also = ["obs stop", "save replay", "obs scene gaming", "obs mute"], Note = "An extra, so turn on OBS first. Then turn on OBS's own remote control once: Tools, WebSocket Server Settings.", Section = "extras" },
        new(Pc, "Ask what's using it up", "what's using my memory", "ram storage space left slow lag laggy freezing battery disk full", Glyphs.Pulse)
            { About = "Finds what takes the most memory, or how much space and battery is left.", Also = ["how much space is left", "how long has my pc been on"] },
        new(Pc, "Free up some space", "clean up", "disk storage recycle bin temp junk delete empty", Glyphs.Trash)
            { About = "Empties the Recycle Bin, or deletes temporary files no app touched for a week. It says how much that frees, and asks once more.", Note = "What it deletes can't be brought back." },
        new(Pc, "Unplug a drive safely", "eject", "usb stick remove disk", Glyphs.Up)
            { About = "Lists your USB drives and cards. Enter gets one ready to unplug." },
        new(Pc, "Go to one Windows setting", "mouse acceleration", "control panel default browser device manager environment variables screen timeout", Glyphs.Gear)
            { About = "Opens about sixty settings that are deep inside Windows, right where they are.", Also = ["screen timeout", "default browser", "environment variables", "device manager"] },

        new(Pc, "Take your setup to another PC", "back up settings", "backup restore export import settings save transfer new computer reinstall", Glyphs.Disk)
            { About = "Saves your settings, pins, commands, snippets, scenes and rules in one file, and loads them on another PC.", Also = ["restore settings"], Note = "It's a copy you make by hand, so later changes don't follow by themselves.", Section = "back-up-and-restore" },

        new(Auto, "Do two things at once", "dark mode and volume 20", "both together several and launch start open two apps", Glyphs.Layers)
            { About = "Join commands with and. It only runs when every part is understood.", Also = ["open spotify and discord", "open spotify and volume 40"] },
        new(Auto, "Do it only for a while", "volume 20 for an hour", "temporary until then back", Glyphs.Clock)
            { About = "Does it now, and puts it back how it was afterwards.", Also = ["volume 30 for an hour", "mute until 5pm", "mute until i close steam"] },
        new(Auto, "Do it later", "pause music in 30 min", "schedule delay at time", Glyphs.Clock)
            { About = "Add a time to a command, and it waits until then.", Also = ["dark mode at 8pm", "mute at 11pm"], Note = "Your PC has to be on, with Winnow running." },
        new(Auto, "Do it when something happens", "volume 20 while steam is open", "automation automatic rule rules whenever trigger", Glyphs.Spark)
            { About = "Waits for an app to open or close, or for a device, and then does it.", Also = ["mute when my headphones disconnect", "next time i open chrome remind me to check my mail", "unmute discord when spotify closes"], Note = "Type rules to see and delete them.", Section = "when-something-happens" },
        new(Auto, "Take back what you just did", "undo", "revert mistake go back", Glyphs.Again)
            { About = "Puts back the last thing, up to an hour later. If it got you wrong, say what you meant.", Note = "Works for volume, mute, dark mode, HDR, settings, pins, timers, windows and apps you quit." }
    ];

    /// docs/commands.md. The check on every build compares the two, so the page and the app always say the same.
    public static string Page()
    {
        var b = new System.Text.StringBuilder("# Commands\n\nEverything Winnow can do. In the app, type `?` for this same list. Press Tab on a command there to see what's written here, and to try it.\n\n");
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
