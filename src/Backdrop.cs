using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Winnow;

/// What makes the launcher float: a light dim over the monitor, and a soft shadow just behind the window.
/// Both let clicks through and never take focus.
sealed class Backdrop
{
    const int Reach = 96, Core = 96;         // how far the shadow spreads, and how much of its inside is drawn
    const int PassThrough = 0x080000A0;      // no-activate, tool window, transparent to clicks
    const uint Quiet = 0x10, Show = 0x40, Hide = 0x80 | 0x13;

    readonly HwndSource shadow;
    readonly IntPtr dim;
    readonly System.Diagnostics.Stopwatch fading = new();
    public bool Animate = true;
    readonly bool canDim;
    readonly UIElement tall = Sliced(null);
    readonly Dictionary<int, UIElement> shorts = new();
    readonly ScaleTransform grow = new(1, 1);
    readonly Border frame;
    double level, target;
    bool dimming, shown;

    /// The launcher is owned by the shadow, and the shadow by the dim. Windows always keeps an owned window above its owner.
    public IntPtr Owner => shadow.Handle;

    public Backdrop()
    {
        frame = new Border { RenderTransform = grow, RenderTransformOrigin = new Point(0.5, 0.5), Opacity = 0 };
        // A plain black rectangle, made without WPF because WPF removes the style that makes it see-through.
        var c = new WndClass { size = Marshal.SizeOf<WndClass>(), proc = GetProcAddress(Native.GetModuleHandleW("user32.dll"), "DefWindowProcW"), brush = GetStockObject(4), name = "WinnowDim" };
        RegisterClassExW(ref c);
        dim = CreateWindowExW(PassThrough | 0x80000 | 8, "WinnowDim", "Winnow dim", 0x80000000, 0, 0, 1, 1, 0, 0, 0, 0);
        // Only shown if Windows confirms it is see-through. Otherwise it would black out the screen.
        canDim = SetLayeredWindowAttributes(dim, 0, 0, 2) && GetLayeredWindowAttributes(dim, out _, out byte a, out uint f) && a == 0 && f == 2;
        SetPropW(dim, "NonRudeHWND", 1); // tells the taskbar this isn't a full-screen app
        shadow = new HwndSource(new HwndSourceParameters("Winnow shadow", 1, 1) { WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = PassThrough | 8, UsesPerPixelOpacity = true, ParentWindow = dim, PositionX = -32000, PositionY = -32000 })
        { RootVisual = frame };
        frame.Child = tall;
    }

    int settling;

    /// Runs once per frame the monitor shows, so it's as smooth as the monitor is.
    void Fade(object? s, EventArgs e)
    {
        level = target * Math.Min(1, fading.ElapsedMilliseconds / 110.0);
        SetLayeredWindowAttributes(dim, 0, (byte)(level * 255), 2);
        if (level >= target) StopFade();
    }

    void StopFade() { CompositionTarget.Rendering -= Fade; fading.Reset(); }

