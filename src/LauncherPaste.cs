using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;

namespace Winnow;

/// Pasting what you copied one after the other, and going to a page that's open already.
sealed partial class Launcher
{
    // ---------- paste in order ----------
    static readonly TimeSpan OneSet = TimeSpan.FromMinutes(1);
    readonly Queue<(Clip c, int at, int of)> toPaste = [];
    bool pastingInOrder;
    int orderNext;
    long orderAt;
    DateTime orderOf;

    /// What was copied last and everything copied within a minute of the one after it, oldest first.
    internal static List<Clip> Batch(IEnumerable<Clip> all)
    {
        var res = new List<Clip>();
        foreach (var c in all.OrderByDescending(c => c.At))
        {
            if (res.Count == 30 || res.Count > 0 && res[^1].At - c.At > OneSet) break;
            res.Add(c);
        }
        res.Reverse();
        return res;
    }

    void PasteInOrder()
    {
        if (!cfg.KeepClips) { CaughtTab.Show("Turn on “Keep what you copy” in Settings first", null, null); return; }
        var batch = Batch(Clips.All);
        if (batch.Count == 0) { CaughtTab.Show("Nothing was copied yet", null, null); return; }
        // From the first one again after a minute, after the last one, and when something new was copied.
        if (orderOf != batch[^1].At || Environment.TickCount64 - orderAt > OneSet.TotalMilliseconds || orderNext >= batch.Count) orderNext = 0;
        (orderOf, orderAt) = (batch[^1].At, Environment.TickCount64);
        toPaste.Enqueue((batch[orderNext], orderNext + 1, batch.Count));
        orderNext++;
        if (!pastingInOrder) PasteQueue();
    }

    /// One at a time, also when the shortcut is pressed faster than an app can keep up with.
    async void PasteQueue()
    {
        pastingInOrder = true;
        var had = Holding();
        var to = Native.GetForegroundWindow();
        try
        {
            while (toPaste.TryDequeue(out var next))
            {
                var d = next.c.IsPicture ? Clips.Full(next.c) is { } png ? PictureData(png) : null : next.c.Files ? FilesAgain(next.c) : new DataObject(DataFormats.UnicodeText, next.c.Text);
                if (d == null) { CaughtTab.Show($"{next.at} of {next.of} is gone", null, null); continue; }
                d.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(new byte[4]));
                ownClip = Environment.TickCount64 + 5000;
                // With Ctrl or Alt still down it would be another shortcut.
                for (int i = 0; KeyHeld() && i < 200; i++) await System.Threading.Tasks.Task.Delay(15);
                if (KeyHeld() || Native.GetForegroundWindow() != to || !CopyData(d)) { toPaste.Clear(); break; }
                await System.Threading.Tasks.Task.Delay(30);
                Native.Send(Native.Key(0x11, false), Native.Key(0x56, false), Native.Key(0x56, true), Native.Key(0x11, true));
                CaughtTab.Show($"{next.at} of {next.of}", null, null);
                await System.Threading.Tasks.Task.Delay(260); // before the next one takes its place
                if (toPaste.Count == 0) await System.Threading.Tasks.Task.Delay(450); // slow apps read it late
            }
        }
        catch (Exception ex) { Log.Write("paste in order", ex); toPaste.Clear(); }
        ownClip = Environment.TickCount64 + 1500;
        if (had != null) CopyData(had);
        pastingInOrder = false;
    }

    static bool KeyHeld() => new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C }.Any(k => (Native.GetAsyncKeyState(k) & 0x8000) != 0);

    /// What's on the clipboard now, to put back afterwards.
    static IDataObject? Holding()
    {
        try
        {
            if (Clipboard.ContainsText() && Clipboard.GetText() is { Length: > 0 } was) return new DataObject(DataFormats.UnicodeText, was);
            var d = new DataObject();
            if (Clipboard.ContainsFileDropList()) { d.SetFileDropList(Clipboard.GetFileDropList()); return d; }
            if (Clipboard.ContainsImage() && Clipboard.GetImage() is { } i) { d.SetImage(i); return d; }
        }
        catch (COMException) { }
        return null;
    }

    // ---------- a page that's open already ----------
    /// The same page, whichever way its address is written. Where on the page doesn't count, unless the site uses that for its pages.
    internal static bool SamePage(string a, string b)
    {
        static string? Bare(string s)
        {
            if (!Uri.TryCreate(s, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https")) return null;
            string host = u.Host.ToLowerInvariant();
            return (host.StartsWith("www.") ? host[4..] : host) + (u.IsDefaultPort ? "" : ":" + u.Port) + u.AbsolutePath.TrimEnd('/') + u.Query + (u.Fragment.StartsWith("#/") || u.Fragment.StartsWith("#!") ? u.Fragment : "");
        }
        return Bare(a) is { } x && x == Bare(b);
    }

    static Others.Tab? TabOf(List<Others.Tab> all, string url) => all.Where(t => t.Url != "" && SamePage(t.Url, url)).OrderBy(t => t.Away).FirstOrDefault();

    /// Goes to the tab it's in, or opens it. True when Winnow can close right away.
    bool OpenPage(string url)
    {
        bool Anew() { if (Shell.Open(url)) return true; Say("No app opens that link"); return false; }
        void Switch(Others.Tab t) { OpenWindows.Focus(t.Window); InBackground(() => { Others.Go(t); return true; }, _ => { }); }
        var foxes = windows.Where(w => Others.Browser(w) && Sessions.Folder(w.Path) != null).ToList();
        if (!cfg.FoxTabs || foxes.Count == 0 || !SamePage(url, url)) return Anew();
        if (TabOf(tabs, url) is { } here) { Switch(here); return true; }
        InBackground(() => { try { return TabOf(Others.Tabs(foxes, true, false), url); } catch (Exception ex) { Log.Write("its tab", ex); return null; } }, t =>
        {
            if (t != null) Switch(t); else if (!Anew()) return;
            Dismiss(false);
        });
        return false;
    }
}
