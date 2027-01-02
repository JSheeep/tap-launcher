using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace Winnow;

/// Small things for every day: emoji, notes, bookmarks and cleaning up.
sealed partial class Launcher
{
    const string Emojis = "Emoji", NotesPage = "Notes", EditNote = "Edit note", GoneNotes = "Deleted notes", CleanUp = "Clean up";

    // ---------- emoji ----------
    Item SignItem(Sign s) => new()
    {
        Key = "sign:" + s.Text, Title = First(s.Name), Picture = () => SignFace(s), Verb = "Paste",
        Run = () => { Used(s); Paste(s.Text); return false; },
        More = [("Copy", () => { Used(s); if (Copy(s.Text)) Say("Copied"); })]
    };

    void Used(Sign s) { cfg.Signs[s.Text] = cfg.Signs.GetValueOrDefault(s.Text) + 1; cfg.Save(); }

    int SignSize(double wide) => (int)Math.Ceiling(wide * System.Windows.Media.VisualTreeHelper.GetDpi(this).DpiScaleX * cfg.Zoom());

    /// Starts on the first ones as soon as the page is in the results, so they're there when it opens.
    void WarmSigns()
    {
        int size = SignSize(27);
        InBackground(() => { foreach (var s in Emoji.All.Where(s => !s.Symbol).Take(Across * 14)) if (!Emoji.Drawn(s.Text, size)) Emoji.Ask(s.Text, size, () => { }); return true; }, _ => { });
    }

    FrameworkElement SignFace(Sign s, double wide = 24)
    {
        if (s.Symbol) return Plain();
        int size = SignSize(wide);
        var face = new Border { Width = wide, Height = wide };
        void Fill() => face.Child = Emoji.Picture(s.Text, size) is { } p ? new Image { Source = p } : Plain();
        // Drawing one takes a moment, so a list of them shows first and they come in as they're done.
        if (Emoji.Drawn(s.Text, size)) Fill(); else Emoji.Ask(s.Text, size, () => Dispatcher.BeginInvoke(Fill));
        return face;

        FrameworkElement Plain()
        {
            var t = Text(s.Text, 18, "Text");
            t.HorizontalAlignment = HorizontalAlignment.Center;
            t.VerticalAlignment = VerticalAlignment.Center;
            return t;
        }
    }

    IEnumerable<Item> EmojiRows()
    {
        signsLeft.Clear();
        Emoji.Never();
        if (Filter != "") return Emoji.Find(Filter, false).Take(Across * 12).Select(SignCell);
        var mine = cfg.Signs.OrderByDescending(x => x.Value).Take(Across).Select(x => Emoji.All.FirstOrDefault(s => s.Text == x.Key)).OfType<Sign>().ToList();
        foreach (var s in Emoji.All.Where(s => !s.Symbol).Concat(Emoji.All.Where(s => s.Symbol))) signsLeft.Enqueue(s);
        var rest = Next().ToList();
        var top = mine.Select(SignCell).ToList();
        for (int i = 0; i < top.Count; i++) top[i].Key += ":yours"; // it's in the rest as well
        if (top.Count > 0) { top[0].Heading = "Yours"; rest[0].Heading = "All"; }
        return top.Concat(rest);
    }

    Item SignCell(Sign s)
    {
        var i = SignItem(s);
        (i.Cell, i.Picture) = (true, () => SignFace(s, 27));
        return i;
    }

    readonly Queue<Sign> signsLeft = []; // the ones further down, drawn when you get there
    IEnumerable<Item> Next() { for (int i = 0; i < Across * 14 && signsLeft.Count > 0; i++) yield return SignCell(signsLeft.Dequeue()); }

    void MoreSigns() { if (view == Emojis && signsLeft.Count > 0) foreach (var i in Next().ToList()) AddRow(i); }

    // ---------- notes ----------
    Note? noted; // the one being changed

    Item NewNote(string text) => new() { Key = "note:new", Title = $"Save note “{Clips.Line(text.Split('\n')[0])}”", Glyph = Glyphs.Plus, Verb = "Save", Run = () => { if (!Notes.Add(text)) { Say("Couldn't save it"); return false; } if (view == NotesPage) { box.Text = ""; Render(true); Say("Saved"); return false; } return true; } };

