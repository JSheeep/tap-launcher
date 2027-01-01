using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;

namespace Winnow;

/// Telling us about something that's wrong. Nothing is sent from here: it's a form on GitHub, and you decide what goes in.
sealed partial class Launcher
{
    const string ReportPage = "Report a problem";

    IEnumerable<Item> ReportRows()
    {
        yield return new() { Key = "report:form", Title = "Fill in the form", Glyph = Glyphs.Web, Right = "On GitHub, with an account", Verb = "Open", Run = () => Shell.Open($"{Updates.Page}/issues/new?template=problem.yml&version={Updates.Current}&windows={Environment.OSVersion.Version.Build}") };
        yield return new() { Key = "report:copy", Title = "Copy what went wrong", Glyph = Glyphs.Copy, Right = "To paste in the form", Verb = "Copy", Run = () => { if (Copy(Recently())) Say("Copied. Have a look before you share it"); return false; } };
        yield return new()
        {
            Key = "report:see", Title = "Read it first", Glyph = Glyphs.File, Right = "Your name is left out", Verb = "Open", Run = () =>
            {
                string f = Path.Combine(Path.GetTempPath(), "Winnow problem.txt");
                try { File.WriteAllText(f, Recently()); } catch (Exception ex) { Log.Write("report", ex); Say("Couldn't open it. It may have been moved, or no app opens that kind"); return false; }
                return Shell.Open(f);
            }
        };
    }

    /// The end of the log, without the name of your account or PC.
    static string Recently()
    {
        string log = "";
        try { log = File.ReadAllText(Path.Combine(Config.Folder, "log.txt")); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        if (log.Length > 12_000) log = log[(log.IndexOf('\n', log.Length - 12_000) + 1)..];
        return $"Winnow {Updates.Current}, Windows {Environment.OSVersion.Version}\r\n\r\n" + (log.Trim() == "" ? "Nothing went wrong that Winnow noticed." : Unnamed(log));
    }

    internal static string Unnamed(string s)
    {
        foreach (var (name, with) in new[] { (Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), @"C:\Users\you"), (Environment.UserName, "you"), (Environment.MachineName, "pc") })
            if (name.Length > 2) s = s.Replace(name, with, StringComparison.OrdinalIgnoreCase);
        return s;
    }
}
