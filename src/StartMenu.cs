using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Threading;

namespace Winnow;

/// Opens Winnow when Start opens anyway: from its button on the taskbar, or because an administrator's window was in front,
/// where Windows hides the Windows key from ordinary apps. Start itself is an ordinary app, so the moment it's
/// in front Winnow can take over from it, without needing administrator rights of its own.
sealed class StartMenu
{
    delegate void WinEvent(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint thread, uint time);
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEvent fn, uint pid, uint tid, uint flags);
    [DllImport("user32")] static extern bool EnumWindows(EnumProc f, IntPtr l);
    [DllImport("user32")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32")] static extern bool GetWindowRect(IntPtr h, out Native.Rc r);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassNameW(IntPtr h, StringBuilder s, int n);
    [DllImport("user32")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
    [DllImport("user32")] static extern IntPtr WindowFromPoint(Native.Pt p);
    [DllImport("user32")] static extern IntPtr GetAncestor(IntPtr h, uint which);
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int v, int size);

    [ComImport, Guid("7E5FE3D9-985F-4908-91F9-EE19F9FD1514")] class Visibility { }
    [ComImport, Guid("2246EA2D-CAEA-4444-A3C4-6DE827E44313"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVisibility
    {
        [PreserveSig] int GetAppVisibilityOnMonitor(IntPtr mon, out int mode);
        [PreserveSig] int IsLauncherVisible(out int visible);
        [PreserveSig] int Advise([MarshalAs(UnmanagedType.Interface)] IVisibilityEvents to, out int cookie);
        [PreserveSig] int Unadvise(int cookie);
    }

    [ComImport, Guid("6584CE6B-7D82-49C2-89C9-C6BC02BA8C38"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVisibilityEvents
    {
        [PreserveSig] int AppVisibilityOnMonitorChanged(IntPtr mon, int before, int now);
        [PreserveSig] int LauncherVisibilityChange(int visible);
    }

    /// Windows calls this from a thread of its own when Start comes or goes.
    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    sealed class Ear(Action<bool> start) : IVisibilityEvents
    {
        public int AppVisibilityOnMonitorChanged(IntPtr mon, int before, int now) => 0;
        public int LauncherVisibilityChange(int visible) { start(visible != 0); return 0; }
    }

    public static bool On;
    readonly Launcher launcher;
    readonly WinEvent heard; // kept, or .NET would clean it up while Windows still calls it
    readonly Ear? ear;
    IVisibility? visibility;
    bool busy; // closing Start right now
    IntPtr front; // the last window with the keyboard that wasn't Start
    int told; // lines written about why it did or didn't, so the log stays short

    public StartMenu(Launcher launcher)
    {
        this.launcher = launcher;
        heard = (_, _, h, _, _, _, _) => { if (On) Came(h, false); if (h != IntPtr.Zero && !IsStart(Who(h))) front = h; };
        front = Native.GetForegroundWindow();
        if (SetWinEventHook(3, 3, IntPtr.Zero, heard, 0, 0, 2) == IntPtr.Zero) Log.Write("start: can't watch the front window"); // whenever another program's window comes to the front
        // Two ways to notice, because which window Start comes up with differs between versions of Windows.
        try
        {
            visibility = (IVisibility)new Visibility();
            ear = new Ear(on => { if (on && On) launcher.Dispatcher.BeginInvoke(() => Came(Native.GetForegroundWindow(), true)); });
            if (visibility.Advise(ear, out _) is var no and not 0) Log.Write($"start: Windows won't say when it opens, {no:x8}");
        }
        catch (Exception ex) { Log.Write("start visibility", ex); }
    }

    void Tell(string what) { if (told++ < 40) Log.Write("start: " + what); }

    static string Who(IntPtr h)
    {
        Native.GetWindowThreadProcessId(h, out uint pid);
        return Path.GetFileName(Native.ProcessPath(pid));
    }
    string Holder()
    {
        string who = Who(front);
        return (who == "" ? "nothing" : who) + (Native.Admins(front) ? ", as administrator" : "") + (Native.Seen(front) ? "" : ", out of sight");
    }

    static bool IsStart(string who) => who.Equals("StartMenuExperienceHost.exe", StringComparison.OrdinalIgnoreCase) || who.Equals("SearchHost.exe", StringComparison.OrdinalIgnoreCase);

    bool Showing => visibility != null && visibility.IsLauncherVisible(out int seen) == 0 && seen != 0;

    /// Whether the mouse is on the taskbar. Then Start was clicked, and there's no game to stay out of the way of.
    static bool OnTaskbar()
    {
        if (!Native.GetCursorPos(out var p)) return false;
        var name = new StringBuilder(80);
        GetClassNameW(StartIcon.Beneath(GetAncestor(WindowFromPoint(p), 2)), name, name.Capacity);
        return name.ToString() is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd";
    }

    void Came(IntPtr h, bool sure)
    {
        try
        {
            string who = Who(h);
            // With its search box ready, Start in Windows 11 can come to the front as the search app.
            bool start = sure || who.Equals("StartMenuExperienceHost.exe", StringComparison.OrdinalIgnoreCase) || IsStart(who) && Showing;
            long now = Environment.TickCount64;
            // The same opening is noticed twice, and the second time can come after it was dealt with. How long ago the last one was
            // doesn't matter: a quick click to close Winnow opens Start again right away.
            if (!start || busy || !Showing && !IsStart(Who(Native.GetForegroundWindow()))) return;
            if (now - WinKey.StartWanted < 1500) return; // asked for
            if (now - launcher.ClosedAt < 700) { Shut(() => { }); return; } // pressed while Winnow was open, so this was to close it
            var under = Under();
            if (!WinKey.InGames && !OnTaskbar() && under != Native.Desktop && Covers(under)) { Tell($"left alone, {Who(under)} fills the screen"); return; }
            WinKey.Renew(); // it may not have heard the key
            Tell($"opened as {(who == "" ? "an unknown window" : who)}{(sure ? ", Windows said so" : "")}. Taking over from {Holder()}");
            Shut(() => Take(under, 6, true));
        }
        catch (Exception ex) { Log.Write("start", ex); }
    }

    /// Closes Start and waits until it's gone. It doesn't let go of the keyboard while it's open, so opening over it would leave both on screen.
    /// Keys go to whatever is in front, so only when that's Start itself.
    void Shut(Action then, int turn = 0)
    {
        bool front = IsStart(Who(Native.GetForegroundWindow()));
        busy = (front || Showing) && turn < 45;
        if (!front && !Showing) { then(); return; }
        if (turn == 45) { Tell("it wouldn't close, so it was left open"); return; }
        if (front && (turn is 0 or 8)) Native.Send(Native.Key(0x1B, false), Native.Key(0x1B, true)); // Esc
        else if (front && turn == 20) Native.Send(Native.Key(0x5B, false, true), Native.Key(0x5B, true, true)); // or the Windows key, which closes it too
        Motion.Soon(() => Shut(then, turn + 1), 15);
    }

    /// Windows only lets whoever had the last key press come to the front, so press one that means nothing.
    void Take(IntPtr under, int tries, bool first = false)
    {
        Native.Send(Native.Key(WinKey.Unassigned, false), Native.Key(WinKey.Unassigned, true));
        launcher.Open(under, true);
        // As Start goes, Windows hands the keyboard back to the window before it, which can be a moment after this.
        if (first) Motion.Soon(() => { if (!launcher.IsOpen && Environment.TickCount64 - launcher.ClosedAt < 200) Take(under, tries); }, 180);
        if (launcher.InFront) return;
        if (tries > 0) Motion.Soon(() => { if (launcher.IsOpen && !launcher.InFront) Take(under, tries - 1); }, 50);
        else Tell($"kept the focus, {Who(Native.GetForegroundWindow())} is in front");
    }

    /// The window that was in front before Start, to go back to afterwards. When that isn't on screen, it's the highest one that is.
    IntPtr Under()
    {
        if (Native.Seen(front) && !Aside(front)) return OnDesktop(front) ? Native.Desktop : front;
        bool hidden = Native.IsWindow(front) && !Native.Seen(front) && Native.Admins(front);
        IntPtr res = Native.Desktop;
        EnumWindows((h, _) =>
        {
            if (!Native.Seen(h) || Aside(h)) return true;
            // Going from one administrator's window to another would have the Windows key open Start again next time.
            if (!OnDesktop(h) && !(hidden && Native.Admins(h))) res = h;
            return false;
        }, IntPtr.Zero);
        return res;
    }

    static string Kind(IntPtr h) { var name = new StringBuilder(80); GetClassNameW(h, name, name.Capacity); return name.ToString(); }
    static bool OnDesktop(IntPtr h) => Kind(h) is "Progman" or "WorkerW";

    /// Winnow's own windows, the taskbar, Start, and tool windows or ones that can't take the keyboard.
    static bool Aside(IntPtr h)
    {
        if (OnDesktop(h)) return false;
        Native.GetWindowThreadProcessId(h, out uint pid);
        return ((long)Native.GetWindowLongPtr(h, -20) & 0x08000080) != 0 || pid == Environment.ProcessId || Kind(h) is "Windows.UI.Core.CoreWindow" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "XamlExplorerHostIslandWindow" || IsStart(Who(h));
    }

    /// Whether it fills its monitor without a title bar, the way games do.
    public static bool Covers(IntPtr h)
    {
        var mi = new Native.MonitorInfo { size = Marshal.SizeOf<Native.MonitorInfo>() };
        if (h == IntPtr.Zero || !GetWindowRect(h, out var r) || !Native.GetMonitorInfoW(MonitorFromWindow(h, 2), ref mi)) return false;
        return ((long)Native.GetWindowLongPtr(h, -16) & 0xC00000) != 0xC00000 && r.L <= mi.monitor.L && r.T <= mi.monitor.T && r.R >= mi.monitor.R && r.B >= mi.monitor.B;
    }
}
