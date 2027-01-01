using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Winnow;

/// The apps Winnow works with, and what it can do with each.
sealed partial class Launcher
{
    const string ExtensionsPage = "Extras";

    List<Extension>? allExtensions;
    List<Extension> AllExtensions => allExtensions ??=
    [
        new("claude", "Claude", Glyphs.Chat, "Ask it something, or start a Code session") { Fits = a => a.Name == "Claude", Inside = ("Ask Claude", "Ask Claude anything", (_, t) => AskClaude(t)), Try = ["claude plan my week"] },
        new("spotify", "Spotify", Glyphs.Note, "Search it, play and skip") { Fits = a => a.Name == "Spotify", Inside = ("Search Spotify", "Song, artist or album", (_, t) => InSpotify(t)), Try = ["spotify daft punk"] },
        new("steam", "Steam", Glyphs.Pad, "Your games, the store and downloads") { Fits = a => a.Name == "Steam", Inside = ("Look in Steam", "A game you have, or one to find", (_, t) => InSteam(t)), Try = ["shut down when steam is done"] },
        new("rtss", "RivaTuner", Glyphs.Pad, "Cap the frame rate of a game, or of all of them") { Fits = a => a.Name.StartsWith("RivaTuner Statistics Server"), Program = () => Rtss.Path, Said = FrameCaps, InScene = CapInScene, Try = ["cap 60", "cap off", "cap 60 for an hour"] },
        new("obs", "OBS", Glyphs.Film, "Record, switch scenes, save a replay and go live") { Fits = a => a.Name.StartsWith("OBS Studio"), Inside = ("Control OBS", "A scene, or something to do", (_, t) => InObs(t)), Said = SaidToObs, Try = ["obs record", "obs stop", "save replay"] },
        new("todoist", "Todoist", Glyphs.Check, "Add tasks") { Fits = a => a.Name == "Todoist", Inside = ("Add a task", "", (_, t) => InTodoist(t)), Try = ["todo call the dentist tomorrow at 9"] },
        new("fantastical", "Fantastical", Glyphs.Clock, "Add events") { Fits = a => a.Name == "Fantastical", Inside = ("Add an event", "Lunch with Ana Friday at 1pm", (a, t) => t == "" ? [] : [Deed($"Add “{Short(t)}”", Glyphs.Plus, () => TypeInto(a, t), "Check it in Fantastical", "Add")]), Try = ["event lunch with Ana friday at 1pm"] },
        new("files", "File Explorer", Glyphs.Folder, "Go to a folder, or search your files") { Fits = a => a.Name == "File Explorer", Inside = ("Go to a folder", "Folder or file name", (_, t) => InFiles(t)) },
        new("browsers", "Browsers", Glyphs.Web, "Search or go to a page in the one you name, also in a private window") { Fits = a => browser.IsMatch(a.Name), Inside = ("Search with it", "Search or type an address", InBrowser) }
    ];

    AppEntry? AppFor(Extension x) => apps.FirstOrDefault(x.Fits);
    bool Has(Extension x) => x.Program is { } p ? p() != "" : AppFor(x) != null;
    /// The ones you have and didn't turn off.
    IEnumerable<Extension> On => AllExtensions.Where(x => !cfg.ExtensionsOff.Contains(x.Id) && Has(x));

    Guest? GuestOf(AppEntry a) => AllExtensions.FirstOrDefault(x => x.Inside != null && x.Fits(a) && !cfg.ExtensionsOff.Contains(x.Id)) is { Inside: { } i } x
        ? new(a.Name, i.tab, x.Id == "todoist" ? cfg.TodoistKey == "" ? "Paste your Todoist API key" : "Call the dentist tomorrow at 9" : i.prompt, a, x.Glyph, t => i.deeds(a, t)) : null;

    /// Sentences for one of the apps you have.
    IEnumerable<Item> ToApps(string text)
    {
        foreach (var x in AllExtensions.Where(x => x.Said != null))
        {
            var rows = x.Said!(text).ToList();
            // You have the app, but Winnow leaves it alone until you say so. Once it's on, the same words do what they say.
            if (rows.Count > 0 && cfg.ExtensionsOff.Contains(x.Id) && Has(x)) rows = [TurnOn(x)];
            foreach (var i in rows) yield return i;
        }
    }

