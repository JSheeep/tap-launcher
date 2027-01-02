using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Winnow;

enum Catch { Picture, Text, Video, Color }

/// Pictures of the screen.
static class Shot
{
    [DllImport("user32")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32")] static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32")] static extern bool BitBlt(IntPtr to, int x, int y, int w, int h, IntPtr from, int fx, int fy, uint op);
    [DllImport("gdi32")] static extern IntPtr CreateDIBSection(IntPtr dc, ref Header h, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [StructLayout(LayoutKind.Sequential)] struct Header { public int size, w, h; public short planes, bits; public int comp, image, xp, yp, used, imp; }
    [StructLayout(LayoutKind.Sequential)] struct CursorInfo { public int size, flags; public IntPtr cursor; public Native.Pt at; }
    [StructLayout(LayoutKind.Sequential)] struct IconInfo { public bool icon; public int x, y; public IntPtr mask, color; }
    [DllImport("user32")] static extern bool GetCursorInfo(ref CursorInfo c);
    [DllImport("user32")] static extern bool GetIconInfo(IntPtr h, out IconInfo i);
    [DllImport("user32")] static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr icon, int w, int h, uint step, IntPtr brush, uint flags);

    /// Every monitor together.
    public static Native.Rc Everything
    {
        get { int x = Native.GetSystemMetrics(76), y = Native.GetSystemMetrics(77); return new() { L = x, T = y, R = x + Native.GetSystemMetrics(78), B = y + Native.GetSystemMetrics(79) }; }
    }

    /// Somewhere to copy the same part of the screen to again and again.
    public sealed class Canvas : IDisposable
    {
        readonly IntPtr screen = GetDC(0), dc, bmp, old;
        readonly Native.Rc from;
        public readonly IntPtr Bits; // four bytes a pixel, from the top
        public readonly int W, H;

        public Canvas(Native.Rc r)
        {
            (from, W, H) = (r, r.R - r.L, r.B - r.T);
            dc = CreateCompatibleDC(screen);
            var h = new Header { size = 40, w = W, h = -H, planes = 1, bits = 32 };
            bmp = CreateDIBSection(dc, ref h, 0, out Bits, 0, 0);
            if (bmp == 0) throw new InvalidOperationException($"no room for {W} by {H}");
            old = SelectObject(dc, bmp);
        }

        /// Has something else draw on it.
        public bool Draw(Func<IntPtr, bool> how) => how(dc);

        public bool Take(bool pointer)
        {
            bool ok = BitBlt(dc, 0, 0, W, H, screen, from.L, from.T, 0x40CC0020);
            if (!pointer) return ok;
            var c = new CursorInfo { size = Marshal.SizeOf<CursorInfo>() };
            if (GetCursorInfo(ref c) && (c.flags & 1) != 0 && GetIconInfo(c.cursor, out var i))
            {
                DrawIconEx(dc, c.at.X - i.x - from.L, c.at.Y - i.y - from.T, c.cursor, 0, 0, 0, 0, 3);
                if (i.mask != 0) DeleteObject(i.mask);
                if (i.color != 0) DeleteObject(i.color);
            }
            return ok;
        }

        public void Dispose()
        {
            SelectObject(dc, old);
            DeleteObject(bmp);
            DeleteDC(dc);
            ReleaseDC(0, screen);
        }
    }

    public static BitmapSource Of(Native.Rc r)
    {
        using var c = new Canvas(r);
        c.Take(false);
        var b = BitmapSource.Create(c.W, c.H, 96, 96, PixelFormats.Bgr32, null, c.Bits, c.W * c.H * 4, c.W * 4);
        b.Freeze();
        return b;
    }

    /// Where they go unless you chose another folder.
    public static string Usual(bool video) => System.IO.Path.Combine(Environment.GetFolderPath(video ? Environment.SpecialFolder.MyVideos : Environment.SpecialFolder.MyPictures), video ? "Screen Recordings" : "Screenshots");

    /// A name for a new one. When the chosen folder can't be reached, like on a drive that isn't there, it goes to the usual one.
    public static (string path, bool elsewhere) Name(bool video, string chosen)
    {
        if (chosen != "")
            try { return (In(chosen, video), false); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { Log.Write("the chosen folder", ex); }
        return (In(Usual(video), video), chosen != "");
    }

    static string In(string dir, bool video)
    {
        string ending = video ? ".mp4" : ".png", stem = System.IO.Path.Combine(dir, $"{(video ? "Recording" : "Screenshot")} {DateTime.Now:yyyy-MM-dd HH.mm.ss}");
        Directory.CreateDirectory(dir);
        string path = stem + ending;
        for (int n = 2; File.Exists(path); n++) path = $"{stem} ({n}){ending}";
        return path;
    }

    public static byte[] Png(BitmapSource b)
    {
        var e = new PngBitmapEncoder();
        e.Frames.Add(BitmapFrame.Create(b));
        using var m = new MemoryStream();
        e.Save(m);
        return m.ToArray();
    }
}

