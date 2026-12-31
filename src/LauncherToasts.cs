using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Threading;

namespace Winnow;

/// Notifications from other apps: a line at the bottom of the screen, and the ones you missed in the full list.
sealed partial class Launcher
{
    sealed record Missed(Toast Of, AppEntry? App) { public string Name => App?.Name ?? (Of.App != "" ? Of.App : "Windows"); }

    readonly List<Missed> unread = [];    // the newest first. Gone once you've opened the app, or once the app or Windows takes them away
    readonly List<Missed> due = [];       // still to be shown
    readonly DispatcherTimer soon = new() { Interval = TimeSpan.FromSeconds(2) };
    HashSet<uint> had = [];               // the ones Windows had last time
    ToastWatch? toastWatch;
    bool askingToasts;
    int waits;

    void HearToasts()
    {
        soon.Tick += (_, _) => Deliver();
        OpenWindows.Fronted += h =>
        {
            if (unread.Count == 0) return;
            InBackground(OpenWindows.All, all => { if (all.FirstOrDefault(w => w.Handle == h) is { } w && unread.RemoveAll(m => From(w, m)) > 0) { WantsTab.Tidy(); Refresh(open && view == Home); } });
        };
        FollowToasts(false);
    }

    /// Starts or stops, whichever the setting says. Told: say so when Windows doesn't allow it.
    void FollowToasts(bool told)
    {
        if (cfg.News == 0)
        {
            toastWatch?.Dispose();
            toastWatch = null;
            unread.Clear();
            due.Clear();
            WantsTab.Tidy();
            if (cfg.HidPopups.Count > 0) { Popups.Return(cfg.HidPopups); cfg.HidPopups.Clear(); cfg.Save(); }
            return;
        }
        if (toastWatch != null || askingToasts) { HidePopups(); return; }
        askingToasts = true;
        link.MayReadToasts(may => Dispatcher.BeginInvoke(() =>
        {
            askingToasts = false;
            if (cfg.News == 0 || toastWatch != null) return;
            if (!may)
            {
                if (told) Notice.Ask("Windows is keeping notifications private", _ => "Allow it under Notification access", 20, () => { }, ("Not now", null), ("Open settings", () => Shell.Open("ms-settings:privacy-notifications")));
                return;
            }
            link.ReadToasts(all => Dispatcher.BeginInvoke(() => { if (all != null) had.UnionWith(all.Select(t => t.Id)); })); // what's there already isn't news
            toastWatch = new(() => link.ReadToasts(all => Dispatcher.BeginInvoke(() => { if (all != null) Came(all); })));
            HidePopups();
        }));
    }

    void HidePopups()
    {
        if (cfg.News == 0 || !cfg.OwnPopups || toastWatch == null) return;
        InBackground(Popups.Known, known => { if (cfg.News > 0 && cfg.OwnPopups && Popups.Hide(cfg.HidPopups, known.Append(SystemLink.Sender).Where(Hideable))) cfg.Save(); });
    }

    /// Alarms and phone calls have buttons you need, so Windows goes on showing those.
    static bool Hideable(string app) => !app.StartsWith("Microsoft.WindowsAlarms", StringComparison.OrdinalIgnoreCase) && !app.StartsWith("Microsoft.YourPhone", StringComparison.OrdinalIgnoreCase);

    /// Puts Windows' popups back while Winnow isn't running, and remembers to hide them again.
    public void LendPopups() { if (cfg.HidPopups.Count > 0) { Popups.Return(cfg.HidPopups); cfg.HidPopups.Clear(); cfg.Save(); } }

    static bool From(OpenWindow w, Missed m) => m.App is { } a ? OpenWindows.Belongs(w, a) : w.App != "" && w.App.Equals(m.Of.App, StringComparison.OrdinalIgnoreCase);

    void Came(List<Toast> all)
    {
        if (cfg.News == 0) return;
        var fresh = all.Where(t => !had.Contains(t.Id) && DateTime.UtcNow - t.At < TimeSpan.FromMinutes(1) && !t.AppId.StartsWith("Windows.SystemToast.Suggested")).OrderBy(t => t.At).ToList();
        had = all.Select(t => t.Id).ToHashSet();
        bool fewer = unread.RemoveAll(m => !had.Contains(m.Of.Id)) > 0;
        if (fewer) WantsTab.Tidy();
        if (fresh.Count == 0) { if (fewer) Refresh(open && view == Home); return; }
        if (cfg.OwnPopups && Popups.Hide(cfg.HidPopups, fresh.Select(t => t.AppId).Where(Hideable))) cfg.Save();
        var front = Native.GetForegroundWindow();
        InBackground(OpenWindows.All, now =>
        {
            foreach (var t in fresh)
            {
                var m = new Missed(t, apps.FirstOrDefault(a => a.Id.Equals(t.AppId, StringComparison.OrdinalIgnoreCase)) ?? apps.FirstOrDefault(a => a.Name.Equals(t.App, StringComparison.OrdinalIgnoreCase)));
                if (now.FirstOrDefault(w => w.Handle == front) is { } here && !open && From(here, m)) continue; // you're looking at it
                unread.Insert(0, m);
                due.Add(m);
            }
            if (unread.Count > 50) unread.RemoveRange(50, unread.Count - 50);
            Refresh(open && view == Home);
            waits = 0;
            Deliver();
        });
    }

