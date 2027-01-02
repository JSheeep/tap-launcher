using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Winnow;

/// Scenes in the launcher: starting them, putting things back, and saving how things are now.
sealed partial class Launcher
{
    const string Scenes = "Scenes", SaveScene = "Add scene", AddApp = "Add app";

    /// Something a scene could include.
    sealed class Part
    {
        public required string Key, Title;
        public string? Glyph, Icon, AppId;
        public bool On;
        public string[] Options = []; // what it can be set to, and which one it is now
        public int At;
        public required Action<Scene, int> Put;
    }

    const string LayoutPart = "Where the windows are";
    Dictionary<string, List<Place>> placed = []; // for the scene that's being saved
    List<Part> parts = [];
    string sceneName = "", sceneWas = ""; // being typed, and the one being edited
    (string name, int done, bool back)? running;

    /// Still on: started since the PC was, and nobody has changed its settings.
    bool IsOn(Scene s) => cfg.SceneOn == s.Name && cfg.SceneBack != null && s.HasSettings && cfg.SceneAt > DateTime.UtcNow.AddMilliseconds(-Environment.TickCount64) &&
        (s.Hdr == null || s.Hdr == hdr) && (s.Rate == null || s.Rate == rate) && (s.Dark == null || s.Dark == Config.WindowsIsDark) &&
        (s.Output == null || outputs.Any(o => o.Current && (o.Id == s.Output || o.Name == s.OutputName)));

    Item SceneItem(Scene s)
    {
        bool on = IsOn(s), busy = running?.name == s.Name;
        return new()
        {
            Key = "scene:" + s.Name, Learn = "scene:" + s.Name, Title = s.Name, Glyph = s.Glyph(), SceneOf = s, Right = view == Scenes ? "" : "Scene", By = busy ? running!.Value.back ? "Putting it back" : "Setting up" : on ? "On now" : "",
            ChipsDone = busy ? running!.Value.back ? 0 : running.Value.done : on ? int.MaxValue : 0, Verb = on ? "Put it back" : "Start", Back = on || !s.HasSettings && !s.HasLayout ? null : () => !s.HasLayout ? "put the scene back" : !s.HasSettings ? "put the windows back" : "put the scene back and put the windows back", Run = () => { if (on) PutBack(); else StartScene(s); return false; }
        };
    }

    Item NewSceneItem() => new() { Key = SaveScene, Learn = SaveScene, Title = SaveScene, Right = "How things are now", Glyph = Glyphs.Plus, Verb = "Next", Run = () => { DraftScene(null, false); return false; } };

    void StartScene(Scene s) => Apply(s, s.Name, false);

    void PutBack()
    {
        if (cfg.SceneBack is { } b) Apply(b, cfg.SceneOn, true);
    }

    void Apply(Scene s, string name, bool back)
    {
        if (running != null) return;
        if (trial is { } t) { t.card.Close(); trial = null; }
        running = (name, 0, back);
        Render(false);
        var (mon, known, older) = (monitor, apps, cfg.SceneBack);
        InBackground(() =>
        {
            Scene? before = null;
            var bad = new List<string>();
            try
            {
                if (!back) { var now = Scene.Now(mon); now.Does = Dispatcher.Invoke(() => s.Does.Select(d => Act(d)?.Back?.Invoke()).OfType<string>().ToList()); before = s.Before(now, older); }
                bad = s.Apply(mon, known, on => Dispatcher.Invoke(() => { Config.WindowsIsDark = on; ApplyTheme(); }), what => Dispatcher.Invoke(() => DoInScene(what)), n => Dispatcher.BeginInvoke(() => { if (running != null) running = (name, n, back); if (open) Render(false); }));
            }
            catch (Exception ex) { Log.Write("scene", ex); bad.Add("That didn't work"); }
            return (before, bad);
        }, r =>
        {
            running = null;
            if (back) (cfg.SceneOn, cfg.SceneBack) = ("", null);
            else if (r.before != null) (cfg.SceneOn, cfg.SceneBack, cfg.SceneAt) = (name, r.before, DateTime.UtcNow);
            cfg.Save();
            string problem = string.Join("  ", r.bad.Select(b => r.bad.Count > 1 && !b.EndsWith("?") ? b + "." : b));
            if (problem != "")
            {
                Log.Write($"scene {name}: {problem}");
                if (!open) { Notice.Ask(name, _ => problem, 10, () => { }, ("OK", null)); return; }
                LoadState();
                Render(false);
                Say(problem);
                return;
            }
            if (!open) return;
            Announce(back ? "Put back" : name + " is on");
            LoadState();
            Render(false);
            Motion.Soon(() => { if (open && running == null) Dismiss(true); }, 650); // long enough to see it's done
        });
    }

    /// One sentence of a scene. Says what went wrong.
    string? DoInScene(string what)
    {
        if (Act(what) is not { Run: { } run }) return $"Couldn't do “{what}”";
        string was = notice;
        notice = "";
        run();
        string wrong = notice; // the row said why
        notice = was;
        return wrong == "" ? null : wrong;
    }

