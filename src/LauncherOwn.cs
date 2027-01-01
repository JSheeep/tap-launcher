using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;

namespace Winnow;

/// Everything Winnow can do in one list, and commands of your own.
sealed partial class Launcher
{
    const string AllCommands = "Commands", AboutPage = "About this command", Links = "Your commands", AddLink = "Add command", AddWord = "Name for it", MakeCommand = "Make it a command";

    // ---------- everything it can do ----------
    Can? about;
    string cameWith = ""; // what was typed before going there

    void Explain(Can c)
    {
        cameWith = box.Text;
        about = c;
        string from = view;
        Go(AboutPage);
        up[AboutPage] = from;
    }

    IEnumerable<Item> AboutRows()
    {
        if (about is not { } c) yield break;
        yield return new() { Key = "about", Title = c.About, Glyph = c.Glyph, Wraps = true, Verb = "" };
        bool first = true;
        foreach (string t in c.Also.Prepend(c.Try))
        {
            yield return new() { Key = "can:try:" + t, Title = t, Glyph = Glyphs.Play, Heading = first ? "Try" : null, Verb = "Try it", Run = () => { Go(Home); box.Text = t; box.CaretIndex = t.Length; return false; } };
            first = false;
        }
        if (c.Note != "") yield return new() { Key = "about:note", Title = c.Note, Glyph = Glyphs.Info, Wraps = true, Gap = true, Verb = "" };
        yield return new() { Key = "about:more", Title = "Read more", Glyph = Glyphs.Web, Right = "On GitHub", Gap = c.Note == "", Run = () => Shell.Open("https://github.com/JSheeep/winnow/blob/main/docs/" + (c.Section != "" ? "guide.md#" + c.Section : "commands.md#" + c.Anchor)) };
    }

    /// The way out of a page that doesn't have it.
    Item Everywhere(string q, bool gap = false) => new() { Key = "can:all", Title = $"Search everything for “{Short(q)}”", Glyph = Glyphs.Search, Gap = gap, Verb = "Search", Run = () => { Go(Home); box.Text = q; box.CaretIndex = q.Length; return false; } };

    IEnumerable<Item> CommandRows()
    {
        string q = box.Text.Trim();
        var own = cfg.Shortcuts.Where(s => !s.Given).Where(s => q == "" || Search.Score(s.Name, q.ToLowerInvariant()) > 0).Select(ShortcutItem).ToList();
        if (own.Count > 0) own[0].Heading = "Yours";
        foreach (var i in own) yield return i;
        var add = AddRow();
        if (q == "") { if (own.Count == 0) add.Heading = "Yours"; yield return add; }
        string group = "";
        int n = own.Count;
        foreach (var c in q == "" ? Catalog.All.Where(c => Uses(c.Extra)) : Catalog.Find(q, 12).Where(c => Uses(c.Extra)))
        {
            var i = CanItem(c);
            if (q == "" && c.Group != group) i.Heading = group = c.Group;
            n++;
            yield return i;
        }
        if (q != "")
        {
            yield return Everywhere(q, n > 0);
            yield break;
        }
        for (int w = 0; w < Catalog.Ways.Length; w++)
        {
            var (what, example, glyph) = Catalog.Ways[w];
            yield return new() { Key = "tip:way" + w, Title = what, Glyph = glyph, Right = example, Heading = w == 0 ? "Put it together" : null, Verb = "Try it", Run = () => { Go(Home); box.Text = example; box.CaretIndex = example.Length; return false; } };
        }
        var extras = ExtensionsRow();
        extras.Heading = "More, when you want it";
        yield return extras;
        Item Know(string what, string glyph, string how, bool keys = false) => new() { Key = "tip:" + what, Title = what, Glyph = glyph, Right = how, Verb = "", Keys = keys };
        var first = Know("Everything open and pinned", Glyphs.Down, "Down");
        first.Heading = "Keys and mouse";
        yield return first;
        yield return Know("More for the selected row", Glyphs.Rows, "Ctrl+K");
        if (cfg.PictureKeys != 0) yield return Know("Screenshot from anywhere", Glyphs.Camera, KeyName(cfg.PictureKeys), true);
        if (cfg.SelectKeys != 0) yield return Know("Use text you've selected", Glyphs.Caret, KeyName(cfg.SelectKeys), true);
        yield return Know("Put two windows side by side", Glyphs.Screen, "Ctrl+click both in the bar");
        yield return Know("Mute one noisy app", Glyphs.Speaker, "Right-click it in the bar");
        yield return Know("Drop a file in another app", Glyphs.File, "Drag it, press Win, hold it there");
        yield return TourRow(true);
        yield return Page(ReportPage, Glyphs.Info, "");
        yield return new() { Key = "tip:guide", Title = "Read the guide", Glyph = Glyphs.Web, Right = "On GitHub", Run = () => Shell.Open("https://github.com/JSheeep/winnow/blob/main/docs/guide.md") };
    }

