using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Winnow;

/// Your own commands. What one does is kept as text: a link, a file or program with what goes after it, or "say:" and a sentence.
static class Own
{
    public const string Say = "say:", Ai = "ai:";
    static readonly string[] scripts = [".ps1", ".bat", ".cmd", ".py"];

    public static string Kind(string link) => link.StartsWith(Say) ? "say" : link.StartsWith(Ai) ? "ai" : Regex.IsMatch(link, @"^[a-z][\w+.-]+:", RegexOptions.IgnoreCase) ? "web" : "file";

    /// "https://…" for what's a link, also without its beginning.
    public static string? Link(string t)
    {
        if (t == "" || t.Contains(' ') || !t.Contains('.') && !t.Contains(':') || Regex.IsMatch(t, @"^[a-z]:|^\W", RegexOptions.IgnoreCase)) return null;
        string full = Kind(t) == "web" && !Regex.IsMatch(t, @"^[\w.-]+:\d+(?:/|$)") ? t : (t.StartsWith("localhost") ? "http://" : "https://") + t;
        return Uri.TryCreate(full.Replace("%s", "x"), UriKind.Absolute, out var u) && (u.Scheme is not ("http" or "https") || u.Host.Contains('.') || u.Host == "localhost") ? full : null;
    }

    static readonly HashSet<string> endings = [.. "com org net edu gov mil int io dev app ai co me tv gg us uk ca de fr es it nl eu info biz xyz online shop site store blog news tech cloud ly be ch at se no dk fi pl pt br mx jp in au nz ie link page health care center life live world media art design games game fm to cc so st vc ro cz gr hu tr il za kr cn tw hk sg ru ua ar cl pe ve cu do pr cr".Split(' ')];

    /// An address typed the way people do: "github.com/jsheeep", "192.168.1.20:8096", "localhost:3000". Null for a file name, an email address or a sum.
    public static string? Address(string t)
    {
        t = t.Trim();
        if (t.Length < 4 || t.Any(char.IsWhiteSpace) || t.Contains('@') || t.Contains('\\')) return null;
        if (Regex.IsMatch(t, @"^https?://[^\s/.]+\S*$", RegexOptions.IgnoreCase)) return Uri.TryCreate(t, UriKind.Absolute, out _) ? t : null;
        var m = Regex.Match(t, @"^(?<h>[\p{L}\d](?:[\p{L}\d-]*[\p{L}\d])?(?:\.[\p{L}\d](?:[\p{L}\d-]*[\p{L}\d])?)*)(?<p>:\d{2,5})?(?<r>[/?#]\S*)?$");
        if (!m.Success) return null;
        string host = m.Groups["h"].Value.ToLowerInvariant();
        bool here = host == "localhost" && (m.Groups["p"].Success || m.Groups["r"].Success), number = Regex.IsMatch(host, @"^\d{1,3}(?:\.\d{1,3}){3}$") && host.Split('.').All(n => int.Parse(n) < 256);
        if (!here && !number && (!host.Contains('.') || !(endings.Contains(host[(host.LastIndexOf('.') + 1)..]) || host.StartsWith("www.")))) return null;
        return (here || number ? "http://" : "https://") + t;
    }

    /// The file or program in it, and what comes after that. Null when it isn't there.
    public static (string path, string args)? File(string t)
    {
        t = Environment.ExpandEnvironmentVariables(t.Trim());
        if (t == "") return null;
        if (t[0] == '"')
        {
            int end = t.IndexOf('"', 1);
            return end < 2 ? null : There(t[1..end]) is { } p ? (p, t[(end + 1)..].Trim()) : null;
        }
        // Without quotes a path can have spaces, so it's the longest part that exists.
        for (int cut = t.Length; cut > 0; cut = t.LastIndexOf(' ', cut - 1))
            if (There(t[..cut].TrimEnd()) is { } p) return (p, t[cut..].Trim());
        return null;
    }

