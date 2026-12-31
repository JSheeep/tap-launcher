using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Threading;

namespace Winnow;

/// The AI on this PC: choosing and downloading a model, asking it things, and having it work on text.
sealed partial class Launcher
{
    const string BrainPage = "AI on this PC", Chat = "Ask AI", OnThisPc = "On this PC";

    // ---------- the models ----------
    Brain.Pc? pc;
    string brainWrong = "";

    string BrainState() => Brain.Getting != "" ? Percent() : Brain.Of(cfg.Model) is { } m && Brain.Ready(m.Id) ? m.Name : "Optional download";
    static string Percent() => Brain.Checking ? "Checking it" : Math.Floor(Brain.Done * 100) + "%";
    Item BrainRow() => Page(BrainPage, Glyphs.Spark, BrainState());
    Item ChatRow() { var p = Page(Chat, Glyphs.Spark, Brain.Ready(cfg.Model) ? OnThisPc : "On this PC, once downloaded"); p.Run = () => { Go(Brain.Ready(cfg.Model) ? Chat : BrainPage); return false; }; return p; }

    IEnumerable<Item> BrainRows()
    {
        if (pc == null) InBackground(Brain.Look, p => { pc = p; Refresh(open && view == BrainPage); });
        if (Brain.Ready(cfg.Model)) yield return new() { Key = "ai:go", Title = "Ask it something", Glyph = Glyphs.Chat, Run = () => { Go(Chat); return false; } };
        if (pc is not { } has) { yield return new() { Key = "ai:look", Title = "Looking at what this PC can run", Glyph = Glyphs.Chip, Verb = "" }; yield break; }
        var best = Brain.Best(has);
        bool first = true;
        foreach (var m in Brain.Models)
        {
            int fits = Brain.Fits(m, has);
            bool here = Brain.Ready(m.Id), used = here && cfg.Model == m.Id;
            string how = fits == 2 ? "Runs well here" : fits == 1 ? "Slow here, on the processor" : "Too big for this PC";
            var it = new Item { Key = "ai:" + m.Id, Title = m.Name, By = $"{m.For}. {how}", Glyph = Glyphs.Spark, Right = (m == best && !here ? "Best for you, " : "") + m.Gb, Verb = "Download", Heading = first ? $"This PC has {Bytes(has.Memory)} of memory{(has.Video > 1L << 29 ? $" and {Bytes(has.Video)} on its graphics card" : "")}" : null };
            first = false;
            if (Brain.Getting == m.Id) (it.Right, it.ReadRight, it.Verb, it.Run) = (Percent(), () => Brain.Getting == m.Id ? Percent() : "", "Pause", () => { Brain.Pause(); return false; });
            else if (here)
            {
                (it.Right, it.Check, it.Verb) = ("Downloaded", used, used ? "" : "Use this one");
                if (!used) it.Run = () => { Brain.LetGo(); cfg.Model = m.Id; cfg.Save(); moved = true; Render(false); return false; };
                it.More = [("Remove it", () => Forget(m))];
            }
            else if (fits == 0) it.Verb = "";
            else if (!Brain.HasRoom(m, has)) (it.Right, it.Verb) = ($"Needs {Bytes(m.Size - Brain.Partly(m) + 3_000_000_000)} free, {Bytes(has.Free)} is", "");
            else
            {
                if (Brain.Partly(m) is > 0 and var part) (it.Right, it.Verb) = ($"{part * 100 / m.Size}% of {m.Gb}", "Go on");
                it.Run = () => { GetBrain(m); return false; };
            }
            yield return it;
        }
        if (brainWrong != "") yield return new() { Key = "ai:wrong", Title = brainWrong, Glyph = Glyphs.Info, Gap = true, Wraps = true, Verb = "" };
        yield return new() { Key = "ai:about", Title = "Answers questions and works on your text, without sending it anywhere. It can't run anything, and it can be wrong.", Glyph = Glyphs.Info, Gap = brainWrong == "", Wraps = true, Verb = "" };
        yield return new() { Key = "ai:mem", Title = "Loads when you ask something, and gives its memory back 5 minutes later, or right away when a game starts", Glyph = Glyphs.Chip, Wraps = true, Verb = "" };
        if (Brain.Models.FirstOrDefault(m => m.Id == cfg.Model && Brain.Ready(m.Id)) is { } mine) yield return new() { Key = "ai:remove", Title = $"Remove {mine.Name}", Glyph = Glyphs.Trash, Right = "Frees " + mine.Gb, Verb = "Remove", Confirm = "Press Enter again to remove it", Run = () => { Forget(mine); return false; } };
        yield return new() { Key = "ai:who", Title = "Who makes these", Glyph = Glyphs.Web, Right = "On GitHub", Run = () => Shell.Open("https://github.com/JSheeep/winnow/blob/main/docs/guide.md#ai-on-this-pc") };
    }

