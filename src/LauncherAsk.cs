using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Winnow;

/// Questions this PC can answer by itself, and what it couldn't make sense of.
sealed partial class Launcher
{
    // ---------- what this PC knows ----------
    List<(string name, string letter, long free, long size)>? space;
    List<(string name, long bytes)>? eaters;
    long spaceAt = -100_000, eatersAt = -100_000;

    IEnumerable<Item> Answers(string text)
    {
        string q = Wishes.Loosen(text).ToLowerInvariant().TrimEnd('?', ' ');
        bool Is(string pattern) => Regex.IsMatch(q, pattern, RegexOptions.CultureInvariant);
        Item Fact(string title, string by, string glyph, string verb = "", Func<bool>? run = null) => new() { Key = "pc", Title = title, By = by, Right = "This PC", Glyph = glyph, Verb = verb, Run = run };

        if (Is(@"^(?:disk|drive|storage|free) space$|\b(?:space|storage)\b.*\b(?:left|free|have|remaining|available)\b|\b(?:left|free|much|enough|any)\b.*\b(?:space|storage)\b|\b(?:disk|drive|pc|computer|laptop) (?:is )?(?:full|almost full)\b|^(?:is|how full is) (?:my|the) (?:disk|drive|storage)"))
        {
            if (Environment.TickCount64 - spaceAt > 5000)
            {
                spaceAt = Environment.TickCount64;
                InBackground(() => DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).Select(d => (d.VolumeLabel, d.Name, d.AvailableFreeSpace, d.TotalSize)).ToList(), s => { bool same = space?.SequenceEqual(s) == true; space = s; if (!same) Refresh(Query != ""); });
            }
            if (space == null) { yield return Fact("Looking at your drives", "", Glyphs.Folder); yield break; }
            foreach (var d in space.Take(4))
            {
                var it = Fact($"{Bytes(d.free)} free of {Bytes(d.size)}", (d.name != "" ? d.name + " " : "") + d.letter.TrimEnd('\\'), Glyphs.Folder, "Open", () => Shell.Open(d.letter));
                (it.Full, it.Right) = (1 - d.free / (double)Math.Max(1, d.size), "");
                yield return it;
            }
        }
        else if (Is(@"\b(?:using|eating|hogging|taking|uses|takes)\b.*\b(?:memory|ram)\b|^(?:memory|ram)(?: usage| use)$|\bslowing\b.*\b(?:pc|computer|laptop|this|it)\b|^why is (?:my|this) (?:pc|computer|laptop) (?:so )?slow$"))
        {
            if (Environment.TickCount64 - eatersAt > 8000)
            {
                eatersAt = Environment.TickCount64;
                InBackground(Eaters, s => { eaters = s; Refresh(Query != ""); });
            }
            if (eaters == null) { yield return Fact("Looking at what's running", "", Glyphs.Pulse); yield break; }
            foreach (var (name, bytes) in eaters) yield return Fact($"{name} uses {Bytes(bytes)}", "Memory", Glyphs.Pulse, "Open Task Manager", () => Shell.Open("taskmgr.exe"));
        }
        else if (Is(@"^uptime$|\bhow long\b.*\b(?:been )?(?:on|running|up|awake)\b"))
        {
            var t = TimeSpan.FromMilliseconds(Environment.TickCount64);
            yield return Fact("On for " + (t.TotalDays >= 1 ? $"{(int)t.TotalDays} {((int)t.TotalDays == 1 ? "day" : "days")}{(t.Hours > 0 ? $" and {t.Hours} {(t.Hours == 1 ? "hour" : "hours")}" : "")}" : Timers.Words(TimeSpan.FromMinutes(Math.Max(1, Math.Floor(t.TotalMinutes))))), "Since it was last restarted", Glyphs.Clock);
        }
        else if (Is(@"\bbattery\b.*\b(?:left|level|does|do|have|has|percent|is|low|full|dead|dying|empty)\b|\bis\b.*\bbattery\b|\b(?:much|check|which)\b.*\b(?:battery|charge)\b|\b(?:needs?|low on) charg\w*\b|^(?:is|are) .+ charged$|\bhow charged\b"))
        {
            if (devices == null) LoadDevices(TimeSpan.Zero);
            // One that's named goes alone: "how much battery does my mouse have".
            var with = (devices ?? []).Where(d => d.Battery != null).ToList();
            var named = with.Where(d => (d.Name + " " + d.Kind).ToLowerInvariant().Split(' ').Any(w => w.Length > 3 && q.Contains(w))).ToList();
            if (named.Count == 0 && with.Count > 0 && Regex.Match(q, @"\b(mouse|keyboard|headset|headphones|earbuds|controller|phone)\b") is { Success: true } kind) yield return Fact($"No {kind.Value} says how full it is", "These do", Glyphs.Battery);
            foreach (var d in (named.Count > 0 ? named : with.OrderBy(d => d.Battery).ToList()).Take(4)) { var it = DeviceItem(d); it.Key = "pc:" + it.Key; yield return it; }
            if (with.Count == 0) yield return Page(Devices, Glyphs.Battery, devices == null ? "Looking" : "None that say how full they are");
        }
        else if (media is { } m && Is(@"^(?:what|which)(?:'s| is)? (?:this |the )?(?:song|track|playing)\b|^what am i listening to$|^(?:song|track) name$|^who(?:'s| is)? (?:sings?|singing|this by|playing|made this|this song by)\b"))
            yield return new() { Key = "pc", Title = m.Title, By = m.Artist, Right = "Playing", Glyph = Glyphs.Note, Verb = "Copy", Run = () => Copy(m.Artist == "" ? m.Title : $"{m.Title} by {m.Artist}") };
    }

    static string Bytes(long b) => b >= 1L << 40 ? $"{b / (double)(1L << 40):0.#} TB" : b >= 1L << 30 ? $"{b / (double)(1L << 30):0.#} GB" : $"{Math.Max(1, b >> 20)} MB";

    /// The three programs with the most memory. A browser is many processes, and counts as one.
    static List<(string, long)> Eaters()
    {
        var all = new List<(string name, long bytes, int id)>();
        foreach (var p in Process.GetProcesses())
            using (p) try { if (p.ProcessName is not ("Memory Compression" or "Registry" or "System" or "Idle")) all.Add((p.ProcessName, p.PrivateMemorySize64, p.Id)); } catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        return all.GroupBy(p => p.name).Select(g => (g.Key, sum: g.Sum(p => p.bytes), g.First().id)).OrderByDescending(g => g.sum).Take(3).Select(g =>
        {
            string name = "";
            try { if (Native.ProcessPath((uint)g.id) is { Length: > 0 } path) name = FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim() ?? ""; } catch (Exception ex) when (ex is FileNotFoundException or UnauthorizedAccessException) { }
            return (name != "" ? name : g.Key, g.sum);
        }).ToList();
    }

    static readonly List<(string name, string path)> folders = [];
    static List<(string name, string path)> OwnFolders()
    {
        if (folders.Count > 0) return folders;
        void Add(string name, string path) { if (path != "" && Directory.Exists(path)) folders.Add((name, path)); }
        Add("Downloads", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"));
        foreach (var (name, f) in new[] { ("Documents", Environment.SpecialFolder.MyDocuments), ("Pictures", Environment.SpecialFolder.MyPictures), ("Desktop", Environment.SpecialFolder.DesktopDirectory), ("Videos", Environment.SpecialFolder.MyVideos), ("Music", Environment.SpecialFolder.MyMusic) }) Add(name, Environment.GetFolderPath(f));
        return folders;
    }

    // ---------- what it didn't understand ----------
    const string MissedPage = "Not understood";
    string missed = ""; // what's typed right now, while nothing is found for it

    void KeepMissed()
    {
        string s = missed;
        filesAsked = "";
        missed = "";
        if (cfg.KeepMisses && s != "" && s == box.Text.Trim() && s != taken) InBackground(() => { Misses.Add(s); return true; }, _ => { });
    }

    IEnumerable<Item> MissedRows()
    {
        var all = Misses.All();
        if (all.Count > 0)
            yield return new() { Key = "miss:copy", Title = "Copy the list", Glyph = Glyphs.Copy, Right = all.Count == 1 ? "1 thing" : all.Count + " things", Verb = "Copy", Run = () => { if (Copy(string.Join("\r\n", all.Select(m => m.text)))) Say("Copied. Have a look before you share it"); return false; } };
        foreach (var (text, times) in all.Take(60))
            yield return new()
            {
                Key = "miss:" + text, Title = text, Glyph = Glyphs.Search, Right = times > 1 ? times + " times" : "", Gap = text == all[0].text, Verb = "Try it again",
                Run = () => { Go(Home); box.Text = text; box.CaretIndex = text.Length; return false; },
                More = [("Teach what it means", () => Teach(text)), ("Remove", () => { Misses.Remove(text); moved = true; Render(false); })]
            };
        if (all.Count > 0) yield return new() { Key = "miss:clear", Title = "Clear the list", Glyph = Glyphs.Cross, Gap = true, Verb = "Clear", Confirm = "Press Enter again to clear it", Run = () => { Misses.Clear(); Render(true); return false; } };
    }
}
