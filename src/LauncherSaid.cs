using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Threading;

namespace Winnow;

/// What you taught it: the words this stands for, and what was picked for them.
sealed class Lesson { public string Phrase { get; set; } = ""; public string Pick { get; set; } = ""; public string Title { get; set; } = ""; }

/// Longer sentences: two things at once, for a while, again and again, when something happens, windows, files by date, and taking it back.
sealed partial class Launcher
{
    /// The one thing this sentence does, or nothing. Never something that still needs a time.
    Item? Act(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        if (Regex.IsMatch(text.Trim(), "^(?:dark mode|light mode|hdr)$", RegexOptions.IgnoreCase)) text = text.Trim() + " on"; // beside something else, that's what it means
        var now = DateTime.Now;
        if (Phrases.Power(text, now) is { } p)
            return p.when.Any ? null : p.what == "Lock" ? Commands().First(c => c.Title == "Lock") : Do(p.what, EntryGlyph(p.what) ?? Glyphs.Power, () => Due(new() { Name = p.what, Does = p.what, End = DateTime.Now.AddSeconds(10) })); // with a moment to say no
        if (Phrases.Remind(text, now) != null) return Exactly(text).rows.FirstOrDefault(i => i.Run != null);
        if (Regex.Match(text, @"^note(?: to self)?:?\s+(\S.*)$", RegexOptions.IgnoreCase) is { Success: true } n) return NewNote(n.Groups[1].Value);
        if (Timers.Read(Phrases.Timer(text)) is { } t && t.length > TimeSpan.Zero) return Do($"Start a timer for {Timers.Words(t.length)}", Glyphs.Clock, () => timers.Add(t.name, t.length), "Start");
        if (Asked(text).FirstOrDefault(i => i.Run != null) is { } it) return it;
        string q = Phrases.Plain(text).ToLowerInvariant();
        if (Regex.IsMatch(q, "^(?:switch|change|use|move|put)\\b") && OutputRows(q).OrderByDescending(o => o.Item1).Select(o => o.Item2).FirstOrDefault(o => o.Run != null) is { } sound) return sound;
        string scene = Regex.Replace(q, "^(?:start|turn on|switch to|set up|use) (?:the |my )?| (?:scene|mode|layout)$", "");
        return cfg.Scenes.FirstOrDefault(s => s.Name.Equals(scene, StringComparison.OrdinalIgnoreCase)) is { } sc ? SceneItem(sc) : null;
    }

    /// What a row does, as words: "Open Spotify" for a row that only says Spotify.
    static string Deeds(Item i) => i.AppId != null ? "Open " + i.Title : i.Key.StartsWith("w:") ? "Switch to " + (i.Right != "" ? i.Right : i.Title) : i.OutputId != null ? "Use " + i.Title : i.SceneOf != null ? "Start " + i.Title : i.Title;
    static string Small(string s) => s.Length > 1 && char.IsUpper(s[0]) && !char.IsUpper(s[1]) ? char.ToLower(s[0]) + s[1..] : s;

    /// Several things in one go. Only when every one of them is understood.
    Item? Together(string text)
    {
        if (!Regex.IsMatch(text, @"[,;&]|\b(?:and|then)\b", RegexOptions.IgnoreCase) || Sayings.Parts(text) is not { } parts) return null;
        if (Phrases.WithApp(text) is { } whole && apps.Any(a => Search.Score(a.Name, whole.app) >= 700)) return null; // "open command and conquer"
        var all = new List<Item>();
        foreach (var (said, also) in parts)
        {
            if ((Act(said) ?? (also != null ? Act(also) : null)) is not { } it) return null;
            all.Add(it);
        }
        return new()
        {
            Key = "all:" + string.Join("|", all.Select(i => i.Key)), Title = string.Join(", ", all.SkipLast(1).Select((i, n) => n == 0 ? Deeds(i) : Small(Deeds(i)))) + " and " + Small(Deeds(all[^1])), Right = all.Count + " actions", Glyph = Glyphs.Layers, Verb = "Do it",
            Confirm = all.Select(i => i.Confirm).FirstOrDefault(c => c != null),
            Back = () => { var back = all.Select(i => i.Back?.Invoke()).Where(b => b != null).Reverse().ToList(); return back.Count == 0 ? null : string.Join(" and ", back); },
            Run = () => { bool close = false; foreach (var i in all) { if (i.AppId != null) Count(i.AppId); close |= i.Run!(); } return close; }
        };
    }

