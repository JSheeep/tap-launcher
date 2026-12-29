using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Winnow;

sealed record Bookmark(string Name, string Url, string Host);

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
            foreach (var f in Under(Path.Combine(Local, b), "Bookmarks")) yield return f;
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
        string now = string.Join("|", files.Select(f => f + File.GetLastWriteTimeUtc(f).Ticks));
        if (now == stamp) return null;
        stamp = now;
        var res = new List<Bookmark>();
        foreach (var f in files)
            try { if (f.EndsWith(".sqlite")) Firefox(f, res); else Chrome(f, res); } catch (Exception ex) { Log.Write("bookmarks", ex); }
        return res.DistinctBy(b => b.Url).ToList();
    }

    static void Add(List<Bookmark> to, string? name, string? url)
    {
        // Only websites: a bookmark can also hold a script.
        if (to.Count >= 20_000 || url == null || !Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https")) return;
        string host = u.Host.StartsWith("www.") ? u.Host[4..] : u.Host;
        to.Add(new(string.IsNullOrWhiteSpace(name) ? host : name.Trim(), url, host));
    }

    internal static void Chrome(string file, List<Bookmark> to)
    {
        using var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var doc = JsonDocument.Parse(s, new JsonDocumentOptions { MaxDepth = 256 });
        if (doc.RootElement.TryGetProperty("roots", out var roots)) foreach (var r in roots.EnumerateObject()) Walk(r.Value);

        void Walk(JsonElement e)
        {
            if (e.ValueKind != JsonValueKind.Object) return;
            if (e.TryGetProperty("url", out var url)) Add(to, e.TryGetProperty("name", out var n) ? n.GetString() : null, url.GetString());
            else if (e.TryGetProperty("children", out var c) && c.ValueKind == JsonValueKind.Array) foreach (var x in c.EnumerateArray()) Walk(x);
        }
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
        // Read-only and "immutable", so it takes no lock and leaves the browser alone while it's open.
        int hr = sqlite3_open_v2(new Uri(file).AbsoluteUri + "?mode=ro&immutable=1", out var db, 0x1 | 0x40, 0);
        IntPtr st = 0;
        try
        {
            if (hr != 0 || (hr = sqlite3_prepare_v2(db, "select b.title, p.url from moz_bookmarks b join moz_places p on b.fk = p.id where b.type = 1", -1, out st, 0)) != 0) { Log.Write($"bookmarks: database {hr}"); return; }
            while (sqlite3_step(st) == 100) Add(to, Marshal.PtrToStringUni(sqlite3_column_text16(st, 0)), Marshal.PtrToStringUni(sqlite3_column_text16(st, 1)));
        }
        finally { if (st != 0) sqlite3_finalize(st); if (db != 0) sqlite3_close(db); }
    }
}
