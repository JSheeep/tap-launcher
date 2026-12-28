using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;

namespace Winnow;

/// Catches a click on the taskbar's Start button before Windows gets it, so Start never shows.
/// It listens to the mouse only while the pointer is on the taskbar, so games and everything else are left alone.
/// When it doesn't know where the button is, the click goes through, and StartMenu closes Start instead.
sealed class StartButton
{
    delegate IntPtr MouseProc(int code, IntPtr w, IntPtr l);
    [StructLayout(LayoutKind.Sequential)] struct MouseHook { public Native.Pt at; public uint data, flags, time; public UIntPtr extra; }
    [DllImport("user32", SetLastError = true)] static extern IntPtr SetWindowsHookExW(int id, MouseProc fn, IntPtr mod, uint thread);
    [DllImport("user32")] static extern IntPtr WindowFromPoint(Native.Pt p);
    [DllImport("user32")] static extern IntPtr GetAncestor(IntPtr h, uint which);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassNameW(IntPtr h, StringBuilder s, int n);

    readonly Action clicked;
    readonly MouseProc proc; // kept, or .NET would clean it up while Windows still calls it
    readonly Dictionary<IntPtr, AutomationElement> found = [];
    readonly object gate = new();
    IntPtr hook;
    bool pressed;
    Native.Rc spot;
    long seen = -10_000; // when the button was last where `spot` says
    int looking;
    bool failed;

    public StartButton(Action onClick)
    {
        clicked = onClick;
        proc = OnMouse;
        new Thread(Loop) { IsBackground = true, Name = "start-button", Priority = ThreadPriority.AboveNormal }.Start();
    }

    void Loop()
    {
        Native.SetTimer(IntPtr.Zero, UIntPtr.Zero, 80, IntPtr.Zero);
        while (Native.GetMessageW(out var m, IntPtr.Zero, 0, 0) > 0)
        {
            if (m.message == 0x113) Check();
            Native.DispatchMessageW(ref m);
        }
    }

    void Check()
    {
        var bar = StartMenu.On && Native.GetCursorPos(out var p) ? Taskbar(p) : IntPtr.Zero;
        if (bar != IntPtr.Zero)
        {
            if (hook == IntPtr.Zero) hook = SetWindowsHookExW(14, proc, Native.GetModuleHandleW(null), 0);
            if (Interlocked.Exchange(ref looking, 1) == 0) Task.Run(() => { try { Find(bar); } finally { Volatile.Write(ref looking, 0); } });
        }
        else if (hook != IntPtr.Zero && !pressed)
        {
            Native.UnhookWindowsHookEx(hook);
            hook = IntPtr.Zero;
            lock (gate) seen = -10_000;
        }
    }

    static IntPtr Taskbar(Native.Pt p)
    {
        var top = GetAncestor(WindowFromPoint(p), 2);
        var name = new StringBuilder(80);
        GetClassNameW(top, name, name.Capacity);
        return name.ToString() is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" ? top : IntPtr.Zero;
    }

    /// Asks Windows where the button is. It moves as apps open and close, so this repeats while the pointer is there.
    void Find(IntPtr bar)
    {
        try
        {
            if (!found.TryGetValue(bar, out var button))
            {
                button = AutomationElement.FromHandle(bar).FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "StartButton"));
                if (button == null) { if (!failed) { failed = true; Log.Write("start: couldn't find its button"); } return; }
                found[bar] = button;
            }
            var r = button.Current.BoundingRectangle;
            if (r.IsEmpty || r.Width < 4) return;
            lock (gate)
            {
                spot = new() { L = (int)r.Left, T = (int)r.Top, R = (int)r.Right, B = (int)r.Bottom };
                seen = Environment.TickCount64;
            }
        }
        catch (Exception ex)
        {
            found.Remove(bar); // the taskbar restarted
            if (!failed) { failed = true; Log.Write("start button", ex); }
        }
    }

    bool On(Native.Pt p)
    {
        lock (gate) return Environment.TickCount64 - seen < 600 && p.X >= spot.L && p.X < spot.R && p.Y >= spot.T && p.Y < spot.B;
    }

    IntPtr OnMouse(int code, IntPtr w, IntPtr l)
    {
        if (code == 0 && (int)w is 0x201 or 0x202)
        {
            var at = Marshal.PtrToStructure<MouseHook>(l).at;
            if ((int)w == 0x201) { if (pressed = On(at)) return 1; }
            else if (pressed)
            {
                pressed = false;
                // Whoever had the last key press may come to the front, so press one that means nothing.
                if (On(at)) { Native.Send(Native.Key(WinKey.Unassigned, false), Native.Key(WinKey.Unassigned, true)); clicked(); }
                return 1;
            }
        }
        return Native.CallNextHookEx(hook, code, w, l);
    }
}