    // ---------- for a while ----------
    Item? ForNow(string text, DateTime now)
    {
        if (Sayings.While(text, now) is not { } w || Act(w.does) is not { Back: { } undo, Run: { } run } it) return null;
        string when = "";
        AppEntry? app = null;
        if (w.until is { } at) when = (at.Date > now.Date && at - now > TimeSpan.FromHours(6) ? "tomorrow at " : "") + at.ToShortTimeString();
        else if ((app = Named(w.app, true)) == null) return null;
        return new()
        {
            Key = "while:" + it.Key, Title = $"{Deeds(it)} until {(app != null ? app.Name + " closes" : when)}", Right = "Then back to how it was", Glyph = it.Glyph, IconPath = it.IconPath, Verb = "Do it", Back = undo,
            Run = () =>
            {
                string? back = undo();
                bool close = run();
                if (back == null) return close; // it was like that already
                if (app != null) { cfg.Rules.Add(new() { On = "close", Id = app.Id, Name = app.Name, Does = back, Once = true }); cfg.Save(); Mind(); }
                else timers.Plan(Regex.IsMatch(back, @"^(?:volume|brightness|.* volume) \d") ? "Back to " + back : First(back), back, w.until);
                return close;
            }
        };
    }

    // ---------- again and again ----------
    Item? Repeated(string text, DateTime now)
    {
        if (Sayings.Every(text, now) is not { } e) return null;
        string about = "", does = "";
        Item? it = null;
        if (Phrases.Remind(e.rest, now) is { } r) about = r.about;
        else if (Phrases.Power(e.rest, now) is { when.Any: false } p) (it, does) = (Act(e.rest), p.what);
        else if ((it = Act(e.rest)) != null) does = e.rest;
        else return null;
        string title = it != null ? Deeds(it) : about == "" ? "Remind me" : "Remind me to " + Small(about);
        // A relative one would say today's number: "volume down to 40%".
        if (it != null && Regex.IsMatch(it.Title, @"^(?:Volume|Brightness) (?:up|down)")) title = First(e.rest);
        if (e.first is not { } first) return new() { Key = "every", Title = title + ", again and again", Right = "Add a time, like at 9am", Glyph = Glyphs.Clock, Verb = "" };
        return new()
        {
            Key = "every", Title = $"{title} {Sayings.Often(e.every, first)}", Right = first - now > TimeSpan.FromHours(20) ? "First " + first.ToString("ddd") : In(first - now), Glyph = Glyphs.Clock, Verb = "Set",
            Run = () => { if (it != null) timers.Plan(title, does, first, e.every); else timers.Add(about == "" ? "Reminder" : about, first - DateTime.Now, e.every); return true; }
        };
    }

    /// "remind me in 20 min and again in an hour"
    Item? Twice(string text, DateTime now)
    {
        if (Regex.Match(text, @"^(?<a>.+?),? and (?:then )?(?:again )?(?<b>(?:in|at) .+)$", RegexOptions.IgnoreCase) is not { Success: true } m) return null;
        if (Phrases.Remind(m.Groups["a"].Value, now) is not { when.At: { } one } r || Phrases.Split("x " + m.Groups["b"].Value, now) is not ("x", { At: { } two })) return null;
        string about = r.about == "" ? "Reminder" : r.about;
        return new() { Key = "remind", Title = $"Remind me {Phrases.Say(one, now)} and {Phrases.Say(two, now)}", By = r.about, Right = "2 reminders", Glyph = Glyphs.Clock, Verb = "Remind me", Run = () => { timers.Add(about, one - DateTime.Now); timers.Add(about, two - DateTime.Now); return true; } };
    }

    /// Repeating ones only take room once they're close.
    IEnumerable<Countdown> Coming() => cfg.Timers.Where(t => t.Every == "" || t.End - DateTime.Now < TimeSpan.FromMinutes(10));

    // ---------- taking it back ----------
    /// What was done, how to undo it, and the timers it set.
    sealed record Deed1(string Title, string Said, string? Back, List<Countdown> Set, long At);
    readonly List<Deed1> did = [];
    (string said, string title, long at) lastSaid;

    void Keep(Item item, string said, string? back, List<Countdown> before)
    {
        long now = Environment.TickCount64;
        var set = cfg.Timers.Except(before).ToList();
        if (said.Contains(' ') && !Sayings.Undoes(said) && Sayings.Meant(said) == null) lastSaid = (said, Deeds(item), now);
        if (back == null && set.Count == 0) return;
        did.Add(new(Deeds(item), said, back, set, now));
        if (did.Count > 20) did.RemoveAt(0);
    }

    Item? Undo(Deed1 d)
    {
        var it = d.Back != null ? Act(d.Back) : null;
        if (it == null && d.Set.Count == 0) return null;
        return new()
        {
            Key = "undo", Title = it != null ? Deeds(it) : "Cancel “" + d.Title + "”", By = it != null ? $"Undoes “{d.Title}”" : "", Glyph = Glyphs.Again, Verb = "Undo", Back = it?.Back,
            Run = () => { did.Remove(d); foreach (var t in d.Set) timers.Remove(t); return it?.Run?.Invoke() ?? true; }
        };
    }