/// Covers the screen with a still of itself, to click a window or drag an area on.
sealed class CaptureView : Window
{
    static readonly Brush accent = new SolidColorBrush(Color.FromRgb(0xE8, 0x74, 0x4A));
    static CaptureView? now;
    public static bool Showing => now != null;

    readonly Native.Rc all;
    readonly BitmapSource still;
    readonly List<Native.Rc> windows;
    readonly Action<Catch, Native.Rc, BitmapSource> done;
    readonly System.Windows.Shapes.Path shade = new() { Fill = new SolidColorBrush(Color.FromArgb(0x78, 0, 0, 0)) };
    readonly Rectangle frame = new() { Stroke = accent, StrokeThickness = 2, RadiusX = 3, RadiusY = 3 };
    readonly Border size, bar, near;
    readonly TextBlock hint, code = new() { FontSize = 13, FontWeight = FontWeights.Medium, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 1) };
    readonly Image zoomed = new() { Width = 143, Height = 143, Stretch = Stretch.Fill };
    readonly TextBlock sizeText = new() { FontSize = 12 };
    readonly Canvas board = new();
    readonly Image picture = new();
    readonly List<Button> modes = [];
    Catch mode;
    Native.Pt? start;
    bool dragging, ending;
    Native.Rc picked;

    public static void Open(Catch mode, Action<Catch, Native.Rc, BitmapSource> done)
    {
        if (now != null) { now.Mode(mode); return; }
        try
        {
            var all = Shot.Everything;
            var still = Shot.Of(all);
            now = new CaptureView(mode, all, still, Others.Frames(), done);
            now.Show();
        }
        catch (Exception ex) { Log.Write("capture", ex); now?.Close(); now = null; }
    }

    CaptureView(Catch mode, Native.Rc all, BitmapSource still, List<Native.Rc> windows, Action<Catch, Native.Rc, BitmapSource> done)
    {
        (this.all, this.still, this.windows, this.done) = (all, still, windows, done);
        Title = "Winnow capture";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        (Left, Top, Width, Height) = (0, 0, 200, 200);
        Background = Brushes.Black;
        Cursor = Cursors.Cross;
        Focusable = true;
        FocusVisualStyle = null;
        FontFamily = Look.Font;
        picture.Source = still;
        RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.NearestNeighbor);
        size = Plate(sizeText, new Thickness(8, 3, 8, 4));
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (what, glyph, name) in new[] { (Catch.Picture, Glyphs.Picture, "Screenshot"), (Catch.Text, Glyphs.Scan, "Select text"), (Catch.Video, Glyphs.Film, "Record"), (Catch.Color, Glyphs.Half, "Pick a color") })
        {
            var says = new TextBlock { Text = name, FontSize = 13, FontWeight = FontWeights.Medium, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
            says.SetResourceReference(TextBlock.ForegroundProperty, "Text");
            var b = new Button { Style = (Style)Application.Current.Resources["Flat"], Height = 34, Padding = new Thickness(12, 0, 12, 0), Cursor = Cursors.Arrow, Content = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 0, 12, 0), Children = { Launcher.Draw(glyph, 16, "Text"), says } } };
            AutomationProperties.SetName(b, name);
            b.Click += (_, _) => Mode(what);
            modes.Add(b);
            row.Children.Add(b);
        }
        hint = new TextBlock { FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 12, 0) };
        hint.SetResourceReference(TextBlock.ForegroundProperty, "Mut");
        row.Children.Add(hint);
        foreach (var (word, color, after) in new[] { ("Leave", "Mut", 7), ("Esc", "Text", 12) })
        {
            var w = new TextBlock { Text = word, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, after, 0) };
            w.SetResourceReference(TextBlock.ForegroundProperty, color);
            row.Children.Add(w);
        }
        bar = Plate(row, new Thickness(5));
        // Beside the mouse while picking a color: 11 by 11 pixels, with the one it's about in the middle.
        code.SetResourceReference(TextBlock.ForegroundProperty, "Text");
        RenderOptions.SetBitmapScalingMode(zoomed, BitmapScalingMode.NearestNeighbor);
        var middle = new Border { Width = 15, Height = 15, BorderBrush = Brushes.White, BorderThickness = new Thickness(1.5), Child = new Border { BorderBrush = Brushes.Black, BorderThickness = new Thickness(1) } };
        near = Plate(new StackPanel { Children = { new Grid { Children = { zoomed, middle } }, code } }, new Thickness(5));
        near.IsHitTestVisible = false;
        foreach (UIElement e in new UIElement[] { picture, shade, frame, size, bar, near }) board.Children.Add(e);
        foreach (UIElement e in new UIElement[] { picture, shade, frame, size }) e.IsHitTestVisible = false;
        board.Background = Brushes.Transparent;
        Content = board;
        Mode(mode);
        SourceInitialized += (_, _) =>
        {
            var h = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            System.Windows.Interop.HwndSource.FromHwnd(h)!.AddHook((IntPtr _, int msg, IntPtr _, IntPtr _, ref bool handled) => { if (msg == 0x2E0) handled = true; if (msg == 0x312) { Back(); handled = true; } return 0; }); // 2E0: one size, whatever each monitor's scaling is
            RegisterHotKey(h, 1, 0x4000, 0x1B); // Esc has to work even if another app keeps the keyboard
            Native.SetWindowLongPtr(h, -20, Native.GetWindowLongPtr(h, -20) | 0x80);
            Native.SetWindowPos(h, -1, all.L, all.T, all.R - all.L, all.B - all.T, 0x10);
        };
        ContentRendered += (_, _) =>
        {
            var h = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            Native.SetWindowPos(h, -1, all.L, all.T, all.R - all.L, all.B - all.T, 0);
            Front(5);
            Lay();
        };
        SizeChanged += (_, _) => Lay();
        MouseMove += (_, _) => Moved();
        MouseLeftButtonDown += (_, e) => { if (bar.IsMouseOver) return; start = At(); dragging = false; CaptureMouse(); e.Handled = true; };
        MouseLeftButtonUp += (_, _) =>
        {
            if (start == null) return;
            Moved();
            var r = picked; // before letting go of the mouse: that counts as a move, and without a start it picks the window underneath
            start = null;
            ReleaseMouseCapture();
            Finish(r);
        };
        MouseRightButtonUp += (_, _) => Close();
        Deactivated += (_, _) => { if (start == null && IsLoaded && !ending) Close(); };
        Closing += (_, _) => ending = true; // closing it also takes it from the front
        PreviewKeyDown += (_, e) =>
        {
            e.Handled = true;
            if (e.Key == Key.Escape) Back();
            else if (e.Key == Key.Tab) Mode((Catch)(((int)this.mode + (Keyboard.Modifiers == ModifierKeys.Shift ? 3 : 1)) % 4));
            else if (e.Key is >= Key.D1 and <= Key.D4 && Keyboard.Modifiers == ModifierKeys.None) Mode((Catch)(e.Key - Key.D1));
            else if (e.Key == Key.Enter) { if (this.mode == Catch.Color) { Moved(); Finish(picked); } else Finish(Monitor(At())); }
        };
        Closed += (_, _) => { if (now == this) now = null; };
    }

    [DllImport("user32")] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk); // gone with the window

    void Back() { if (ending) return; if (start != null) { start = null; dragging = false; ReleaseMouseCapture(); Moved(); } else Close(); }

    /// The same as Winnow itself does: a key that means nothing, so Windows lets it come to the front.
    void Front(int tries)
    {
        if (now != this) return;
        var h = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        if (Native.GetForegroundWindow() != h)
        {
            Native.Send(Native.Key(WinKey.Unassigned, false), Native.Key(WinKey.Unassigned, true));
            Native.Focus(h);
            Activate();
        }
        Keyboard.Focus(this);
        if (tries > 0) Motion.Soon(() => Front(tries - 1), 60);
    }

    static Border Plate(UIElement inside, Thickness pad)
    {
        var b = new Border { CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1), Padding = pad, Child = inside };
        b.SetResourceReference(Border.BackgroundProperty, "Bg");
        b.SetResourceReference(Border.BorderBrushProperty, "Edge");
        if (inside is TextBlock t) t.SetResourceReference(TextBlock.ForegroundProperty, "Text");
        return b;
    }

    void Mode(Catch to)
    {
        mode = to;
        for (int i = 0; i < modes.Count; i++) if (i == (int)to) modes[i].SetResourceReference(BackgroundProperty, "Pick"); else modes[i].Background = Brushes.Transparent;
        hint.Text = to == Catch.Color ? "Click to copy a color" : "Click a window or drag an area";
        if (IsLoaded) Moved();
    }

    double Scale => VisualTreeHelper.GetDpi(this).DpiScaleX;
    Native.Pt At() { Native.GetCursorPos(out var p); return p; }

    Native.Rc Monitor(Native.Pt p)
    {
        var mi = new Native.MonitorInfo { size = Marshal.SizeOf<Native.MonitorInfo>() };
        return Native.GetMonitorInfoW(Native.MonitorFromPoint(p, 2), ref mi) ? mi.monitor : all;
    }

    static Native.Rc Within(Native.Rc a, Native.Rc b) => new() { L = Math.Max(a.L, b.L), T = Math.Max(a.T, b.T), R = Math.Min(a.R, b.R), B = Math.Min(a.B, b.B) };

    void Lay()
    {
        double s = Scale;
        (picture.Width, picture.Height) = (still.PixelWidth / s, still.PixelHeight / s);
        Moved();
    }

    void Moved()
    {
        var p = At();
        if (mode == Catch.Color) { Magnify(p); return; }
        near.Visibility = Visibility.Collapsed;
        shade.Visibility = frame.Visibility = Visibility.Visible;
        if (start is { } a)
        {
            if (Math.Abs(p.X - a.X) > 4 || Math.Abs(p.Y - a.Y) > 4) dragging = true;
            if (dragging) picked = Within(new() { L = Math.Min(a.X, p.X), T = Math.Min(a.Y, p.Y), R = Math.Max(a.X, p.X), B = Math.Max(a.Y, p.Y) }, all);
        }
        else
        {
            var on = Monitor(p);
            picked = windows.Where(w => p.X >= w.L && p.X < w.R && p.Y >= w.T && p.Y < w.B).Select(w => Within(w, on)).Append(on).First(); // the part of it you can see on this monitor
        }
        Show(picked);
    }

    void Magnify(Native.Pt p)
    {
        dragging = false;
        shade.Visibility = frame.Visibility = size.Visibility = Visibility.Collapsed;
        near.Visibility = Visibility.Visible;
        const int side = 11;
        int x = Math.Clamp(p.X, all.L, all.R - 1) - all.L, y = Math.Clamp(p.Y, all.T, all.B - 1) - all.T;
        picked = new() { L = x + all.L, T = y + all.T, R = x + all.L + 1, B = y + all.T + 1 };
        // At the edge of the screen there's nothing further out, so those stay black.
        var bits = new byte[side * side * 4];
        int l = Math.Max(0, x - side / 2), t = Math.Max(0, y - side / 2), w = Math.Min(still.PixelWidth, x + side / 2 + 1) - l, h = Math.Min(still.PixelHeight, y + side / 2 + 1) - t;
        still.CopyPixels(new Int32Rect(l, t, w, h), bits, side * 4, ((t - y + side / 2) * side + l - x + side / 2) * 4);
        zoomed.Source = BitmapSource.Create(side, side, 96, 96, PixelFormats.Bgr32, null, bits, side * 4);
        int mid = side * side / 2 * 4;
        code.Text = $"#{bits[mid + 2]:X2}{bits[mid + 1]:X2}{bits[mid]:X2}";
        near.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double s = Scale, nw = near.DesiredSize.Width, nh = near.DesiredSize.Height;
        var on = Monitor(p);
        double px = (p.X - all.L) / s, py = (p.Y - all.T) / s;
        Canvas.SetLeft(near, px + 22 + nw > (on.R - all.L) / s ? px - 22 - nw : px + 22);
        Canvas.SetTop(near, py + 22 + nh > (on.B - all.T) / s ? py - 22 - nh : py + 22);
        PlaceBar(on);
    }

    void PlaceBar(Native.Rc on)
    {
        double s = Scale;
        bar.Visibility = dragging ? Visibility.Collapsed : Visibility.Visible;
        bar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(bar, ((on.L + on.R) / 2.0 - all.L) / s - bar.DesiredSize.Width / 2);
        double low = (on.B - all.T) / s - 40;
        // Above an alert that's there, so that one can still be read.
        if (Shelf.Above is { } card && card.X >= on.L && card.X < on.R && card.Y >= on.T && card.Y < on.B) low = Math.Min(low, (card.Y - all.T) / s - 12);
        Canvas.SetTop(bar, low - bar.DesiredSize.Height);
    }

    void Show(Native.Rc r)
    {
        double s = Scale;
        var hole = new Rect((r.L - all.L) / s, (r.T - all.T) / s, Math.Max(0, r.R - r.L) / s, Math.Max(0, r.B - r.T) / s);
        shade.Data = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(0, 0, (all.R - all.L) / s, (all.B - all.T) / s)), new RectangleGeometry(hole));
        (frame.Width, frame.Height) = (hole.Width, hole.Height);
        Canvas.SetLeft(frame, hole.X);
        Canvas.SetTop(frame, hole.Y);
        sizeText.Text = $"{r.R - r.L} × {r.B - r.T}";
        size.Visibility = dragging ? Visibility.Visible : Visibility.Collapsed;
        size.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var on = Monitor(At());
        double bottom = (on.B - all.T) / s;
        Canvas.SetLeft(size, Math.Min(hole.Right - size.DesiredSize.Width, (on.R - all.L) / s - size.DesiredSize.Width));
        Canvas.SetTop(size, hole.Bottom + 6 + size.DesiredSize.Height < bottom ? hole.Bottom + 6 : hole.Bottom - size.DesiredSize.Height - 6);
        PlaceBar(on);
    }

    void Finish(Native.Rc r)
    {
        if (ending) return;
        if (mode != Catch.Color && (r.R - r.L < 8 || r.B - r.T < 8)) { dragging = false; Moved(); return; }
        var part = new CroppedBitmap(still, new Int32Rect(r.L - all.L, r.T - all.T, r.R - r.L, r.B - r.T));
        part.Freeze();
        var what = mode;
        (start, ending) = (null, true);
        Close();
        done(what, r, part);
    }
}