    /// For when the launcher changes size in one go. The shadow goes clear, moves once that's on screen, and comes back.
    public void Resettle(Action move, bool animate)
    {
        int turn = ++settling;
        Motion.Set(frame, grow, 0);
        Motion.Soon(() =>
        {
            if (turn != settling || !shown) return;
            move();
            if (animate) frame.BeginAnimation(UIElement.OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)));
            else Motion.Set(frame, grow, 1);
        }, 35);
    }

    /// The part of the screen the launcher really fills, without the empty space in its window.
    public Native.Rc Panel { get; private set; }

    /// The launcher fills only that much of its window: from the top, or in the middle.
    /// Places both behind the launcher. Safe to call again whenever it moves or changes size.
    public void Follow(IntPtr window, Native.Rc monitor, double amount, double tallness, bool middle)
    {
        if (!GetWindowRect(window, out var r)) return;
        shown = true;
        GetDpi(window, out double scale);
        int real = (int)Math.Round(tallness * scale);
        if (middle) r.T += (r.B - r.T - real) / 2;
        r.B = r.T + real;
        Panel = r;
        int pad = (int)Math.Round(Reach * scale);
        // Too short for fixed corners to fit, like the bar: use a shadow drawn for exactly this height.
        int height = (int)Math.Round((r.B - r.T) / scale);
        UIElement look = tall;
        if (height < Core * 2 + 1 && !shorts.TryGetValue(height, out look!))
        {
            if (shorts.Count > 40) shorts.Clear();
            shorts[height] = look = Sliced(height);
        }
        if (!ReferenceEquals(frame.Child, look)) frame.Child = look;
        if (amount > 0 && canDim) Native.SetWindowPos(dim, shadow.Handle, monitor.L, monitor.T, monitor.R - monitor.L, monitor.B - monitor.T, Quiet | Show);
        Native.SetWindowPos(shadow.Handle, window, r.L - pad, r.T - pad, r.R - r.L + pad * 2, r.B - r.T + pad * 2, Quiet | Show);
        if (amount <= 0 || !canDim) { if (dimming) Clear(true); return; }
        if (dimming)
        {
            if (amount == target) return;
            StopFade(); // the strength was changed in settings: show it straight away
            level = target = amount;
            SetLayeredWindowAttributes(dim, 0, (byte)(level * 255), 2);
            return;
        }
        dimming = true;
        target = amount;
        level = Animate ? 0 : target;
        SetLayeredWindowAttributes(dim, 0, (byte)(level * 255), 2);
        if (level < target) { StopFade(); fading.Restart(); CompositionTarget.Rendering += Fade; }
    }

    public void Clear(bool dimOnly = false)
    {
        StopFade();
        dimming = false;
        SetLayeredWindowAttributes(dim, 0, 0, 2);
        Native.SetWindowPos(dim, IntPtr.Zero, 0, 0, 0, 0, Hide | 4);
        if (dimOnly) return;
        // Go clear first and hide a moment later, or the old picture would flash the next time it's shown.
        shown = false;
        Motion.Set(frame, grow, 0);
        Motion.Soon(() => { if (!shown) Native.SetWindowPos(shadow.Handle, IntPtr.Zero, 0, 0, 0, 0, Hide | 4); });
    }

    public void Appear(bool animate) { settling++; if (animate) Motion.Play(frame, grow); else Motion.Set(frame, grow, 1); }

    /// The shadow is drawn once and cut into pieces: corners stay fixed while the sides stretch,
    /// so the launcher can grow and shrink as you type without redrawing a blur.
    /// With a height, only the width stretches.
    static UIElement Sliced(int? height)
    {
        const int side = Reach + Core, full = side * 2 + 1;
        int tallness = height is { } h ? h + Reach * 2 : full;
        var img = Draw(full, tallness);
        var g = new Grid();
        int[] at = [0, side, side + 1], size = [side, 1, side];
        int[] rowAt = height == null ? at : [0], rowSize = height == null ? size : [tallness];
        for (int i = 0; i < 3; i++) g.ColumnDefinitions.Add(new() { Width = i == 1 ? new(1, GridUnitType.Star) : new(side) });
        for (int i = 0; i < rowAt.Length; i++) g.RowDefinitions.Add(new() { Height = i == 1 || rowAt.Length == 1 ? new(1, GridUnitType.Star) : new(side) });
        for (int y = 0; y < rowAt.Length; y++)
            for (int x = 0; x < 3; x++)
            {
                var piece = new Image { Source = new CroppedBitmap(img, new Int32Rect(at[x], rowAt[y], size[x], rowSize[y])), Stretch = Stretch.Fill };
                Grid.SetColumn(piece, x);
                Grid.SetRow(piece, y);
                g.Children.Add(piece);
            }
        return g;
    }

    static BitmapSource Draw(int n, int m)
    {
        // Two layers: a wide one for depth, and a tight one that defines the edge.
        (double blur, double drop, double dark)[] layers = [(30, 20, 0.34), (5, 2, 0.16)];
        var px = new byte[n * m * 4];
        foreach (var (blur, drop, dark) in layers)
        {
            double Cover(double p, int len) => (Erf((p - Reach) / (blur * 1.4142)) + Erf((len - Reach - p) / (blur * 1.4142))) / 2;
            var row = new double[n];
            for (int x = 0; x < n; x++) row[x] = Cover(x + 0.5, n);
            for (int y = 0; y < m; y++)
            {
                double v = Cover(y + 0.5 - drop, m) * dark;
                for (int x = 0; x < n; x++)
                {
                    double under = px[(y * n + x) * 4 + 3] / 255.0, a = Math.Clamp(v * row[x], 0, 1);
                    px[(y * n + x) * 4 + 3] = (byte)Math.Round((under + a * (1 - under)) * 255);
                }
            }
        }
        // Nothing is drawn where the window itself sits (a rounded rectangle, a hair smaller than the window).
        const double inset = 1, round = Look.Outside - 1;
        double lo = Reach + inset + round, hi = n - Reach - inset - round, low = m - Reach - inset - round;
        for (int y = Reach; y < m - Reach; y++)
            for (int x = Reach; x < n - Reach; x++)
            {
                double dx = Math.Max(Math.Max(lo - x - 0.5, x + 0.5 - hi), 0), dy = Math.Max(Math.Max(lo - y - 0.5, y + 0.5 - low), 0);
                double keep = Math.Clamp(Math.Sqrt(dx * dx + dy * dy) - round + 0.5, 0, 1);
                int i = (y * n + x) * 4 + 3;
                px[i] = (byte)(px[i] * keep);
            }
        var b = BitmapSource.Create(n, m, 96, 96, PixelFormats.Pbgra32, null, px, n * 4);
        b.Freeze();
        return b;
    }

    static double Erf(double x)
    {
        double t = 1 / (1 + 0.3275911 * Math.Abs(x));
        double y = 1 - ((((1.061405429 * t - 1.453152027) * t + 1.421413741) * t - 0.284496736) * t + 0.254829592) * t * Math.Exp(-x * x);
        return x < 0 ? -y : y;
    }

    static void GetDpi(IntPtr h, out double scale)
    {
        scale = 1;
        try { uint d = GetDpiForWindow(h); if (d > 0) scale = d / 96.0; } catch { }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct WndClass { public int size; public uint style; public IntPtr proc; public int extraClass, extraWindow; public IntPtr instance, icon, cursor, brush; public string? menu, name; public IntPtr smallIcon; }
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern ushort RegisterClassExW(ref WndClass c);
    [DllImport("kernel32", CharSet = CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr mod, string name);
    [DllImport("gdi32")] static extern IntPtr GetStockObject(int i);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowExW(int ex, string cls, string name, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
    [DllImport("user32")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
    [DllImport("user32")] static extern bool GetLayeredWindowAttributes(IntPtr h, out uint key, out byte alpha, out uint flags);
    [DllImport("user32")] static extern bool GetWindowRect(IntPtr h, out Native.Rc r);
    [DllImport("user32")] static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool SetPropW(IntPtr h, string name, IntPtr v);
}

/// The opening motion, shared by the launcher and its shadow so they move as one.
static class Motion
{
    public static void Play(UIElement e, ScaleTransform s)
    {
        var time = TimeSpan.FromMilliseconds(130);
        var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
        e.Opacity = 1;
        s.ScaleX = s.ScaleY = 1;
        var size = new System.Windows.Media.Animation.DoubleAnimation(0.965, 1, time) { EasingFunction = ease };
        e.BeginAnimation(UIElement.OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, time) { EasingFunction = ease });
        s.BeginAnimation(ScaleTransform.ScaleXProperty, size);
        s.BeginAnimation(ScaleTransform.ScaleYProperty, size);
    }

    public static void Set(UIElement e, ScaleTransform s, double opacity)
    {
        e.BeginAnimation(UIElement.OpacityProperty, null);
        s.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        s.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        e.Opacity = opacity;
    }

    public static void Soon(Action what, int ms = 50)
    {
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        t.Tick += (_, _) => { t.Stop(); what(); };
        t.Start();
    }
}
