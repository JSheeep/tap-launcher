using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

namespace Winnow;

/// A notification, as Windows keeps it in its own list.
record Toast(uint Id, string AppId, string App, string Title, string Text, DateTime At);

/// Reads the notifications other apps send, once you've turned that on. They're only kept in memory, and never leave this PC.
sealed unsafe partial class SystemLink
{
    static Guid ListenerStatics = new("ff6123cf-4386-4aa3-b73d-b804e5b63b23"), ToastWords = new("46d4a3be-609a-4326-a40b-bfde872034a3");
    IntPtr listener;

    IntPtr Listener()
    {
        if (listener != IntPtr.Zero) return listener;
        var f = Factory("Windows.UI.Notifications.Management.UserNotificationListener", ref ListenerStatics);
        if (f == IntPtr.Zero) return IntPtr.Zero;
        listener = Get(f, 6);
        Marshal.Release(f);
        return listener;
    }

    /// Whether Windows lets apps read notifications. Asks, if Windows wants to be asked. Answers on another thread.
    public void MayReadToasts(Action<bool> done) => work.Add(() =>
    {
        bool may = false;
        try
        {
            var l = Listener();
            if (l == IntPtr.Zero) return;
            may = GetInt(l, 7) == 1;
            if (may) return;
            var op = Get(l, 6);
            if (op == IntPtr.Zero) return;
            may = Wait(op, 30000) && GetInt(op, 8) == 1;
            Marshal.Release(op);
        }
        finally { done(may); }
    });

    /// All that Windows has now. Null when it doesn't say.
    public void ReadToasts(Action<List<Toast>?> done) => work.Add(() => { List<Toast>? all = null; try { all = Toasts(); } finally { done(all); } });

    /// Takes one out of Windows' list too, the same as opening it there.
    public void ForgetToast(uint id) => work.Add(() => { var l = Listener(); if (l != IntPtr.Zero) ((delegate* unmanaged[Stdcall]<IntPtr, uint, int>)Slot(l, 13))(l, id); });

    List<Toast>? Toasts()
    {
        var l = Listener();
        if (l == IntPtr.Zero || GetInt(l, 7) != 1) return null;
        IntPtr op = IntPtr.Zero;
        if (((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)Slot(l, 10))(l, 1, &op) < 0 || op == IntPtr.Zero) return null;
        var list = Wait(op, 3000) ? Get(op, 8) : IntPtr.Zero;
        Marshal.Release(op);
        if (list == IntPtr.Zero) return null;
        var res = new List<Toast>();
        try
        {
            for (int i = 0, n = GetInt(list, 7); i < n; i++)
            {
                var one = At(list, i);
                if (one == IntPtr.Zero) continue;
                try { if (ReadToast(one) is { } t) res.Add(t); } finally { Marshal.Release(one); }
            }
        }
        finally { Marshal.Release(list); }
        return res;
    }

    static IntPtr At(IntPtr list, int i)
    {
        IntPtr r = IntPtr.Zero;
        return ((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)Slot(list, 6))(list, (uint)i, &r) >= 0 ? r : IntPtr.Zero;
    }