    Item TurnOn(Extension x) => new() { Key = "on:" + x.Id, Title = $"Let Winnow work with {x.Name}", By = x.About, Glyph = x.Glyph, Verb = "Turn on", Run = () => { cfg.ExtensionsOff.Remove(x.Id); cfg.Save(); Render(true); Say($"{x.Name} is on. Press Enter to do it"); return false; } };

    Item ScenesOn() => new() { Key = "on:scenes", Title = "Turn on scenes and window layouts", By = "", Glyph = Glyphs.Layers, Verb = "Turn on", Run = () => { cfg.UseScenes = true; cfg.Save(); Render(true); return false; } };

    /// Whether you use one of the extras. The first three are off until you choose sites, get a model or switch it on.
    bool Uses(string extra) => extra switch { "" => true, "news" => cfg.Feeds.Count > 0, "ai" => Brain.Ready(cfg.Model), "overlay" => cfg.Overlay, "scenes" => cfg.UseScenes ?? cfg.Scenes.Count > 0, _ => On.Any(x => x.Id == extra) };

    IEnumerable<Item> ExtensionRows()
    {
        bool first = true;
        var news = Page(Sources, Glyphs.Rows, cfg.Feeds.Count == 0 ? "Off" : string.Join(", ", cfg.Feeds.Take(3).Select(f => f.Name)));
        (news.Title, news.By, news.Heading) = ("News", "Headlines from sites you choose", "From Winnow");
        var ai = BrainRow();
        ai.By = "Answers, fixes and sums up, without going online";
        var over = OverlayRow();
        over.By = "Frame rate and temperatures, over your game";
        foreach (var i in new[] { news, ai, over }) yield return i;
        bool scenes = Uses("scenes");
        yield return new() { Key = "ext:scenes", Title = "Scenes", By = "Screen, sound, apps and window layouts with one word", Glyph = Glyphs.Layers, Switch = scenes, Verb = scenes ? "Turn off" : "Turn on", More = scenes ? [("Open your scenes", () => Go(Scenes))] : null, Run = () => { cfg.UseScenes = !scenes; cfg.Save(); moved = true; Render(false); return false; } };
        bool top = true;
        foreach (var x in AllExtensions.OrderBy(x => !Has(x)))
        {
            bool has = Has(x), on = has && !cfg.ExtensionsOff.Contains(x.Id);
            var it = new Item { Key = "ext:" + x.Id, Title = x.Name, By = x.About, Glyph = x.Glyph, IconPath = x.Id == "browsers" ? null : AppFor(x)?.Path ?? (x.Program?.Invoke() is { Length: > 0 } p ? p : null) };
            if (!has) { (it.Right, it.Verb) = ("Not installed", ""); if (first) { it.Heading = "When you have them"; first = false; } yield return it; continue; }
            (it.Switch, it.Verb) = (on, on ? "Turn off" : "Turn on");
            if (top) { it.Heading = "Apps you have"; top = false; }
            it.Run = () =>
            {
                if (on) cfg.ExtensionsOff.Add(x.Id); else cfg.ExtensionsOff.Remove(x.Id);
                cfg.Save();
                moved = true;
                Render(false);
                return false;
            };
            if (x.Try.Length > 0) it.More = [.. x.Try.Select(t => ("Try “" + t + "”", (Action)(() => { Go(Home); box.Text = t; box.CaretIndex = t.Length; })))];
            yield return it;
        }
    }

    Item ExtensionsRow() => Page(ExtensionsPage, Glyphs.Layers, "News, AI, scenes, game overlay, apps");

    // ---------- RivaTuner ----------
    static string Exe(string path) => Path.GetFileName(path);

    /// The game you're in: what was in front before Winnow, when that's one.
    OpenWindow? GameInFront()
    {
        var front = open ? before : Native.GetForegroundWindow();
        return OpenWindows.All().FirstOrDefault(w => w.Handle == front) is { Path.Length: > 0 } w && (IsGame(w) || w.Handle == Native.GetForegroundWindow() && WinKey.GameIsFullScreen()) ? w : null;
    }

