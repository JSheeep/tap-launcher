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

    IconTone(string key, params (double, double, double)[] steps) => (Key, this.steps) = (key, steps);

    public static IconTone Gray(bool dark) => dark ? new("gray dark", (70, 70, 74), (150, 150, 155), (236, 236, 238)) : new("gray light", (58, 58, 62), (130, 130, 136), (214, 214, 218));

    /// Bright icons, a little less so on the light theme, where white ones would vanish.
    public static IconTone Light(bool dark) => dark ? new("light dark", (100, 100, 106), (172, 172, 178), (252, 252, 253)) : new("light light", (112, 112, 119), (160, 160, 167), (230, 230, 234));
    /// Dark icons, with enough gray left in them to stand out on the dark theme.
    public static IconTone Dark(bool dark) => dark ? new("dark dark", (42, 42, 47), (86, 86, 92), (190, 190, 195)) : new("dark light", (22, 22, 25), (68, 68, 74), (180, 180, 185));

    public static IconTone Of(Color c)
    {
        (double, double, double) To(double k, double white) => (c.R * k + (255 - c.R * k) * white, c.G * k + (255 - c.G * k) * white, c.B * k + (255 - c.B * k) * white);
        return new($"{c.R} {c.G} {c.B}", To(0.36, 0.02), To(0.88, 0), To(1, 0.82));
    }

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
        const double Mid = 0.42;
        double down = Math.Min(2, Mid / Math.Max(0.01, body)), up = Math.Min(2, (1 - Mid) / Math.Max(0.01, 1 - body));

        for (int i = 0; i < n; i++)
        {
            double t = Place(part[i]);
            t = (flip ? 1 - t : t) - body;
            t = Math.Clamp(Mid + t * (t < 0 ? down : up), 0, 1) * 2;
            var (a, b) = t < 1 ? (steps[0], steps[1]) : (steps[1], steps[2]);
            if (t >= 1) t = Math.Min(1, t - 1);
            px[i * 4] = (byte)(a.b + (b.b - a.b) * t);
            px[i * 4 + 1] = (byte)(a.g + (b.g - a.g) * t);
            px[i * 4 + 2] = (byte)(a.r + (b.r - a.r) * t);
        }
        var res = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4);
        res.Freeze();
        return done[icon] = res;
    }

    /// The icon's pixels, with the empty space some have around them taken out, so they all come out the same size.
    static byte[] Filling(BitmapSource icon)
    {
        int w = icon.PixelWidth, h = icon.PixelHeight;
        var px = new byte[w * h * 4];
        new FormatConvertedBitmap(icon, PixelFormats.Bgra32, null, 0).CopyPixels(px, w * 4, 0);
        int l = w, t = h, r = -1, b = -1;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (px[(y * w + x) * 4 + 3] > 140) { l = Math.Min(l, x); r = Math.Max(r, x); t = Math.Min(t, y); b = Math.Max(b, y); } // more than a shadow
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