    IEnumerable<Item> NoteRows()
    {
        string q = Filter;
        var all = Notes.All();
        bool asks = q.EndsWith('?') && all.Count > 0 && Brain.Ready(cfg.Model);
        if (asks) yield return new() { Key = "note:ask", Title = $"Ask your notes “{Short(box.Text.Trim())}”", Glyph = Glyphs.Spark, Right = OnThisPc, Verb = "Ask", Run = () => { AskNotes(box.Text.Trim(), all); return false; } };
        if (q != "") yield return NewNote(box.Text.Trim());
        string part = "";
        bool pins = all.Any(n => n.Pin && !n.Done);
        foreach (var n in asks ? Notes.About(q, all) : all.Where(n => q == "" || n.Text.Contains(q, StringComparison.OrdinalIgnoreCase)))
        {
            string mine = asks ? "" : n.Done ? "Done" : !pins ? "" : n.Pin ? "Pinned" : "Recent";
            yield return new()
            {
                Key = "note:" + n.At.Ticks + n.Text, NoteOf = n, Title = n.Title, By = Clips.Line(n.Rest), Glyph = n.Done ? Glyphs.Check : Glyphs.File, Heading = mine != part && mine != "" ? mine : null, Right = n.At == default ? "" : Clips.Ago(n.At), Verb = "Copy",
                Pinned = n.Pin, TogglePin = () => { Notes.Change(n, n with { Pin = !n.Pin, Done = false }); moved = true; Render(false); },
                Run = () => { if (Copy(n.Text.ReplaceLineEndings())) Say("Copied"); return false; },
                More =
                [
                    ("Edit", () => { noted = n; Go(EditNote); box.Text = n.Text.ReplaceLineEndings(); box.CaretIndex = box.Text.Length; }),
                    (n.Done ? "Not done" : "Check off", () => { Notes.Change(n, n with { Done = !n.Done, Pin = false }); Render(false); }),
                    ("Delete", () => { Say(Notes.Delete(n) ? "It waits in Deleted notes" : "Couldn't delete it"); string said = notice; Render(false); Say(said); }),
                    ("Open the file", () => { if (Shell.Open(Notes.FilePath)) Dismiss(false); })
                ]
            };
            part = mine;
        }
        if (q == "" && Notes.Gone().Count is > 0 and var gone) yield return Page(GoneNotes, Glyphs.Trash, gone.ToString(), true);
    }

    IEnumerable<Item> GoneRows()
    {
        string q = Filter;
        foreach (var (n, at) in Notes.Gone().Where(g => g.n.Text.Contains(q, StringComparison.OrdinalIgnoreCase)))
            yield return new()
            {
                Key = "gonenote:" + n.At.Ticks + n.Text, NoteOf = n, Title = n.Title, By = Clips.Line(n.Rest), Glyph = Glyphs.File, Right = Math.Max(1, Notes.Waits - (int)(DateTime.Now - at).TotalDays) is var left && left == 1 ? "1 day left" : left + " days left", Verb = "Put back",
                Run = () => { bool ok = Notes.PutBack(n); Render(false); Say(ok ? "It's back in your notes" : "Couldn't put it back"); return false; },
                More = [("Copy", () => { if (Copy(n.Text.ReplaceLineEndings())) Say("Copied"); }), ("Delete for good", () => { Notes.ForGood(n); Render(false); Say("Deleted"); })]
            };
    }

    IEnumerable<Item> NoteDraft()
    {
        string t = box.Text.Trim();
        if (t != "") yield return new() { Key = "note:save", Title = $"Save “{Clips.Line(t.Split('\n')[0])}”", Glyph = Glyphs.Check, Verb = "Save", Run = () => { if (noted is { } n && !Notes.Change(n, n with { Text = t })) { Say("Couldn't save it"); return false; } Go(NotesPage); return false; } };
    }

    /// Shift+Enter starts a new line, where a note is being written. From the search it goes on to the notes.
    bool NewLine()
    {
        if (view == Home && Regex.Match(box.Text, @"^note(?: to self)?:?\s+(\S.*)$", RegexOptions.IgnoreCase) is { Success: true } n) { Go(NotesPage); box.Text = n.Groups[1].Value; box.CaretIndex = box.Text.Length; }
        if (view is not (NotesPage or EditNote or SaysPage or MePage) || box.Text.Trim() == "") return false;
        int at = box.SelectionStart;
        box.SelectedText = Environment.NewLine;
        box.Select(at + Environment.NewLine.Length, 0);
        return true;
    }

    bool ManyLines => view is EditNote or SaysPage or MePage || view == NotesPage && box.Text.Contains('\n');

