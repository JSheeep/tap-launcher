using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Winnow;

/// What you've done with one of Winnow's commands: a short name, keys of its own, or out of the results.
sealed class Way { public string Short { get; set; } = ""; public int Keys { get; set; } public bool Hidden { get; set; } }

/// Opening a command. It does its thing right away, goes to its page, or asks for your words in an empty box and answers while you type.
sealed partial class Launcher
{
    const string ShortName = "Short name";

    Way? WayOf(Can c) => cfg.Ways.GetValueOrDefault(c.Title);
    Way OwnWay(Can c) => OwnWay(c.Title);
    Way OwnWay(string key) => cfg.Ways.TryGetValue(key, out var w) ? w : cfg.Ways[key] = new();
    void KeepWays() { foreach (var t in cfg.Ways.Where(w => w.Value is { Short: "", Keys: 0, Hidden: false }).Select(w => w.Key).ToList()) cfg.Ways.Remove(t); cfg.Save(); }
    bool Shows(Can c) => Uses(c.Extra) && WayOf(c)?.Hidden != true;

    /// Typing is about a command that's open, so an answer that comes in later belongs on the screen as well.
    bool Live => Query != "" || view == Inside;

    Item CanItem(Can c)
    {
        int keys = CanKeys(c);
        bool hidden = WayOf(c)?.Hidden == true, waits = binding == "can:" + c.Title, needs = c.Does == "order" && keys == 0; // it's nothing without one
        return new()
        {
            Key = "can:" + c.Title, Learn = "can:" + c.Title, CanOf = c, Title = c.Title, Glyph = c.Glyph, By = WayOf(c)?.Short ?? "", Right = !Uses(c.Extra) ? c.Extra == "ai" ? "Needs a download" : "Off" : hidden ? "Hidden" : waits ? "Press the keys" : keys != 0 ? KeyName(keys) : needs ? "No shortcut yet" : "", Keys = !hidden && !waits && keys != 0 && Uses(c.Extra),
            Verb = needs ? "Set a shortcut" : c.Does == "" ? "Open" : c.Does.StartsWith("c:") ? "Start" : "Do it", Opens = c.Does == "" && keys == 0 && !hidden, More = CanMore(c), Run = () => Do(c)
        };
    }

    (string, Action)[] CanMore(Can c)
    {
        bool hidden = WayOf(c)?.Hidden == true;
        return
        [
            .. JobOf(c) is { } job ? JobMore(job) : [],
            (cfg.Pins?.Contains("can:" + c.Title) == true ? "Unpin" : "Pin", () => PinCan(c)),
            (CanKeys(c) != 0 ? "Change the shortcut" : "Set a shortcut", () => BindCan(c)),
            (WayOf(c)?.Short is { Length: > 0 } ? "Change the short name" : "Set a short name", () => { naming = (c.Title, c.Title, c.Ask != ""); Go(ShortName); box.Text = WayOf(c)?.Short ?? ""; box.SelectAll(); }),
            (hidden ? "Show in search" : "Hide from search", () => { OwnWay(c).Hidden = !hidden; KeepWays(); moved = true; Render(false); Say(hidden ? $"{c.Title} is back in search" : $"{c.Title} is hidden. Type ? to find it again"); }),
            ("About this command", () => Explain(c))
        ];
    }

    /// A row that leads to one of them, whatever made it, gets the same menu.
    void Belongs(Item i)
    {
        if (i.CanOf != null || Catalog.All.FirstOrDefault(c => c.Title == i.Title && (i.Key == c.Page || i.Key == c.Does)) is not { } c) return;
        i.CanOf = c;
        i.More ??= CanMore(c);
        if (i.By == "" && WayOf(c)?.Short is { Length: > 0 } s) i.By = s;
    }

    // ---------- a shortcut and a short name ----------
    (string key, string title, bool asks)? naming;

    /// The ones that had a shortcut already keep it where it was.
    static int KeyRowOf(Can c) => c.Title switch { "Screenshot" => 0, "Select text" => 1, "Record screen" => 2, "Clipboard history" => 4, "Game overlay" => 5, _ => -1 };
    int CanKeys(Can c) => KeyRowOf(c) is >= 0 and var i ? KeysFor(i) : WayOf(c)?.Keys ?? 0;

