using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace Winnow;

/// The AI's commands: each by itself, what it's told and how to change that, and how it answers.
sealed partial class Launcher
{
    const string AiPage = "AI commands", HowPage = "How AI answers", ToldPage = "What it was told", SaysPage = "What it's told", MePage = "About you";
    const int MeMost = 500;

    static AiJob? JobOf(Can? c) => c is { Group: "AI" } ? AiJobs.Called(c.Title) : null;
    string SaysOf(AiJob j) => cfg.AiSays.GetValueOrDefault(j.Does) is { Length: > 0 } s ? s : j.Says;

    /// What you selected, or else what you copied last.
    string TextAtHand()
    {
        if (takenWhole != "") return takenWhole;
        string had = Clips.All.OrderByDescending(c => c.At).FirstOrDefault(c => c.Text != "" && !c.Files)?.Text ?? "";
        return (had == "" ? Copied() : had).Replace("\r\n", "\n").Trim();
    }

    // ---------- doing one ----------
    void DoJob(AiJob j, string text, string words, string? shown = null)
    {
        cfg.Count("ai:" + j.Does);
        cfg.Save();
        if (j.Does == "reply" && words == "") { talk.Clear(); replyTo = text; Go(Chat); return; }
        talk.Clear();
        Begin(Job(j, text, words, shown));
    }

    Turn Job(AiJob j, string text, string words, string? shown = null)
    {
        // Code makes no sense in parts.
        int most = j.Does == "code" ? 18_000 : Readers.Most;
        bool cut = text.Length > most;
        if (cut) text = text[..most];
        string says = SaysOf(j);
        if (j.Does == "reply" && words != "") says += " The reply should say: " + words;
        // Your own words about yourself go along with a reply. Everything else on your text stays just that.
        bool chatty = j.Does is "about" or "askscreen";
        return new()
        {
            Shown = shown ?? j.Title + (j.Ask != "" && words != "" ? ": " + words : ""), Says = says, Words = words, Way = AiJobs.How(j), Asks = AiJobs.Tell(says, words, text), Pastes = j.Pastes, Cut = cut, Job = j, Text = text, Heat = j.Heat,
            Told = chatty ? Brain.Rules(cfg.AiLength, cfg.AiFormat, cfg.AiAbout) : Brain.OnText(j.Does == "reply" ? cfg.AiAbout : ""), Rich = chatty && cfg.AiFormat == 2
        };
    }

    /// One of them as a row, for the text at hand.
    Item JobItem(AiJob j, string text, string words = "") => new()
    {
        Key = "ai:" + j.Does, Title = j.Title + (words != "" ? $": {Short(words)}" : ""), By = j.NoText ? "" : Short(Regex.Replace(text, @"\s+", " ")), Glyph = j.Glyph, Right = OnThisPc, Verb = j.Does == "reply" && words == "" ? "Next" : "Do it",
        Run = () => { DoJob(j, text, words); return false; }
    };

    IEnumerable<Item> JobRows(AiJob j, string words)
    {
        string text = j.NoText ? "" : TextAtHand();
        if (j.From != "" && !(j.From == "screen" && takenWhole != "")) return ReadRows(j, words);
        if (!j.NoText && text == "") return [new() { Key = "ai:none", Title = "Select or copy some text first", Glyph = j.Glyph, Verb = "" }];
        if (j.Ask != "" && words == "") return [new() { Key = "ai:for", Title = text == "" ? j.About : Short(Regex.Replace(text, @"\s+", " ")), Glyph = text == "" ? Glyphs.Info : Glyphs.Clip, Right = text == "" ? "" : takenWhole != "" ? "What you selected" : "What you copied", Verb = "" }];
        return [JobItem(j, text, words)];
    }

