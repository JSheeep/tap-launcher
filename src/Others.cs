using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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

    static void Put(IntPtr h, Native.Rc to)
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

    public sealed record Tab(IntPtr Window, string Title, AutomationElement Element, OpenWindow Of);
    static readonly HashSet<string> browsers = new(StringComparer.OrdinalIgnoreCase) { "chrome", "msedge", "brave", "vivaldi", "opera", "arc", "firefox", "zen", "librewolf", "waterfox", "floorp" };
    public static bool Browser(OpenWindow w) => browsers.Contains(Path.GetFileNameWithoutExtension(w.Path));

    /// The open tabs. Doesn't look inside the pages, which is where nearly everything in a browser is.
    public static List<Tab> Tabs(List<OpenWindow> windows)
    {
        var res = new List<Tab>();
        long stop = Environment.TickCount64 + 3000;
        var ask = new CacheRequest { TreeScope = TreeScope.Element };
        ask.Add(AutomationElement.ControlTypeProperty);
        ask.Add(AutomationElement.NameProperty);
        var walk = TreeWalker.ControlViewWalker;
        foreach (var w in windows.Where(Browser).Take(8))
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
        return res;
    }

    public static void Go(Tab t)
    {
        try
        {
            if (t.Element.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var s)) ((SelectionItemPattern)s).Select();
            else if (t.Element.TryGetCurrentPattern(InvokePattern.Pattern, out var i)) ((InvokePattern)i).Invoke();
        }
        catch (Exception ex) { Log.Write("tab " + ex.GetType().Name); }
    }
}
