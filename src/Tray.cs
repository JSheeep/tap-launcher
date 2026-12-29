using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace Winnow;

/// One icon an app has put in the tray.
sealed class TrayIcon
{
    public IntPtr Window; // of the app, which gets the clicks
    public uint Id, Callback, Version;
    public Guid Guid;
    public bool Hidden;
    public string Path = "", Tip = "";
    public BitmapSource? Picture;
    public Native.Pt At; // where it was clicked last
    public long ClickedAt = -100_000;

    /// The same after the app starts again, for counting how often it's used.
    public string Key => "tray:" + (Path == "" ? Tip : System.IO.Path.GetFileName(Path).ToLowerInvariant());
    /// Which of the app's icons it is. Some have several, and a few number them differently every time.
    public string Exact => Key + "|" + (Guid != Guid.Empty ? Guid.ToString() : Id.ToString());

    /// The app's own name, and what the icon has to say.
    public (string name, string says) Words()
    {
        string tip = string.Join(", ", Tip.Split('\n', '\r').Select(l => l.Trim()).Where(l => l != "")), app = OpenWindows.AppName(Path);
        // Icons from Windows itself all belong to the same program.
        if (app == "" || System.IO.Path.GetFileName(Path).Equals("explorer.exe", StringComparison.OrdinalIgnoreCase)) return (tip == "" ? "Windows" : tip, "");
        string says = tip.StartsWith(app, StringComparison.OrdinalIgnoreCase) ? tip[app.Length..].TrimStart(' ', '-', '–', '—', ':', '·', ',', '|', '(') : tip;
        return (app, says.Contains('(') ? says : says.TrimEnd(')'));
    }
}

/// The tray, for when Windows' taskbar is away. Apps hand their icons to a window with the taskbar's name, the first one Windows finds. While this runs
/// that's a hidden one of Winnow's, which takes note and passes everything on, so the real taskbar still has them all when it comes back.
static class Tray
{
    delegate IntPtr WndProc(IntPtr h, uint m, IntPtr w, IntPtr l);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct WndClass { public int size, style; public WndProc proc; public int a, b; public IntPtr inst, icon, cursor, brush; public string? menu; public string name; public IntPtr small; }
    [StructLayout(LayoutKind.Sequential)] struct CopyData { public IntPtr what; public int size; public IntPtr data; }
    /// What an app sends about its icon. Windows are 32 bits wide in here, for every kind of app.
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct IconData
    {
        public uint Sign, Message;
        public int Size;
        public uint Window, Id, Flags, Callback, Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public uint State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string InfoTitle;
        public uint InfoFlags;
        public Guid Guid;
        public uint BalloonIcon;
    }
    [StructLayout(LayoutKind.Sequential)] struct Which { public uint Sign; public int Message, Size, Pad; public uint Window, Id; public Guid Guid; }