    void Forget(Model m)
    {
        try
        {
            Brain.Remove(m);
            if (cfg.Model == m.Id) { cfg.Model = Brain.Models.FirstOrDefault(o => Brain.Ready(o.Id))?.Id ?? ""; cfg.Save(); }
            talk.Clear();
            Say("Removed " + m.Name);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Write("ai remove", ex); Say("Couldn't remove all of it. Try again in a moment"); }
        pc = null;
        Render(false);
    }

    async void GetBrain(Model m)
    {
        brainWrong = "";
        try
        {
            var going = Brain.Get(m);
            moved = true;
            Render(false);
            await going;
            if (cfg.Model == "" || !Brain.Ready(cfg.Model)) cfg.Model = m.Id;
            cfg.Save();
            if (!open || view != BrainPage) CaughtTab.Show(m.Name + " is ready", null, () => { Open(); Go(Chat); });
            else Say(m.Name + " is ready");
        }
        catch (OperationCanceledException) { if (open) Say("Paused. It goes on from there next time"); }
        catch (Exception ex)
        {
            Log.Write("ai download", ex);
            brainWrong = ex is InvalidDataException ? "The download wasn't what it should be, so it was deleted. Try again later" : ex is IOException && ex.HResult is unchecked((int)0x80070070) or unchecked((int)0x80070027) ? "This drive is full" : "The download stopped. Check your internet, then go on where it was";
        }
        pc = null;
        Refresh(open && view == BrainPage);
    }

    // ---------- giving the memory back ----------
    readonly DispatcherTimer brainRest = new() { Interval = TimeSpan.FromSeconds(10) };

    void MindBrain()
    {
        brainRest.Tick += (_, _) =>
        {
            if (!Brain.Awake) { if (!Brain.Busy) brainRest.Stop(); return; }
            if (!Brain.Busy && (Brain.Idle > 300_000 || Brain.OnCard && Playing())) Brain.LetGo();
        };
        Wants.Moved += () => { if (Brain.Awake) Motion.Soon(() => { if (Brain.OnCard && !Brain.Busy && Playing()) Brain.LetGo(); }, 500); };
    }

    /// A game is running, also when it's behind something else right now.
    static bool Playing() => WinKey.GameIsFullScreen() || OpenWindows.All().Any(IsGame);

    // ---------- asking ----------
    sealed class Turn { public string Shown = "", Asks = "", Answer = ""; public bool Done, Pastes, Cut; public string Wrong = ""; }
    readonly List<Turn> talk = [];
    CancellationTokenSource? hush;
    long drawnAt;

    bool Thinking => talk.Count > 0 && !talk[^1].Done;
    string ChatHint => Thinking ? "Answering" : talk.Count == 0 ? "Ask anything" : talk[^1].Pastes ? "Say what to change, or ask something else" : "Ask something else";

    void AskHere(string text) { talk.Clear(); Begin(new() { Shown = text, Asks = text }); }

    void Begin(Turn t)
    {
        if (Brain.Of(cfg.Model) is not { } m || !Brain.Ready(m.Id)) { Go(BrainPage); return; }
        if (Thinking) hush?.Cancel();
        talk.Add(t);
        if (view != Chat) Go(Chat); else if (box.Text != "") box.Text = ""; else Render(true);
        Think(m, t);
    }