    IEnumerable<Item> FrameCaps(string text)
    {
        if (Rtss.Read(text) is not { } ask) yield break;
        if (Rtss.Path == "") { var get = Get("Capping the frame rate needs RivaTuner", true); (get.Key, get.By) = ("cap:not", "A free download"); get.Run = () => Shell.Open("https://www.guru3d.com/download/rtss-rivatuner-statistics-server-download"); yield return get; yield break; }
        string where = ask.where == "everywhere" ? "" : ask.where, name = "", game = "";
        bool all = ask.where == "everywhere";
        if (Regex.IsMatch(where, @"^[^\\/:*?""<>|]+\.exe$")) (game, name) = (where, OpenWindows.All().FirstOrDefault(w => Exe(w.Path).Equals(where, StringComparison.OrdinalIgnoreCase)) is { } w ? Called(w) : where);
        else if (where != "")
        {
            if (Named(where, true) is not { } app) yield break;
            name = app.Name;
            if (OpenWindows.All().FirstOrDefault(w => OpenWindows.Belongs(w, app)) is not { Path.Length: > 0 } its) { yield return new() { Key = "cap:not", Title = $"Open {name} first", By = "Then a cap can be set for it", Glyph = Glyphs.Pad, Verb = "" }; yield break; }
            game = Exe(its.Path);
        }
        else if (!all && GameInFront() is { } now) (game, name) = (Exe(now.Path), Called(now));

        if (ask.fps is { } to)
        {
            yield return CapItem(to, game, name);
            if (game != "" && where == "") yield return CapItem(to, "", "");
            yield break;
        }
        double? has = Rtss.Get(game);
        yield return new() { Key = "cap:now", Title = has is > 0 and var h ? $"{(game == "" ? "Every game is" : name + " is")} capped at {Rtss.Say(h)} fps" : has == null ? "Couldn't read RivaTuner's settings" : game == "" ? "No cap on your games" : $"No cap on {name}", Glyph = Glyphs.Pad, Verb = "" };
        foreach (double fps in CapChoices()) if (fps != has) yield return CapItem(fps, game, name);
    }

    IEnumerable<double> CapChoices() => new double[] { 0, 30, 60, 120 }.Concat(rate > 60 ? [rate, rate - 3] : Array.Empty<double>()).Distinct().OrderBy(n => n);

    Item CapItem(double fps, string game, string name)
    {
        string what = game == "" ? "every game" : name;
        double? has = Rtss.Get(game);
        bool on = Rtss.Running, may = Rtss.Allowed(game);
        string Says(double n) => $"cap {(n > 0 ? Rtss.Say(n) : "off")} {(game == "" ? "everywhere" : "in " + game)}";
        return new()
        {
            Key = $"cap:{fps}:{game}", Title = fps > 0 ? $"Cap {what} at {Rtss.Say(fps)} fps" : $"No fps cap on {(game == "" ? "any game" : name)}", By = has is > 0 and var h && h != fps ? $"Now {Rtss.Say(h)}" : has == fps ? "Already so" : "", Right = !Rtss.Started ? "Open RivaTuner first" : !may ? "Windows asks you once" : on ? "RivaTuner" : "Also opens RivaTuner", Glyph = Glyphs.Pad, Verb = fps > 0 ? "Cap" : "Remove",
            Back = () => Rtss.Get(game) is { } was && was != fps ? Says(was) : null,
            Run = () =>
            {
                if (!Rtss.Started) { Shell.Open(Rtss.Path); return true; }
                if (!Rtss.Allowed(game) && open)
                {
                    InBackground(() => Rtss.AskToAllow(game, fps), done => CaughtTab.Show(done ? $"{(fps > 0 ? $"Capped {what} at {Rtss.Say(fps)} fps" : "The cap is gone")}. Windows won't ask again for this" : "Nothing changed", null, null));
                    if (!on) Shell.Open(Rtss.Path);
                    return true;
                }
                if ((Rtss.Allowed(game) ? Rtss.Set(game, fps) : $"Type “cap 60” in Winnow{(game == "" ? "" : " once while in this game")} first, so Windows can ask you") is { } wrong)
                {
                    if (open) { Say(wrong); return false; }
                    CaughtTab.Show(wrong, null, null);
                    return true;
                }
                if (!on) Shell.Open(Rtss.Path);
                NoteInGame(fps > 0 ? $"Capped at {Rtss.Say(fps)}" : "No cap");
                return true;
            }
        };
    }

    (string, (string, string)[], int)? CapInScene()
    {
        if (Rtss.Get("") is not { } now) return null;
        var all = CapChoices().Append(now).Distinct().OrderBy(n => n).ToList();
        return ("Frame rate cap", [.. all.Select(n => (n > 0 ? Rtss.Say(n) + " fps" : "No cap", n > 0 ? $"cap {Rtss.Say(n)} everywhere" : "cap off everywhere"))], all.IndexOf(now));
    }
}
