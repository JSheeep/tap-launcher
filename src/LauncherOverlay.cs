using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Threading;

namespace Winnow;

/// The game overlay: when it shows, what's on it, and its settings.
sealed partial class Launcher
{
    const string OverlayPage = "Game overlay", OverlayKeys = "Expand the overlay shortcut", OverlaySwitch = "Show the game overlay";
    Overlay? overlay;
    bool overlayBig, overlayBusy;
    readonly Frames counted = new();
    Watch watch = new();
    readonly List<double> second = []; // the frames since the watch last looked
    long framesAt, watchedAt, gameSeen, sampleUntil, noteUntil, raisedAt, videoAll = -1;
    uint watchedOf;
    string overlayNote = "", wrongKind = "", wrongSays = "";
    long wrongUntil;
    Stat? overlayStat;
    long overlayStatAt;
    double? overlayCap;
    readonly DispatcherTimer frameBeat = new() { Interval = TimeSpan.FromMilliseconds(500) };
    bool beats;

    void MindOverlay()
    {
        if (!beats) { beats = true; frameBeat.Tick += (_, _) => BeatOverlay(); }
        if (cfg.Overlay || Environment.TickCount64 < sampleUntil) frameBeat.Start(); else { frameBeat.Stop(); HideOverlay(); }
    }

    void HideOverlay() { if (overlay == null) return; overlay.Close(); overlay = null; Obs.Rest(); }

    /// A program that's likely a game: where games are kept, or something that fills the screen.
    static bool LikeGame(OpenWindow w) => IsGame(w) || Regex.IsMatch(w.Path, @"\\(?:Epic Games|GOG Galaxy\\Games|GOG Games|XboxGames|Riot Games|Battle\.net|Ubisoft Game Launcher\\games|EA Games|Games)\\", RegexOptions.IgnoreCase);

    void BeatOverlay()
    {
        long t = Environment.TickCount64;
        if (t < sampleUntil) { ShowSample(); return; }
        if (!cfg.Overlay) { MindOverlay(); return; }
        if (overlayBusy) return;
        var front = Native.GetForegroundWindow();
        Native.GetWindowThreadProcessId(front, out uint pid);
        if (pid == Environment.ProcessId && overlay != null) { gameSeen = t; return; } // Winnow itself, over the game
        if (pid == 0) { if (t - gameSeen > 1500) HideOverlay(); return; }
        overlayBusy = true;
        bool wantsPc = overlayBig || cfg.OverlayWarns || cfg.OverlayShows.Any(s => s is not ("lows" or "graph")) || !Rtss.Running;
        bool known = watchedOf == pid;
        InBackground(() =>
        {
            try
            {
                bool like = known || OpenWindows.All().FirstOrDefault(w => w.Handle == front) is { } w && LikeGame(w) || WinKey.GameIsFullScreen();
                var fresh = counted.Look(pid);
                // Without frames there's only its place to go by: a video in the browser fills the screen too.
                if (!like && (fresh == null || !Wants.FullScreen())) return (null, null, false);
                fresh ??= [];
                if (videoAll < 0) videoAll = Stats.VideoSize();
                var pc = wantsPc && t - overlayStatAt > 950 ? Stats.Read() : null;
                return (fresh, pc, true);
            }
            catch (Exception ex) { Log.Write("overlay", ex); return ((List<double>?)null, (Stat?)null, false); }
        }, r =>
        {
            overlayBusy = false;
            if (!r.Item3 || r.Item1 is not { } fresh) { if (!known || t - gameSeen > 1500) { HideOverlay(); if (t - gameSeen > 60_000) watchedOf = 0; } return; }
            if (fresh.Count > 0) framesAt = t;
            if (!known) { framesAt = fresh.Count > 0 ? t : 0;  (watchedOf, watch, wrongKind, wrongSays, overlayCap) = (pid, new(), "", "", null); second.Clear(); LookAtCap(); }
            gameSeen = t;
            if (r.Item2 != null) (overlayStat, overlayStatAt) = (r.Item2, t);
            second.AddRange(fresh);
            if (t - watchedAt >= 950)
            {
                watchedAt = t;
                if (cfg.OverlayWarns)
                {
                    var (kind, says, isNew) = watch.See(t / 1000.0, t - framesAt < 3000 ? counted.Fps : 0, second, overlayStat?.GpuHeat, overlayStat?.CpuHeat, overlayStat?.VideoUsed ?? 0, videoAll);
                    if (isNew) wrongUntil = t + 12_000;
                    (wrongKind, wrongSays) = (kind, says);
                }
                second.Clear();
            }
            if (!cfg.Overlay) return;
            bool counts = t - framesAt < 3000;
            DrawOverlay(front, new(counts ? counted.Fps : null, counts ? Frames.Lows(counted.Times) : 0, counts ? counted.Times : [], overlayStat, videoAll, overlayCap, Obs.Recording, !cfg.OverlayWarns || wrongKind == "" ? "" : t < wrongUntil || overlayBig ? wrongSays : ".", t < noteUntil ? overlayNote : ""));
            if (On.Any(x => x.Id == "obs")) Obs.Follow();
        });
    }

