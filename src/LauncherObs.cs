using System;
using System.Collections.Generic;
using System.Linq;

namespace Winnow;

/// OBS: recording, scenes and replays, by typing or from a shortcut.
sealed partial class Launcher
{
    static readonly (string does, string title, string glyph, string verb)[] obsDeeds =
    [
        ("record", "Record with OBS", Glyphs.Film, "Start"), ("stop", "Stop recording in OBS", Glyphs.Check, "Stop"), ("pause", "Pause the recording in OBS", Glyphs.Pause, "Pause"), ("resume", "Go on recording in OBS", Glyphs.Play, "Resume"), ("replay", "Save a replay in OBS", Glyphs.Again, "Save"),
        ("stream", "Go live with OBS", Glyphs.Web, "Go live"), ("unstream", "End the stream in OBS", Glyphs.Cross, "End"), ("mute", "Mute your mic in OBS", Glyphs.Muted, "Mute"), ("unmute", "Unmute your mic in OBS", Glyphs.Speaker, "Unmute")
    ];
    List<string>? obsScenes;
    string obsNow = "", obsWrong = "";
    long obsAt = -100_000;

    AppEntry? ObsApp => apps.FirstOrDefault(a => a.Name.StartsWith("OBS Studio"));
    bool ObsOpen => ObsApp is { } a && (windows.Any(w => OpenWindows.Belongs(w, a)) || System.Diagnostics.Process.GetProcessesByName("obs64").Length > 0);

    void LookAtObs()
    {
        if (Environment.TickCount64 - obsAt < 3000 || !ObsOpen) return;
        obsAt = Environment.TickCount64;
        InBackground(() => { try { var (now, all) = Obs.Scenes().GetAwaiter().GetResult(); return (now, all, wrong: ""); } catch (Exception ex) { return (now: "", all: (List<string>?)null, wrong: Obs.Says(ex)); } }, r =>
        {
            bool same = obsScenes != null && r.all != null && obsScenes.SequenceEqual(r.all) && obsNow == r.now && obsWrong == r.wrong;
            (obsScenes, obsNow, obsWrong) = (r.all, r.now, r.wrong);
            if (!same) Refresh(open);
        });
    }

    async void DoObs(string does, string name = "")
    {
        string says;
        try { says = await System.Threading.Tasks.Task.Run(() => Obs.Run(does, name)); }
        catch (Exception ex) { says = Obs.Says(ex); Log.Write("obs: " + ex.Message); }
        obsAt = -100_000;
        Obs.AskAgain();
        if (!NoteInGame(says)) CaughtTab.Show(says, null, null);
    }

    Item ObsItem(string does)
    {
        var d = obsDeeds.First(d => d.does == does);
        return new() { Key = "obs:" + does, Title = d.title, Glyph = d.glyph, IconPath = ObsApp?.Path, Verb = d.verb, Right = Obs.Enabled ? "" : "Turn on its remote control first", Confirm = does == "stream" ? "Press Enter again to go live" : null, Run = () => { if (!Obs.Enabled) { HowObs(); return false; } DoObs(does); return true; } };
    }

    Item ObsScene(string name) => new()
    {
        Key = "obs:scene:" + name, Title = name, By = name == obsNow ? "On now" : "", Right = "OBS scene", Glyph = Glyphs.Screen, Verb = "Switch", Back = () => obsNow != "" && obsNow != name ? "obs scene " + obsNow : null, Run = () => { DoObs("scene", name); return true; }
    };

    void HowObs() => Say("In OBS: Tools, WebSocket Server Settings, Enable WebSocket server");

    IEnumerable<Item> SaidToObs(string text)
    {
        if (Obs.Read(text) is not { } ask || ObsApp is not { } app) yield break;
        if (!ObsOpen) { yield return new() { Key = "obs:open", Title = "Open OBS first", By = "It isn't running", IconPath = app.Path, Glyph = Glyphs.Film, Run = null, Verb = "" }; yield return AppItem(app); yield break; }
        if (ask.does != "scene") { yield return ObsItem(ask.does); yield break; }
        LookAtObs();
        if (obsScenes == null) { yield return new() { Key = "obs:wait", Title = obsWrong != "" ? obsWrong : "Asking OBS for its scenes", Glyph = Glyphs.Screen, Wraps = true, Verb = "" }; yield break; }
        var fit = obsScenes.Select(s => (s, n: Search.Score(s, ask.name))).Where(x => x.n > 0).OrderByDescending(x => x.n).Take(3).ToList();
        foreach (var (s, _) in fit) yield return ObsScene(s);
        if (fit.Count == 0) yield return new() { Key = "obs:none", Title = $"OBS has no scene called “{ask.name}”", Glyph = Glyphs.Screen, Verb = "" };
    }

    IEnumerable<Item> InObs(string t)
    {
        if (!ObsOpen) yield break;
        if (!Obs.Enabled) { yield return new() { Key = "obs:how", Title = Obs.Off, Glyph = Glyphs.Info, Wraps = true, Verb = "" }; yield break; }
        LookAtObs();
        bool Fits(string s) => t == "" || Search.Score(s, t.ToLowerInvariant()) > 0;
        foreach (var d in obsDeeds.Where(d => d.does is "record" or "stop" or "replay" || t != "")) if (Fits(d.title)) { var it = ObsItem(d.does); it.IconPath = null; yield return it; }
        if (obsWrong != "") { yield return new() { Key = "obs:wrong", Title = obsWrong, Glyph = Glyphs.Info, Wraps = true, Verb = "" }; yield break; }
        foreach (var s in obsScenes ?? []) if (Fits(s)) yield return ObsScene(s);
    }
}
