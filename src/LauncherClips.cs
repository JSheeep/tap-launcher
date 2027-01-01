using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Winnow;

/// What you copied, and letters that turn into text.
sealed partial class Launcher
{
    const string ClipSkips = "Apps to leave out", Snips = "Snippets", AddSnip = "Add a snippet", SnipWord = "Letters for it", MakeSnip = "Make it a snippet", ClipKeys = "Clipboard history shortcut";

    static string ProgramName(string exe) => exe == "" ? "" : char.ToUpper(exe[0]) + exe[1..];
    string ClipApp(Clip c) => cfg.ClipSkip.GetValueOrDefault(c.App) ?? windows.FirstOrDefault(w => Path.GetFileNameWithoutExtension(w.Path).Equals(c.App, StringComparison.OrdinalIgnoreCase))?.App ?? ProgramName(c.App);

    IEnumerable<Item> ClipRows()
    {
        var (only, q) = Kinds.Asked(Filter);
        if (Regex.Match(Filter, @"^(?:forget|clear|delete|remove)(?: (?:the )?(?:last|past))? ?(.*)$") is { Success: true } wipe)
            foreach (var (name, back) in Spans) if (name.Contains(wipe.Groups[1].Value)) yield return ForgetRow(name, back);
        bool Fits(Clip c) => (only == null || Kinds.Of(c) == only) && (q == "" || c.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || c.Text.Contains(q, StringComparison.OrdinalIgnoreCase) || c.App.Contains(q, StringComparison.OrdinalIgnoreCase) || c.IsPicture && ("picture".StartsWith(q) || "image".StartsWith(q)));
        var show = Clips.All.Where(Fits).OrderBy(c => !c.Pin).ToList(); // each part still the newest first
        bool pins = show.Any(c => c.Pin), first = true, rest = true;
        foreach (var c in show.Take(150))
        {
            var it = ClipItem(c);
            if (pins && c.Pin && first) (it.Heading, first) = ("Pinned", false);
            if (pins && !c.Pin && rest) (it.Heading, rest) = ("Recent", false);
            yield return it;
        }
    }

    Item ClipItem(Clip c)
    {
        void Keep() { c.Pin = !c.Pin; Clips.Touch(); moved = true; Render(false); }
        var more = new List<(string, Action)> { ("Copy", () => { if (CopyClip(c)) Say("Copied"); }) };
        var kind = Kinds.Of(c);
        string text = c.Text.Trim(), first = text.Split('\n')[0];
        if (kind == Kind.Link) more.Insert(0, ("Open the link", () => { if (Shell.Open(text.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? "https://" + text : text)) Dismiss(false); }));
        if (kind == Kind.Email) more.Insert(0, ("Write to them", () => { if (Shell.Open("mailto:" + text)) Dismiss(false); }));
        if (kind == Kind.Files) { more.Insert(0, ("Show in folder", () => { Shell.Reveal(first); Dismiss(false); })); more.Add(("Copy path", () => { if (Copy(text.Replace("\n", Environment.NewLine))) Say("Path copied"); })); }
        if (c.IsPicture) more.Add(("Copy the text in it", () => WordsIn(c)));
        if (kind is Kind.Text or Kind.Link or Kind.Email && !text.Contains('\n') && text.Length <= 2000) more.Add(("Edit, then paste", () => { clipped = c; Go(EditClip); box.Text = text; box.CaretIndex = text.Length; }));
        more.Add((c.Name == "" ? "Give it a name" : "Change its name", () => { clipped = c; Go(NameClip); box.Text = c.Name; box.SelectAll(); }));
        if (!c.IsPicture && !c.Files) more.Add((MakeSnip, () => { newSnip = c.Text; Go(SnipWord); }));
        more.Add(("Remove", () => { Clips.Remove(c); Render(false); }));
        if (c.App != "" && !cfg.ClipSkip.ContainsKey(c.App)) more.Add(("Never keep from " + ClipApp(c), () => { string name = ClipApp(c); SkipApp(c.App, name); Render(true); Say($"Nothing from {name} is kept anymore"); }));
        foreach (var (name, back) in Spans) more.Add(("Forget the last " + name, () => Forgets(name, back)));
        more.Add(("Clear all but the pinned", () => { Clips.Clear(); Render(true); }));
        return new()
        {
            Key = "clip:" + c.Key, ClipOf = c, Title = c.Name != "" ? c.Name : c.IsPicture ? "Picture" : kind == Kind.Files ? FilesSay(c.Text) : Clips.Line(c.Text), By = c.Name != "" && !c.IsPicture ? kind == Kind.Files ? FilesSay(c.Text) : Clips.Line(c.Text) : c.IsPicture ? $"{c.W} × {c.H}{(c.App != "" ? ", from " + ClipApp(c) : "")}" : "", Glyph = kind switch { Kind.Link => Glyphs.Link, Kind.Email => Glyphs.Chat, Kind.Files => Glyphs.File, _ => Glyphs.Clip }, Picture = c.IsPicture ? () => Thumb(c) : kind == Kind.Color ? () => Swatch(text) : null,
            Right = Clips.Ago(c.At), Verb = "Paste", Pinned = c.Pin, TogglePin = Keep, Run = () => { PasteClip(c); return false; }, More = [.. more]
        };
    }