    /// The box is as tall as what's in it, up to seven lines.
    void GrowBox()
    {
        bool many = ManyLines;
        box.AcceptsReturn = view is NotesPage or EditNote or SaysPage or MePage; // or what you paste would stop at the first line
        box.TextWrapping = many ? TextWrapping.Wrap : TextWrapping.NoWrap;
        int lines = 1;
        if (many) { box.UpdateLayout(); lines = Math.Clamp(box.LineCount, 1, 7); }
        double tall = 54 + (lines - 1) * 24;
        if (topRow.Height == tall) return;
        topRow.Height = tall;
        box.VerticalScrollBarVisibility = lines == 7 ? ScrollBarVisibility.Hidden : ScrollBarVisibility.Disabled;
        (back.VerticalAlignment, back.Margin) = lines > 1 ? (VerticalAlignment.Top, new Thickness(0, 12, 10, 0)) : (VerticalAlignment.Center, new Thickness(0, 0, 10, 0));
    }

    // ---------- bookmarks ----------
    List<Bookmark> bookmarks = [];
    long bookmarksAt = -10_000_000;

    void FindBookmarks()
    {
        if (!cfg.FindBookmarks) { bookmarks = []; Bookmarks.Forget(); return; }
        if (Environment.TickCount64 - bookmarksAt < 60_000) return;
        bookmarksAt = Environment.TickCount64;
        InBackground(Bookmarks.Read, b => { if (b == null) return; bookmarks = b; if (Query.Length > 2) Refresh(true); });
    }

    IEnumerable<(int score, Item item)> BookmarkRows(string q) => q.Length < 3 || !cfg.FindBookmarks ? [] : bookmarks
        .Select(b => (s: Math.Max(Search.Score(b.Name, q), Math.Max(Bookmarks.Site(b.Url, q), Search.Words(b.Name, b.Folder + " " + b.Host.Replace('.', ' '), q))), b)).Where(x => x.s >= 300).OrderByDescending(x => x.s).ThenBy(x => x.b.Name.Length).Take(5)
        .Select(x => (x.s - 60, new Item { Key = "bm:" + x.b.Url, Learn = "bm:" + x.b.Url, Title = x.b.Name, By = x.b.Name == x.b.Host ? "" : x.b.Host, Right = "Bookmark", Glyph = Glyphs.Marker, Verb = TabOf(tabs, x.b.Url) != null ? "Go to its tab" : "Open", Run = () => OpenPage(x.b.Url), More = [("Open in a new tab", () => { if (Shell.Open(x.b.Url)) Dismiss(false); }), ("Copy the link", () => { if (Copy(x.b.Url)) Say("Copied"); })] }));

    // ---------- cleaning up ----------
    (long bytes, long items)? inBin;
    (long bytes, int items)? inTemp;

    void Weigh()
    {
        InBackground(Cleaning.InBin, b => { inBin = b; Refresh(view == CleanUp); });
        InBackground(Cleaning.InTemp, t => { inTemp = t; Refresh(view == CleanUp); });
    }

    IEnumerable<Item> CleanRows()
    {
        yield return new()
        {
            Key = "clean:bin", Title = "Recycle Bin", Glyph = Glyphs.Trash, By = inBin is { items: > 0 } b ? $"{b.items:#,0} {(b.items == 1 ? "item" : "items")}" : "", Right = inBin is { } w ? Cleaning.Size(w.bytes) : "Checking",
            Verb = inBin is { items: > 0 } ? "Empty" : "", Confirm = "Press again to empty it. This can't be undone",
            Run = inBin is not { items: > 0 } was ? null : () => { InBackground(Cleaning.EmptyBin, ok => { Say(ok ? "Freed " + Cleaning.Size(was.bytes) : "Windows couldn't empty it"); Weigh(); }); return false; }
        };
        yield return new()
        {
            Key = "clean:temp", Title = "Temporary files", Glyph = Glyphs.File, By = "Left by apps, untouched for a week", Right = inTemp is { } t ? Cleaning.Size(t.bytes) : "Checking",
            Verb = inTemp is { items: > 0 } ? "Delete" : "", Confirm = "Press again to delete them. This can't be undone",
            Run = inTemp is not { items: > 0 } ? null : () => { Say("Cleaning up"); InBackground(Cleaning.EmptyTemp, freed => { Say(freed > 0 ? "Freed " + Cleaning.Size(freed) : "It's all still in use"); Weigh(); }); return false; }
        };
        var more = Setting("More in Windows' storage settings", "storagesense");
        more.Gap = true;
        yield return more;
    }

