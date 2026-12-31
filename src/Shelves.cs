using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Winnow;

/// Looks through your own folders for files of a kind and from a time. Reads names and dates, never what's in them.
static class Shelves
{
    static string Home(string name) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), name);
    public static string Pictures(Config c) => c.PictureFolder != "" ? c.PictureFolder : Shot.Usual(false);
    public static string Videos(Config c) => c.VideoFolder != "" ? c.VideoFolder : Shot.Usual(true);
    static readonly HashSet<string> skip = new(StringComparer.OrdinalIgnoreCase) { "node_modules", "__pycache__", "bin", "obj", "venv", "dist", "build", "target", "packages", "cache", "temp" };

    /// Newest first. Gives up after a few seconds with what it has.
    public static List<(FileEntry, DateTime)> Find(FileAsk ask, string pictures, string videos, Func<bool> stale)
    {
        bool shots = ask.Kind == "screenshot", downloaded = ask.Did == "downloaded";
        var folders = downloaded ? [Home("Downloads")] : shots ? new[] { pictures, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots"), Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) }
            : ask.Kind == "recording" ? [videos, Environment.GetFolderPath(Environment.SpecialFolder.MyVideos)]
            : [Home("Downloads"), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), pictures, videos];
        long stop = Environment.TickCount64 + 2500;
        // Made or put there, unless it's about working on it.
        bool made = downloaded || ask.Did is "saved" or "made" or "created" or "took" or "recorded" or "got" or "scanned" or "exported" || ask.Did == "" && ask.Kind is "screenshot" or "recording" or "picture" or "download";
        var words = ask.Words.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var found = new List<(FileEntry, DateTime)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<(string path, int deep)>(folders.Where(f => f != "" && Directory.Exists(f)).Select(f => (Path.TrimEndingDirectorySeparator(f), 0)));
        var how = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint };
        while (queue.TryDequeue(out var dir) && Environment.TickCount64 < stop && !stale())
        {
            if (!seen.Add(dir.path)) continue;
            try
            {
                var here = new DirectoryInfo(dir.path);
                foreach (var f in here.EnumerateFiles("*", how))
                {
                    if (ask.Types.Length > 0 && !ask.Types.Contains(f.Extension.TrimStart('.'), StringComparer.OrdinalIgnoreCase) || f.Extension is ".lnk" or ".tmp" or ".crdownload" or ".part" or ".ini") continue;
                    var at = made ? f.CreationTime : f.LastWriteTime;
                    if (at < ask.From || at >= ask.To || words.Any(w => !f.Name.Contains(w, StringComparison.OrdinalIgnoreCase))) continue;
                    if (shots && !dir.path.Contains("Screenshot", StringComparison.OrdinalIgnoreCase) && !dir.path.Equals(pictures, StringComparison.OrdinalIgnoreCase) && !f.Name.Contains("screenshot", StringComparison.OrdinalIgnoreCase)) continue;
                    found.Add((new(f.Name, f.FullName, false), at));
                }
                if (dir.deep < 5) foreach (var d in here.EnumerateDirectories("*", how)) if (!skip.Contains(d.Name) && d.Name[0] != '.') queue.Enqueue((d.FullName, dir.deep + 1));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return found.DistinctBy(f => f.Item1.Path).OrderByDescending(f => f.Item2).Take(40).ToList();
    }
}
