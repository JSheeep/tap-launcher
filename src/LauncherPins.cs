using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Winnow;

/// Pins: as many as you like. The bar shows up to five, and what's open. The rest is in a folder after them, and you decide which.
sealed partial class Launcher
{
    const string MorePins = "More pins";
    const int Places = 6; // five and the folder, so there's room for what's open

    List<AppEntry> Pinned() => (cfg.Pins ?? []).Select(id => apps.FirstOrDefault(a => a.Id == id)).OfType<AppEntry>().ToList();
    List<AppEntry> Front() => Split().front;
    List<AppEntry> Rest() => Split().rest;
    int Index(AppEntry a) => Pinned().FindIndex(p => p.Id == a.Id);

    readonly Border dropMark = new() { Width = 3, CornerRadius = new CornerRadius(1.5), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
    /// Where the pins are. It's as wide as the ones on show, and with the folder open the rest follows them in, from the right.
    readonly Canvas runway = new() { Height = 46, Background = Brushes.Transparent };
    int iconsInBar;
    List<AppEntry> strip = []; // the apps in it, in order
    const double Step = 40;
    int fronts, slid; // how many are on show when it's closed, and how many have gone out on the left
    int slides; // counts them, to know whether another one has started since
    Button? tile;
    UIElement? tileApps;
    Grid? tileSign;
    bool folderOpen;

    void BuildFolder()
    {
        dropMark.SetResourceReference(Border.BackgroundProperty, "Mark");
        stage.Children.Add(dropMark);
        Panel.SetZIndex(dropMark, 5); // above what's being dragged
        nudge.Tick += (_, _) => { nudge.Stop(); if (drifting != null) Follow(over); };
        // A press anywhere else puts it away. The tile does that itself.
        PreviewMouseDown += (_, e) => { if (folderOpen && !runway.IsMouseOver && tile?.IsMouseOver != true) CloseFolder(); };
        pinIcons.MouseWheel += (_, e) =>
        {
            if (!folderOpen) return;
            Slide(Math.Clamp(slid + (e.Delta > 0 ? -1 : 1), Math.Min(fronts, strip.Count - fronts), strip.Count - fronts), 200);
            e.Handled = true;
        };
    }

    /// Four of the apps inside, small.
    FrameworkElement FolderIcon(double size)
    {
        double each = Math.Round(size * 0.37);
        int some = Rest().Count;
        var four = new UniformGrid { Columns = Math.Min(some, 2), Rows = some > 2 ? 2 : 1, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        foreach (var a in Rest().Take(4))
        {
            var small = new Border { Width = each, Height = each, Margin = new Thickness(1), Child = new Viewbox { Child = FileIcon(AppItem(a)) } };
            four.Children.Add(small);
        }
        var b = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size * 0.28), Child = four, VerticalAlignment = VerticalAlignment.Center };
        b.SetResourceReference(Border.BackgroundProperty, "Pick");
        return b;
    }

    Button FolderTile()
    {
        var rest = Rest();
        var dot = new Border { Width = 4, Height = 4, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Visibility = rest.Any(Running) && !folderOpen ? Visibility.Visible : Visibility.Hidden };
        dot.SetResourceReference(Border.BackgroundProperty, "Text");
        dot.Opacity = 0.8;
        var face = (Border)FolderIcon(32);
        tileApps = face.Child;
        face.Child = null;
        tileSign = new Grid();
        face.Child = new Grid { Children = { tileApps, tileSign } };
        foreach (var e in new[] { tileApps, tileSign }) (e.RenderTransformOrigin, e.RenderTransform) = (new Point(0.5, 0.5), new ScaleTransform());
        tile = Flat(new Grid { Width = 32, Height = 44, Children = { face, rest.Any(a => Wants.Any(Of(a))) && !folderOpen ? Mark() : dot } }, MorePins, () =>
        {
            if (!folderOpen) OpenFolder();
            else if (slid < strip.Count - fronts) Slide(Math.Min(strip.Count - fronts, slid + Math.Max(1, fronts)), 320); // there's more than fits
            else CloseFolder();
        }, 40, 46);
        HoldOver(tile, "Hold to open " + MorePins, () => { LetGo(); if (!folderOpen) OpenFolder(); });
        ShowSign(false);
        return tile;
    }