    static string? There(string p)
    {
        if (p.StartsWith(@"\\")) return p.Length > 4 && p.IndexOf('\\', 2) > 2 && !p.Contains(' ') ? p : null; // asking a server that's away takes ages
        if (p.Length > 2 && p[1] == ':') return Path.Exists(p) ? p : null;
        if (p.IndexOfAny(['\\', '/', ':', ' ', '*', '?']) >= 0 || p.Length < 2) return null;
        foreach (string dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
            foreach (string name in Path.HasExtension(p) ? new[] { p } : [p + ".exe", p + ".cmd", p + ".bat"])
                try { if (dir.Length > 2 && dir[1] == ':' && System.IO.File.Exists(Path.Combine(dir, name))) return Path.Combine(dir, name); } catch (ArgumentException) { }
        foreach (var root in new[] { Microsoft.Win32.Registry.CurrentUser, Microsoft.Win32.Registry.LocalMachine })
            try
            {
                using var k = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths\" + (Path.HasExtension(p) ? p : p + ".exe"));
                if ((k?.GetValue(null) as string)?.Trim('"') is { Length: > 3 } at && System.IO.File.Exists(at)) return at;
            }
            catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException) { }
        return null;
    }

    static string Ext(string path) => Path.GetExtension(path).ToLowerInvariant();
    public static bool Script(string path) => scripts.Contains(Ext(path));
    /// Has a window of its own that can be left out.
    public static bool Console(string link) => Kind(link) == "file" && File(link) is { } f && (Script(f.path) || Ext(f.path) == ".exe" && f.path.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.System), StringComparison.OrdinalIgnoreCase));

    /// What was typed, where %s is. It stays one argument, whatever is in it.
    public static string Fill(string args, string typed, string path)
    {
        string t = typed.Replace("\"", "");
        if (Ext(path) is ".bat" or ".cmd") t = Regex.Replace(t, "[%^&|<>!]", ""); // these mean something there
        if (t.EndsWith('\\')) t += "\\";
        args = args.Replace("\"%s\"", "%s");
        return Regex.Replace(args, @"(\S*)%s(\S*)", m => typed == "" ? m.Groups[1].Value + m.Groups[2].Value : m.Value.Contains('"') || !t.Contains(' ') ? m.Value.Replace("%s", t) : $"\"{m.Value.Replace("%s", t)}\"").Trim();
    }

    /// What starts it: a script needs the program that reads it.
    public static (string exe, string args) Start(string path, string args) => Ext(path) switch
    {
        ".ps1" => ("powershell.exe", $"-NoProfile -ExecutionPolicy RemoteSigned -File \"{path}\" {args}".Trim()),
        ".py" when There("py") is { } py => (py, $"\"{path}\" {args}".Trim()),
        ".py" when There("python") is { } python => (python, $"\"{path}\" {args}".Trim()),
        _ => (path, args)
    };

    /// Starts it. Without a window, ended gets the number it ended with.
    public static bool Run(string link, string typed, bool quiet, bool admin, Action<int, TimeSpan>? ended = null)
    {
        if (File(link) is not { } f) return false;
        var (exe, args) = Start(f.path, Fill(f.args, typed, f.path));
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), at = Script(f.path) ? Path.GetDirectoryName(f.path) ?? home : home;
        if (quiet && !admin)
            try
            {
                var began = DateTime.UtcNow;
                bool batch = Ext(exe) is ".bat" or ".cmd";
                var p = new Process { EnableRaisingEvents = true, StartInfo = new() { FileName = batch ? "cmd.exe" : exe, Arguments = batch ? $"/d /s /c \"\"{exe}\" {args}\"" : args, UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = at } };
                p.Exited += (_, _) => { int code = 0; try { code = p.ExitCode; } catch (InvalidOperationException) { } p.Dispose(); ended?.Invoke(code, DateTime.UtcNow - began); };
                p.Start();
                return true;
            }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 740) { } // it asks for administrator rights, so Windows has to show that
            catch (Exception ex) { Log.Write("own command", ex); return false; }
        return Shell.Open(exe, admin, args, at);
    }

    /// In a few words, what it does.
    public static string About(string link)
    {
        if (Kind(link) == "say") return link[Say.Length..];
        if (Kind(link) == "ai") return link[Ai.Length..];
        if (Kind(link) == "web") return Regex.Replace(link, @"^https?://(?:www\.)?|/$", "");
        if (File(link) is not { } f) return link;
        return (Path.GetFileName(f.path.TrimEnd('\\')) is { Length: > 0 } n ? n : f.path) + (f.args != "" ? " " + f.args : "");
    }
}
