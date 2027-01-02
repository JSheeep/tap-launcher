using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Winnow;

/// The one card that everything at the bottom of the screen shares: short messages, notifications, apps that want you, timers and downloads.
/// It floats a little above the edge, never takes the keyboard, and is as wide as its widest line.
sealed class Shelf : Window
{
    const double Gap = 14, Room = 30; // above the edge, and what the shadow needs around it
    static readonly List<Line> all = [];
    static Shelf? now;
    readonly StackPanel stack = new();
    readonly Border card, under;
    readonly TranslateTransform way = new();
    readonly Grid whole;

    /// Messages on top, and what waits for an answer at the bottom, where the mouse gets to it first.
    public enum Kind { Message, Progress, Call, Ask }

    public sealed class Line
    {
        public required Kind Of;
        public required FrameworkElement Face;
        public int Stay;              // milliseconds, 0 is until it's taken away
        public Func<bool>? Over;      // it makes way by itself when this says so
        public Action<bool>? Point;   // the mouse came over it, or left
        public Action? Gone;
        internal long left;
        internal bool over;
        internal Border? row; // kept, or the mouse would seem to come in again with every change
        public bool Shown => all.Contains(this);
    }

    /// Where its card starts, in Windows' pixels, or nothing when there's none.
    public static Point? Above => now is { } s && all.Count > 0 && PresentationSource.FromVisual(s.card) != null ? s.card.PointToScreen(new Point(s.card.ActualWidth / 2, 0)) : null;

    public static bool Any(Kind k) => all.Any(l => l.Of == k);

    public static void Put(Line l)
    {
        bool first = all.Count == 0;
        l.left = l.Stay;
        int at = all.FindLastIndex(o => o.Of <= l.Of) + 1;
        all.Insert(at, l);
        now ??= new Shelf();
        now.Fill();
        if (first) { now.Show(); now.Slide(true); }
        else if (SystemParameters.ClientAreaAnimation) l.Face.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
    }

    public static void Take(Line l)
    {
        if (!all.Remove(l)) return;
        l.Gone?.Invoke();
        if (now is not { } s) return;
        if (all.Count > 0) { s.Fill(); return; }
        now = null;
        s.beat.Stop();
        s.IsHitTestVisible = false;
        s.Slide(false);
    }

    /// Something in a line got wider or taller.
    public static void Again() => now?.Fill();

    Shelf()
    {
        Title = "Winnow shelf";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = ShowActivated = false;
        Topmost = true;
        FontFamily = Look.Font;
        FontSize = 14;
        UseLayoutRounding = true;
        SetResourceReference(ForegroundProperty, "Text");
        under = new Border { CornerRadius = new CornerRadius(Look.Outside), Margin = new Thickness(1), Effect = new DropShadowEffect { BlurRadius = 26, ShadowDepth = 6, Direction = 270, Opacity = 0.34, RenderingBias = RenderingBias.Performance } };
        under.SetResourceReference(Border.BackgroundProperty, "Bg");
        card = new Border { CornerRadius = new CornerRadius(Look.Outside), BorderThickness = new Thickness(1), Child = stack };
        card.SetResourceReference(Border.BackgroundProperty, "Bg");
        card.SetResourceReference(Border.BorderBrushProperty, "Edge");
        whole = new Grid { Margin = new Thickness(Room), RenderTransform = way, Children = { under, card } };
        Content = whole;
        SourceInitialized += (_, _) => { var h = new WindowInteropHelper(this).Handle; Native.SetWindowLongPtr(h, -20, Native.GetWindowLongPtr(h, -20) | 0x08000080); }; // no focus, not in Alt+Tab
        beat.Tick += (_, _) => Look2();
        beat.Start();
    }

    readonly DispatcherTimer beat = new() { Interval = TimeSpan.FromMilliseconds(200) };