    void BindCan(Can c)
    {
        binding = KeyRowOf(c) is >= 0 and var i ? keyRows[i] : "can:" + c.Title;
        StopKeys();
        moved = true;
        Render(false);
        Say(""); Announce($"Press the keys for {c.Title}. Backspace for none, Escape to cancel");
    }

    /// Its keys were pressed somewhere else.
    void PressCan(Can c)
    {
        if (c.Does == "order") { if (!open) PasteInOrder(); return; }
        if (JobOf(c) is { } ai) { PressAi(ai); return; }
        if (c.Does == "say:undo" || c.Does == "dark")
        {
            if (open) { Do(c); return; }
            if (c.Does == "dark") { SetDark(!Config.WindowsIsDark); CaughtTab.Show("Dark mode is " + (Config.WindowsIsDark ? "on" : "off"), null, null); return; }
        }
        if (!open) Open(); else if (view != Home) Go(Home);
        if (Do(c)) Dismiss(false);
    }

    IEnumerable<Item> ShortDraft()
    {
        if (naming is not { } c) yield break;
        string t = box.Text.Trim().ToLowerInvariant();
        string now = cfg.Ways.GetValueOrDefault(c.key)?.Short ?? "";
        var other = t == "" ? null : cfg.Ways.Where(w => w.Key != c.key && w.Value.Short == t).Select(w => NameOfWay(w.Key)).FirstOrDefault() ?? cfg.Shortcuts.FirstOrDefault(s => s.Word == t)?.Name;
        if (t == "" && now == "") yield break;
        string title = t == "" ? $"Remove “{now}”" : t.Length > 20 ? "That's a bit long" : t.Contains(' ') ? "One word, without spaces" : other != null ? $"{other} already has that" : $"Save “{t}” for {c.title}";
        bool may = t == "" || t.Length <= 20 && !t.Contains(' ') && other == null;
        yield return new() { Key = "save", Title = title, Says = !may, Glyph = may ? Glyphs.Check : null, Verb = may ? t == "" ? "Remove" : "Save" : "", Run = !may ? null : () => { OwnWay(c.key).Short = t; KeepWays(); GoBack(); Say(t == "" ? "Removed" : c.asks ? $"Type “{t}” and your words" : $"Type “{t}” to open it"); return false; } };
    }

    /// A short name goes before anything else. With words after it, those go straight to the command.
    void ShortFirst(string text, List<Item> rows)
    {
        if (seeking || cfg.Ways.Count == 0) return;
        string q = text.Trim().ToLowerInvariant();
        foreach (var (title, way) in cfg.Ways)
        {
            if (way.Short != "" && q == way.Short && (title.StartsWith(OfApp) || IsThing(title)) && ThingItem(title) is { } mine)
            {
                rows.RemoveAll(r => r.Key == mine.Key || mine.Key.StartsWith("w:") && r.Key == mine.Key || r.Key == "make");
                foreach (var r in rows) r.Big = false;
                if (mine.By == "") mine.By = way.Short;
                rows.Insert(0, mine);
                missed = "";
                return;
            }
            if (way.Short == "" || Catalog.All.FirstOrDefault(c => c.Title == title) is not { } c) continue;
            List<Item> first = q == way.Short ? [CanItem(c)] : c.Ask != "" && q.StartsWith(way.Short + " ") ? Told(c, text.Trim()[(way.Short.Length + 1)..].Trim()).Take(4).ToList() : [];
            if (first.Count == 0) continue;
            rows.RemoveAll(r => first.Any(f => f.Key == r.Key || f.Title == r.Title));
            foreach (var r in rows) r.Big = false;
            rows.RemoveAll(r => r.Key == "make");
            rows.InsertRange(0, first);
            missed = "";
            return;
        }
    }