    /// From the list of commands, or its own shortcut.
    bool DoAi(AiJob j)
    {
        if (!Brain.Ready(cfg.Model)) { Go(BrainPage); return false; }
        if (j.Ask != "") { EnterGuest(AskFor(Catalog.Named(j.Title))); return false; }
        if (j.From != "") { if (ReadRows(j, "").FirstOrDefault() is { } first) { if (first.Run != null) first.Run(); else Say(first.Title); } return false; }
        string text = TextAtHand();
        if (text == "") { Say("Select or copy some text first"); return false; }
        DoJob(j, text, "");
        return false;
    }

    // ---------- all of them, for the text at hand ----------
    IEnumerable<Item> AiRows()
    {
        string q = Filter, text = TextAtHand();
        bool first = true;
        foreach (var j in AiJobs.All.Where(j => q == "" || Search.Words(j.Title, j.Words, q) > 0))
        {
            var i = CanItem(Catalog.Named(j.Title));
            if (j.From != "" && first) { yield return i; continue; }
            if (first && text != "") i.Heading = (takenWhole != "" ? "For what you selected: " : "For what you copied: ") + Short(Regex.Replace(text, @"\s+", " "));
            first = false;
            yield return i;
        }
        if (q == "" || Search.Words(HowPage, "length format about me", q) > 0) { var how = Page(HowPage, Glyphs.Gear, ""); how.Gap = true; yield return how; }
    }

    // ---------- how it answers ----------
    IEnumerable<Item> HowRows()
    {
        yield return Choice("Length", Glyphs.Rows, ["Short", "Normal", "Detailed"], Math.Clamp(cfg.AiLength, 0, 2), i => cfg.AiLength = i);
        yield return Choice("Format", Glyphs.Letter, ["Plain", "With lists", "Full formatting"], Math.Clamp(cfg.AiFormat, 0, 2), i => cfg.AiFormat = i);
        yield return new() { Key = MePage, Title = "About you, and how to answer", Glyph = Glyphs.Pencil, Right = cfg.AiAbout == "" ? "Nothing yet" : Short(cfg.AiAbout.Replace("\n", " ")), Opens = true, Verb = "Write it", Run = () => { Go(MePage); box.Text = cfg.AiAbout.ReplaceLineEndings(); box.CaretIndex = box.Text.Length; return false; } };
        yield return KeepChoice();
        yield return new() { Key = "how:for", Title = "This is for questions. Jobs on your text, like Fix the writing, leave it out, so your text stays yours. Each of those can be changed with Ctrl+K.", Glyph = Glyphs.Info, Wraps = true, Verb = "", Gap = true };
        yield return new() { Key = "how:all", Title = "See everything it's told", Glyph = Glyphs.File, Opens = true, Verb = "Show", Run = () => { told = new() { Shown = "A question", Told = Brain.Rules(cfg.AiLength, cfg.AiFormat, cfg.AiAbout), Asks = "", Heat = 0.5 }; Go(ToldPage); return false; } };
    }

    IEnumerable<Item> MeDraft()
    {
        string t = box.Text.Trim();
        int over = t.Length - MeMost;
        yield return new()
        {
            Key = "me:save", Title = over > 0 ? $"{over} letters too long. A short note works better" : t == "" ? cfg.AiAbout == "" ? "Like: I'm a teacher. Give the answer first, then why" : "Remove it" : "Save", Right = t == "" || over > 0 ? "" : $"{t.Length} of {MeMost} letters", Glyph = Glyphs.Check, Verb = over > 0 || t == "" && cfg.AiAbout == "" ? "" : t == "" ? "Remove" : "Save",
            Run = over > 0 || t == "" && cfg.AiAbout == "" ? null : () => { cfg.AiAbout = t.Replace("\r\n", "\n"); cfg.Save(); Go(HowPage); Say(t == "" ? "Removed" : "Saved. It stays on this PC"); return false; }
        };
    }

    // ---------- seeing and changing what it's told ----------
    Turn? told;
    AiJob? saysFor;
    Shortcut? saysOwn;