    /// What these add to a search, before anything else.
    IEnumerable<Item> Daily(string text)
    {
        if (text == taken) yield break;
        if (Regex.Match(text, @"^note(?: to self)?:?\s+(\S.*)$", RegexOptions.IgnoreCase | RegexOptions.Singleline) is { Success: true } n) yield return NewNote(n.Groups[1].Value);
        if (Translation.Read(text) is { } asks) foreach (var i in Translated(asks)) yield return i;
        if (Emoji.Asked(text) is { } e) foreach (var s in Emoji.Find(e.words, e.symbols).Take(6)) yield return SignItem(s);
    }

    IEnumerable<(int score, Item item)> DailyPages(string q)
    {
        int W(string name, string words) => q.Length < 3 ? 0 : Search.Words(name, words, q);
        if (W("Emoji", "symbols emojis smiley special characters") is > 0 and var e) { if (q.StartsWith("emo")) WarmSigns(); yield return (e + 80, Page(Emojis, Glyphs.Smile, "")); }
        if (W("Notes", "write down jot memo") is > 0 and var n) yield return (n + 60, Page(NotesPage, Glyphs.File, ""));
        if (W(RecordsPage, "videos clips screen recorded gallery") is > 0 and var rc) yield return (rc + 90, Page(RecordsPage, Glyphs.Film, ""));
        if (W("Screenshots", "pictures screen find words text in them gallery") is > 0 and var sh) yield return (sh + 90, Page(ShotsPage, Glyphs.Picture, ""));
        if (W("Deleted notes", "restore trash back") is > 0 and var g && Notes.Gone().Count > 0) yield return (g, Page(GoneNotes, Glyphs.Trash, ""));
        // Without it, a page of the AI is still found by its own name, and says what it needs.
        if (!Uses("ai"))
            foreach (var (name, glyph) in new[] { (AiPage, Glyphs.Spark), (HowPage, Glyphs.Gear), (ChatsPage, Glyphs.Chat), (MePage, Glyphs.Person) })
                if (q.Length > 4 && name.StartsWith(q, StringComparison.OrdinalIgnoreCase)) yield return (Search.Score(name, q) + 300, new() { Key = "needs:" + name, Title = name, By = "Needs the AI on this PC", Glyph = glyph, Kind = "Command", Verb = "Set it up", Run = () => { Go(BrainPage); up[BrainPage] = Home; return false; } });
        if (Uses("ai") && Search.Score(MePage, q) >= 900) yield return (Search.Score(MePage, q) + 260, new() { Key = MePage, Title = MePage, Glyph = Glyphs.Person, Kind = "Command", Verb = "Write it", Run = () => { Go(MePage); box.Text = cfg.AiAbout.ReplaceLineEndings(); box.CaretIndex = box.Text.Length; return false; } });
        if (Uses("ai") && W(HowPage, "length format personalize about me instructions prompt system style") is > 0 and var ha) yield return (ha + 60, Page(HowPage, Glyphs.Gear, ""));
        if (Uses("ai") && W(ChatsPage, "history kept past ai conversations earlier") is > 0 and var hc) yield return (hc + 55, Page(ChatsPage, Glyphs.Chat, ""));
        if (Uses("ai") && W(AiPage, "text writing jobs prompts more ai") is > 0 and var ap) yield return (ap + 70, Page(AiPage, Glyphs.Spark, ""));
        if (W("Clean up", "recycle bin trash empty temporary disk space free storage delete") is > 0 and var c) yield return (c + 100, Page(CleanUp, Glyphs.Trash, ""));
        if (q.Length > 2)
            foreach (var (name, run, words) in Search.Deep)
                if ((q.Length > 3 || name.StartsWith(q, StringComparison.OrdinalIgnoreCase)) && Search.Words(name, words, q) is > 0 and var d && !apps.Any(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                    yield return (Math.Max(1, d - (name.StartsWith(q, StringComparison.OrdinalIgnoreCase) ? 300 : 500)), run.Contains('.') ? new() { Key = "deep:" + name, Learn = "deep:" + name, Title = name, Right = "Windows settings", Glyph = Glyphs.Gear, Run = () => { var p = run.Split(' ', 2); return Shell.Open(p[0], false, p.Length > 1 ? p[1] : ""); } } : Setting(name, run));
        foreach (var b in BookmarkRows(q)) yield return b;
    }
}