    // ---------- opening one ----------
    bool Do(Can c)
    {
        if (c.Extra == "ai" && !Uses("ai")) { Go(BrainPage); return false; }
        if (c.Extra == "scenes") { cfg.UseScenes = true; cfg.Save(); }
        if (!Uses(c.Extra)) { if (ExtensionOf(c) is { } x) { unfolded.Add(x.Name); Go(CommandTable); if (rows.FindIndex(r => r.Item.Key == "fold:" + x.Name) is >= 0 and var at) Pick(at); Say(Has(x) ? $"Turn on {x.Name} first" : $"{x.Name} isn't on this PC"); } else Go(ExtensionsPage); return false; }
        if (JobOf(c) is { } ai) return DoAi(ai);
        if (c.Ask != "") { EnterGuest(AskFor(c)); return false; }
        if (c.Page == AddLink) newLink = oldWord = named = "";
        if (c.Page != "") { Go(c.Page == Headlines && cfg.Feeds.Count == 0 ? Sources : c.Page); return false; }
        if (c.Does == "order") { if (CanKeys(c) == 0) BindCan(c); else { Dismiss(true); Motion.Soon(PasteInOrder, 140); } return false; }
        if (c.Does == "dark") { bool on = !Config.WindowsIsDark; SetDark(on); Say("Dark mode is " + (on ? "on" : "off")); return false; }
        if (c.Does == "say:undo")
        {
            if (TakenBack("undo", DateTime.Now).FirstOrDefault(i => i.Run != null) is not { } back) { Say("Nothing to undo"); return false; }
            bool close = back.Run!();
            if (!close) { Render(false); Say(back.Title); }
            return close;
        }
        return Catches().Select(x => x.item).FirstOrDefault(i => i.Key == c.Does) is { Run: { } go } ? go() : Catches().Select(x => x.item).FirstOrDefault(i => i.Key == "c:stop")?.Run?.Invoke() ?? false;
    }

    Guest AskFor(Can c, AppEntry? app = null)
    {
        app ??= AppOf(c);
        string asks = c.Title == "Add task" && cfg.TodoistKey == "" ? "Paste your Todoist API key" : c.Ask;
        return new(c.Group == "Browsers" && app != null ? "Search in " + app.Name : c.Title, "Type here", asks, app, c.Glyph, t => Told(c, t, app)) { Of = c, Bare = true };
    }

    /// What one of the apps has to say to these words.
    IEnumerable<Item> InApp(Can c, string t, AppEntry? app) => ExtensionOf(c)?.Inside is { } i && app != null ? i.deeds(app, t) : [];

    Item Example(string t, bool first) => new() { Key = "eg:" + t, Title = t, Glyph = Glyphs.Play, Heading = first ? "Try" : null, Verb = "Try it", Run = () => { box.Text = t; box.CaretIndex = t.Length; return false; } };
    static Item Nothing(string title, string by = "") => new() { Key = "none", Title = title, By = by, Glyph = Glyphs.Info, Verb = "" };

    /// What the results for a sentence have to say about this, without apps, files and the web.
    List<Item> Heard(string text, params string[] kinds)
    {
        var all = Results(text).Where(i => kinds.Any(k => i.Key == k || k.EndsWith(':') && i.Key.StartsWith(k))).ToList();
        missed = "";
        return all;
    }

    List<Item> FirstHeard(string[] ways, params string[] kinds) => ways.Select(w => Heard(w, kinds)).FirstOrDefault(r => r.Any(i => i.Run != null)) ?? [];

    IEnumerable<Item> Told(Can c, string t, AppEntry? app = null)
    {
        var rows = (t == "" ? Before(c, app) : Answer(c, t, app)).ToList();
        if (t == "" && !(c.Title == "Add task" && cfg.TodoistKey == "")) rows.AddRange(c.Eg.Select((e, i) => Example(e, i == 0)));
        else if (rows.Count == 0) rows.Add(Nothing(c.Eg.Length > 0 ? $"Say it like “{c.Eg[0]}”" : "Nothing like that"));
        return rows;
    }

    // ---------- before you've typed ----------
    readonly List<(string asked, string answer)> sums = []; // since Winnow started
    void Worked(string asked, string answer)
    {
        if (asked == "" || asked == answer) return;
        sums.RemoveAll(s => s.asked == asked);
        sums.Insert(0, (asked, answer));
        if (sums.Count > 5) sums.RemoveAt(5);
    }

