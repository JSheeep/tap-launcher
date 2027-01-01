using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Winnow;

/// Small things around the windows you have open.
sealed partial class Launcher
{
    // ---------- an app wants you ----------
    static readonly Brush orange = new SolidColorBrush(Color.FromRgb(0xE8, 0x74, 0x4A));
    readonly DispatcherTimer later = new() { Interval = TimeSpan.FromSeconds(2) };
    int patience;
    bool called; // since it was closed, so the bar has to be drawn again
    readonly HashSet<IntPtr> calls = []; // came in while something had the whole screen

    /// The dot of an open app, in orange and breathing slowly. It only moves while it can be seen, so it costs nothing in between.
    public static Border Mark()
    {
        var dot = new Border { Width = 4, Height = 4, CornerRadius = new CornerRadius(2), Background = orange, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom };
        var breath = new DoubleAnimation(1, 0.45, TimeSpan.FromMilliseconds(900)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
        Timeline.SetDesiredFrameRate(breath, 30);
        void Breathe() => dot.BeginAnimation(OpacityProperty, dot.IsVisible && SystemParameters.ClientAreaAnimation ? breath : null);
        dot.Loaded += (_, _) => Breathe();
        dot.Unloaded += (_, _) => dot.BeginAnimation(OpacityProperty, null);
        dot.IsVisibleChanged += (_, _) => Breathe();
        return dot;
    }

    void ListenForCalls()
    {
        Wants.Start(hwnd);
        Wants.Changed += () => { calls.RemoveWhere(h => !Wants.Has(h)); WantsTab.Tidy(); called |= !open; Refresh(open && view == Home && Query == ""); };
        Wants.Called += h => { if (cfg.Alerts && !open) { calls.Add(h); Call(); } };
        later.Tick += (_, _) => Call();
        WantsTab.Stay = cfg.AlertTime;
        Translation.Usual = cfg.TranslateTo;
        HearToasts();
    }

    /// Shows the tab, or waits with it while a game or a video has the whole screen.
    void Call()
    {
        later.Stop();
        if (!cfg.Alerts || open) calls.Clear(); // the line under the icon is there either way
        if (calls.Count == 0) return;
        if (Wants.FullScreen()) { patience = 5; later.Start(); return; }
        // Windows turns on Do not disturb by itself during a game, and takes a moment to turn it off again.
        if (Wants.Quiet()) { if (patience-- > 0) later.Start(); else calls.Clear(); return; }
        patience = 0;
        var who = calls.ToList();
        calls.Clear();
        InBackground(OpenWindows.All, all =>
        {
            if (open) return;
            foreach (var w in all.Where(w => who.Contains(w.Handle) && Wants.Has(w.Handle)))
            {
                var app = apps.FirstOrDefault(a => OpenWindows.Belongs(w, a));
                string name = app?.Name ?? (w.App != "" ? w.App : w.Title);
                var icon = app != null ? AppItem(app) : new Item { Title = name, IconPath = w.Path };
                WantsTab.Show(name, size => icon.IconPath is { Length: > 0 } ? FileIcon(icon, size) : null, () => OpenWindows.Focus(w.Handle), () => !Wants.Has(w.Handle), why: w.Title);
            }
        });
    }

    // ---------- what an app had open lately ----------
    static string Trim(string name) => name.Length > 38 ? name[..24].TrimEnd() + "…" + name[^12..] : name;

    /// Looks it up first, but a menu shouldn't keep anyone waiting.
    void MenuWithRecents(string key, FrameworkElement at, List<Entry> rest, AppEntry? app, List<OpenWindow> mine)
    {
        bool shown = false;
        void Show(List<string> files)
        {
            if (shown || !open || !BarOnly) return;
            shown = true;
            var spot = at.IsLoaded ? at : appButtons.GetValueOrDefault(key);
            if (spot == null) return;
            var all = files.Select(f => new Entry(Trim(System.IO.Path.GetFileName(f.TrimEnd('\\')) is { Length: > 0 } n ? n : f), () => { if (OpenIn(app, mine, f)) Dismiss(false); else Say("Couldn't open it. It may have been moved, or no app opens that kind"); }, Glyph: Directory.Exists(f) ? Glyphs.Folder : Glyphs.File)).ToList();
            if (all.Count > 0 && rest.Count > 0) rest[0] = rest[0] with { Gap = true };
            all.AddRange(rest);
            if (all.Count > 0) ShowMenu(spot, all, PlacementMode.Bottom);
        }
        InBackground(() => Recents.Of(mine.Select(w => OpenWindows.Id(w.Handle)).Append(app?.Id ?? "").Distinct(), 3), Show);
        Motion.Soon(() => Show([]), 300);
    }

    /// With the app it was in, which isn't always the one Windows would pick.
    static bool OpenIn(AppEntry? app, List<OpenWindow> mine, string file)
    {
        string exe = mine.FirstOrDefault(w => w.Path != "")?.Path ?? (app != null ? Shell.Program(app.Path, app.Name) : "");
        if (!exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(exe) || exe.Contains(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase)) return Shell.Open(file);
        try { Process.Start(new ProcessStartInfo(exe, $"\"{file}\"") { UseShellExecute = true })?.Dispose(); return true; }
        catch (Exception ex) { Log.Write("open in " + exe, ex); return Shell.Open(file); }
    }

    // ---------- bringing a file along ----------
    bool carrying; // the mouse button was already down when this opened, so there may be something in that hand
    readonly DispatcherTimer hold = new() { Interval = TimeSpan.FromMilliseconds(500) };
    Action? held500;
    Button? holding;

    static bool ButtonDown => (Native.GetAsyncKeyState(Native.GetSystemMetrics(23) != 0 ? 2 : 1) & 0x8000) != 0; // 23: left and right are swapped

    /// Holding something over the icon for a moment does this.
    void HoldOver(Button b, string says, Action then)
    {
        void Over(DragEventArgs e)
        {
            e.Effects = e.AllowedEffects.HasFlag(DragDropEffects.Link) ? DragDropEffects.Link : e.AllowedEffects.HasFlag(DragDropEffects.Copy) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        }
        b.AllowDrop = true;
        b.DragOver += (_, e) => Over(e);
        b.DragEnter += (_, e) =>
        {
            Over(e);
            if (holding == b) return;
            LetGo();
            (holding, held500) = (b, then);
            hold.Start();
            foreach (var o in appButtons.Values) if (o != b) o.Opacity = 0.35;
            Say(says);
        };
        b.DragLeave += (_, _) =>
        {
            // Also comes when moving from one part of the icon to another.
            if (holding == b && !(Native.GetCursorPos(out var p) && new Rect(b.PointToScreen(new()), b.PointToScreen(new(b.ActualWidth, b.ActualHeight))).Contains(p.X, p.Y))) LetGo();
        };
        b.Drop += (_, e) => { e.Effects = DragDropEffects.None; e.Handled = true; LetGo(); }; // let go too soon: nothing happens to the file
    }

    void LetGo()
    {
        hold.Stop();
        if (holding == null) return;
        (holding, held500) = (null, null);
        foreach (var o in appButtons.Values) o.Opacity = 1;
        notice = "";
        if (open) ShowBar();
    }

    void BringForward(Item item, List<OpenWindow> mine)
    {
        var w = mine.Where(w => Native.IsWindow(w.Handle)).OrderByDescending(w => OpenWindows.LastInFront(w.Handle)).FirstOrDefault();
        if (w == null) { Run(item); return; }
        OpenWindows.Focus(w.Handle);
        Dismiss(false);
    }

    // ---------- what you selected ----------
    string taken = ""; // text that came from somewhere else, so there's more to do with it than look for it

    string takenWhole = ""; // the same with its lines, and all of it

    void Take(string t, string? whole = null)
    {
        taken = t;
        takenLines = 0;
        askedFor = "";
        takenWhole = (whole ?? t).Replace("\r\n", "\n").Trim();
        if (takenWhole.Length > Readers.Most) takenWhole = takenWhole[..Readers.Most];
    }

    int takenLines; // already on the clipboard, when it was read off the screen

    IEnumerable<Item> WithTaken(string text)
    {
        if (taken == "" || text != taken) yield break;
        if (takenLines > 0) yield return new() { Key = "taken:copied", Title = takenLines == 1 ? "Copied" : $"Copied, {takenLines} lines", Glyph = Glyphs.Check, Verb = "Done", Run = () => true };
        if (takenLines > 0) yield return SaveTaken();
        foreach (var i in TranslateTaken(text, true)) yield return i;
        foreach (var i in BrainTaken()) yield return i;
        var ask = AskClaude(text).First();
        (ask.Glyph, ask.Title, ask.Right, ask.Key) = (Glyphs.Chat, "Ask Claude about it", "", "taken:claude");
        yield return ask;
        if (text.Count(c => c == ' ') > 4)
        {
            var tidy = AskClaude("Tidy up this text. Keep the meaning and the tone, and answer with only the new version:\n\n" + text).First();
            (tidy.Glyph, tidy.Title, tidy.Right, tidy.Key) = (Glyphs.Spark, "Have Claude tidy it up", "", "taken:tidy");
            yield return tidy;
        }
        if (takenLines == 0) yield return SaveTaken();
        if (takenWhole.Length > 12) yield return new() { Key = "taken:snip", Title = MakeSnip, Glyph = Glyphs.Caret, Verb = "Next", Run = () => { (oldSnip, newSnip) = ("", takenWhole); Go(SnipWord); return false; } };
        foreach (var i in TranslateTaken(text, false)) yield return i;
        if (cfg.TodoistKey == "" || InTodoist(text).FirstOrDefault() is not { } add) yield break;
        (add.Title, add.Right, add.Key) = ("Add it to Todoist", "", "taken:todoist");
        yield return add;
    }

    Item SaveTaken() => new() { Key = "taken:note", Title = "Save it as a note", Glyph = Glyphs.File, Verb = "Save", Run = () => { if (!Notes.Add(takenWhole)) { Say("Couldn't save it"); return false; } Dismiss(true); CaughtTab.Show("Saved in your notes", null, () => { Open(); Go(NotesPage); }); return false; } };

    // ---------- side by side ----------
    readonly List<(string key, OpenWindow window)> pair = [];

    void PairWith(string key, Item item, List<OpenWindow> mine)
    {
        HidePeek();
        var latest = mine.OrderByDescending(w => OpenWindows.LastInFront(w.Handle)).ToList();
        bool again = pair.Count > 0 && pair[0].key == key;
        if (pair.Count > 1 || again && latest.Count < 2) { pair.Clear(); notice = ""; Render(false); return; } // the same one again: never mind
        pair.Add((key, latest.First(w => pair.All(p => p.window.Handle != w.Handle))));
        Render(false);
        if (pair.Count < 2) { Say("Ctrl+click the one to put on its right"); return; }
        notice = "";
        ShowBar();
        if (!appButtons.TryGetValue(key, out var at)) { pair.Clear(); return; }
        var (a, b) = (pair[0], pair[1]);
        string Name((string key, OpenWindow w) p) => Trim(again ? p.w.Title : apps.FirstOrDefault(x => x.Id == p.key)?.Name ?? (p.w.App != "" ? p.w.App : p.w.Title));
        bool chosen = false;
        Entry Way(string text, double share) => new(text, () => { chosen = true; Arrange(a.window.Handle, b.window.Handle, share); }, Glyph: $"M4 5h16v14H4zM{FormattableString.Invariant($"{4 + 16 * share:0.#}")} 5v14");
        ShowMenu(at, [Way("Half and half", 0.5), Way(Name(a) + " wider", 0.65), Way(Name(b) + " wider", 0.35)], PlacementMode.Bottom, () => { pair.Clear(); if (!chosen && open) Render(false); });
    }

    void Arrange(IntPtr a, IntPtr b, double share)
    {
        var mi = new Native.MonitorInfo { size = Marshal.SizeOf<Native.MonitorInfo>() };
        if (!Native.GetMonitorInfoW(Native.MonitorFromPoint(new() { X = (screen.L + screen.R) / 2, Y = (screen.T + screen.B) / 2 }, 2), ref mi)) return;
        OpenWindows.Focus(b);
        OpenWindows.Focus(a);
        Dismiss(false);
        InBackground(() => { Others.Pair(a, b, share, mi.work); return true; }, _ => { });
    }

    /// The number on an icon that's been picked.
    FrameworkElement? PairBadge(string key)
    {
        int at = pair.FindIndex(p => p.key == key);
        if (at < 0) return null;
        var n = Text(pair.Count(p => p.key == key) > 1 ? "2" : (at + 1).ToString(), 11, "Bg");
        n.FontWeight = FontWeights.SemiBold;
        n.HorizontalAlignment = HorizontalAlignment.Center;
        var badge = new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(8), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, -4, 0), Child = n };
        badge.SetResourceReference(Border.BackgroundProperty, "Text");
        return badge;
    }

    // ---------- browser tabs ----------
    List<Others.Tab> tabs = [];
    bool tabsAsked; // once each time Winnow opens

    void FindTabs()
    {
        if (!(cfg.FindTabs || cfg.FoxTabs) || tabsAsked || Query.Length < 3) return;
        tabsAsked = true;
        var mine = windows;
        if (!mine.Any(Others.Browser)) return;
        long since = openedAt;
        var (fox, other) = (cfg.FoxTabs, cfg.FindTabs);
        InBackground(() => Others.Tabs(mine, fox, other), t => { if (!open || since != openedAt) return; tabs = t; Refresh(view == Home && Query != ""); });
    }

    IEnumerable<(int score, Item item)> TabRows(string q)
    {
        if (q.Length < 3) return [];
        // The one that's showing already has its window in the results.
        return tabs.Where(t => !t.Of.Title.StartsWith(t.Title, StringComparison.OrdinalIgnoreCase)).DistinctBy(t => (t.Window, t.Title, t.Url))
            .Select(t => (s: Math.Max(Search.Score(t.Title, q), t.Url == "" ? 0 : Math.Max(Search.Words(t.Page, t.Folder, q), Bookmarks.Site(t.Url, q))), t)).Where(x => x.s > 0).OrderByDescending(x => x.s).Take(4)
            .Select(x => (x.s + 15, new Item
            {
                Key = $"tab:{x.t.Window}:{x.t.Title}:{x.t.Url}", Title = x.t.Title, By = "Tab", Right = x.t.Of.App, IconPath = x.t.Of.Path, Verb = "Switch",
                Run = () => { OpenWindows.Focus(x.t.Window); InBackground(() => { Others.Go(x.t); return true; }, _ => { }); return true; }
            }));
    }

    /// Everything above that only lasts while Winnow is open.
    void ForgetUseful()
    {
        if (freshSeen) freshPath = ""; // it had its moment
        LetGo();
        carrying = false;
        if (clipsSet) { clipsSet = false; if (!cfg.KeepClips) Clips.All.Clear(); Clips.Touch(); }
        taken = takenWhole = askedFor = named = filesAsked = "";
        takenLines = 0;
        LeaveBinding();
        drivesAsked = false;
        pair.Clear();
        tabs = [];
        tabsAsked = false;
    }
}
