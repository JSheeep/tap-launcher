using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace Winnow;

/// Turns a solo tap of the Windows key into an event. Win+E, Win+Shift+S and every other
/// combination are passed straight through. If this process stops, Windows drops the hook
/// and the key goes back to opening the normal Start menu.
/// While an administrator's window has the keyboard, Windows keeps its keys from the hook. It does still pass on shortcuts,
/// so then the Windows key by itself is one: Winnow borrows the keyboard for as long as it's held, and hears the rest as usual.
sealed class WinKey
{
    const int LWin = 0x5B, RWin = 0x5C;
    public const ushort Unassigned = 0xE8; // a key code with no meaning; makes Windows see "Win + something"
    readonly Action tapped;
    readonly Native.HookProc proc;
    readonly WinEvent fronted; // both kept, or .NET would clean them up while Windows still calls them
    IntPtr hook, spot, lender; // the window that borrows, and whose it was
    bool asked; // the shortcut is there now
    bool down, combo;
    uint lastDown;
    public volatile bool Installed;
    public static volatile bool InGames; // open over full-screen games too
    static IntPtr from;
    /// The administrator's window that the last press came from, if it did.
    public static IntPtr From() => Interlocked.Exchange(ref from, IntPtr.Zero);

    delegate void WinEvent(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint thread, uint time);
    [DllImport("user32")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEvent fn, uint pid, uint tid, uint flags);
    [DllImport("user32")] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
    [DllImport("user32")] static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowExW(uint ex, string kind, string name, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr app, IntPtr more);

    static long startWanted = -10_000;
    public static long StartWanted => Interlocked.Read(ref startWanted); // when Start was last asked for on purpose

    public WinKey(Action onTap)
    {
        tapped = onTap;
        proc = OnKey;
        fronted = (_, _, h, _, _, _, _) => Fronted(h);
        new Thread(Loop) { IsBackground = true, Name = "win-key", Priority = ThreadPriority.Highest }.Start();
    }

    const uint Again = 0x8001;
    static volatile uint me; // the thread that listens
    [DllImport("kernel32")] static extern uint GetCurrentThreadId();
    [DllImport("user32")] static extern bool PostThreadMessageW(uint thread, uint m, IntPtr w, IntPtr l);
    /// Right away, instead of within half a minute: after sleep, after unlocking, or when Start opened although it shouldn't have.
    public static void Renew() { if (me != 0) PostThreadMessageW(me, Again, 0, 0); }

    void Loop()
    {
        Install();
        // Windows can silently drop a hook (after sleep, or if the PC stalls), so renew it now and then.
        Native.SetTimer(IntPtr.Zero, UIntPtr.Zero, 30000, IntPtr.Zero);
        // On screen as far as Windows is concerned, since only that can have the keyboard, but there's nothing to see.
        spot = CreateWindowExW(0x80080, "Static", "Winnow key", 0x90000000, 0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        if (spot == IntPtr.Zero || SetWinEventHook(3, 3, IntPtr.Zero, fronted, 0, 0, 0) == IntPtr.Zero) Log.Write("win key: can't watch the front window");
        Fronted(Native.GetForegroundWindow());
        me = GetCurrentThreadId();
        while (Native.GetMessageW(out var m, IntPtr.Zero, 0, 0) > 0)
        {
            if (m.message == Again) { (down, combo) = (false, false); Install(); }
            if (m.message == 0x113)
            {
                if (down && Native.GetAsyncKeyState(LWin) >= 0 && Native.GetAsyncKeyState(RWin) >= 0) { down = false; Return(); } // its release was never heard
                if (!down) Install();
            }
            if (m.message == 0x312) Borrow();
            Native.DispatchMessageW(ref m);
        }
    }

    /// Only while it's needed: anywhere else the hook hears everything, and would hear this twice.
    void Fronted(IntPtr h)
    {
        Typist.Forget();
        bool needed = h != IntPtr.Zero && h != spot && Native.Admins(h);
        if (needed == asked || h == spot) return;
        asked = needed;
        for (int i = 0; i < 2; i++)
            if (needed) RegisterHotKey(IntPtr.Zero, 1 + i, 0x4008, (uint)(LWin + i)); else UnregisterHotKey(IntPtr.Zero, 1 + i);
    }

    /// The Windows key went down. Start opens when it comes up again, unless another key came in between, and Windows only takes that one
    /// from whoever has the keyboard. So get that first.
    void Borrow()
    {
        var h = Native.GetForegroundWindow();
        if (down || h == spot || !Native.Admins(h) || !InGames && (GameIsFullScreen() || StartMenu.Covers(h))) return;
        if (!Native.SetForegroundWindow(spot) || Native.GetForegroundWindow() != spot) return;
        lender = h;
        (down, combo, lastDown) = (true, false, (uint)Environment.TickCount);
        Native.Send(Native.Key(Unassigned, false), Native.Key(Unassigned, true));
    }

    /// It was for something else, like Win+E or Win+Left, and those are about the window you're in.
    void Return()
    {
        if (lender == IntPtr.Zero) return;
        if (Native.GetForegroundWindow() == spot) Native.SetForegroundWindow(lender);
        lender = IntPtr.Zero;
    }

    void Install()
    {
        var fresh = Native.SetWindowsHookExW(13, proc, Native.GetModuleHandleW(null), 0);
        if (fresh == IntPtr.Zero) return;
        if (hook != IntPtr.Zero) Native.UnhookWindowsHookEx(hook);
        hook = fresh;
        Installed = true;
    }

    IntPtr OnKey(int code, IntPtr w, IntPtr l)
    {
        if (code == 0)
        {
            var k = Marshal.PtrToStructure<Native.KbdHook>(l);
            if (k.extra != Native.Marker)
            {
                bool isUp = (int)w is 0x101 or 0x105;
                if (k.vk is LWin or RWin)
                {
                    if (!isUp)
                    {
                        // A gap means a new press, even if the last release was never seen (Win+L does that).
                        if (!down || k.time - lastDown > 1200) combo = OtherModifierHeld();
                        down = true;
                        lastDown = k.time;
                    }
                    else
                    {
                        bool solo = down && !combo;
                        down = false;
                        if (!solo) Return();
                        if (solo && !InGames && GameIsFullScreen()) Interlocked.Exchange(ref startWanted, Environment.TickCount64);
                        else if (solo)
                        {
                            // Swap the release for "dummy key, then release" so Start stays closed.
                            if (Native.Send(Native.Key(Unassigned, false), Native.Key(Unassigned, true), Native.Key((ushort)k.vk, true, true)))
                            {
                                Interlocked.Exchange(ref from, lender);
                                lender = IntPtr.Zero;
                                tapped();
                                return 1;
                            }
                        }
                    }
                }
                else if (!isUp)
                {
                    if (down) combo = true;
                    Return();
                    if (down) Typist.Forget(); else if (Typist.Hear(k)) return 1;
                    if (k.vk == 0x1B && Native.GetAsyncKeyState(0x11) < 0) Interlocked.Exchange(ref startWanted, Environment.TickCount64); // Ctrl+Esc
                }
            }
        }
        return Native.CallNextHookEx(hook, code, w, l);
    }

    static bool OtherModifierHeld()
    {
        foreach (int vk in new[] { 0x10, 0x11, 0x12 })
            if (Native.GetAsyncKeyState(vk) < 0) return true;
        return false;
    }

    public static bool GameIsFullScreen() => Native.SHQueryUserNotificationState(out int s) == 0 && s == 3;
}
