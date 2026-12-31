using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Runtime.InteropServices;
using System.Windows.Automation;

namespace Winnow;

/// Reads from and arranges other apps' windows. All of it can take a while, so none of it is for the interface's thread.
static class Others
{
    [StructLayout(LayoutKind.Sequential)] struct GuiInfo { public int size, flags; public IntPtr active, focus, capture, menu, move, caret; public Native.Rc rc; }
    [DllImport("user32")] static extern bool GetGUIThreadInfo(uint thread, ref GuiInfo g);
    [DllImport("user32")] static extern bool GetWindowRect(IntPtr h, out Native.Rc r);
    [DllImport("user32")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32")] static extern bool IsZoomed(IntPtr h);
    [DllImport("user32")] static extern bool IsIconic(IntPtr h);
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out Native.Rc r, int size);

    /// The part of the window that has the keyboard. Quick, and only known until another window takes over.
    public static IntPtr Focused(IntPtr window)
    {
        var g = new GuiInfo { size = Marshal.SizeOf<GuiInfo>() };
        return GetGUIThreadInfo(Native.GetWindowThreadProcessId(window, out _), ref g) && g.focus != IntPtr.Zero ? g.focus : window;
    }

    /// The text selected there, if the app says. It's asked the way a screen reader would.
    public static string Selected(IntPtr focused)
    {
        try
        {
            var el = AutomationElement.FromHandle(focused);
            var able = new PropertyCondition(AutomationElement.IsTextPatternAvailableProperty, true);
            var tries = new List<AutomationElement> { el };
            if (el.FindFirst(TreeScope.Descendants, new AndCondition(able, new PropertyCondition(AutomationElement.HasKeyboardFocusProperty, true))) is { } f) tries.Add(f);
            if (el.FindFirst(TreeScope.Descendants, able) is { } d) tries.Add(d);
            foreach (var t in tries)
                if (t.TryGetCurrentPattern(TextPattern.Pattern, out var p) && ((TextPattern)p).GetSelection().FirstOrDefault()?.GetText(400) is { } s && s.Trim() != "") return s;
        }
        catch (Exception ex) { Log.Write("selection " + ex.GetType().Name); }
        return "";
    }

    /// Where the open windows are, front to back, without their invisible edges.
    public static List<Native.Rc> Frames()
    {
        var res = new List<Native.Rc>();
        foreach (var w in OpenWindows.All())
            if (!IsIconic(w.Handle) && (DwmGetWindowAttribute(w.Handle, 9, out Native.Rc r, 16) == 0 || GetWindowRect(w.Handle, out r)) && r.R > r.L && r.B > r.T) res.Add(r);
        return res;
    }

    /// Puts two windows next to each other. Share: how much of the width the first one gets.
    public static void Pair(IntPtr a, IntPtr b, double share, Native.Rc area)
    {
        int cut = area.L + (int)((area.R - area.L) * share);
        Put(b, area with { L = cut });
        Put(a, area with { R = cut });
    }

    /// left, right, max, min, or on to the other screen, in the same spot there. False: there's no other one.
    public static bool Place(IntPtr h, string how)
    {
        if (how is "max" or "min") { ShowWindow(h, how == "max" ? 3 : 6); return true; }
        static Native.MonitorInfo Of(IntPtr m) { var mi = new Native.MonitorInfo { size = Marshal.SizeOf<Native.MonitorInfo>() }; Native.GetMonitorInfoW(m, ref mi); return mi; }
        var on = Display.Monitor(h);
        var here = Of(on).work;
        if (how is "left" or "right")
        {
            int half = here.L + (here.R - here.L) / 2;
            Put(h, how == "left" ? here with { R = half } : here with { L = half });
            return true;
        }
        var all = Display.All().OrderBy(m => Of(m).monitor.L).ToList();
        if (all.Count < 2) return false;
        var there = Of(all[(all.IndexOf(on) + 1) % all.Count]).work;
        bool full = IsZoomed(h);
        if (full) ShowWindow(h, 9);
        if (!GetWindowRect(h, out var r)) return true;
        double sx = (there.R - there.L) / (double)Math.Max(1, here.R - here.L), sy = (there.B - there.T) / (double)Math.Max(1, here.B - here.T);
        Put(h, new() { L = there.L + (int)((r.L - here.L) * sx), T = there.T + (int)((r.T - here.T) * sy), R = there.L + (int)((r.R - here.L) * sx), B = there.T + (int)((r.B - here.T) * sy) });
        if (full) ShowWindow(h, 3);
        return true;
    }

