using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Winnow;

/// Windows that would be flashing on the taskbar: a message came in, or something is done. All on the interface's thread.
static class Wants
{
    [DllImport("user32")] static extern bool RegisterShellHookWindow(IntPtr h);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessageW(string s);
    [DllImport("user32")] static extern bool GetWindowRect(IntPtr h, out Native.Rc r);
    [DllImport("user32")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
    [DllImport("ntdll")] static extern int NtQueryWnfStateData(ref ulong name, IntPtr type, IntPtr scope, out uint stamp, out int data, ref uint size);

    static readonly HashSet<IntPtr> waiting = [];
    static uint message;
    public static event Action? Changed;
    public static event Action<IntPtr>? Called;
    public static event Action? Moved; // a window opened, closed or came forward

    public static bool Any(IEnumerable<OpenWindow> of) => of.Any(w => waiting.Contains(w.Handle));
    public static bool Has(IntPtr h) => waiting.Contains(h);

    public static void Start(IntPtr hwnd)
    {
        message = RegisterWindowMessageW("SHELLHOOK");
        if (!RegisterShellHookWindow(hwnd)) Log.Write("wants: couldn't listen");
        OpenWindows.Fronted += Seen;
    }

    public static void Heard(int msg, IntPtr what, IntPtr h)
    {
        if (msg == 0 || (uint)msg != message) return;
        int code = (int)what;
        if (code is 1 or 2 or 4 or 0x8004 || code == 6 && OpenWindows.IsFolder(h)) Moved?.Invoke();
        if (code == 0x8006) // flashing
        {
            if (h == IntPtr.Zero || h == Native.GetForegroundWindow() || !OpenWindows.Listed(h)) return;
            if (!waiting.Add(h)) return;
            Changed?.Invoke();
            Called?.Invoke(h);
        }
        else if (code == 2) Seen(h); // it's gone
    }

    public static void Seen(IntPtr h) { if (waiting.Remove(h)) Changed?.Invoke(); }

    /// A game or a video that has the whole screen. A maximized window doesn't count, though without a taskbar it's just as large.
    public static bool FullScreen()
    {
        if (WinKey.GameIsFullScreen()) return true;
        var h = Native.GetForegroundWindow();
        var mi = new Native.MonitorInfo { size = Marshal.SizeOf<Native.MonitorInfo>() };
        if (h == IntPtr.Zero || !OpenWindows.Listed(h) || !GetWindowRect(h, out var r) || !Native.GetMonitorInfoW(MonitorFromWindow(h, 2), ref mi)) return false;
        bool covers = r.L <= mi.monitor.L && r.T <= mi.monitor.T && r.R >= mi.monitor.R && r.B >= mi.monitor.B;
        return covers && ((long)Native.GetWindowLongPtr(h, -16) & 0x01000000) == 0;
    }

    /// Do not disturb. Windows has no official way to ask; when this one stops working, it counts as off.
    public static bool Quiet()
    {
        try
        {
            ulong name = 0x0D83063EA3BF1C75;
            uint size = 4;
            return NtQueryWnfStateData(ref name, 0, 0, out _, out int on, ref size) == 0 && size == 4 && on is 1 or 2;
        }
        catch { return false; }
    }
}
