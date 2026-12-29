using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Winnow;

/// Drag one of a run of equal-sized things to a new place among them. The others step aside as it passes.
/// A press that doesn't travel is still an ordinary click.
sealed class Reorder
{
    /// One drag at a time. While it's going on, nothing should redraw the things being dragged.
    public static bool Busy { get; private set; }
    /// For another kind of drag that needs the same.
    public static void Hold(bool on) => Busy = on;
    static Reorder? current;
    public static bool Cancel() { if (current == null) return false; current.End(false); return true; }

    readonly FrameworkElement item, area;
    readonly List<FrameworkElement> all;
    readonly bool down, animate;
    readonly Action<int, int> moved;
    readonly Action ended;
    readonly FrameworkElement? folder; // right after the last one. Dropping something there puts it in
    readonly Action<int>? into;
    bool inside;
    readonly Point from;
    readonly double step;
    readonly int start;
    int at;

    /// peers: every item that can trade places with this one, in order, asked for when a drag starts.
    public static void Attach(FrameworkElement item, FrameworkElement area, Func<List<FrameworkElement>> peers, bool down, Func<bool> animate, Action<int, int> moved, Action ended, Func<FrameworkElement?>? folder = null, Action<int>? into = null)
    {
        Point? press = null;
        item.PreviewMouseLeftButtonDown += (_, e) => press = e.GetPosition(area);
        item.PreviewMouseLeftButtonUp += (_, _) => press = null;
        item.PreviewMouseMove += (_, e) =>
        {
            if (press is not { } p || Busy) return;
            if (e.LeftButton != MouseButtonState.Pressed) { press = null; return; }
            var now = e.GetPosition(area);
            if (Math.Abs(down ? now.Y - p.Y : now.X - p.X) < 6) return;
            press = null;
            var all = peers();
            if (all.Count < 2 || !all.Contains(item)) return;
            current = new Reorder(item, area, all, down, animate(), p, moved, ended, folder?.Invoke(), into);
            e.Handled = true;
        };
    }

    Reorder(FrameworkElement item, FrameworkElement area, List<FrameworkElement> all, bool down, bool animate, Point from, Action<int, int> moved, Action ended, FrameworkElement? folder, Action<int>? into)
    {
        (this.folder, this.into) = (folder, into);
        (this.item, this.area, this.all, this.down, this.animate, this.from, this.moved, this.ended) = (item, area, all, down, animate, from, moved, ended);
        start = at = all.IndexOf(item);
        step = down ? item.ActualHeight : item.ActualWidth;
        Busy = true;
        foreach (var e in all) e.RenderTransform = new TranslateTransform();
        Panel.SetZIndex(item, 1);
        area.MouseMove += Move;
        area.MouseLeftButtonUp += Up;
        area.LostMouseCapture += Lost;
        Mouse.Capture(area); // also takes it from the button, so letting go doesn't count as a click
    }

    void Move(object s, MouseEventArgs e)
    {
        var p = e.GetPosition(area);
        double by = Math.Clamp(down ? p.Y - from.Y : p.X - from.X, -start * step, (all.Count - 1 - start + (folder != null ? 1 : 0)) * step);
        Shift(item, by, false);
        bool over = folder != null && by > (all.Count - 1 - start + 0.5) * step;
        if (over != inside)
        {
            inside = over;
            folder!.RenderTransformOrigin = new Point(0.5, 0.5);
            folder.RenderTransform = over ? new ScaleTransform(1.16, 1.16) : Transform.Identity;
            item.Opacity = over ? 0.75 : 1;
        }
        int to = Math.Clamp(start + (int)Math.Round(by / step), 0, all.Count - 1);
        if (to == at) return;
        at = to;
        for (int i = 0; i < all.Count; i++)
            if (i != start) Shift(all[i], i > start && i <= at ? -step : i < start && i >= at ? step : 0, animate);
    }

    void Shift(FrameworkElement e, double by, bool smoothly)
    {
        var t = (TranslateTransform)e.RenderTransform;
        var way = down ? TranslateTransform.YProperty : TranslateTransform.XProperty;
        if (smoothly) t.BeginAnimation(way, new DoubleAnimation(by, TimeSpan.FromMilliseconds(130)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        else { t.BeginAnimation(way, null); t.SetValue(way, by); }
    }

    void Up(object s, MouseButtonEventArgs e) { e.Handled = true; End(true); }
    void Lost(object s, MouseEventArgs e) { if (e.OriginalSource == area) End(false); }

    void End(bool keep)
    {
        if (current != this) return;
        current = null;
        Busy = false;
        area.MouseMove -= Move;
        area.MouseLeftButtonUp -= Up;
        area.LostMouseCapture -= Lost;
        if (area.IsMouseCaptured) area.ReleaseMouseCapture();
        Panel.SetZIndex(item, 0);
        foreach (var e in all) e.RenderTransform = Transform.Identity;
        item.Opacity = 1;
        if (folder != null) folder.RenderTransform = Transform.Identity;
        if (keep && inside) into?.Invoke(start);
        else if (keep && at != start) moved(start, at);
        ended();
    }
}
