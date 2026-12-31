using System;
using System.Collections.Generic;
using System.Linq;

namespace Winnow;

/// Something Winnow can do. Try is what to type for it, Words are other ways people think of it, and Shown is there when Try says too little.
sealed record Can(string Group, string Title, string Try, string Words, string Glyph, string Shown = "");

/// Everything it can do, for the list of commands and to suggest while you type.
static class Catalog
{
    const string Apps = "Apps and windows", Pc = "Your PC", Sounds = "Sound and screen", Time = "Time", Answers = "Answers", Writing = "Text and notes", Look = "Files and the web", Auto = "By itself";

    public static readonly Can[] All =
    [
        new(Apps, "Quit an app", "quit chrome", "close exit end kill stop program", Glyphs.Cross),
        new(Apps, "Open several at once", "open spotify and discord", "launch start two apps together", Glyphs.Layers),
        new(Apps, "Reopen what you closed", "reopen", "undo bring back restore last closed window app", Glyphs.Again),
        new(Apps, "Put a window in a corner or a third", "put chrome in the top right", "snap move resize tile split half left right layout position", Glyphs.Tiles),
        new(Apps, "Save where your windows are", "save this layout as work", "remember arrange positions window layouts", Glyphs.Tiles),
        new(Apps, "Close everything else", "close everything except spotify", "quit all windows apps only", Glyphs.Windows),
        new(Apps, "Start a scene, like one for a game", "scenes", "scene gaming mode hdr refresh rate routine", Glyphs.Pad),

        new(Sounds, "Set the volume", "volume 30", "louder quieter sound level turn up down", Glyphs.Speaker),
        new(Sounds, "Mute one app, or set its volume", "mute discord", "silence quiet app volume mixer", Glyphs.Muted),
        new(Sounds, "Switch between speakers and headset", "speakers", "output headphones audio device change", Glyphs.Output),
        new(Sounds, "Play, pause or skip", "skip this song", "music next track previous", Glyphs.Play),
        new(Sounds, "Dark or light mode", "dark mode on", "theme night appearance", Glyphs.Moon),
        new(Sounds, "Change the refresh rate", "120 hz", "monitor fps display", Glyphs.Screen),
        new(Sounds, "Turn HDR on or off", "turn off hdr", "display color monitor", Glyphs.Sun),

        new(Time, "Set a timer", "10m tea", "countdown minutes alarm", Glyphs.Clock),
        new(Time, "Set a reminder", "remind me to stretch in 20 min", "reminder reminders alert remember later", Glyphs.Bell),
        new(Time, "Set a reminder that repeats", "remind me every weekday at 9 to stretch", "repeat daily weekly recurring reminder", Glyphs.Again),
        new(Time, "Count days", "90 days from today", "date dates until between weeks business", Glyphs.Clock),
        new(Time, "See what time it is elsewhere", "3pm pst in est", "time zone timezone world clock city convert", Glyphs.Web),

        new(Answers, "See the weather", "weather", "forecast rain temperature umbrella sunset snow", Glyphs.Sun),
        new(Answers, "Work something out", "15% of 240", "math calculator calculate sum percentage percent", Glyphs.Calc),
        new(Answers, "Split a bill", "split 84.50 three ways with 20% tip", "tip restaurant share check divide", Glyphs.Calc),
        new(Answers, "Work out a loan", "mortgage 400k at 6.5% for 30 years", "mortgage monthly payment interest borrow car house", Glyphs.Calc),
        new(Answers, "Work out pay and hours", "82k a year hourly", "salary raise wage hours worked paycheck timesheet", Glyphs.Calc),
        new(Answers, "Convert units", "180 lb in kg", "conversion conversions weight length temperature distance pounds kilos miles", Glyphs.Swap),
        new(Answers, "Convert money", "150 euros in dollars", "currency exchange rate foreign usd eur", Glyphs.Swap),
        new(Answers, "Translate", "translate see you tomorrow", "translation language spanish french german", Glyphs.Swap),

        new(Writing, "Jot something down", "note call the supplier back", "notes remember write save idea", Glyphs.File),
        new(Writing, "Look through what you copied", "clipboard", "clipboard history paste copied pictures", Glyphs.Clip),
        new(Writing, "Add a snippet, letters that turn into text", "when i type ;addr write 12 Main Street", "snippet snippets text shortcuts expander shortcut abbreviation template signature", Glyphs.Caret),
        new(Writing, "Put in an emoji or a symbol", "emoji fire", "smiley special character arrow degree sign", Glyphs.Smile),

        new(Look, "Take a screenshot", "screenshot", "capture snip picture print screen", Glyphs.Camera),
        new(Look, "Select text from the screen", "select text", "ocr read copy picture image capture scan", Glyphs.Scan),
        new(Look, "Record the screen", "record", "video capture recording clip", Glyphs.Film),
        new(Look, "Pick a color", "pick a color", "hex eyedropper colour code", Glyphs.Bulb),
        new(Look, "Find a file by when you had it", "files i downloaded today", "downloads yesterday recent pdf document date", Glyphs.File),
        new(Look, "Ask Claude something", "claude plan my week", "ai chat assistant question chatgpt", Glyphs.Chat),
        new(Look, "Search one site", "yt lofi beats", "youtube maps amazon reddit website", Glyphs.Search),

        new(Pc, "Shut down later", "shut down in 30m", "power off turn off restart sleep schedule", Glyphs.Power),
        new(Pc, "See how busy and how warm it is", "system", "cpu gpu memory ram temperature fan performance", Glyphs.Chip),
        new(Pc, "Ask what's using it up", "what's using my memory", "ram storage space left slow battery disk", Glyphs.Pulse),
        new(Pc, "Free up some space", "clean up", "disk storage recycle bin temp junk delete empty", Glyphs.Trash),
        new(Pc, "Unplug a drive safely", "eject", "usb stick remove disk", Glyphs.Up),
        new(Pc, "Go to one Windows setting", "mouse acceleration", "control panel default browser device manager environment variables screen timeout", Glyphs.Gear),

        new(Auto, "Do two things at once", "dark mode and volume 20", "both together several and", Glyphs.Layers),
        new(Auto, "Do it only for a while", "volume 20 for an hour", "temporary until then back", Glyphs.Clock),
        new(Auto, "Do it later", "pause music in 30 min", "schedule delay at time", Glyphs.Clock),
        new(Auto, "Do it when something happens", "volume 20 while steam is open", "automation automatic rule rules whenever trigger", Glyphs.Spark),
        new(Auto, "Take back what you just did", "undo", "revert mistake go back", Glyphs.Again)
    ];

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
