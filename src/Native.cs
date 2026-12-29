using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Winnow;

static class Native
{
    public delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);

    [StructLayout(LayoutKind.Sequential)] public struct KbdHook { public uint vk, scan, flags, time; public UIntPtr extra; }
    [StructLayout(LayoutKind.Sequential)] public struct Msg { public IntPtr hwnd; public uint message; public IntPtr w, l; public uint time; public int x, y; }
    [StructLayout(LayoutKind.Sequential)] public struct Pt { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct Rc { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] public struct MonitorInfo { public int size; public Rc monitor, work; public uint flags; }
    [StructLayout(LayoutKind.Sequential)] public struct KeybdInput { public ushort vk, scan; public uint flags, time; public UIntPtr extra; }
    [StructLayout(LayoutKind.Sequential)] public struct MouseInput { public int dx, dy; public uint data, flags, time; public UIntPtr extra; }
    [StructLayout(LayoutKind.Explicit)] public struct InputUnion { [FieldOffset(0)] public KeybdInput ki; [FieldOffset(0)] public MouseInput mi; }
    [StructLayout(LayoutKind.Sequential)] public struct Input { public uint type; public InputUnion u; }

    [DllImport("user32", SetLastError = true)] public static extern IntPtr SetWindowsHookExW(int id, HookProc fn, IntPtr mod, uint thread);
    [DllImport("user32")] public static extern bool UnhookWindowsHookEx(IntPtr h);
    [DllImport("user32")] public static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
    [DllImport("user32")] public static extern int GetMessageW(out Msg m, IntPtr hwnd, uint min, uint max);
    [DllImport("user32")] public static extern IntPtr DispatchMessageW(ref Msg m);
    [DllImport("user32")] public static extern UIntPtr SetTimer(IntPtr hwnd, UIntPtr id, uint ms, IntPtr proc);
    [DllImport("user32")] public static extern uint SendInput(uint n, Input[] inputs, int size);
    [DllImport("user32")] public static extern short GetAsyncKeyState(int vk);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandleW(string? name);
    [DllImport("kernel32")] public static extern uint GetCurrentThreadId();

    [DllImport("user32")] public static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
    [DllImport("user32")] public static extern int GetSystemMetrics(int i);
    [DllImport("user32")] public static extern bool GetCursorPos(out Pt p);
    [DllImport("user32")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32")] public static extern IntPtr MonitorFromPoint(Pt p, uint flags);
    [DllImport("user32")] public static extern bool GetMonitorInfoW(IntPtr mon, ref MonitorInfo mi);
    [DllImport("shcore")] public static extern int GetDpiForMonitor(IntPtr mon, int type, out uint x, out uint y);
    [DllImport("user32")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] public static extern bool IsWindow(IntPtr h);
    [DllImport("user32")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32")] public static extern bool AttachThreadInput(uint a, uint b, bool attach);
    [DllImport("user32", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
    [DllImport("user32", EntryPoint = "SetWindowLongPtrW")] public static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
    [DllImport("dwmapi")] public static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
    [DllImport("shell32")] public static extern int SHQueryUserNotificationState(out int state);
    [DllImport("user32")] public static extern bool LockWorkStation();
    [DllImport("kernel32")] static extern bool SetProcessWorkingSetSize(IntPtr process, IntPtr min, IntPtr max);
    /// For something that's going to sleep for a long time.
    public static void Trim() => SetProcessWorkingSetSize(-1, -1, -1);
    [DllImport("kernel32")] static extern bool HeapSetInformation(IntPtr heap, int what, ref long data, UIntPtr size);
    /// What Windows' own parts in here keep around for later goes back.
    public static void SpareMemory() { long version1 = 1; HeapSetInformation(IntPtr.Zero, 3, ref version1, 8); }
    [DllImport("powrprof")] public static extern bool SetSuspendState(bool hibernate, bool force, bool noWake);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessageTimeoutW(IntPtr h, uint msg, IntPtr w, string l, uint flags, uint ms, out IntPtr res);

    [DllImport("kernel32")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageNameW(IntPtr h, uint flags, StringBuilder s, ref int size);
    public static string ProcessPath(uint pid)
    {
        var h = OpenProcess(0x1000, false, pid);
        if (h == IntPtr.Zero) return "";
        var sb = new StringBuilder(1024);
        int n = sb.Capacity;
        bool ok = QueryFullProcessImageNameW(h, 0, sb, ref n);
        CloseHandle(h);
        return ok ? sb.ToString() : "";
    }

    public static readonly UIntPtr Marker = new(0x54415021); // tags our own injected keys

    public static Input Key(ushort vk, bool up, bool ext = false) => new()
    {
        type = 1,
        u = new InputUnion { ki = new KeybdInput { vk = vk, flags = (up ? 2u : 0) | (ext ? 1u : 0), extra = Marker } }
    };

    /// Any character, whatever the keyboard layout.
    public static Input Letter(char c, bool up) => new() { type = 1, u = new InputUnion { ki = new KeybdInput { scan = c, flags = 4 | (up ? 2u : 0), extra = Marker } } };

    public static bool Send(params Input[] k) => SendInput((uint)k.Length, k, Marshal.SizeOf<Input>()) == k.Length;

    public static void Focus(IntPtr h)
    {
        if (SetForegroundWindow(h) && GetForegroundWindow() == h) return;
        uint me = GetCurrentThreadId(), other = GetWindowThreadProcessId(GetForegroundWindow(), out _);
        if (other == 0 || other == me) return;
        AttachThreadInput(me, other, true);
        try { SetForegroundWindow(h); }
        finally { AttachThreadInput(me, other, false); }
    }
}