    /// Shows them, or waits: until Winnow is closed, and until a game or a video is no longer on the whole screen.
    void Deliver()
    {
        soon.Stop();
        due.RemoveAll(m => !unread.Contains(m));
        if (open && !BarOnly && view == Home && Query == "") due.Clear(); // they're in the list you're looking at
        if (due.Count == 0) return;
        if (open) { soon.Start(); return; }
        if (Wants.FullScreen()) { waits = 5; soon.Start(); return; }
        if (Wants.Quiet()) { if (waits-- > 0) soon.Start(); else due.Clear(); return; }
        foreach (var m in due.TakeLast(WantsTab.Lines))
        {
            var (title, text) = Words(m);
            WantsTab.Show(m.Name, () => ToastIcon(m, 20), () => OpenToast(m), () => !unread.Contains(m), title, text);
        }
        due.Clear();
    }

    /// Who it's from and what it says, or only which app when you want that kept off the screen.
    (string title, string text) Words(Missed m) => cfg.News == 2 ? (m.Name, "New notification") : m.Of.Title == "" ? (m.Name, m.Of.Text) : (m.Of.Title, m.Of.Text);

    FrameworkElement ToastIcon(Missed m, double wide) => m.App is { Path.Length: > 0 } a ? FileIcon(AppItem(a), wide) : Draw(Glyphs.Bell, wide - 2, "Mut");

    /// Goes to the app. Windows doesn't let anyone else press the notification itself, so it can't go to the exact message.
    void OpenToast(Missed m)
    {
        ClearToasts(x => x.Name == m.Name);
        InBackground(OpenWindows.All, all =>
        {
            if (all.Where(w => From(w, m)).OrderByDescending(w => OpenWindows.LastInFront(w.Handle)).FirstOrDefault() is { } w) OpenWindows.Focus(w.Handle);
            else if (m.App is { } a) Shell.Open(a.Path);
            else if (m.Of.AppId != "") Shell.Open("shell:AppsFolder\\" + m.Of.AppId);
        });
    }

    const string TestName = "Send a test notification";

    /// Closes Winnow and sends one, so you see it the way it'll look.
    Item TestToast() => new()
    {
        Key = TestName, Title = TestName, Glyph = Glyphs.Bell, By = "", Verb = cfg.News > 0 ? "Send" : "Turn on and send", Run = () =>
        {
            if (cfg.News == 0) { cfg.News = 1; cfg.Save(); FollowToasts(true); }
            if (Wants.Quiet()) { Say("Do not disturb is on, so it would stay quiet"); return false; }
            Motion.Soon(() => link.SendToast("This is a test", "Messages from your apps look like this", ok => { if (!ok) Dispatcher.BeginInvoke(() => Notice.Ask("Couldn't send it", _ => "Windows didn't take the test notification", 10, () => { }, ("OK", null))); }), 900);
            return true;
        }
    };

    void ClearToasts(Func<Missed, bool> which)
    {
        foreach (var x in unread.Where(which)) link.ForgetToast(x.Of.Id);
        unread.RemoveAll(x => which(x));
        WantsTab.Tidy();
    }

    /// The newest from each sender, three at most.
    IEnumerable<Item> ToastRows()
    {
        bool first = true;
        foreach (var g in unread.GroupBy(m => (m.Name, Words(m).title)).Take(3))
        {
            var m = g.First();
            var (title, text) = Words(m);
            yield return new()
            {
                Key = "toast:" + m.Name + title, Title = title, By = g.Count() > 1 && cfg.News == 2 ? $"{g.Count()} new notifications" : text, Right = Clips.Ago(m.Of.At.ToLocalTime()), Picture = () => ToastIcon(m, 24),
                Heading = first ? "Missed" : null, Verb = "Open " + m.Name, Run = () => { OpenToast(m); return true; },
                More = [("Clear", () => { ClearToasts(x => x.Name == m.Name && Words(x).title == title); Render(false); }), ("Clear all", () => { ClearToasts(_ => true); Render(false); })]
            };
            first = false;
        }
    }
}
