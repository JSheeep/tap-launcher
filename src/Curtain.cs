using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Winnow;

/// A picture of a window, held over it for a moment while something is typed into it that nobody needs to watch.
sealed class Curtain : IDisposable
{
    [DllImport("user32")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint how);
    [DllImport("user32")] static extern bool GetWindowRect(IntPtr h, out Native.Rc r);
    [DllImport("user32")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32")] static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
    [DllImport("gdi32")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32")] static extern bool DeleteObject(IntPtr o);
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out Native.Rc r, int size);
    [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);

    readonly Window window;
    Curtain(Window w) => window = w;

    /// Not for the interface's thread. Null when there's no good picture, and then you see what happens.
    public static Curtain? Over(IntPtr h)
    {
        try
        {
            if (Application.Current?.Dispatcher is not { } ui || !GetWindowRect(h, out var all) || DwmGetWindowAttribute(h, 9, out Native.Rc seen, 16) != 0) return null;
            if (Take(h, all, seen) is not { } picture) return null;
            Curtain? made = null;
            var up = new System.Threading.ManualResetEventSlim();
            ui.Invoke(() =>
            {
                var w = new Window
                {
                    Title = "Winnow curtain", WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Topmost = true, IsHitTestVisible = false,
                    Background = Brushes.Black, Left = 0, Top = 0, Width = 10, Height = 10, Content = new Image { Source = picture, Stretch = Stretch.Fill }
                };
                var it = new WindowInteropHelper(w).EnsureHandle();
                Native.SetWindowLongPtr(it, -20, Native.GetWindowLongPtr(it, -20) | 0x080000A0); // no focus, not in Alt+Tab, and browsers don't count it as covering them
                int hidden = 1, shown = 0;
                DwmSetWindowAttribute(it, 13, ref hidden, 4); // until it's drawn, or it would flash
                w.ContentRendered += (_, _) => { DwmSetWindowAttribute(it, 13, ref shown, 4); up.Set(); };
                w.Show();
                Native.SetWindowPos(it, -1, seen.L, seen.T, seen.R - seen.L, seen.B - seen.T, 0x10);
                made = new(w);
                Motion.Soon(w.Close, 5000); // whatever happens
            });
            up.Wait(300);
            return made;
        }
        catch (Exception ex) { Log.Write("curtain", ex); return null; }
    }

    static BitmapSource? Take(IntPtr h, Native.Rc all, Native.Rc seen)
    {
        int w = all.R - all.L, t = all.B - all.T;
        if (w < 50 || t < 50) return null;
        IntPtr screen = GetDC(0), dc = CreateCompatibleDC(screen), bmp = CreateCompatibleBitmap(screen, w, t), old = SelectObject(dc, bmp);
        try
        {
            if (!PrintWindow(h, dc, 2)) return null; // 2: also what the graphics card draws
            SelectObject(dc, old);
            var p = new FormatConvertedBitmap(Imaging.CreateBitmapSourceFromHBitmap(bmp, 0, new Int32Rect(seen.L - all.L, seen.T - all.T, seen.R - seen.L, seen.B - seen.T), BitmapSizeOptions.FromEmptyOptions()), PixelFormats.Bgr32, null, 0);
            // Some windows only give a black or white rectangle.
            var row = new byte[p.PixelWidth * 4];
            bool same = true;
            int first = -1;
            for (int y = 0; y < p.PixelHeight && same; y += Math.Max(1, p.PixelHeight / 24))
            {
                p.CopyPixels(new Int32Rect(0, y, p.PixelWidth, 1), row, row.Length, 0);
                for (int x = 0; x < row.Length && same; x += 28) { int c = row[x] | row[x + 1] << 8 | row[x + 2] << 16; if (first < 0) first = c; same = c == first; }
            }
            if (same) return null;
            p.Freeze();
            return p;
        }
        finally { SelectObject(dc, old); DeleteObject(bmp); DeleteDC(dc); ReleaseDC(0, screen); }
    }

    public void Dispose() => window.Dispatcher.BeginInvoke(window.Close);
}