    IEnumerable<Item> SumsBefore(string but)
    {
        bool first = true;
        foreach (var (asked, answer) in sums.Where(s => s.asked != but))
        {
            yield return new() { Key = "sum:" + asked, Title = answer, By = asked, Glyph = Glyphs.Calc, Heading = first ? "Before" : null, Verb = "Copy", Run = () => Copy(answer.Replace(",", "").Replace("$", "")) };
            first = false;
        }
    }

    IEnumerable<Item> Before(Can c, AppEntry? app)
    {
        if (JobOf(c) is { } ai) return Uses("ai") ? JobRows(ai, "") : [Nothing("Needs a download first", "AI on this PC")];
        switch (c.Title)
        {
            case "Calculate": return SumsBefore("");
            case "Translate": return Translation.Have.Count > 0 ? [UsualLanguage()] : Translation.Basic.Select(code => LanguageRow(code, "Get " + Translation.NameOf(code))).Append(Page(Languages, Glyphs.Swap, ""));
            case "Weather": return WeatherRows("weather").Append(CityRow());
            case "Timer": return cfg.Timers.Select((x, i) => { var it = TimerItem(x); if (i == 0) it.Heading = "Running"; return it; });
            case "Eject drive": FindDrives(); return drives.Count > 0 ? drives.Select(DriveItem) : [Nothing("There's no drive to unplug")];
            case "Shut down later": return cfg.Timers.Where(x => Phrases.Powers.Contains(x.Does)).Select(TimerItem).Concat(new[] { "30 min", "1 hour", "2 hours" }.SelectMany(w => Heard("shut down in " + w, "later")));
            case "Windows settings": return WindowsSettings("");
            case "Move window": return ToMove("");
            case "Find files": LookLately(); return lately.Select((f, i) => { var it = FileItem(f); if (i == 0) it.Heading = "Recent"; return it; });
            case "Search a site": return Sites("");
            case "Ask Claude": return AskClaude("");
            case "Frame cap": return ToApps("fps cap");
            case "Control OBS": return InObs("");
            default: return InApp(c, "", app);
        }
    }

    Item CityRow() { var p = Page(CityPage, Weather.Glyph(2), cfg.City?.Name ?? "Not set"); p.Title = "City"; p.Gap = true; return p; }

    // ---------- while you type ----------
    IEnumerable<Item> Answer(Can c, string t, AppEntry? app)
    {
        if (JobOf(c) is { } ai) return Uses("ai") ? JobRows(ai, t) : [Nothing("Needs a download first", "AI on this PC")];
        switch (c.Title)
        {
            case "Calculate":
                var sum = Heard(t, "calc", "unit");
                return sum.Count == 0 ? [] : sum.Concat(SumsBefore(t));
            case "Convert": return Heard(t, "unit");
            case "Translate": return Translating(t);
            case "Weather":
                return FirstWeather(Regex.IsMatch(t, @"^(?:today|tonight|tomorrow|this|next|on |mon|tue|wed|thu|fri|sat|sun)", RegexOptions.IgnoreCase) ? ["weather " + t, "weather in " + t] : ["weather in " + t, t]);
            case "Timer": return FirstHeard(AsTimer(t), "timer", "remind", "every", "later");
            case "Time zones": return FirstHeard(t.Any(char.IsDigit) ? [t] : ["time in " + t, t], "unit", "pc");
            case "Count days": return FirstHeard([t, "days until " + t, t + " from today"], "unit", "pc");
            case "Eject drive": FindDrives(); return drives.Where(d => Search.Score(d.Name, t.ToLowerInvariant()) > 0 || d.Letter.StartsWith(t, StringComparison.OrdinalIgnoreCase)).Select(DriveItem);
            case "Shut down later": return FirstHeard(Regex.IsMatch(t, "^(?:shut|turn|restart|reboot|sleep|sign|log|lock|power)", RegexOptions.IgnoreCase) ? [t] : ["shut down in " + t, "shut down at " + t, "shut down " + t], "later", "every");
            case "Windows settings": return WindowsSettings(t.ToLowerInvariant());
            case "Move window": return ToMove(t);
            case "Find files": return LookFor(t);
            case "Search a site": return Sites(t);
            case "Ask Claude": return AskClaude(t);
            case "Frame cap": return ToApps("cap " + t);
            case "Control OBS": return InObs(t);
            default: return InApp(c, t, app);
        }
    }