    // ---------- your own ----------
    string newLink = "", oldWord = "", named = "", newPick = "", newTitle = ""; // named: it already has a name, and only has to know what to do

    Item AddRow() => new() { Key = AddLink, Title = AddLink, Glyph = Glyphs.Plus, Right = "A link, a file, a script or a sentence", Verb = "Add", Run = () => { newLink = oldWord = named = ""; Go(AddLink); return false; } };

    Item MakeRow(string text) => new() { Key = "make", Title = MakeCommand, Glyph = Glyphs.Plus, Gap = true, Verb = "Next", Run = () => { NameFirst(text); return false; } };

    /// These words didn't mean anything yet. Now they will.
    void NameFirst(string text)
    {
        string from = view;
        (missed, newLink, oldWord, named) = ("", "", "", text.Trim());
        Go(AddLink);
        up[AddLink] = from;
        Announce($"What should {named} do?");
    }

    IEnumerable<Item> OwnRows()
    {
        bool any = false;
        foreach (var s in cfg.Shortcuts.Where(s => !s.Given)) { any = true; yield return ShortcutItem(s); }
        var add = AddRow();
        add.Gap = any;
        yield return add;
        bool first = true;
        foreach (var s in cfg.Shortcuts.Where(s => s.Given)) { var i = ShortcutItem(s); if (first) i.Heading = "Site searches"; first = false; yield return i; }
        static string Many(int n) => n > 0 ? n.ToString() : "";
        var others = Page(Snips, Glyphs.Caret, Many(cfg.Snips.Count));
        others.Heading = "Also yours";
        yield return others;
        if (Uses("scenes")) yield return Page(Scenes, Glyphs.Layers, Many(cfg.Scenes.Count));
        yield return Page(RulesPage, Glyphs.Spark, Many(cfg.Rules.Count));
    }

    Item ShortcutItem(Shortcut s)
    {
        string kind = Own.Kind(s.Link);
        bool asks = s.Link.Contains("%s"), search = kind == "web" && asks;
        var file = kind == "file" ? Own.File(s.Link) : null;
        var more = new List<(string, Action)>
        {
            ("Edit", () => { (newLink, oldWord, named) = ("", s.Word, ""); Go(AddLink); box.Text = kind is "say" or "ai" ? Own.About(s.Link) : s.Link; box.SelectAll(); }),
            ("Rename", () => { (newLink, newPick, newTitle, oldWord, named) = (s.Link, s.Pick, s.PickTitle, s.Word, ""); Go(AddWord); box.Text = s.Name; box.SelectAll(); })
        };
        if (file is { } f)
        {
            if (Own.Console(s.Link)) more.Add((s.Quiet ? "Show its window" : "Run without a window", () => { s.Quiet = !s.Quiet; cfg.Save(); Render(false); Say(s.Quiet ? "You'll hear when it's done or goes wrong" : "Its window shows again"); }));
            if (!Directory.Exists(f.path) && !asks) more.Add(("Run as administrator", () => { if (Own.Run(s.Link, "", false, true)) Dismiss(false); else Say("Couldn't start that. Ctrl+K, then Edit, shows what it runs"); }));
            more.Add(("Show in folder", () => { Shell.Reveal(f.path); Dismiss(false); }));
        }
        if (kind == "ai") more.Add((s.Pastes ? "Show the answer first" : "Paste with Enter", () => { s.Pastes = !s.Pastes; cfg.Save(); Render(false); Say(s.Pastes ? "Enter pastes the answer where you were" : "Enter copies the answer"); }));
        if (!s.Given) more.Add((s.Keys == 0 ? "Set a shortcut" : "Change its shortcut", () => BindOwn(s)));
        more.Add(("Delete", () => { cfg.Shortcuts.Remove(s); cfg.Save(); if (s.Keys != 0) ListenForKeys(); Render(false); Say("Deleted " + s.Name); }));
        return new()
        {
            Key = "link:" + s.Word, Learn = "link:" + s.Word, Title = s.Name, By = s.Given || !s.Word.Equals(s.Name, StringComparison.OrdinalIgnoreCase) ? s.Word : kind == "file" && file == null ? "Can't find " + Path.GetFileName(s.Link.Trim('"')) : kind == "say" && s.PickTitle != "" ? Short(s.PickTitle) : Short(Own.About(s.Link)),
            Right = binding == "own:" + s.Word ? "Press the keys" : s.Keys != 0 ? KeyName(s.Keys) : search && view != Links ? "Site search" : "", Keys = s.Keys != 0 && binding == "", Glyph = kind is "say" or "ai" ? Glyphs.Spark : kind == "web" ? Glyphs.Web : Glyphs.Code, IconPath = file is { } at && !Own.Script(at.path) ? at.path : s.Pick != "" ? apps.FirstOrDefault(a => a.Id == s.Pick)?.Path : null, LinkOf = s,
            Verb = search ? "Search" : asks ? "Next" : kind == "web" || file is { } d && Directory.Exists(d.path) ? "Open" : "Run", More = [.. more],
            Run = () => { if (GuestOf(s) is not { } g) return RunOwn(s, ""); EnterGuest(g); return false; }
        };
    }

