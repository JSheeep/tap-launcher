using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Winnow;

/// Standing in for the taskbar: what's open sits beside the pins, and nothing that's open is ever left out.
sealed partial class Launcher
{
    /// Everything open that belongs together: the windows of one app.
    sealed record Group(string Key, AppEntry? App, List<OpenWindow> Windows);

    readonly List<string> openOrder = []; // apps stay where they first showed up, instead of moving with every switch

    List<OpenWindow> Of(AppEntry a) => windows.Where(w => OpenWindows.Belongs(w, a)).ToList();

    /// What's open and isn't pinned.
    List<Group> Opened()
    {
        if (!cfg.AsTaskbar) return [];
        var pins = Pinned();
        var res = new List<Group>();
        foreach (var w in windows)
        {
            if (pins.Any(a => OpenWindows.Belongs(w, a))) continue;
            var app = apps.FirstOrDefault(a => OpenWindows.Belongs(w, a));
            string key = app?.Id ?? (w.Path != "" ? w.Path : w.Handle.ToString());
            if (res.FirstOrDefault(g => g.Key == key) is { } g) g.Windows.Add(w); else res.Add(new(key, app, [w]));
        }
        openOrder.RemoveAll(k => res.All(g => g.Key != k));
        foreach (var g in res) if (!openOrder.Contains(g.Key)) openOrder.Add(g.Key);
        return res.OrderBy(g => openOrder.IndexOf(g.Key)).ToList();
    }

    /// How many icons fit in the bar beside the music.
    int RoomBeside(double music) => (int)((W - 26 - 17 - (media != null && cfg.ShowMusic ? music : 0)) / 40);
    /// The title with all its buttons, the title with three of them, and only the cover.
    const double Music = 226, MusicTight = 156, MusicCover = 51;

    /// One app in the bar.
    sealed record Slot(string Key, AppEntry? App, bool Pin, List<OpenWindow> Windows);
    List<Slot> inBar = []; // the ones on show
    readonly List<FrameworkElement> barIcons = []; // and their buttons

    /// One row, like a taskbar: the pins in your order, then what else is open.
    List<Slot> Slots() => [.. Pinned().Select(a => new Slot(a.Id, a, true, Of(a))), .. Opened().Select(g => new Slot(g.Key, g.App, false, g.Windows))];

    /// Fills the bar. When there's more than fits, the last pins that aren't open go first, then the last open ones. A number leads to the full list.
    void FillBar()
    {
        var all = Slots();
        inBar = [.. all];
        int most = RoomBeside(MusicCover);
        if (all.Count > most)
        {
            for (int i = inBar.Count - 1; i >= 0 && inBar.Count > most - 1; i--) if (inBar[i].Windows.Count == 0) inBar.RemoveAt(i);
            if (inBar.Count > most - 1) inBar.RemoveRange(most - 1, inBar.Count - most + 1);
        }
        barIcons.Clear();
        foreach (var s in inBar)
        {
            var item = SlotItem(s);
            var b = AppButton(item, s.Key, s.Windows, () => Run(item));
            Reorder.Attach(b, pinIcons, () => barIcons, false, () => cfg.Animate, DropInBar, () => Render(false));
            barIcons.Add(b);
            pinIcons.Children.Add(b);
        }
        int hidden = all.Count - inBar.Count, icons = inBar.Count + (hidden > 0 ? 1 : 0);
        if (hidden > 0)
        {
            var more = Text("+" + hidden, 13, "Text");
            more.FontWeight = FontWeights.Medium;
            pinIcons.Children.Add(Flat(more, $"{hidden} more", () => { expanded = true; Render(true); }, 40, 46));
        }
        FitMusic(icons);
    }

    Item SlotItem(Slot s)
    {
        if (s.App is { } a) return AppItem(a);
        var item = WindowItem(s.Windows[0]);
        item.Title = s.Windows[0].App is { Length: > 0 } n ? n : s.Windows[0].Title;
        return item;
    }