    List<Item> FirstWeather(string[] ways) => ways.Select(w => WeatherRows(w).ToList()).FirstOrDefault(r => r.Count > 0) ?? [];

    /// "10m tea", "5pm call mom" and "call mom at 5pm" all work.
    internal static string[] AsTimer(string t)
    {
        if (Timers.Read("timer " + t) is { } r && r.length > TimeSpan.Zero && !Regex.IsMatch(t, @"^\d{1,2}(?::\d\d)?\s*[ap]\.?m|^\d{1,2}:\d\d\s", RegexOptions.IgnoreCase)) return ["timer " + t];
        if (Regex.Match(t, @"^(?:at )?(?<w>\d{1,2}(?::\d\d)?\s*(?:[ap]\.?m\.?)?|noon|midnight)(?:\s+(?:to )?(?<a>\S.*))?$", RegexOptions.IgnoreCase) is { Success: true } m)
            return m.Groups["a"].Success ? [$"remind me to {m.Groups["a"].Value} at {m.Groups["w"].Value}"] : ["timer until " + m.Groups["w"].Value];
        if (Regex.Match(t, @"^(?<w>every .+? at \d{1,2}(?::\d\d)?\s*(?:[ap]\.?m\.?)?)\s+(?:to )?(?<a>\S.*)$", RegexOptions.IgnoreCase) is { Success: true } e) return [$"remind me {e.Groups["w"].Value} to {e.Groups["a"].Value}"];
        return [t, "remind me to " + t, "remind me " + t, "timer " + t];
    }

    IEnumerable<Item> Translating(string t)
    {
        var r = Translation.Guess(t);
        foreach (var i in Translated(r)) yield return i;
        if (r.Missing is not { Count: 0 }) yield break;
        if (said.words == r.Words && said.code == r.Code && said.answer is { Length: > 0 } back) yield return new() { Key = "translate:back", Title = "Translate it back", Glyph = Glyphs.Again, Gap = true, Verb = "Translate", Run = () => { box.Text = back; box.CaretIndex = back.Length; return false; } };
        if (r.From == "en" && Translation.Have.Count > 1) yield return UsualLanguage();
    }

    static IEnumerable<Item> WindowsSettings(string q)
    {
        var all = Search.Settings.Select(s => (s.name, run: "ms-settings:" + s.uri, s.words, glyph: Search.GlyphOf(s.uri))).Concat(Search.Deep.Select(d => (d.name, run: d.run.Contains('.') ? d.run : "ms-settings:" + d.run, d.words, glyph: d.run.Contains('.') ? Glyphs.Gear : Search.GlyphOf(d.run))));
        return all.Select(s => (s, n: q == "" ? 1 : Search.Words(s.name, s.words, q))).Where(x => x.n > 0).OrderByDescending(x => x.n).Select(x => new Item
        {
            Key = "s:" + x.s.run + x.s.name, Title = x.s.name, Glyph = x.s.glyph,
            Run = () => { var p = x.s.run.Split(' ', 2); return Shell.Open(p[0], false, p.Length > 1 ? p[1] : ""); }
        });
    }

    IEnumerable<Item> Sites(string t)
    {
        foreach (var s in cfg.Shortcuts.Where(s => s.Link.Contains("%s") && Own.Kind(s.Link) == "web"))
        {
            if (t != "") { yield return LinkItem(s, t); continue; }
            yield return new() { Key = "site:" + s.Word, Title = s.Name, Right = s.Word, Glyph = Glyphs.Web, Opens = true, Verb = "Search", Run = () => { if (GuestOf(s) is { } g) EnterGuest(g); return false; } };
        }
    }

    // ---------- files ----------
    List<FileEntry> lately = [], sought = [];
    string soughtFor = "";
    long latelyAt = -100_000;

    void LookLately()
    {
        if (Environment.TickCount64 - latelyAt < 15_000) return;
        latelyAt = Environment.TickCount64;
        InBackground(() => Shell.Recent(12), r => { lately = r; Refresh(view == Inside); });
    }

