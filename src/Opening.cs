using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Winnow;

/// The first thing anyone sees of Winnow: a typing cursor, branches growing out of it, and your things coming down them into one box.
/// It's the logo, happening. Everything follows from one time, so it can be skipped to the end, or left out when Windows doesn't animate.
sealed class Opening : Window
{
    const double End = 4.7, CardWidth = 620, RowHeight = 62, Gap = 24;
    const string Hello = "Welcome to Winnow";

    readonly Image desk = new() { Stretch = Stretch.Fill };
    readonly Border night = new() { Background = new LinearGradientBrush(Color.FromRgb(0x1d, 0x1d, 0x1f), Color.FromRgb(0x10, 0x10, 0x11), 90) };
    readonly Branches tree = new();
    readonly Border card, shade;
    readonly StackPanel rest = new() { Width = CardWidth - 2, Opacity = 0 };
    readonly TextBlock typed = new() { FontSize = 21, FontWeight = FontWeights.Medium, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    readonly Rectangle caret = new() { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, RadiusX = 1, RadiusY = 1 };
    readonly double zoom;
    readonly Native.Rc screen;
    readonly System.Diagnostics.Stopwatch clock = new();
    double ahead;       // skipping only moves the clock
    double leftAt = -1; // when a choice was made
    Action? then;
    bool ending;
    public bool Chose { get; private set; }

    /// Choices: what the buttons say, and what they do once this is out of the way.
    public Opening(double zoom, bool animate, string says, params (string text, Action run)[] choices)
    {
        this.zoom = zoom;
        Title = "Winnow welcome";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        Background = Brushes.Black;
        FontFamily = Look.Font;
        FocusVisualStyle = null;
        UseLayoutRounding = false;
        Look.Apply(Resources, true); // the same at night and in daylight, like the logo's own pictures

        Native.GetCursorPos(out var at);
        var mi = new Native.MonitorInfo { size = Marshal.SizeOf<Native.MonitorInfo>() };
        Native.GetMonitorInfoW(Native.MonitorFromPoint(at, 2), ref mi);
        screen = mi.monitor;
        // It starts as a picture of what's there now, so that can turn to night without a jump, and come back the same way.
        try { desk.Source = Shot.Of(screen); } catch (Exception ex) { Log.Write("opening", ex); }

        var about = TourWindow.Line(says, 15, "Mut");
        about.Margin = new Thickness(Gap, 18, 70, 22);
        rest.Children.Add(Rule());
        rest.Children.Add(about);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(Gap, 0, Gap, 24) };
        foreach (var (c, n) in choices.Select((c, n) => (c, n))) buttons.Children.Add(TourWindow.Press(c.text, n == 0 ? 0 : 1, () => Leave(c.run, true)));
        rest.Children.Add(buttons);

        Color(typed, TextBlock.ForegroundProperty, "Text");
        Color(caret, Shape.FillProperty, "Text");
        card = new Border { CornerRadius = new CornerRadius(Look.Outside), BorderThickness = new Thickness(1), Child = new Canvas { ClipToBounds = true, Children = { rest } }, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
        Canvas.SetTop(rest, RowHeight);
        Color(card, Border.BackgroundProperty, "Bg");
        Color(card, Border.BorderBrushProperty, "Edge");
        // Behind the card and not on it, so its text stays sharp and the shadow is only drawn when the size changes.
        shade = new Border { CornerRadius = new CornerRadius(Look.Outside), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Background = Brushes.Black, Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 60, ShadowDepth = 18, Direction = 270, Opacity = 0.5 } };
        AutomationProperties.SetName(this, Hello + ". " + says);
        Content = new Grid { Children = { desk, night, tree, shade, card, typed, caret } };

        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            Native.SetWindowLongPtr(h, -20, Native.GetWindowLongPtr(h, -20) | 0x80);
            for (int i = 0; i < 2; i++) Native.SetWindowPos(h, -1, screen.L, screen.T, screen.R - screen.L, screen.B - screen.T, 0x10); // again, once that monitor's scaling applies
        };
        ContentRendered += (_, _) =>
        {
            TourWindow.Front(this, () => !ending, 5);
            if (!animate) ahead = End;
            clock.Start();
            CompositionTarget.Rendering += Frame;
        };
        Closed += (_, _) => { ending = true; CompositionTarget.Rendering -= Frame; };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { e.Handled = true; Leave(null, false); }
            else if (Now < End - 0.4) { e.Handled = true; Skip(); }
        };
        PreviewMouseDown += (_, e) => { if (Now < End - 0.4) { e.Handled = true; Skip(); } };

        static void Color(FrameworkElement e, DependencyProperty p, string name) => e.SetResourceReference(p, name);
        static Border Rule() { var b = new Border { Height = 1 }; b.SetResourceReference(Border.BackgroundProperty, "Line"); return b; }
    }

    double Now => clock.Elapsed.TotalSeconds + ahead;

    /// The rest of it at once, but not with a jump: it catches up with where the branches are first.
    void Skip() => ahead = Math.Max(ahead, End - 0.75 - clock.Elapsed.TotalSeconds);

    void Leave(Action? run, bool chose)
    {
        if (leftAt >= 0) return;
        (then, Chose, leftAt) = (run, chose, Now);
        card.IsHitTestVisible = false;
    }

    void Frame(object? sender, EventArgs e)
    {
        double t = Now, gone = leftAt < 0 ? 0 : (t - leftAt) / 0.45;
        if (gone >= 1) { ending = true; CompositionTarget.Rendering -= Frame; Close(); then?.Invoke(); return; }
        At(t, gone);
    }

    internal static double Part(double t, double from, double to) => Math.Clamp((t - from) / (to - from), 0, 1);
    internal static double Out(double x) => 1 - Math.Pow(1 - x, 3);
    internal static double Both(double x) => x < 0.5 ? 4 * x * x * x : 1 - Math.Pow(-2 * x + 2, 3) / 2;

    double wholeHeight;

    /// Everything as it is at this moment. Gone is how far it has left again.
    public void At(double t, double gone)
    {
        var all = (FrameworkElement)Content;
        double w = all.ActualWidth, h = all.ActualHeight;
        if (w < 1) return;
        double k = Math.Min(zoom * 1.12, (w - 40) / CardWidth), cx = w / 2, cy = Math.Round(h * 0.42);
        double leave = Both(Math.Clamp(gone, 0, 1));
        if (wholeHeight == 0) { rest.Measure(new Size(CardWidth - 2, double.PositiveInfinity)); wholeHeight = RowHeight + rest.DesiredSize.Height + 2; }

        night.Opacity = Out(Part(t, 0, 0.6)) * (1 - leave);
        tree.Set(t, cx, cy, w, leave);

        // The cursor opens into the box: wide first, then down.
        double wide = Both(Part(t, 3.05, 3.6)), tall = Both(Part(t, 3.7, 4.25)), shows = Part(t, 3.05, 3.2) * (1 - leave);
        double cw = 24 + (CardWidth - 24) * wide, ch = RowHeight + (wholeHeight - RowHeight) * tall;
        foreach (var b in new[] { shade, card })
        {
            (b.Width, b.Height, b.Opacity, b.Margin) = (cw, ch, shows, new Thickness(0, cy, 0, 0));
            b.RenderTransform = new ScaleTransform(k, k, cw / 2, 0);
        }
        rest.Opacity = Part(t, 4.0, 4.4);
        Canvas.SetLeft(rest, (cw - CardWidth) / 2);

        // The same cursor all along: first where the branches meet, then where the typing is.
        int letters = (int)Math.Round(Part(t, 3.45, 4.2) * Hello.Length);
        string so = Hello[..letters];
        double start = cx - CardWidth / 2 * k + Gap * k, size = 21;
        double typedWide = new FormattedText(so, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Look.Font, FontStyles.Normal, FontWeights.Medium, FontStretches.Normal), size, Brushes.White, 1).WidthIncludingTrailingWhitespace;
        typed.Text = so;
        typed.Margin = new Thickness(start, cy + (RowHeight * k - size * 1.3 * k) / 2, 0, 0);
        typed.LayoutTransform = new ScaleTransform(k, k);
        typed.Opacity = 1 - leave;
        double born = Out(Part(t, 0.45, 0.8)), thin = Both(Part(t, 3.05, 3.5)), tw = (5 - 3.2 * thin) * k, th = (42 - 16 * thin) * k * born;
        double x = cx - tw / 2 + (start + (typedWide + 2) * k - cx + tw / 2) * thin, y = cy - 3 + ((RowHeight * k - th) / 2 + 3) * Both(Part(t, 3.05, 3.4));
        if (t > 3) x = Math.Max(x, cx - cw / 2 * k + Math.Min(Gap, cw / 2 - 3) * k); // never outside of the box, while that's still opening
        (caret.Width, caret.Height, caret.Margin) = (tw, th, new Thickness(x, y, 0, 0));
        // It blinks while it waits: at the start, and once it's done typing.
        bool off = t is > 0.95 and < 1.1 || t > End && (t - End) % 1.06 > 0.53;
        caret.Opacity = off ? 0 : born * (1 - leave);
    }
}