    void DrawOverlay(IntPtr over, Reading r)
    {
        bool isNew = overlay == null;
        overlay ??= new();
        overlay.Show(r, cfg.OverlayShows, overlayBig);
        var mi = new Native.MonitorInfo { size = System.Runtime.InteropServices.Marshal.SizeOf<Native.MonitorInfo>() };
        if (Native.GetMonitorInfoW(Display.Monitor(over), ref mi)) overlay.At(mi.monitor, cfg.OverlayCorner);
        if (isNew || Environment.TickCount64 - raisedAt > 4000) { overlay.Raise(); raisedAt = Environment.TickCount64; }
    }

    /// The cap this game has, for the card. Only now and then, since it's read from a file.
    void LookAtCap()
    {
        if (Rtss.Path == "") return;
        string game = OpenWindows.All().FirstOrDefault(w => w.Handle == Native.GetForegroundWindow())?.Path is { Length: > 0 } p ? Exe(p) : "";
        InBackground(() => Rtss.Get(game), c => overlayCap = c);
    }

    /// A few words for something you just did, in the overlay when that's there. False when it isn't.
    bool NoteInGame(string says)
    {
        if (overlay == null || Environment.TickCount64 - gameSeen > 3000) return false;
        (overlayNote, noteUntil) = (says, Environment.TickCount64 + 2500);
        LookAtCap();
        return true;
    }

    /// The shortcut: from slim to everything and back.
    void ExpandOverlay()
    {
        overlayBig = !overlayBig;
        if (!cfg.Overlay && Environment.TickCount64 >= sampleUntil) { CaughtTab.Show("The game overlay is off", null, () => { Open(); Go(OverlayPage); }); return; }
        overlayStatAt = 0;
        BeatOverlay();
    }

    // ---------- trying it out ----------
    void StartSample()
    {
        sampleUntil = Environment.TickCount64 + 12_000;
        MindOverlay();
        BeatOverlay();
    }

    void ShowSample()
    {
        var rnd = new Random((int)(Environment.TickCount64 / 500));
        var times = Enumerable.Range(0, 430).Select(i => 8.5 + new Random(i / 3 + (int)(Environment.TickCount64 / 500)).NextDouble() * 1.2 + (i is 210 or 330 ? 9 : 0)).ToList();
        var pc = overlayStat ?? new Stat(38, 63, 94, 71, [("Graphics", 1480)], 19_756_849_562, 34_359_738_368, 12_025_908_428);
        pc = pc with { CpuHeat = pc.CpuHeat ?? 63, GpuHeat = pc.GpuHeat ?? 71, VideoUsed = pc.VideoUsed ?? 12_025_908_428 };
        long left = sampleUntil - Environment.TickCount64;
        bool counts = Rtss.Path != "", heat = Stats.AfterburnerPath != ""; // only what this PC could show
        if (!heat) pc = pc with { CpuHeat = null, Power = null };
        DrawOverlay(hwnd, new(counts ? 115 + rnd.Next(4) : null, counts ? 92 : 0, counts ? times : [], pc, 17_179_869_184, counts ? 117 : null, null, cfg.OverlayWarns && left is > 3000 and < 9000 ? "Graphics card is hot, 91°" : "", ""));
    }