    IEnumerable<Item> LookFor(string t)
    {
        foreach (string way in new[] { t, "files " + t })
            if (FilesFrom(way) is { Count: > 0 } dated) return dated;
        string q = t.ToLowerInvariant();
        if (q.Length < 2) return [Nothing("Keep typing")];
        if (soughtFor == q) return sought.Count == 0 ? [Nothing("No file with that name")] : sought.Select(FileItem);
        int id = ++searchId;
        Motion.Soon(() =>
        {
            if (id != searchId) return;
            InBackground(() => Shell.Files(q, 20, () => id != System.Threading.Volatile.Read(ref searchId), cfg.FileReach == 3 ? 3 : 2), f => { if (id != searchId) return; (sought, soughtFor) = (f, q); Refresh(view == Inside); });
        }, 120);
        return sought.Where(f => f.Name.Contains(q, StringComparison.OrdinalIgnoreCase)).Select(FileItem).DefaultIfEmpty(Nothing("Looking"));
    }

    // ---------- moving a window ----------
    IEnumerable<Item> ToMove(string t)
    {
        if (t != "")
        {
            var said = Arranged(t).Where(i => i.Run != null).ToList();
            if (said.Count == 0) said = Arranged("put " + t).Where(i => i.Run != null && i.AppId == null).ToList();
            foreach (var i in said) yield return i;
            if (said.Count > 0) yield break;
        }
        string q = t.ToLowerInvariant();
        bool any = false;
        foreach (var w in windows.Where(w => q == "" || Search.Score(w.Title, q) > 0 || Search.Score(w.App, q) > 0))
        {
            any = true;
            yield return new() { Key = "move:" + w.Handle, Title = w.Title, Right = w.App, Glyph = Glyphs.Windows, IconPath = w.Path == "" ? null : w.Path, Opens = true, Verb = "Choose", Run = () => { PickSpot(w); return false; } };
        }
        if (!any) yield return Nothing(t == "" ? "No windows are open" : "No window like that");
    }

    void PickSpot(OpenWindow w) => EnterGuest(new(Called(w), "", "Pick a spot, or type it", apps.FirstOrDefault(a => OpenWindows.Belongs(w, a)), Glyphs.Tiles, t => Spots(w, t.ToLowerInvariant())) { Bare = true });

    static readonly (string name, string spot, double l, double t, double r, double b)[] spotRows =
    [
        ("Left half", "left", 0, 0, .5, 1), ("Right half", "right", .5, 0, 1, 1), ("Top half", "top", 0, 0, 1, .5), ("Bottom half", "bottom", 0, .5, 1, 1), ("Fill the screen", "max", 0, 0, 1, 1),
        ("Top left", "top left", 0, 0, .5, .5), ("Top right", "top right", .5, 0, 1, .5), ("Bottom left", "bottom left", 0, .5, .5, 1), ("Bottom right", "bottom right", .5, .5, 1, 1), ("Middle", "middle", .2, .1, .8, .9),
        ("Left third", "left third", 0, 0, 1 / 3.0, 1), ("Middle third", "middle third", 1 / 3.0, 0, 2 / 3.0, 1), ("Right third", "right third", 2 / 3.0, 0, 1, 1), ("Left two thirds", "left two thirds", 0, 0, 2 / 3.0, 1), ("Right two thirds", "right two thirds", 1 / 3.0, 0, 1, 1)
    ];

    IEnumerable<Item> Spots(OpenWindow w, string q)
    {
        foreach (var s in spotRows.Where(s => q == "" || Search.Score(s.name, q) > 0))
            yield return new()
            {
                Key = "spot:" + s.spot, Title = s.name, Cell = true, Verb = "Move", Picture = () => SpotFace(s.name, s.l, s.t, s.r, s.b),
                Run = () =>
                {
                    if (!Native.IsWindow(w.Handle)) { Say("That window is gone"); return false; }
                    if (s.spot != "max") return Moves("", [w], () => Layouts.Put(w.Handle, s.spot)).Run!();
                    Dismiss(false);
                    OpenWindows.Focus(w.Handle);
                    InBackground(() => { Layouts.Remember([w.Handle]); return Others.Place(w.Handle, "max"); }, _ => { });
                    return false;
                }
            };
        if (q != "" && !spotRows.Any(s => Search.Score(s.name, q) > 0)) yield return Nothing("No spot like that", "Like top right, or left third");
    }