/// The branches, drawn as a whole for each moment.
sealed class Branches : FrameworkElement
{
    const int Count = 33;
    static readonly (string glyph, int branch, double along)[] things =
    [
        (Glyphs.File, 4, 0.60), (Glyphs.Note, 7, 0.70), (Glyphs.Chat, 10, 0.60), (Glyphs.Pad, 12, 0.76), (Glyphs.Clock, 14, 0.58), (Glyphs.Web, 18, 0.66),
        (Glyphs.Camera, 20, 0.77), (Glyphs.Gear, 22, 0.60), (Glyphs.Windows, 25, 0.71), (Glyphs.Keys, 28, 0.61)
    ];
    static readonly Dictionary<string, Geometry> drawn = things.Select(x => x.glyph).Distinct().ToDictionary(g => g, g => { var d = Geometry.Parse(g); d.Freeze(); return d; });
    static readonly Brush tile = Solid(0x26, 0x26, 0x29), edge = Solid(0x55, 0x55, 0x5b), ink = Solid(0xed, 0xed, 0xee);
    static Brush Solid(byte r, byte g, byte b) { var s = new SolidColorBrush(Color.FromRgb(r, g, b)); s.Freeze(); return s; }

    double t, cx, cy, w, leave;
    Pen? line;
    Brush? glow;