    [DllImport("user32", CharSet = CharSet.Unicode)] static extern ushort RegisterClassExW(ref WndClass c);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowExW(int ex, string cls, string name, uint style, int x, int y, int w, int h, IntPtr owner, IntPtr menu, IntPtr inst, IntPtr p);
    [DllImport("user32")] static extern bool DestroyWindow(IntPtr h);
    [DllImport("user32")] static extern void PostQuitMessage(int code);
    [DllImport("user32")] static extern IntPtr DefWindowProcW(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string cls, string? name);
    [DllImport("user32", EntryPoint = "SendMessageTimeoutW")] static extern IntPtr Send(IntPtr h, uint m, IntPtr w, IntPtr l, uint flags, uint ms, out IntPtr res);
    [DllImport("user32", SetLastError = true)] static extern bool SendNotifyMessageW(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32")] static extern bool PostMessageW(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32")] static extern bool ChangeWindowMessageFilterEx(IntPtr h, uint m, uint action, IntPtr p);
    [DllImport("user32")] static extern bool AllowSetForegroundWindow(uint pid);
    [DllImport("user32")] static extern bool GetWindowRect(IntPtr h, out Native.Rc r);

    const string Name = "Shell_TrayWnd";
    static readonly WndProc proc = OnMessage; // kept, or .NET would clean it up while Windows still calls it
    static readonly List<TrayIcon> icons = [];
    static Thread? thread;
    static volatile IntPtr window;

    /// Winnow's stand-in, so nothing here takes it for the real one.
    public static IntPtr Window => window;
    /// Called on this class's own thread, whenever an icon comes, goes or changes.
    public static event Action? Changed;
    public static List<TrayIcon> Icons { get { lock (icons) return icons.Where(i => !i.Hidden).ToList(); } }

    public static void Start()
    {
        if (thread != null) return;
        thread = new Thread(Run) { IsBackground = true, Name = "tray" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    public static void Stop()
    {
        if (thread == null) return;
        thread = null;
        if (window != 0) PostMessageW(window, 0x10, 0, 0);
        lock (icons) icons.Clear();
    }

    static IntPtr Real()
    {
        for (IntPtr h = 0; (h = FindWindowExW(0, h, Name, null)) != 0;) if (h != window) return h;
        return 0;
    }

    static void Run()
    {
        IntPtr h = 0;
        try
        {
            var inst = Native.GetModuleHandleW(null);
            var c = new WndClass { size = Marshal.SizeOf<WndClass>(), proc = proc, name = Name, inst = inst };
            RegisterClassExW(ref c); // fails the second time, when it's still there from the first
            // As big as the real one, for apps that ask where the taskbar is. It's never shown.
            var r = new Native.Rc();
            if (Real() is var real and not 0) GetWindowRect(real, out r);
            h = CreateWindowExW(0x08000088, Name, "", 0x80000000, r.L, r.T, r.R - r.L, r.B - r.T, 0, 0, inst, 0);
            if (h == 0) { Log.Write("tray: no window"); return; }
            window = h;
            ChangeWindowMessageFilterEx(h, 0x4A, 1, 0); // from apps with fewer rights too, like the real one
            Raise();
            Native.SetTimer(h, 1, 500, 0);
            // Icons that are there already only come again when their apps hear there's a new taskbar.
            SendNotifyMessageW(0xFFFF, (uint)Taskbar.Made, 0, 0);
            while (Native.GetMessageW(out var m, 0, 0, 0) > 0) Native.DispatchMessageW(ref m);
        }
        catch (Exception ex) { Log.Write("tray", ex); }
        if (window == h) window = 0; // unless it was started again in the meantime
    }

    /// Windows finds whichever is on top, also among hidden ones.
    static void Raise() { if (FindWindowExW(0, 0, Name, null) != window) Native.SetWindowPos(window, -1, 0, 0, 0, 0, 0x13); }

    static IntPtr OnMessage(IntPtr h, uint m, IntPtr w, IntPtr l)
    {
        try
        {
            switch (m)
            {
                case 0x4A when l != 0:
                    var c = Marshal.PtrToStructure<CopyData>(l);
                    if (c.what == 1 && c.data != 0)
                    {
                        bool ours = Take(Read<IconData>(c));
                        return Forward(m, w, l) is var said and not 0 ? said : ours ? 1 : 0;
                    }
                    if (c.what == 3 && c.data != 0 && Spot(Read<Which>(c)) is { } spot) return spot;
                    return Forward(m, w, l);
                case 0x113:
                    if (window != h) return 0;
                    Raise();
                    Sweep();
                    return 0;
                case 0x10: DestroyWindow(h); return 0;
                case 0x02: PostQuitMessage(0); return 0;
                case 0x111 or >= 0x400 when m != (uint)Taskbar.Made: return Forward(m, w, l);
            }
        }
        catch (Exception ex) { Log.Write("tray message", ex); }
        return DefWindowProcW(h, m, w, l);
    }

    static IntPtr Forward(uint m, IntPtr w, IntPtr l)
    {
        var real = Real();
        if (real == 0) return 0;
        if (m == 0x574) { PostMessageW(real, m, w, l); return 0; } // Explorer sends this one to itself and would wait for its own answer
        Send(real, m, w, l, 2, 4000, out var res);
        return res;
    }

    /// Older programs send less than all of it.
    static T Read<T>(CopyData c) where T : struct
    {
        int need = Marshal.SizeOf<T>();
        var all = new byte[need];
        Marshal.Copy(c.data, all, 0, Math.Min(need, c.size));
        var pin = GCHandle.Alloc(all, GCHandleType.Pinned);
        try { return Marshal.PtrToStructure<T>(pin.AddrOfPinnedObject()); }
        finally { pin.Free(); }
    }

    static TrayIcon? Find(uint window, uint id, Guid guid) =>
        (guid != Guid.Empty ? icons.FirstOrDefault(i => i.Guid == guid) : null) ?? icons.FirstOrDefault(i => i.Window == (nint)window && i.Id == id && window != 0);

    static bool Take(IconData d)
    {
        if (d.Sign != 0x34753423) return false;
        var guid = (d.Flags & 0x20) != 0 ? d.Guid : Guid.Empty;
        // Sound, network, battery and the like are drawn by the taskbar itself in Windows 11.
        string g = guid.ToString();
        if (g.EndsWith("-23e3-4229-82c1-e41cb67d5b9c") && g[..8] is "7820ae73" or "7820ae74" or "7820ae75" or "7820ae76" or "7820ae77" or "7820ae82" or "7820ae83") return false;
        lock (icons)
        {
            var i = Find(d.Window, d.Id, guid);
            switch (d.Message)
            {
                case 0 or 1: // new or changed
                    if (i == null)
                    {
                        if (d.Window == 0) return false;
                        Native.GetWindowThreadProcessId((nint)d.Window, out uint pid);
                        icons.Add(i = new() { Path = Native.ProcessPath(pid) });
                    }
                    if (d.Window != 0) (i.Window, i.Id) = ((nint)d.Window, d.Id);
                    if (guid != Guid.Empty) i.Guid = guid;
                    if ((d.Flags & 1) != 0) i.Callback = d.Callback;
                    if ((d.Flags & 2) != 0) i.Picture = Draw((nint)d.Icon) ?? i.Picture;
                    if ((d.Flags & 4) != 0) i.Tip = d.Tip ?? "";
                    if ((d.Flags & 8) != 0 && (d.StateMask & 1) != 0) i.Hidden = (d.State & 1) != 0;
                    break;
                case 2 when i != null: icons.Remove(i); break;
                case 4 when i != null: i.Version = d.Version; return true;
                default: return i != null;
            }
        }
        Changed?.Invoke();
        return true;
    }

    /// Right now, since the app may throw its picture away as soon as this returns.
    static BitmapSource? Draw(IntPtr icon)
    {
        if (icon == 0) return null;
        try
        {
            var s = Imaging.CreateBitmapSourceFromHIcon(icon, System.Windows.Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            s.Freeze();
            return s;
        }
        catch { return null; }
    }

    /// Apps that were ended don't take their icon with them.
    static void Sweep()
    {
        bool any;
        lock (icons) any = icons.RemoveAll(i => !Native.IsWindow(i.Window)) > 0;
        if (any) Changed?.Invoke();
    }

    /// Where an icon is, for an app that puts its window beside it: where you just clicked it.
    static IntPtr? Spot(Which q)
    {
        lock (icons)
            return Find(q.Window, q.Id, q.Guid) is { } i && Environment.TickCount64 - i.ClickedAt < 30_000 ? q.Message == 2 ? Pair(i.At.X + 12, i.At.Y + 12) : Pair(i.At.X - 12, i.At.Y - 12) : null;
    }

    static IntPtr Pair(int low, int high) => (low & 0xFFFF) | (high << 16);

    // ---------- clicks ----------
    public static bool Click(TrayIcon i, Native.Pt at) => Tell(i, at, 0x201, 0x202, 0x400);
    public static bool DoubleClick(TrayIcon i, Native.Pt at) => Tell(i, at, 0x203, 0x202);
    public static bool Menu(TrayIcon i, Native.Pt at) => Tell(i, at, 0x204, 0x205, 0x7B);

    /// The last of three is only for apps that know the newer way, which has a message of its own for it. False when Windows doesn't let it through.
    static bool Tell(TrayIcon i, Native.Pt at, params uint[] what)
    {
        (i.At, i.ClickedAt) = (at, Environment.TickCount64);
        if (i.Callback == 0) return false;
        Native.GetWindowThreadProcessId(i.Window, out uint pid);
        AllowSetForegroundWindow(pid); // or its menu would open behind everything, and stay there
        foreach (uint m in i.Version >= 3 ? what : what.Take(2))
            if (!(i.Version > 3 ? SendNotifyMessageW(i.Window, i.Callback, Pair(at.X, at.Y), Pair((int)m, (int)i.Id)) : SendNotifyMessageW(i.Window, i.Callback, (nint)i.Id, (nint)m))) return false;
        return true;
    }
}
