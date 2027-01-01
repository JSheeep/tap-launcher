using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;

namespace Winnow;

/// The AI reads something by itself: the window behind Winnow, the page in your browser, or a file. And the chats you want to keep.
sealed partial class Launcher
{
    const string ChatsPage = "Your chats";

    // ---------- what there is to read ----------
    [System.Runtime.InteropServices.DllImport("user32", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int GetClassNameW(IntPtr h, System.Text.StringBuilder s, int n);

    [System.Runtime.InteropServices.DllImport("user32")] static extern bool SetWindowDisplayAffinity(IntPtr h, uint how);

    /// The window you were in, or else the one nearest to the front.
    IntPtr WindowBehind()
    {
        var name = new System.Text.StringBuilder(64);
        GetClassNameW(before, name, 64);
        if (before != 0 && before != hwnd && Native.IsWindow(before) && OpenWindows.TitleOf(before) != "" && name.ToString() is not ("Progman" or "WorkerW" or "Shell_TrayWnd")) return before;
        return OpenWindows.All().FirstOrDefault(w => !Native.IsIconic(w.Handle))?.Handle ?? 0;
    }

    /// The browser you were in, or else the one used last.
    OpenWindow? BrowserBehind()
    {
        var all = OpenWindows.All().Where(w => Others.Browser(w) && !Native.IsIconic(w.Handle)).ToList();
        return all.FirstOrDefault(w => w.Handle == before) ?? all.FirstOrDefault();
    }

    Turn Reading(AiJob j, string words, Func<Action<string>, System.Threading.CancellationToken, Found> read)
    {
        var t = Job(j, "", words);
        t.Read = read;
        return t;
    }

    void StartReading(Turn t)
    {
        cfg.Count("ai:" + t.Job!.Does);
        cfg.Save();
        talk.Clear();
        Begin(t);
    }

    /// The job, on what's there to read right now.
    IEnumerable<Item> ReadRows(AiJob j, string words)
    {
        Item None(string title) => new() { Key = "ai:none", Title = title, Glyph = j.Glyph, Verb = "" };
        Item Start(string by, Func<Action<string>, System.Threading.CancellationToken, Found> read) => j.Ask != "" && words == ""
            ? new() { Key = "ai:for", Title = Short(by), Glyph = j.Glyph, Right = j.From == "page" ? "In your browser" : "On your screen", Verb = "" }
            : new() { Key = "ai:" + j.Does, Title = j.Title + (words != "" ? $": {Short(words)}" : ""), By = Short(by), Glyph = j.Glyph, Right = OnThisPc, Verb = "Do it", Run = () => { StartReading(Reading(j, words, read)); return false; } };
        switch (j.From)
        {
            case "screen":
                return WindowBehind() is var h && h == 0 ? [None("Open the window you mean first")] : [Start(OpenWindows.TitleOf(h), (_, _) => Readers.Window(h, away => Dispatcher.Invoke(() => { SetWindowDisplayAffinity(hwnd, away ? 0x11u : 0); if (backdrop.Owner != 0) SetWindowDisplayAffinity(backdrop.Owner, away ? 0x11u : 0); })))];
            case "page":
                return BrowserBehind() is not { } b ? [None("Open the page in your browser first")] : [Start(b.Title, (_, _) => Readers.Page(b))];
            default:
                return [new() { Key = "ai:" + j.Does, Title = "Choose a file", By = "Text, Word, PowerPoint or PDF", Glyph = j.Glyph, Right = OnThisPc, Verb = "Choose", Run = () => { ChooseToRead(); return false; } }];
        }
    }

    void ChooseToRead()
    {
        var d = new Microsoft.Win32.OpenFileDialog { Title = "What to sum up", Filter = Readers.Filter + "|All files|*.*", DereferenceLinks = true };
        if (Ask(() => d.ShowDialog(this) == true ? d.FileName : null) is { Length: > 0 } f) SumUpFile(f);
    }

    static Func<Action<string>, System.Threading.CancellationToken, Found> ReadFile(string path) => (doing, stop) => Readers.File(path, doing, stop);
    void SumUpFile(string path) => StartReading(Reading(AiJobs.Of("file"), "", ReadFile(path)));
    void AskFile(string path, string words) { var t = Reading(AiJobs.Of("about"), words, ReadFile(path)); t.Shown = words; StartReading(t); }

    /// For the menu of a file.
    void AiEntries(List<Entry> e, string f)
    {
        if (!Brain.Ready(cfg.Model) || !Readers.CanRead(f)) return;
        e.Add(new("Sum it up", () => SumUpFile(f), Gap: true));
        e.Add(("Ask about it", false, () => EnterGuest(new(Path.GetFileName(f), "Type here", "What do you want to know?", null, Glyphs.Chat, t => t == "" ? [Nothing("Like: when is it due", "The AI reads the file first")] : [new() { Key = "ask:file", Title = $"Ask “{Short(t)}”", Glyph = Glyphs.Spark, Right = OnThisPc, Verb = "Ask", Run = () => { AskFile(f, t); return false; } }]) { Bare = true })));
    }

    // ---------- "sum up report.pdf" ----------
    string wantedFor = "";
    List<FileEntry> wanted = [];

    IEnumerable<Item> FileAsked(string text)
    {
        if (AiJobs.File(text) is not { } ask) yield break;
        if (wantedFor != ask.name)
        {
            string name = ask.name;
            (wantedFor, wanted) = (name, []);
            InBackground(() => Shell.Files(name.ToLowerInvariant(), 12, () => wantedFor != name, cfg.FileReach == 3 ? 3 : 2), f => { if (wantedFor != name) return; wanted = f; Refresh(Live); });
        }
        bool any = false;
        foreach (var f in wanted.Where(f => !f.Folder && Readers.CanRead(f.Path)).OrderByDescending(f => f.Name.Equals(ask.name, StringComparison.OrdinalIgnoreCase)).Take(5))
        {
            any = true;
            yield return new()
            {
                Key = "ai:file" + f.Path, Title = ask.asks != "" ? $"Ask {f.Name} “{Short(ask.asks)}”" : "Sum up " + f.Name, By = Short(Path.GetFileName(Path.GetDirectoryName(f.Path) ?? "")), IconPath = f.Path, Glyph = Glyphs.File, Right = OnThisPc, Verb = "Do it",
                Run = () => { if (ask.asks != "") AskFile(f.Path, ask.asks); else SumUpFile(f.Path); return false; }
            };
        }
        if (!any) yield return new() { Key = "ai:file", Title = "Choose the file", By = "None with that name was found yet", Glyph = Glyphs.File, Verb = "Choose", Run = () => { ChooseToRead(); return false; } };
    }

    // ---------- going on from an answer ----------
    /// What was typed under an answer. About a text that's too long to go along, it's read again for that.
    Turn Next(string q)
    {
        if (talk.LastOrDefault() is not { } w) return Question(q);
        if (w.Pastes) return Onward(w, q, q);
        if (talk.LastOrDefault(o => o.Text != "") is { } had && Readers.Weight(had.Text) > 15_000)
        {
            var t = Job(AiJobs.Of(had.Job?.From switch { "page" => "askpage", "screen" => "askscreen", _ => "about" }), had.Text, q, q);
            return t;
        }
        return Question(q);
    }

    /// The last answer, changed. A long one is changed part by part.
    Turn Onward(Turn w, string shown, string says)
    {
        string only = w.Pastes ? " Answer with only the new text." : "";
        if (Readers.Weight(w.Answer) > 6_000)
            return new() { Shown = shown, Says = $"Change this text like this: {says.Trim().TrimEnd('.')}.{only}", Asks = AiJobs.Tell($"Change this text like this: {says.Trim().TrimEnd('.')}.{only}", "", w.Answer), Text = w.Answer, Pastes = w.Pastes, Told = w.Told, Heat = 0.4, Rich = w.Rich, Way = Parting.Join };
        return new() { Shown = shown, Asks = says + (w.Pastes ? "\nAnswer with only the new text." : ""), Pastes = w.Pastes, Told = w.Told, Heat = w.Pastes ? w.Heat : 0.4, Text = w.Text, Rich = w.Rich };
    }

    /// The browser didn't show the page. Getting it from its website goes online, so that's for you to say.
    Item WebsiteRow(Turn t) => new()
    {
        Key = "chat:web", Title = "Read it from the website", By = Uri.TryCreate(t.Link, UriKind.Absolute, out var u) ? u.Host : "", Glyph = Glyphs.Web, Right = "Goes online", Verb = "Read it",
        Run = () =>
        {
            string link = t.Link, title = t.Shown.StartsWith(t.Job!.Title + ": ") ? t.Shown[(t.Job.Title.Length + 2)..] : "";
            talk.Remove(t);
            Begin(Reading(t.Job, t.Words, (_, _) => Readers.Website(link, title)));
            return false;
        }
    };

    // ---------- chats you keep ----------
    string chatId = "";

    /// Questions and what was read for them. Work on your own text, like a fixed message, isn't a chat.
    void KeepChat()
    {
        if (!cfg.KeepChats || talk.Count == 0 || talk[0].Swaps || talk[0].Pastes || talk[0].Job is { } j && j.From == "" && j.Does != "about") return;
        var turns = talk.Where(t => t.Done && t.Answer != "" && t.Wrong == "").Select(t => new Said
        {
            Shown = t.Shown, Asks = Cut(t.Asks), Answer = t.Answer, Told = t.Told, Model = t.Model, Job = t.Job?.Does ?? "", Text = Cut(t.Text), Heat = t.Heat, Rich = t.Rich
        }).ToList();
        if (turns.Count == 0) return;
        if (talk[0].Chat == "") talk[0].Chat = Guid.NewGuid().ToString("N");
        Chats.Keep(chatId = talk[0].Chat, turns);
        static string Cut(string s) => s.Length > Chats.TextMost ? s[..Chats.TextMost] : s;
    }

    void Reopen(KeptChat c)
    {
        hush?.Cancel();
        talk.Clear();
        replyTo = "";
        talk.AddRange(c.Turns.Select(s => new Turn
        {
            Shown = s.Shown, Asks = s.Asks, Answer = s.Answer, Told = s.Told, Model = s.Model, Text = s.Text, Heat = s.Heat, Rich = s.Rich, Done = true, Chat = c.Id,
            Job = AiJobs.All.FirstOrDefault(j => j.Does == s.Job)
        }));
        Go(Chat);
    }

    IEnumerable<Item> ChatsRows()
    {
        string q = Filter;
        string? head = null;
        int shown = 0;
        foreach (var c in Chats.All.Where(c => q == "" || q.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(w => c.Turns.Any(t => t.Shown.Contains(w, StringComparison.OrdinalIgnoreCase) || t.Answer.Contains(w, StringComparison.OrdinalIgnoreCase)))).Take(q == "" ? 200 : 60).ToList())
        {
            string day = c.At.Date == DateTime.Today ? "Today" : c.At.Date == DateTime.Today.AddDays(-1) ? "Yesterday" : c.At.ToString("MMMM yyyy");
            yield return new()
            {
                Key = "kept:" + c.Id, Title = Short(c.Title.Replace("\n", " ")), By = Short(Regex.Replace(c.Turns[^1].Answer, @"\s+", " ")), Glyph = Glyphs.Chat, Right = Clips.Ago(c.At), Heading = day != head ? day : null, Verb = "Open", Opens = true,
                Run = () => { Reopen(c); return false; },
                More = [("Copy the chat", () => { if (Copy(string.Join(Environment.NewLine + Environment.NewLine, c.Turns.Select(t => t.Shown + Environment.NewLine + t.Answer.ReplaceLineEndings())))) Say("Copied"); }), ("Delete", () => { Say(Chats.Remove(c) ? "Deleted" : "Couldn't delete it"); moved = true; Render(false); })]
            };
            (head, shown) = (day, shown + 1);
        }
        if (q != "") { if (shown == 0) yield return Nothing("None of your chats are about that"); yield break; }
        if (shown == 0) yield return Nothing(cfg.KeepChats ? "Nothing yet. What you ask from now on shows up here" : "Chats are gone when Winnow quits, unless you keep them");
        var keep = KeepChoice();
        keep.Gap = true;
        yield return keep;
        if (shown > 0) yield return new() { Key = "kept:all", Title = Chats.All.Count == 1 ? "Delete the chat" : $"Delete all {Chats.All.Count} chats", Glyph = Glyphs.Trash, Verb = "Delete", Confirm = "Press again to delete them for good", Run = () => { Say(Chats.Clear() ? "Deleted" : "Couldn't delete them"); moved = true; Render(false); return false; } };
    }

    Item KeepChoice() => Choice("Keep chats", Glyphs.Clock, ["Until Winnow quits", "Until you delete them"], cfg.KeepChats ? 1 : 0, i => { cfg.KeepChats = i == 1; if (cfg.KeepChats) KeepChat(); });

    // ---------- a language Winnow has no download for ----------
    Item WithAi(Translation.Request r) => new()
    {
        Key = "translate:ai", Title = $"Translate to {r.To} with the AI", By = "Less certain", Glyph = Glyphs.Spark, Right = OnThisPc, Verb = "Translate",
        Run = () =>
        {
            string says = $"Translate this text into {r.To}{(Translation.NameOf(r.From) is { Length: > 2 } from && from != r.To ? " from " + from : "")}. Keep its tone and its line breaks, and every name and number. Answer with only the translation.";
            talk.Clear();
            Begin(new() { Shown = $"{r.To}: {Short(Regex.Replace(r.Words, @"\s+", " "))}", Says = says, Asks = AiJobs.Tell(says, "", r.Words), Text = r.Words, Pastes = true, Told = Brain.OnText(""), Heat = 0.2, Way = Parting.Join, Unsure = true });
            return false;
        }
    };

    // ---------- your own models ----------
    List<Model>? inOllama;
    bool lookedInOllama;

    void LookInOllama()
    {
        if (lookedInOllama) return;
        lookedInOllama = true;
        InBackground(() => Brain.InOllama().GetAwaiter().GetResult(), all => { inOllama = all; Refresh(open && view == BrainPage); });
    }

    IEnumerable<Item> OwnModels()
    {
        LookInOllama();
        bool first = true;
        var all = cfg.AiMine.Select(Brain.Of).OfType<Model>().ToList();
        foreach (string id in new[] { cfg.Model, cfg.ModelText }) if (id.StartsWith(Model.OfOllama) && inOllama?.Any(m => m.Id == id) != true && all.All(m => m.Id != id) && Brain.Of(id) is { } gone) all.Add(gone);
        foreach (var m in all.Concat(inOllama ?? []))
        {
            bool file = m.Id.StartsWith(Model.OfFile), there = !file || File.Exists(m.File), used = cfg.Model == m.Id;
            int fits = file && pc is { } has ? Brain.Fits(m, has) : 2;
            yield return new()
            {
                Key = "ai:" + m.Id, Title = m.Name, By = !there ? "That file isn't there anymore" : file ? "Your file" + (fits == 1 ? ". Slow here, on the processor" : fits == 0 ? ". May be too big for this PC" : "") : inOllama == null ? "In Ollama, which isn't running" : "In Ollama", Glyph = Glyphs.Spark, Heading = first ? "Your own" : null,
                Right = Brain.Getting == m.Id ? Percent() : m.Size > 0 ? m.Gb : "", ReadRight = Brain.Getting == m.Id ? () => Brain.Getting == m.Id ? Percent() : "" : null, Check = used, Verb = used || !there ? "" : "Use this one", Run = used || !there ? null : () => { UseModel(m); return false; },
                More = file ? [("Take it off this list", () => { cfg.AiMine.Remove(m.Id); if (cfg.Model == m.Id) cfg.Model = Brain.Models.FirstOrDefault(o => Brain.Ready(o.Id))?.Id ?? ""; if (cfg.ModelText == m.Id) cfg.ModelText = ""; MindOwn(); cfg.Save(); moved = true; Render(false); Say("Off the list. The file is still there"); })] : null
            };
            first = false;
        }
        yield return new() { Key = "ai:own", Title = "Add a model file", By = ".gguf. What's in Ollama shows up here by itself", Glyph = Glyphs.Plus, Heading = first ? "Your own" : null, Verb = "Choose", Run = () => { AddModel(); return false; } };
    }

    void MindOwn() => Brain.KeepEngine = cfg.AiMine.Count > 0;

    void UseModel(Model m)
    {
        if (m.Id.StartsWith(Model.OfFile) && !Brain.HasEngine) { GetBrain(m); return; } // the program that runs it comes first
        Brain.LetGo();
        cfg.Model = m.Id;
        cfg.Save();
        moved = true;
        Render(false);
    }

    void AddModel()
    {
        var d = new Microsoft.Win32.OpenFileDialog { Title = "A model file", Filter = "Model files|*.gguf" };
        if (Ask(() => d.ShowDialog(this) == true ? d.FileName : null) is not { Length: > 0 } path) return;
        if (!Brain.IsModel(path)) { Say("That isn't a model file Winnow can use"); return; }
        string id = Model.OfFile + path;
        if (!cfg.AiMine.Contains(id)) cfg.AiMine.Add(id);
        MindOwn();
        cfg.Save();
        if (Brain.Of(id) is { } m) UseModel(m);
    }

    /// Which of them does what, once there's a choice.
    Item? TwoModels()
    {
        var ready = Brain.Models.Where(m => Brain.Ready(m.Id)).Concat(cfg.AiMine.Where(Brain.Ready).Select(Brain.Of).OfType<Model>()).Concat(inOllama ?? []).ToList();
        if (Brain.Of(cfg.Model) is not { } main || ready.Count < 2) return null;
        var others = ready.Where(m => m.Id != cfg.Model).ToList();
        return Choice("For work on text", Glyphs.Pencil, ["The same one", .. others.Select(m => m.Name)], others.FindIndex(m => m.Id == cfg.ModelText) + 1, i => { cfg.ModelText = i == 0 ? "" : others[i - 1].Id; Brain.LetGo(); });
    }
}
