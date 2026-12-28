using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;

namespace Winnow;

record Clip(string Text, DateTime At);

/// Text you've copied since the app started. Kept in memory only: nothing is written to disk, and quitting clears it.
static class Clips
{
    const int Most = 60, Longest = 200_000;
    public static readonly List<Clip> All = [];

    [DllImport("user32")] public static extern bool AddClipboardFormatListener(IntPtr h);
    [DllImport("user32")] public static extern bool RemoveClipboardFormatListener(IntPtr h);

    /// Called whenever something is copied. False means the clipboard was busy and it's worth trying again.
    public static bool Take()
    {
        try
        {
            var d = Clipboard.GetDataObject();
            if (d == null) return true;
            // Password managers mark what they copy so that history tools leave it alone.
            if (d.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing") || d.GetDataPresent("Clipboard Viewer Ignore")) return true;
            if (d.GetDataPresent("CanIncludeInClipboardHistory") && d.GetData("CanIncludeInClipboardHistory") is System.IO.MemoryStream m && m.ReadByte() == 0) return true;
            if (!d.GetDataPresent(DataFormats.UnicodeText) || d.GetData(DataFormats.UnicodeText) is not string s || s.Trim() == "" || s.Length > Longest) return true;
            All.RemoveAll(c => c.Text == s);
            All.Insert(0, new(s, DateTime.Now));
            if (All.Count > Most) All.RemoveRange(Most, All.Count - Most);
            return true;
        }
        catch (COMException) { return false; }
        catch (Exception ex) { Log.Write("clipboard", ex); return true; }
    }

    public static string Line(string s)
    {
        string t = string.Join(" ", s.Split((char[]?)null, 60, StringSplitOptions.RemoveEmptyEntries));
        return t.Length > 160 ? t[..160] + "…" : t;
    }

    public static string Ago(DateTime at)
    {
        var d = DateTime.Now - at;
        return d.TotalMinutes < 1 ? "Just now" : d.TotalHours < 1 ? $"{(int)d.TotalMinutes} min ago" : d.TotalDays < 1 ? $"{(int)d.TotalHours} hr ago" : at.ToString("MMM d");
    }
}
