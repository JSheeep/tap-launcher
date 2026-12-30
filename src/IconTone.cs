using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Winnow;

/// Redraws app icons in shades of one color, so they match each other and the launcher: the same size, a middle shade for the biggest part,
/// and light for what's on it.
sealed class IconTone
{
    readonly (double r, double g, double b)[] steps; // dark, middle, light
    readonly Dictionary<BitmapSource, BitmapSource> done = [];
    public string Key { get; }

    readonly double mid; // where between dark and light the biggest part of every icon goes
    bool bright;         // for the light theme, where a loose light part of an icon can't be seen

    IconTone(string key, double mid, params (double, double, double)[] steps) => (Key, this.mid, this.steps) = (key, mid, steps);

    /// For the light theme, with enough gray left in them to stand out on it.
    public static readonly IconTone Light = new("light", 0.42, (112, 112, 119), (160, 160, 167), (230, 230, 234)) { bright = true };
    /// For the dark theme, the same way around.
    public static readonly IconTone Dark = new("dark", 0.42, (42, 42, 47), (86, 86, 92), (190, 190, 195));

    public static IconTone Of(Color c, bool dark)
    {
        (double, double, double) To(double k, double white) => (c.R * k + (255 - c.R * k) * white, c.G * k + (255 - c.G * k) * white, c.B * k + (255 - c.B * k) * white);
        return new($"{c.R} {c.G} {c.B} {dark}", 0.25, To(0.28, 0.02), To(0.86, 0), To(1, 0.82)) { bright = !dark };
    }

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<BitmapSource, BitmapSource>[] quiet = [new(), new(), new(), new()];

