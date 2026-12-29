using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Winnow;

/// Run by the build, on a real Windows, before anything is released: records a moment of the screen and reads a line of text.
/// 0 when both work. The report and the video are left in the folder.
static class Check
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static int Run(string folder)
    {
        Directory.CreateDirectory(folder);
        var report = new List<string>();
        int bad = 0;
        void Say(string what, bool ok, string more = "") { report.Add($"{(ok ? "ok  " : "BAD ")} {what} {more}"); if (!ok) bad++; }
        var all = Shot.Everything;
        report.Add($"screen {all.L},{all.T} to {all.R},{all.B}, Windows {Environment.OSVersion.Version}");
        try { var s = Shot.Of(all); File.WriteAllBytes(System.IO.Path.Combine(folder, "screen.png"), Shot.Png(s)); Say("picture", true, $"{s.PixelWidth} by {s.PixelHeight}"); }
        catch (Exception ex) { Say("picture", false, ex.Message); }
        foreach (bool sound in new[] { false, true })
        {
            string to = System.IO.Path.Combine(folder, sound ? "sound.mp4" : "quiet.mp4");
            bool made = false;
            var r = new Recorder(new() { L = all.L, T = all.T, R = Math.Min(all.R, all.L + 801), B = Math.Min(all.B, all.T + 601) }, sound, to, ok => made = ok);
            Thread.Sleep(3000);
            r.Wait();
            long size = File.Exists(r.Path) ? new FileInfo(r.Path).Length : 0;
            Say(sound ? "video with sound" : "video", made && size > 1000, $"{size} bytes, {r.Length.TotalSeconds:0.0} s, {r.Frames} pictures, {System.IO.Path.GetFileName(r.Path)}");
        }
        Say("what's new", Changes.All.Count > 0 && Changes.All[0].Version == Updates.Current && Changes.All[0].Lines.Count > 0, $"{Changes.All.Count} versions, newest {Changes.All.FirstOrDefault()?.Version}");
        foreach (bool tests in new[] { false, true })
            try { var r = System.Threading.Tasks.Task.Run(() => Updates.Newest(tests)).GetAwaiter().GetResult(); report.Add($"info newest {(tests ? "with test versions" : "for everyone")}: {r?.Version}, {r?.Size} bytes, checksum {r?.Sha256 != null}, {r?.Notes.Count} notes"); }
            catch (Exception ex) { report.Add("info newest: " + ex.Message); }
        try { var r = System.Threading.Tasks.Task.Run(Money.Fetch).GetAwaiter().GetResult(); report.Add($"info rates: {r.PerDollar.Count} of {r.Date}, 150 CNY is {Money.Show(150 / r.PerDollar["CNY"], "USD")}, missing {string.Join(" ", Money.Codes.Where(c => !r.PerDollar.ContainsKey(c)))}"); }
        catch (Exception ex) { report.Add("info rates: " + ex.Message); }
        var noon = new DateTime(2026, 12, 29, 12, 0, 0);
        var east = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
        string lost = string.Join(", ", Dates.Places.Where(p => Dates.Elsewhere("time in " + p, noon, east) == null));
        Say("time zones", lost == "" && Dates.Elsewhere("3pm pst in est", noon, east)?.answer == "6:00 PM", lost == "" ? "all places known" : "unknown: " + lost);
        // Not a reason to stop: the build's Windows may not have search turned on.
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var files = Shell.Files("winnow", 20, () => false);
        report.Add($"info file search: {files.Count} found in {clock.ElapsedMilliseconds} ms, {string.Join(", ", files.Take(4).Select(f => f.Name))}");
        report.Add($"info folders open: {string.Join(", ", Lately.Folders().Values)}");
        var link = new SystemLink();
        var v = new DrawingVisual();
        using (var d = v.RenderOpen())
        {
            d.DrawRectangle(Brushes.White, null, new Rect(0, 0, 700, 160));
            d.DrawText(new FormattedText("Harbor Street Market\nSaturday 9 to 2", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 36, Brushes.Black, 1), new Point(30, 24));
        }
        var text = new RenderTargetBitmap(700, 160, 96, 96, PixelFormats.Pbgra32);
        text.Render(v);
        var pixels = new byte[700 * 160 * 4];
        text.CopyPixels(pixels, 700 * 4, 0);
        using var done = new ManualResetEventSlim();
        List<string>? lines = null;
        link.ReadText(pixels, 700, 160, l => { lines = l; done.Set(); });
        bool came = done.Wait(20000);
        Say("reading text", came && lines != null && string.Join(" ", lines).Contains("Harbor"), lines == null ? "no reader on this Windows" : string.Join(" / ", lines));
        File.WriteAllLines(System.IO.Path.Combine(folder, "report.txt"), report);
        return bad;
    }
}
