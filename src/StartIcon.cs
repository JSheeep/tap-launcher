using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Winnow;

/// Where Start's button is on each taskbar, as Windows describes it to screen readers.
static class StartSpot
{
    static readonly ConcurrentDictionary<IntPtr, AutomationElement> found = new();
    static int failed;

    /// Null when it can't tell. Never call this from a mouse hook or the interface: it waits for the taskbar to answer.
    public static Native.Rc? Of(IntPtr bar)
    {
        try
        {
            if (!found.TryGetValue(bar, out var button))
            {
                button = AutomationElement.FromHandle(bar).FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "StartButton"));
                if (button == null) { if (Interlocked.Exchange(ref failed, 1) == 0) Log.Write("start: couldn't find its button"); return null; }
                found[bar] = button;
            }
            var r = button.Current.BoundingRectangle;
            return r.IsEmpty || r.Width < 4 ? null : new() { L = (int)r.Left, T = (int)r.Top, R = (int)r.Right, B = (int)r.Bottom };
        }
        catch (Exception ex)
        {
            found.TryRemove(bar, out _); // the taskbar restarted
            if (Interlocked.Exchange(ref failed, 1) == 0) Log.Write("start button", ex);
            return null;
        }
    }
}

/// Winnow's icon over the Windows logo on the taskbar. Windows has no setting for that logo, and changing it for real would mean
/// putting code inside the taskbar. This is only a small picture on top: it lets clicks through, and goes away with Winnow.
sealed class StartIcon
{
    delegate void WinEvent(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint thread, uint time);
    [StructLayout(LayoutKind.Sequential)] struct Size2 { public int w, h; }
    [StructLayout(LayoutKind.Sequential)] struct Blend { public byte op, flags, alpha, format; }
    [StructLayout(LayoutKind.Sequential)] struct Info { public int size, w, h; public short planes, bits; public int compression, image, x, y, used, important; }
    [DllImport("user32")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEvent fn, uint pid, uint tid, uint flags);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowExW(int ex, string cls, string name, uint style, int x, int y, int w, int h, IntPtr owner, IntPtr menu, IntPtr inst, IntPtr p);
    [DllImport("user32")] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr screen, ref Native.Pt at, ref Size2 size, IntPtr from, ref Native.Pt start, uint key, ref Blend blend, uint flags);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string cls, string? name);
    [DllImport("user32")] static extern IntPtr WindowFromPoint(Native.Pt p);
    [DllImport("user32")] static extern IntPtr GetAncestor(IntPtr h, uint which);
    [DllImport("user32")] static extern IntPtr GetWindow(IntPtr h, uint which);
    [DllImport("user32")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32")] static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32")] static extern IntPtr CreateDIBSection(IntPtr dc, ref Info i, uint use, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32")] static extern bool BitBlt(IntPtr to, int x, int y, int w, int h, IntPtr from, int fx, int fy, uint op);
    [DllImport("dwmapi")] static extern int DwmFlush();

    /// One taskbar's picture.
    sealed class Cover { public IntPtr Window; public int Width, Height, Tile; public Native.Pt Logo, At; public bool Shown, Dark; }

    static volatile bool on;
    static readonly AutoResetEvent wake = new(false);
    public static bool On { get => on; set { if (on == value) return; on = value; wake.Set(); } }
    static readonly ConcurrentDictionary<IntPtr, IntPtr> ours = new(); // picture to taskbar
    /// The taskbar under one of these pictures, or the window itself when it isn't one.
    public static IntPtr Beneath(IntPtr window) => ours.GetValueOrDefault(window, window);

    readonly Launcher launcher;
    readonly WinEvent heard;
    readonly Dictionary<IntPtr, Cover> covers = [];
    long quickUntil;
    bool told;

    public StartIcon(Launcher launcher)
    {
        this.launcher = launcher;
        // Clicking the taskbar brings it above the picture, and opening or closing an app moves the button.
        heard = (_, _, _, _, _, _, _) => { if (On) { Interlocked.Exchange(ref quickUntil, Environment.TickCount64 + 600); wake.Set(); } };
        SetWinEventHook(3, 3, IntPtr.Zero, heard, 0, 0, 0);
        new Thread(Loop) { IsBackground = true, Name = "start-icon" }.Start();
    }

    void Loop()
    {
        while (true)
        {
            bool quick = Environment.TickCount64 < Interlocked.Read(ref quickUntil);
            wake.WaitOne(!On && covers.Count == 0 ? 1000 : quick ? 15 : 120);
            try { if (On) Update(); else Clear(); }
            catch (Exception ex) { if (!told) { told = true; Log.Write("start icon", ex); } }
        }
    }

    void Clear()
    {
        foreach (var c in covers.Values) { Hide(c); ours.TryRemove(c.Window, out _); launcher.Dispatcher.BeginInvoke(() => DestroyWindow(c.Window)); }
        covers.Clear();
    }
    [DllImport("user32")] static extern bool DestroyWindow(IntPtr h);

    static IEnumerable<IntPtr> Bars()
    {
        foreach (var cls in new[] { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" })
            for (IntPtr h = 0; (h = FindWindowExW(0, h, cls, null)) != 0;) yield return h;
    }

    void Update()
    {
        var bars = Bars().ToList();
        bool dark = Config.TaskbarIsDark;
        foreach (var gone in covers.Keys.Except(bars).ToList()) { Hide(covers[gone]); ours.TryRemove(covers[gone].Window, out _); covers.Remove(gone); }
        foreach (var bar in bars)
        {
            covers.TryGetValue(bar, out var c);
            // Something may be over the taskbar, like a game, or it's tucked away. Then the picture would float over that.
            if (StartSpot.Of(bar) is not { } r || Beneath(GetAncestor(WindowFromPoint(new() { X = (r.L + r.R) / 2, Y = (r.T + r.B) / 2 }), 2)) != bar) { if (c != null) Hide(c); continue; }
            int w = r.R - r.L, h = r.B - r.T;
            if (c == null || c.Width != w || c.Height != h)
            {
                if (c == null)
                {
                    c = new();
                    c.Window = launcher.Dispatcher.Invoke(() => CreateWindowExW(0x080800A8, "Static", "Winnow start icon", 0x80000000, 0, 0, 1, 1, 0, 0, 0, 0)); // on top, click-through, never in front
                    if (c.Window == 0) return;
                    covers[bar] = c;
                    ours[c.Window] = bar;
                }
                Hide(c);
                DwmFlush(); DwmFlush();
                var (left, top, size) = Logo(r) ?? Guess(w, h);
                (c.Width, c.Height) = (w, h);
                c.Tile = (int)Math.Ceiling(size * 1.14); // enough for its round corners to hide the logo's square ones
                c.Logo = new() { X = left - (c.Tile - size) / 2, Y = top - (c.Tile - size) / 2 };
                c.At = new() { X = int.MinValue };
                Paint(c, r, c.Dark = dark);
            }
            else if (c.Dark != dark) Paint(c, r, c.Dark = dark); // Windows switched between light and dark
            var at = new Native.Pt { X = r.L + c.Logo.X, Y = r.T + c.Logo.Y };
            bool moved = at.X != c.At.X || at.Y != c.At.Y;
            if (moved) Interlocked.Exchange(ref quickUntil, Environment.TickCount64 + 400); // it slides, so keep up
            if (!moved && c.Shown && (launcher.IsOpen || !Above(bar, c.Window))) continue;
            c.At = at;
            Native.SetWindowPos(c.Window, launcher.IsOpen && c.Shown ? 0 : -1, at.X, at.Y, 0, 0, 0x4000u | 0x40 | 0x10 | 1 | (launcher.IsOpen && c.Shown ? 4u : 0));
            c.Shown = true;
        }
    }

    static bool Above(IntPtr bar, IntPtr picture)
    {
        int n = 0;
        for (var h = GetWindow(picture, 3); h != 0 && n++ < 400; h = GetWindow(h, 3)) if (h == bar) return true;
        return false;
    }

    static void Hide(Cover c) { if (c.Shown) Native.SetWindowPos(c.Window, 0, 0, 0, 0, 0, 0x80 | 0x17); c.Shown = false; }

    static (int, int, int) Guess(int w, int h) { int size = (int)Math.Round(h * 0.46); return ((w - size) / 2, (h - size) / 2, size); }

    /// Finds the logo by its blue, since its size and place differ with scaling and with the taskbar's own settings.
    static unsafe (int left, int top, int size)? Logo(Native.Rc r)
    {
        int w = r.R - r.L, h = r.B - r.T;
        if (w is < 8 or > 400 || h is < 8 or > 400) return null;
        IntPtr screen = GetDC(0), dc = CreateCompatibleDC(screen), bmp = Sheet(dc, w, h, out var bits), was = SelectObject(dc, bmp);
        try
        {
            if (!BitBlt(dc, 0, 0, w, h, screen, r.L, r.T, 0x00CC0020)) return null;
            int l = w, t = h, right = -1, bottom = -1, n = 0;
            var p = (byte*)bits;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    var c = p + (y * w + x) * 4;
                    if (c[0] < 120 || c[0] - c[2] < 70) continue; // blue, green, red
                    n++; l = Math.Min(l, x); right = Math.Max(right, x); t = Math.Min(t, y); bottom = Math.Max(bottom, y);
                }
            int across = right - l + 1, down = bottom - t + 1;
            if (n < 40 || Math.Abs(across - down) > 3 || across < h / 5 || across > h * 3 / 4) { Log.Write($"start icon: no logo in {w}x{h}, {n} blue in {across}x{down}"); return null; }
            return (l, t, Math.Max(across, down));
        }
        finally { SelectObject(dc, was); DeleteObject(bmp); DeleteDC(dc); ReleaseDC(0, screen); }
    }

    static IntPtr Sheet(IntPtr dc, int w, int h, out IntPtr bits)
    {
        var i = new Info { size = 40, w = w, h = -h, planes = 1, bits = 32 };
        return CreateDIBSection(dc, ref i, 0, out bits, 0, 0);
    }

    void Paint(Cover c, Native.Rc r, bool dark)
    {
        var pixels = launcher.Dispatcher.Invoke(() => Picture(c.Tile, dark));
        IntPtr screen = GetDC(0), dc = CreateCompatibleDC(screen), bmp = Sheet(dc, c.Tile, c.Tile, out var bits), was = SelectObject(dc, bmp);
        Marshal.Copy(pixels, 0, bits, pixels.Length);
        var at = new Native.Pt { X = r.L + c.Logo.X, Y = r.T + c.Logo.Y };
        var size = new Size2 { w = c.Tile, h = c.Tile };
        var zero = default(Native.Pt);
        var blend = new Blend { alpha = 255, format = 1 };
        if (!UpdateLayeredWindow(c.Window, screen, ref at, ref size, dc, ref zero, 0, ref blend, 2)) Log.Write("start icon: couldn't draw it");
        SelectObject(dc, was); DeleteObject(bmp); DeleteDC(dc); ReleaseDC(0, screen);
    }

    /// The app's icon at exactly this many pixels, from the drawing closest to it.
    static byte[] Picture(int size, bool dark)
    {
        var frames = BitmapDecoder.Create(new Uri(Path.Combine(AppContext.BaseDirectory, dark ? "winnow-dark.ico" : "winnow.ico")), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames;
        var best = frames.Where(f => f.PixelWidth >= size).MinBy(f => f.PixelWidth) ?? frames.MaxBy(f => f.PixelWidth)!;
        // Icons keep a little air around the edge. Here the tile itself should be the asked size.
        int w = best.PixelWidth, l = w, right = -1;
        var all = new byte[w * w * 4];
        new FormatConvertedBitmap(best, PixelFormats.Bgra32, null, 0).CopyPixels(all, w * 4, 0);
        for (int x = 0; x < w; x++) if (all[(w / 2 * w + x) * 4 + 3] > 127) { l = Math.Min(l, x); right = Math.Max(right, x); }
        double scale = right > l ? size / (double)(right - l + 1) : size / (double)w;
        var v = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality);
        using (var d = v.RenderOpen()) d.DrawImage(best, new Rect(right > l ? -l * scale : 0, right > l ? -l * scale : 0, w * scale, w * scale));
        var to = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        to.Render(v);
        var res = new byte[size * size * 4];
        to.CopyPixels(res, size * 4, 0);
        return res;
    }
}