    IEnumerable<Item> ToldRows()
    {
        if (told is not { } t) yield break;
        Item Part(string head, string text, string glyph, Action? change = null) => new() { Key = "told:" + head, Heading = head, Title = text, Wraps = true, Long = true, Glyph = glyph, Verb = change != null ? "Change" : "Copy", Run = () => { if (change != null) change(); else if (Copy(text)) Say("Copied"); return false; } };
        string always = t.Told.EndsWith(Brain.FixedText) ? Brain.FixedText : Brain.Fixed, free = t.Told.Replace(always, "").Trim();
        yield return Part("How to answer", free, Glyphs.Gear, t.Job == null ? () => Go(HowPage) : null);
        yield return Part("Always there", always, Glyphs.Lock);
        string asks = t.Asks;
        int at = asks.IndexOf("\n\nThe text:\n\n", StringComparison.Ordinal);
        if (asks != "") yield return Part(at > 0 ? "What to do" : "Your question", at > 0 ? asks[..at] : asks, at > 0 ? Glyphs.Spark : Glyphs.Chat, at > 0 && t.Job is { } j ? () => ChangeSays(j) : null);
        if (at > 0) { string text = asks[(at + 13)..]; yield return Part("The text it read", text.Length > 6000 ? text[..6000].TrimEnd() + "…" : text, Glyphs.File); }
        if (t.Parts > 0 && t.Way is Parting.Notes or Parting.Seek) yield return Part("For each part first", t.Way == Parting.Seek ? AiJobs.PartSeek(t.Words) : AiJobs.PartNotes, Glyphs.Layers);
        yield return new() { Key = "told:model", Title = t.Model == "" ? Brain.Of(cfg.Model)?.Name ?? "No model yet" : t.Model, By = (t.Heat < 0.3 ? "Told to stick to the words it has" : t.Heat > 0.7 ? "Free to come up with things" : "Somewhat free with words") + (t.Parts > 0 ? $". It read the text in {t.Parts} parts" + (t.Cut ? ", and not all of it" : "") : t.Cut ? ". It only read the first part" : ""), Glyph = Glyphs.Chip, Heading = "With", Verb = "" };
    }

    void ChangeSays(AiJob j) { (saysFor, saysOwn) = (j, null); Go(SaysPage); box.Text = SaysOf(j).ReplaceLineEndings(); box.CaretIndex = box.Text.Length; }

    IEnumerable<Item> SaysDraft()
    {
        string t = box.Text.Trim().Replace("\r\n", "\n");
        if (saysFor is not { } j) yield break;
        bool same = t == SaysOf(j), misses = j.Ask != "" && !t.Contains("%1");
        yield return new()
        {
            Key = "says:save", Title = t == "" ? "Type what it should do" : misses ? "Put %1 where your words go" : t.Length > 2000 ? "That's too long for it to follow" : same ? "Change it above" : $"Save for {j.Title}", Glyph = Glyphs.Check, Verb = t == "" || same || misses || t.Length > 2000 ? "" : "Save",
            Run = t == "" || same || misses || t.Length > 2000 ? null : () => { if (t == j.Says) cfg.AiSays.Remove(j.Does); else cfg.AiSays[j.Does] = t; cfg.Save(); GoBack(); Say("Saved. Ctrl+K has Back to the original"); return false; }
        };
        if (cfg.AiSays.ContainsKey(j.Does)) yield return Original(j);
        yield return new() { Key = "says:fixed", Title = "After this comes your text. Before it: " + (j.Does == "about" ? Brain.Fixed : Brain.OnText("")), Glyph = Glyphs.Lock, Wraps = true, Verb = "", Gap = true };
    }

    Item Original(AiJob j) => new() { Key = "says:back", Title = "Back to the original", Glyph = Glyphs.Again, Verb = "Put it back", Run = () => { cfg.AiSays.Remove(j.Does); cfg.Save(); if (view == SaysPage) { box.Text = j.Says.ReplaceLineEndings(); } Say("It's told what it was at first"); return false; } };

