using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace Winnow;

/// Turns a solo tap of the Windows key into an event. Win+E, Win+Shift+S and every other
/// combination are passed straight through. If this process stops, Windows drops the hook
/// and the key goes back to opening the normal Start menu.
sealed class WinKey
{
    const int LWin = 0x5B, RWin = 0x5C;
    public const ushort Unassigned = 0xE8; // a key code with no meaning; makes Windows see "Win + something"
    readonly Action tapped;
    readonly Native.HookProc proc;
    IntPtr hook;
    bool down, combo;
    uint lastDown;
    public volatile bool Installed;
    public static volatile bool InGames; // open over full-screen games too
    static long startWanted = -10_000;
    public static long StartWanted => Interlocked.Read(ref startWanted); // when Start was last asked for on purpose

    public WinKey(Action onTap)
    {
        tapped = onTap;
        proc = OnKey;
        new Thread(Loop) { IsBackground = true, Name = "win-key", Priority = ThreadPriority.Highest }.Start();
    }

    void Loop()
    {
        Install();
        // Windows can silently drop a hook (after sleep, or if the PC stalls), so renew it now and then.
        Native.SetTimer(IntPtr.Zero, UIntPtr.Zero, 30000, IntPtr.Zero);
        while (Native.GetMessageW(out var m, IntPtr.Zero, 0, 0) > 0)
        {
            if (m.message == 0x113 && !down) Install();
            Native.DispatchMessageW(ref m);
        }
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
                        if (solo && !InGames && GameIsFullScreen()) Interlocked.Exchange(ref startWanted, Environment.TickCount64);
                        else if (solo)
                        {
                            // Swap the release for "dummy key, then release" so Start stays closed.
                            if (Native.Send(Native.Key(Unassigned, false), Native.Key(Unassigned, true), Native.Key((ushort)k.vk, true, true)))
                            {
                                tapped();
                                return 1;
                            }
                        }
                    }
                }
                else if (!isUp)
                {
                    if (down) combo = true;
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