    static FrameworkElement Middled(FrameworkElement e) { (e.HorizontalAlignment, e.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center); return e; }

    Button AppButton(Item item, string key, List<OpenWindow> mine, Action press)
    {
        var dots = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Opacity = 0.8 };
        for (int i = 0; i < Math.Min(mine.Count, 1); i++)
        {
            var dot = new Border { Width = 4, Height = 4, CornerRadius = new CornerRadius(2), Margin = new Thickness(1.5, 0, 1.5, 0) };
            dot.SetResourceReference(Border.BackgroundProperty, "Text");
            dots.Children.Add(dot);
        }
        bool wanted = Wants.Any(mine);
        string says = wanted ? ", wants you" : mine.Count == 0 ? "" : mine.Count == 1 ? ", open" : $", {mine.Count} windows";
        var b = Flat(new Grid { Width = 28, Height = 44, Children = { item.Picture != null ? Middled(item.Picture()) : FileIcon(item, 28), wanted ? Mark() : dots } }, item.Title + says, () => { if (Keyboard.Modifiers == ModifierKeys.Control && mine.Count > 0) PairWith(key, item, mine); else press(); }, 40, 46);
        if (PairBadge(key) is { } badge) ((Grid)b.Content).Children.Add(badge);
        else if (MutedBadge(item.Title, mine) is { } noise) { ((Grid)b.Content).Children.Add(noise); NoiseClick(b, noise, item.Title, mine); }
        HoldOver(b, "Hold to " + (mine.Count > 0 ? "bring " + item.Title + " forward" : "open " + item.Title), () => BringForward(item, mine));
        b.MouseRightButtonUp += (_, e) => { HidePeek(); BarMenu(key, b, item, mine); e.Handled = true; };
        if (cfg.AsTaskbar && mine.Count > 1)
        {
            b.MouseEnter += (_, _) => PeekSoon(key);
            b.MouseLeave += (_, _) => PeekAway();
        }
        appButtons[key] = b;
        return b;
    }

    /// Only what the bar itself is for. Everything else about an app is in its menu when you search for it.
    void BarMenu(string key, FrameworkElement at, Item item, List<OpenWindow> mine)
    {
        var e = new List<Entry>();
        string? id = item.AppId ?? item.AppOf?.Invoke()?.Id;
        if (id != null) { PinEntries(e, id, item.Title); e.RemoveAll(x => x.Text.StartsWith("Move ")); } // dragging does that
        if (mine.Count > 0) e.Add(new("Keep on top", () => KeepOnTop(mine), mine.Any(w => OnTop(w.Handle)), Glyph: Glyphs.Up));
        if (NoiseEntry(item.Title, mine) is { } noise)
        {
            e.Add(noise);
            var paths = Paths(mine);
            e.Add(new("Volume", () => Motion.Soon(() => OpenMix(at.IsLoaded ? at : appButtons.GetValueOrDefault(key) ?? at, a => paths.Contains(a.Path, StringComparer.OrdinalIgnoreCase)), 70), Glyph: Glyphs.Gear));
        }
        if (mine.Count > 0) e.Add(("Quit", false, () => QuitApp(item.Title, mine)));
        if (item.AppId != null || item.More != null || item.AppOf?.Invoke() != null) e.Add(new("More", () => Motion.Soon(() => { if (open) ItemMenu(at.IsLoaded ? at : appButtons.GetValueOrDefault(key) ?? at, item, true); }, 70), Gap: true, Glyph: Glyphs.More));
        MenuWithRecents(key, at, e, apps.FirstOrDefault(a => a.Id == id), mine);
    }

    /// For the full list: the window you were in before this one comes first, so Win, Down, Enter goes back and forth. The one you're in is last.
    IEnumerable<Item> OpenRows()
    {
        // Which one was in front last. Going by how they're stacked would put every window that stays on top first.
        var order = windows.OrderBy(w => w.Handle == before).ThenByDescending(w => OpenWindows.LastInFront(w.Handle)).ToList();
        const int most = 9;
        foreach (var w in order.Count <= most ? order : order.Take(most - 1))
        {
            var i = WindowItem(w);
            var app = apps.FirstOrDefault(a => OpenWindows.Belongs(w, a));
            string name = app?.Name ?? (w.App != "" ? w.App : w.Title);
            i.Title = name;
            i.By = Short(w, name);
            i.Right = Wants.Has(w.Handle) ? "Wants you" : w.Handle == before ? "You're here" : "";
            yield return i;
        }
        if (order.Count > most) yield return Page(Switcher, Glyphs.Windows, order.Count.ToString());
    }

    /// A window's title without the app's name at the end, since that's already there.
    static string Short(OpenWindow w, string name)
    {
        string t = w.Title;
        foreach (var n in new[] { name, w.App })
            foreach (var dash in new[] { " - ", " – ", " — ", " | " })
                if (n != "" && t.EndsWith(dash + n, StringComparison.OrdinalIgnoreCase)) t = t[..^(dash.Length + n.Length)];
        // "Zen" calls itself "Zen Browser" there.
        foreach (var dash in new[] { " - ", " – ", " — " })
            if (t.LastIndexOf(dash, StringComparison.Ordinal) is > 0 and var at && t[(at + dash.Length)..] is var last && (last.StartsWith(name + " ", StringComparison.OrdinalIgnoreCase) || name.StartsWith(last + " ", StringComparison.OrdinalIgnoreCase))) t = t[..at];
        return t == name || t == w.App ? "" : t;
    }

    static readonly System.Windows.Media.Animation.PowerEase Glide = new() { Power = 3.6, EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };

    // ---------- the windows of one app ----------
    readonly Dictionary<string, Button> appButtons = [];
    readonly StackPanel peekRows = new() { Width = 260 };
    readonly DispatcherTimer peekIn = new() { Interval = TimeSpan.FromMilliseconds(170) }, peekOut = new() { Interval = TimeSpan.FromMilliseconds(260) };
    Grid peek = null!;
    string peekWant = "", peekOn = "";

    /// Something that floats just outside the launcher, with its own shadow.
    Grid Floating(UIElement inside, double pad)
    {
        var face = new Border { CornerRadius = new CornerRadius(Look.Outside), BorderThickness = new Thickness(1), Padding = new Thickness(pad), Child = inside };
        face.SetResourceReference(Border.BackgroundProperty, "Float");
        face.SetResourceReference(Border.BorderBrushProperty, "Edge");
        var under = new Border { CornerRadius = new CornerRadius(Look.Outside), Margin = new Thickness(18, 10, 18, 0), Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 8, Direction = 270, Opacity = 0.5 } }; // on its own, so the icons stay sharp, and narrower, so the window's edge doesn't cut it off
        under.SetResourceReference(Border.BackgroundProperty, "Bg");
        var g = new Grid { Children = { under, face }, LayoutTransform = zoom, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed };
        stage.Children.Add(g);
        return g;
    }

    /// Puts it under one of the bar's icons, inside the window.
    void Under(FrameworkElement what, FrameworkElement icon)
    {
        var bar = shell.TranslatePoint(new Point(0, shell.ActualHeight), stage);
        double middle = icon.TranslatePoint(new Point(icon.ActualWidth / 2, 0), stage).X;
        what.Margin = default;
        what.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        what.Margin = new Thickness(Math.Clamp(middle - what.DesiredSize.Width / 2, 0, Math.Max(0, stage.ActualWidth - what.DesiredSize.Width)), bar.Y + BarGap, 0, 0);
    }

    void BuildPeek()
    {
        peek = Floating(peekRows, 5);
        peekIn.Tick += (_, _) => { peekIn.Stop(); if (BarOnly && !Reorder.Busy && !menuOpen) ShowPeek(peekWant); };
        peekOut.Tick += (_, _) => { peekOut.Stop(); if (!peek.IsMouseOver && (peekOn != MixPeek || mixTouched)) HidePeek(); };
        peek.MouseEnter += (_, _) => { peekOut.Stop(); mixTouched = true; };
        peek.MouseLeave += (_, _) => PeekAway();
    }

    void PeekSoon(string key) { if (peekOn == MixPeek) return; peekOut.Stop(); peekWant = key; if (peekOn != "" && peekOn != key) ShowPeek(key); else { peekIn.Stop(); peekIn.Start(); } }
    void PeekAway() { peekIn.Stop(); peekOut.Stop(); peekOut.Interval = TimeSpan.FromMilliseconds(peekOn == MixPeek ? 700 : 260); peekOut.Start(); }

    void ShowPeek(string key)
    {
        if (key == MixPeek) return; // stays as it is, maybe with a slider in your hand
        if (key == MusicPeek) { PeekMusic(); return; }
        var mine = Pinned().FirstOrDefault(a => a.Id == key) is { } pin ? Of(pin) : Opened().FirstOrDefault(g => g.Key == key)?.Windows ?? [];
        if (mine.Count < 2 || !appButtons.TryGetValue(key, out var icon)) { HidePeek(); return; }
        PeekWith(key, icon, mine.Take(7).Select(PeekRow));
    }

    void PeekWith(string key, FrameworkElement icon, IEnumerable<UIElement> what)
    {
        bool fresh = peekOn == "";
        peekOn = key;
        peekRows.Width = key == MixPeek ? 310 : 260;
        peekRows.Children.Clear();
        foreach (var e in what) peekRows.Children.Add(e);
        peek.BeginAnimation(OpacityProperty, null);
        peek.Opacity = fresh ? 0 : 1;
        peek.Visibility = Visibility.Visible;
        Under(peek, icon);
        if (fresh) Ease(peek, OpacityProperty, 1, 110);
    }

    void HidePeek()
    {
        peekIn.Stop();
        peekOut.Stop();
        if (peekOn == "") return;
        peekOn = "";
        peek.Visibility = Visibility.Collapsed;
        peekRows.Children.Clear();
    }

    UIElement PeekRow(OpenWindow w)
    {
        var item = WindowItem(w);
        var title = Text(Short(w, w.App) is { Length: > 0 } t ? t : w.Title, 13, "Text");
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        title.Margin = new Thickness(10, 0, 6, 0);
        title.Width = 178;
        var icon = item.IconPath != null ? FileIcon(item, 18) : new Grid { Width = 18 };
        var go = Flat(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(9, 0, 0, 0), Children = { icon, title } }, w.Title, () => { HidePeek(); Run(item); }, 224, 34);
        go.HorizontalContentAlignment = HorizontalAlignment.Left;
        if (w.Handle == before) go.SetResourceReference(BackgroundProperty, "Sel");
        var close = Flat(Draw(Glyphs.Cross, 13, "Mut"), "Close " + w.Title, () => { OpenWindows.Close(w.Handle); Motion.Soon(LoadState, 350); }, 34, 34);
        return new StackPanel { Orientation = Orientation.Horizontal, Children = { go, close } };
    }

    // ---------- icons in one color ----------
    IconTone? tone;
    readonly List<WeakReference<Image>> toned = [];

    /// In the cover's color while that colors the rest too. Otherwise light on the light theme and dark on the dark one.
    void SetTone(bool dark)
    {
        var accent = media != null && cfg.ShowMusic && cfg.CoverColors < 2 ? cover?.Accent(true) : null;
        var want = cfg.OwnIcons ? null : accent is { } c ? IconTone.Of(c, dark) : dark ? IconTone.Dark : IconTone.Light;
        if (want?.Key == tone?.Key) return;
        tone = want;
        foreach (var r in toned) if (r.TryGetTarget(out var img) && img.Tag is BitmapSource own) img.Source = tone?.Paint(own) ?? own;
    }

    void ShowIcon(Image img, BitmapSource own)
    {
        img.Tag = own;
        img.Source = tone?.Paint(own) ?? own;
        if (toned.Count > 400) toned.RemoveAll(r => !r.TryGetTarget(out _));
        toned.Add(new(img));
    }
}