    // ---------- its page ----------
    /// What a free program would add. Both come from their makers' own pages: there are fake ones around.
    static Item Get(string title, bool onlyFrames) => new()
    {
        Key = "over:get", Title = title, By = "Free", Glyph = Glyphs.Plus, Right = onlyFrames ? "guru3d.com" : "msi.com", Verb = "Get it",
        Run = () => Shell.Open(onlyFrames ? "https://www.guru3d.com/download/rtss-rivatuner-statistics-server-download" : "https://www.msi.com/Landing/afterburner")
    };

    Item OverlayRow() => Page(OverlayPage, Glyphs.Pulse, cfg.Overlay ? "On" : "Off");

    IEnumerable<Item> OverlayRows()
    {
        var on = Flip(OverlaySwitch, Glyphs.Pulse, cfg.Overlay, v =>
        {
            cfg.Overlay = v;
            if (v && cfg.OverlayKey == 0 && !Enumerable.Range(0, keyRows.Length).Any(n => KeysFor(n) == (5 << 16 | 0x35))) { cfg.OverlayKey = 5 << 16 | 0x35; ListenForKeys(); }
            MindOverlay();
        });
        on.By = "Only over games";
        bool counts = Rtss.Path != "", heat = Stats.AfterburnerPath != "";
        yield return on;
        if (cfg.Overlay && counts && !Rtss.Running) yield return new() { Key = "over:start", Title = "Open RivaTuner", By = "It isn't running, and the frame rate comes from there", Glyph = Glyphs.Info, Run = () => { Shell.Open(Rtss.Path); return false; } };
        yield return new() { Key = "over:try", Title = "See what it looks like", Glyph = Glyphs.Play, Right = "With made-up numbers", Verb = "Show", Run = () => { StartSample(); return false; } };
        yield return Choice("Overlay corner", Glyphs.Screen, ["Top left", "Top right", "Bottom left", "Bottom right"], cfg.OverlayCorner, i => cfg.OverlayCorner = i);
        yield return KeyRow(5, Glyphs.Pulse);
        var warns = Flip("Messages when something is wrong", Glyphs.Bell, cfg.OverlayWarns, v => cfg.OverlayWarns = v);
        warns.By = "Heat, or full video memory while it runs badly";
        yield return warns;
        bool top = true;
        if (counts) { yield return new() { Key = "over:fps", Title = "Frame rate", Glyph = Glyphs.Pulse, Check = true, Right = "Always", Heading = "On the slim bar", Verb = "" }; top = false; }
        foreach (var (id, name, about) in Overlay.Parts)
        {
            bool has = cfg.OverlayShows.Contains(id);
            if (id is "lows" or "graph" && !counts || id == "cpu" && !heat) continue; // these are at the end, with what they need
            yield return new()
            {
                Key = "over:" + id, Title = name, By = about, Heading = top ? "On the slim bar" : null, Glyph = id switch { "graph" => Glyphs.Pulse, "fan" => Glyphs.Fan, "ram" or "video" => Glyphs.Rows, "lows" => Glyphs.Down, _ => Glyphs.Chip }, Check = has, Verb = has ? "Take off" : "Add",
                Run = () =>
                {
                    if (has) cfg.OverlayShows.Remove(id); else cfg.OverlayShows.Add(id);
                    cfg.Save();
                    moved = true;
                    Render(false);
                    if (overlay != null) BeatOverlay();
                    return false;
                }
            };
            top = false;
        }
        if (!counts || !heat)
        {
            var get = Get(heat ? "Get RivaTuner" : "Get MSI Afterburner", heat);
            (get.Heading, get.Opens) = (heat ? "With RivaTuner" : "With MSI Afterburner", true);
            yield return get;
            yield return new() { Key = "over:adds", Title = counts ? "Adds the processor temperature." : heat ? "Adds the frame rate, slowest frames and frame times." : "Adds the frame rate, slowest frames, frame times and processor temperature.", Says = true };
        }
        yield return new() { Key = "over:all", Title = "The expanded view has everything there is. Press the shortcut during a game, and again to go back.", Says = true, Gap = true };
    }
}
