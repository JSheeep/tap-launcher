using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Winnow;

/// What this PC is doing, on a page of its own and as an answer to "gpu temp".
sealed partial class Launcher
{
    const string SystemPage = "System";
    Stat? stat;
    long statAt;
    bool reading;

    /// Only while something on show needs it.
    void LookAtStats()
    {
        if (!open || reading || view != SystemPage && !rows.Any(r => r.Item.Key.StartsWith("stat:"))) return;
        reading = true;
        InBackground(() =>
        {
            // How busy something is takes two looks.
            if (stat?.Cpu == null || Environment.TickCount64 - statAt > 5000) { Stats.Read(); System.Threading.Thread.Sleep(300); }
            return Stats.Read();
        }, s =>
        {
            reading = false;
            bool more = stat == null || (stat.CpuHeat == null) != (s.CpuHeat == null) || (stat.GpuHeat == null) != (s.GpuHeat == null) || stat.Fans.Count != s.Fans.Count || stat.Gpu == null != (s.Gpu == null);
            (stat, statAt) = (s, Environment.TickCount64);
            if (more) Refresh(open); else ReadLevels();
        });
    }

    static string Percent(int? v) => v is { } p ? p + "%" : "";
    static string Heat(int? v) => v is not { } c ? "" : $"{c} °C";
    static string Both(params string[] of) => string.Join("   ", of.Where(s => s != ""));

    Item StatItem(string key, string name, string by, string glyph, Func<Stat, string> says, string verb = "Copy", Func<bool>? run = null)
    {
        string Now() => stat == null ? "Looking" : says(stat);
        return new() { Key = "stat:" + key, Title = name, By = by, Glyph = glyph, Right = Now(), ReadRight = Now, Verb = verb, Run = run ?? (() => { if (Copy($"{name}: {Now()}")) Say("Copied"); return false; }) };
    }

    Item CpuRow() => StatItem("cpu", "Processor", Stats.Processor, Glyphs.Chip, s => Both(Percent(s.Cpu), Heat(s.CpuHeat)));
    Item GpuRow() => StatItem("gpu", "Graphics", Stats.Graphics, Glyphs.Screen, s => Both(Percent(s.Gpu), Heat(s.GpuHeat)) is { Length: > 0 } t ? t : "Not known");
    Item RamRow() => StatItem("ram", "Memory", "", Glyphs.Rows, s => $"{Bytes(s.MemoryUsed)} of {Bytes(s.Memory)}   {s.MemoryUsed * 100 / Math.Max(1, s.Memory)}%");
    Item VideoRow() => StatItem("vram", "Graphics memory", "", Glyphs.Rows, s => s.VideoUsed is { } v ? Bytes(v) + " used" : "Not known");
    Item FanRow(string name) => StatItem("fan:" + name, name + " fan", "", Glyphs.Fan, s => s.Fans.FirstOrDefault(f => f.name == name) is { rpm: > 0 } f ? $"{f.rpm:#,0} rpm" : "Standing still");
    Item NeedsAfterburner(string what) => new() { Key = "stat:why", Title = what, By = "", Right = "Needs MSI Afterburner", Glyph = Glyphs.Info, Opens = true, Verb = "Get it", Run = () => Shell.Open("https://www.msi.com/Landing/afterburner") };

    /// In search: the two numbers most people want, without opening it.
    Item SystemRow() { var p = Page(SystemPage, Glyphs.Chip, ""); p.Right = "Use, temperatures and fans"; return p; }

    IEnumerable<Item> StatRows()
    {
        LookAtStats();
        yield return CpuRow();
        yield return GpuRow();
        foreach (var f in stat?.Fans ?? []) yield return FanRow(f.name);
        yield return RamRow();
        if (stat?.VideoUsed != null) yield return VideoRow();
        if (stat is { CpuHeat: null }) yield return NeedsAfterburner("Processor temperature");
        bool first = true;
        foreach (var d in System.IO.DriveInfo.GetDrives().Where(d => d.DriveType == System.IO.DriveType.Fixed && d.IsReady).Take(6))
        {
            string at = d.Name;
            yield return new() { Key = "stat:drive" + at, Title = (d.VolumeLabel != "" ? d.VolumeLabel : "Drive") + " " + at.TrimEnd('\\'), By = $"{Bytes(d.AvailableFreeSpace)} free of {Bytes(d.TotalSize)}", Full = 1 - d.AvailableFreeSpace / (double)Math.Max(1, d.TotalSize), Glyph = Glyphs.Drive, Gap = first, Run = () => Shell.Open(at) };
            first = false;
        }
        yield return new() { Key = "stat:tasks", Title = "Task Manager", Glyph = Glyphs.Pulse, Right = "Windows app", Gap = true, Run = () => Shell.Open("taskmgr.exe") };
    }

    /// "gpu temp", "how hot is my cpu", "fan speed", "cpu usage".
    IEnumerable<Item> StatAnswers(string q)
    {
        q = Regex.Replace(q, @"^(?:what(?:'s| is)|how (?:hot|warm|busy|fast) (?:is|are)|show|check)?\s*(?:my|the)?\s*|[?.]$", "").Trim();
        const string cpu = "cpu|processor", gpu = "gpu|graphics(?: card)?|video card", heat = "temps?|temperatures?|heat", use = "usage|use|load", fan = "fans?(?: speeds?)?";
        bool Is(string p) => Regex.IsMatch(q, $"^(?:{p})$");
        bool hot = Is(heat) || Is($"(?:pc|computer|system) (?:{heat})"), both = Is("system stats|system usage|pc stats|performance");
        if (Is($"(?:{cpu})(?: (?:{heat}|{use}))?") || hot || both) { yield return CpuRow(); if ((hot || Regex.IsMatch(q, heat)) && stat is { CpuHeat: null }) yield return NeedsAfterburner("Processor temperature"); }
        if (Is($"(?:{gpu})(?: (?:{heat}|{use}))?") || hot || both) yield return GpuRow();
        if (Is($"(?:(?:{gpu}) )?(?:{fan})")) { if (stat == null) yield return StatItem("fan:", "Fans", "", Glyphs.Fan, _ => ""); else if (stat.Fans.Count == 0) yield return NeedsAfterburner("Fan speed"); foreach (var f in stat?.Fans ?? []) yield return FanRow(f.name); }
        if (Is($"vram|(?:{gpu}) memory|vram (?:{use})")) yield return VideoRow();
        if (both || Is($"(?:ram|memory) (?:left|free)")) yield return RamRow();
        if (q is "cpu" or "gpu" or "processor" or "graphics card" || hot || both || Regex.IsMatch(q, $"^(?:{cpu}|{gpu}|{fan}|vram)")) LookSoon();
    }

    void LookSoon() { if (stat == null || Environment.TickCount64 - statAt > 1500) Motion.Soon(LookAtStats, 30); }
}
