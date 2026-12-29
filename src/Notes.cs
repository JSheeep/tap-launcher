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