    IEnumerable<Item> TakenBack(string text, DateTime now)
    {
        long time = Environment.TickCount64;
        if (Sayings.Undoes(text))
        {
            if (did.LastOrDefault(d => time - d.At < 3_600_000) is { } last && Undo(last) is { } it) yield return it;
            else if (text.Contains("undo", StringComparison.OrdinalIgnoreCase)) yield return new() { Key = "undo", Title = "Nothing to undo", By = "Volume, mute, dark mode, settings and timers can be", Glyph = Glyphs.Again, Verb = "" };
            yield break;
        }
        if (lastSaid.said == null || time - lastSaid.at > 600_000 || Sayings.Meant(text) is not { } meant) yield break;
        var was = did.LastOrDefault() is { } w && w.Said == lastSaid.said ? w : null;
        foreach (var way in Sayings.Instead(lastSaid.said, meant).Where(w => w.Contains(' ')).Distinct())
        {
            if (Act(way) is not { Run: { } run } it) continue;
            var undo = was != null ? Undo(was) : null;
            string title = lastSaid.title;
            yield return new() { Key = "instead", Title = Deeds(it), By = undo != null ? $"And undo “{title}”" : $"Instead of “{title}”", Glyph = it.Glyph, IconPath = it.IconPath, Verb = it.Verb, Back = it.Back, Confirm = it.Confirm, Run = () => { undo?.Run?.Invoke(); return run(); } };
            yield break;
        }
    }

