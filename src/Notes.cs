using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Winnow;

/// Text has all its lines. The first is its title.
sealed record Note(string Text, DateTime At, bool Done, bool Pin = false)
{
    public string Title => Text.Split('\n', 2)[0];
    public string Rest => Text.Split('\n', 2) is [_, var r] ? r.Trim() : "";
}

/// Short notes in a plain text file: "[ ] 2026-12-29 17:40  call the supplier". More lines of the same note are below it, four spaces in, and [*] is a pinned one. It can be changed by hand too.
static class Notes
{
    public static string FilePath => Path.Combine(Config.Folder, "notes.txt");
    static string GonePath => Path.Combine(Config.Folder, "notes deleted.txt");
    const string stamp = "yyyy-MM-dd HH:mm", inset = "    ";
    public const int Waits = 30; // days that a deleted one can still come back

    internal static Note? Read(string text)
    {
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        if (lines[0].Trim() == "") return null;
        var m = Regex.Match(lines[0], @"^\s*(?:\[([ xX*]?)\]\s*)?(?:(\d{4}-\d\d-\d\d \d\d:\d\d)\s+)?(.+?)\s*$");
        if (!m.Success) return null;
        DateTime.TryParseExact(m.Groups[2].Value, stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out var at);
        string rest = string.Join("\n", lines.Skip(1).Select(l => (l.StartsWith(inset) ? l[4..] : l.TrimStart('\t')).TrimEnd())).TrimEnd();
        return new(m.Groups[3].Value + (rest.Trim() == "" ? "" : "\n" + rest), at, m.Groups[1].Value is "x" or "X", m.Groups[1].Value == "*");
    }

    internal static string Line(Note n)
    {
        var lines = n.Text.Split('\n');
        return string.Join(Environment.NewLine, lines.Skip(1).Select(l => inset + l).Prepend($"[{(n.Done ? "x" : n.Pin ? "*" : " ")}] {(n.At == default ? "" : n.At.ToString(stamp, CultureInfo.InvariantCulture) + "  ")}{lines[0]}"));
    }

    /// Where each one starts, and how many lines it takes. Empty lines in between belong to none.
    static List<(int from, int lines)> Split(IReadOnlyList<string> all)
    {
        var res = new List<(int from, int lines)>();
        for (int i = 0; i < all.Count; i++)
        {
            if (all[i].Trim() == "") continue;
            bool more = res.Count > 0 && (all[i].StartsWith(inset) || all[i][0] == '\t') && !Regex.IsMatch(all[i], @"^\s*\[[ xX*]?\]");
            if (more) res[^1] = (res[^1].from, i - res[^1].from + 1); else res.Add((i, 1));
        }
        return res;
    }

    static string Block(IReadOnlyList<string> all, (int from, int lines) at) => string.Join("\n", all.Skip(at.from).Take(at.lines));
    internal static List<string> Blocks(IReadOnlyList<string> all) => [.. Split(all).Select(at => Block(all, at))];
    /// Each one as it's written in the file.
    public static List<string> Written() => File.Exists(FilePath) ? Blocks(File.ReadAllLines(FilePath)) : [];

    /// Pinned ones, then the newest, and what's done after the rest.
    public static List<Note> All()
    {
        try { return Written().Select(Read).OfType<Note>().Reverse().OrderBy(n => n.Done ? 2 : n.Pin ? 0 : 1).ToList(); }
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

    /// The first line in one piece. The others as they are, apart from spaces nobody sees.
    internal static string Clean(string s)
    {
        var lines = s.ReplaceLineEndings("\n").Trim().Split('\n');
        return string.Join("\n", lines.Skip(1).Select(l => l.Replace("\t", "  ").TrimEnd()).Prepend(Regex.Replace(lines[0].Trim(), @"\s+", " ")));
    }

    static void Append(string path, string what)
    {
        // Written by hand, the last line may not have an end.
        string all = File.Exists(path) ? File.ReadAllText(path) : "";
        File.AppendAllText(path, (all != "" && !all.EndsWith('\n') ? Environment.NewLine : "") + what + Environment.NewLine);
    }

    static void Write(string path, List<string> lines)
    {
        File.WriteAllLines(path + ".tmp", lines);
        File.Move(path + ".tmp", path, true);
    }

    public static bool Add(string text) => Try(() => Append(FilePath, Line(new(Clean(text), DateTime.Now, false))));

    /// Changes one, or removes it when there's nothing to put in its place. The other lines stay exactly as they are.
    public static bool Change(Note old, Note? now) => Try(() =>
    {
        var lines = File.ReadAllLines(FilePath).ToList();
        var at = Split(lines).FirstOrDefault(b => Read(Block(lines, b)) == old);
        if (at.lines == 0) return;
        lines.RemoveRange(at.from, at.lines);
        if (now != null) lines.InsertRange(at.from, Line(now with { Text = Clean(now.Text) }).Split(Environment.NewLine));
        Write(FilePath, lines);
    });

    // ---------- deleted ones ----------
    // Each has a line above it with when that was.
    const string when = "Deleted ";

    /// The ones that can still come back, latest first.
    public static List<(Note n, DateTime at)> Gone()
    {
        var res = new List<(Note, DateTime)>();
        try
        {
            if (!File.Exists(GonePath)) return res;
            DateTime at = default;
            foreach (string b in Blocks(File.ReadAllLines(GonePath)))
                if (b.StartsWith(when) && DateTime.TryParseExact(b[when.Length..].Trim(), stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) at = d;
                else if (Read(b) is { } n && DateTime.Now - at < TimeSpan.FromDays(Waits)) res.Add((n, at));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Write("notes", ex); }
        res.Reverse();
        return res;
    }

    /// Writes down only these, so what's been there too long goes for good.
    static void KeepGone(IEnumerable<(Note n, DateTime at)> latestFirst)
    {
        var lines = latestFirst.Reverse().SelectMany(g => new[] { when + g.at.ToString(stamp, CultureInfo.InvariantCulture), Line(g.n) }).ToList();
        if (lines.Count == 0) File.Delete(GonePath); else Write(GonePath, lines);
    }

    public static bool Delete(Note n) => Try(() => KeepGone(Gone().Prepend((n, DateTime.Now)))) && Change(n, null);
    public static bool PutBack(Note n) => Try(() => Append(FilePath, Line(n))) && Try(() => KeepGone(Gone().Where(g => g.n != n)));
    public static bool ForGood(Note? n) => Try(() => KeepGone(n == null ? [] : Gone().Where(g => g.n != n)));
    /// Called once in a while: nothing waits longer than it says.
    public static void Tidy() { if (File.Exists(GonePath)) Try(() => KeepGone(Gone())); }
}
