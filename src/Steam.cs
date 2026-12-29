using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Winnow;

/// Installed Steam games, read from the files Steam keeps next to them.
static class Steam
{
    public const string Run = "steam://rungameid/";
    static readonly Dictionary<string, string> folders = new(); // game id, install folder

    static string Root()
    {
        using var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
        return (k?.GetValue("SteamPath") as string ?? "").Replace('/', '\\');
    }

    public static void Quit() { if (Root() is { Length: > 0 } r) Shell.Open(Path.Combine(r, "steam.exe"), false, "-shutdown"); }

    public static string Folder(string gameId) { lock (folders) return folders.GetValueOrDefault(gameId[Run.Length..]) ?? ""; }

    /// Whether a program is part of this game. Its window can be named anything; where it's installed doesn't lie.
    public static bool Owns(string gameId, string program)
    {
        string? folder;
        lock (folders) folders.TryGetValue(gameId[Run.Length..], out folder);
        return folder != null && program.StartsWith(folder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
    }

    static string Value(string text, string key) => Regex.Match(text, $"\"{key}\"\\s+\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.IgnoreCase) is { Success: true } m ? Regex.Unescape(m.Groups[1].Value) : "";

    static IEnumerable<string> Libraries(string root)
    {
        var all = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { root };
        string list = Path.Combine(root, "steamapps", "libraryfolders.vdf");
        if (File.Exists(list))
            foreach (Match m in Regex.Matches(File.ReadAllText(list), "\"path\"\\s+\"([^\"]+)\"")) all.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
        return all.Select(l => Path.Combine(l, "steamapps")).Where(Directory.Exists);
    }

    /// What Steam is downloading or putting in place, with how far it is. A paused one counts, since it isn't done. Null when that can't be read.
    public static List<(string name, int? part)>? Downloading()
    {
        try
        {
            var res = new List<(string, int?)>();
            string root = Root();
            if (root == "") return res;
            foreach (var apps in Libraries(root))
                foreach (var f in Directory.EnumerateFiles(apps, "appmanifest_*.acf"))
                {
                    string t;
                    using (var r = new StreamReader(new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))) t = r.ReadToEnd();
                    if (!int.TryParse(Value(t, "StateFlags"), out int state)) return null; // being written just now
                    string id = Value(t, "appid");
                    using var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam\Apps\" + id);
                    // An installed game with an update for later has neither of these. Started, downloading, checking and the like do.
                    bool busy = (state & 4) == 0 && (state & 2) != 0 || (state & 0x7F0700) != 0 || k?.GetValue("Updating") is 1;
                    if (!busy) continue;
                    double all = double.TryParse(Value(t, "BytesToDownload"), out var a) ? a : 0, have = double.TryParse(Value(t, "BytesDownloaded"), out var h) ? h : 0;
                    res.Add((Value(t, "name") is { Length: > 0 } name ? name : "A game", all > 0 && have > 0 ? (int)Math.Clamp(Math.Floor(have / all * 100), 0, 100) : null));
                }
            return res;
        }
        catch (Exception ex) { Log.Write("steam downloads", ex); return null; }
    }

    public static List<AppEntry> Games()
    {
        var res = new List<AppEntry>();
        try
        {
            string root = Root();
            if (root == "") return res;
            foreach (var apps in Libraries(root))
            {
                foreach (var f in Directory.EnumerateFiles(apps, "appmanifest_*.acf"))
                    try
                    {
                        string t = File.ReadAllText(f), id = Value(t, "appid"), name = Value(t, "name");
                        if (id == "" || name == "" || !int.TryParse(Value(t, "StateFlags"), out int state) || (state & 4) == 0) continue; // not fully installed
                        if (id == "228980" || Regex.IsMatch(name, "^(Proton |Steam Linux Runtime|Steamworks)")) continue;
                        lock (folders) folders[id] = Path.Combine(apps, "common", Value(t, "installdir"));
                        res.Add(new(Run + id, name, Run + id));
                    }
                    catch (Exception ex) { Log.Write("game " + f, ex); }
            }
        }
        catch (Exception ex) { Log.Write("steam", ex); }
        return res;
    }

    /// The game's own icon if its program can be found, or the small one Steam keeps.
    public static BitmapSource? Icon(string path, string name)
    {
        string id = path[Run.Length..];
        string? folder;
        lock (folders) folders.TryGetValue(id, out folder);
        if (folder != null && Directory.Exists(folder) && Program(folder, name) is { } exe && Shell.Icon(exe, 256, name) is { } icon) return icon;
        string cache = Path.Combine(Root(), "appcache", "librarycache");
        string old = Path.Combine(cache, id + "_icon.jpg"), own = Path.Combine(cache, id);
        string? small = File.Exists(old) ? old : Directory.Exists(own) ? Directory.EnumerateFiles(own, "*.jpg").FirstOrDefault(f => Path.GetFileNameWithoutExtension(f).Length == 40) : null;
        if (small == null) return null;
        var img = new BitmapImage();
        img.BeginInit();
        img.UriSource = new Uri(small);
        img.CacheOption = BitmapCacheOption.OnLoad;
        img.EndInit();
        img.Freeze();
        return img;
    }

    static string? Program(string folder, string name)
    {
        string want = Plain(name);
        var found = new List<(int score, long size, string path)>();
        var todo = new Queue<(string dir, int depth)>();
        todo.Enqueue((folder, 0));
        for (int seen = 0; todo.Count > 0 && seen < 400; seen++)
        {
            var (dir, depth) = todo.Dequeue();
            try
            {
                foreach (var f in Directory.EnumerateFiles(dir, "*.exe"))
                {
                    string n = Plain(Path.GetFileNameWithoutExtension(f));
                    if (Regex.IsMatch(n, "unins|crash|redist|setup|install|report|helper|dotnet|easyanticheat|battleye|prereq|config")) continue;
                    int score = n == want ? 4 : n.Contains(want) || want.Contains(n) && n.Length > 2 ? 3 : n.StartsWith(want[..Math.Min(4, want.Length)]) ? 2 : 1;
                    found.Add((score, new FileInfo(f).Length, f));
                }
                if (depth < 4) foreach (var d in Directory.EnumerateDirectories(dir)) todo.Enqueue((d, depth + 1));
            }
            catch { }
        }
        return found.OrderByDescending(f => f.score).ThenByDescending(f => f.size).FirstOrDefault().path;
    }

    static string Plain(string s) => new(s.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
}