    // ---------- saving one ----------
    /// Fresh: with how things are now, instead of what the scene has saved.
    void DraftScene(Scene? s, bool fresh)
    {
        var (mon, known, was) = (monitor, apps, before);
        InBackground(() => (now: Scene.Now(mon), all: OpenWindows.All(), rates: Display.Rates(mon), sounds: Audio.Outputs(), places: Layouts.Now(OpenWindows.All(), known)), r =>
        {
            if (!open) return;
            var now = r.now;
            var use = s == null || fresh ? now : s;
            parts = [];
            void Set<T>(string name, string glyph, T? saved, T? current, bool usual, IEnumerable<T> choices, Func<T, string> say, Action<Scene, T> put) where T : struct
            {
                if ((s != null && !fresh ? saved ?? current : current ?? saved) is not { } v) return;
                var all = choices.Append(v).Distinct().Order().ToList();
                parts.Add(new() { Key = name, Title = name, Glyph = glyph, Options = all.Select(say).ToArray(), At = all.IndexOf(v), On = s == null ? usual : saved != null, Put = (x, at) => put(x, all[at]) });
            }
            bool[] either = [false, true];
            Set("HDR", Glyphs.Screen, s?.Hdr, now.Hdr, true, either, v => v ? "On" : "Off", (x, v) => x.Hdr = v);
            Set("Refresh rate", Glyphs.Screen, s?.Rate, now.Rate, true, r.rates, v => v + " Hz", (x, v) => x.Rate = v);
            var sound = use.Output != null ? use : now;
            if (sound.Output != null)
            {
                var all = r.sounds.Select(o => (id: o.Id, name: o.Name, shown: NameOf(o))).ToList();
                // Not connected right now, or plugged into another port, where it can have a new id.
                int at = all.FindIndex(o => o.id == sound.Output) is >= 0 and var same ? same : all.FindIndex(o => o.name == sound.OutputName);
                if (at < 0) { all.Insert(0, (sound.Output, sound.OutputName, sound.OutputName)); at = 0; }
                parts.Add(new() { Key = "Sound output", Title = "Sound output", Glyph = Glyphs.Output, Options = all.Select(o => o.shown).ToArray(), At = at, On = s == null || s.Output != null, Put = (x, i) => (x.Output, x.OutputName) = (all[i].id, all[i].name) });
            }
            Set("Volume", Glyphs.Speaker, s?.Volume, now.Volume, false, Enumerable.Range(0, 11).Select(n => n * 10), v => v + "%", (x, v) => x.Volume = v);
            Set("Dark mode", Glyphs.Moon, s?.Dark, now.Dark, false, either, v => v ? "On" : "Off", (x, v) => x.Dark = v);
            foreach (var x in On)
                if (x.InScene?.Invoke() is var (title, choices, at))
                {
                    int saved = s == null ? -1 : Array.FindIndex(choices, c => s.Does.Contains(c.says));
                    parts.Add(new() { Key = "ext:" + x.Id, Title = title, Glyph = x.Glyph, Options = [.. choices.Select(c => c.shown)], At = saved >= 0 && !fresh ? saved : at, On = saved >= 0, Put = (scene, i) => scene.Does.Add(choices[i].says) });
                }
            placed = r.places;
            if (s != null && !fresh) foreach (var a in s.Apps) if (a.Places.Count > 0) placed[a.Id] = a.Places;
            if (placed.Count > 0) parts.Add(new() { Key = LayoutPart, Title = LayoutPart, Glyph = Glyphs.Tiles, On = s == null || s.HasLayout, Put = (_, _) => { } });
            foreach (var a in s?.Apps ?? []) AddPart(known.FirstOrDefault(k => k.Id == a.Id) ?? new(a.Id, a.Name, ""), true);
            foreach (var a in known.Where(k => r.all.Any(w => OpenWindows.Belongs(w, k))))
                AddPart(a, s == null && !a.Id.StartsWith(Steam.Run) && a.Name != "File Explorer");
            sceneWas = s?.Name ?? "";
            Go(SaveScene);
            box.Text = sceneWas;
            box.SelectAll();
        });
    }

    void AddPart(AppEntry a, bool on)
    {
        if (parts.FirstOrDefault(p => p.AppId == a.Id) is { } had) { had.On |= on; return; }
        parts.Add(new() { Key = a.Id, AppId = a.Id, Title = a.Name, Icon = a.Path == "" ? null : a.Path, Glyph = Glyphs.Windows, On = on, Put = (x, _) => x.Apps.Add(new() { Id = a.Id, Name = a.Name }) });
    }

