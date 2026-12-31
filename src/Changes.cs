using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Winnow;

/// A version and what's different in it. Try is something to type that shows it.
sealed record Change(Version Version, string Date, List<(string text, string? tryIt)> Lines);

static class Changes
{
    static List<Change>? mine;

    /// All versions up to this one, from the list that also makes the notes on GitHub.
    public static List<Change> All
    {
        get
        {
            if (mine != null) return mine;
            using var s = typeof(Changes).Assembly.GetManifestResourceStream("CHANGELOG.md");
            return mine = s == null ? [] : Read(new StreamReader(s).ReadToEnd());
        }
    }

    public static List<Change> Read(string text)
    {
        var res = new List<Change>();
        foreach (var raw in text.Split('\n'))
        {
            string line = raw.Trim();
            if (Regex.Match(line, @"^## v?(\d+\.\d+\.\d+)(?: \((.+?)(?:, \d{4})?\))?$") is { Success: true } m) res.Add(new(Version.Parse(m.Groups[1].Value), m.Groups[2].Value, []));
            else if (line.StartsWith("- ") && res.Count > 0) res[^1].Lines.Add(Line(line[2..]));
        }
        return res;
    }

    /// The notes of one release on GitHub: only its lines.
    public static List<(string, string?)> Notes(string text) => text.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("- ")).Take(12).Select(l => Line(l[2..])).ToList();

    /// One thing to type at the end can be tried from its row. Anywhere else, or with more of them, they're part of the sentence.
    public static (string text, string? tryIt) Line(string s) => Regex.Match(s, "^([^`]*?):? `([^`]+)`$") is { Success: true } m ? (m.Groups[1].Value, m.Groups[2].Value) : (Regex.Replace(s, "`([^`]+)`", "“$1”"), null);
}