    (string, Action)[] JobMore(AiJob j)
    {
        var more = new List<(string, Action)> { ("Change what it's told", () => ChangeSays(j)) };
        if (cfg.AiSays.ContainsKey(j.Does)) more.Add(("Back to the original", () => { Original(j).Run!(); moved = true; Render(false); }));
        return [.. more];
    }

    // ---------- an answer, a bit different ----------
    static readonly (string title, string says)[] adjust =
    [
        ("Shorter", "Say that again, a lot shorter."), ("Simpler", "Say that again in simpler words."), ("More detail", "Say that again with more detail."), ("As a list", "Say that again as a list, one point on each line, each starting with a dash.")
    ];

    void Adjust(int i)
    {
        if (talk.Count == 0 || talk[^1] is not { Done: true, Answer: not "" } t) return;
        Begin(Onward(t, adjust[i].title, adjust[i].says));
    }

    Item AdjustRow() => new()
    {
        Key = "chat:adjust", Title = "Change it", By = "Shorter, simpler, more detail, as a list", Glyph = Glyphs.Swap, Gap = true, Verb = "Choose",
        Run = () => { if (rows.FirstOrDefault(r => r.Item.Key == "chat:adjust") is { } row) ShowMenu(row.Box, adjust.Select((a, i) => new Entry(a.title, () => Adjust(i), Key: "Alt " + (i + 1))), System.Windows.Controls.Primitives.PlacementMode.Bottom); return false; }
    };

    /// What's different from the text it was given.
    IEnumerable<Item> ChangedRow(Turn t)
    {
        if (t.Job?.Does != "fix" || t.Cut) yield break;
        if (Words(t.Text) * (long)Words(t.Answer) > 9_000_000) yield break; // too much to compare word by word
        static int Words(string s) => s.Count(c => c is ' ' or '\n') + 1;
        var all = AiJobs.Changed(t.Text, t.Answer);
        yield return new() { Key = "chat:changed", Title = Count(all), By = string.Join(", ", all.Take(6).Select(c => c.was == "" ? "+ " + c.now : c.now == "" ? "− " + c.was : c.was[^1] == c.now[^1] && char.IsPunctuation(c.now[^1]) ? $"{c.was[..^1]} → {c.now[..^1]}" : $"{c.was} → {c.now}")), Glyph = Glyphs.Info, Verb = "" };
        static string Count(List<(string, string)> c) => c.Count == 0 ? "Nothing to fix" : c.Count == 1 ? "1 change" : c.Count + " changes";
    }

    /// Each thing to do by itself, so it can go where you keep those.
    IEnumerable<Item> TodoRows(Turn t)
    {
        if (t.Job?.Does != "todos") yield break;
        bool first = true;
        foreach (string p in AiJobs.Points(t.Answer))
        {
            var more = new List<(string, Action)> { ("Remind me", () => { Go(Home); box.Text = $"remind me to {Small(p).TrimEnd('.')} at "; box.CaretIndex = box.Text.Length; }), ("Copy", () => { if (Copy(p)) Say("Copied"); }) };
            if (cfg.TodoistKey != "") more.Insert(0, ("Add it to Todoist", () => { if (InTodoist(p).FirstOrDefault(i => i.Run != null) is { } add) add.Run!(); }));
            yield return new() { Key = "chat:todo" + p, Title = p, Glyph = Glyphs.Check, Heading = first ? "One by one" : null, Verb = "Save as a note", Run = () => { Say(Notes.Add(p) ? "Saved to your notes" : "Couldn't save it"); return false; }, More = [.. more] };
            first = false;
        }
    }

    // ---------- with one press, in any app ----------
    (string old, string now, IntPtr window, long at)? swapped;