    /// The tile shows what's inside, then how many more there are, then an arrow to close it.
    void ShowSign(bool smoothly)
    {
        if (tile == null || tileApps == null || tileSign == null) return;
        int more = folderOpen ? strip.Count - fronts - slid : 0;
        if (folderOpen)
        {
            tileSign.Children.Clear();
            tileSign.Children.Add(more > 0 ? Text("+" + more, 12, "Text") : Draw("M9 5l7 7-7 7", 15, "Text"));
            var sign = (FrameworkElement)tileSign.Children[0];
            (sign.HorizontalAlignment, sign.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
            if (sign is TextBlock t) t.FontWeight = FontWeights.Medium;
        }
        AutomationProperties.SetName(tile, !folderOpen ? $"{MorePins}, {Rest().Count} apps" : more > 0 ? $"{more} more" : "Close " + MorePins);
        foreach (var (e, on) in new[] { (tileApps, !folderOpen), (tileSign, folderOpen) })
        {
            var size = (ScaleTransform)e.RenderTransform;
            if (smoothly) Ease(e, OpacityProperty, on ? 1 : 0, 140); else { e.BeginAnimation(OpacityProperty, null); e.Opacity = on ? 1 : 0; }
            foreach (var way in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
            {
                size.BeginAnimation(way, null);
                if (smoothly && cfg.Animate) size.BeginAnimation(way, new DoubleAnimation(on ? 0.6 : 1, on ? 1 : 0.6, TimeSpan.FromMilliseconds(220)) { EasingFunction = Glide });
                else size.SetValue(way, on ? 1.0 : 0.6);
            }
        }
    }

    readonly HashSet<FrameworkElement> pinButtons = [];
    List<FrameworkElement> PinButtons() => runway.Children.OfType<FrameworkElement>().Where(pinButtons.Contains).ToList();

    bool Running(AppEntry a) => windows.Any(w => OpenWindows.Belongs(w, a));

    /// Puts the pins in their places, without moving anything. With the folder open, the rest is there too.
    void FillRunway(List<AppEntry> front, List<AppEntry> rest)
    {
        slides++;
        if (rest.Count == 0) folderOpen = false;
        fronts = front.Count;
        if (folderOpen) fronts = Math.Max(fronts, Math.Min(Math.Min(rest.Count, Places - 1), RoomBeside(MusicTight) - 1 - Opened().Count)); // with few pins before it, the folder takes some room of its own
        strip = folderOpen ? [.. front, .. rest] : front;
        slid = folderOpen ? Math.Clamp(slid, 0, strip.Count - fronts) : 0;
        miniTitle.MaxWidth = Math.Clamp(W - 40 * (iconsInBar + fronts - front.Count) - 100, musicBox.MinWidth, 400);
        runway.Children.Clear();
        pinButtons.Clear();
        for (int i = 0; i < strip.Count; i++)
        {
            var b = PinIcon(strip[i]);
            Canvas.SetLeft(b, i * Step);
            b.RenderTransform = new TranslateTransform(-slid * Step, 0);
            runway.Children.Add(b);
        }
        runway.Width = fronts * Step;
        Edges(folderOpen);
    }

    /// While it's open or moving, what leaves on either side fades out. At rest an icon has to be able to leave, to be dragged onto the folder.
    void Edges(bool on)
    {
        runway.ClipToBounds = on;
        double w = Math.Max(1, runway.Width), f = Math.Min(0.5, 5 / w);
        runway.OpacityMask = on ? new LinearGradientBrush([new(Colors.Transparent, 0), new(Colors.Black, f), new(Colors.Black, 1 - f), new(Colors.Transparent, 1)]) { MappingMode = BrushMappingMode.Absolute, StartPoint = new(0, 0), EndPoint = new(w, 0) } : null;
    }

    static readonly PowerEase Glide = new() { Power = 3.6, EasingMode = EasingMode.EaseOut };

    /// Moves the row until this many are out on the left. Each icon starts a little after the one before it.
    void Slide(int to, int ms, int after = 0)
    {
        bool back = to < slid;
        slid = to;
        slides++;
        for (int i = 0; i < runway.Children.Count; i++)
        {
            var t = (TranslateTransform)runway.Children[i].RenderTransform;
            double x = -to * Step;
            if (!cfg.Animate) { t.BeginAnimation(TranslateTransform.XProperty, null); t.X = x; continue; }
            var wait = TimeSpan.FromMilliseconds(after * Math.Min(12, back ? Math.Max(0, fronts - i) : i));
            var move = new DoubleAnimationUsingKeyFrames();
            move.KeyFrames.Add(new DiscreteDoubleKeyFrame(t.X, TimeSpan.Zero));
            move.KeyFrames.Add(new DiscreteDoubleKeyFrame(t.X, wait));
            move.KeyFrames.Add(new EasingDoubleKeyFrame(x, wait + TimeSpan.FromMilliseconds(ms), Glide));
            t.BeginAnimation(TranslateTransform.XProperty, move);
        }
        ShowSign(false);
    }

    void OpenFolder()
    {
        HidePeek();
        var (front, rest) = Split();
        if (tile == null || rest.Count == 0) return;
        (folderOpen, slid) = (true, 0);
        FillRunway(front, rest);
        Slide(Math.Min(strip.Count - fronts, Math.Max(1, front.Count)), 360, 7);
        ShowSign(true);
    }

    void CloseFolder(bool now = false)
    {
        if (!folderOpen) return;
        folderOpen = false;
        DropGhost();
        if (now || !cfg.Animate) { var (front, rest) = Split(); FillRunway(front, rest); ShowSign(false); return; }
        Slide(0, 300, 7);
        ShowSign(true);
        int mine = slides;
        Motion.Soon(() => { if (slides == mine && BarOnly) { var (front, rest) = Split(); FillRunway(front, rest); } }, 400);
    }

    /// With the folder open, any of them can be picked up and put down anywhere in the row. An open app can be picked up to pin it.
    void Carriable(Button b, AppEntry a, Item item)
    {
        Point? press = null;
        b.PreviewMouseLeftButtonDown += (_, e) => press = e.GetPosition(stage);
        b.PreviewMouseLeftButtonUp += (_, _) => press = null;
        b.PreviewMouseMove += (_, e) =>
        {
            if (press is not { } p || drifting != null) return;
            if (e.LeftButton != MouseButtonState.Pressed) { press = null; return; }
            var now = e.GetPosition(stage);
            if ((now - p).Length < 6) return;
            press = null;
            PickUp(a, b, item, now);
            e.Handled = true;
        };
    }

    // ---------- dragging out of the folder, or around in it ----------
    FrameworkElement? drifting, lifted;
    string carried = "";
    int? landing; // its new place among all pins
    const int InFolder = -1; // or in the folder

    void PickUp(AppEntry a, FrameworkElement from, Item item, Point at)
    {
        HidePeek();
        (carried, lifted, landing, hovering) = (a.Id, from, null, 0);
        from.Opacity = 0.3;
        drifting = FileIcon(item, 34);
        drifting.HorizontalAlignment = HorizontalAlignment.Left;
        drifting.VerticalAlignment = VerticalAlignment.Top;
        drifting.IsHitTestVisible = false;
        stage.Children.Add(drifting);
        Reorder.Hold(true);
        stage.MouseMove += Carry;
        stage.MouseLeftButtonUp += PutDown;
        stage.LostMouseCapture += LetGo;
        Mouse.Capture(stage);
        Follow(at);
    }

    void Carry(object s, MouseEventArgs e) => Follow(e.GetPosition(stage));

    readonly DispatcherTimer nudge = new() { Interval = TimeSpan.FromMilliseconds(280) };
    Point over; // where the mouse is

    void Follow(Point p)
    {
        if (drifting == null) return;
        over = p;
        drifting.Margin = new Thickness(p.X - 17, p.Y - 17, -60, -60);
        landing = null;
        dropMark.Visibility = Visibility.Collapsed;
        Rect Where(FrameworkElement e) => new(e.TranslatePoint(new Point(0, 0), stage), e.TranslatePoint(new Point(e.ActualWidth, e.ActualHeight), stage));
        var row = Where(runway);
        if (!Where(dock).Contains(p) || fronts == 0) return;
        double wide = row.Width / fronts, x = (p.X - row.Left) / wide;
        if (strip.All(a => a.Id != carried))
        {
            // An open app from after the line. Onto the folder puts it in there, anywhere else before the line pins it at the mark.
            bool on = tile != null && Where(tile).Contains(p);
            if (tile != null) (tile.RenderTransformOrigin, tile.RenderTransform) = (new Point(0.5, 0.5), on ? new ScaleTransform(1.16, 1.16) : Transform.Identity);
            if (on) { landing = InFolder; return; }
            if (p.X > row.Right + 8) return;
            int spot = Math.Clamp((int)Math.Round(x), 0, fronts);
            landing = spot < fronts ? Index(strip[spot]) : Index(strip[^1]) + 1;
            Mark(row.Left + spot * wide, row);
            return;
        }
        // Near either end the row moves along, one at a time.
        int go = x < 0.4 ? -1 : x > fronts - 0.4 && x < fronts + 1 ? 1 : 0;
        if (go != 0 && slid + go >= 0 && slid + go <= strip.Count - fronts)
        {
            if (!nudge.IsEnabled)
            {
                if (hovering == go) Slide(slid + go, 220);
                hovering = go;
                nudge.Start();
            }
        }
        else hovering = 0;
        int gap = Math.Clamp((int)Math.Round(x) + slid, slid, Math.Min(strip.Count, slid + fronts)), from = strip.FindIndex(a => a.Id == carried);
        if (from < 0) return;
        landing = Index(strip[gap > from ? gap - 1 : gap]);
        Mark(row.Left + (gap - slid) * wide, row);
    }
    int hovering; // at which end the mouse already was

    void Mark(double x, Rect beside)
    {
        dropMark.Height = beside.Height * 0.62;
        dropMark.Margin = new Thickness(x - 1.5, beside.Top + beside.Height * 0.19, 0, 0);
        dropMark.Visibility = Visibility.Visible;
    }

    void PutDown(object s, MouseButtonEventArgs e)
    {
        e.Handled = true;
        var (id, to) = (carried, landing);
        DropGhost();
        if (to is not { } place) return;
        if (strip.Any(a => a.Id == id)) { Place(id, place); Render(false); }
        else if (apps.FirstOrDefault(a => a.Id == id) is { } app) PinApp(id, app.Name, place);
    }

    void LetGo(object s, MouseEventArgs e) { if (e.OriginalSource == stage) DropGhost(); }

    bool DropGhost()
    {
        if (drifting == null) return false;
        stage.MouseMove -= Carry;
        stage.MouseLeftButtonUp -= PutDown;
        stage.LostMouseCapture -= LetGo;
        nudge.Stop();
        stage.Children.Remove(drifting);
        drifting = null;
        if (tile != null) tile.RenderTransform = Transform.Identity;
        if (lifted != null) lifted.Opacity = 1;
        lifted = null;
        dropMark.Visibility = Visibility.Collapsed;
        Reorder.Hold(false);
        if (stage.IsMouseCaptured) stage.ReleaseMouseCapture();
        return true;
    }

    // ---------- order ----------
    /// Moves a pin to another place among them all, which can take it into the folder or out of it. Going in leaves the bar one shorter.
    /// Coming out, the last one in the bar makes way when there are five already.
    /// Pins for apps that aren't installed right now keep their place at the end.
    void Place(string id, int to, bool? bar = null)
    {
        var known = Pinned().Select(a => a.Id).ToList();
        if (cfg.Pins == null || !known.Contains(id)) return;
        var front = InBar();
        int n = front.Count, total = known.Count;
        bool was = front.Any(a => a.Id == id), will = bar ?? to < n;
        if (was && !will) { if (n < 2) { Say("The bar keeps at least one pin"); return; } n--; }
        else if (!was && will) n = total <= Places && total - n == 1 ? total : Math.Min(n + 1, Places - 1);
        known.Remove(id);
        known.Insert(will ? Math.Clamp(to, 0, n - 1) : Math.Clamp(to, n, total - 1), id);
        cfg.Pins = [.. known, .. cfg.Pins.Where(p => !known.Contains(p))];
        cfg.BarPins = n < total ? n : null;
        cfg.Save();
    }

    /// The folder stays as it is, so one fewer in the bar.
    void Unpin(string id)
    {
        var front = InBar();
        int total = Pinned().Count, n = front.Any(a => a.Id == id) ? front.Count - 1 : front.Count;
        if (cfg.Pins?.Remove(id) != true) return;
        if (front.Count < total) cfg.BarPins = Math.Max(1, n) < Pinned().Count ? Math.Max(1, n) : null;
        cfg.Save();
    }

    /// Among the ones on show: in the bar, in the list, or on the page with the rest.
    void DropPin(int from, int to)
    {
        var shown = view == MorePins ? Rest() : Front();
        if (from < shown.Count && to < shown.Count) Place(shown[from].Id, Index(shown[to]));
    }

    /// Dropped on the folder. It goes first in there, where you'll see it.
    void IntoFolder(int from) { var front = Front(); if (from < front.Count) Place(front[from].Id, 0, false); }

    void MovePin(string id, int by)
    {
        // Past the next one you can see. Pins in between that are elsewhere, like in the folder, would make it look as if nothing happened.
        var shown = view == MorePins ? Rest() : Front();
        int i = Pinned().FindIndex(a => a.Id == id), at = shown.FindIndex(a => a.Id == id), to = at >= 0 && at + by >= 0 && at + by < shown.Count ? Index(shown[at + by]) : i + by;
        if (i < 0 || to < 0 || to >= Pinned().Count) return;
        moved = true;
        Place(id, to);
        Render(false);
    }

    /// A new pin joins the bar while there's room, and so does one that's open, since that's where you see it. Otherwise it's last in the folder.
    void PinApp(string id, string name, int? to = null)
    {
        var before = InBar();
        bool folder = Pinned().Count > before.Count;
        if (!(cfg.Pins ??= []).Contains(id)) cfg.Pins.Add(id); // ones for apps that can't be found right now stay, in case they come back
        cfg.Save();
        if (to == InFolder) Place(id, 0, false);
        else if (to != null || cfg.AsTaskbar && Pinned().Any(a => a.Id == id && Running(a)) || folder && before.Count < Places - 1) Place(id, to ?? Places, true);
        var now = InBar();
        var gone = before.Where(a => a.Id != id && !now.Contains(a)).ToList();
        Render(false);
        Say("Pinned " + name + (now.All(a => a.Id != id) ? $", under {MorePins}" : gone.Count > 0 ? $", {string.Join(" and ", gone.Select(a => a.Name))} {(gone.Count > 1 ? "are" : "is")} under {MorePins}" : ""));
    }

    void PinEntries(List<Entry> e, string id, string name)
    {
        var pins = cfg.Pins ??= [];
        if (!pins.Contains(id))
        {
            e.Add(("Pin", false, () => PinApp(id, name)));
            return;
        }
        var (front, rest) = (Front(), Rest());
        int place = front.FindIndex(p => p.Id == id), inside = rest.FindIndex(p => p.Id == id);
        bool shown = Query == "" && view is Home or MorePins;
        if (shown && inside >= 0) e.Add(("Move to the bar", false, () => { Place(id, Places, true); Render(false); }));
        if (shown && (place > 0 || view == MorePins && inside > 0)) e.Add((BarOnly ? "Move left" : "Move up", false, () => MovePin(id, -1)));
        if (shown && (place >= 0 && place < front.Count - 1 || view == MorePins && inside >= 0 && inside < rest.Count - 1)) e.Add((BarOnly ? "Move right" : "Move down", false, () => MovePin(id, 1)));
        if (shown && place >= 0 && front.Count > 1) e.Add(("Move to More pins", false, () => { IntoFolder(place); Render(false); }));
        e.Add(("Unpin", false, () => { Unpin(id); Render(false); Say("Unpinned " + name); }));
    }
}