    public Branches() => IsHitTestVisible = false;

    public void Set(double t, double cx, double cy, double w, double leave)
    {
        if (cy != this.cy || line == null)
        {
            var b = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, 0), EndPoint = new Point(0, cy), GradientStops = { new(Color.FromRgb(0x3a, 0x3a, 0x3e), 0), new(Color.FromRgb(0x8a, 0x8a, 0x90), 0.7), new(Color.FromRgb(0xf2, 0xf2, 0xf3), 1) } };
            line = new Pen(b, Math.Clamp(w / 1200, 1.3, 2.4));
            line.Freeze();
            glow = new RadialGradientBrush(Color.FromArgb(210, 255, 255, 255), Color.FromArgb(0, 255, 255, 255));
            glow.Freeze();
        }
        (this.t, this.cx, this.cy, this.w, this.leave) = (t, cx, cy, w, leave);
        InvalidateVisual();
    }

    /// From where they all meet, up to the top of the screen. They never hold quite still.
    (Point a, Point b, Point c, Point d) Curve(int i)
    {
        double off = i - (Count - 1) / 2.0, top = cx + off * w * 0.0355;
        double sway = off == 0 ? 0 : Math.Sin(t * 0.7 + i * 0.55) * w * 0.0022 * Opening.Part(t, 1.6, 3);
        return (new(cx, cy), new(cx, cy * 0.46), new(top + sway, cy * 0.62), new(top + sway * 2, -6));
    }

    static Point Mix(Point a, Point b, double x) => new(a.X + (b.X - a.X) * x, a.Y + (b.Y - a.Y) * x);

    static (Point a, Point b, Point c, Point d) Until((Point a, Point b, Point c, Point d) q, double x)
    {
        Point ab = Mix(q.a, q.b, x), bc = Mix(q.b, q.c, x), cd = Mix(q.c, q.d, x), abc = Mix(ab, bc, x), bcd = Mix(bc, cd, x);
        return (q.a, ab, abc, Mix(abc, bcd, x));
    }

    static void Add(StreamGeometryContext g, (Point a, Point b, Point c, Point d) q) { g.BeginFigure(q.a, false, false); g.BezierTo(q.b, q.c, q.d, true, false); }

    /// The middle one goes first and the others part from it, one after the other.
    static double Grown(int i, double t)
    {
        double off = Math.Abs(i - (Count - 1) / 2.0) / ((Count - 1) / 2.0), from = 1.05 + off * 0.6;
        return Opening.Both(Opening.Part(t, from, from + 1.15));
    }

    /// When each of them has its branch under it.
    static readonly double[] there = [.. things.Select(x => { double at = 1; while (Grown(x.branch, at) < x.along) at += 0.01; return at; })];

    protected override void OnRender(DrawingContext dc)
    {
        if (line == null || t < 1) return;
        dc.PushOpacity(1 - leave);
        var all = new StreamGeometry();
        using (var g = all.Open())
            for (int i = 0; i < Count; i++)
                if (Grown(i, t) * (1 - leave * 0.7) is > 0 and var x) Add(g, Until(Curve(i), x));
        all.Freeze();
        dc.DrawGeometry(null, line, all);

        // The growing ends are lit.
        double r = Math.Max(5, w / 260);
        for (int i = 0; i < Count; i++)
            if (Grown(i, t) is > 0 and < 1 and var x)
            {
                dc.PushOpacity(Math.Min(1, x * 6) * Math.Min(1, (1 - x) * 5));
                dc.DrawEllipse(glow, null, Until(Curve(i), x).d, r, r);
                dc.Pop();
            }

        // Now and then a light comes down one of them, for as long as this is looked at.
        for (int n = 0; n < 3; n++)
        {
            double each = 2.9, since = t - 4.6 - n * each / 3;
            if (since < 0) continue;
            int turn = (int)(since / each), i = (turn * 13 + n * 11 + 5) % Count;
            double x = 1 - Opening.Part(since % each, 0, 2.1);
            if (x is <= 0.02 or >= 1) continue;
            x *= x * 0.35 + 0.65; // faster near the end
            dc.PushOpacity(0.75 * Math.Min(1, (1 - x) * 6) * Math.Min(1, x * 8));
            dc.DrawEllipse(glow, null, Until(Curve(i), x).d, r * 0.8, r * 0.8);
            dc.Pop();
        }

        // Apps, files, music, settings: they turn up along the branches, and then all go to the same place.
        double size = Math.Clamp(w / 46, 26, 58);
        for (int n = 0; n < things.Length; n++)
        {
            var (glyph, branch, along) = things[n];
            double pop = Opening.Part(t, there[n], there[n] + 0.32), fall = Opening.Part(t, 2.62 + Order(n) * 0.042, 3.1 + Order(n) * 0.042);
            if (pop <= 0 || fall >= 1) continue;
            double over = 1 + 2.2 * Math.Pow(pop - 1, 3) + 1.2 * Math.Pow(pop - 1, 2), down = fall * fall, scale = over * (1 - 0.82 * down);
            var p = Until(Curve(branch), along * (1 - down)).d;
            dc.PushOpacity(Math.Min(1, pop * 2) * Math.Min(1, (1 - fall) * 4));
            dc.PushTransform(new MatrixTransform(scale, 0, 0, scale, p.X, p.Y));
            dc.DrawRoundedRectangle(tile, new Pen(edge, 1), new Rect(-size / 2, -size / 2, size, size), size * 0.27, size * 0.27);
            double g = size * 0.54 / 24;
            dc.PushTransform(new MatrixTransform(g, 0, 0, g, -12 * g, -12 * g));
            dc.DrawGeometry(null, new Pen(ink, 1.9) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, drawn[glyph]);
            dc.Pop(); dc.Pop(); dc.Pop();
        }

        // And where they meet lights up as they come in.
        double lit = Opening.Part(t, 2.85, 3.15) * (1 - Opening.Part(t, 3.35, 3.8));
        if (lit > 0) { dc.PushOpacity(lit * 0.55); dc.DrawEllipse(glow, null, new Point(cx, cy + 4), r * 9, r * 6); dc.Pop(); }
        dc.Pop();
    }

    /// From the outside in would look like a row of dominoes. This mixes them.
    static int Order(int n) => n * 7 % things.Length;
}