    /// With what was typed after its name.
    Item LinkItem(Shortcut s, string t) => Own.Kind(s.Link) == "web"
        ? Deed($"Search {s.Name} for “{Short(t)}”", Glyphs.Web, () => Shell.Open(s.Link.Replace("%s", Esc(t))), verb: "Search")
        : Deed($"{s.Name} “{Short(t)}”", Own.Kind(s.Link) is "say" or "ai" ? Glyphs.Spark : Glyphs.Code, () => RunOwn(s, t), verb: "Run");

    bool RunOwn(Shortcut s, string typed)
    {
        switch (Own.Kind(s.Link))
        {
            case "web":
                return OpenPage(s.Link.Replace("%s", Esc(typed)));
            case "ai": RunPrompt(s, typed); return false;
            case "say":
                string says = s.Link[Own.Say.Length..].Replace("%s", typed).Trim();
                // While an app is open its windows are in the results instead of it, so it's looked up by itself.
                if (s.Pick != "" && typed == "" && apps.FirstOrDefault(a => a.Id == s.Pick) is { } app) { Count(app.Id); return AppItem(app).Run!(); }
                if (s.Pick != "")
                {
                    var found = Inner(says);
                    if ((found.FirstOrDefault(i => i.Key == s.Pick) ?? found.FirstOrDefault(i => i.Title == s.PickTitle)) is { } it)
                    {
                        if (it.Run != null && it.Confirm == null && it.Options.Length == 0) { Run(it); return false; }
                        Go(Home);
                        box.Text = says;
                        box.CaretIndex = says.Length;
                        if (rows.FindIndex(r => r.Item.Key == it.Key) is >= 0 and var there) Pick(there);
                        return false;
                    }
                }
                // Anything that asks first, or that isn't one clear thing, is shown instead of done.
                if (Means(says) is { Run: { } go, Confirm: null }) return go();
                Go(Home);
                box.Text = says;
                box.CaretIndex = says.Length;
                return false;
            default:
                if (Own.File(s.Link) == null) { Say("Can't find it any more. Ctrl+K, then Edit, points it somewhere else"); return false; }
                if (Own.Run(s.Link, typed, s.Quiet, false, (code, took) => Dispatcher.BeginInvoke(() =>
                {
                    if (code != 0) Notice.Ask($"{s.Name} failed", _ => $"It ended with error {code}", 20, () => { }, ("Run it in a window", () => Own.Run(s.Link, typed, false, false)), ("OK", null));
                    else if (took.TotalSeconds > 4) Notice.Ask($"{s.Name} is done", _ => $"It took {Timers.Words(TimeSpan.FromSeconds(Math.Round(took.TotalSeconds)))}", 6, () => { }, ("OK", null));
                }))) return true;
                Say("Couldn't start that. Ctrl+K, then Edit, shows what it runs");
                return false;
        }
    }

    /// What's found for this, without what you've made yourself or what only goes on from it.
    List<Item> Inner(string text)
    {
        bool was = seeking;
        seeking = true;
        try { return Results(text).Where(i => i.Run != null && !passing.Any(i.Key.StartsWith)).ToList(); } finally { seeking = was; }
    }