    /// Every window down, or back up.
    public static bool All(bool up) { Late.Call(Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!, up ? "UndoMinimizeALL" : "MinimizeAll"); return true; }

    internal static void Put(IntPtr h, Native.Rc to)
    {
        if (IsZoomed(h) || IsIconic(h)) ShowWindow(h, 9);
        for (int i = 0; i < 2; i++) // again once it's there: another monitor can have another scale
        {
            // Windows have an invisible edge to grab them by. Without counting it there'd be a gap between the two.
            Native.Rc edge = default;
            if (GetWindowRect(h, out var all) && DwmGetWindowAttribute(h, 9, out Native.Rc seen, 16) == 0) edge = new() { L = seen.L - all.L, T = seen.T - all.T, R = all.R - seen.R, B = all.B - seen.B };
            Native.SetWindowPos(h, 0, to.L - edge.L, to.T - edge.T, to.R - to.L + edge.L + edge.R, to.B - to.T + edge.T + edge.B, 0x10); // and above the others
        }
    }

    /// Firefox and its relatives have an address instead of an element: theirs come from a file.
    public sealed record Tab(IntPtr Window, string Title, AutomationElement? Element, OpenWindow Of, string Url = "", string Page = "", string Folder = "", string Space = "", bool Away = false);
    static readonly HashSet<string> browsers = new(StringComparer.OrdinalIgnoreCase) { "chrome", "msedge", "brave", "vivaldi", "opera", "arc", "firefox", "zen", "librewolf", "waterfox", "floorp" };
    public static bool Browser(OpenWindow w) => browsers.Contains(Path.GetFileNameWithoutExtension(w.Path));

    /// The open tabs. Doesn't look inside the pages, which is where nearly everything in a browser is.
    public static List<Tab> Tabs(List<OpenWindow> windows, bool fox, bool other)
    {
        var res = new List<Tab>();
        long stop = Environment.TickCount64 + 3000;
        var ask = new CacheRequest { TreeScope = TreeScope.Element };
        ask.Add(AutomationElement.ControlTypeProperty);
        ask.Add(AutomationElement.NameProperty);
        var walk = TreeWalker.ControlViewWalker;
        foreach (var w in windows.Where(w => other && Browser(w) && Sessions.Folder(w.Path) == null).Take(8))
            try
            {
                var todo = new Queue<AutomationElement>([AutomationElement.FromHandle(w.Handle).GetUpdatedCache(ask)]);
                for (int seen = 0; todo.Count > 0 && seen < 3000 && Environment.TickCount64 < stop; seen++)
                {
                    var el = todo.Dequeue();
                    if (el.Cached.ControlType == ControlType.Document) continue;
                    if (el.Cached.ControlType == ControlType.TabItem)
                    {
                        if (el.Cached.Name.Trim() is { Length: > 0 } name) res.Add(new(w.Handle, name, el, w));
                        continue;
                    }
                    for (var c = walk.GetFirstChild(el, ask); c != null; c = walk.GetNextSibling(c, ask)) todo.Enqueue(c);
                }
            }
            catch (Exception ex) { Log.Write("tabs " + ex.GetType().Name); }
        foreach (var of in windows.Where(w => fox && Browser(w) && Sessions.Folder(w.Path) != null).DistinctBy(w => w.Path, StringComparer.OrdinalIgnoreCase))
            try { res.AddRange(Sessions.Of(of.Path).Select(p => new Tab(of.Handle, p.Label, null, of, p.Url, p.Title, p.Folder, p.Space, p.Away))); } catch (Exception ex) { Log.Write("sessions", ex); }
        return res;
    }

