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
    const string Emojis = "Emoji and symbols", NotesPage = "Notes", EditNote = "Edit note", CleanUp = "Clean up";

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

    Item NewNote(string text) => new() { Key = "note:new", Title = $"Save note “{Clips.Line(text)}”", Glyph = Glyphs.Plus, Verb = "Save", Run = () => { if (!Notes.Add(text)) { Say("Couldn't save it"); return false; } if (view == NotesPage) { box.Text = ""; Render(true); Say("Saved"); return false; } return true; } };

    IEnumerable<Item> NoteRows()
    {
        string q = Filter;
        var all = Notes.All();
        bool asks = q.EndsWith('?') && all.Count > 0 && Brain.Ready(cfg.Model);
        if (asks) yield return new() { Key = "note:ask", Title = $"Ask your notes “{Short(box.Text.Trim())}”", Glyph = Glyphs.Spark, Right = OnThisPc, Verb = "Ask", Run = () => { AskNotes(box.Text.Trim(), all); return false; } };
        if (q != "") yield return NewNote(box.Text.Trim());
        bool done = false;
        foreach (var n in asks ? Notes.About(q, all) : all.Where(n => q == "" || n.Text.Contains(q, StringComparison.OrdinalIgnoreCase)))
        {
            yield return new()
            {
                Key = "note:" + n.At.Ticks + n.Text, Title = n.Text, Glyph = n.Done ? Glyphs.Check : Glyphs.File, Heading = n.Done && !done ? "Done" : null, Right = n.At == default ? "" : Clips.Ago(n.At), Verb = "Copy",
                Run = () => { if (Copy(n.Text)) Say("Copied"); return false; },
                More =
                [
                    (n.Done ? "Not done" : "Check off", () => { Notes.Change(n, n with { Done = !n.Done }); Render(false); }),
                    ("Edit", () => { noted = n; Go(EditNote); box.Text = n.Text; box.SelectAll(); }),
                    ("Delete", () => { Notes.Change(n, null); Render(false); Say("Deleted"); }),
                    ("Open the file", () => { if (Shell.Open(Notes.FilePath)) Dismiss(false); })
                ]
            };
            done |= n.Done;
        }
    }

    IEnumerable<Item> NoteDraft()
    {
        string t = box.Text.Trim();
        yield return new() { Key = "note:save", Title = t == "" ? "Type what it should say" : $"Save “{Clips.Line(t)}”", Glyph = Glyphs.Check, Verb = t == "" ? "" : "Save", Run = t == "" ? null : () => { if (noted is { } n) Notes.Change(n, n with { Text = t }); Go(NotesPage); return false; } };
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
        .Select(x => (x.s - 60, new Item { Key = "bm:" + x.b.Url, Learn = "bm:" + x.b.Url, Title = x.b.Name, By = x.b.Name == x.b.Host ? "" : x.b.Host, Right = "Bookmark", Glyph = Glyphs.Marker, Run = () => Shell.Open(x.b.Url), More = [("Copy the link", () => { if (Copy(x.b.Url)) Say("Copied"); })] }));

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
            Verb = inBin is { items: > 0 } ? "Empty" : "", Confirm = "Press Enter again to delete it for good",
            Run = inBin is not { items: > 0 } was ? null : () => { InBackground(Cleaning.EmptyBin, ok => { Say(ok ? "Freed " + Cleaning.Size(was.bytes) : "Windows couldn't empty it"); Weigh(); }); return false; }
        };
        yield return new()
        {
            Key = "clean:temp", Title = "Temporary files", Glyph = Glyphs.File, By = "Left by apps, untouched for a week", Right = inTemp is { } t ? Cleaning.Size(t.bytes) : "Checking",
            Verb = inTemp is { items: > 0 } ? "Delete" : "", Confirm = "Press Enter again to delete them for good",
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
        if (W("Emoji and symbols", "emojis smiley special characters") is > 0 and var e) { if (q.StartsWith("emo")) WarmSigns(); yield return (e + 80, Page(Emojis, Glyphs.Smile, "")); }
        if (W("Notes", "write down jot memo") is > 0 and var n) yield return (n + 60, Page(NotesPage, Glyphs.File, "note, then what to remember"));
        if (W("Clean up", "recycle bin trash empty temp temporary files disk space free storage delete") is > 0 and var c) yield return (c + 100, Page(CleanUp, Glyphs.Trash, "Recycle Bin and temporary files"));
        if (q.Length > 2)
            foreach (var (name, run, words) in Search.Deep)
                if ((q.Length > 3 || name.StartsWith(q, StringComparison.OrdinalIgnoreCase)) && Search.Words(name, words, q) is > 0 and var d && !apps.Any(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                    yield return (Math.Max(1, d - (name.StartsWith(q, StringComparison.OrdinalIgnoreCase) ? 300 : 500)), run.Contains('.') ? new() { Key = "deep:" + name, Learn = "deep:" + name, Title = name, Right = "Windows settings", Glyph = Glyphs.Gear, Run = () => { var p = run.Split(' ', 2); return Shell.Open(p[0], false, p.Length > 1 ? p[1] : ""); } } : Setting(name, run));
        foreach (var b in BookmarkRows(q)) yield return b;
    }
}