    /// For the tray, without a color of its own: plain signs in the color of the text, and pictures in light grays. Keep: leaves pictures and
    /// colors as they are. A sign that's only white or black still changes, or it could vanish against the bar.
    public static BitmapSource Quiet(BitmapSource icon, bool dark, bool keep) => quiet[(dark ? 0 : 1) + (keep ? 2 : 0)].GetValue(icon, _ =>
    {
        int w = icon.PixelWidth, h = icon.PixelHeight, solid = 0;
        var px = new byte[w * h * 4];
        new FormatConvertedBitmap(icon, PixelFormats.Bgra32, null, 0).CopyPixels(px, w * 4, 0);
        var count = new int[256];
        double color = 0;
        for (int i = 0; i < px.Length; i += 4) if (px[i + 3] > 153) { color += Math.Max(px[i], Math.Max(px[i + 1], px[i + 2])) - Math.Min(px[i], Math.Min(px[i + 1], px[i + 2])); count[(int)(0.2126 * px[i + 2] + 0.7152 * px[i + 1] + 0.0722 * px[i])]++; solid++; }
        int Below(double share) { double sum = 0; for (int v = 0; v < 256; v++) if ((sum += count[v]) > solid * share) return v; return 255; }
        bool picture = solid > 0 && Below(0.92) - Below(0.08) > 45;
        if (keep && (picture || color > solid * 24)) return icon;
        if (picture) return new IconTone("quiet", 0.42, dark ? [(74, 74, 80), (150, 150, 156), (246, 246, 248)] : [(60, 60, 66), (104, 104, 110), (244, 244, 246)]).Paint(icon);
        byte ink = (byte)(dark ? 226 : 44);
        for (int i = 0; i < px.Length; i += 4) px[i] = px[i + 1] = px[i + 2] = ink;
        var res = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4);
        res.Freeze();
        return res;
    });

    public BitmapSource Paint(BitmapSource icon)
    {
        if (done.TryGetValue(icon, out var had)) return had;
        int w = icon.PixelWidth, h = icon.PixelHeight, n = w * h;
        var px = Filling(icon);

        // How light each part is, from this icon's darkest to its lightest.
        var part = new double[n];
        var count = new int[256];
        int solid = 0;
        for (int i = 0; i < n; i++)
        {
            part[i] = 0.2126 * px[i * 4 + 2] + 0.7152 * px[i * 4 + 1] + 0.0722 * px[i * 4];
            if (px[i * 4 + 3] > 153) { count[(int)part[i]]++; solid++; }
        }
        if (solid == 0) return done[icon] = icon;
        double Below(double share) { double sum = 0; for (int v = 0; v < 256; v++) if ((sum += count[v]) > solid * share) return v; return 255; }
        double low = Below(0.04), range = Math.Max(40, Below(0.96) - low);
        double Place(double v) => Math.Clamp((v - low) / range, 0, 1);

        // Most icons are a darker shape with something light on it. Ones that are the other way around, with nothing in between, are flipped to match.
        double body = Place(Below(0.5));
        int between = 0;
        for (int v = 0; v < 256; v++) if (Place(v) is > 0.22 and < 0.78) between += count[v];
        bool flip = body > 0.78 && between < solid * 0.22;
        if (flip) body = 1 - body;
        // Then the biggest part of every icon gets the same shade, so none of them stands out, and the rest keeps its distance from it.
        double down = Math.Min(2, mid / Math.Max(0.01, body)), up = Math.Min(2, (1 - mid) / Math.Max(0.01, 1 - body));

        for (int i = 0; i < n; i++)
        {
            double t = Place(part[i]);
            t = (flip ? 1 - t : t) - body;
            part[i] = Math.Clamp(mid + t * (t < 0 ? down : up), 0, 1) * 2;
        }
        bool tile = bright && IconTile.Needed(px, part, w, h);
        for (int i = 0; i < n; i++)
        {
            var c = Shade(tile ? 1.2 + part[i] * 0.4 : part[i]); // on a tile everything is lighter than the tile
            (px[i * 4], px[i * 4 + 1], px[i * 4 + 2]) = ((byte)c.b, (byte)c.g, (byte)c.r);
        }
        if (tile) px = IconTile.On(px, w, h, Shade(mid * 2)); else Round(px, w, h);
        var res = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4);
        res.Freeze();
        return done[icon] = res;
    }

    /// From 0, the darkest, over 1 in the middle to 2, the lightest.
    (double r, double g, double b) Shade(double t)
    {
        var (a, b) = t < 1 ? (steps[0], steps[1]) : (steps[1], steps[2]);
        if (t >= 1) t = Math.Min(1, t - 1);
        return (a.r + (b.r - a.r) * t, a.g + (b.g - a.g) * t, a.b + (b.b - a.b) * t);
    }

    /// Square tiles get the round corners the others already have.
    static void Round(byte[] px, int w, int h)
    {
        var (l, t, r, b) = Box(px, w, h);
        if (r < 0) return;
        double wide = r - l + 1, high = b - t + 1, side = Math.Min(wide, high), soft = side * 0.22;
        if (side < 8 || Math.Max(wide, high) > side * 1.08) return;
        int d = (int)(side * 0.05);
        foreach (var (x, y) in new[] { (l + d, t + d), (r - d, t + d), (l + d, b - d), (r - d, b - d) }) if (px[(y * w + x) * 4 + 3] < 200) return;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                double dx = Math.Max(Math.Max(l + soft - (x + .5), x + .5 - (r + 1 - soft)), 0), dy = Math.Max(Math.Max(t + soft - (y + .5), y + .5 - (b + 1 - soft)), 0);
                if (dx > 0 && dy > 0) px[(y * w + x) * 4 + 3] = (byte)(px[(y * w + x) * 4 + 3] * Math.Clamp(soft - Math.Sqrt(dx * dx + dy * dy) + .5, 0, 1));
            }
    }

    /// Where there's something to see, leaving out shadows. Right is -1 when there's nothing.
    static (int left, int top, int right, int bottom) Box(byte[] px, int w, int h)
    {
        int l = w, t = h, r = -1, b = -1;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (px[(y * w + x) * 4 + 3] > 140) { l = Math.Min(l, x); r = Math.Max(r, x); t = Math.Min(t, y); b = Math.Max(b, y); }
        return (l, t, r, b);
    }

    /// The icon's pixels, with the empty space some have around them taken out, so they all come out the same size.
    static byte[] Filling(BitmapSource icon)
    {
        int w = icon.PixelWidth, h = icon.PixelHeight;
        var px = new byte[w * h * 4];
        new FormatConvertedBitmap(icon, PixelFormats.Bgra32, null, 0).CopyPixels(px, w * 4, 0);
        var (l, t, r, b) = Box(px, w, h);
        if (r < 0) return px;
        double scale = Math.Min(1.7, 0.98 * Math.Min(w / (double)(r - l + 1), h / (double)(b - t + 1)));
        if (scale < 1.03) return px;
        // Colors and transparency are scaled together, or the edges would pick up a dark rim.
        var big = new TransformedBitmap(new CroppedBitmap(new FormatConvertedBitmap(icon, PixelFormats.Pbgra32, null, 0), new(l, t, r - l + 1, b - t + 1)), new ScaleTransform(scale, scale));
        var straight = new FormatConvertedBitmap(big, PixelFormats.Bgra32, null, 0);
        int bw = Math.Min(w, straight.PixelWidth), bh = Math.Min(h, straight.PixelHeight);
        var part = new byte[bw * bh * 4];
        straight.CopyPixels(new(0, 0, bw, bh), part, bw * 4, 0);
        Array.Clear(px);
        for (int y = 0; y < bh; y++) Buffer.BlockCopy(part, y * bw * 4, px, ((y + (h - bh) / 2) * w + (w - bw) / 2) * 4, bw * 4);
        return px;
    }
}
