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
        MindOwn();
        if (pc == null) InBackground(Brain.Look, p => { pc = p; Refresh(open && view == BrainPage); });
        if (Brain.Ready(cfg.Model)) yield return new() { Key = "ai:go", Title = "Ask it something", Glyph = Glyphs.Chat, Run = () => { Go(Chat); return false; } };
        if (pc is not { } has) { yield return new() { Key = "ai:look", Title = "Looking at what this PC can run", Glyph = Glyphs.Chip, Verb = "" }; yield break; }
        var best = Brain.Best(has);
        bool first = true;
        string holds = $"{Bytes(has.Memory)} of memory{(has.Video > 1L << 29 ? $" and {Bytes(has.Video)} on its graphics card" : "")}";
        // The one that fits goes first, and what's too big last.
        int place = 0;
        foreach (var m in Brain.Models.OrderBy(m => m != best).ThenBy(m => Brain.Fits(m, has) == 0))
        {
            int fits = Brain.Fits(m, has);
            bool here = Brain.Ready(m.Id), used = here && cfg.Model == m.Id;
            string how = fits == 2 ? "Runs well here" : fits == 1 ? "Slow here, on the processor" : "Too big for this PC";
            var it = new Item { Key = "ai:" + m.Id, Title = m.Name, By = $"{m.For}. {how}", Glyph = Glyphs.Spark, Right = m.Gb, Verb = "Download", Heading = first ? (m == best ? "Best for this PC, with " : "This PC has ") + holds : place == 1 && best != null ? "Others" : null };
            place++;
            first = false;
            if (Brain.Getting == m.Id) (it.Right, it.ReadRight, it.Verb, it.Run) = (Percent(), () => Brain.Getting == m.Id ? Percent() : "", "Pause", () => { Brain.Pause(); return false; });
            else if (here)
            {
                (it.Right, it.Check, it.Verb) = ("Downloaded", used, used ? "" : "Use this one");
                if (!used) it.Run = () => { UseModel(m); return false; };
                it.More = [("Remove it", () => Forget(m))];
            }
            else if (fits == 0) it.Verb = "";
            else if (!Brain.HasRoom(m, has)) (it.Right, it.Verb) = ($"Needs {Bytes(m.Size - Brain.Partly(m) + 3_000_000_000)} free, {Bytes(has.Free)} is", "");
            else
            {
                if (Brain.Partly(m) is > 0 and var part) (it.Right, it.Verb) = ($"{part * 100 / m.Size}% of {m.Gb}", "Resume");
                it.Run = () => { GetBrain(m); return false; };
            }
            yield return it;
        }
        if (TwoModels() is { } two) { two.Gap = true; yield return two; }
        foreach (var i in OwnModels()) yield return i;
        if (brainWrong != "") yield return new() { Key = "ai:wrong", Title = brainWrong, Says = true, Glyph = Glyphs.Info, Gap = true };
        yield return new() { Key = "ai:about", Title = "Answers questions and works on your text, without sending it anywhere. It can't run anything, and it can be wrong. It loads when you ask something, and gives its memory back 5 minutes later, or right away when a game starts.", Says = true, Gap = true };
        if (Brain.Models.FirstOrDefault(m => m.Id == cfg.Model && Brain.Ready(m.Id)) is { } mine) yield return new() { Key = "ai:remove", Title = $"Remove {mine.Name}", Glyph = Glyphs.Trash, Right = "Frees " + mine.Gb, Verb = "Remove", Confirm = "Press again to remove it", Run = () => { Forget(mine); return false; } };
        yield return new() { Key = "ai:who", Title = "Who makes these", Glyph = Glyphs.Web, Right = "On GitHub", Run = () => Shell.Open("https://github.com/JSheeep/winnow/blob/main/docs/guide.md#ai-on-this-pc") };
    }

    void Forget(Model m)
    {
        try
        {
            Brain.Remove(m);
            if (cfg.ModelText == m.Id) cfg.ModelText = "";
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
            if (!open) StillGetting();
            await going;
            if (cfg.Model == "" || !Brain.Ready(cfg.Model) || m.Mine) cfg.Model = m.Id;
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
    sealed class Turn { public string Shown = "", Asks = "", Answer = "", Says = "", Words = "", Doing = "", Link = "", Chat = "", Final = ""; public int Parts; public Parting Way; public Func<Action<string>, CancellationToken, Found>? Read; public bool Done, Pastes, Cut, Stopped, Rich, Swaps, Unsure; public string Wrong = "", Told = "", Text = "", Model = ""; public double Heat = 0.5; public AiJob? Job; public List<Note>? From, Gave; }
    readonly List<Turn> talk = [];
    CancellationTokenSource? hush;
    long drawnAt;

    string replyTo = ""; // the message a reply is being drafted for, until you've said what it should say

    bool Thinking => talk.Count > 0 && !talk[^1].Done;
    string ChatHint => replyTo != "" ? "What should it say? A few words will do" : Thinking ? talk[^1] is { Doing: not "", Answer: not "" } t ? t.Doing : "Answering" : talk.Count == 0 ? "Ask anything" : talk[^1].Pastes ? "Say what to change, or ask something else" : "Ask something else";

    void AskHere(string text) { replyTo = ""; talk.Clear(); Begin(Question(text)); }
    Turn Question(string text, bool pastes = false) => new() { Shown = text, Asks = text, Pastes = pastes, Told = Brain.Rules(cfg.AiLength, cfg.AiFormat, cfg.AiAbout), Heat = AiJobs.HeatOf(text), Rich = cfg.AiFormat == 2 };

    void Begin(Turn t)
    {
        if (BrainFor(t) is not { } m || !Brain.Ready(m.Id)) { Go(BrainPage); return; }
        hush?.Cancel(); // also one that was taken off the list already
        replyTo = "";
        talk.Add(t);
        if (view != Chat) Go(Chat); else if (box.Text != "") box.Text = ""; else Render(true);
        Think(m, t);
    }

    /// What works on a text goes to the model you chose for that. Questions go to the other one.
    Model? BrainFor(Turn t) => Brain.Of(t.Job is { } j && AiJobs.ForText(j) && cfg.ModelText != "" && Brain.Ready(cfg.ModelText) ? cfg.ModelText : cfg.Model);

    async void Think(Model m, Turn t, Action? after = null)
    {
        t.Model = m.Name;
        string had = t.Answer; // when it goes on with one that stopped
        using var stop = hush = new CancellationTokenSource();
        bool light = Playing(), read = false;
        string so = "";
        void Now(string doing) { if (t.Doing == doing) return; t.Doing = doing; if (Dispatcher.CheckAccess()) Refresh(open && view == Chat && box.Text == ""); else Dispatcher.BeginInvoke(() => Refresh(open && view == Chat && box.Text == "")); }
        // What's answered so far, now and then.
        void Show(string now)
        {
            if (Environment.TickCount64 - drawnAt < 180) return;
            drawnAt = Environment.TickCount64;
            Dispatcher.BeginInvoke(() => { if (t.Done) return; t.Answer = now; Refresh(open && view == Chat && box.Text == ""); });
        }
        async System.Threading.Tasks.Task<(string text, bool cut)> Answer(List<(string, string)> all, double heat, Action<string>? live)
        {
            var said = new System.Text.StringBuilder();
            bool cut = await System.Threading.Tasks.Task.Run(() => Brain.Ask(m, all, light, bit =>
            {
                string now;
                lock (said) now = said.Append(bit).ToString();
                live?.Invoke(t.From != null ? marks.Replace(Brain.Clean(now), "") : Brain.Clean(now, t.Rich));
            }, stop.Token, t.Told == "" ? null : t.Told, heat));
            return (Brain.Clean(said.ToString(), t.Rich), cut);
        }
        brainRest.Start();
        try
        {
            if (t.Read is { } reads && t.Text == "")
            {
                read = true;
                Now("Reading it");
                var found = await System.Threading.Tasks.Task.Run(() => reads(Now, stop.Token));
                read = false;
                stop.Token.ThrowIfCancellationRequested();
                t.Link = found.Link;
                if (found.From != "") t.Shown = t.Job?.Does == "file" ? "Sum up " + found.From : t.Shown + ": " + found.From;
                if (found.Wrong != "") { t.Wrong = found.Wrong; return; }
                t.Text = found.Text;
                t.Cut = found.Text.Length >= Readers.Most;
                t.Asks = AiJobs.Tell(t.Says, t.Words, t.Text);
                Now("");
            }
            int size = t.Way == Parting.Join ? 5_000 : 14_000;
            if (had == "" && t.Says != "" && Readers.Weight(t.Text) > size + size / 5) (t.Answer, t.Stopped) = await InParts(t, size, Answer, Now, s => { so = s; Show(s); });
            else
            {
                // What came before goes along, as far as it fits. A long text that was worked on doesn't.
                var all = new List<(string, string)>();
                int room = 20_000 - Readers.Weight(t.Final != "" ? t.Final : t.Asks);
                foreach (var o in talk.TakeWhile(o => o != t).Where(o => o.Done && o.Answer != "").Reverse())
                {
                    string asked = Readers.Weight(o.Asks) > 15_000 ? WithoutText(o.Asks) : o.Asks;
                    if ((room -= Readers.Weight(asked) + Readers.Weight(o.Answer)) < 0) break;
                    all.InsertRange(0, [("user", asked), ("assistant", o.Answer)]);
                }
                all.Add(("user", t.Final != "" ? t.Final : t.Asks));
                if (had != "") all.AddRange([("assistant", had), ("user", "Go on exactly where you stopped. Don't repeat anything and don't comment on it.")]);
                (string more, t.Stopped) = await Answer(all, t.Heat, s => { so = had + s; Show(so); });
                // It may have stopped in the middle of a word, or at the end of a line.
                t.Answer = Joined(had, more);
            }
            if (t.From is { } given) (t.Answer, t.From) = Cited(t.Answer, given);
            if (t.Answer == "") t.Wrong = "It had no answer. Ask it another way";
        }
        catch (OperationCanceledException) { t.Answer = read ? "" : so; if (t.Answer == "") t.Wrong = "Stopped"; }
        catch (Exception ex)
        {
            Log.Write("ai", ex);
            Brain.LetGo();
            t.Wrong = read ? "That couldn't be read" : m.Id.StartsWith(Model.OfOllama) ? ex is System.Net.Http.HttpRequestException ? "Ollama isn't running. Start it, then try again" : "Ollama couldn't run " + m.Name : m.Mine ? "That model couldn't start. It may not fit, or not be one that answers questions" : "The AI couldn't start. There may not be enough free memory right now";
        }
        finally
        {
            (t.Done, t.Doing) = (true, "");
            if (hush == stop) hush = null;
            if (after != null) after();
            else
            {
                KeepChat();
                if (!open && t.Answer != "") CaughtTab.Show("Your answer is ready", null, () => { Open(); Go(Chat); });
                Refresh(open && view == Chat);
            }
        }
    }

    static string WithoutText(string asks) => asks.IndexOf("\n\nThe text:\n\n", StringComparison.Ordinal) is > 0 and var at ? asks[..at] + "\n\n(The text isn't shown here again.)" : asks;
    static string Joined(string had, string more) => had == "" ? more : had + (char.IsLetterOrDigit(had[^1]) && more.Length > 0 && char.IsLetterOrDigit(more[0]) ? " " : "") + more;

    const int PartsMost = 80;

    /// A long text, one part after the other, and then put together.
    async System.Threading.Tasks.Task<(string, bool)> InParts(Turn t, int size, Func<List<(string, string)>, double, Action<string>?, System.Threading.Tasks.Task<(string text, bool cut)>> answer, Action<string> now, Action<string> show)
    {
        var parts = Readers.Parts(t.Text, size);
        if (parts.Count > PartsMost) { parts = parts[..PartsMost]; t.Cut = true; }
        t.Parts = parts.Count;
        if (t.Way is Parting.Join or Parting.Gather)
        {
            var whole = new System.Text.StringBuilder();
            var lines = new List<string>();
            string nothing = "";
            for (int i = 0; i < parts.Count; i++)
            {
                now($"Part {i + 1} of {parts.Count}");
                string before1 = whole.ToString(), got = "";
                string asks = AiJobs.Tell(t.Says, t.Words, parts[i].text);
                for (int tries = 0; tries < 4; tries++) // a part that turns out longer than it was goes on until it's done
                {
                    List<(string, string)> all = got == "" ? [("user", asks)] : [("user", asks), ("assistant", got), ("user", "Go on exactly where you stopped. Don't repeat anything and don't comment on it.")];
                    string sofar = got;
                    var (text, cut) = await answer(all, t.Heat, t.Way == Parting.Join ? s => show(before1 + sofar + s) : null);
                    got = Joined(got, text);
                    if (!cut) break;
                }
                if (t.Way == Parting.Join) { whole.Append(got).Append(parts[i].after is "" ? " " : parts[i].after); continue; }
                var points = AiJobs.Points(got);
                if (points.Count == 0) nothing = got;
                lines.AddRange(points.Where(p => !lines.Contains(p, StringComparer.OrdinalIgnoreCase)));
                if (lines.Count > 0) show(string.Join("\n", lines.Select(l => "- " + l)));
            }
            return (t.Way == Parting.Join ? whole.ToString().Trim() : lines.Count > 0 ? string.Join("\n", lines.Select(l => "- " + l)) : nothing, false);
        }
        string per = t.Way == Parting.Seek ? AiJobs.PartSeek(t.Words) : AiJobs.PartNotes, notes = "";
        for (int round = 0; ; round++)
        {
            var found = new List<string>();
            for (int i = 0; i < parts.Count; i++)
            {
                now(round == 0 ? $"Reading part {i + 1} of {parts.Count}" : "Putting it together");
                var (text, _) = await answer([("user", AiJobs.Tell(per, "", parts[i].text))], 0.2, null);
                if (text != "" && !Regex.IsMatch(text, @"^\W*nothing\W*$", RegexOptions.IgnoreCase)) found.Add(text);
            }
            notes = string.Join("\n\n", found);
            if (notes == "") return ("The text doesn't say.", false);
            if (Readers.Weight(notes) <= 15_000 || round == 3) break;
            parts = Readers.Parts(notes, size);
        }
        if (Readers.Weight(notes) > 15_000) { notes = Readers.Parts(notes, 15_000)[0].text; t.Cut = true; }
        now("Putting it together");
        t.Final = AiJobs.Tell(t.Says, t.Words, AiJobs.FromNotes + notes);
        return await answer([("user", t.Final)], t.Heat, show);
    }

    IEnumerable<Item> ChatRows()
    {
        string q = box.Text.Trim();
        if (replyTo != "") { foreach (var i in ReplyChoices(q)) yield return i; yield break; }
        if (q != "")
        {
            yield return new() { Key = "chat:ask", Title = $"{(talk.Count > 0 ? "Say" : "Ask")} “{q}”", Wraps = true, Glyph = Glyphs.Chat, Verb = "Ask", Run = () => { Begin(Next(q)); return false; } };
            yield break;
        }
        if (talk.Count == 0)
        {
            foreach (var (say, glyph) in new[] { ("Write a short thank-you note to a coworker", Glyphs.Pencil), ("What's the difference between a sprain and a strain?", Glyphs.Bulb), ("Give me five names for a cozy puzzle game", Glyphs.Spark) })
                yield return new() { Key = "chat:eg:" + say, Title = say, Glyph = glyph, Heading = glyph == Glyphs.Pencil ? "Ask something like" : null, Verb = "Ask", Run = () => { AskHere(say); return false; } };
            if (cfg.KeepChats || Chats.Any) { var kept = Page(ChatsPage, Glyphs.Chat, Chats.All.Count > 0 ? Chats.All.Count.ToString() : ""); kept.Gap = true; yield return kept; }
            yield return new() { Key = "chat:model", Title = Brain.Of(cfg.Model)?.Name ?? BrainPage, Glyph = Glyphs.Gear, Right = "Change", Gap = !cfg.KeepChats && !Chats.Any, Run = () => { Go(BrainPage); return false; } };
            yield break;
        }
        var t = talk[^1];
        if (t.Wrong != "") yield return new() { Key = "chat:wrong", Title = t.Wrong, Glyph = Glyphs.Info, Heading = Short(t.Shown), Verb = "" };
        else if (t.Answer == "") yield return new() { Key = "chat:wait", Title = t.Doing != "" ? t.Doing : Brain.Awake && Brain.Idle < 300_000 && talk.Count > 1 ? "Thinking" : "Waking up the AI", Glyph = Glyphs.Spark, Heading = Short(t.Shown), Verb = "Stop", Run = () => { hush?.Cancel(); return false; } };
        else
        {
            string whole = t.Answer.Replace("\n", Environment.NewLine);
            Func<bool> use = !t.Done ? () => { hush?.Cancel(); return false; } : t.Pastes ? () => { Paste(whole); return false; } : () => { if (Copy(whole)) Say("Copied"); return false; };
            yield return new()
            {
                Key = "chat:answer", Title = t.Answer, Wraps = true, Long = true, Rich = t.Rich, Glyph = Glyphs.Spark, Heading = Short(t.Shown), Verb = !t.Done ? "Stop" : t.Pastes ? "Paste" : "Copy", Run = use,
                More = t.Done ? [t.Pastes ? ("Copy", () => { if (Copy(whole)) Say("Copied"); }) : ("Paste where you were", () => Paste(whole)), ("Save it as a note", () => { Say(Notes.Add(whole) ? "Saved to your notes" : "Couldn't save it"); }), (SeeTold, () => { told = t; Go(ToldPage); })] : null
            };
        }
        if (t.From != null && t.Done)
        {
            bool first = true;
            foreach (var n in t.From)
            {
                yield return new() { Key = "chat:note" + n.At.Ticks + n.Text, Title = Clips.Line(n.Text), Glyph = Glyphs.File, Right = n.At == default ? "" : Clips.Ago(n.At), Heading = first ? "From these notes" : null, Verb = "Copy", Run = () => { if (Copy(n.Text)) Say("Copied"); return false; } };
                first = false;
            }
        }
        if (t.Cut) yield return new() { Key = "chat:cut", Title = "It only read the first part, since the whole text is too long for it", Glyph = Glyphs.Info, Verb = "" };
        if (!t.Done) yield break;
        if (t.Unsure && t.Answer != "") yield return new() { Key = "chat:unsure", Title = "The AI translated this, so check it before you count on it", Glyph = Glyphs.Info, Verb = "" };
        if (t.Wrong != "" && t.Link != "") yield return WebsiteRow(t);
        if (t.Stopped && t.Answer != "") yield return new() { Key = "chat:more", Title = "Continue", By = "It stopped because the answer got long", Glyph = Glyphs.Play, Verb = "Continue", Run = () => { if (BrainFor(t) is { } m) { (t.Done, t.Stopped) = (false, false); Render(false); Think(m, t); } return false; } };
        if (t.Wrong == "") foreach (var i in ChangedRow(t).Concat(TodoRows(t))) yield return i;
        if (t.Answer != "" && t.Wrong == "" && t.From == null && t.Job?.Does is not ("fix" or "todos" or "dates" or "command" or "formula" or "title") && !t.Unsure) yield return AdjustRow();
        yield return new() { Key = "chat:again", Title = "Try again", Glyph = Glyphs.Again, Gap = t.Answer == "" || t.Job?.Does is "fix" or "todos" or "dates" or "command" or "formula" or "title" || t.From != null, Verb = "Try again", Run = () => { talk.Remove(t); Begin(new() { Says = t.Says, Words = t.Words, Way = t.Way, Link = t.Link, Unsure = t.Unsure, Read = t.Text == "" ? t.Read : null, Shown = t.Text == "" && t.Read != null && t.Job != null ? t.Job.Title : t.Shown, Asks = t.Asks, Pastes = t.Pastes, Cut = t.Cut, From = t.Gave, Gave = t.Gave, Told = t.Told, Heat = Math.Min(0.9, t.Heat + 0.15), Text = t.Text, Job = t.Job, Rich = t.Rich }); return false; } };
        if (talk.Count > 1 || !t.Pastes) yield return new() { Key = "chat:new", Title = "Start over", Glyph = Glyphs.Plus, Verb = "Start over", Run = () => { talk.Clear(); Render(true); return false; } };
        for (int i = talk.Count - 2; i >= 0; i--)
        {
            var o = talk[i];
            if (o.Answer != "") yield return new() { Key = "chat:old" + i, Title = o.Answer, Wraps = true, Glyph = Glyphs.Clock, Heading = Short(o.Shown), Verb = "Copy", Run = () => { if (Copy(o.Answer.Replace("\n", Environment.NewLine))) Say("Copied"); return false; } };
        }
    }

    // ---------- a reply ----------
    static readonly (string shown, string says, string glyph)[] replies = [("Just write one", "", Glyphs.Spark), ("Say yes", "yes, gladly", Glyphs.Check), ("Say no, kindly", "a kind no, without making up a reason", Glyphs.Cross), ("Ask for more time", "that more time is needed, and that an answer will follow", Glyphs.Clock), ("Say thanks", "thanks", Glyphs.Smile), ("Ask them something back", "a question about the one thing that is most unclear in the message", Glyphs.Chat)];

    /// First what it should say, since that's the one thing the AI can't know.
    IEnumerable<Item> ReplyChoices(string q)
    {
        void Write(string gist, string shown)
        {
            string to = replyTo;
            talk.Clear();
            Begin(Job(AiJobs.Of("reply"), to, gist, shown));
        }
        if (q != "") { yield return new() { Key = "reply:own", Title = $"Reply with “{q}”", Wraps = true, Glyph = Glyphs.Out, Verb = "Write it", Run = () => { Write(q, "Reply: " + q); return false; } }; yield break; }
        foreach (var (shown, says, glyph) in replies)
            yield return new() { Key = "reply:" + shown, Title = shown, Glyph = glyph, Heading = says == "" ? "Reply to: " + Short(Regex.Replace(replyTo, @"\s+", " ")) : null, Verb = "Write it", Run = () => { Write(says, says == "" ? "Reply" : "Reply: " + Small(shown)); return false; } };
    }

    // ---------- your notes ----------
    static readonly Regex marks = new(@"\s*\[(?:notes? )?\d+(?:\s*,\s*(?:notes? )?\d+)*\]?", RegexOptions.IgnoreCase);

    /// The answer without its numbers, and only the notes it named.
    static (string answer, List<Note> notes) Cited(string answer, List<Note> given)
    {
        var used = marks.Matches(answer).SelectMany(m => Regex.Matches(m.Value, @"\d+").Select(n => int.Parse(n.Value) - 1)).Where(n => n >= 0 && n < given.Count).Distinct().Select(n => given[n]).ToList();
        return (marks.Replace(answer, "").Trim(), used);
    }

    void AskNotes(string question, List<Note> all)
    {
        // All of them when they fit. Otherwise those that have to do with it, and the newest.
        var some = all.Sum(n => n.Text.Length + 20) < 14_000 ? all : Notes.About(question, all).Take(60).Concat(all.Take(20)).Distinct().ToList();
        int room = 14_000;
        some = some.TakeWhile(n => (room -= n.Text.Length + 20) > 0).ToList();
        talk.Clear();
        Begin(new()
        {
            Shown = question, From = some, Gave = some, Told = Brain.Rules(0, 0, ""), Heat = 0.3,
            Asks = "Below are someone's own notes, each with a number and the day it was written. Answer their question using only these notes, in one to three sentences. After what you take from a note, put its number in square brackets, like [3]. If the notes don't say, answer that they don't, and don't guess.\n\nNotes:\n" + string.Join("\n", some.Select((n, i) => $"[{i + 1}] {(n.At == default ? "" : n.At.ToString("ddd MMM d yyyy", System.Globalization.CultureInfo.InvariantCulture) + ": ")}{n.Text}{(n.Done ? " (done)" : "")}")) + "\n\nQuestion: " + question
        });
    }

    /// Finds the notes by itself, and has the AI answer when there is one.
    IEnumerable<Item> NotesAsked(string text)
    {
        if (Notes.Asked(text) is not { } about) yield break;
        var all = Notes.All();
        if (all.Count == 0) { yield return new() { Key = "asknote:none", Title = "You have no notes yet", By = "Type note and what to remember", Glyph = Glyphs.File, Verb = "" }; yield break; }
        if (Brain.Ready(cfg.Model)) yield return new() { Key = "asknote", Title = $"Ask your notes “{Short(about)}”", Glyph = Glyphs.Spark, Right = OnThisPc, Verb = "Ask", Run = () => { AskNotes(text.Trim(), all); return false; } };
        bool first = true;
        foreach (var n in Notes.About(about, all).Take(5))
        {
            yield return new() { Key = "asknote:" + n.At.Ticks + n.Text, Title = Clips.Line(n.Text), Glyph = Glyphs.File, Right = n.At == default ? "" : Clips.Ago(n.At), Heading = first ? "From your notes" : null, Verb = "Copy", Run = () => Copy(n.Text) };
            first = false;
        }
        if (first && !Brain.Ready(cfg.Model)) yield return new() { Key = "asknote:none", Title = "None of your notes are about that", Glyph = Glyphs.File, Verb = "" };
    }

    // ---------- your text ----------
    const string SeeTold = "See what it was told";

    /// For text you selected: the four you use most, and the way to the rest. All of them would bury everything else.
    IEnumerable<Item> BrainTaken()
    {
        if (!Brain.Ready(cfg.Model) || takenWhole.Length < 12 || !takenWhole.Contains(' ')) yield break;
        string[] usual = ["fix", "sum", "reply", "explain", "short"];
        foreach (var j in AiJobs.All.Where(j => !j.NoText && j.Ask == "" && takenWhole.Length > j.Least).OrderByDescending(j => cfg.Often("ai:" + j.Does)).ThenBy(j => Array.IndexOf(usual, j.Does) is >= 0 and var n ? n : 99).Take(4))
        {
            var i = JobItem(j, takenWhole);
            (i.Key, i.By) = ("taken:ai:" + j.Does, "");
            yield return i;
        }
        yield return new() { Key = "taken:ai", Title = "More AI", Glyph = Glyphs.Spark, Opens = true, Verb = "Show", Run = () => { Go(AiPage); return false; } };
    }

    /// "ai why is the sky blue", "fix this", "sum up what i copied"
    IEnumerable<Item> BrainAsked(string text)
    {
        if (AiJobs.File(text) is not null && Brain.Ready(cfg.Model)) { foreach (var i in FileAsked(text)) yield return i; yield break; }
        if (AiJobs.Read(text) is not { } ask) yield break;
        if (!Brain.Ready(cfg.Model))
        {
            // Only when it's plainly about that, for someone who may not want one at all.
            if (ask.does == "ask" || Regex.IsMatch(text, @"\b(?:this|copied|clipboard|my screen)\b", RegexOptions.IgnoreCase)) yield return new() { Key = "ai:get", Title = "Get an AI for this PC", By = "Optional, and nothing you ask leaves it", Glyph = Glyphs.Spark, Right = Brain.Getting != "" ? Percent() : "", Run = () => { Go(BrainPage); return false; } };
            yield break;
        }
        if (ask.does == "ask") { yield return new() { Key = "ai:ask", Title = $"Ask “{Short(ask.words)}”", Glyph = Glyphs.Spark, Right = OnThisPc, Verb = "Ask", Run = () => { AskHere(ask.words); return false; } }; yield break; }
        foreach (var i in JobRows(AiJobs.Of(ask.does), ask.words)) { if (i.Run != null) i.Key = "ai:clip"; yield return i; }
    }

    void SumUpNews(List<Story> from)
    {
        talk.Clear();
        Begin(new()
        {
            Shown = "The headlines, summed up", Told = Brain.OnText(""), Heat = 0.3,
            Asks = "These are today's headlines from a few news sites. In at most eight short lines, say what the main stories are. Put headlines about the same thing together, name the sites in brackets, and stick to what the headlines say: don't add anything you think you know.\n\n" + string.Join("\n", from.Take(50).Select(s => $"- {s.Title} ({s.From})"))
        });
    }
}
