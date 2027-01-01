using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Winnow;

sealed record Note(string Text, DateTime At, bool Done);

/// Short notes, one on each line of a plain text file: "[ ] 2026-12-29 17:40  call the supplier". It can be changed by hand too.
static class Notes
{
    public static string FilePath => Path.Combine(Config.Folder, "notes.txt");
    const string stamp = "yyyy-MM-dd HH:mm";

    internal static Note? Read(string line)
    {
        if (line.Trim() == "") return null;
        var m = Regex.Match(line, @"^\s*(?:\[([ xX]?)\]\s*)?(?:(\d{4}-\d\d-\d\d \d\d:\d\d)\s+)?(.+?)\s*$");
        if (!m.Success) return null;
        DateTime.TryParseExact(m.Groups[2].Value, stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out var at);
        return new(m.Groups[3].Value, at, m.Groups[1].Value is "x" or "X");
    }

    internal static string Line(Note n) => $"[{(n.Done ? "x" : " ")}] {(n.At == default ? "" : n.At.ToString(stamp, CultureInfo.InvariantCulture) + "  ")}{n.Text}";

    /// Newest first, and what's done after the rest.
    public static List<Note> All()
    {
        try { return File.Exists(FilePath) ? File.ReadAllLines(FilePath).Select(Read).OfType<Note>().Reverse().OrderBy(n => n.Done).ToList() : []; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Write("notes", ex); return []; }
    }

    /// "what did i note about the supplier", "ask my notes when the rent is due". What it's about.
    public static string? Asked(string text)
    {
        if (!text.Contains("note", StringComparison.OrdinalIgnoreCase) && !text.Contains("wr", StringComparison.OrdinalIgnoreCase) && !text.Contains("jot", StringComparison.OrdinalIgnoreCase)) return null;
        string q = Regex.Replace(text.Trim().TrimEnd('?', '.', '!'), @"\s+", " ");
        foreach (var p in new[]
        {
            @"^(?:ask|check|search|look (?:in|through)|find in|go through) (?:my |the )?notes[,:]? (?:(?:for|about|if|whether) )?(?<q>.+)$", @"^(?:what|which|when|where) (?:did|have|had) i (?:just )?(?:note|noted|write|written|wrote|jot|jotted)(?: down)? (?:about|on|for|regarding) (?<q>.+)$",
            @"^(?:what|which|when|where) do(?:es)? my notes say (?:about|on|for) (?<q>.+)$", @"^did i (?:note|write|jot)(?: down)? (?:anything |something )?(?:about |on )?(?<q>.+)$", @"^(?<q>.{4,}?),? (?:in|from|according to|based on) my notes$"
        })
            if (Regex.Match(q, p, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) is { Success: true } m && !Regex.IsMatch(m.Groups["q"].Value, "^(?:open|show|find|search|look|put|save|write|add)(?: (?:it|this|that))?$", RegexOptions.IgnoreCase)) return m.Groups["q"].Value.Trim();
        return null;
    }

    static readonly HashSet<string> small = [.. "the a an of to and or in is are was were be i you he she it we they my your his her its our this that these those for with at by from as if but not do does did have has had what when where who which how why about on me any there will would can could should".Split(' ')];

    static IEnumerable<string> Words(string s) => Regex.Matches(s.ToLowerInvariant(), @"[\p{L}\p{N}]+").Select(m => m.Value).Where(w => w.Length > 1 && !small.Contains(w)).Select(Stem);
    /// "suppliers", "calling" and "called" count as the same as without their endings.
    static string Stem(string w) => w.Length > 5 && w.EndsWith("ing") ? w[..^3] : w.Length > 4 && w.EndsWith("ed") ? w[..^2] : w.Length > 3 && w.EndsWith('s') && !w.EndsWith("ss") ? w[..^1] : w;

    /// The notes that have the most to do with these words, best first. Words that few notes have count for more.
    public static List<Note> About(string words, List<Note> all)
    {
        var want = Words(words).Distinct().ToList();
        var each = all.Select(n => (n, has: Words(n.Text).ToHashSet())).ToList();
        bool Has(HashSet<string> set, string w) => set.Contains(w) || w.Length > 3 && set.Any(h => h.StartsWith(w) || h.Length > 3 && w.StartsWith(h));
        var weight = want.ToDictionary(w => w, w => Math.Log(1 + all.Count / (double)Math.Max(1, each.Count(e => Has(e.has, w)))));
        return [.. each.Select(e => (e.n, score: want.Where(w => Has(e.has, w)).Sum(w => weight[w]))).Where(x => x.score > 0).OrderByDescending(x => x.score).ThenByDescending(x => x.n.At).Select(x => x.n)];
    }

    static bool Try(Action change)
    {
        try { Directory.CreateDirectory(Config.Folder); change(); return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Write("notes", ex); return false; }
    }

    static string Clean(string s) => Regex.Replace(s.Trim(), @"\s+", " ");

    public static bool Add(string text) => Try(() =>
    {
        // Written by hand, the last line may not have an end.
        string all = File.Exists(FilePath) ? File.ReadAllText(FilePath) : "";
        File.AppendAllText(FilePath, (all != "" && !all.EndsWith('\n') ? Environment.NewLine : "") + Line(new(Clean(text), DateTime.Now, false)) + Environment.NewLine);
    });

    /// Changes one, or removes it when there's nothing to put in its place. The other lines stay exactly as they are.
    public static bool Change(Note old, Note? now) => Try(() =>
    {
        var lines = File.ReadAllLines(FilePath).ToList();
        int i = lines.FindIndex(l => Read(l) == old);
        if (i < 0) return;
        if (now == null) lines.RemoveAt(i); else lines[i] = Line(now with { Text = Clean(now.Text) });
        string tmp = FilePath + ".tmp";
        File.WriteAllLines(tmp, lines);
        File.Move(tmp, FilePath, true);
    });
}
