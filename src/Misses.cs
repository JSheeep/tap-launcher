using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Winnow;

/// What you typed that Winnow found nothing for. Only when you turned that on, only in a file on this PC, and nothing is ever sent.
static class Misses
{
    const int Most = 200;
    static string FilePath => Path.Combine(Config.Folder, "missed.txt");

    /// Newest first, with how often.
    public static List<(string text, int times)> All()
    {
        try
        {
            return File.ReadAllLines(FilePath).Select(l => l.Split('\t', 2)).Where(p => p.Length == 2 && int.TryParse(p[0], out _)).Select(p => (p[1], int.Parse(p[0]))).ToList();
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return []; }
        catch (Exception ex) { Log.Write("reading what was missed", ex); return []; }
    }

    /// Left out: anything long, and what looks like an address, a link, a number or a code, since those are private more often than useful.
    public static bool Worth(string s) => s.Length is > 2 and <= 80 && s.Contains(' ') && !Regex.IsMatch(s, @"@|://|\\|\d{4,}|\b(?=\w*\d)(?=\w*[a-z])\w{9,}\b", RegexOptions.IgnoreCase);

    public static void Add(string s)
    {
        s = Regex.Replace(s.Trim(), @"\s+", " ");
        if (!Worth(s)) return;
        var all = All();
        int at = all.FindIndex(m => m.text.Equals(s, StringComparison.OrdinalIgnoreCase));
        int times = at < 0 ? 1 : all[at].times + 1;
        if (at >= 0) all.RemoveAt(at);
        all.Insert(0, (s, times));
        Write(all.Take(Most));
    }

    public static void Remove(string s) => Write(All().Where(m => m.text != s));

    public static void Clear() { try { File.Delete(FilePath); } catch (Exception ex) { Log.Write("forgetting what was missed", ex); } }

    static void Write(IEnumerable<(string text, int times)> all)
    {
        try { Directory.CreateDirectory(Config.Folder); File.WriteAllLines(FilePath, all.Select(m => m.times + "\t" + m.text)); }
        catch (Exception ex) { Log.Write("keeping what was missed", ex); }
    }
}