    async void Think(Model m, Turn t)
    {
        using var stop = hush = new CancellationTokenSource();
        // What came before goes along, as far as it fits.
        var all = new List<(string, string)>();
        int room = 20_000 - t.Asks.Length;
        foreach (var o in talk.TakeWhile(o => o != t).Where(o => o.Done && o.Answer != "").Reverse())
        {
            if ((room -= o.Asks.Length + o.Answer.Length) < 0) break;
            all.InsertRange(0, [("user", o.Asks), ("assistant", o.Answer)]);
        }
        all.Add(("user", t.Asks));
        bool light = Playing();
        var said = new System.Text.StringBuilder();
        brainRest.Start();
        try
        {
            await System.Threading.Tasks.Task.Run(() => Brain.Ask(m, all, light, bit =>
            {
                string now;
                lock (said) now = said.Append(bit).ToString();
                if (Environment.TickCount64 - drawnAt < 180) return;
                drawnAt = Environment.TickCount64;
                Dispatcher.BeginInvoke(() => { if (t.Done) return; t.Answer = Brain.Clean(now); Refresh(open && view == Chat && box.Text == ""); });
            }, stop.Token));
            t.Answer = Brain.Clean(said.ToString());
            if (t.Answer == "") t.Wrong = "It had no answer. Ask it another way";
        }
        catch (OperationCanceledException) { t.Answer = Brain.Clean(said.ToString()); if (t.Answer == "") t.Wrong = "Stopped"; }
        catch (Exception ex) { Log.Write("ai", ex); Brain.LetGo(); t.Wrong = "The AI couldn't start. There may not be enough free memory right now"; }
        t.Done = true;
        if (hush == stop) hush = null;
        if (!open && t.Answer != "") CaughtTab.Show("Your answer is ready", null, () => { Open(); Go(Chat); });
        Refresh(open && view == Chat);
    }

    IEnumerable<Item> ChatRows()
    {
        string q = box.Text.Trim();
        if (q != "")
        {
            yield return new() { Key = "chat:ask", Title = $"{(talk.Count > 0 ? "Say" : "Ask")} “{q}”", Wraps = true, Glyph = Glyphs.Chat, Verb = "Ask", Run = () => { Begin(new() { Shown = q, Asks = q, Pastes = talk.LastOrDefault()?.Pastes ?? false }); return false; } };
            yield break;
        }
        if (talk.Count == 0)
        {
            foreach (var (say, glyph) in new[] { ("Write a short thank-you note to a coworker", Glyphs.Pencil), ("What's the difference between a sprain and a strain?", Glyphs.Bulb), ("Give me five names for a cozy puzzle game", Glyphs.Spark) })
                yield return new() { Key = "chat:eg:" + say, Title = say, Glyph = glyph, Heading = glyph == Glyphs.Pencil ? "Ask something like" : null, Verb = "Ask", Run = () => { AskHere(say); return false; } };
            yield return new() { Key = "chat:model", Title = Brain.Of(cfg.Model)?.Name ?? BrainPage, Glyph = Glyphs.Gear, Right = "Change", Gap = true, Run = () => { Go(BrainPage); return false; } };
            yield break;
        }
        var t = talk[^1];
        if (t.Wrong != "") yield return new() { Key = "chat:wrong", Title = t.Wrong, Glyph = Glyphs.Info, Heading = Short(t.Shown), Verb = "" };
        else if (t.Answer == "") yield return new() { Key = "chat:wait", Title = Brain.Awake && Brain.Idle < 300_000 && talk.Count > 1 ? "Thinking" : "Waking up the AI", Glyph = Glyphs.Spark, Heading = Short(t.Shown), Verb = "Stop", Run = () => { hush?.Cancel(); return false; } };
        else
        {
            string whole = t.Answer.Replace("\n", Environment.NewLine);
            Func<bool> use = !t.Done ? () => { hush?.Cancel(); return false; } : t.Pastes ? () => { Paste(whole); return false; } : () => { if (Copy(whole)) Say("Copied"); return false; };
            yield return new()
            {
                Key = "chat:answer", Title = t.Answer, Wraps = true, Long = true, Glyph = Glyphs.Spark, Heading = Short(t.Shown), Verb = !t.Done ? "Stop" : t.Pastes ? "Paste" : "Copy", Run = use,
                More = t.Done ? [("Copy", () => { if (Copy(whole)) Say("Copied"); }), ("Paste where you were", () => Paste(whole)), ("Save it as a note", () => { NewNote(whole).Run?.Invoke(); Say("Saved to your notes"); })] : null
            };
        }
        if (t.Cut) yield return new() { Key = "chat:cut", Title = "It only read the first part, since the whole text is too long for it", Glyph = Glyphs.Info, Verb = "" };
        if (!t.Done) yield break;
        yield return new() { Key = "chat:again", Title = "Try again", Glyph = Glyphs.Again, Gap = true, Verb = "Try again", Run = () => { talk.Remove(t); Begin(new() { Shown = t.Shown, Asks = t.Asks, Pastes = t.Pastes, Cut = t.Cut }); return false; } };
        if (talk.Count > 1 || !t.Pastes) yield return new() { Key = "chat:new", Title = "Start over", Glyph = Glyphs.Plus, Verb = "Start over", Run = () => { talk.Clear(); Render(true); return false; } };
        for (int i = talk.Count - 2; i >= 0; i--)
        {
            var o = talk[i];
            if (o.Answer != "") yield return new() { Key = "chat:old" + i, Title = o.Answer, Wraps = true, Glyph = Glyphs.Clock, Heading = Short(o.Shown), Verb = "Copy", Run = () => { if (Copy(o.Answer.Replace("\n", Environment.NewLine))) Say("Copied"); return false; } };
        }
    }

