using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Winnow;

/// RivaTuner Statistics Server, which holds games to a frame rate. It has a library for other programs to change its settings with, and this only uses that.
static unsafe class Rtss
{
    static string? exe;
    static long looked = -100_000;

    /// Where it's installed. Empty when it isn't.
    public static string Path
    {
        get
        {
            if (exe is { Length: > 0 } && File.Exists(exe)) return exe;
            if (exe != null && Environment.TickCount64 - looked < 30_000) return exe;
            looked = Environment.TickCount64;
            string? said = null;
            try { said = Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Unwinder\RTSS", "InstallPath", null) as string; } catch (Exception ex) when (ex is IOException or System.Security.SecurityException) { }
            string usual = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "RivaTuner Statistics Server", "RTSS.exe");
            return exe = new[] { said, usual }.FirstOrDefault(p => p != null && File.Exists(p) && File.Exists(Library(p))) ?? "";
        }
    }

    static string Library(string exe) => System.IO.Path.Combine(System.IO.Path.GetDirectoryName(exe)!, "RTSSHooks64.dll");

    public static bool Running
    {
        get
        {
            var all = Process.GetProcessesByName("RTSS");
            foreach (var p in all) p.Dispose();
            return all.Length > 0;
        }
    }

    static IntPtr lib;
    static readonly object one = new();
    static IntPtr F(string name) => NativeLibrary.GetExport(lib, name);

    static bool Load()
    {
        if (lib != 0) return true;
        return Path != "" && NativeLibrary.TryLoad(Library(Path), out lib);
    }

    static void With(string profile, string call)
    {
        var s = Marshal.StringToHGlobalAnsi(profile);
        try { ((delegate* unmanaged<IntPtr, void>)F(call))(s); } finally { Marshal.FreeHGlobal(s); }
    }

    static bool Property(string call, string name, ref int value)
    {
        var s = Marshal.StringToHGlobalAnsi(name);
        try { fixed (int* v = &value) return ((delegate* unmanaged<IntPtr, int*, uint, int>)F(call))(s, v, 4) != 0; } finally { Marshal.FreeHGlobal(s); }
    }

    /// The limit for a game, by the name of its program, or for every game when that's empty. 0 is none. Null: it can't be read.
    public static double? Get(string game)
    {
        lock (one)
            try
            {
                if (!Load()) return null;
                With(game, "LoadProfile");
                int limit = 0, per = 1;
                if (!Property("GetProfileProperty", "FramerateLimit", ref limit)) return null;
                if (!Property("GetProfileProperty", "FramerateLimitDenominator", ref per) || per < 1) per = 1;
                return Math.Round(limit / (double)per, 3);
            }
            catch (Exception ex) { Log.Write("rtss", ex); return null; }
    }

    /// What went wrong, or null.
    public static string? Set(string game, double fps)
    {
        lock (one)
            try
            {
                if (!Load()) return "Couldn't reach RivaTuner";
                bool whole = fps == Math.Floor(fps);
                int per = whole ? 1 : 1000, limit = (int)Math.Round(fps * per);
                With(game, "LoadProfile");
                if (!Property("SetProfileProperty", "FramerateLimitDenominator", ref per) && !whole) return "This version of RivaTuner only does whole numbers"; // older ones don't have that
                if (!Property("SetProfileProperty", "FramerateLimit", ref limit)) return "RivaTuner didn't take that";
                With(game, "SaveProfile");
                ((delegate* unmanaged<void>)F("UpdateProfiles"))();
                // It says nothing when its folder can't be written to, so look whether it stuck.
                With("", "LoadProfile");
                return Get(game) is { } now && Math.Abs(now - fps) < 0.01 ? null : "Windows only lets an administrator change RivaTuner's settings here";
            }
            catch (Exception ex) { Log.Write("rtss", ex); return "Couldn't change RivaTuner's settings"; }
    }

    // ---------- what's asked ----------
    /// Fps: 0 is no cap, and null only asks about it. Where: a game, "everywhere", or empty when it isn't said.
    public static (double? fps, string where)? Read(string text)
    {
        string q = Regex.Replace(text.Trim().ToLowerInvariant().TrimEnd('?', '.'), @"\s+", " ");
        if (!q.Contains("cap") && !q.Contains("limit") && !q.Contains("lock")) return null;
        const string rate = "(?:fps|frames?(?: ?rates?)?(?: per second)?)", where = @"(?: (?<w>everywhere)| (?:in|on|for) (?:the game )?(?<w>.+))?", the = "(?:the |my )?";
        Match M(string p) => Regex.Match(q, $"^(?:please )?(?:{p}){where}$", RegexOptions.CultureInvariant);
        string W(Match m) => m.Groups["w"].Value.Trim() is var w && w is "all games" or "every game" or "games" or "everything" ? "everywhere" : w is "this game" or "this" or "it" ? "" : w;
        var off = M($"cap off|un-?cap(?: {the}{rate})?|no {rate} (?:cap|limit)|(?:turn off|remove|disable|stop) {the}{rate} (?:cap|limit)|{rate} (?:cap|limit) off|turn {the}{rate} (?:cap|limit) off|(?:unlimited|unlock) {rate}");
        if (off.Success) return (0, W(off));
        var on = M($@"cap(?: {the}(?:{rate}|games?|it))?(?: at| to)? (?<n>\d{{2,3}}(?:\.\d{{1,3}})?)(?: ?{rate})?|(?:limit|lock) {the}(?:{rate}|games?)(?: at| to)? (?<n>\d{{2,3}}(?:\.\d{{1,3}})?)(?: ?{rate})?|(?:limit|lock)(?: at| to)? (?<n>\d{{2,3}}) ?{rate}|(?:set )?{the}{rate} (?:cap|limit)(?: at| to| of)? (?<n>\d{{2,3}}(?:\.\d{{1,3}})?)(?: ?{rate})?|(?<n>\d{{2,3}}) {rate} (?:cap|limit)");
        if (on.Success) return (double.Parse(on.Groups["n"].Value, CultureInfo.InvariantCulture), W(on));
        var ask = M($"(?:what(?:'s|s| is) )?{the}{rate} (?:cap|limit)|cap {rate}|limit {rate}");
        return ask.Success ? (null, W(ask)) : null;
    }

    public static string Say(double fps) => fps.ToString("0.###", CultureInfo.InvariantCulture);
}
