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

    public static List<AppEntry> Games()
    {
        var res = new List<AppEntry>();
        try
        {
            string root = Root();
            if (root == "") return res;
            var libraries = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { root };
            string list = Path.Combine(root, "steamapps", "libraryfolders.vdf");
            if (File.Exists(list))
                foreach (Match m in Regex.Matches(File.ReadAllText(list), "\"path\"\\s+\"([^\"]+)\"")) libraries.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
            foreach (var lib in libraries)
            {
                string apps = Path.Combine(lib, "steamapps");
                if (!Directory.Exists(apps)) continue;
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
