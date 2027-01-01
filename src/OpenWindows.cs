using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace Winnow;

enum Ending { Gone, Open, Admin }

record OpenWindow(IntPtr Handle, string Title, string App, string Path);

/// The windows you'd see in Alt+Tab, front to back.
static class OpenWindows
{
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32")] static extern bool EnumWindows(EnumProc f, IntPtr l);
    [DllImport("user32")] static extern bool EnumChildWindows(IntPtr h, EnumProc f, IntPtr l);
    [DllImport("user32")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(IntPtr h, StringBuilder s, int n);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassNameW(IntPtr h, StringBuilder s, int n);
    [DllImport("user32")] static extern bool ShowWindowAsync(IntPtr h, int cmd);
    [DllImport("user32")] static extern bool IsWindowEnabled(IntPtr h);
    [DllImport("user32")] static extern IntPtr GetLastActivePopup(IntPtr h);
    [DllImport("user32", SetLastError = true)] static extern bool PostMessageW(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int v, int size);
    [DllImport("shell32")] static extern int SHGetPropertyStoreForWindow(IntPtr h, ref Guid iid, out IProps props);
    [DllImport("ole32")] static extern int PropVariantClear(ref PropVar v);
    [DllImport("kernel32")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern int GetApplicationUserModelId(IntPtr process, ref int size, StringBuilder id);
    [StructLayout(LayoutKind.Sequential)] struct PropKey { public Guid fmt; public int pid; }
    [StructLayout(LayoutKind.Sequential)] struct PropVar { public ushort vt, a, b, c; public IntPtr p, q; }
    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IProps { [PreserveSig] int GetCount(out uint n); [PreserveSig] int GetAt(uint i, out PropKey k); [PreserveSig] int GetValue(ref PropKey k, out PropVar v); }

    delegate void WinEvent(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint thread, uint time);
    [DllImport("user32")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEvent fn, uint pid, uint tid, uint flags);
    static readonly Dictionary<IntPtr, long> seen = [];
    static long turn;
    public static event Action<IntPtr>? Fronted;
    static readonly WinEvent heard = (_, _, h, _, _, _, _) => { if (seen.Count > 500) seen.Clear(); seen[h] = ++turn; Fronted?.Invoke(h); }; // kept, or .NET would clean it up

    /// From here on, keeps track of which window was used when. On the interface's thread, like the question itself.
    public static void Watch() => SetWinEventHook(3, 3, 0, heard, 0, 0, 2);
    public static long LastInFront(IntPtr h) => seen.GetValueOrDefault(h);

    static readonly Dictionary<string, string> names = new(StringComparer.OrdinalIgnoreCase);

    public static string TitleOf(IntPtr h) => Text(h);
    static string Text(IntPtr h) { var s = new StringBuilder(512); GetWindowTextW(h, s, s.Capacity); return s.ToString().Trim(); }
    static string Class(IntPtr h) { var s = new StringBuilder(256); GetClassNameW(h, s, s.Capacity); return s.ToString(); }

    public static bool IsFolder(IntPtr h) => Class(h) == "CabinetWClass";

    /// Whether it's one of those windows.
    public static bool Listed(IntPtr h)
    {
        if (!IsWindowVisible(h)) return false;
        long style = Native.GetWindowLongPtr(h, -20);
        bool tool = (style & 0x80) != 0, app = (style & 0x40000) != 0;
        if (tool || GetWindow(h, 4) != IntPtr.Zero && !app) return false;
        try { if (DwmGetWindowAttribute(h, 14, out int hidden, 4) == 0 && hidden != 0) return false; } catch { }
        return Text(h) != "" && Class(h) is not ("Progman" or "WorkerW");
    }

    public static List<OpenWindow> All()
    {
        var res = new List<OpenWindow>();
        try
        {
            EnumWindows((h, _) =>
            {
                if (!Listed(h)) return true;
                string title = Text(h);
                uint pid = Owner(h);
                if (pid == 0 || pid == Environment.ProcessId) return true;
                string path = Native.ProcessPath(pid);
                res.Add(new(h, title, AppName(path), path));
                return true;
            }, IntPtr.Zero);
        }
        catch (Exception ex) { Log.Write("windows", ex); }
        return res;
    }

    /// Store apps are drawn inside a shared host window; the real app is the process of the window inside it.
    static uint Owner(IntPtr h)
    {
        Native.GetWindowThreadProcessId(h, out uint pid);
        if (Class(h) != "ApplicationFrameWindow") return pid;
        uint inner = 0;
        EnumChildWindows(h, (c, _) =>
        {
            Native.GetWindowThreadProcessId(c, out uint p);
            if (p == pid) return true;
            inner = p;
            return false;
        }, IntPtr.Zero);
        return inner != 0 ? inner : pid;
    }

    public static string AppName(string path)
    {
        if (path == "") return "";
        lock (names)
        {
            if (names.TryGetValue(path, out var n)) return n;
            try { n = System.Diagnostics.FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim(); } catch { }
            if (System.IO.Path.GetFileName(path).ToLowerInvariant() is "windowsterminal.exe") n = "Terminal"; // it calls itself Windows Terminal Host
            else if (System.IO.Path.GetFileName(path).ToLowerInvariant() is "explorer.exe") n = "File Explorer";
            return names[path] = string.IsNullOrEmpty(n) ? System.IO.Path.GetFileNameWithoutExtension(path) : n;
        }
    }

    static readonly HashSet<string> browsers = new(StringComparer.OrdinalIgnoreCase) { "chrome", "msedge", "brave", "vivaldi" };

    public static string Plain(string s) => new(s.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());

    /// Whether this is a window of that app.
    public static bool Belongs(OpenWindow w, AppEntry a)
    {
        const StringComparison any = StringComparison.OrdinalIgnoreCase;
        if (a.Id.StartsWith("file:") || a.Id.StartsWith("scene:") || a.Id.StartsWith("link:") || a.Id.StartsWith("can:")) return false; // pinned, and not an app
        if (a.Id.StartsWith(Steam.Run) && Steam.Owns(a.Id, w.Path)) return true;
        string exe = System.IO.Path.GetFileNameWithoutExtension(w.Path);
        // Web apps run inside the browser, so go by the window's title to tell them apart from it.
        if (browsers.Contains(exe) && !w.Title.Contains(w.App.Split(' ')[^1], any)) return w.Title.Equals(a.Name, any) || w.Title.StartsWith(a.Name + " ", any);
        if (w.App != "" && (w.App.Equals(a.Name, any) || w.App.StartsWith(a.Name + " ", any))) return true;
        // "Borderlands® 3", "Borderlands3" and "Borderlands 3" are the same thing.
        string name = Plain(a.Name);
        if (name.Length > 2 && (name == Plain(w.App) || name == Plain(exe))) return true;
        return exe != "" && (a.Name.Equals(exe, any) || a.Id.EndsWith("\\" + exe + ".exe", any) || a.Id.EndsWith("." + exe, any));
    }

    public static void Focus(IntPtr h)
    {
        if (IsIconic(h)) ShowWindowAsync(h, 9);
        Native.Focus(h);
    }

    public static void Close(IntPtr h) => PostMessageW(h, 0x10, 0, 0);

    /// Asks every window to close, the same as clicking its X, so an app can still ask about unsaved work. Asks: called with that question's window.
    /// Many apps only hide when you do that, like Discord. Those are ended once they've been hidden for a while. One that's really closing isn't:
    /// its windows are gone rather than hidden, and it may still be saving. Waits, so not for the interface's thread.
    public static Ending Quit(List<OpenWindow> mine, Action<IntPtr> asks)
    {
        bool denied = false, asked = false;
        var at = mine.Select(w => (w.Handle, pid: Owner(w.Handle), w.Path, frame: Class(w.Handle) == "ApplicationFrameWindow")).ToList();
        bool steam = at.Any(w => System.IO.Path.GetFileName(w.Path).ToLowerInvariant() is "steam.exe" or "steamwebhelper.exe");
        if (steam) Steam.Quit(); // ending it would only make it start again
        else foreach (var w in at) if (!PostMessageW(w.Handle, 0x10, 0, 0) && Marshal.GetLastWin32Error() == 5) denied = true;
        if (denied) return Ending.Admin;

        bool Showing(IntPtr h) => Native.IsWindow(h) && IsWindowVisible(h);
        long start = Environment.TickCount64, hidden = 0;
        string windir = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\";
        while (true)
        {
            System.Threading.Thread.Sleep(100);
            long now = Environment.TickCount64;
            if (at.Any(w => Showing(w.Handle)))
            {
                if (hidden != 0) return Ending.Gone; // you opened it again in the meantime
                // A window that can't be used has a question in front of it.
                if (!asked && at.FirstOrDefault(w => Showing(w.Handle) && !IsWindowEnabled(w.Handle)) is { Handle: not 0 } busy) { asked = true; asks(GetLastActivePopup(busy.Handle)); }
                if (now - start > (steam ? 20000 : 6000)) return Ending.Open;
                continue;
            }
            var left = at.Where(w => Native.IsWindow(w.Handle) && !w.frame).ToList();
            if (steam || left.Count == 0) return Ending.Gone;
            if (hidden == 0) hidden = now;
            if (now - hidden < 5000) continue; // nobody waits for this, so there's no hurry
            var busyOnes = new HashSet<uint>(All().Select(w => Owner(w.Handle))); // the same program can have other windows, like a browser and its web apps
            foreach (var (_, pid, path, _) in left.DistinctBy(w => w.pid))
            {
                if (path == "" || path.StartsWith(windir, StringComparison.OrdinalIgnoreCase) || busyOnes.Contains(pid) || Native.ProcessPath(pid) != path) continue;
                try { using var p = System.Diagnostics.Process.GetProcessById((int)pid); p.Kill(); } catch (Exception ex) { Log.Write("quit " + path, ex); }
            }
            return Ending.Gone;
        }
    }

    public static void Down(IntPtr h) => ShowWindowAsync(h, 6);

    /// Ends their programs without asking them. False when Windows doesn't allow it for one of them.
    public static bool End(List<OpenWindow> mine)
    {
        bool all = true;
        string windir = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\";
        foreach (var w in mine.DistinctBy(w => Owner(w.Handle)))
        {
            // A Store app's window belongs to Windows itself, and ending that would close them all.
            if (w.Path == "" || Class(w.Handle) == "ApplicationFrameWindow" || System.IO.Path.GetFileName(w.Path).Equals("explorer.exe", StringComparison.OrdinalIgnoreCase)) { PostMessageW(w.Handle, 0x10, 0, 0); continue; }
            try { using var p = System.Diagnostics.Process.GetProcessById((int)Owner(w.Handle)); p.Kill(true); }
            catch (ArgumentException) { } // it's gone already
            catch (Exception ex) { Log.Write("force quit " + w.Path, ex); all = false; }
        }
        return all;
    }

    /// The programs these windows belong to, and the other way around. For Program.End, which gets them on its command line.
    public static IEnumerable<uint> Programs(List<OpenWindow> mine) => mine.Select(w => Owner(w.Handle)).Where(p => p != 0).Distinct();
    public static List<OpenWindow> Of(HashSet<uint> programs) => All().Where(w => programs.Contains(Owner(w.Handle))).ToList();

    /// Finds the window something is playing in. Apps identify themselves in several ways, so this tries each in turn.
    public static IntPtr Playing(string source, string title, List<AppEntry> apps)
    {
        var all = All();
        string exe = source.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? System.IO.Path.GetFileName(source) : "";
        bool Titled(OpenWindow w) => title.Length > 3 && w.Title.Contains(title, StringComparison.OrdinalIgnoreCase);
        IntPtr Best(IEnumerable<OpenWindow> found) => found.OrderByDescending(Titled).FirstOrDefault()?.Handle ?? IntPtr.Zero;

        IntPtr h = exe == "" ? IntPtr.Zero : Best(all.Where(w => System.IO.Path.GetFileName(w.Path).Equals(exe, StringComparison.OrdinalIgnoreCase)));
        if (h == IntPtr.Zero && source != "") h = Best(all.Where(w => Id(w.Handle).StartsWith(source, StringComparison.OrdinalIgnoreCase)));
        if (h == IntPtr.Zero && apps.FirstOrDefault(a => a.Id.Equals(source, StringComparison.OrdinalIgnoreCase)) is { } entry)
            h = Best(all.Where(w => w.App.Equals(entry.Name, StringComparison.OrdinalIgnoreCase) || w.App != "" && entry.Name.StartsWith(w.App, StringComparison.OrdinalIgnoreCase)));
        if (h == IntPtr.Zero) h = all.FirstOrDefault(Titled)?.Handle ?? IntPtr.Zero;
        if (h == IntPtr.Zero && exe == "")
        {
            var loud = Audio.AppVolumes().Where(a => a.Active).Select(a => a.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var one = all.Where(w => loud.Contains(w.Path)).ToList();
            if (one.Select(w => w.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1) h = one[0].Handle; // only when there's no doubt
        }
        return h;
    }

    public static string Id(IntPtr h)
    {
        try
        {
            var iid = typeof(IProps).GUID;
            if (SHGetPropertyStoreForWindow(h, ref iid, out var props) == 0)
            {
                var key = new PropKey { fmt = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), pid = 5 };
                string id = "";
                if (props.GetValue(ref key, out var v) == 0) { if (v.vt == 31) id = Marshal.PtrToStringUni(v.p) ?? ""; PropVariantClear(ref v); }
                Marshal.ReleaseComObject(props);
                if (id != "") return id;
            }
            var p = OpenProcess(0x1000, false, Owner(h));
            if (p == IntPtr.Zero) return "";
            var s = new StringBuilder(256);
            int n = s.Capacity;
            bool ok = GetApplicationUserModelId(p, ref n, s) == 0;
            CloseHandle(p);
            return ok ? s.ToString() : "";
        }
        catch { return ""; }
    }
}
