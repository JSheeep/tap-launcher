using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace Winnow;

/// The Recycle Bin, and what apps left behind in the folder for temporary files.
static class Cleaning
{
    [StructLayout(LayoutKind.Sequential)] struct Bin { public int size; public long bytes, items; }
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHQueryRecycleBinW(string? root, ref Bin b);
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHEmptyRecycleBinW(IntPtr h, string? root, uint flags);

    public static (long bytes, long items) InBin()
    {
        var b = new Bin { size = Marshal.SizeOf<Bin>() };
        return SHQueryRecycleBinW(null, ref b) == 0 ? (b.bytes, b.items) : (0, 0);
    }

    /// Without Windows' own question and progress: that was asked before this.
    public static bool EmptyBin() => SHEmptyRecycleBinW(0, null, 0x1 | 0x2 | 0x4) == 0;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct FileOp { public IntPtr h; public uint what; public string from; public string? to; public ushort how; public int stopped; public IntPtr names; public string? title; }
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHFileOperationW(ref FileOp op);

    /// One file or folder, and only if it can come back: Windows asks when it's too large for the bin, or on a drive without one.
    public static bool ToBin(string path)
    {
        var op = new FileOp { what = 3, from = path + "\0", how = 0x40 | 0x10 | 0x4 | 0x4000 };
        int r = SHFileOperationW(ref op);
        if (r != 0) Log.Write($"to the recycle bin: {r:x}");
        return r == 0 && op.stopped == 0 && !File.Exists(path) && !Directory.Exists(path);
    }

    /// Only ever this one folder, whatever TEMP is set to.
    static string Temp => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp");
    static readonly EnumerationOptions all = new() { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint }; // a link could lead to somewhere that matters

    /// Untouched for a week, so no installer or app is still busy with it.
    internal static IEnumerable<FileInfo> Old(string dir, DateTime now) =>
        !Directory.Exists(dir) ? [] : new DirectoryInfo(dir).EnumerateFiles("*", all).Where(f => { try { return f.LastWriteTime < now.AddDays(-7) && f.CreationTime < now.AddDays(-7); } catch (IOException) { return false; } });

    public static (long bytes, int items) InTemp()
    {
        long bytes = 0;
        int n = 0;
        try { foreach (var f in Old(Temp, DateTime.Now)) { bytes += f.Length; n++; } } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return (bytes, n);
    }

    public static long EmptyTemp() => Empty(Temp, DateTime.Now);

    internal static long Empty(string dir, DateTime now)
    {
        long freed = 0;
        foreach (var f in Old(dir, now).ToList())
            try { long size = f.Length; if (f.IsReadOnly) continue; f.Delete(); freed += size; } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // in use
        try
        {
            // Folders that are empty now, the deepest first. Not new ones: an app may just have made those.
            foreach (var d in new DirectoryInfo(dir).EnumerateDirectories("*", all).OrderByDescending(d => d.FullName.Length).ToList())
                try { if (d.CreationTime < now.AddDays(-7) && !d.EnumerateFileSystemInfos().Any()) d.Delete(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return freed;
    }

    public static string Size(long b) => b >= 1L << 30 ? $"{b / (double)(1L << 30):0.0} GB" : b >= 1 << 20 ? $"{b / (double)(1 << 20):0} MB" : b > 0 ? $"{Math.Max(1, b >> 10)} KB" : "Empty";
}