    /// Everything waits while the mouse is on the card, so nothing moves under it.
    void Look2()
    {
        // Asking where the mouse is: a card that moves or shrinks away from it isn't always told that it left.
        bool On(FrameworkElement e) => PresentationSource.FromVisual(e) != null && Native.GetCursorPos(out var at) && e.PointFromScreen(new Point(at.X, at.Y)) is var p && p.X >= 0 && p.Y >= 0 && p.X < e.ActualWidth && p.Y < e.ActualHeight;
        bool over = On(card);
        foreach (var l in all.ToList())
        {
            if (l.over && (!over || l.row != null && !On(l.row))) Over(l, false);
            if (l.Over?.Invoke() == true) { Take(l); continue; }
            if (l.Stay > 0 && !over && (l.left -= 200) <= 0) Take(l);
        }
    }

    static void Over(Line l, bool on) { if (l.over == on) return; l.over = on; l.Point?.Invoke(on); }

    void Fill()
    {
        stack.Children.Clear();
        foreach (var l in all)
        {
            if (l.row == null)
            {
                l.row = new Border { Child = l.Face, Background = Brushes.Transparent };
                l.row.SetResourceReference(Border.BorderBrushProperty, "Line");
                l.row.MouseEnter += (_, _) => Over(l, true);
            }
            l.row.BorderThickness = new Thickness(0, stack.Children.Count > 0 ? 1 : 0, 0, 0);
            stack.Children.Add(l.row);
        }
        stack.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var area = SystemParameters.WorkArea;
        double wide = Math.Min(Math.Ceiling(stack.DesiredSize.Width) + 2, area.Width - 40), tall = Math.Ceiling(stack.DesiredSize.Height) + 2;
        stack.InvalidateMeasure();
        (Width, Height) = (wide + 2 * Room, tall + 2 * Room);
        (Left, Top) = (Math.Round(area.Left + (area.Width - Width) / 2), Math.Round(area.Bottom - Gap - tall - Room));
    }

    void Slide(bool up)
    {
        if (!SystemParameters.ClientAreaAnimation) { if (!up) Close(); return; }
        var ease = new CubicEase { EasingMode = up ? EasingMode.EaseOut : EasingMode.EaseIn };
        var took = TimeSpan.FromMilliseconds(up ? 240 : 170);
        var move = new DoubleAnimation(up ? 30 : 0, up ? 0 : 24, took) { EasingFunction = ease };
        if (!up) move.Completed += (_, _) => Close();
        way.BeginAnimation(TranslateTransform.YProperty, move);
        whole.BeginAnimation(OpacityProperty, new DoubleAnimation(up ? 0 : 1, up ? 1 : 0, took));
    }

