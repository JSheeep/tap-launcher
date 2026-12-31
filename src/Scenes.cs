using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Winnow;

sealed class SceneApp { public string Id { get; set; } = ""; public string Name { get; set; } = ""; public List<Place> Places { get; set; } = new(); }

/// How the PC should be set for something, like playing or working. What's null is left alone.
sealed class Scene
{
    public string Name { get; set; } = "";
    public string Monitor { get; set; } = "";
    public bool? Hdr { get; set; }
    public int? Rate { get; set; }
    public string? Output { get; set; }
    public string OutputName { get; set; } = "";
    public int? Volume { get; set; }
    public bool? Dark { get; set; }
    public List<string> Does { get; set; } = new(); // what else, as sentences: "cap 60 everywhere"
    public List<SceneApp> Apps { get; set; } = new();

    public bool IsEmpty => Hdr == null && Rate == null && Output == null && Volume == null && Dark == null && Does.Count == 0 && Apps.Count == 0;
    public bool HasLayout => Apps.Any(a => a.Places.Count > 0);
    public bool HasSettings => Hdr != null || Rate != null || Output != null || Volume != null || Dark != null || Does.Count > 0;

    /// What it does, in the order it does it.
    public List<(string text, string glyph)> Parts()
    {
        var res = new List<(string, string)>();
        if (Hdr is { } h) res.Add((h ? "HDR on" : "HDR off", Glyphs.Screen));
        if (Rate is { } r) res.Add((r + " Hz", Glyphs.Screen));
        if (Output != null) res.Add((OutputName, Glyphs.Output));
        if (Volume is { } v) res.Add(("Volume " + v, Glyphs.Speaker));
        if (Dark is { } d) res.Add((d ? "Dark mode" : "Light mode", d ? Glyphs.Moon : Glyphs.Sun));
        foreach (var d2 in Does) res.Add((char.ToUpper(d2[0]) + Regex.Replace(d2[1..], " everywhere$", ""), Glyphs.Spark));
        foreach (var a in Apps) res.Add((a.Name, Glyphs.Windows));
        if (HasLayout) res.Add(("Window layout", Glyphs.Tiles));
        return res;
    }

    public string Glyph()
    {
        bool Says(string words) => Regex.IsMatch(Name, @"\b(" + words + ")", RegexOptions.IgnoreCase);
        return Says("gam|play|stream") ? Glyphs.Pad : Says("work|office|focus|stud|code|class") ? Glyphs.Case : Says("movie|film|tv|watch|cinema") ? Glyphs.Screen : Says("night|sleep|bed|wind") ? Glyphs.Moon : Says("music|listen") ? Glyphs.Note : Glyphs.Spark;
    }

    /// How things are, as a scene. Asks Windows, so it belongs on a background thread.
    public static Scene Now(IntPtr monitor)
    {
        var o = Audio.Outputs().FirstOrDefault(o => o.Current);
        int hz = Display.Rate(monitor);
        return new() { Monitor = Display.Device(monitor), Hdr = Display.HdrOn(monitor), Rate = hz > 1 ? hz : null, Output = o?.Id, OutputName = o?.Name ?? "", Volume = Audio.Get()?.level, Dark = Config.WindowsIsDark };
    }

    /// What to go back to afterwards: only what this scene touches, and from before the first of several scenes.
    public Scene Before(Scene now, Scene? older) => new()
    {
        Monitor = Monitor, Hdr = older?.Hdr ?? (Hdr != null ? now.Hdr : null), Rate = older?.Rate ?? (Rate != null ? now.Rate : null),
        Output = older?.Output ?? (Output != null ? now.Output : null), OutputName = older?.Output != null ? older.OutputName : now.OutputName,
        Volume = older?.Volume ?? (Volume != null ? now.Volume : null), Dark = older?.Dark ?? (Dark != null ? now.Dark : null),
        Does = [.. now.Does, .. older?.Does ?? []] // the older ones last, so they win
    };

    /// Does it all, one thing at a time, and returns what didn't work. Runs on a background thread.
    public List<string> Apply(IntPtr monitor, List<AppEntry> known, Action<bool> dark, Func<string, string?> say, Action<int> did)
    {
        var bad = new List<string>();
        int n = 0;
        void Step(Func<string?> run)
        {
            try { if (run() is { } problem) bad.Add(problem); }
            catch (Exception ex) { Log.Write("scene", ex); bad.Add("Something in it didn't work"); }
            did(++n);
            System.Threading.Thread.Sleep(90);
        }
        var mon = Display.Find(Monitor) is { } m && m != 0 ? m : monitor;
        if (Hdr is { } h) Step(() => Display.HdrOn(mon) is not { } was ? "This monitor doesn't do HDR" : was == h || Display.SetHdr(mon, h) ? null : "Windows didn't change HDR");
        if (Rate is { } hz) Step(() => Display.Rate(mon) == hz ? null : !Display.Rates(mon).Contains(hz) ? $"This monitor doesn't do {hz} Hz" : Display.SetRate(Display.Device(mon), hz, true) ? null : "Windows didn't change the refresh rate");
        if (Output != null) Step(() =>
        {
            var all = Audio.Outputs();
            // Plugged into another port it can get a new id, so its name will do.
            if ((all.FirstOrDefault(o => o.Id == Output) ?? all.FirstOrDefault(o => o.Name == OutputName)) is not { } o) return "Couldn't find " + OutputName + ". Is it connected?";
            return o.Current || Audio.SetOutput(o.Id) ? null : "Windows didn't change the sound output";
        });
        if (Volume is { } v) Step(() => { Audio.Set(v); return null; });
        if (Dark is { } d) Step(() => { if (Config.WindowsIsDark != d) dark(d); return null; });
        foreach (string what in Does) Step(() => say(what));
        if (Apps.Count > 0)
        {
            var windows = OpenWindows.All();
            foreach (var a in Apps) Step(() =>
            {
                if (known.FirstOrDefault(k => k.Id == a.Id) is not { } app) return a.Name + " isn't installed";
                return windows.Any(w => OpenWindows.Belongs(w, app)) || Shell.Open(app.Path) ? null : "Couldn't open " + a.Name;
            });
        }
        if (HasLayout) Step(() => Layouts.Restore(Apps.Where(a => a.Places.Count > 0).Select(a => (app: known.FirstOrDefault(k => k.Id == a.Id), a.Places)).Where(x => x.app != null).Select(x => (x.app!, x.Places)).ToList()));
        return bad;
    }
}