    static readonly string[] passing = ["w:", "tab:", "gone:", "can:", "fall:", "link:", "web", "calc", "unit", "wx", "pc", "make", "deed:", "asker:", "city:", "tip:", "timer", "note:"];

    Item? Means(string text) => Said(text).rows.FirstOrDefault(i => i.Run != null) ?? Act(text);

    /// Your own name goes before anything else it could mean.
    void OwnFirst(string text, List<Item> rows)
    {
        if (seeking) return;
        string q = text.Trim().ToLowerInvariant();
        foreach (var s in cfg.Shortcuts.Where(s => !s.Given).OrderByDescending(s => s.Word.Length))
        {
            var it = q == s.Word ? ShortcutItem(s) : s.Link.Contains("%s") && q.StartsWith(s.Word + " ") ? LinkItem(s, text.Trim()[(s.Word.Length + 1)..].Trim()) : null;
            if (it == null) continue;
            rows.RemoveAll(r => r.Key == it.Key);
            foreach (var r in rows) r.Big = false;
            rows.Insert(0, it);
            missed = "";
            return;
        }
    }

    IEnumerable<Item> LinkDraft() => view == AddLink ? DraftWhat() : DraftName();

    IEnumerable<Item> DraftWhat()
    {
        string t = box.Text.Trim();
        Item Use(string title, string link, string glyph, string right = "", string? icon = null, string pick = "") => new()
        {
            Key = "next:" + link + pick, Title = title, Right = right, Glyph = glyph, IconPath = icon, Verb = oldWord != "" || named != "" ? "Save" : "Next",
            Run = () => { (newLink, newPick, newTitle) = (link, pick, pick != "" ? title : ""); if (named != "") KeepOwn(named); else if (oldWord != "" && cfg.Shortcuts.FirstOrDefault(s => s.Word == oldWord) is { } old) KeepOwn(old.Name); else Go(AddWord); return false; }
        };
        IEnumerable<Item> Read(string t)
        {
            // What you select can only go to the AI.
            if (t.Contains("{selection}", StringComparison.OrdinalIgnoreCase))
            {
                yield return Brain.Ready(cfg.Model) ? Use("Have the AI do it", Own.Ai + t, Glyphs.Spark, "With what you select") : new() { Key = "next:ai", Title = "This needs an AI on this PC", By = "Choose one to download", Glyph = Glyphs.Spark, Verb = "Choose", Run = () => { Go(BrainPage); return false; } };
                yield break;
            }
            bool asks = t.Contains("%s");
            if (Own.File(t) is { } f && (t.IndexOfAny(['\\', '"', '%']) >= 0 || t.Contains(' ') || t.Contains('.')))
                yield return Use($"{(Directory.Exists(f.path) || !Own.Script(f.path) && f.args == "" ? "Open" : "Run")} {Short(Own.About(t))}", t, Glyphs.Code, asks ? "With what you type" : "", Own.Script(f.path) ? null : f.path);
            else if (Own.Link(t) is { } link)
                yield return Use(asks ? "Search this site" : $"Open {Short(Own.About(link))}", link, Glyphs.Web, asks ? "With what you type" : "");
        }
        bool any = false;
        if (t != "")
        {
            foreach (var i in Read(t)) { any = true; yield return i; }
            if (!any && Means(t.Replace("%s", "10")) is { } does)
            {
                any = true;
                yield return Use(t.Contains("%s") ? $"Do “{Short(t)}”" : does.Title, Own.Say + t, does.Glyph ?? Glyphs.Spark);
            }
            // Or anything that can be found: an app, a setting, a scene, a page.
            if (!any && t.Length > 1 && !t.Contains("%s"))
                foreach (var i in Inner(t).Take(6))
                {
                    any = true;
                    var use = Use(i.Title, Own.Say + t, i.Glyph ?? Glyphs.Tiles, i.Right, i.IconPath, i.Key);
                    (use.By, use.AppId) = (i.By, null);
                    yield return use;
                }
            // Or a job for the AI, in your own words.
            if (Brain.Ready(cfg.Model) && t.Count(c => c == ' ') > 1 && (!any || t.Contains("{clipboard}", StringComparison.OrdinalIgnoreCase)))
            {
                any = true;
                yield return Use("Have the AI do it", Own.Ai + t, Glyphs.Spark, t.Contains("%s") || t.Contains("%1") ? "With what you type" : "");
            }
            if (!any) yield return new() { Key = "next:not", Title = t.Length > 2 && t[1] == ':' ? "There's nothing at that place" : "Winnow doesn't know what that is yet", Glyph = Glyphs.Info, Verb = "" };
            yield break;
        }
        string had = "";
        try { if (Clipboard.ContainsText()) had = Clipboard.GetText().Trim(); } catch (System.Runtime.InteropServices.COMException) { }
        if (had.Length is > 3 and < 1000 && !had.Contains('\n'))
            foreach (var i in Read(had)) { i.By = "What you copied"; yield return i; }
        yield return new() { Key = "next:file", Title = "Choose a file, program or script", Glyph = Glyphs.File, Verb = "Choose", Run = () => Choose(false) };
        yield return new() { Key = "next:folder", Title = "Choose a folder", Glyph = Glyphs.Folder, Verb = "Choose", Run = () => Choose(true) };
        Item Like(string what, string example, string glyph) => new() { Key = "like:" + what, Title = what, Right = example, Glyph = glyph, Verb = "", Heading = glyph == Glyphs.Web ? "Or type" : null };
        yield return Like("A link", "meet.google.com/abc-defg-hij", Glyphs.Web);
        yield return Like("A search, with %s for your words", "github.com/search?q=%s", Glyphs.Search);
        yield return Like("Anything Winnow does", "volume 20 and open spotify", Glyphs.Spark);
        if (Brain.Ready(cfg.Model)) yield return Like("A job for the AI", "turn {selection} into three short points", Glyphs.Spark);
        yield return Like("A program with options", "ipconfig /flushdns", Glyphs.Code);
    }