    /// A small screen with that part filled in.
    FrameworkElement SpotFace(string name, double l, double t, double r, double b)
    {
        const double wide = 46, tall = 28;
        var part = new Border { CornerRadius = new CornerRadius(1.5), Width = Math.Round((r - l) * wide), Height = Math.Round((b - t) * tall), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(Math.Round(l * wide), Math.Round(t * tall), 0, 0), Opacity = 0.85 };
        part.SetResourceReference(Border.BackgroundProperty, "Text");
        var edge = new Border { CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1.5), Opacity = 0.45 };
        edge.SetResourceReference(Border.BorderBrushProperty, "Text");
        var label = Text(name, 12, "Mut");
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.Margin = new Thickness(0, 7, 0, 0);
        return new StackPanel { Children = { new Grid { Width = wide + 6, Height = tall + 6, HorizontalAlignment = HorizontalAlignment.Center, Children = { edge, new Grid { Margin = new Thickness(3), Children = { part } } } }, label } };
    }

    /// "spotify top right", without put or move. Only for an app that's open and called that.
    string? Bare(string text)
    {
        if (!Regex.IsMatch(text, @"\b(?:left|right|top|bottom|third|middle|cent(?:er|re))\b", RegexOptions.IgnoreCase) || Regex.IsMatch(text, @"^\s*(?:put|move|snap|place|have|arrange|dock|stick|send)\b", RegexOptions.IgnoreCase)) return null;
        if (Sayings.Windows("put " + text) is not { } x || x.deed is not ("spots" or "left" or "right") || x.names.Length != 1) return null;
        string name = x.names[0].Split('=')[0];
        return name.Length > 1 && Named(name, true) is { } app && Search.Score(app.Name, name.ToLowerInvariant()) >= 600 && windows.Any(w => OpenWindows.Belongs(w, app)) ? "put " + text : null;
    }

    // ---------- the second thing a row can do ----------
    (string verb, Func<bool> run)? Second(Item i)
    {
        if (i.Run == null || i.Confirm != null) return null;
        if (i.ClipOf != null && i.More?.FirstOrDefault(m => m.text is "Open the link" or "Write to them" or "Show in folder") is { text: not null } go) return (go.text, () => { go.run(); return false; });
        if (OfShots && picked.Count > 0) return null;
        if (OfShots && i.More?.FirstOrDefault(m => m.text is "Copy the words" or "Open") is { text: not null } words) return (words.text, () => { words.run(); return false; });
        if (i.FilePath is { } f) return ("Show in folder", () => { Shell.Reveal(f); return true; });
        if (i.More?.FirstOrDefault(m => m.text == NewWindow) is { text: not null } more) return (NewWindow, () => { more.run(); return false; });
        if (i.Verb == "Paste" && i.More?.FirstOrDefault(m => m.text == "Copy") is { text: not null } copy) return ("Copy", () => { copy.run(); return false; });
        // What's copied can go right where you were as well.
        if (i.Verb == "Copy" && (i.Key is "calc" or "unit" or "pc" || i.Key.StartsWith("sum:") || i.Key.StartsWith("wx:"))) return ("Paste", () => { if (i.Run()) PasteNow(); return false; });
        return null;
    }

    // ---------- what you typed before ----------
    readonly List<string> typedBefore = [];
    int recalled = -1;

    void Typed(string text)
    {
        recalled = -1;
        if (text.Length < 2 || text == taken) return;
        typedBefore.RemoveAll(t => t.Equals(text, StringComparison.OrdinalIgnoreCase));
        typedBefore.Insert(0, text);
        if (typedBefore.Count > 20) typedBefore.RemoveAt(20);
    }

    void Recall(int by)
    {
        if (typedBefore.Count == 0) { Say("Nothing typed yet"); return; }
        int to = Math.Clamp(recalled + by, -1, typedBefore.Count - 1);
        if (view != Home) Go(Home);
        box.Text = to < 0 ? "" : typedBefore[to];
        box.CaretIndex = box.Text.Length;
        recalled = to;
    }

    // ---------- coming back to it ----------
    long actedAt; // going to another window because of what you chose isn't clicking away
    (string view, string text, Guest? guest, string key, int row, bool expanded, bool list, double tall, double scrolled, string cameIn, long at)? left;

    /// Pages where the box holds something you're writing, not a search.
    bool Writing => view is Rename or SaveScene or AddWord or ShortName or AddLink or AddSnip or SnipWord or EditNote or NameClip or EditClip or SaysPage or MePage or AddFeed;

    /// When you close it in the middle of something, or click away from it. Once you've done what you came for, the next time is a clean start.
    void Keep4Later(bool byHand)
    {
        left = null;
        if (cfg.ComeBack <= 0 || binding != "" || card != null || view is Rename or SaveScene or AddWord or ShortName) return;
        if (!byHand && Environment.TickCount64 - actedAt <= 700) return;
        if (view == Home && box.Text == "" && !expanded) return;
        left = (view, box.Text, guest, selected < rows.Count && moved ? rows[selected].Item.Key : "", selected, expanded, wasList, BarOnly ? 0 : listTall, scroll.VerticalOffset, cameIn, Environment.TickCount64);
    }

    /// Things you look through: a file, a story, a link. The next one may be what you wanted, so the list is still there when you're back.
    bool Browsed(Item i) => i.FilePath != null || view == FolderPage || i.Key.StartsWith("news:") || i.Key.StartsWith("bm:");

    void Leave(bool giveFocusBack) { Keep4Later(true); Dismiss(giveFocusBack); }

    /// The same page at the same height, and how far down it was.
    double BackToIt()
    {
        if (left is not { } l) return 0;
        left = null;
        if (Environment.TickCount64 - l.at > cfg.ComeBack * 1000L) return 0;
        guest = l.guest;
        if (l.view != Home)
        {
            goingBack = true; // the page above it is still the same one
            Go(l.view);
            goingBack = false;
        }
        (wasList, expanded, cameIn) = (l.list, l.expanded, l.cameIn);
        if (l.text != "") box.Text = l.text; else if (l.view == Home) Render(true);
        settle.Stop(); // it had settled already
        (held, kept) = (Sifting ? l.tall : 0, l.tall);
        Fit();
        box.SelectAll(); // so typing something else starts over
        if (l.key != "") BackToRow(l.key, l.row, 6);
        return l.scrolled;
    }

    /// Some rows take a moment to be there again, like files. Not once you've gone on yourself.
    void BackToRow(string key, int row, int tries)
    {
        if (!open || moved) return;
        if (row < rows.Count && rows[row].Item.Key == key || (row = rows.FindIndex(r => r.Item.Key == key)) >= 0) { Pick(row); return; }
        if (OfShots && shotsLeft.Count > 0) { MoreShots(); BackToRow(key, row < 0 ? 0 : row, tries); return; } // further down
        string text = box.Text, at = view;
        if (tries > 0) Motion.Soon(() => { if (box.Text == text && view == at) BackToRow(key, row, tries - 1); }, 150);
    }

    // ---------- the numbers of Ctrl+1 to 9 ----------
    readonly List<(Grid on, Border badge)> numbers = [];

    void ShowNumbers(bool on)
    {
        if (!on) { foreach (var (g, b) in numbers) g.Children.Remove(b); numbers.Clear(); return; }
        if (numbers.Count > 0 || !BarOnly) return;
        var all = Slots();
        for (int i = 0; i < Math.Min(9, all.Count); i++)
        {
            if (!appButtons.TryGetValue(all[i].Key, out var b) || b.Content is not Grid face) continue;
            var n = Text((i + 1).ToString(), 10.5, "Bg");
            (n.FontWeight, n.HorizontalAlignment) = (FontWeights.SemiBold, HorizontalAlignment.Center);
            var badge = new Border { Width = 15, Height = 15, CornerRadius = new CornerRadius(4.5), Child = n, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, -4, 3), IsHitTestVisible = false };
            badge.SetResourceReference(Border.BackgroundProperty, "Text");
            face.Children.Add(badge);
            numbers.Add((face, badge));
        }
    }
}
