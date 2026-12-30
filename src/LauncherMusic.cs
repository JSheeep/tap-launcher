using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Winnow;

/// The bar at rest shows what's going on. Pointing at the music, the line or the battery turns that one thing into its controls.
sealed partial class Launcher
{
    enum Spot { None, Music, Line, Battery }
    Spot pointed;

    readonly DockPanel music = new() { Background = Brushes.Transparent, Height = 46 };
    readonly Grid artSpot = new() { Width = 28, Height = 28, Margin = new Thickness(11, 0, 4, 0), Cursor = Cursors.Hand, Background = Brushes.Transparent };
    readonly Grid musicBox = new() { MinWidth = 175 };
    bool crowded; // so many icons that the music makes do with three buttons
    bool coverOnly; // or even with only its cover. Pointing at that shows the rest beside the bar
    const string MusicPeek = "music:";
    readonly StackPanel musicKeys = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Opacity = 0, IsHitTestVisible = false };
    readonly Border lane = new() { Height = 2, VerticalAlignment = VerticalAlignment.Bottom, Opacity = 0 }, ghost = new() { Height = 2, Width = 0, VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Left, Opacity = 0 };
    readonly Grid seek = new() { Height = 10, VerticalAlignment = VerticalAlignment.Bottom, Background = Brushes.Transparent, Cursor = Cursors.Hand, Visibility = Visibility.Collapsed };
    readonly Border seekTip = new() { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(10, 4, 10, 5), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
    readonly TextBlock seekTime = new() { FontSize = 12, FontWeight = FontWeights.Medium };
    readonly HashSet<string> cantSeek = []; // players that said they could, and then didn't
    Button shuffleKey = null!, repeatKey = null!;
    Path barPlay = null!;
    double? dragged;

    // What was just asked for. Players take a moment to report it back, and showing the old state in between would flicker.
    MediaState? hoped;
    DateTime hopedUntil;

    void BuildMusic()
    {
        miniTitle.HorizontalAlignment = HorizontalAlignment.Right;
        miniTitle.VerticalAlignment = VerticalAlignment.Center;
        miniTitle.IsHitTestVisible = false;
        barPlay = Draw(Glyphs.Play, 16, "Text", 3, true);
        shuffleKey = Toggle(Glyphs.Shuffle, "Shuffle", () => { if (media is { Shuffle: { } on } m) Hope(m with { Shuffle = !on }, d => link.SetShuffle(!on, d)); });
        repeatKey = Toggle(Glyphs.Repeat, "Repeat", () => { if (media is { Repeat: { } now } m) { int next = now switch { 0 => 2, 2 => 1, _ => 0 }; Hope(m with { Repeat = next }, d => link.SetRepeat(next, d)); } });
        foreach (var b in new[]
        {
            shuffleKey, Flat(Draw(Glyphs.Prev, 15, "Text", 2, true), "Previous track", link.Previous), Flat(barPlay, "Play or pause", link.PlayPause),
            Flat(Draw(Glyphs.Next, 15, "Text", 2, true), "Next track", link.Next), repeatKey
        }) { b.Width = 35; musicKeys.Children.Add(b); }

        DockPanel.SetDock(artSpot, Dock.Right);
        artSpot.MouseLeftButtonUp += (_, e) => { if (!BarOnly) return; OpenPlaying(); e.Handled = true; };
        artSpot.MouseEnter += (_, _) => { if (coverOnly && BarOnly) PeekSoon(MusicPeek); };
        artSpot.MouseLeave += (_, _) => { if (coverOnly) PeekAway(); };
        music.Children.Add(artSpot);
        musicBox.Children.Add(miniTitle);
        musicBox.Children.Add(musicKeys);
        music.Children.Add(musicBox);
        music.MouseEnter += (_, _) => Point(Spot.Music);
        music.MouseLeave += (_, _) => Unpoint(Spot.Music);
        barLow.MouseEnter += (_, _) => Point(Spot.Battery);
        barLow.MouseLeave += (_, _) => Unpoint(Spot.Battery);

        lane.SetResourceReference(Border.BackgroundProperty, "Pick");
        ghost.SetResourceReference(Border.BackgroundProperty, "Mut");
        seekTime.SetResourceReference(TextBlock.ForegroundProperty, "Text");
        seekTip.SetResourceReference(Border.BackgroundProperty, "Bg");
        seekTip.SetResourceReference(Border.BorderBrushProperty, "Edge");
        seekTip.Child = seekTime;
        AutomationProperties.SetName(seek, "Song position");
        seek.MouseEnter += (_, e) => { Point(Spot.Line); Aim(e); };
        seek.MouseLeave += (_, _) => { if (dragged == null) Unpoint(Spot.Line); };
        seek.MouseMove += (_, e) => Aim(e);
        seek.MouseLeftButtonDown += (_, e) => { dragged = 0; seek.CaptureMouse(); Aim(e); e.Handled = true; };
        seek.MouseLeftButtonUp += (_, e) =>
        {
            if (dragged is not { } part) return;
            dragged = null;
            seek.ReleaseMouseCapture();
            if (media is { CanSeek: true } m)
            {
                var to = m.Length * part;
                Hope(m with { Position = to, At = DateTime.UtcNow }, d => link.Seek(to, ok => { if (!ok) Dispatcher.BeginInvoke(() => { cantSeek.Add(m.Source); ShowKeys(); }); d(ok); }));
            }
            if (!seek.IsMouseOver) Unpoint(Spot.Line);
            e.Handled = true;
        };
        seek.LostMouseCapture += (_, _) => { if (dragged == null) return; dragged = null; ShowProgress(); if (!seek.IsMouseOver) Unpoint(Spot.Line); };
    }

    /// The title gets what the icons leave free. It's the first thing to go when they need the room.
    void FitMusic(int icons)
    {
        coverOnly = icons > RoomBeside(MusicTight);
        crowded = !coverOnly && icons > RoomBeside(Music);
        musicBox.Visibility = coverOnly ? Visibility.Collapsed : Visibility.Visible;
        musicBox.MinWidth = crowded ? 105 : 175;
        miniTitle.MaxWidth = Math.Clamp(W - 40 * icons - 100, musicBox.MinWidth, 400);
        if (coverOnly || musicKeys.Parent == musicBox) return;
        (musicKeys.Parent as Panel)?.Children.Remove(musicKeys);
        musicKeys.Margin = default;
        musicKeys.HorizontalAlignment = HorizontalAlignment.Right;
        musicBox.Children.Add(musicKeys);
        ShowPointed();
    }

    /// The title, the artist and the buttons, for when the bar only has room for the cover.
    void PeekMusic()
    {
        if (!coverOnly || !cfg.ShowMusic || media is not { } m) { HidePeek(); return; }
        TextBlock Line(string s, string color, double top) { var t = Text(s, 13, color); (t.TextTrimming, t.TextAlignment, t.Margin) = (TextTrimming.CharacterEllipsis, TextAlignment.Center, new Thickness(12, top, 12, 0)); return t; }
        (musicKeys.Parent as Panel)?.Children.Remove(musicKeys);
        musicKeys.BeginAnimation(OpacityProperty, null);
        (musicKeys.Opacity, musicKeys.IsHitTestVisible, musicKeys.HorizontalAlignment, musicKeys.Margin) = (1, true, HorizontalAlignment.Center, new Thickness(0, 4, 0, 2));
        ShowKeys();
        PeekWith(MusicPeek, artSpot, m.Artist == "" ? [Line(m.Title, "Text", 8), musicKeys] : [Line(m.Title, "Text", 8), Line(m.Artist, "Mut", 1), musicKeys]);
    }

    Button Toggle(string glyph, string name, Action click)
    {
        var dot = new Border { Width = 4, Height = 4, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 2) };
        dot.SetResourceReference(Border.BackgroundProperty, "Mark");
        return Flat(new Grid { Width = 28, Height = 36, Children = { Draw(glyph, 16, "Text"), dot } }, name, click);
    }

    /// On: in the cover's color, with a dot under it, so it doesn't depend on seeing the color.
    static void ShowToggle(Button b, string glyph, bool on, string name)
    {
        var g = (Grid)b.Content;
        var icon = (Path)g.Children[0];
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.Data = Geometry.Parse(glyph);
        icon.SetResourceReference(Shape.StrokeProperty, on ? "Mark" : "Text");
        icon.Opacity = on ? 1 : 0.66;
        g.Children[1].Visibility = on ? Visibility.Visible : Visibility.Hidden;
        if (AutomationProperties.GetName(b) != name) AutomationProperties.SetName(b, name);
    }

    void ShowKeys()
    {
        if (media is not { } m) return;
        barPlay.Data = Geometry.Parse(m.Playing ? Glyphs.Pause : Glyphs.Play);
        miniTitle.Paint = m.Playing ? "Text" : "Mut"; // there's no button to tell by until you point at it
        shuffleKey.Visibility = m.Shuffle != null && !crowded ? Visibility.Visible : Visibility.Collapsed;
        repeatKey.Visibility = m.Repeat != null && !crowded ? Visibility.Visible : Visibility.Collapsed;
        ShowToggle(shuffleKey, Glyphs.Shuffle, m.Shuffle == true, m.Shuffle == true ? "Shuffle is on" : "Shuffle");
        ShowToggle(repeatKey, m.Repeat == 1 ? Glyphs.RepeatOne : Glyphs.Repeat, m.Repeat > 0, m.Repeat switch { 1 => "Repeating this song", 2 => "Repeating everything", _ => "Repeat" });
        seek.Visibility = BarOnly && cfg.ShowMusic && m.CanSeek && !cantSeek.Contains(m.Source) ? Visibility.Visible : Visibility.Collapsed;
        if (seek.Visibility != Visibility.Visible) Unpoint(Spot.Line);
    }

    /// Shows it right away, asks the player, and goes back to what the player says if it doesn't go along.
    void Hope(MediaState m, Action<Action<bool>> ask)
    {
        (hoped, hopedUntil) = (m, DateTime.UtcNow.AddSeconds(2.5));
        media = m;
        ShowKeys();
        ShowProgress();
        ask(ok => { if (!ok) Dispatcher.BeginInvoke(() => { if (ReferenceEquals(hoped, m)) hoped = null; }); });
    }

    MediaState? Settled(MediaState? m)
    {
        if (m == null || hoped is not { } h || DateTime.UtcNow > hopedUntil || h.Title != m.Title || h.Source != m.Source) { hoped = null; return m; }
        return m with { Shuffle = m.Shuffle == null ? null : h.Shuffle, Repeat = m.Repeat == null ? null : h.Repeat, Position = h.Position, At = h.At };
    }

    // ---------- pointing ----------
    void Point(Spot p) { if (pointed == p || !BarOnly) return; pointed = p; ShowPointed(); }
    void Unpoint(Spot p) { if (pointed != p) return; pointed = Spot.None; ShowPointed(); }

    void Ease(UIElement on, DependencyProperty what, double to, int ms = 140)
    {
        if (cfg.Animate && open) on.BeginAnimation(what, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        else { on.BeginAnimation(what, null); on.SetValue(what, to); }
    }

    void ShowPointed()
    {
        bool keys = pointed == Spot.Music, line = pointed == Spot.Line;
        Ease(miniTitle, OpacityProperty, keys ? 0 : 1);
        if (!coverOnly) { Ease(musicKeys, OpacityProperty, keys ? 1 : 0); musicKeys.IsHitTestVisible = keys; }
        foreach (var b in new[] { progress, lane, ghost }) Ease(b, HeightProperty, line ? 5 : 2, 110);
        Ease(lane, OpacityProperty, line ? 1 : 0, 110);
        Ease(ghost, OpacityProperty, line ? 0.45 : 0, 110);
        seekTip.Visibility = line ? Visibility.Visible : Visibility.Collapsed;
        ShowLow();
        Hover(shell.IsMouseOver);
    }

    /// The battery only says which device and how much when you point at it.
    void ShowLow()
    {
        bool words = pointed == Spot.Battery;
        barLowText.Child.Measure(new Size(double.PositiveInfinity, 30));
        double wide = words ? Math.Ceiling(barLowText.Child.DesiredSize.Width) : 0;
        if (barLowText.Tag is double was && was == wide) return;
        barLowText.Tag = wide;
        Ease(barLowText, WidthProperty, wide, 160);
        Ease(barLowText, OpacityProperty, words ? 1 : 0);
    }

    // ---------- the line ----------
    void Aim(MouseEventArgs e)
    {
        if (media is not { } m || seek.ActualWidth < 1) return;
        double part = Math.Clamp(e.GetPosition(seek).X / seek.ActualWidth, 0, 1);
        if (dragged != null) { dragged = part; ShowProgress(); }
        ghost.Width = (Width - 2) * part;
        static string Clock(TimeSpan t) => t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");
        seekTime.Text = $"{Clock(m.Length * part)} of {Clock(m.Length)}";
        seekTip.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var at = shell.TranslatePoint(new Point(shell.ActualWidth * part, shell.ActualHeight), stage);
        double half = seekTip.DesiredSize.Width / 2;
        seekTip.Margin = new Thickness(Math.Clamp(at.X - half, 0, Math.Max(0, stage.ActualWidth - half * 2)), at.Y + 9, 0, 0);
    }

    void ShowProgress()
    {
        if (progress.Visibility != Visibility.Visible || media is not { } m) return;
        var at = m.Position + (m.Playing ? DateTime.UtcNow - m.At : TimeSpan.Zero);
        progress.Width = m.Length.TotalSeconds < 1 ? 0 : (Width - 2) * Math.Clamp(dragged ?? at / m.Length, 0, 1);
    }
}