    FrameworkElement Thumb(Clip c)
    {
        if (c.Small == null) { Clips.Ask(c, () => Refresh(open)); return Draw(Glyphs.Picture, 19, "Mut"); }
        return new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(4), Background = new ImageBrush(c.Small) { Stretch = Stretch.UniformToFill } };
    }

    /// From now on, and what's already there goes too.
    void SkipApp(string exe, string name)
    {
        cfg.ClipSkip[exe] = name;
        cfg.Save();
        Clips.All.RemoveAll(c => c.App == exe && !c.Pin);
        Clips.Touch();
    }

    IEnumerable<Item> SkipRows()
    {
        var all = cfg.ClipSkip.Select(s => (exe: s.Key, name: s.Value, path: windows.FirstOrDefault(w => Path.GetFileNameWithoutExtension(w.Path).Equals(s.Key, StringComparison.OrdinalIgnoreCase))?.Path ?? ""))
            .Concat(windows.Where(w => w.Path != "").Select(w => (exe: Path.GetFileNameWithoutExtension(w.Path).ToLowerInvariant(), name: w.App != "" ? w.App : w.Title, path: w.Path))).DistinctBy(x => x.exe).ToList();
        yield return new() { Key = "skip:pw", Title = "Password managers", By = "Always left out", Glyph = Glyphs.Lock, Verb = "" };
        foreach (var (exe, name, path) in all)
        {
            bool on = cfg.ClipSkip.ContainsKey(exe);
            yield return new()
            {
                Key = "skip:" + exe, Title = name, IconPath = path != "" ? path : null, Glyph = Glyphs.Windows, Switch = on, Verb = on ? "Keep again" : "Leave out", Heading = exe == all[0].exe ? "Turn on the ones to leave out" : null,
                Run = () => { if (on) { cfg.ClipSkip.Remove(exe); cfg.Save(); } else SkipApp(exe, name); Render(false); return false; }
            };
        }
        yield return new() { Key = "skip:how", Title = "Open an app to see it here", Glyph = Glyphs.Info, Verb = "", Gap = true };
    }

    bool CopyClip(Clip c)
    {
        if (c.Files) return FilesAgain(c) is { } d && CopyData(d);
        if (!c.IsPicture) return Copy(c.Text);
        if (Clips.Full(c) is not { } png) { Say("That picture is gone"); return false; }
        return CopyData(PictureData(png));
    }

    static DataObject PictureData(byte[] png)
    {
        var d = new DataObject();
        d.SetImage(BitmapFrame.Create(new MemoryStream(png), BitmapCreateOptions.None, BitmapCacheOption.OnLoad));
        d.SetData("PNG", new MemoryStream(png)); // keeps what's see-through, for apps that know it
        return d;
    }

    /// The ones that are still there.
    DataObject? FilesAgain(Clip c)
    {
        var list = new System.Collections.Specialized.StringCollection();
        foreach (var f in c.Text.Split('\n')) if (f.StartsWith(@"\\") || File.Exists(f) || Directory.Exists(f)) list.Add(f);
        if (list.Count == 0) { Say("Those files aren't there anymore"); return null; }
        var d = new DataObject();
        d.SetFileDropList(list);
        return d;
    }

    static string FilesSay(string paths) { var all = paths.Split('\n'); string one = Path.GetFileName(all[0].TrimEnd('\\')); return (one == "" ? all[0] : one) + (all.Length > 1 ? $" and {all.Length - 1} more" : ""); }

    static FrameworkElement Swatch(string code)
    {
        var b = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), Background = new SolidColorBrush(Kinds.Color(code) ?? Colors.Gray) };
        b.SetResourceReference(Border.BorderBrushProperty, "Edge");
        return b;
    }

    // ---------- a name, other words, or gone ----------
    const string NameClip = "Name for what you copied", EditClip = "Edit what you copied";
    Clip? clipped;
    static readonly (string name, TimeSpan back)[] Spans = [("15 minutes", TimeSpan.FromMinutes(15)), ("hour", TimeSpan.FromHours(1)), ("day", TimeSpan.FromDays(1))];

    void Forgets(string name, TimeSpan back) { int n = Clips.Forget(DateTime.Now - back); Render(true); Say(n == 0 ? $"Nothing was copied in the last {name}" : $"Forgot {n}. Pinned ones stay"); }
    Item ForgetRow(string name, TimeSpan back) => new() { Key = "clip:forget" + name, Title = "Forget the last " + name, Glyph = Glyphs.Trash, Verb = "Forget", Run = () => { box.Text = ""; Forgets(name, back); return false; } };

    IEnumerable<Item> ClipDraft()
    {
        if (clipped is not { } c) yield break;
        string t = box.Text.Trim();
        if (view == EditClip) yield return new() { Key = "save", Title = t == "" ? "Type what it should say" : "Paste it like this", Glyph = Glyphs.Clip, Verb = t == "" ? "" : "Paste", Run = t == "" ? null : () => { Paste(t); return false; } };
        else yield return new() { Key = "save", Title = t == "" ? c.Name == "" ? "Type a name to find it by" : $"Remove “{c.Name}”" : $"Save as “{Short(t)}”", Glyph = Glyphs.Check, Verb = t == "" && c.Name == "" ? "" : t == "" ? "Remove" : "Save", Run = t == "" && c.Name == "" ? null : () => { c.Name = t; Clips.Touch(); Go(Clipboards); Say(t == "" ? "Removed" : "Saved"); return false; } };
    }

    void WordsIn(Clip c)
    {
        if (Clips.Full(c) is not { } png) { Say("That picture is gone"); return; }
        Say("Reading it");
        ReadWords(BitmapFrame.Create(new MemoryStream(png), BitmapCreateOptions.None, BitmapCacheOption.OnLoad), lines =>
        {
            string says = lines == null ? "Windows can't read text in your language yet" : lines.Count == 0 ? "No text found in it" : Copy(string.Join(Environment.NewLine, lines)) ? $"Copied {WordCount(string.Join(" ", lines))} words" : "The clipboard is busy. Try again";
            if (open) Say(says); else CaughtTab.Show(says, null, null);
        });
    }

    void PasteClip(Clip c) { if (c.IsPicture || c.Files) { if (CopyClip(c)) PasteNow(); } else Paste(c.Text); }

    void OpenClips()
    {
        if (open && view == Clipboards) { Dismiss(true); return; }
        if (!open) Open();
        Go(Clipboards);
    }

    // ---------- letters that turn into text ----------
    string newSnip = "", oldSnip = "";

    void ListenForSnips()
    {
        Typist.Use(cfg.Snips);
        Typist.Long += t => Dispatcher.BeginInvoke(() => PasteOver(t));
    }

    /// Pastes without losing what you'd copied.
    void PasteOver(string text)
    {
        IDataObject? had = null;
        try
        {
            string was = Clipboard.ContainsText() ? Clipboard.GetText() : "";
            if (was != "") { had = new DataObject(DataFormats.UnicodeText, was); }
            else if (Clipboard.ContainsFileDropList()) { var d = new DataObject(); d.SetFileDropList(Clipboard.GetFileDropList()); had = d; }
            else if (Clipboard.ContainsImage() && Clipboard.GetImage() is { } i) { var d = new DataObject(); d.SetImage(i); had = d; }
            int at = text.IndexOf("{clipboard}", StringComparison.OrdinalIgnoreCase);
            if (at >= 0) text = text.Replace("{clipboard}", was, StringComparison.OrdinalIgnoreCase);
        }
        catch (COMException) { }
        int cursor = text.IndexOf("{cursor}", StringComparison.OrdinalIgnoreCase);
        if (cursor >= 0) text = text.Remove(cursor, 8);
        int left = cursor < 0 ? 0 : text[cursor..].Replace("\r\n", "\n").Length;
        ownClip = Environment.TickCount64 + 2500;
        var ours = new DataObject(DataFormats.UnicodeText, text.Replace("\r\n", "\n").Replace("\n", "\r\n"));
        ours.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(new byte[4])); // Windows' own history doesn't need it either
        if (!CopyData(ours)) return;
        var to = Native.GetForegroundWindow();
        InBackground(() =>
        {
            static bool Held() => new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C }.Any(k => (Native.GetAsyncKeyState(k) & 0x8000) != 0);
            for (int i = 0; Held() && i < 40; i++) Thread.Sleep(15);
            Thread.Sleep(30);
            if (Native.GetForegroundWindow() == to)
            {
                Native.Send(Native.Key(0x11, false), Native.Key(0x56, false), Native.Key(0x56, true), Native.Key(0x11, true));
                if (left > 0) { Thread.Sleep(120); for (int i = 0; i < left; i++) Native.Send(Native.Key(0x25, false, true), Native.Key(0x25, true, true)); }
            }
            Thread.Sleep(700); // slow apps read it late
            return true;
        }, _ => { ownClip = Environment.TickCount64 + 1500; if (had != null) CopyData(had); });
    }

    bool CopyData(IDataObject d)
    {
        for (int i = 0; ; i++)
            try { Clipboard.SetDataObject(d, true); return true; }
            catch (COMException) when (i < 5) { Thread.Sleep(30); }
            catch (Exception ex) { Log.Write("copy", ex); if (open) Say("The clipboard is busy. Try again"); return false; }
    }

    /// What's wrong with these letters, or nothing.
    string SnipTrouble(string word)
    {
        if (word.Any(char.IsWhiteSpace)) return "Just one word, without spaces";
        if (word.Length < 2) return "Two letters or more";
        if (word.Length > 30) return "That's too long";
        // The shorter one would always be first.
        if (cfg.Snips.FirstOrDefault(s => !s.Word.Equals(word, StringComparison.OrdinalIgnoreCase) && s.Word != oldSnip && (Typist.AtOnce(s.Word) && word.StartsWith(s.Word, StringComparison.OrdinalIgnoreCase) || Typist.AtOnce(word) && s.Word.StartsWith(word, StringComparison.OrdinalIgnoreCase))) is { } near) return $"Too close to “{near.Word}”";
        return "";
    }

    void KeepSnip(string word, string text)
    {
        cfg.Snips.RemoveAll(s => s.Word.Equals(word, StringComparison.OrdinalIgnoreCase) || oldSnip != "" && s.Word == oldSnip);
        cfg.Snips.Add(new() { Word = word, Text = text.Replace("\r\n", "\n") });
        cfg.Save();
        Typist.Use(cfg.Snips);
        oldSnip = newSnip = "";
    }

    /// "when i type ;addr write 214 Harbor Street"
    Item? SnipSaid(string text)
    {
        if (Sayings.Forgets(text) is { } gone && cfg.Snips.FirstOrDefault(s => s.Word.Equals(gone, StringComparison.OrdinalIgnoreCase)) is { } old)
            return new() { Key = "snip:gone", Title = $"Delete the snippet {old.Word}", By = Clips.Line(old.Text), Glyph = Glyphs.Caret, Verb = "Delete", Back = () => old.Text.Contains('\n') ? null : $"when i type {old.Word} write {old.Text}", Run = () => { cfg.Snips.Remove(old); cfg.Save(); Typist.Use(cfg.Snips); return true; } };
        if (Sayings.Snip(text) is not var (word, becomes)) return null;
        string wrong = SnipTrouble(word);
        if (wrong != "") return new() { Key = "snip:new", Title = $"{word} can't be a snippet", By = wrong, Glyph = Glyphs.Caret, Verb = "" };
        bool has = cfg.Snips.Any(s => s.Word.Equals(word, StringComparison.OrdinalIgnoreCase));
        return new()
        {
            Key = "snip:new", Title = $"{(has ? "Change" : "Turn")} {word} {(has ? "to" : "into")} “{Short(becomes)}”", Right = Typist.AtOnce(word) ? "In any app" : "After a space", Glyph = Glyphs.Caret, Verb = "Save", Back = has ? null : () => "delete snippet " + word,
            Run = () => { oldSnip = ""; KeepSnip(word, becomes); return true; }
        };
    }

    IEnumerable<Item> SnipRows()
    {
        bool any = cfg.Snips.Count > 0;
        foreach (var s in cfg.Snips.OrderBy(s => s.Word))
            yield return new()
            {
                Key = "snip:" + s.Word, Title = s.Word, By = Clips.Line(s.Text), Glyph = Glyphs.Caret, Right = Typist.AtOnce(s.Word) ? "" : "After a space", Verb = "Edit", Run = () => { oldSnip = s.Word; newSnip = s.Text; Go(AddSnip); box.Text = s.Text.Contains('\n') ? "" : s.Text; box.CaretIndex = box.Text.Length; return false; },
                More = [("Rename", () => { oldSnip = s.Word; newSnip = s.Text; Go(SnipWord); box.Text = s.Word; box.CaretIndex = s.Word.Length; }), ("Copy", () => { if (Copy(s.Text)) Say("Copied"); }), ("Delete", () => { cfg.Snips.Remove(s); cfg.Save(); Typist.Use(cfg.Snips); Render(false); Say("Deleted " + s.Word); })]
            };
        yield return new() { Key = AddSnip, Title = AddSnip, Glyph = Glyphs.Plus, Gap = any, Verb = "Add", Run = () => { oldSnip = newSnip = ""; Go(AddSnip); return false; } };
        if (!any) yield return new() { Key = "snip:eg", Title = "when i type ;addr write 214 Harbor Street", Glyph = Glyphs.Bulb, Heading = "Or say it", Verb = "Try it", Run = () => { Go(Home); box.Text = "when i type ;addr write "; box.CaretIndex = box.Text.Length; return false; } };
        yield return new() { Key = "snip:how", Title = "{date}, {time}, {clipboard} and {cursor} are filled in", Glyph = Glyphs.Info, Verb = "", Gap = any };
    }

    IEnumerable<Item> SnipDraft()
    {
        string t = box.Text.Trim();
        if (view == AddSnip)
        {
            bool lines = newSnip.Contains('\n');
            if (t != "" || !lines)
                yield return new() { Key = "next", Title = t == "" ? "Type or paste the text it turns into" : $"Use “{Short(t)}”", Glyph = Glyphs.Caret, Verb = t == "" ? "" : oldSnip != "" ? "Save" : "Next", Run = t == "" ? null : () => { if (oldSnip != "") { string w = oldSnip; KeepSnip(w, t); Go(Snips); Say("Saved"); } else { newSnip = t; Go(SnipWord); } return false; } };
            if (t != "") yield break;
            string had = "";
            try { if (Clipboard.ContainsText()) had = Clipboard.GetText().Trim(); } catch (COMException) { }
            if (had != "" && had.Length <= 20_000) yield return new() { Key = "next:clip", Title = "Use what you copied", By = Clips.Line(had), Glyph = Glyphs.Clip, Verb = "Use", Run = () => { if (oldSnip != "") { string w = oldSnip; KeepSnip(w, had); Go(Snips); Say("Saved"); } else { newSnip = had; Go(SnipWord); } return false; } };
            yield break;
        }
        string wrong = t == "" ? "" : SnipTrouble(t);
        yield return new()
        {
            Key = "save", Title = t == "" ? "Type a few letters for it, like ;addr" : wrong != "" ? wrong : $"Save as “{t}”", By = t != "" && wrong == "" ? Clips.Line(newSnip) : "", Right = t == "" || wrong != "" ? "" : Typist.AtOnce(t) ? "Turns right away" : "Turns after a space", Glyph = Glyphs.Check, Verb = t == "" || wrong != "" ? "" : "Save",
            Run = t == "" || wrong != "" ? null : () => { KeepSnip(t, newSnip); Go(Snips); Say($"Saved. Type {t} in any app"); return false; }
        };
    }
}
