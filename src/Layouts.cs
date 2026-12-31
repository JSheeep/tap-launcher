using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace Winnow;

/// Where a window is: on which monitor, and which part of it. In parts of the whole, so it also fits after the resolution changes.
sealed class Place
{
    public string Monitor { get; set; } = "";
    public double L { get; set; }
    public double T { get; set; }
    public double R { get; set; } = 1;
    public double B { get; set; } = 1;
    public bool Full { get; set; } // maximized
}

/// Reads where windows are and puts them somewhere. Moving waits for the apps themselves, so not for the interface's thread.
static class Layouts
{
    [DllImport("user32")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32")] static extern bool IsZoomed(IntPtr h);
    [DllImport("user32")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32")] static extern bool GetWindowRect(IntPtr h, out Native.Rc r);
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out Native.Rc r, int size);

    const double third = 1 / 3.0;
    static readonly Dictionary<string, (double l, double t, double r, double b)> spots = new()
    {
        ["left"] = (0, 0, .5, 1), ["right"] = (.5, 0, 1, 1), ["top"] = (0, 0, 1, .5), ["bottom"] = (0, .5, 1, 1), ["middle"] = (.2, .08, .8, .92),
        ["top left"] = (0, 0, .5, .5), ["top right"] = (.5, 0, 1, .5), ["bottom left"] = (0, .5, .5, 1), ["bottom right"] = (.5, .5, 1, 1),
        ["left third"] = (0, 0, third, 1), ["middle third"] = (third, 0, 2 * third, 1), ["right third"] = (2 * third, 0, 1, 1), ["left two thirds"] = (0, 0, 2 * third, 1), ["right two thirds"] = (third, 0, 1, 1)
    };
    public static bool Knows(string spot) => spots.ContainsKey(spot);

    static Native.Rc Work(IntPtr monitor)
    {
        var mi = new Native.MonitorInfo { size = Marshal.SizeOf<Native.MonitorInfo>() };
        Native.GetMonitorInfoW(monitor, ref mi);
        return mi.work;
    }

    /// Null when it's minimized or can't be told.
    public static Place? Where(IntPtr h)
    {
        if (IsIconic(h) || DwmGetWindowAttribute(h, 9, out Native.Rc r, 16) != 0 && !GetWindowRect(h, out r)) return null;
        var on = Display.Monitor(h);
        var w = Work(on);
        double wide = Math.Max(1, w.R - w.L), high = Math.Max(1, w.B - w.T);
        static double Part(double v) => Math.Round(Math.Clamp(v, -0.5, 1.5), 4);
        return new() { Monitor = Display.Device(on), L = Part((r.L - w.L) / wide), T = Part((r.T - w.T) / high), R = Part((r.R - w.L) / wide), B = Part((r.B - w.T) / high), Full = IsZoomed(h) };
    }

    static Native.Rc On(Native.Rc w, double l, double t, double r, double b) => new() { L = w.L + (int)Math.Round((w.R - w.L) * l), T = w.T + (int)Math.Round((w.B - w.T) * t), R = w.L + (int)Math.Round((w.R - w.L) * r), B = w.T + (int)Math.Round((w.B - w.T) * b) };

    public static void Put(IntPtr h, Place p)
    {
        // One that isn't connected anymore: the same part of the one it's on now.
        var on = Display.Find(p.Monitor) is var m && m != 0 ? m : Display.Monitor(h);
        // A maximized one only has to be on the right monitor first.
        Others.Put(h, p.Full ? On(Work(on), .15, .15, .85, .85) : On(Work(on), p.L, p.T, p.R, p.B));
        if (p.Full) ShowWindow(h, 3);
    }

    /// On the monitor it's on already.
    public static void Put(IntPtr h, string spot) { var (l, t, r, b) = spots[spot]; Others.Put(h, On(Work(Display.Monitor(h)), l, t, r, b)); }

    // ---------- back to how it was ----------
    static List<(IntPtr h, Place p)> before = [];
    public static bool CanGoBack { get { lock (spots) return before.Any(b => Native.IsWindow(b.h)); } }

    /// Before something moves. Once back, the same thing gets you there again.
    public static void Remember(IEnumerable<IntPtr> windows)
    {
        var now = windows.Distinct().Select(h => (h, p: Where(h))).Where(x => x.p != null).Select(x => (x.h, x.p!)).ToList();
        lock (spots) before = now;
    }

    public static void GoBack()
    {
        List<(IntPtr h, Place p)> to;
        lock (spots) to = before.Where(b => Native.IsWindow(b.h)).ToList();
        Remember(to.Select(b => b.h));
        for (int i = to.Count - 1; i >= 0; i--) Put(to[i].h, to[i].p); // the one in front last
    }

    // ---------- all of them ----------
    /// Where each app's windows are, front ones first.
    public static Dictionary<string, List<Place>> Now(List<OpenWindow> windows, List<AppEntry> apps)
    {
        var res = new Dictionary<string, List<Place>>();
        foreach (var w in windows)
            if (apps.FirstOrDefault(a => OpenWindows.Belongs(w, a)) is { } a && Where(w.Handle) is { } p)
            {
                if (!res.TryGetValue(a.Id, out var all)) res[a.Id] = all = [];
                if (all.Count < 6) all.Add(p);
            }
        return res;
    }

    /// Puts every app where it belongs, and waits for the ones that are still starting. Returns what didn't work.
    public static string? Restore(List<(AppEntry app, List<Place> places)> want)
    {
        List<OpenWindow> Of(List<OpenWindow> all, AppEntry a) => all.Where(w => OpenWindows.Belongs(w, a)).ToList();
        var first = OpenWindows.All();
        Remember(want.SelectMany(w => Of(first, w.app)).Select(w => w.Handle));
        var late = want.Where(w => Of(first, w.app).Count == 0).ToList();
        void Arrange((AppEntry app, List<Place> places) x, List<OpenWindow> all)
        {
            var mine = Of(all, x.app);
            for (int i = Math.Min(mine.Count, x.places.Count) - 1; i >= 0; i--) if (!Native.Admins(mine[i].Handle)) Put(mine[i].Handle, x.places[i]);
        }
        foreach (var x in Enumerable.Reverse(want)) if (!late.Contains(x)) Arrange(x, first);
        // New ones often show something small first, and put themselves where they were last. So once more when that's over.
        var seen = new HashSet<string>();
        long stop = Environment.TickCount64 + 20_000, last = Environment.TickCount64;
        while (late.Count > 0 && Environment.TickCount64 < stop && (seen.Count < late.Count || Environment.TickCount64 - last < 1500))
        {
            Thread.Sleep(250);
            var all = OpenWindows.All();
            foreach (var x in late) if (!seen.Contains(x.app.Id) && Of(all, x.app).Count > 0) { seen.Add(x.app.Id); last = Environment.TickCount64; Arrange(x, all); }
        }
        var now = OpenWindows.All();
        foreach (var x in Enumerable.Reverse(late)) Arrange(x, now);
        var locked = want.Where(x => Of(now, x.app) is { Count: > 0 } mine && mine.All(w => Native.Admins(w.Handle))).Select(x => x.app.Name).ToList();
        var missing = late.Where(x => Of(now, x.app).Count == 0).Select(x => x.app.Name).ToList();
        return locked.Count > 0 ? $"Windows doesn't let {string.Join(" and ", locked)} be moved. It runs as administrator" : missing.Count > 0 ? $"{string.Join(" and ", missing)} didn't open in time" : null;
    }
}
