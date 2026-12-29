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
    readonly StackPanel corner = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 0, 0, 0), Visibility = Visibility.Collapsed };
    readonly Canvas trayLane = new() { Height = 36, Width = 0, ClipToBounds = true, Background = Brushes.Transparent };
    readonly StackPanel trayIcons = new() { Orientation = Orientation.Horizontal };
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
        trayArrow.Margin = new Thickness(0, 0, 6, 0);
        day = Text("", 13, "Mut");
        day.Margin = new Thickness(0, 0, 8, 0);
        clock.FontWeight = FontWeights.Medium;
        clock.SetResourceReference(TextBlock.ForegroundProperty, "Text");
        Canvas.SetRight(trayIcons, 0);
        trayLane.Children.Add(trayIcons);
        foreach (var e in new UIElement[] { trayLane, trayArrow, day, clock }) corner.Children.Add(e);
        PreviewMouseDown += (_, _) => { if (trayOpen && !trayLane.IsMouseOver && !trayArrow.IsMouseOver) ShowTray(false); };
        Tray.Changed += () => Dispatcher.BeginInvoke(TrayChanged);
    }

    void ShowCorner()
    {
        clock.Text = DateTime.Now.ToShortTimeString();
        day.Text = DateTime.Now.ToString("ddd, MMM d");
        bool on = cfg.AsTaskbar && view == Home && box.Text == "" && !(BarOnly && cfg.OneLine);
        corner.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        trayArrow.Visibility = Tray.Icons.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (trayOpen && (!on || trayArrow.Visibility != Visibility.Visible)) ShowTray(false, true);
    }

    /// The ones you use come first, then the rest by name. They don't trade places every time you click one.
    List<TrayIcon> TrayOrder() => Tray.Icons.OrderByDescending(i => cfg.Uses.GetValueOrDefault(i.Key) > 1).ThenBy(i => i.Words().name, StringComparer.CurrentCultureIgnoreCase).ToList();

    bool trayStale;
    void TrayChanged()
    {
        // Some icons change all the time, so not more than a few times a second, and only when you can see it.
        if (!open || trayStale) return;
        trayStale = true;
        Motion.Soon(() =>
        {
            trayStale = false;
            if (!open) return;
            ShowCorner();
            if (trayOpen) FillTray(); else if (TrayAsked(Query.ToLowerInvariant())) Refresh(true);
        }, 250);
    }

    void FillTray()
    {
        var all = TrayOrder();
        // Beside the word "Search", whatever fits.
        int fit = Math.Clamp((int)((W - 390) / TrayStep), 3, 12), show = all.Count <= fit ? all.Count : fit - 1;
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
        var (name, says) = i.Words();
        bool twice = false;
        Native.Pt Here() { Native.GetCursorPos(out var p); return p; }
        var b = Flat(TrayPicture(i, 17), says == "" ? name : $"{name}, {says}", () => { Count(i.Key); Reach(twice ? Tray.DoubleClick(i, Here()) : Tray.Click(i, Here()), name); twice = false; }, TrayStep, 32);
        b.PreviewMouseLeftButtonDown += (_, e) => twice = e.ClickCount == 2;
        b.MouseRightButtonUp += (_, e) => { Count(i.Key); Reach(Tray.Menu(i, Here()), name); e.Handled = true; };
        return b;
    }

    void Reach(bool there, string name) { if (!there) Say($"Windows keeps {name} out of reach. Type taskbar to get to it"); }

    FrameworkElement TrayPicture(TrayIcon i, double size)
    {
        if (i.Picture is not { } p) return Draw(Glyphs.Tiles, size, "Mut");
        bool dark = ((SolidColorBrush)Application.Current.Resources["Bg"]).Color.R < 128;
        var img = new Image { Width = size, Height = size, Source = IconTone.Quiet(p, dark, cfg.AppIcons == 3) };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        return img;
    }

    void ShowTray(bool on, bool now = false)
    {
        if (on == trayOpen) return;
        trayOpen = on;
        AutomationProperties.SetName(trayArrow, on ? "Close the tray" : "Tray");
        if (on) { HidePeek(); CloseFolder(); FillTray(); }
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

    IEnumerable<Item> TrayItems() => TrayOrder().Select(i =>
    {
        var (name, says) = i.Words();
        return new Item
        {
            Key = $"{i.Key}:{i.Window}:{i.Id}", Title = name, Right = says.Length > 46 ? says[..45].TrimEnd() + "…" : says, Picture = () => TrayPicture(i, 19),
            Menu = (row, mouse) => { Count(i.Key); Reach(Tray.Menu(i, Beside(row, mouse, true)), name); },
            Run = () => { Count(i.Key); Press(i, name); return false; }
        };
    });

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
