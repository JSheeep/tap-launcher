using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace Winnow;

/// The corner of the bar: the date and time, and the tray's icons behind an arrow.
sealed partial class Launcher
{
    // What only shows when you point at the bar is on the left of what always does, so there's no hole in between.
    readonly StackPanel trayBox = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
    readonly StackPanel corner = new() { Orientation = Orientation.Horizontal, Visibility = Visibility.Collapsed };
    readonly Canvas trayLane = new() { Height = 32, Width = 0, ClipToBounds = true, Background = Brushes.Transparent };
    readonly StackPanel trayIcons = new() { Orientation = Orientation.Horizontal };
    readonly StackPanel trayPins = new() { Orientation = Orientation.Horizontal }; // the pinned ones, always there
    readonly RotateTransform trayTurn = new();
    TextBlock day = null!;
    Button trayArrow = null!;
    bool trayOpen;
    const double TrayStep = 32;

    void BuildCorner()
    {
        // Turned as a whole, since the drawing itself isn't in the middle of its own box.
        var sign = Draw("M14 7l-5 5 5 5", 14, "Mut");
        (sign.HorizontalAlignment, sign.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        var arrow = new Grid { Width = 20, Height = 20, Children = { sign }, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = trayTurn };
        trayArrow = Flat(arrow, "Tray", () => ShowTray(!trayOpen), 26, 32);
        day = Text("", 13, "Mut");
        day.Margin = new Thickness(6, 0, 8, 0);
        clock.FontWeight = FontWeights.Medium;
        clock.SetResourceReference(TextBlock.ForegroundProperty, "Text");
        Canvas.SetRight(trayIcons, 0);
        trayLane.Children.Add(trayIcons);
        foreach (var e in new UIElement[] { trayPins, day, clock }) corner.Children.Add(e);
        foreach (var e in new UIElement[] { trayLane, trayArrow }) trayBox.Children.Add(e);
        PreviewMouseDown += (_, _) => { if (trayOpen && !trayLane.IsMouseOver && !trayArrow.IsMouseOver && !trayPins.IsMouseOver) ShowTray(false); };
        Tray.Changed += () => Dispatcher.BeginInvoke(TrayChanged);
    }

    void ShowCorner()
    {
        clock.Text = DateTime.Now.ToShortTimeString();
        day.Text = DateTime.Now.ToString("ddd, MMM d");
        bool on = cfg.AsTaskbar && view == Home && box.Text == "";
        corner.Visibility = trayBox.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (on) FillPinned();
        trayArrow.Visibility = TrayBehind().Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (trayOpen && (!on || trayArrow.Visibility != Visibility.Visible)) ShowTray(false, true);
    }

    readonly Dictionary<(string, string), (string name, string says)> trayWords = [];

    /// What the app is called and what its icon says. The name is the one from your list of apps when it's in there, since a program's own can be
    /// something like "AutoDarkModeSvc".
    (string name, string says) TrayWords(TrayIcon i)
    {
        if (trayWords.TryGetValue((i.Path, i.Tip), out var had)) return had;
        var (name, rest) = TrayName(i.Tip, i.Path, i.Words().name, i.Window, apps);
        if (trayWords.Count > 300) trayWords.Clear();
        return apps.Count == 0 ? (name, rest) : trayWords[(i.Path, i.Tip)] = (name, rest);
    }

    internal static (string name, string says) TrayName(string text, string path, string own, IntPtr window, List<AppEntry> apps)
    {
        string tip = string.Join(", ", text.Split('\n', '\r').Select(l => l.Trim()).Where(l => l != ""));
        string says = OpenWindows.Plain(tip), exe = OpenWindows.Plain(System.IO.Path.GetFileNameWithoutExtension(path)), name = own;
        if (exe != "explorer")
        {
            var w = new OpenWindow(window, tip, OpenWindows.AppName(path), path);
            var app = apps.Where(a => OpenWindows.Plain(a.Name) is { Length: > 4 } n && (says.StartsWith(n) || exe.StartsWith(n))).MaxBy(a => a.Name.Length) ?? apps.FirstOrDefault(a => OpenWindows.Belongs(w, a));
            if (app != null) name = app.Name;
            else if (!own.Contains(' ') && own.Skip(1).Any(char.IsUpper) && tip.Contains(' ')) name = System.Text.RegularExpressions.Regex.Split(tip, @"\s+[-–—|·]\s+|[,:]\s+|\s+v?\d")[0]; // a name only its maker would use
        }
        // Without the name in front, which is there already.
        string rest = tip, plain = OpenWindows.Plain(name);
        if (plain != "" && says.StartsWith(plain))
        {
            int n = 0, at = 0;
            while (at < tip.Length && n < plain.Length) if (char.IsLetterOrDigit(tip[at++])) n++;
            rest = tip[at..].TrimStart(' ', '-', '–', '—', ':', '·', ',', '|');
        }
        return (name, rest);
    }

    /// In your order, and by name until you've chosen one. New ones go last.
    List<TrayIcon> TrayRest() => Tray.Icons.Except(TrayPinned()).OrderBy(i => cfg.TrayOrder.IndexOf(i.Exact) is >= 0 and var at ? at : int.MaxValue).ThenBy(i => TrayWords(i).name, StringComparer.CurrentCultureIgnoreCase).ToList();

    /// What the arrow shows: pinned ones that don't fit beside the time, then the rest.
    List<TrayIcon> TrayBehind() => [.. TrayPinned().Skip(MostPinned), .. TrayRest()];

    /// The ones you pinned, in your order.
    List<TrayIcon> TrayPinned()
    {
        var all = Tray.Icons;
        var res = new List<TrayIcon>();
        foreach (var pin in cfg.TrayPins)
        {
            var i = all.FirstOrDefault(o => o.Exact == pin);
            // Numbered differently this time? When it's the app's only icon, it's still clear which one is meant.
            if (i == null && all.Where(o => o.Key == pin[..pin.LastIndexOf('|')]).ToList() is [var only]) i = only;
            if (i != null && !res.Contains(i)) res.Add(i);
        }
        return res;
    }

    /// Puts it in this place among the pinned ones, or takes it out. Pins for apps that aren't running keep theirs.
    void PinTray(TrayIcon i, int? place)
    {
        var shown = TrayPinned();
        var before = place is { } p ? shown.Where(o => o != i).ElementAtOrDefault(p) : null;
        string Pin(TrayIcon o) => cfg.TrayPins.FirstOrDefault(x => x == o.Exact) ?? cfg.TrayPins.First(x => x.StartsWith(o.Key + "|"));
        if (shown.Contains(i)) cfg.TrayPins.Remove(Pin(i));
        if (place != null) cfg.TrayPins.Insert(before != null ? cfg.TrayPins.IndexOf(Pin(before)) : cfg.TrayPins.Count, i.Exact);
        cfg.Save();
        if (trayOpen) FillTray();
        Render(false);
    }

    /// Puts one that's behind the arrow in this place there. Ones that aren't running now keep theirs.
    void PlaceTray(TrayIcon i, int place)
    {
        var shown = TrayRest();
        if (!shown.Remove(i)) return;
        shown.Insert(Math.Clamp(place, 0, shown.Count), i);
        var names = shown.Select(o => o.Exact).ToList();
        cfg.TrayOrder = [.. names.Concat(cfg.TrayOrder.Except(names)).Take(120)]; // some apps number theirs anew every time
        cfg.Save();
        if (trayOpen) FillTray();
        Render(false);
    }

    void MoveTrayRest(int from, int to)
    {
        var shown = TrayRest();
        if (from >= 0 && from < shown.Count && to >= 0 && to < shown.Count) { moved = true; PlaceTray(shown[from], to); }
    }

    (TrayIcon, BitmapSource?, string)[] drawnPins = [];
    string drawnLook = "";
    void FillPinned()
    {
        if (heldIcon != null) return;
        var want = TrayPinned().Take(MostPinned).ToList();
        var now = want.Select(i => (i, i.Picture, i.Tip)).ToArray();
        string look = $"{((SolidColorBrush)Application.Current.Resources["Bg"]).Color} {cfg.OwnIcons}";
        if (look == drawnLook && now.SequenceEqual(drawnPins)) return; // this is called every second
        (drawnPins, drawnLook) = (now, look);
        trayPins.Children.Clear();
        foreach (var i in want) trayPins.Children.Add(TrayButton(i));
    }
    const int MostPinned = 7; // more than that go behind the arrow

    // ---------- dragging them in, out and around ----------
    TrayIcon? heldIcon;
    FrameworkElement? heldFrom, heldGhost;
    int? heldTo; // its new place, or -1 for back behind the arrow
    int? heldAt; // and where there

    void Holdable(Button b, TrayIcon i)
    {
        Point? press = null;
        b.PreviewMouseLeftButtonDown += (_, e) => press = e.GetPosition(stage);
        b.PreviewMouseLeftButtonUp += (_, _) => press = null;
        b.PreviewMouseMove += (_, e) =>
        {
            if (press is not { } p || heldIcon != null || Reorder.Busy) return;
            if (e.LeftButton != MouseButtonState.Pressed) { press = null; return; }
            if ((e.GetPosition(stage) - p).Length < 6) return;
            press = null;
            (heldIcon, heldFrom, heldTo) = (i, b, null);
            b.Opacity = 0.3;
            heldGhost = TrayPicture(i, 20);
            (heldGhost.HorizontalAlignment, heldGhost.VerticalAlignment, heldGhost.IsHitTestVisible) = (HorizontalAlignment.Left, VerticalAlignment.Top, false);
            stage.Children.Add(heldGhost);
            Reorder.Hold(true);
            stage.MouseMove += MoveHeld;
            stage.MouseLeftButtonUp += DropHeld;
            stage.LostMouseCapture += LoseHeld;
            Mouse.Capture(stage);
            MoveTo(e.GetPosition(stage));
            e.Handled = true;
        };
    }

    void MoveHeld(object s, MouseEventArgs e) => MoveTo(e.GetPosition(stage));

    void MoveTo(Point p)
    {
        if (heldIcon == null || heldGhost == null) return;
        heldGhost.Margin = new Thickness(p.X - 10, p.Y - 10, -60, -60);
        heldTo = heldAt = null;
        dropMark.Visibility = Visibility.Collapsed;
        Rect Where(FrameworkElement e) => new(e.TranslatePoint(new Point(0, 0), stage), e.TranslatePoint(new Point(e.ActualWidth, e.ActualHeight), stage));
        var row = Where(corner);
        bool near = p.Y > row.Top - 14 && p.Y < row.Bottom + 14;
        double left = Where(day).Left - Where(trayPins).Width, step = TrayStep * cfg.Zoom();
        if (near && p.X > left - 5 && p.X < Where(day).Right)
        {
            int gap = Math.Clamp((int)Math.Round((p.X - left) / step), 0, trayPins.Children.Count), from = trayPins.Children.IndexOf(heldFrom);
            heldTo = from >= 0 && gap > from ? gap - 1 : gap;
            Mark(left + gap * step, row);
        }
        else if (near && p.X >= Where(trayBox).Left - 6 && p.X <= left - 5)
        {
            heldTo = -1;
            var lane = Where(trayLane); // the first one is at its right end
            int over = Math.Max(0, TrayPinned().Count - MostPinned), room = trayIcons.Children.OfType<Button>().Count(b => b.Content is not TextBlock);
            if (trayOpen && p.X < lane.Right + 4 && room > over)
            {
                int gap = Math.Clamp((int)Math.Round((lane.Right - p.X) / step), over, room);
                heldAt = gap - over;
                if (TrayRest().IndexOf(heldIcon) is >= 0 and var was && heldAt > was) heldAt--;
                Mark(lane.Right - gap * step, row);
            }
        }
        heldGhost.Opacity = heldTo == null ? 0.5 : 1;
    }

    void DropHeld(object s, MouseButtonEventArgs e)
    {
        e.Handled = true;
        var (i, to, at, was) = (heldIcon, heldTo, heldAt, heldFrom != null && trayPins.Children.Contains(heldFrom));
        LetHeldGo();
        if (i == null || to == null || to < 0 && !was && at == null) return;
        if (to >= 0 || TrayPinned().Contains(i)) PinTray(i, to < 0 ? null : to);
        if (to < 0 && at is { } there) PlaceTray(i, there);
    }

    void LoseHeld(object s, MouseEventArgs e) { if (e.OriginalSource == stage) LetHeldGo(); }

    bool LetHeldGo()
    {
        if (heldIcon == null) return false;
        stage.MouseMove -= MoveHeld;
        stage.MouseLeftButtonUp -= DropHeld;
        stage.LostMouseCapture -= LoseHeld;
        stage.Children.Remove(heldGhost);
        if (heldFrom != null) heldFrom.Opacity = 1;
        (heldIcon, heldFrom, heldGhost) = (null, null, null);
        dropMark.Visibility = Visibility.Collapsed;
        Reorder.Hold(false);
        if (stage.IsMouseCaptured) stage.ReleaseMouseCapture();
        return true;
    }

    bool trayStale;
    void TrayChanged()
    {
        // Some icons change all the time, so not more than a few times a second, and only when you can see it.
        if (!open || trayStale) return;
        trayStale = true;
        Motion.Soon(() =>
        {
            trayStale = false;
            if (!open || heldIcon != null) return;
            ShowCorner();
            if (trayOpen) FillTray(); else if (TrayAsked(Query.ToLowerInvariant())) Refresh(true);
        }, 250);
    }

    void FillTray()
    {
        var all = TrayBehind();
        // Beside the word "Search", whatever fits. A message or a timer in the same row takes some of that.
        double said = barTools.Children.OfType<FrameworkElement>().Where(e => e.Visibility == Visibility.Visible).Sum(e => e.ActualWidth);
        int fit = Math.Clamp((int)((W - 390 - Math.Max(0, said - 100)) / TrayStep) - trayPins.Children.Count, 2, 12), show = all.Count <= fit ? all.Count : fit - 1;
        trayIcons.Children.Clear();
        if (all.Count > show)
        {
            var t = Text("+" + (all.Count - show), 12, "Text");
            t.FontWeight = FontWeights.Medium;
            trayIcons.Children.Add(Flat(t, $"{all.Count - show} more", () => { box.Text = "tray"; box.CaretIndex = 4; }, TrayStep, 32));
        }
        foreach (var i in all.Take(show).Reverse()) trayIcons.Children.Add(TrayButton(i)); // the first is next to the arrow
        trayLane.BeginAnimation(WidthProperty, null);
        trayLane.Width = trayIcons.Children.Count * TrayStep;
    }

    Button TrayButton(TrayIcon i)
    {
        var (name, says) = TrayWords(i);
        bool twice = false;
        Native.Pt Here() { Native.GetCursorPos(out var p); return p; }
        var b = Flat(TrayPicture(i, 17), says == "" ? name : $"{name}, {says}", () => { Reach(twice ? Tray.DoubleClick(i, Here()) : Tray.Click(i, Here()), name); twice = false; }, TrayStep, 32);
        b.PreviewMouseLeftButtonDown += (_, e) => twice = e.ClickCount == 2;
        Holdable(b, i);
        b.MouseRightButtonUp += (_, e) => { Reach(Tray.Menu(i, Here()), name); e.Handled = true; };
        return b;
    }

    void Reach(bool there, string name) { if (!there) Say($"Windows keeps {name} out of reach. Type taskbar to get to it"); }

    FrameworkElement TrayPicture(TrayIcon i, double size)
    {
        if (i.Picture is not { } p) return Draw(Glyphs.Tiles, size, "Mut");
        bool dark = ((SolidColorBrush)Application.Current.Resources["Bg"]).Color.R < 128;
        var img = new Image { Width = size, Height = size, Source = IconTone.Quiet(p, dark, cfg.OwnIcons) };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        return img;
    }

    void ShowTray(bool on, bool now = false)
    {
        if (on == trayOpen) return;
        trayOpen = on;
        AutomationProperties.SetName(trayArrow, on ? "Close the tray" : "Tray");
        if (on) { HidePeek(); FillTray(); }
        double wide = on ? trayIcons.Children.Count * TrayStep : 0, from = on ? 0 : trayLane.ActualWidth;
        bool smooth = cfg.Animate && !now;
        void Move(IAnimatable what, DependencyProperty p, double a, double b, int ms, int wait = 0)
        {
            what.BeginAnimation(p, null);
            if (!smooth) { ((DependencyObject)what).SetValue(p, b); return; }
            var k = new DoubleAnimationUsingKeyFrames();
            var start = TimeSpan.FromMilliseconds(wait);
            k.KeyFrames.Add(new DiscreteDoubleKeyFrame(a, TimeSpan.Zero));
            k.KeyFrames.Add(new DiscreteDoubleKeyFrame(a, start));
            k.KeyFrames.Add(new EasingDoubleKeyFrame(b, start + TimeSpan.FromMilliseconds(ms), Glide));
            what.BeginAnimation(p, k);
        }
        Move(trayLane, WidthProperty, from, wide, on ? 320 : 260);
        Move(trayTurn, RotateTransform.AngleProperty, on ? 0 : 180, on ? 180 : 0, on ? 320 : 260);
        int n = trayIcons.Children.Count;
        for (int i = 0; i < n; i++)
        {
            var e = trayIcons.Children[i];
            var t = new TranslateTransform();
            e.RenderTransform = t;
            Move(e, OpacityProperty, on ? 0 : 1, on ? 1 : 0, on ? 240 : 130, on ? 30 + (n - 1 - i) * 18 : 0);
            if (on) Move(t, TranslateTransform.XProperty, 14, 0, 260, 30 + (n - 1 - i) * 18);
        }
        Hover(shell.IsMouseOver);
    }

    // ---------- the list ----------
    /// Only the whole word, or it would be in the way of other searches. Before that it's one of the results.
    static bool TrayAsked(string q) => q is "tray" or "tray icons" or "system tray" or "hidden icons" or "menu bar" or "menu bar items";

    Item TrayPage() => new() { Key = "tray", Title = "Tray", Glyph = Glyphs.More, Right = Tray.Icons.Count.ToString(), Verb = "Show", Run = () => { (box.Text, box.CaretIndex) = ("tray", 4); return false; } };

    IEnumerable<Item> TrayItems()
    {
        var pinned = TrayPinned();
        var all = pinned.Select(i => TrayItem(i, pinned.IndexOf(i))).Concat(TrayRest().Select(i => TrayItem(i, -1))).ToList();
        if (pinned.Count == 0) return all;
        all[0].Heading = "By the clock";
        if (all.Count > pinned.Count) all[pinned.Count].Heading = "Behind the arrow";
        return all;
    }

    Item TrayItem(TrayIcon i, int place)
    {
        var (name, says) = TrayWords(i);
        string key = $"{i.Key}:{i.Window}:{i.Id}";
        void Pin() { moved = true; PinTray(i, place >= 0 ? null : TrayPinned().Count); }
        // The app's own menu opens at the mouse. Chosen with the keyboard, it belongs at the row.
        void Own()
        {
            bool mouse = InputManager.Current.MostRecentInputDevice is not KeyboardDevice;
            Motion.Soon(() => { if (open) Reach(Tray.Menu(i, Beside(rows.FirstOrDefault(r => r.Item.Key == key)?.Box, mouse, true)), name); }, 70);
        }
        return new Item
        {
            Key = key, Title = name, Right = says, Picture = () => TrayPicture(i, 19),
            Run = () => { Press(i, name); return false; },
            Pinned = place >= 0, Sorted = place < 0, TogglePin = Pin,
            More = [(place >= 0 ? "Hide from the clock" : "Keep by the clock", Pin), ("Show the app's own menu", Own)]
        };
    }

    /// Dragged in the list, or moved with Ctrl and an arrow key.
    void MoveTrayPin(int from, int to)
    {
        var shown = TrayPinned();
        if (from >= 0 && from < shown.Count && to >= 0 && to < shown.Count) PinTray(shown[from], to);
    }

    /// Where the mouse is, or else the row. Most menus open at the mouse, so for the keyboard it goes there.
    Native.Pt Beside(FrameworkElement? row, bool mouse, bool move)
    {
        Native.GetCursorPos(out var p);
        if (mouse || row == null) return p;
        var at = row.PointToScreen(new Point(row.ActualWidth * 0.6, row.ActualHeight * 0.6));
        p = new() { X = (int)at.X, Y = (int)at.Y };
        if (move) Native.SetCursorPos(p.X, p.Y);
        return p;
    }

    /// One click. When nothing comes to the front, it's probably an app that wants two.
    void Press(TrayIcon i, string name)
    {
        var at = Beside(rows.FirstOrDefault(r => r.Item.Key.EndsWith($":{i.Window}:{i.Id}"))?.Box, false, false);
        if (!Tray.Click(i, at)) { Reach(false, name); return; }
        Motion.Soon(() => { if (open && InFront) Tray.DoubleClick(i, at); }, 450);
    }
}
