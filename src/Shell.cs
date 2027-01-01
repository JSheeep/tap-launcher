using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Winnow;

record AppEntry(string Id, string Name, string Path);
record FileEntry(string Name, string Path, bool Folder);

static class Shell
{
    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem
    {
        [PreserveSig] int BindToHandler(IntPtr bc, ref Guid bhid, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        [PreserveSig] int GetParent(out IShellItem p);
        [PreserveSig] int GetDisplayName(uint sigdn, out IntPtr name);
    }
    [ComImport, Guid("70629033-e363-4a28-a567-0db78006e6d7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEnumShellItems { [PreserveSig] int Next(uint n, out IShellItem item, out uint got); }
    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IImageFactory { [PreserveSig] int GetImage(Size size, int flags, out IntPtr hbmp); }
    [StructLayout(LayoutKind.Sequential)] struct Size { public int cx, cy; }
    [StructLayout(LayoutKind.Sequential)] struct BmpHeader { public int size, w, h; public short planes, bits; public int comp, imgSize, xp, yp, used, imp; }
    [StructLayout(LayoutKind.Sequential)] struct BmpObj { public int type, w, h, stride; public short planes, bits; public IntPtr data; }

    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string path, IntPtr bc, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o);
    [DllImport("gdi32")] static extern bool DeleteObject(IntPtr h);
    [DllImport("gdi32")] static extern int GetObjectW(IntPtr h, int n, out BmpObj o);
    [DllImport("gdi32")] static extern int GetDIBits(IntPtr dc, IntPtr bmp, uint start, uint lines, byte[] bits, ref BmpHeader bi, uint usage);
    [DllImport("user32")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32")] static extern int ReleaseDC(IntPtr h, IntPtr dc);

    static string Name(IShellItem i, uint kind)
    {
        if (i.GetDisplayName(kind, out var p) != 0 || p == IntPtr.Zero) return "";
        var s = Marshal.PtrToStringUni(p) ?? "";
        Marshal.FreeCoTaskMem(p);
        return s;
    }

    /// Every installed app, desktop and Store, from the same list Windows uses for "All apps".
    public static List<AppEntry> Apps()
    {
        var res = new List<AppEntry>();
        var games = new HashSet<string>();
        var played = Played();
        try
        {
            var iid = typeof(IShellItem).GUID;
            if (SHCreateItemFromParsingName("shell:AppsFolder", IntPtr.Zero, ref iid, out var o) == 0)
            {
                Guid bhid = new("94f60519-2850-4924-aa5a-d15e84868039"), eid = typeof(IEnumShellItems).GUID;
                if (((IShellItem)o).BindToHandler(IntPtr.Zero, ref bhid, ref eid, out var en) == 0)
                    while (((IEnumShellItems)en).Next(1, out var item, out uint got) == 0 && got == 1)
                    {
                        string name = Name(item, 0), id = Name(item, 0x80018001);
                        if (name != "" && id != "" && !id.StartsWith("http", StringComparison.OrdinalIgnoreCase) && !IsGone(item, out string at))
                        {
                            res.Add(new(id, name, "shell:AppsFolder\\" + id));
                            if (GameLinks.IsMatch(id) || at != "" && (GameFolders.IsMatch(at) || played.Contains(at))) games.Add(id);
                        }
                        Marshal.ReleaseComObject(item);
                    }
            }
        }
        catch (Exception ex) { Log.Write("apps", ex); }
        Games = games;
        if (res.Count == 0) res = StartMenuShortcuts();
        return res.Where(a => !a.Name.Contains("uninstall", StringComparison.OrdinalIgnoreCase))
                  .GroupBy(a => a.Id, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
                  .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// The ones among them that are games: started by a store for those, kept where one puts them, or seen as a game by Windows.
    public static volatile HashSet<string> Games = [];
    internal static readonly System.Text.RegularExpressions.Regex GameLinks = new(@"^(?:com\.epicgames\.launcher://apps|steam://rungameid|uplay://launch|goggalaxy://|battlenet://|origin2?://|link2ea://)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    internal static readonly System.Text.RegularExpressions.Regex GameFolders = new(@"\\(?:steamapps\\common|XboxGames|GOG Games|GOG Galaxy\\Games|Ubisoft Game Launcher\\games|EA Games|Origin Games|Epic Games\\(?!Launcher\\|Epic Online)|Riot Games\\(?!Riot Client))", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// Programs Windows' Game Bar took for a game when they ran.
    static HashSet<string> Played()
    {
        var res = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var all = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"System\GameConfigStore\Children");
            foreach (string name in all?.GetSubKeyNames() ?? [])
            {
                using var k = all!.OpenSubKey(name);
                if (k?.GetValue("MatchedExeFullPath") is string { Length: > 3 } exe) res.Add(exe);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { Log.Write("games", ex); }
        return res;
    }

    /// Windows can go on listing an app for a while after it's uninstalled, so see whether its program is still there.
    static bool IsGone(object item, out string at)
    {
        at = "";
        try
        {
            var key = new PropKey { fmt = new Guid("B9B4B3FC-2B51-4A42-B5D8-324146AFCF25"), pid = 2 }; // where its shortcut points
            if (((IShellItem2)item).GetString(ref key, out var t) != 0 || t is not { Length: > 3 } || t[1] != ':' || t[2] != '\\' || !Path.HasExtension(t)) return false;
            at = t;
            return !File.Exists(t) && !Directory.Exists(t) && new DriveInfo(t[..1]) is { DriveType: DriveType.Fixed, IsReady: true };
        }
        catch { return false; }
    }

    /// Programs and shortcuts in folders of your own, up to two folders down.
    public static List<AppEntry> AppsIn(IEnumerable<string> folders)
    {
        var res = new List<AppEntry>();
        var how = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 2, IgnoreInaccessible = true };
        foreach (string dir in folders)
            try
            {
                if (!Directory.Exists(dir)) continue;
                foreach (var f in Directory.EnumerateFiles(dir, "*", how).Where(f => Path.GetExtension(f).ToLowerInvariant() is ".exe" or ".lnk").Take(500))
                    if (!System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(f), @"unins|setup|install|update|crash|helper", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) res.Add(new(f, Path.GetFileNameWithoutExtension(f), f));
            }
            catch (Exception ex) { Log.Write("apps in " + dir, ex); }
        return res;
    }

    static List<AppEntry> StartMenuShortcuts()
    {
        var res = new List<AppEntry>();
        foreach (var f in new[] { Environment.SpecialFolder.CommonPrograms, Environment.SpecialFolder.Programs })
            try
            {
                foreach (var p in Directory.EnumerateFiles(Environment.GetFolderPath(f), "*.lnk", SearchOption.AllDirectories))
                    res.Add(new(p, Path.GetFileNameWithoutExtension(p), p));
            }
            catch (Exception ex) { Log.Write("shortcuts", ex); }
        return res;
    }

    public static List<FileEntry> Recent(int max)
    {
        var res = new List<FileEntry>();
        try
        {
            var dir = new DirectoryInfo(Environment.GetFolderPath(Environment.SpecialFolder.Recent));
            foreach (var f in dir.EnumerateFiles("*.lnk").OrderByDescending(f => f.LastWriteTimeUtc).Take(30))
            {
                string name = Path.GetFileNameWithoutExtension(f.Name);
                if (name.Contains("://") || name.StartsWith("ms-", StringComparison.OrdinalIgnoreCase)) continue;
                string target = Target(f.FullName);
                bool folder = Directory.Exists(target);
                if (!folder && !File.Exists(target)) continue;
                res.Add(new(Path.GetFileName(target.TrimEnd('\\')) is { Length: > 0 } n ? n : target, target, folder));
                if (res.Count == max) break;
            }
        }
        catch (Exception ex) { Log.Write("recent", ex); }
        return res;
    }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class LinkObject { }
    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellLink { [PreserveSig] int GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder path, int max, IntPtr find, uint flags); }

    static string Target(string lnk)
    {
        object? link = null;
        try
        {
            link = new LinkObject();
            ((System.Runtime.InteropServices.ComTypes.IPersistFile)link).Load(lnk, 0);
            var sb = new System.Text.StringBuilder(1024);
            return ((IShellLink)link).GetPath(sb, sb.Capacity, IntPtr.Zero, 0) == 0 ? sb.ToString() : "";
        }
        catch { return ""; }
        finally { if (link != null) Marshal.ReleaseComObject(link); }
    }

    static int indexFailures;
    static readonly object indexGate = new(); // two searches at once get in each other's way inside Windows, and one of them fails

    /// File names from the index Windows already keeps.
    public static List<FileEntry> Files(string q, int max, Func<bool> stale, int reach = 2)
    {
        lock (indexGate) return stale() ? [] : Find(q, max, reach); // typed on while it was waiting its turn
    }

    static List<FileEntry> Find(string q, int max, int reach)
    {
        var res = new List<FileEntry>();
        var words = new string(q.Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0 || indexFailures >= 5) return res; // indexing is turned off on this PC
        string match = string.Join(" AND ", words.Select(w => $"\"{w}*\""));
        object? con = null, rs = null;
        try
        {
            var type = Type.GetTypeFromProgID("ADODB.Connection");
            if (type == null) return res;
            con = Activator.CreateInstance(type)!;
            Late.Call(con, "Open", "Provider=Search.CollatorDSO;Extended Properties='Application=Windows';");
            // The index goes by how words start. To show more, it also has to look in the middle of them, which takes longer.
            string has = $"CONTAINS(System.FileName, '{match}')";
            if (reach == 3 && words.All(w => w.Length > 2)) has = $"({has} OR ({string.Join(" AND ", words.Select(w => $"System.FileName LIKE '%{w}%'"))}))";
            rs = Late.Call(con, "Execute", $"SELECT TOP 400 System.ItemPathDisplay, System.ItemType FROM SystemIndex WHERE SCOPE='file:' AND {has} ORDER BY System.DateModified DESC");
            // Newest first. The index knows nothing about which of them a person would look for, so that's worked out here.
            var found = new List<(double score, FileEntry file)>();
            // All rows at once, as [column, row]. Asking for them one by one is hundreds of trips.
            if (rs != null && !(bool)Late.Get(rs, "EOF")! && Late.Call(rs, "GetRows", 400) is object?[,] rows)
                for (int i = 0; i < rows.GetLength(1); i++)
                    if (rows[0, i] is string p && !p.Contains(@"\Microsoft\Windows\Start Menu\", StringComparison.OrdinalIgnoreCase))
                    {
                        var f = new FileEntry(Path.GetFileName(p), p, rows[1, i] as string == "Directory");
                        if (Clutter.Worth(f, q, words, i, reach) is > 0 and var score) found.Add((score, f));
                    }
            // The same name over and over is a tool at work, but two can be yours.
            res.AddRange(found.OrderByDescending(x => x.score).GroupBy(x => x.file.Name.ToLowerInvariant()).SelectMany(g => g.Take(2)).OrderByDescending(x => x.score).Take(max).Select(x => x.file));
            indexFailures = 0;
        }
        catch (Exception ex) { if (++indexFailures is 1 or 5) Log.Write("file search", ex); }
        finally { foreach (var o in new[] { rs, con }) if (o != null) { try { Late.Call(o, "Close"); } catch { } Marshal.ReleaseComObject(o); } }
        return res;
    }

    public static bool Open(string target, bool admin = false, string args = "", string at = "")
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = target, Arguments = args, UseShellExecute = true, Verb = admin ? "runas" : "", WorkingDirectory = at != "" ? at : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) })?.Dispose();
            return true;
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { return true; } // the person said no to the admin prompt
        catch (Exception ex)
        {
            Log.Write("open " + target, ex);
            if (!admin && target.StartsWith("shell:"))
                try { Process.Start("explorer.exe", target)?.Dispose(); return true; } catch { }
            return false;
        }
    }

    /// With another verb of Windows' own, like running it as someone else.
    public static bool OpenAs(string target, string verb)
    {
        try { Process.Start(new ProcessStartInfo { FileName = target, UseShellExecute = true, Verb = verb })?.Dispose(); return true; }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { return true; }
        catch (Exception ex) { Log.Write(verb + " " + target, ex); return false; }
    }

    public static void Reveal(string path) => Open("explorer.exe", false, $"/select,\"{path}\"");

    [ComImport, Guid("7e9fb0d3-919f-4307-ab2e-9b1860310c93"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem2
    {
        void _1(); void _2(); void _3(); void _4(); void _5(); // IShellItem
        void _6(); void _7(); void _8(); void _9(); void _10(); void _11(); void _12(); void _13(); void _14();
        [PreserveSig] int GetString(ref PropKey k, [MarshalAs(UnmanagedType.LPWStr)] out string s);
    }
    [StructLayout(LayoutKind.Sequential)] struct PropKey { public Guid fmt; public int pid; }

    static readonly Dictionary<int, byte[]> blankPages = new();

    /// The icon for an app or file. When Windows hands back its blank page for an app, looks for the real one elsewhere.
    public static BitmapSource? Icon(string path, int px, string? appName = null)
    {
        var first = Pixels(path, px);
        if (appName == null) return ToImage(first);
        if (first != null && !IsBlankPage(first.Value.bits, px) && !IsFramedPage(first.Value.bits, px)) return ToImage(first);
        foreach (var other in Elsewhere(path, appName))
            if (Pixels(other, px) is { } p && !IsBlankPage(p.bits, px) && !IsFramedPage(p.bits, px)) return ToImage(p);
        Log.Write($"no icon for {appName} ({path})");
        return null; // a letter tile is better than a blank page
    }

    /// The program behind an app, or nothing for Store apps, which Windows keeps locked away.
    public static string Program(string path, string appName) => path.Contains('!') ? "" : Elsewhere(path, appName).FirstOrDefault() ?? "";

    static IEnumerable<string> Elsewhere(string path, string appName)
    {
        string target = "";
        var iid = typeof(IShellItem2).GUID;
        if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out var o) == 0)
        {
            var key = new PropKey { fmt = new Guid("B9B4B3FC-2B51-4A42-B5D8-324146AFCF25"), pid = 2 }; // where its shortcut points
            try { if (((IShellItem2)o).GetString(ref key, out var t) == 0) target = t ?? ""; } catch (Exception ex) { Log.Write("icon target", ex); }
            Marshal.ReleaseComObject(o);
        }
        if (File.Exists(target)) yield return target;
        foreach (var s in StartMenuShortcuts().Where(s => s.Name.Equals(appName, StringComparison.OrdinalIgnoreCase)))
        {
            string t = Target(s.Path);
            if (File.Exists(t)) yield return t;
        }
        foreach (var root in new[] { Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
        {
            string exe = Path.Combine(Environment.GetFolderPath(root), appName, appName + ".exe");
            if (File.Exists(exe)) yield return exe;
        }
        foreach (var p in Process.GetProcessesByName(appName))
        {
            string exe = Native.ProcessPath((uint)p.Id);
            p.Dispose();
            if (exe != "") yield return exe;
        }
    }

    /// At large sizes Windows sometimes draws its blank page small, in the middle of a thin frame.
    /// That's a frame along the edge, almost nothing inside it, and no color anywhere.
    static bool IsFramedPage(byte[] bits, int px)
    {
        if (px < 96 || bits.Length < px * px * 4) return false;
        int edge = px / 24, inside = 0, frame = 0;
        for (int y = 0; y < px; y++)
            for (int x = 0; x < px; x++)
            {
                int i = (y * px + x) * 4;
                if (bits[i + 3] < 24) continue;
                if (Math.Max(bits[i], Math.Max(bits[i + 1], bits[i + 2])) - Math.Min(bits[i], Math.Min(bits[i + 1], bits[i + 2])) > 28) return false;
                if (x < edge || y < edge || x >= px - edge || y >= px - edge) frame++; else inside++;
            }
        double room = Math.Pow(px - edge * 2, 2);
        return frame > px * 3 && inside > room * 0.02 && inside < room * 0.25;
    }

    /// Compares with what Windows shows for a file type nobody has registered.
    static bool IsBlankPage(byte[] bits, int px)
    {
        if (!blankPages.TryGetValue(px, out var blankPage))
        {
            try
            {
                Directory.CreateDirectory(Config.Folder);
                string f = Path.Combine(Config.Folder, "blank.winnow-no-such-type");
                if (!File.Exists(f)) File.WriteAllText(f, "");
                blankPage = Pixels(f, px)?.bits ?? [];
            }
            catch { blankPage = []; }
            blankPages[px] = blankPage;
        }
        return blankPage.Length == bits.Length && blankPage.AsSpan().SequenceEqual(bits);
    }

    static BitmapSource? ToImage((byte[] bits, int w, int h, bool alpha)? p)
    {
        if (p is not { } v) return null;
        var src = BitmapSource.Create(v.w, v.h, 96, 96, v.alpha ? IsStraight(v.bits) ? PixelFormats.Bgra32 : PixelFormats.Pbgra32 : PixelFormats.Bgr32, null, v.bits, v.w * 4);
        src.Freeze();
        return src;
    }

    /// Some icons come without their colors faded into the transparency. Drawn as if they had been, their edges look jagged.
    static bool IsStraight(byte[] b)
    {
        for (int i = 0; i < b.Length; i += 4) if (Math.Max(b[i], Math.Max(b[i + 1], b[i + 2])) > b[i + 3] + 3) return true;
        return false;
    }

    /// Asks for a large picture, so it stays sharp when shrunk on any screen. An app with only a small icon
    /// comes back tiny in the middle of a large empty one; then the small size is used instead.
    static (byte[] bits, int w, int h, bool alpha)? Pixels(string path, int px)
    {
        var p = Raw(path, px);
        if (p is not { alpha: true } v || px <= 64) return p;
        int l = v.w, t = v.h, r = -1, b = -1;
        for (int y = 0; y < v.h; y++)
            for (int x = 0; x < v.w; x++)
                if (v.bits[(y * v.w + x) * 4 + 3] > 8) { l = Math.Min(l, x); r = Math.Max(r, x); t = Math.Min(t, y); b = Math.Max(b, y); }
        return Math.Max(r - l, b - t) < px * 0.45 ? Raw(path, 48) ?? p : p;
    }

    /// What's in a picture or a video, small, the way a folder shows it. Nothing when Windows has none.
    public static BitmapSource? Thumb(string path, int px) => ToImage(Raw(path, px, 8));

    static (byte[] bits, int w, int h, bool alpha)? Raw(string path, int px, int flags = 4)
    {
        var iid = typeof(IImageFactory).GUID;
        if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out var o) != 0) return null;
        IntPtr bmp = IntPtr.Zero;
        try
        {
            if (((IImageFactory)o).GetImage(new Size { cx = px, cy = px }, flags, out bmp) != 0) return null;
            GetObjectW(bmp, Marshal.SizeOf<BmpObj>(), out var info);
            int w = info.w, h = Math.Abs(info.h);
            if (w == 0 || h == 0) return null;
            var bits = new byte[w * h * 4];
            var hd = new BmpHeader { size = Marshal.SizeOf<BmpHeader>(), w = w, h = -h, planes = 1, bits = 32 };
            var dc = GetDC(IntPtr.Zero);
            GetDIBits(dc, bmp, 0, (uint)h, bits, ref hd, 0);
            ReleaseDC(IntPtr.Zero, dc);
            bool alpha = false;
            for (int i = 3; i < bits.Length && !alpha; i += 4) alpha = bits[i] != 0;
            if (!alpha && Array.TrueForAll(bits, b => b == 0)) return null;
            return (bits, w, h, alpha);
        }
        finally { if (bmp != IntPtr.Zero) DeleteObject(bmp); Marshal.ReleaseComObject(o); }
    }
}

/// Loads icons on one background thread and remembers them.
/// Calls things in Windows that only go by name. C#'s own `dynamic` does that too, but brings a whole compiler into memory for it.
static class Late
{
    public static object? Get(object on, string name, params object[] with) => on.GetType().InvokeMember(name, System.Reflection.BindingFlags.GetProperty, null, on, with);
    public static object? Call(object on, string name, params object[] with) => on.GetType().InvokeMember(name, System.Reflection.BindingFlags.InvokeMethod, null, on, with);
}

sealed class Icons
{
    readonly ConcurrentDictionary<string, BitmapSource?> cache = new(StringComparer.OrdinalIgnoreCase);
    readonly BlockingCollection<(string, string?, Action<BitmapSource>)> queue = new();
    /// The app each icon was loaded for, and when its program was last changed.
    readonly ConcurrentDictionary<string, (string? App, DateTime Changed)> loaded = new(StringComparer.OrdinalIgnoreCase);

    public Icons()
    {
        var t = new Thread(() =>
        {
            foreach (var (path, app, done) in queue.GetConsumingEnumerable())
                try
                {
                    var img = cache.GetOrAdd(path, p => Remember(p, app, Small(p.StartsWith(Steam.Run) ? Steam.Icon(p, app ?? "") : Shell.Icon(p, 256, app))));
                    if (img != null) done(img);
                }
                catch (Exception ex) { Log.Write("icon " + path, ex); }
        })
        { IsBackground = true, Name = "icons" };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

    /// Kept at 128 px, for a quarter of the memory. That leaves enough to stay sharp after IconTone enlarges an icon with a lot of empty space around it.
    static BitmapSource? Small(BitmapSource? big)
    {
        if (big == null || big.PixelWidth <= 128) return big;
        double by = 128.0 / big.PixelWidth;
        var res = new CachedBitmap(new TransformedBitmap(big, new ScaleTransform(by, by)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        res.Freeze();
        return res;
    }

    BitmapSource? Remember(string path, string? app, BitmapSource? img)
    {
        loaded[path] = (app, Changed(path, app));
        return img;
    }

    static DateTime Changed(string path, string? app)
    {
        try
        {
            string file = File.Exists(path) ? path : app == null || path.StartsWith(Steam.Run) ? "" : Shell.Program(path, app);
            return File.Exists(file) ? File.GetLastWriteTimeUtc(file) : default;
        }
        catch (Exception ex) { Log.Write("icon age", ex); return default; }
    }

    /// Lets go of the icons of apps that were updated since, so they're loaded again. True if there were any. Reads the disk, so not for the UI thread.
    public bool DropOld()
    {
        bool any = false;
        foreach (var (path, was) in loaded)
            if (was.Changed != default && Changed(path, was.App) is var now && now != default && now != was.Changed && loaded.TryRemove(path, out _))
                any |= cache.TryRemove(path, out _);
        return any;
    }

    public BitmapSource? Cached(string path) => cache.TryGetValue(path, out var i) ? i : null;
    public void Load(string path, string? app, Action<BitmapSource> done) => queue.Add((path, app, done));
}