    /// Its shortcut was pressed: takes what's selected there and works on it. A fix goes right back in its place.
    void PressAi(AiJob j)
    {
        if (!Brain.Ready(cfg.Model)) { if (!open) Open(); Go(BrainPage); return; }
        if (open || j.NoText) { if (!open) Open(); if (view != Home) Go(Home); DoAi(j); return; }
        var from = Native.GetForegroundWindow();
        Grab(text =>
        {
            if (text == "") { CaughtTab.Show("Select some text first", null, null); return; }
            if (j.Ask != "" || !j.Pastes || j.Does == "reply") { Open(); TakeQuietly(text); DoAi(j); return; }
            Swap(j, text, from);
        });
    }

    void TakeQuietly(string text) { takenWhole = text.Replace("\r\n", "\n").Trim(); }

    void Swap(AiJob j, string text, IntPtr from)
    {
        hush?.Cancel();
        cfg.Count("ai:" + j.Does);
        cfg.Save();
        talk.Clear();
        var t = Job(j, text.Replace("\r\n", "\n"), "");
        t.Swaps = true;
        if (BrainFor(t) is not { } m) return;
        talk.Add(t);
        CaughtTab.Show(Brain.Awake ? "Working on it" : "Waking up the AI", null, () => { Open(); Go(Chat); });
        // The blank space around what was selected stays as it was.
        string before1 = Regex.Match(text, @"^\s*").Value, after1 = Regex.Match(text, @"\s*$").Value;
        Think(m, t, () =>
        {
            void Show() { Open(); Go(Chat); }
            if (t.Wrong != "" || t.Answer == "") { CaughtTab.Show(t.Wrong != "" ? t.Wrong : "It had no answer", null, Show); return; }
            if (t.Cut || t.Stopped) { CaughtTab.Show("That's too long to replace in one go. Click to see it", null, Show); return; }
            var changes = AiJobs.Changed(t.Text, t.Answer);
            if (changes.Count == 0 && string.Join(" ", t.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) == string.Join(" ", t.Answer.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))) { CaughtTab.Show("Nothing to change", null, null); return; }
            if (Native.GetForegroundWindow() != from) { CaughtTab.Show("It's ready. Click to see it", null, Show); return; }
            string now = before1 + t.Answer.Trim().Replace("\n", Environment.NewLine) + after1;
            PasteAsIs(now, from, ok =>
            {
                if (!ok) { CaughtTab.Show("It's ready. Click to see it", null, Show); return; }
                swapped = (text, now, from, Environment.TickCount64);
                string said = j.Does == "fix" && changes.Count > 0 ? changes.Count == 1 ? "1 change" : changes.Count + " changes" : "Done";
                CaughtTab.Show($"{said}. Ctrl+Z puts your text back", null, Show);
            });
        });
    }

    /// Back to what was there before the AI changed it. The app does that itself, like with Ctrl+Z.
    Item? SwapBack()
    {
        if (swapped is not { } s || Environment.TickCount64 - s.at > 3_600_000 || did.Count > 0 && did[^1].At > s.at) return null;
        bool there = Native.IsWindow(s.window);
        return new()
        {
            Key = "undo", Title = there ? "Put your old text back" : "Copy your old text", By = Short(Regex.Replace(s.old.Trim(), @"\s+", " ")), Glyph = Glyphs.Again, Verb = there ? "Undo" : "Copy", More = there ? [("Copy your old text", () => { if (Copy(s.old)) Say("Copied"); })] : null,
            Run = () =>
            {
                swapped = null;
                if (!there) return Copy(s.old);
                Dismiss(false);
                OpenWindows.Focus(s.window);
                Motion.Soon(() => { if (Native.GetForegroundWindow() == s.window) Native.Send(Native.Key(0x11, false), Native.Key(0x5A, false), Native.Key(0x5A, true), Native.Key(0x11, true)); }, 250);
                return false;
            }
        };
    }

    async void PasteAsIs(string text, IntPtr to, Action<bool> done)
    {
        bool ok = false;
        var had = Holding();
        try
        {
            var d = new DataObject(DataFormats.UnicodeText, text);
            d.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(new byte[4]));
            ownClip = Environment.TickCount64 + 5000;
            for (int i = 0; KeyHeld() && i < 100; i++) await System.Threading.Tasks.Task.Delay(15);
            if (!KeyHeld() && Native.GetForegroundWindow() == to && CopyData(d))
            {
                await System.Threading.Tasks.Task.Delay(30);
                Native.Send(Native.Key(0x11, false), Native.Key(0x56, false), Native.Key(0x56, true), Native.Key(0x11, true));
                ok = true;
                await System.Threading.Tasks.Task.Delay(700);
            }
        }
        catch (Exception ex) { Log.Write("putting text back", ex); }
        ownClip = Environment.TickCount64 + 1500;
        if (had != null) CopyData(had);
        done(ok);
    }

    // ---------- your own ----------
    /// "Turn {selection} into three bullet points": everything filled in, and then asked.
    void RunPrompt(Shortcut s, string typed, string? selected = null)
    {
        if (!Brain.Ready(cfg.Model)) { if (!open) Open(); Go(BrainPage); return; }
        string says = s.Link[Own.Ai.Length..];
        bool wants = says.Contains("{selection}", StringComparison.OrdinalIgnoreCase);
        if (wants && selected == null && !open) { Grab(t => { if (t == "") CaughtTab.Show("Select some text first", null, null); else RunPrompt(s, typed, t); }); return; }
        if (wants && (selected ??= TextAtHand()) == "") { Say("Select or copy some text first"); return; }
        string full = says.Replace("%s", typed).Replace("%1", typed).Replace("{date}", DateTime.Now.ToLongDateString(), StringComparison.OrdinalIgnoreCase);
        if (full.Contains("{clipboard}", StringComparison.OrdinalIgnoreCase)) full = full.Replace("{clipboard}", "“" + Trimmed(Copied()) + "”", StringComparison.OrdinalIgnoreCase);
        // The text goes after what to do with it, where these models keep it apart best.
        string asks = wants ? full.Replace("{selection}", "the text below", StringComparison.OrdinalIgnoreCase) + "\n\nThe text:\n\n" + Trimmed(selected!) : full;
        if (!open) Open();
        talk.Clear();
        Begin(new() { Shown = s.Name + (typed != "" ? ": " + typed : ""), Asks = asks, Pastes = s.Pastes, Told = Brain.Rules(0, 1, ""), Heat = AiJobs.HeatOf(says), Text = selected ?? "", Cut = (selected?.Length ?? 0) > 18_000 });
        static string Trimmed(string t) => t.Length > 18_000 ? t[..18_000] : t;
    }

    // ---------- formatted ----------
    /// Headings and bold as they're meant, for when you've asked for that.
    static void Rich(TextBlock into, string text)
    {
        into.Inlines.Clear();
        bool first = true;
        foreach (string raw in text.Split('\n'))
        {
            if (!first) into.Inlines.Add(new LineBreak());
            first = false;
            string line = Regex.Replace(raw, @"^(\s*)[*•-]\s+", "$1•  ");
            bool head = Regex.IsMatch(line, @"^\s{0,3}#{1,6}\s+");
            if (head) line = Regex.Replace(line, @"^\s{0,3}#{1,6}\s+", "");
            foreach (string bit in Regex.Split(line, @"(\*\*.+?\*\*|`[^`]+`)"))
            {
                if (bit == "") continue;
                bool bold = bit.StartsWith("**") && bit.Length > 4, code = bit[0] == '`' && bit.Length > 2;
                into.Inlines.Add(new System.Windows.Documents.Run(bold ? bit[2..^2] : code ? bit[1..^1] : bit) { FontWeight = head || bold ? FontWeights.SemiBold : FontWeights.Normal, FontSize = head ? 15.5 : 14 });
            }
        }
    }
}