    // ---------- your text ----------
    static string VerbOf(string title) => title.StartsWith("Sum") ? "Sum up" : title.Split(' ')[0];

    void WorkOn(string does, string text, string shown)
    {
        var j = Brain.Jobs.First(j => j.does == does);
        bool cut = text.Length > 18_000;
        if (cut) text = text[..18_000];
        talk.Clear();
        Begin(new() { Shown = shown, Asks = j.says + "\n\nThe text:\n\n" + text, Pastes = does is "fix" or "short", Cut = cut });
    }

    /// For text you selected.
    IEnumerable<Item> BrainTaken()
    {
        if (!Brain.Ready(cfg.Model) || takenWhole.Length < 12 || !takenWhole.Contains(' ')) yield break;
        string text = takenWhole;
        foreach (var (does, title, glyph, _) in Brain.Jobs)
            if (does is not ("sum" or "short") || text.Length > 160)
                yield return new() { Key = "taken:ai:" + does, Title = title, Glyph = glyph, Right = OnThisPc, Verb = VerbOf(title), Run = () => { WorkOn(does, text, title); return false; } };
    }

    /// "ai why is the sky blue", "sum up what i copied"
    IEnumerable<Item> BrainAsked(string text)
    {
        if (Brain.Read(text) is not { } ask) yield break;
        if (!Brain.Ready(cfg.Model))
        {
            yield return new() { Key = "ai:get", Title = "Get an AI for this PC", By = "Optional, and nothing you ask leaves it", Glyph = Glyphs.Spark, Right = Brain.Getting != "" ? Percent() : "", Run = () => { Go(BrainPage); return false; } };
            yield break;
        }
        if (ask.does == "ask") { yield return new() { Key = "ai:ask", Title = $"Ask “{Short(ask.words)}”", Glyph = Glyphs.Spark, Right = OnThisPc, Verb = "Ask", Run = () => { AskHere(ask.words); return false; } }; yield break; }
        var j = Brain.Jobs.First(j => j.does == ask.does);
        string had = Clips.All.OrderByDescending(c => c.At).FirstOrDefault(c => c.Text != "")?.Text ?? "";
        if (had == "") try { if (System.Windows.Clipboard.ContainsText()) had = System.Windows.Clipboard.GetText(); } catch (System.Runtime.InteropServices.COMException) { }
        had = had.Replace("\r\n", "\n").Trim();
        yield return had == "" ? new() { Key = "ai:none", Title = "You haven't copied any text", Glyph = j.glyph, Verb = "" }
            : new() { Key = "ai:clip", Title = j.title, By = Short(Regex.Replace(had, @"\s+", " ")), Glyph = j.glyph, Right = OnThisPc, Verb = VerbOf(j.title), Run = () => { WorkOn(ask.does, had, j.title); return false; } };
    }

    void SumUpNews(List<Story> from)
    {
        talk.Clear();
        Begin(new()
        {
            Shown = "The headlines, summed up",
            Asks = "These are today's headlines from a few news sites. In at most eight short lines, say what the main stories are. Put headlines about the same thing together, name the sites in brackets, and stick to what the headlines say: don't add anything you think you know.\n\n" + string.Join("\n", from.Take(50).Select(s => $"- {s.Title} ({s.From})"))
        });
    }
}
