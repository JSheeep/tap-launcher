using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Winnow;

sealed record Bookmark(string Name, string Url, string Host, string Folder = "");

/// The bookmarks of the browsers on this PC. Only read, never changed, and kept in memory only.
static class Bookmarks
{
    static string Local => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    static string Roaming => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    static string stamp = "";
    public static void Forget() => stamp = "";

    static IEnumerable<string> Files()
    {
        foreach (var b in new[] { @"Google\Chrome\User Data", @"Microsoft\Edge\User Data", @"BraveSoftware\Brave-Browser\User Data", @"Vivaldi\User Data", @"Chromium\User Data" })
            foreach (var name in new[] { "Bookmarks", "AccountBookmarks" }) // the second for those kept in a Google account
                foreach (var f in Under(Path.Combine(Local, b), name)) yield return f;
        foreach (var b in new[] { "Opera Stable", "Opera GX Stable" })
            foreach (var f in Under(Path.Combine(Roaming, "Opera Software", b), "Bookmarks").Append(Path.Combine(Roaming, "Opera Software", b, "Bookmarks")).Where(File.Exists)) yield return f;
        foreach (var b in new[] { @"Mozilla\Firefox\Profiles", @"zen\Profiles", @"LibreWolf\Profiles", @"Waterfox\Profiles" })
            foreach (var f in Under(Path.Combine(Roaming, b), "places.sqlite")) yield return f;

        static IEnumerable<string> Under(string dir, string name) => !Directory.Exists(dir) ? [] : Directory.EnumerateDirectories(dir).Select(d => Path.Combine(d, name)).Where(File.Exists);
    }

    /// All of them, or null when nothing has changed since the last time.
    public static List<Bookmark>? Read()
    {
        var files = Files().ToList();
        string now = string.Join("|", files.Select(f => f + File.GetLastWriteTimeUtc(f).Ticks + (File.Exists(f + "-wal") ? File.GetLastWriteTimeUtc(f + "-wal").Ticks : 0)));
        if (now == stamp) return null;
        stamp = now;
        var res = new List<Bookmark>();
        foreach (var f in files)
            try { if (f.EndsWith(".sqlite")) Firefox(f, res); else Chrome(f, res); } catch (Exception ex) { Log.Write("bookmarks", ex); }
        return res.DistinctBy(b => b.Url).ToList();
    }

    static void Add(List<Bookmark> to, string? name, string? url, string? folder)
    {
        // Only websites: a bookmark can also hold a script.
        if (to.Count >= 20_000 || url == null || !Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https")) return;
        string host = u.Host.StartsWith("www.") ? u.Host[4..] : u.Host;
        to.Add(new(string.IsNullOrWhiteSpace(name) ? host : name.Trim(), url, host, folder ?? ""));
    }

    /// How well the site of an address fits what's typed: "git" for github.com, or "docs" for docs.example.com.
    public static int Site(string url, string q)
    {
        if (q.Length < 3 || q.Contains(' ') || !Uri.TryCreate(url, UriKind.Absolute, out var u)) return 0;
        string host = u.Host.StartsWith("www.") ? u.Host[4..] : u.Host;
        return host.StartsWith(q) ? 420 : host.Contains("." + q) && !host.EndsWith("." + q) ? 380 : 0;
    }

    internal static void Chrome(string file, List<Bookmark> to)
    {
        using var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var doc = JsonDocument.Parse(s, new JsonDocumentOptions { MaxDepth = 256 });
        if (doc.RootElement.TryGetProperty("roots", out var roots)) foreach (var r in roots.EnumerateObject()) Walk(r.Value, "", 0);

        void Walk(JsonElement e, string folder, int depth)
        {
            if (e.ValueKind != JsonValueKind.Object) return;
            if (e.TryGetProperty("url", out var url)) Add(to, Name(e), url.GetString(), folder);
            else if (e.TryGetProperty("children", out var c) && c.ValueKind == JsonValueKind.Array) foreach (var x in c.EnumerateArray()) Walk(x, depth == 0 ? "" : Name(e) ?? "", depth + 1);
        }
        static string? Name(JsonElement e) => e.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null;
    }

    // Firefox and its relatives keep them in a database. Windows has a reader for those built in.
    [DllImport("winsqlite3")] static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)] string file, out IntPtr db, int flags, IntPtr vfs);
    [DllImport("winsqlite3")] static extern int sqlite3_prepare_v2(IntPtr db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, int n, out IntPtr st, IntPtr tail);
    [DllImport("winsqlite3")] static extern int sqlite3_step(IntPtr st);
    [DllImport("winsqlite3")] static extern IntPtr sqlite3_column_text16(IntPtr st, int i);
    [DllImport("winsqlite3")] static extern int sqlite3_finalize(IntPtr st);
    [DllImport("winsqlite3")] static extern int sqlite3_close(IntPtr db);

    internal static void Firefox(string file, List<Bookmark> to)
    {
        // What changed lately is in a log beside it, sometimes for days, and the browser lets nobody else open the two together.
        // So then it's read from a copy, which is gone again right after.
        if (File.Exists(file + "-wal") && new FileInfo(file + "-wal").Length > 32)
        {
            string dir = Path.Combine(Path.GetTempPath(), "winnow-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(dir);
                string copy = Path.Combine(dir, "places.sqlite");
                for (int i = 0; i < 3; i++)
                {
                    var was = File.GetLastWriteTimeUtc(file);
                    Copy(file + "-wal", copy + "-wal");
                    Copy(file, copy);
                    if (File.GetLastWriteTimeUtc(file) == was) break; // or the browser was just moving things from one to the other
                }
                if (Ask(copy, true, to)) return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Write("bookmarks copy", ex); }
            finally { try { Directory.Delete(dir, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }
        }
        Ask(file, false, to);

        static void Copy(string from, string to)
        {
            using var a = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var b = new FileStream(to, FileMode.Create, FileAccess.Write);
            a.CopyTo(b);
        }
    }

    static bool Ask(string file, bool mine, List<Bookmark> to)
    {
        // Someone else's is opened read-only and "immutable", so it takes no lock and leaves the browser alone.
        int hr = sqlite3_open_v2(new Uri(file).AbsoluteUri + (mine ? "" : "?mode=ro&immutable=1"), out var db, (mine ? 0x2 : 0x1) | 0x40, 0);
        IntPtr st = 0;
        var found = new List<Bookmark>();
        try
        {
            if (hr == 0) hr = sqlite3_prepare_v2(db, "select b.title, p.url, case when f.parent > 1 then f.title end from moz_bookmarks b join moz_places p on b.fk = p.id left join moz_bookmarks f on b.parent = f.id where b.type = 1", -1, out st, 0);
            if (hr == 0)
            {
                while ((hr = sqlite3_step(st)) == 100) Add(found, Marshal.PtrToStringUni(sqlite3_column_text16(st, 0)), Marshal.PtrToStringUni(sqlite3_column_text16(st, 1)), Marshal.PtrToStringUni(sqlite3_column_text16(st, 2)));
                if (hr == 101) hr = 0;
            }
        }
        finally { if (st != 0) sqlite3_finalize(st); if (db != 0) sqlite3_close(db); }
        if (hr != 0) Log.Write($"bookmarks: database {hr}");
        if (hr == 0 || !mine) to.AddRange(found);
        return hr == 0;
    }
}