    // ---------- what lines are made of ----------
    public static TextBlock Words(string t, string color, double most = 340, double size = 14)
    {
        var w = new TextBlock { Text = t, FontSize = size, MaxWidth = most, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        w.SetResourceReference(TextBlock.ForegroundProperty, color);
        return w;
    }

    public static Button Press(string label, string spoken, Action run)
    {
        var b = new Button { Content = new TextBlock { Text = label, FontSize = 13, FontWeight = FontWeights.Medium, Margin = new Thickness(12, 0, 12, 0) }, Style = (Style)Application.Current.Resources["Flat"], MinWidth = 52, Height = 30, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(b, spoken);
        b.SetResourceReference(Control.BackgroundProperty, "Pick");
        b.Click += (_, _) => run();
        return b;
    }

    /// What's on the left, and buttons that stay at the right edge, so they line up with those of the lines above and below.
    public static DockPanel Sides(UIElement left, UIElement? right, double tall)
    {
        var d = new DockPanel { Height = tall, Margin = new Thickness(15, 0, 9, 0) };
        if (right != null) { DockPanel.SetDock(right, Dock.Right); d.Children.Add(right); }
        d.Children.Add(left);
        return d;
    }
}

/// A few words about what was just done. Click it to open that.
static class CaughtTab
{
    static Shelf.Line? last;

    public static void Show(string says, BitmapSource? picture, Action? open)
    {
        if (last != null) Shelf.Take(last);
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (picture != null)
        {
            double by = Math.Min(64.0 / picture.PixelWidth, 36.0 / picture.PixelHeight);
            var small = new Image { Source = picture, Width = Math.Max(12, picture.PixelWidth * by), Height = Math.Max(8, picture.PixelHeight * by), Margin = new Thickness(0, 0, 12, 0) };
            RenderOptions.SetBitmapScalingMode(small, BitmapScalingMode.HighQuality);
            row.Children.Add(small);
        }
        var text = Shelf.Words(says, "Text", 480);
        text.FontWeight = FontWeights.Medium;
        text.Margin = new Thickness(0, 0, 8, 0);
        row.Children.Add(text);
        var face = Shelf.Sides(row, null, picture != null ? 54 : 44);
        face.Background = Brushes.Transparent;
        AutomationProperties.SetName(face, says);
        var line = new Shelf.Line { Of = Shelf.Kind.Message, Face = face, Stay = 3000 };
        if (open != null) { face.Cursor = System.Windows.Input.Cursors.Hand; face.MouseLeftButtonUp += (_, _) => { Shelf.Take(line); open(); }; }
        Shelf.Put(last = line);
    }
}

/// Something that takes a while, with a thin line that fills up.
static class ProgressTab
{
    static readonly Dictionary<string, Shelf.Line> shown = [];

    /// `done` goes from 0 to 1, and below 0 when nobody knows. It's gone once `over` says so.
    public static void Show(string what, Func<double> done, Func<string> says, Func<bool> over, Action? open = null)
    {
        if (shown.TryGetValue(what, out var there) && there.Shown) return;
        var words = Shelf.Words(what, "Text", 300);
        words.FontWeight = FontWeights.SemiBold;
        var right = Shelf.Words(says(), "Mut", 200, 13);
        right.Margin = new Thickness(24, 0, 8, 0);
        right.MinWidth = 54;
        right.TextAlignment = TextAlignment.Right;
        var icon = Launcher.Draw(Glyphs.Down, 17, "Mut");
        icon.VerticalAlignment = VerticalAlignment.Center;
        icon.Margin = new Thickness(0, 0, 11, 0);
        var fill = new Border { Height = 2, HorizontalAlignment = HorizontalAlignment.Left };
        fill.SetResourceReference(Border.BackgroundProperty, "Text");
        var track = new Border { Height = 2, Margin = new Thickness(12, 0, 12, 0), VerticalAlignment = VerticalAlignment.Bottom, Child = fill };
        track.SetResourceReference(Border.BackgroundProperty, "Track");
        var face = new Grid { MinWidth = 300, Background = Brushes.Transparent, Children = { Shelf.Sides(new StackPanel { Orientation = Orientation.Horizontal, Children = { icon, words } }, right, 46), track } };
        AutomationProperties.SetName(face, what);
        void Draw()
        {
            double d = done();
            right.Text = says();
            fill.Width = Math.Max(0, track.ActualWidth) * Math.Clamp(d, 0, 1);
            track.Visibility = d < 0 ? Visibility.Collapsed : Visibility.Visible;
        }
        var line = new Shelf.Line { Of = Shelf.Kind.Progress, Face = face, Over = () => { if (over()) return true; Draw(); return false; } };
        track.Loaded += (_, _) => Draw();
        if (open != null) { face.Cursor = System.Windows.Input.Cursors.Hand; face.MouseLeftButtonUp += (_, _) => { Shelf.Take(line); open(); }; }
        shown[what] = line;
        Shelf.Put(line);
    }
}

/// A finished timer, or a question. On the interface's thread, like all of these.
sealed class Notice
{
    static readonly List<Notice> showing = [];
    readonly DispatcherTimer beat = new() { Interval = TimeSpan.FromMilliseconds(250) };
    readonly Shelf.Line line;
    readonly UIElement all;
    bool rang; // a finished timer, not a question

    /// A finished timer. It stays until it's dismissed, and rings once more after a minute.
    public static void Show(string title, string text, Action? stop = null, Action? later = null)
    {
        var at = Environment.TickCount64;
        string Since() => (int)((Environment.TickCount64 - at) / 60_000) is var m && m < 1 ? text : m < 60 ? $"{m} min ago" : $"{m / 60} h ago";
        var n = new Notice(title, text, Since, stop != null ? [("Stop these", stop), ("Done", null)] : later != null ? [("Snooze", later), ("Done", null)] : [("Done", null)]) { rang = true };
        n.Put();
        if (at - rungAt > 2500) Ring(); // several at the same time ring once
        rungAt = at;
        var again = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        again.Tick += (_, _) => { again.Stop(); if (showing.Contains(n)) Ring(); };
        again.Start();
    }

    /// A question that answers itself: `late` runs unless a button is pressed in time.
    public static Notice Ask(string title, Func<int, string> text, int seconds, Action late, params (string label, Action? run)[] buttons)
    {
        var end = DateTime.Now.AddSeconds(seconds);
        int Left() => Math.Max(0, (int)Math.Ceiling((end - DateTime.Now).TotalSeconds));
        var n = new Notice(title, text(seconds), () => text(Left()), buttons);
        n.beat.Tick += (_, _) => { if (Left() == 0 && showing.Contains(n)) { n.Close(); late(); } };
        n.Put();
        return n;
    }

    static long rungAt = -10_000;

    static void Ring()
    {
        try
        {
            string wav = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Media", "Alarm05.wav");
            if (File.Exists(wav)) new System.Media.SoundPlayer(wav).Play(); else System.Media.SystemSounds.Exclamation.Play();
        }
        catch (Exception ex) { Log.Write("timer sound", ex); }
    }

    void Put()
    {
        showing.Add(this);
        Many();
        Shelf.Put(line);
    }

    /// One press for all of them, once there are three.
    static void Many()
    {
        int rung = showing.Count(n => n.rang);
        foreach (var n in showing) n.all.Visibility = rung > 2 && n == showing.First(o => o.rang) ? Visibility.Visible : Visibility.Collapsed;
    }

    Notice(string title, string text, Func<string>? live, (string label, Action? run)[] buttons)
    {
        var bell = Launcher.Draw(Glyphs.Bell, 17, "Mut");
        bell.VerticalAlignment = VerticalAlignment.Center;
        var a = Shelf.Words(title, "Text", 320);
        a.FontWeight = FontWeights.SemiBold;
        a.Margin = new Thickness(11, 0, 0, 0);
        var b = Shelf.Words(text, "Mut", 320);
        b.Margin = new Thickness(8, 0, 18, 0);
        var right = new StackPanel { Orientation = Orientation.Horizontal };
        right.Children.Add(all = Shelf.Press("Done with all", "Done with all", () => { foreach (var n in showing.Where(n => n.rang).ToList()) n.Close(); }));
        all.Visibility = Visibility.Collapsed;
        foreach (var (label, run) in buttons) right.Children.Add(Shelf.Press(label, label + ", " + title, () => { Close(); run?.Invoke(); }));
        line = new Shelf.Line { Of = Shelf.Kind.Ask, Face = Shelf.Sides(new StackPanel { Orientation = Orientation.Horizontal, Children = { bell, a, b } }, right, 48) };
        if (live == null) return;
        beat.Tick += (_, _) =>
        {
            string now = live();
            if (now == b.Text) return;
            bool longer = now.Length > b.Text.Length;
            b.Text = now;
            if (longer) Shelf.Again();
        };
        beat.Start();
    }

    /// Answered, or no longer a question.
    public void Close()
    {
        beat.Stop();
        showing.Remove(this);
        Many();
        Shelf.Take(line);
    }
}

/// Who's asking for you: notifications, one line for each app, and apps that would be flashing on the taskbar.
static class WantsTab
{
    public const int Lines = 3;
    /// How many seconds it stays. 0 is until you've dealt with it.
    public static int Stay = 6;

    sealed record Said(string Title, string Text, Func<bool> Over, DateTime At);
    sealed class Call
    {
        public required string Name;
        public required Func<double, FrameworkElement?> Icon;
        public required Action Open;
        public required Func<bool> Over;
        public string Why = "";
        public readonly List<Said> Said = []; // newest last. None is an app that only wants you
        public Shelf.Line? Line;
    }

    static readonly List<Call> who = [];
    static Shelf.Line? asking; // the line that the apps without words share
    static readonly Dictionary<string, DateTime> hushed = [];

    /// With a title it's a notification. Otherwise the app itself calls, and `why` is the window it's about.
    /// Over: whether it has been seen somewhere else since.
    public static void Show(string name, Func<double, FrameworkElement?> icon, Action open, Func<bool> over, string? title = null, string text = "", string why = "")
    {
        if (hushed.TryGetValue(name, out var until)) { if (DateTime.Now < until) return; hushed.Remove(name); }
        var c = who.FirstOrDefault(w => w.Name == name);
        if (title == null && c != null) return;
        if (c == null) who.Add(c = new() { Name = name, Icon = icon, Open = open, Over = over, Why = why });
        if (title != null)
        {
            if (c.Said.Count == 0) Drop(c, true); // the app's own call is about the same thing
            (c.Open, c.Icon) = (open, icon);
            c.Said.Add(new(title, text, over, DateTime.Now));
            if (!who.Contains(c)) who.Add(c);
        }
        while (who.Count(w => w.Said.Count > 0) > Lines) Drop(who.First(w => w.Said.Count > 0));
        Draw(title != null ? c : null);
    }

    /// Takes out what has been seen by now, and keeps the rest.
    public static void Tidy()
    {
        foreach (var c in who.ToList())
        {
            if (c.Said.Count == 0) { if (c.Over()) Drop(c); continue; }
            if (c.Said.RemoveAll(s => s.Over()) == 0) continue;
            if (c.Said.Count == 0) Drop(c); else Draw(c);
        }
    }

    /// Winnow is opening, where the same thing shows. Goes a moment later, once Winnow is there.
    public static void Away() { if (who.Count > 0) Motion.Soon(() => { foreach (var c in who.ToList()) Drop(c); }, 500); }

    static void Drop(Call c, bool keep = false)
    {
        if (!keep || c.Line == null) who.Remove(c);
        if (c.Line is { } l) { c.Line = null; Shelf.Take(l); }
        if (c.Said.Count == 0) Draw(null);
    }

    /// 0 is for good, but it still makes way for a game or a video.
    static Shelf.Line Timed(FrameworkElement face, Action gone) => new() { Of = Shelf.Kind.Call, Face = face, Stay = Stay * 1000, Over = Stay == 0 ? Wants.FullScreen : null, Gone = gone };

    static void Draw(Call? c)
    {
        if (c == null) { DrawAsking(); return; }
        var was = c.Line;
        c.Line = null;
        if (was != null) Shelf.Take(was);
        var line = Timed(Face(c, false, false), () => { });
        line.Gone = () => { if (c.Line == line) { c.Line = null; who.Remove(c); } };
        line.Point = over => { ((Grid)line.Face).Children.Clear(); var f = Face(c, over, false); ((Grid)line.Face).Children.Add(f); Shelf.Again(); };
        line.Face = new Grid { Background = Brushes.Transparent, Children = { Face(c, false, false) } };
        line.Face.MouseRightButtonUp += (_, e) => { e.Handled = true; ((Grid)line.Face).Children.Clear(); ((Grid)line.Face).Children.Add(Face(c, true, true)); Shelf.Again(); };
        c.Line = line;
        Shelf.Put(line);
    }

    /// The last thing it said, with a number when there's more. Pointing at it shows the others and what you can do.
    static FrameworkElement Face(Call c, bool over, bool more)
    {
        const double wide = 430;
        var last = c.Said[^1];
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Width = wide, Margin = new Thickness(13, 0, 12, 0) };
        int mins = (int)(DateTime.Now - last.At).TotalMinutes;
        var from = Shelf.Words(last.Title, "Text", 250);
        from.FontWeight = FontWeights.SemiBold;
        var app = Shelf.Words((last.Title == c.Name ? "" : c.Name + ", ") + (mins < 1 ? "now" : mins < 60 ? $"{mins} min ago" : last.At.ToShortTimeString()), "Mut", 160, 12.5);
        app.Margin = new Thickness(8, 1, 0, 0);
        words.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { from, app } });
        if (over) foreach (var s in c.Said.SkipLast(1).TakeLast(3))
        {
            var before = Shelf.Words((s.Title == last.Title ? "" : s.Title + ": ") + s.Text, "Mut", wide, 13.5);
            (before.HorizontalAlignment, before.Margin) = (HorizontalAlignment.Left, new Thickness(0, 3, 0, 0));
            words.Children.Add(before);
        }
        if (last.Text != "")
        {
            var text = Shelf.Words(last.Text, "Text", wide, 13.5);
            (text.HorizontalAlignment, text.Margin, text.Opacity, text.TextWrapping, text.MaxHeight) = (HorizontalAlignment.Left, new Thickness(0, 2, 0, 0), 0.86, TextWrapping.Wrap, 36);
            words.Children.Add(text);
        }
        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (over)
        {
            right.Children.Add(Shelf.Press("Open", "Open " + c.Name, () => { Drop(c); c.Open(); }));
            if (more) right.Children.Add(Shelf.Press("Quiet for an hour", $"Nothing from {c.Name} for an hour", () => { hushed[c.Name] = DateTime.Now.AddHours(1); Drop(c); }));
            right.Children.Add(Shelf.Press("Dismiss", "Dismiss " + c.Name, () => Drop(c)));
        }
        else if (c.Said.Count > 1)
        {
            var n = Shelf.Words(c.Said.Count.ToString(), "Text", 40, 12.5);
            n.FontWeight = FontWeights.SemiBold;
            var badge = new Border { CornerRadius = new CornerRadius(9), Padding = new Thickness(7, 1, 7, 2), Child = n, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 7, 0) };
            badge.SetResourceReference(Border.BackgroundProperty, "Pick");
            right.Children.Add(badge);
        }
        var icon = c.Icon(30);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        if (icon != null) { icon.VerticalAlignment = VerticalAlignment.Center; row.Children.Add(icon); }
        row.Children.Add(words);
        var face = Shelf.Sides(row, right, double.NaN);
        (face.Background, face.MinHeight, face.Cursor) = (Brushes.Transparent, 46, System.Windows.Input.Cursors.Hand);
        words.Margin = new Thickness(13, 10, 12, 11);
        AutomationProperties.SetName(face, $"{c.Name}: {last.Title}, {last.Text}");
        face.MouseLeftButtonUp += (_, _) => { Drop(c); c.Open(); };
        return face;
    }

    /// Apps without a message. One says which window it's about, and more than one share a line.
    static void DrawAsking()
    {
        if (asking is { } old) { asking = null; Shelf.Take(old); }
        var some = who.Where(w => w.Said.Count == 0).ToList();
        if (some.Count == 0) return;
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var c in some.TakeLast(5))
        {
            var face = c.Icon(26) ?? new TextBlock { Text = c.Name[..1].ToUpperInvariant(), FontSize = 16 };
            var dot = new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(4.5), BorderThickness = new Thickness(1.5), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, 1, 0) };
            dot.SetResourceReference(Border.BackgroundProperty, "Low");
            dot.SetResourceReference(Border.BorderBrushProperty, "Bg");
            var b = new Button { Style = (Style)Application.Current.Resources["Flat"], Width = 34, Height = 34, Margin = new Thickness(row.Children.Count == 0 ? -4 : 2, 0, 0, 0), Content = new Grid { Width = 32, Height = 32, Children = { face, dot } } };
            AutomationProperties.SetName(b, c.Name + " needs you");
            b.Click += (_, _) => { Drop(c); c.Open(); };
            row.Children.Add(b);
        }
        var one = some.Count == 1 ? some[0] : null;
        var says = Shelf.Words(one != null ? one.Name + " needs you" : $"{some.Count} apps need you", "Text", 260);
        says.FontWeight = FontWeights.SemiBold;
        says.Margin = new Thickness(9, 0, 0, 0);
        row.Children.Add(says);
        if (one != null && one.Why != "" && one.Why != one.Name) { var why = Shelf.Words(one.Why, "Mut", 280); why.Margin = new Thickness(8, 0, 0, 0); row.Children.Add(why); }
        var right = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 0, 0, 0) };
        if (one != null) right.Children.Add(Shelf.Press("Go there", "Go to " + one.Name, () => { Drop(one); one.Open(); }));
        var line = Timed(Shelf.Sides(row, right, 50), () => { });
        line.Gone = () => { if (asking != line) return; asking = null; who.RemoveAll(w => w.Said.Count == 0); };
        line.Face.MouseRightButtonUp += (_, e) => { e.Handled = true; Shelf.Take(line); };
        asking = line;
        Shelf.Put(line);
    }
}