/// Windows' own taskbar, for taking it away and bringing it back.
static class Taskbar
{
    delegate void WinEvent(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint thread, uint time);
    [StructLayout(LayoutKind.Sequential)] struct Data { public int size; public IntPtr window; public uint message, edge; public Native.Rc rect; public IntPtr param; }
    [DllImport("shell32")] static extern UIntPtr SHAppBarMessage(uint what, ref Data d);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string cls, string? name);
    [DllImport("user32")] static extern bool ShowWindowAsync(IntPtr h, int how);
    [DllImport("user32")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEvent fn, uint pid, uint tid, uint flags);
    [DllImport("user32")] static extern bool UnhookWinEvent(IntPtr hook);

    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessageW(string name);

    /// What Windows sends to every window when there's a new taskbar.
    public static readonly int Made = RegisterWindowMessageW("TaskbarCreated");
    static readonly WinEvent heard = (_, _, h, obj, _, _, _) => { if (gone && obj == 0 && Bars().Contains(h)) ShowWindowAsync(h, 0); }; // kept, or .NET would clean it up
    static IntPtr hook;
    static uint explorer;
    static volatile bool gone;
    public static bool Gone => gone;

    /// Windows' own setting: tucked away until the mouse is at the edge.
    static bool Hides
    {
        get { var d = new Data { size = Marshal.SizeOf<Data>() }; return ((uint)SHAppBarMessage(4, ref d) & 1) != 0; }
        set { var d = new Data { size = Marshal.SizeOf<Data>(), param = value ? 1 : 2 }; SHAppBarMessage(10, ref d); }
    }

    /// One on every screen.
    static IEnumerable<IntPtr> Bars()
    {
        foreach (var cls in new[] { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" })
            for (IntPtr h = 0; (h = FindWindowExW(0, h, cls, null)) != 0;) if (h != Tray.Window) yield return h;
    }

    /// Takes the taskbar away. Tucking it in gives its space back to other windows, and hiding it as well keeps it from coming up at the edge.
    /// Windows shows it again now and then, so this also listens for that. Fine to call when it's already away.
    public static void Remove()
    {
        if (!Hides) Hides = true;
        gone = true;
        foreach (var h in Bars())
        {
            Native.GetWindowThreadProcessId(h, out uint pid);
            if (pid != explorer) // the first time, or Explorer has started again
            {
                if (hook != 0) UnhookWinEvent(hook);
                hook = SetWinEventHook(0x8002, 0x8002, 0, heard, explorer = pid, 0, 0);
            }
            if (IsWindowVisible(h)) ShowWindowAsync(h, 0);
        }
        Tray.Start();
        Keeper.Start();
    }

    /// Brings it back. Quitting leaves it tucked in, so it's there at the edge and other windows don't move when Winnow only restarts.
    public static void Return(bool tucked)
    {
        if (!gone) return;
        gone = false;
        if (hook != 0) UnhookWinEvent(hook);
        (hook, explorer) = (0, 0);
        foreach (var h in Bars()) ShowWindowAsync(h, 8);
        if (!tucked) Hides = false;
    }

    /// Brings it back when Winnow itself can't. For good means it stops hiding by itself too, unless it already did that before Winnow.
    public static void Rescue(bool forGood)
    {
        foreach (var h in Bars()) ShowWindowAsync(h, 8);
        if (forGood && Config.Load() is { AsTaskbar: true, TaskbarHid: false } && Hides) Hides = false;
    }

    public static bool Tucked => Hides;
}