    static Toast? ReadToast(IntPtr one)
    {
        string id = "", name = "";
        var app = Get(one, 7);
        if (app != IntPtr.Zero)
        {
            id = GetString(app, 7);
            var shown = Get(app, 8);
            if (shown != IntPtr.Zero) { name = GetString(shown, 6); Marshal.Release(shown); }
            Marshal.Release(app);
        }
        var lines = new List<string>();
        var note = Get(one, 6);
        if (note != IntPtr.Zero)
        {
            var visual = Get(note, 8);
            if (visual != IntPtr.Zero)
            {
                var layouts = Get(visual, 8); // usually only one
                var words = IntPtr.Zero;
                if (layouts != IntPtr.Zero)
                {
                    var first = GetInt(layouts, 7) > 0 ? At(layouts, 0) : IntPtr.Zero;
                    if (first != IntPtr.Zero) { words = Get(first, 11); Marshal.Release(first); }
                    Marshal.Release(layouts);
                }
                if (words != IntPtr.Zero)
                {
                    for (int i = 0, n = Math.Min(6, GetInt(words, 7)); i < n; i++)
                    {
                        var w = At(words, i);
                        if (w == IntPtr.Zero) continue;
                        if (Marshal.QueryInterface(w, in ToastWords, out var text) >= 0) { lines.Add(Clips.Line(GetString(text, 6))); Marshal.Release(text); }
                        Marshal.Release(w);
                    }
                    Marshal.Release(words);
                }
                Marshal.Release(visual);
            }
            Marshal.Release(note);
        }
        lines.RemoveAll(s => s == "");
        if (name == "" && lines.Count == 0) return null;
        long at = GetLong(one, 9);
        return new((uint)GetInt(one, 8), id, name, lines.FirstOrDefault() ?? "", string.Join(" ", lines.Skip(1)), at > 0 ? DateTime.FromFileTimeUtc(at) : DateTime.UtcNow);
    }
}

/// Says when Windows has a new notification. It writes to this key for each one, so nothing has to be checked in between.
sealed class ToastWatch : IDisposable
{
    [DllImport("advapi32")] static extern int RegNotifyChangeKeyValue(Microsoft.Win32.SafeHandles.SafeRegistryHandle key, bool below, int what, Microsoft.Win32.SafeHandles.SafeWaitHandle tell, bool later);
    readonly ManualResetEvent stop = new(false);

    public ToastWatch(Action changed)
    {
        new Thread(() =>
        {
            try
            {
                using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Notifications");
                using var news = new AutoResetEvent(false);
                while (RegNotifyChangeKeyValue(key.Handle, true, 5, news.SafeWaitHandle, true) == 0 && WaitHandle.WaitAny([stop, news]) == 1)
                {
                    if (stop.WaitOne(200)) return; // one notification can write a few times, and Windows adds it to its list around then
                    changed();
                }
            }
            catch (Exception ex) { Log.Write("notifications", ex); }
        })
        { IsBackground = true, Name = "notifications" }.Start();
    }

    public void Dispose() => stop.Set();
}

/// Keeps Windows from showing its own popup for what Winnow already shows. It's the "Show notification banners" box Windows has for each app.
/// Only boxes Winnow unticked are ticked again.
static class Popups
{
    const string Where = @"Software\Microsoft\Windows\CurrentVersion\Notifications\Settings";

    /// True when something changed, so it has to be saved.
    public static bool Hide(List<string> hidden, IEnumerable<string> apps)
    {
        int before = hidden.Count;
        foreach (var app in apps.Where(a => a != "" && !hidden.Contains(a)).Distinct().ToList())
            try
            {
                using var key = Registry.CurrentUser.CreateSubKey(Where + "\\" + app);
                if (key.GetValue("ShowBanner") is int and 0) continue; // you did that yourself
                key.SetValue("ShowBanner", 0, RegistryValueKind.DWord);
                hidden.Add(app);
            }
            catch (Exception ex) { Log.Write("popups", ex); }
        return hidden.Count != before;
    }

    public static void Return(List<string> hidden)
    {
        foreach (var app in hidden)
            try { using var key = Registry.CurrentUser.OpenSubKey(Where + "\\" + app, true); if (key?.GetValue("ShowBanner") is int and 0) key.DeleteValue("ShowBanner"); }
            catch (Exception ex) { Log.Write("popups", ex); }
    }

    /// The apps that have sent something before.
    public static List<string> Known()
    {
        var res = new List<string>();
        void In(RegistryKey key, string path)
        {
            // An app's name can have backslashes in it, which makes it a few levels deep here.
            if (path != "" && key.ValueCount > 0) res.Add(path);
            foreach (var n in key.GetSubKeyNames()) try { using var k = key.OpenSubKey(n); if (k != null) In(k, path == "" ? n : path + "\\" + n); } catch { }
        }
        try { using var all = Registry.CurrentUser.OpenSubKey(Where); if (all != null) In(all, ""); } catch (Exception ex) { Log.Write("popups", ex); }
        return res;
    }
}