    IEnumerable<Item> SceneDraft()
    {
        string name = box.Text.Trim();
        bool any = parts.Any(p => p.On), taken = !name.Equals(sceneWas, StringComparison.OrdinalIgnoreCase) && cfg.Scenes.Any(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (!any) yield return new() { Key = "save", Title = "Tick at least one thing to save.", Says = true };
        else if (name != "") yield return new() { Key = "save", Title = $"{(taken ? "Replace" : "Save as")} “{name}”", Glyph = Glyphs.Check, Verb = "Save", Run = () => { KeepScene(name); return false; } };
        string group = "";
        foreach (var p in parts)
        {
            string head = p.AppId != null ? "Opens" : sceneWas == "" ? "Set now" : "Sets";
            yield return new()
            {
                Key = "part:" + p.Key, Title = p.Title, Right = p.Options.Length > 0 ? p.Options[p.At] : "", Options = p.Options, At = p.At, Take = i => { (p.At, p.On) = (i, true); Render(false); }, Glyph = p.Glyph, IconPath = p.Icon, Check = p.On, Heading = head != group ? head : null, Verb = p.On ? "Leave out" : "Include",
                Run = () => { p.On = !p.On; Render(false); return false; }
            };
            group = head;
        }
        yield return new() { Key = AddApp, Title = "Add another app", Glyph = Glyphs.Plus, Heading = group == "Opens" ? null : "Opens", Verb = "Choose", Run = () => { sceneName = box.Text; Go(AddApp); return false; } };
    }

    void KeepScene(string name)
    {
        var s = new Scene { Name = name, Monitor = Display.Device(monitor) };
        foreach (var p in parts.Where(p => p.On)) p.Put(s, p.At);
        if (parts.Any(p => p.Key == LayoutPart && p.On)) foreach (var a in s.Apps) a.Places = placed.GetValueOrDefault(a.Id) ?? [];
        int at = cfg.Scenes.FindIndex(x => x.Name == sceneWas);
        cfg.Scenes.RemoveAll(x => x.Name == sceneWas || x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        cfg.Scenes.Insert(Math.Clamp(at < 0 ? cfg.Scenes.Count : at, 0, cfg.Scenes.Count), s);
        if (cfg.SceneOn == sceneWas && sceneWas != "") cfg.SceneOn = name;
        if (sceneWas != "") Renamed(OfScene + sceneWas, OfScene + name);
        cfg.Save();
        Go(Scenes);
        Say($"Saved. Type “{name.ToLowerInvariant()}” to start it");
    }

    IEnumerable<Item> AppChoices()
    {
        string q = Filter;
        var show = q == "" ? apps.OrderByDescending(a => cfg.Often(a.Id)).ThenBy(a => a.Name) : apps.Where(a => Search.Score(a.Name, q) > 0).OrderByDescending(a => Search.Score(a.Name, q));
        return show.Where(a => parts.All(p => p.AppId != a.Id || !p.On)).Take(40).Select(a => new Item { Key = a.Id, Title = a.Name, IconPath = a.Path, Verb = "Add", Run = () => { AddPart(a, true); BackToDraft(); return false; } });
    }

    void BackToDraft()
    {
        Go(SaveScene);
        box.Text = sceneName;
        box.CaretIndex = sceneName.Length;
    }

    void SceneMenu(FrameworkElement at, Item item, Scene s)
    {
        bool on = IsOn(s);
        var e = new List<Entry> { (item.Verb, false, () => Run(item)) };
        if (on) e.Add(("Start again", false, () => StartScene(s)));
        else if (cfg.SceneBack != null) e.Add(($"Put back what “{cfg.SceneOn}” changed", false, PutBack));
        e.Add(new("Edit", () => DraftScene(s, false), Gap: true));
        e.Add(("Update to how things are now", false, () => DraftScene(s, true)));
        e.Add(new("Delete", () => { cfg.Scenes.Remove(s); cfg.Save(); Render(false); Say("Deleted " + s.Name); }, Confirm: "Press again to delete"));
        ShowMenu(at, e, PlacementMode.Bottom);
    }

    /// What a scene will do, filling in as it's done.
    WrapPanel Chips(Item item)
    {
        var res = new WrapPanel { Margin = new Thickness(40, 1, 10, 6) };
        int i = 0;
        foreach (var (text, glyph) in item.SceneOf!.Parts())
        {
            bool done = i++ < item.ChipsDone;
            var label = Text(text, 13, done ? "Bg" : "Text");
            label.FontWeight = FontWeights.Medium;
            label.Margin = new Thickness(7, 0, 0, 0);
            var chip = new Border { Height = 28, CornerRadius = new CornerRadius(7), Padding = new Thickness(8, 0, 10, 0), Margin = new Thickness(0, 0, 6, 6), Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { Draw(done ? Glyphs.Check : glyph, 15, done ? "Bg" : "Mut", 2.2), label } } };
            chip.SetResourceReference(Border.BackgroundProperty, done ? "Text" : "Bg");
            res.Children.Add(chip);
        }
        return res;
    }

    static Border CheckBoxFor(bool on)
    {
        var b = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(1.5), Margin = new Thickness(3, 0, 13, 0), VerticalAlignment = VerticalAlignment.Center };
        b.SetResourceReference(Border.BorderBrushProperty, on ? "Text" : "Mut");
        if (on) { b.SetResourceReference(Border.BackgroundProperty, "Text"); b.Child = Draw(Glyphs.Check, 12, "Bg", 3.2); }
        return b;
    }
}