    bool Choose(bool folder)
    {
        string got = "";
        if (folder) { var d = new Microsoft.Win32.OpenFolderDialog { Title = "What it opens" }; got = Ask(() => d.ShowDialog(this) == true ? d.FolderName : null) ?? ""; }
        else { var d = new Microsoft.Win32.OpenFileDialog { Title = "What it opens or runs", DereferenceLinks = true }; got = Ask(() => d.ShowDialog(this) == true ? d.FileName : null) ?? ""; }
        if (got == "") return false;
        box.Text = $"\"{got}\"";
        box.CaretIndex = box.Text.Length;
        return false;
    }

    IEnumerable<Item> DraftName()
    {
        string t = Regex.Replace(box.Text.Trim(), @"\s+", " "), word = t.ToLowerInvariant();
        bool taken = word != oldWord && cfg.Shortcuts.Any(s => s.Word == word);
        yield return new()
        {
            Key = "save", Title = t == "" ? "Type what you want to call it, like standup" : t.Length > 40 ? "That's a bit long" : $"{(taken ? "Replace" : "Save as")} “{t}”", Right = Short(Own.About(newLink)), Glyph = Glyphs.Check, Verb = "Save",
            Run = t == "" || t.Length > 40 ? null : () => { KeepOwn(t); return false; }
        };
    }

    void KeepOwn(string name)
    {
        string word = name.ToLowerInvariant();
        var old = cfg.Shortcuts.FirstOrDefault(s => s.Word == oldWord && oldWord != "");
        if (old is { Given: true } && word == old.Name.ToLowerInvariant()) word = old.Word; // "yt" stays "yt" when only its link changed
        int at = old != null ? cfg.Shortcuts.IndexOf(old) : -1;
        cfg.Shortcuts.RemoveAll(s => s.Word == word || s == old);
        cfg.Shortcuts.Insert(at < 0 ? cfg.Shortcuts.Count : Math.Min(at, cfg.Shortcuts.Count), new() { Word = word, Name = name, Link = newLink, Quiet = old?.Quiet ?? false, Keys = old?.Keys ?? 0, Pick = newPick, PickTitle = newTitle });
        if (old != null) Renamed(OfLink + old.Word, OfLink + word);
        Misses.Remove(name);
        cfg.Save();
        ListenForKeys();
        newLink = oldWord = named = newPick = newTitle = "";
        Go(Links);
        if (rows.FindIndex(r => r.Item.Key == "link:" + word) is >= 0 and var there) Pick(there);
        Say($"Saved. Type “{word}”{(cfg.Shortcuts.First(s => s.Word == word).Link.Contains("%s") ? " and your words" : "")} to use it");
    }
}
