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
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int v, int size);

    [ComImport, Guid("7E5FE3D9-985F-4908-91F9-EE19F9FD1514")] class Visibility { }
    [ComImport, Guid("2246EA2D-CAEA-4444-A3C4-6DE827E44313"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVisibility
    {
        [PreserveSig] int GetAppVisibilityOnMonitor(IntPtr mon, out int mode);
        [PreserveSig] int IsLauncherVisible(out int visible);
    }

    public static bool On;
    readonly Launcher launcher;
    readonly WinEvent heard; // kept, or .NET would clean it up while Windows still calls it
    IVisibility? visibility;
    long last;

    public StartMenu(Launcher launcher)
    {
        this.launcher = launcher;
        heard = (_, _, h, _, _, _, _) => { if (On) Came(h); };
        SetWinEventHook(3, 3, IntPtr.Zero, heard, 0, 0, 2); // whenever another program's window comes to the front
        try { visibility = (IVisibility)new Visibility(); } catch (Exception ex) { Log.Write("start visibility", ex); }
    }

    void Came(IntPtr h)
    {
        try
        {
            Native.GetWindowThreadProcessId(h, out uint pid);
            string who = Path.GetFileName(Native.ProcessPath(pid));
            // With its search box ready, Start in Windows 11 can come to the front as the search app.
            bool start = who.Equals("StartMenuExperienceHost.exe", StringComparison.OrdinalIgnoreCase) ||
                         who.Equals("SearchHost.exe", StringComparison.OrdinalIgnoreCase) && visibility != null && visibility.IsLauncherVisible(out int seen) == 0 && seen != 0;
            long now = Environment.TickCount64;
            if (!start || now - last < 700 || now - WinKey.StartWanted < 1500) return;
            last = now;
            if (now - launcher.ClosedAt < 500) // pressed while Winnow was open, so this was to close it
            {
                Native.Send(Native.Key(0x1B, false), Native.Key(0x1B, true));
                return;
            }
            var under = Under();
            if (!WinKey.InGames && Covers(under)) return;
            Take(under, 6);
        }
        catch (Exception ex) { Log.Write("start", ex); }
    }

    /// Coming to the front makes Start close by itself. Windows only allows that to whoever had the last key press, so press one that means nothing.
    void Take(IntPtr under, int tries)
    {
        Native.Send(Native.Key(WinKey.Unassigned, false), Native.Key(WinKey.Unassigned, true));
        launcher.Open(under);
        if (launcher.InFront) return;
        if (tries > 0) Motion.Soon(() => { if (launcher.IsOpen && !launcher.InFront) Take(under, tries - 1); }, 50);
        else Log.Write("start kept the focus");
    }

    /// The window that was in front before Start, to go back to afterwards.
    static IntPtr Under()
    {
        IntPtr res = IntPtr.Zero;
        var name = new StringBuilder(80);
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h) || IsIconic(h) || DwmGetWindowAttribute(h, 14, out int hidden, 4) == 0 && hidden != 0) return true;
            if (((long)Native.GetWindowLongPtr(h, -20) & 0x08000080) != 0) return true; // tool windows, and ones that can't take the keyboard
            Native.GetWindowThreadProcessId(h, out uint pid);
            GetClassNameW(h, name, name.Capacity);
            if (pid == Environment.ProcessId || name.ToString() is "Windows.UI.Core.CoreWindow" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "XamlExplorerHostIslandWindow") return true;
            if (name.ToString() is not ("Progman" or "WorkerW")) res = h;
            return false;
        }, IntPtr.Zero);
        return res;
    }

    /// Whether it fills its monitor without a title bar, the way games do.
    static bool Covers(IntPtr h)
    {
        var mi = new Native.MonitorInfo { size = Marshal.SizeOf<Native.MonitorInfo>() };
        if (h == IntPtr.Zero || !GetWindowRect(h, out var r) || !Native.GetMonitorInfoW(MonitorFromWindow(h, 2), ref mi)) return false;
        return ((long)Native.GetWindowLongPtr(h, -16) & 0xC00000) != 0xC00000 && r.L <= mi.monitor.L && r.T <= mi.monitor.T && r.R >= mi.monitor.R && r.B >= mi.monitor.B;
    }
}