    // ---------- when something happens ----------
    const string RulesPage = "When something happens", AnyGame = "game";
    static bool IsGame(OpenWindow w) => w.Path.Contains(@"\steamapps\common\", StringComparison.OrdinalIgnoreCase);

    /// The app someone means by this. Running: likelier one that's open.
    AppEntry? Named(string name, bool running = false)
    {
        name = Regex.Replace(name.Trim().ToLowerInvariant(), "^(?:the|my) | app$", "");
        if (name.Length < 2) return null;
        var near = apps.Where(a => a.Name != "Winnow").Select(a => (a, s: Search.Score(a.Name, name))).Where(x => x.s >= 450).ToList();
        if (near.Count == 0) near = apps.Select(a => (a, s: Search.Near(a.Name, name))).Where(x => x.s >= 80).ToList(); // "spotfy"
        return near.OrderByDescending(x => (running && windows.Any(w => OpenWindows.Belongs(w, x.a)) ? 2000 : 0) + x.s + Math.Min(150, cfg.Uses.GetValueOrDefault(x.a.Id) * 15)).Select(x => x.a).FirstOrDefault();
    }

    Item? RuleItem(string text)
    {
        foreach (var r in Sayings.When(text))
        {
            string? icon = null;
            bool sound = r.On is "plug" or "unplug";
            if (sound)
            {
                if (outputs.Select(o => (o, s: Math.Max(Search.Score(o.Name, r.Name.ToLowerInvariant()), Search.Words(NameOf(o), IconOf(o) is "Headphones" or "Headset" or "Earbuds" ? "headphones headset earbuds" : IconOf(o) == "Speaker" ? "speakers" : "", r.Name.ToLowerInvariant())))).Where(x => x.s >= 300).OrderByDescending(x => x.s).Select(x => x.o).FirstOrDefault() is not { } o) continue;
                (r.Id, r.Name) = (o.Id, NameOf(o));
            }
            else if (Regex.IsMatch(r.Name, "^(?:a |any |my )?games?$", RegexOptions.IgnoreCase)) (r.Id, r.Name) = (AnyGame, "a game");
            else if (Named(r.Name) is { } app) (r.Id, r.Name, icon) = (app.Id, app.Name, app.Path);
            else continue;
            bool remind = Phrases.Remind(r.Does, DateTime.Now) is { when.At: null };
            if (!remind && Act(r.Does) is not { } it) continue;
            else if (!remind && r.Back && Act(r.Does)?.Back == null) continue;
            return new()
            {
                Key = "rule", Title = $"{Sayings.Says(r)}: {Small(First(r.Does))}", Right = r.Back ? "Then back" : r.Once ? "Once" : "Every time", Glyph = Glyphs.Spark, IconPath = icon, Verb = "Set",
                Run = () => { cfg.Rules.RemoveAll(o => o.Id == r.Id && o.On == r.On && o.Does.Equals(r.Does, StringComparison.OrdinalIgnoreCase)); cfg.Rules.Add(r); cfg.Save(); Mind(); return true; }
            };
        }
        return null;
    }

    readonly DispatcherTimer minding = new() { Interval = TimeSpan.FromSeconds(5) };
    readonly Dictionary<string, bool> onBefore = []; // what was open or connected the last time it looked
    readonly Dictionary<Rule, string> backs = [];
    bool minds;

    /// Keeps an eye on what the rules are about. Without rules there's nothing to do, and it doesn't.
    void Mind()
    {
        if (!minds) { minds = true; minding.Tick += (_, _) => LookAtRules(); Wants.Moved += () => { if (cfg.Rules.Count > 0) Motion.Soon(LookAtRules, 400); }; }
        if (cfg.Rules.Count == 0) { minding.Stop(); onBefore.Clear(); return; }
        minding.Start();
        LookAtRules();
    }

    bool lookingAtRules;
    void LookAtRules()
    {
        if (lookingAtRules || apps.Count == 0 || cfg.Rules.Count == 0) return;
        lookingAtRules = true;
        var (rules, known) = (cfg.Rules.ToList(), apps);
        InBackground(() =>
        {
            var all = OpenWindows.All();
            var sounds = rules.Any(r => r.On is "plug" or "unplug") ? Audio.Outputs() : [];
            return rules.Select(r => r.Id).Distinct().ToDictionary(id => id, id => id == AnyGame ? all.Any(IsGame) : known.FirstOrDefault(a => a.Id == id) is { } app ? all.Any(w => OpenWindows.Belongs(w, app)) : sounds.Any(o => o.Id == id));
        }, now =>
        {
            lookingAtRules = false;
            foreach (var (id, on) in now)
            {
                bool first = !onBefore.TryGetValue(id, out bool was);
                onBefore[id] = on;
                if (first || was == on) continue;
                foreach (var r in cfg.Rules.Where(r => r.Id == id).ToList())
                    if (r.On is "open" or "plug" == on) Fire(r, r.Does);
                    else if (r.Back && backs.Remove(r, out var back)) Fire(r, back);
            }
        });
    }

    void Fire(Rule r, string does)
    {
        if (r.Once) { cfg.Rules.Remove(r); cfg.Save(); }
        if (Phrases.Remind(does, DateTime.Now) is { when.At: null } note) { Notice.Show(note.about == "" ? "Reminder" : note.about, $"{First(r.Name)} {r.On switch { "open" => "opened", "close" => "closed", "plug" => "connected", _ => "disconnected" }}"); return; }
        InBackground(() => (all: OpenWindows.All(), sounds: Audio.Outputs()), n =>
        {
            (windows, outputs) = (n.all, n.sounds);
            if (Act(does) is not { Run: { } run } it) { Log.Write("rule: can't do it now"); return; }
            string says = Deeds(it);
            if (r.Back && does == r.Does && it.Back?.Invoke() is { } back) backs[r] = back;
            run();
            if (!open && !Wants.FullScreen()) CaughtTab.Show(says, null, () => { Open(); Go(RulesPage); });
        });
    }

    IEnumerable<Item> RuleRows()
    {
        foreach (var r in cfg.Rules.ToList())
            yield return new()
            {
                Key = "rule:" + r.On + r.Id + r.Does, Title = $"{Sayings.Says(r)}: {Small(First(r.Does))}", Right = r.Back ? "Then back" : r.Once ? "Once" : "Every time", Glyph = Glyphs.Spark, IconPath = apps.FirstOrDefault(a => a.Id == r.Id)?.Path, Verb = "Remove", Confirm = "Press Enter again to remove it",
                Run = () => { cfg.Rules.Remove(r); backs.Remove(r); cfg.Save(); Mind(); Render(false); return false; }
            };
        bool first = true;
        foreach (var x in new[] { "volume 20 while steam is open", "mute when my headphones disconnect", "next time i open chrome remind me to check my mail" })
        {
            yield return new() { Key = "eg:" + x, Title = x, Glyph = Glyphs.Bulb, Heading = first ? "Say something like" : null, Verb = "Try it", Run = () => { Go(Home); box.Text = x; box.CaretIndex = x.Length; return false; } };
            first = false;
        }
    }

    // ---------- windows ----------
    static Item No(string title, string by = "") => new() { Key = "no", Title = title, By = by, Glyph = Glyphs.Windows, Verb = "" };

    OpenWindow? WindowOf(string name, List<OpenWindow>? among = null)
    {
        var windows = among ?? this.windows;
        if (name is "it" or "this" or "that" or "this window" or "this one") return windows.FirstOrDefault(w => w.Handle == before);
        return Named(name, true) is { } app ? windows.Where(w => OpenWindows.Belongs(w, app)).OrderByDescending(w => OpenWindows.LastInFront(w.Handle)).FirstOrDefault() : windows.FirstOrDefault(w => Search.Score(w.Title, name.ToLowerInvariant()) >= 600);
    }

    string Called(OpenWindow w) => apps.FirstOrDefault(a => OpenWindows.Belongs(w, a))?.Name ?? (w.App != "" ? w.App : w.Title);

    const string WindowsBack = "put the windows back";

    Item Moves(string title, List<OpenWindow> which, Action move, string verb = "Arrange") => new()
    {
        Key = "win:spots", Title = title, Right = "Action", Glyph = Glyphs.Tiles, Verb = verb, Back = () => WindowsBack,
        Run = () =>
        {
            for (int i = which.Count - 1; i >= 0; i--) OpenWindows.Focus(which[i].Handle);
            Dismiss(false);
            InBackground(() => { Layouts.Remember(which.Select(w => w.Handle)); move(); return which.Where(w => Native.Admins(w.Handle)).Select(Called).ToList(); }, stuck => { if (stuck.Count > 0) CaughtTab.Show($"{stuck[0]} runs as administrator, so it can't be moved", null, null); });
            return false;
        }
    };

    /// Which windows are where, as a scene: the apps open again, each in its place.
    Item KeepLayout(string name)
    {
        var mine = apps.Where(a => !a.Id.StartsWith(Steam.Run) && windows.Any(w => OpenWindows.Belongs(w, a))).ToList();
        string names = string.Join(", ", mine.Take(5).Select(a => a.Name)) + (mine.Count > 5 ? $" and {mine.Count - 5} more" : "");
        if (mine.Count == 0) return No("No windows are open", "Arrange some first");
        if (name == "") return new() { Key = "layout", Title = "Save this layout", By = names, Right = "Add a name, like as work", Glyph = Glyphs.Tiles, Verb = "" };
        name = First(name);
        var had = cfg.Scenes.FirstOrDefault(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        return new()
        {
            Key = "layout", Title = had == null ? $"Save this layout as “{name}”" : had.HasLayout ? $"Change the layout of “{had.Name}”" : $"Add this layout to “{had.Name}”", By = names, Glyph = Glyphs.Tiles, Verb = "Save",
            Run = () =>
            {
                InBackground(() => Layouts.Now(OpenWindows.All(), mine), places =>
                {
                    if (places.Count == 0) { CaughtTab.Show("Those windows are all minimized", null, null); return; }
                    var s = cfg.Scenes.FirstOrDefault(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                    if (s == null) cfg.Scenes.Add(s = new() { Name = name });
                    foreach (var a in s.Apps) a.Places = [];
                    foreach (var (id, where) in places)
                    {
                        var a = s.Apps.FirstOrDefault(a => a.Id == id);
                        if (a == null) s.Apps.Add(a = new() { Id = id, Name = mine.First(x => x.Id == id).Name });
                        a.Places = where;
                    }
                    cfg.Save();
                    CaughtTab.Show($"Saved. Type “{s.Name.ToLowerInvariant()}” to get it back", null, () => { Open(); Go(Scenes); });
                });
                return true;
            }
        };
    }

    List<Item> Arranged(string text)
    {
        if (Sayings.Layout(text) is { } called) return [KeepLayout(called)];
        if (text.Trim().Equals(WindowsBack, StringComparison.OrdinalIgnoreCase)) return Layouts.CanGoBack ? [Do("Put the windows back", Glyphs.Tiles, () => InBackground(() => { Layouts.GoBack(); return true; }, _ => { }), "Put back", () => WindowsBack)] : [];
        if (Regex.Match(text.Trim(), "^(?:(?:open|start|use|restore|go to|switch to|load|bring back|get) )?(?:the |my )?(?<n>.+?) (?:window )?layout$", RegexOptions.IgnoreCase) is { Success: true } l && cfg.Scenes.FirstOrDefault(s => s.Name.Equals(l.Groups["n"].Value, StringComparison.OrdinalIgnoreCase)) is { } scene) return [SceneItem(scene)];
        if (Sayings.Windows(text) is not { } x) return [];
        Item W(string title, Func<bool> run, string verb = "Do it", string? icon = null) => new() { Key = "win:" + x.deed, Title = title, Right = "Action", Glyph = Glyphs.Windows, IconPath = icon, Verb = verb, Run = run };
        if (x.deed == "down") { var it = W("Minimize everything", () => { Dismiss(false); InBackground(() => Others.All(false), _ => { }); return false; }, "Minimize"); it.Back = () => "restore everything"; return [it]; }
        if (x.deed == "up") return [W("Bring the windows back", () => { Dismiss(false); InBackground(() => Others.All(true), _ => { }); return false; }, "Bring back")];
        if (x.deed == "spots")
        {
            var all = new List<(OpenWindow w, string spot)>();
            foreach (var n in x.names)
            {
                var (name, spot) = (n[..n.LastIndexOf('=')], n[(n.LastIndexOf('=') + 1)..]);
                if (windows.Where(w => all.All(o => o.w.Handle != w.Handle)).ToList() is var left && WindowOf(name, left) is { } w) all.Add((w, spot));
                else return Named(name) is { } app ? [No(app.Name + (all.Any(o => OpenWindows.Belongs(o.w, app)) ? " has no other window" : " isn't open"), "Open it first, then say this again"), AppItem(app)] : [];
            }
            string At(string spot) => spot is "middle" ? "in the middle" : "in the " + spot;
            return [Moves(all.Count == 1 ? $"Put {Called(all[0].w)} {At(all[0].spot)}" : string.Join(", ", all.Select(a => $"{Called(a.w)} {a.spot}")), all.Select(a => a.w).ToList(), () => { foreach (var (w, spot) in Enumerable.Reverse(all)) Layouts.Put(w.Handle, spot); }, all.Count == 1 ? "Move" : "Arrange")];
        }
        if (x.deed == "pair")
        {
            var (a, b) = (WindowOf(x.names[0]), WindowOf(x.names[1]));
            if (a == null || b == null)
            {
                string missing = x.names[a == null ? 0 : 1];
                return Named(missing) is { } app ? [No(app.Name + " isn't open", "Open it first, then say this again"), AppItem(app)] : [];
            }
            return a.Handle == b.Handle ? [] : [Moves($"Put {Called(a)} left and {Called(b)} right", [a, b], () => { Layouts.Put(b.Handle, "right"); Layouts.Put(a.Handle, "left"); })];
        }
        if (x.deed is "left" or "right" or "max" or "min" or "other")
        {
            if (WindowOf(x.names[0]) is not { } w) return Named(x.names[0]) is { } app && x.deed != "min" ? [No(app.Name + " isn't open"), AppItem(app)] : [];
            string name = Called(w);
            if (x.deed is "left" or "right") return [Moves($"Put {name} on the {x.deed}", [w], () => Layouts.Put(w.Handle, x.deed), "Move")];
            Item it = x.deed switch
            {
                "max" => W("Maximize " + name, () => Put(w, "max"), "Maximize", w.Path), "min" => W("Minimize " + name, () => Put(w, "min"), "Minimize", w.Path),
                _ => W($"Move {name} to the other screen", () => Put(w, "other"), "Move", w.Path)
            };
            it.Back = () => x.deed == "min" ? null : WindowsBack;
            return [it];
        }
        // Quitting a lot at once
        List<OpenWindow> going;
        if (x.deed == "each")
        {
            string kind = x.names[0].ToLowerInvariant();
            going = kind is "browser" or "browsers" ? windows.Where(Others.Browser).ToList() : kind is "game" or "games" ? windows.Where(IsGame).ToList() : kind is "folder" or "folders" or "explorer" ? windows.Where(w => OpenWindows.IsFolder(w.Handle)).ToList()
                : Named(kind, true) is { } app ? windows.Where(w => OpenWindows.Belongs(w, app)).ToList() : [];
            if (going.Count == 0) return kind is "browser" or "browsers" or "game" or "games" or "folder" or "folders" ? [No($"No {kind.TrimEnd('s')} is open")] : [];
        }
        else
        {
            var keep = new List<AppEntry>();
            foreach (var n in x.names) if (Named(n, true) is { } app) keep.Add(app); else return [No($"Which app is “{n}”?", "Nothing is closed until that's clear")];
            going = windows.Where(w => !keep.Any(k => OpenWindows.Belongs(w, k))).ToList();
            if (going.Count == 0) return [No("Nothing else is open")];
            x.names = keep.Select(k => k.Name).ToArray();
        }
        var groups = going.GroupBy(Called).ToList();
        string names = string.Join(", ", groups.Take(4).Select(g => g.Key)) + (groups.Count > 4 ? $" and {groups.Count - 4} more" : "");
        var quit = W(x.deed == "each" ? "Quit " + names : $"Quit {(groups.Count == 1 ? "1 app" : groups.Count + " apps")}{(x.names.Length > 0 ? ", keep " + string.Join(" and ", x.names) : "")}", () => { foreach (var g in groups) QuitApp(g.Key, g.ToList()); return false; }, "Quit");
        if (x.deed == "all") quit.By = names;
        if (groups.Count > 1) quit.Confirm = "Press Enter again to quit them";
        return [quit];

        bool Put(OpenWindow w, string how)
        {
            Dismiss(false);
            if (how != "min") OpenWindows.Focus(w.Handle);
            InBackground(() => { if (how != "min") Layouts.Remember([w.Handle]); return Others.Place(w.Handle, how); }, ok => { if (!ok) CaughtTab.Show("There's only one screen", null, null); });
            return false;
        }
    }

    // ---------- files, by when and what ----------
    string filesAsked = "";
    List<(FileEntry file, DateTime at)>? filesFound;

    /// Rows for "the pdf I downloaded yesterday". Null when it isn't about files.
    List<Item>? FilesFrom(string text)
    {
        if (text.Length < 8 || Sayings.Files(text, DateTime.Now) is not { } ask) return null;
        string key = text.ToLowerInvariant();
        if (filesAsked != key)
        {
            (filesAsked, filesFound) = (key, null);
            var (pictures, videos) = (Shelves.Pictures(cfg), Shelves.Videos(cfg));
            Motion.Soon(() =>
            {
                if (filesAsked != key) return; // typed on
                InBackground(() => Shelves.Find(ask, pictures, videos, () => filesAsked != key), f => { if (filesAsked != key) return; filesFound = f; Refresh(Query != ""); });
            }, 180);
        }
        if (filesFound == null) return ask.Sure ? [new() { Key = "pc:files", Title = "Looking through your files", Glyph = Glyphs.File, Verb = "" }] : null;
        if (filesFound.Count == 0) return ask.Sure ? [new() { Key = "pc:files", Title = "Found no " + Sayings.Describe(ask), Glyph = Glyphs.File, Verb = "" }] : null;
        return filesFound.Take(7).Select(f =>
        {
            var it = FileItem(f.file);
            string day = f.at.Date == DateTime.Today ? "" : f.at.Date == DateTime.Today.AddDays(-1) ? "Yesterday, " : f.at.ToString(f.at.Year == DateTime.Today.Year ? "MMM d, " : "MMM d, yyyy, ");
            (it.By, it.Right) = (it.Right, day + f.at.ToShortTimeString());
            return it;
        }).ToList();
    }

    // ---------- more it can answer ----------
    IEnumerable<Item> MoreAnswers(string text)
    {
        string q = Wishes.Loosen(text).ToLowerInvariant().TrimEnd('?', ' ');
        bool Is(string pattern) => Regex.IsMatch(q, pattern, RegexOptions.CultureInvariant);
        var now = DateTime.Now;
        Item Fact(string title, string by, string glyph, string right = "This PC") => new() { Key = "pc", Title = title, By = by, Right = right, Glyph = glyph, Verb = "Copy", Run = () => Copy(title) };
        var sky = WeatherRows(text).ToList();
        if (sky.Count > 0) { foreach (var i in sky) yield return i; yield break; }
        if (Sayings.Until(q, now) is { } u) yield return Fact(Timers.Words(TimeSpan.FromMinutes(Math.Max(1, Math.Ceiling(u.left.TotalMinutes)))), "Until " + Phrases.Say(u.at, now).Replace("at ", ""), Glyphs.Clock, "Time");
        else if (Is(@"^what(?:'s|s| is)? (?:the |today's |todays )?date(?: today| is it)?$|^what(?:'s|s| is) today$|^what day is (?:it|today)(?: today)?$|^today's date$")) yield return Fact(now.ToString("dddd, MMMM d, yyyy"), "", Glyphs.Clock, "Today");
        else if (Is(@"^what time is it(?: now)?$|^what(?:'s|s| is) the time$")) yield return Fact(now.ToShortTimeString(), "", Glyphs.Clock, "Now");
        else if (Is(@"^what(?:'s|s| is) (?:my|the) (?:local )?ip(?: address)?$|^my ip(?: address)?$") && Address() is { } ip) yield return Fact(ip, "On your own network", Glyphs.Web);
        else if (Is(@"^(?:what(?:'s|s| is) (?:my |the )?(?:pc's |computer's )?volume(?: at| set to| level)?|how loud is (?:it|my (?:pc|computer)|this)|what volume (?:is it|am i) (?:at|on))$") && VolumeItem() is { } loud) yield return loud;
        else if (Is(@"^(?:which|what) (?:speakers?|headphones|headset|sound output|output|device)\b.*\b(?:using|use|on|playing)\b|^where(?:'s|s| is) (?:my |the )?(?:sound|audio) (?:coming|playing|going)") && outputs.FirstOrDefault(o => o.Current) is { } o) { var it = Page(Sound, Glyphs.Outputs.FirstOrDefault(g => g.name == IconOf(o)).path ?? Glyphs.Output, "In use"); it.Title = NameOf(o); yield return it; }
        else if (cfg.KeepClips && Is(@"\b(?:i|did i)(?: just| last)? (?:copied|copy)\b|^what(?:'s|s| is) (?:on|in) (?:my |the )?clipboard$"))
        {
            // "before this" is the one before the last. "yesterday" and "from chrome" are read the way they are for files.
            string tail = Regex.Replace(q, @"^.*?\b(?:copied|copy|clipboard)\b", "");
            var ask = Sayings.Files("files" + (tail.Trim() == "" ? " today" : tail), now);
            if (tail.Trim() is "" or "earlier" or "before" or "last" or "before this" || tail.Contains("before") || q.Contains("previous")) ask = null;
            string app = ask == null && Regex.Match(tail, @"\bfrom (\w+)$") is { Success: true } f ? f.Groups[1].Value : "";
            var clips = Clips.All.Where(c => ask == null && (app == "" || c.App.Contains(app)) || ask != null && (ask.From == null || c.At >= ask.From && c.At < ask.To) && (ask.Words == "" || c.App.Contains(ask.Words.Replace(" ", "")) || c.Text.Contains(ask.Words, StringComparison.OrdinalIgnoreCase)))
                .OrderByDescending(c => c.At).Skip(Is(@"\bbefore\b|\bprevious\b|\bsecond\b") ? 1 : 0).Take(ask == null ? 4 : 7).ToList();
            foreach (var c in clips) { var it = ClipItem(c); (it.Key, it.TogglePin, it.Pinned, it.Verb, it.Run) = ("pc:" + it.Key, null, false, "Copy", () => CopyClip(c)); yield return it; }
            if (clips.Count > 0) { var all = Page(Clipboards, Glyphs.Clip, Clips.All.Count.ToString()); all.Gap = true; yield return all; }
            if (clips.Count == 0 && ask != null) { yield return new() { Key = "pc", Title = "Nothing copied then that's still kept", By = cfg.ClipDays == 0 ? "History only lasts until Winnow quits" : "", Glyph = Glyphs.Clip, Verb = "" }; yield break; }
            if (clips.Count == 0) yield return new() { Key = "pc", Title = "Nothing copied since Winnow started", Glyph = Glyphs.Clip, Verb = "" };
        }
        else if (Is(@"^(?:open|reopen|bring back|get back|restore|what(?:'s|s| was| is)?|which)\b.*\bi(?: just| last)? closed$|^what did i (?:just |last )?close$|^(?:reopen|open) (?:the )?last (?:closed )?(?:app|window|folder|one|thing)$"))
        {
            var rows = ClosedRows().Take(3).ToList();
            foreach (var r in rows) { r.Key = "pc:" + r.Key; yield return r; }
            if (rows.Count == 0) yield return new() { Key = "pc", Title = "Nothing closed since Winnow started", Glyph = Glyphs.Again, Verb = "" };
        }
        else if (Regex.Match(q, @"^is (?<a>.+?) (?:open|running|on|closed)(?: right now)?$") is { Success: true } m && Named(m.Groups["a"].Value, true) is { } app)
        {
            var w = windows.FirstOrDefault(x => OpenWindows.Belongs(x, app));
            var it = AppItem(app);
            (it.Key, it.Title, it.AppId, it.Learn, it.Right) = ("pc:" + app.Id, app.Name + (w != null ? " is open" : " has no window open"), null, null, "");
            yield return it;
        }
        else if (Is(@"^(?:what(?:'s|s| is| do i have| apps are) (?:open|running)(?: right now)?|what(?:'s| is) open)$")) yield return Page(Switcher, Glyphs.Windows, windows.Count.ToString());
        else if (Is(@"^(?:my |show (?:my )?|list (?:my )?|what(?:'s| are) my |what )?(?:timers?|reminders|alarms|upcoming reminders)(?: do i have| are set)?$") && cfg.Timers.Count > 0) foreach (var t in cfg.Timers) { var it = TimerItem(t); it.Key = "pc:" + it.Key; yield return it; }
    }

    static string? Address()
    {
        try { return NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback && n.GetIPProperties().GatewayAddresses.Count > 0).SelectMany(n => n.GetIPProperties().UnicastAddresses).FirstOrDefault(a => a.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)?.Address.ToString(); }
        catch (NetworkInformationException) { return null; }
    }

    // ---------- teaching ----------
    string teaching = "";

    Item TeachRow(string text) => new() { Key = "teach", Title = "Teach Winnow what this means", Glyph = Glyphs.Bulb, Gap = true, Verb = "Teach", Run = () => { Teach(text); return false; } };

    void Teach(string text)
    {
        missed = "";
        teaching = text.Trim();
        if (view != Home) Go(Home);
        box.Text = "";
        Render(true);
        Announce($"Type what {teaching} should do, then pick it");
    }

    /// While teaching, picking something remembers it instead of doing it.
    bool Learned(Item item)
    {
        if (teaching == "" || Query == "" || item.Key == "teach") return false;
        if (item.Key == "web" || item.Key.StartsWith("fall:")) { Say("Pick something Winnow can do"); return true; }
        string word = teaching.ToLowerInvariant();
        cfg.Taught[word] = new() { Phrase = Query, Pick = item.Key, Title = item.Title };
        cfg.Save();
        Misses.Remove(teaching);
        string old = teaching;
        teaching = "";
        box.Text = old;
        box.CaretIndex = old.Length;
        Say("Got it. This is what it does now");
        return true;
    }

    /// What was taught for exactly this, with the pick first.
    List<Item>? Taught(string q)
    {
        if (seeking || teaching != "" || !cfg.Taught.TryGetValue(q, out var t) || t.Phrase.Equals(q, StringComparison.OrdinalIgnoreCase)) return null;
        var all = Match(t.Phrase);
        int at = all.FindIndex(i => i.Key == t.Pick) is >= 0 and var k ? k : Math.Max(0, all.FindIndex(i => i.Title == t.Title));
        if (all.Count == 0) return null;
        var it = all[at];
        all.RemoveAt(at);
        (it.Heading, it.Gap) = (null, false);
        if (it.By == "") it.By = "As you taught it";
        all.Insert(0, it);
        missed = "";
        return all;
    }

    IEnumerable<Item> TaughtRows()
    {
        bool first = true;
        foreach (var (word, t) in cfg.Taught.ToList())
        {
            yield return new() { Key = "taught:" + word, Title = word, By = t.Phrase, Glyph = Glyphs.Bulb, Right = "Taught", Heading = first ? "What you taught it" : null, Verb = "Forget", Confirm = "Press Enter again to forget it", Run = () => { cfg.Taught.Remove(word); cfg.Save(); Render(false); return false; } };
            first = false;
        }
    }
}