    public static void Go(Tab t)
    {
        if (t.Element == null) { Reach(t); return; }
        try
        {
            if (t.Element.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var s)) ((SelectionItemPattern)s).Select();
            else if (t.Element.TryGetCurrentPattern(InvokePattern.Pattern, out var i)) ((InvokePattern)i).Invoke();
        }
        catch (Exception ex) { Log.Write("tab " + ex.GetType().Name); }
    }

    /// The tab a song or video is playing in, going by its title.
    public static Tab? Playing(List<Tab> tabs, string title, string artist)
    {
        static string Bare(string s) => System.Text.RegularExpressions.Regex.Replace(s, @"\s+", " ").Trim();
        title = Bare(title);
        if (title.Length < 3) return null;
        var found = tabs.Where(t => Bare(t.Page != "" ? t.Page : t.Title).Contains(title, StringComparison.OrdinalIgnoreCase)).ToList();
        return found.FirstOrDefault(t => artist != "" && (t.Page + t.Title).Contains(artist, StringComparison.OrdinalIgnoreCase)) ?? found.FirstOrDefault();
    }

    static bool There(Tab t) => OpenWindows.TitleOf(t.Window) is var now && (now.StartsWith(t.Page, StringComparison.Ordinal) || now.StartsWith(t.Title, StringComparison.Ordinal));

    /// The browser finds a tab by itself with % and its address in the address bar, and opens the folder it's in. Zen only does that within a space, and ` with a name goes to another one.
    /// If that comes to nothing, the page opens like a bookmark would.
    static void Reach(Tab t)
    {
        bool Front() => Native.GetForegroundWindow() == t.Window;
        for (int i = 0; i < 20 && !Front(); i++) Thread.Sleep(50);
        if (!Front() || There(t)) return;
        if (t.Url.Length < 1000)
        {
            using var curtain = Curtain.Over(t.Window); // nobody needs to watch it type
            string find = "% " + t.Url;
            // Which space is showing may be a few seconds old, so when one order fails, the other gets a turn.
            if (!t.Away && Say(find)) return;
            if (t.Space != "" && (Try("` " + t.Space, 350, 500) && There(t) || Say(find))) return;
            if (!Front()) return; // someone went on to something else
        }
        Shell.Open(t.Of.Path, false, "\"" + t.Url.Replace("\"", "%22") + "\"");

        bool HasCaret()
        {
            var g = new GuiInfo { size = Marshal.SizeOf<GuiInfo>() };
            return GetGUIThreadInfo(Native.GetWindowThreadProcessId(t.Window, out _), ref g) && g.caret != IntPtr.Zero;
        }
        static void Tap(ushort key) => Native.Send(Native.Key(key, false), Native.Key(key, true));

        // True once the window shows something else.
        bool Say(string what) => Try(what, 280, 500) || Front() && (There(t) || Try(what, 650, 1200));

        bool Try(string what, int look, int wait)
        {
            bool caret = HasCaret();
            string was = OpenWindows.TitleOf(t.Window);
            Native.Send(Native.Key(0x11, false), Native.Key(0x4C, false), Native.Key(0x4C, true), Native.Key(0x11, true)); // Ctrl+L
            // Its address bar is ready once there's a caret, unless there was one in the page already.
            for (int i = 0; i < 25 && (caret || !HasCaret()); i++) Thread.Sleep(10);
            Thread.Sleep(20);
            if (!Front()) return false;
            Native.Send(what.SelectMany(c => new[] { Native.Letter(c, false), Native.Letter(c, true) }).ToArray());
            Thread.Sleep(look); // while it looks
            if (!Front()) return false;
            Tap(0x0D);
            for (int i = 0; i < wait / 20 && Front(); i++) { Thread.Sleep(20); if (OpenWindows.TitleOf(t.Window) != was) { Thread.Sleep(120); return true; } }
            if (There(t)) return true;
            if (Front()) { Tap(0x1B); Tap(0x1B); Thread.Sleep(150); } // or what's typed next lands in what's still open
            return false;
        }
    }
}
