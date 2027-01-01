using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Winnow;

/// Your screenshots and recordings, and the words in them. Those are read on this PC, and kept encrypted for your Windows account, so each picture is only read once.
static class Shots
{
    public sealed record Pic(string Path, DateTime At, long Size, bool Video, bool Away); // Away: it's only in the cloud, and would be downloaded by reading it
    public sealed class Read { public long Size { get; set; } public long At { get; set; } public List<string> Lines { get; set; } = []; }

    static readonly HashSet<string> pictures = new(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".bmp", ".webp", ".gif" }, videos = new(StringComparer.OrdinalIgnoreCase) { ".mp4", ".mkv", ".mov", ".webm" };
    static string FilePath => System.IO.Path.Combine(Config.Folder, "screenshots.dat");
    static readonly object gate = new();
    static Dictionary<string, Read>? read;
    static readonly HashSet<string> couldnt = new(StringComparer.OrdinalIgnoreCase); // until Winnow starts again

    /// Newest first. Only what's right in those folders.
    public static List<Pic> In(params string[] folders)
    {
        var res = new List<Pic>();
        var how = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System };
        foreach (string dir in folders.Where(f => f != "").Select(System.IO.Path.TrimEndingDirectorySeparator).Distinct(StringComparer.OrdinalIgnoreCase))
            try
            {
                if (!Directory.Exists(dir)) continue;
                foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*", how))
                    if (pictures.Contains(f.Extension) || videos.Contains(f.Extension))
                        res.Add(new(f.FullName, f.CreationTime < f.LastWriteTime ? f.CreationTime : f.LastWriteTime, f.Length, videos.Contains(f.Extension), ((int)f.Attributes & 0x441000) != 0));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Write("screenshots", ex); }
        return [.. res.OrderByDescending(p => p.At)];
    }

    static Dictionary<string, Read> Known()
    {
        if (read != null) return read;
        read = new(StringComparer.OrdinalIgnoreCase);
        try { if (File.Exists(FilePath)) foreach (var (k, v) in JsonSerializer.Deserialize<Dictionary<string, Read>>(ProtectedData.Unprotect(File.ReadAllBytes(FilePath), null, DataProtectionScope.CurrentUser)) ?? []) read[k] = v; }
        catch (Exception ex) { Log.Write("words in screenshots", ex); }
        return read;
    }

    /// The lines of text in it, or null when it hasn't been read.
    public static List<string>? Words(Pic p) { lock (gate) return Known().TryGetValue(p.Path, out var r) && r.Size == p.Size && r.At == p.At.Ticks ? r.Lines : null; }
    public static bool Unread(Pic p) { if (p.Video || p.Away) return false; lock (gate) return !couldnt.Contains(p.Path) && Words(p) == null; }
    public static void Keep(Pic p, List<string>? lines) { lock (gate) if (lines == null) couldnt.Add(p.Path); else Known()[p.Path] = new() { Size = p.Size, At = p.At.Ticks, Lines = lines }; }

    /// Without the ones that aren't there anymore.
    public static void Save()
    {
        lock (gate)
            try
            {
                var all = Known();
                foreach (var gone in all.Keys.Where(k => !File.Exists(k)).ToList()) all.Remove(gone);
                Directory.CreateDirectory(Config.Folder);
                File.WriteAllBytes(FilePath + ".tmp", ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(all), null, DataProtectionScope.CurrentUser));
                File.Move(FilePath + ".tmp", FilePath, true);
            }
            catch (Exception ex) { Log.Write("words in screenshots", ex); }
    }

    /// Nothing of what was read stays.
    public static void Forget()
    {
        lock (gate)
        {
            read = new(StringComparer.OrdinalIgnoreCase);
            couldnt.Clear();
            try { File.Delete(FilePath); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Write("words in screenshots", ex); }
        }
    }

    /// The line these words are on, "" when it's the file's name that fits, or null when it's neither. Every word has to be in there somewhere.
    public static string? Fits(string q, string path, List<string>? lines)
    {
        var words = q.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        string name = System.IO.Path.GetFileNameWithoutExtension(path);
        if (words.Length == 0 || words.All(w => name.Contains(w, StringComparison.OrdinalIgnoreCase))) return "";
        if (lines == null) return null;
        bool Has(string line, string w) => line.Contains(w, StringComparison.OrdinalIgnoreCase);
        return words.All(w => Has(name, w) || lines.Any(l => Has(l, w))) ? lines.OrderByDescending(l => words.Count(w => Has(l, w))).First() : null;
    }

    public static BitmapSource Open(string path, int wide = 0)
    {
        using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        int full = wide == 0 ? 0 : BitmapFrame.Create(s, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).PixelWidth;
        s.Position = 0;
        var b = new BitmapImage();
        b.BeginInit();
        b.CacheOption = BitmapCacheOption.OnLoad;
        b.StreamSource = s;
        if (wide > 0 && full > wide) b.DecodePixelWidth = wide;
        b.EndInit();
        b.Freeze();
        return b;
    }

    /// A picture the way the reader wants it. Small letters read better enlarged, and a bit of room around it helps with the ones at the edge.
    public static (byte[] bits, int w, int h) Bits(BitmapSource picture)
    {
        double by = Math.Clamp(1800.0 / Math.Max(picture.PixelWidth, picture.PixelHeight), 1, 2.5);
        BitmapSource big = by > 1.1 ? new TransformedBitmap(picture, new ScaleTransform(by, by)) : picture.PixelWidth > 9000 || picture.PixelHeight > 9000 ? new TransformedBitmap(picture, new ScaleTransform(0.5, 0.5)) : picture;
        big = new FormatConvertedBitmap(big, PixelFormats.Bgra32, null, 0);
        int w = big.PixelWidth, h = big.PixelHeight;
        const int pad = 24;
        int fw = w + pad * 2, fh = h + pad * 2;
        var inner = new byte[w * 4 * h];
        big.CopyPixels(inner, w * 4, 0);
        var all = new byte[fw * 4 * fh];
        for (int y = 0; y < fh; y++) for (int x = 0; x < fw; x++) Buffer.BlockCopy(inner, (Math.Clamp(y - pad, 0, h - 1) * w + Math.Clamp(x - pad, 0, w - 1)) * 4, all, (y * fw + x) * 4, 4);
        return (all, fw, fh);
    }
}
