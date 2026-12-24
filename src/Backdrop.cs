using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Tap;

/// What makes the launcher float: a light dim over the monitor, and a soft shadow just behind the window.
/// Both let clicks through and never take focus.
sealed class Backdrop
{
    const int Reach = 96, Core = 96;         // how far the shadow spreads, and how much of its inside is drawn
    const double DimTo = 0.13;
    const int PassThrough = 0x080000A0;      // no-activate, tool window, transparent to clicks
    const uint Quiet = 0x10, Show = 0x40, Hide = 0x80 | 0x13;

    readonly HwndSource shadow;
    readonly IntPtr dim;
    readonly DispatcherTimer fade = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(15) };
    readonly bool canDim;
    double level;
    bool dimming;

    /// The launcher is owned by the shadow, and the shadow by the dim. Windows always keeps an owned window above its owner.
    public IntPtr Owner => shadow.Handle;

    public Backdrop()
    {
        // A plain black rectangle, made without WPF because WPF removes the style that makes it see-through.
        var c = new WndClass { size = Marshal.SizeOf<WndClass>(), proc = GetProcAddress(Native.GetModuleHandleW("user32.dll"), "DefWindowProcW"), brush = GetStockObject(4), name = "TapDim" };
        RegisterClassExW(ref c);
        dim = CreateWindowExW(PassThrough | 0x80000 | 8, "TapDim", "Tap dim", 0x80000000, 0, 0, 1, 1, 0, 0, 0, 0);
        // Only shown if Windows confirms it is see-through. Otherwise it would black out the screen.
        canDim = SetLayeredWindowAttributes(dim, 0, 0, 2) && GetLayeredWindowAttributes(dim, out _, out byte a, out uint f) && a == 0 && f == 2;
        SetPropW(dim, "NonRudeHWND", 1); // tells the taskbar this isn't a full-screen app
        shadow = new HwndSource(new HwndSourceParameters("Tap shadow", 1, 1) { WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = PassThrough | 8, UsesPerPixelOpacity = true, ParentWindow = dim, PositionX = -32000, PositionY = -32000 })
        { RootVisual = NineSlice() };
        fade.Tick += (_, _) =>
        {
            level = Math.Min(DimTo, level + DimTo / 6);
            SetLayeredWindowAttributes(dim, 0, (byte)(level * 255), 2);
            if (level >= DimTo) fade.Stop();
        };
    }

    /// Places both behind the launcher. Safe to call again whenever it moves or changes size.
    public void Follow(IntPtr window, Native.Rc monitor, bool withDim)
    {
        if (!GetWindowRect(window, out var r)) return;
        GetDpi(window, out double scale);
        int pad = (int)Math.Round(Reach * scale);
        Native.SetWindowPos(shadow.Handle, window, r.L - pad, r.T - pad, r.R - r.L + pad * 2, r.B - r.T + pad * 2, Quiet | Show);
        if (!withDim || !canDim) return;
        Native.SetWindowPos(dim, shadow.Handle, monitor.L, monitor.T, monitor.R - monitor.L, monitor.B - monitor.T, Quiet | Show);
        if (dimming) return;
        dimming = true;
        level = SystemParameters.ClientAreaAnimation ? 0 : DimTo;
        SetLayeredWindowAttributes(dim, 0, (byte)(level * 255), 2);
        if (level < DimTo) fade.Start();
    }

    public void Clear(bool dimOnly = false)
    {
        fade.Stop();
        dimming = false;
        SetLayeredWindowAttributes(dim, 0, 0, 2);
        Native.SetWindowPos(dim, IntPtr.Zero, 0, 0, 0, 0, Hide | 4);
        if (!dimOnly) Native.SetWindowPos(shadow.Handle, IntPtr.Zero, 0, 0, 0, 0, Hide | 4);
    }

    /// The shadow is drawn once and cut into nine pieces: corners stay fixed while the sides stretch,
    /// so the launcher can grow and shrink as you type without redrawing a blur.
    static UIElement NineSlice()
    {
        const int side = Reach + Core, full = side * 2 + 1;
        var img = Draw(full);
        var g = new Grid();
        foreach (var len in new[] { new GridLength(side), new GridLength(1, GridUnitType.Star), new GridLength(side) })
        {
            g.ColumnDefinitions.Add(new() { Width = len });
            g.RowDefinitions.Add(new() { Height = len });
        }
        int[] at = [0, side, side + 1], size = [side, 1, side];
        for (int y = 0; y < 3; y++)
            for (int x = 0; x < 3; x++)
            {
                var piece = new Image { Source = new CroppedBitmap(img, new Int32Rect(at[x], at[y], size[x], size[y])), Stretch = Stretch.Fill };
                Grid.SetColumn(piece, x);
                Grid.SetRow(piece, y);
                g.Children.Add(piece);
            }
        return g;
    }

    static BitmapSource Draw(int n)
    {
        // Two layers: a wide one for depth, and a tight one that defines the edge.
        (double blur, double drop, double dark)[] layers = [(30, 20, 0.34), (5, 2, 0.16)];
        var px = new byte[n * n * 4];
        foreach (var (blur, drop, dark) in layers)
        {
            double Cover(double p) => (Erf((p - Reach) / (blur * 1.4142)) + Erf((n - Reach - p) / (blur * 1.4142))) / 2;
            var row = new double[n];
            for (int x = 0; x < n; x++) row[x] = Cover(x + 0.5);
            for (int y = 0; y < n; y++)
            {
                double v = Cover(y + 0.5 - drop) * dark;
                for (int x = 0; x < n; x++)
                {
                    double under = px[(y * n + x) * 4 + 3] / 255.0, a = Math.Clamp(v * row[x], 0, 1);
                    px[(y * n + x) * 4 + 3] = (byte)Math.Round((under + a * (1 - under)) * 255);
                }
            }
        }
        // Nothing is drawn where the window itself sits (a rounded rectangle, a hair smaller than the window).
        const double inset = 1, round = 8;
        double lo = Reach + inset + round, hi = n - Reach - inset - round;
        for (int y = Reach; y < n - Reach; y++)
            for (int x = Reach; x < n - Reach; x++)
            {
                double dx = Math.Max(Math.Max(lo - x - 0.5, x + 0.5 - hi), 0), dy = Math.Max(Math.Max(lo - y - 0.5, y + 0.5 - hi), 0);
                double keep = Math.Clamp(Math.Sqrt(dx * dx + dy * dy) - round + 0.5, 0, 1);
                int i = (y * n + x) * 4 + 3;
                px[i] = (byte)(px[i] * keep);
            }
        var b = BitmapSource.Create(n, n, 96, 96, PixelFormats.Pbgra32, null, px, n * 4);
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
