using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Winnow;

/// Redraws app icons in shades of one color, so they match each other and the launcher. Every icon is stretched to the same range from dark to light first,
/// which keeps its own shapes easy to tell apart.
sealed class IconTone
{
    readonly (double r, double g, double b)[] steps; // dark, middle, light
    readonly Dictionary<BitmapSource, BitmapSource> done = [];
    public string Key { get; }

    IconTone(string key, params (double, double, double)[] steps) => (Key, this.steps) = (key, steps);

    public static IconTone Gray(bool dark) => dark ? new("gray dark", (70, 70, 74), (150, 150, 155), (236, 236, 238)) : new("gray light", (58, 58, 62), (130, 130, 136), (214, 214, 218));

    /// Bright icons, a little less so on the light theme, where white ones would vanish.
    public static IconTone Light(bool dark) => dark ? new("light dark", (124, 124, 130), (194, 194, 199), (248, 248, 250)) : new("light light", (138, 138, 145), (188, 188, 194), (228, 228, 232));
    /// Dark icons, with enough gray left in them to stand out on the dark theme.
    public static IconTone Dark(bool dark) => dark ? new("dark dark", (56, 56, 61), (98, 98, 104), (166, 166, 172)) : new("dark light", (24, 24, 27), (74, 74, 80), (150, 150, 156));

    public static IconTone Of(Color c)
    {
        (double, double, double) To(double k, double white) => (c.R * k + (255 - c.R * k) * white, c.G * k + (255 - c.G * k) * white, c.B * k + (255 - c.B * k) * white);
        return new($"{c.R} {c.G} {c.B}", To(0.36, 0.02), To(0.88, 0), To(1, 0.76));
    }

    public BitmapSource Paint(BitmapSource icon)
    {
        if (done.TryGetValue(icon, out var had)) return had;
        var from = new FormatConvertedBitmap(icon, PixelFormats.Bgra32, null, 0);
        int w = from.PixelWidth, h = from.PixelHeight, n = w * h;
        var px = new byte[n * 4];
        from.CopyPixels(px, w * 4, 0);
        var light = new double[n];
        var count = new int[256];
        int solid = 0;
        for (int i = 0; i < n; i++)
        {
            light[i] = 0.2126 * px[i * 4 + 2] + 0.7152 * px[i * 4 + 1] + 0.0722 * px[i * 4];
            if (px[i * 4 + 3] > 153) { count[(int)light[i]]++; solid++; }
        }
        int At(double part) { int sum = 0; for (int v = 0; v < 256; v++) if ((sum += count[v]) > solid * part) return v; return 255; }
        double low = solid == 0 ? 0 : At(0.04), range = Math.Max(40, (solid == 0 ? 255 : At(0.96)) - low);
        for (int i = 0; i < n; i++)
        {
            double t = Math.Clamp((light[i] - low) / range, 0, 1) * 2;
            var (a, b) = t < 1 ? (steps[0], steps[1]) : (steps[1], steps[2]);
            if (t >= 1) t -= 1;
            px[i * 4] = (byte)(a.b + (b.b - a.b) * t);
            px[i * 4 + 1] = (byte)(a.g + (b.g - a.g) * t);
            px[i * 4 + 2] = (byte)(a.r + (b.r - a.r) * t);
        }
        var res = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4);
        res.Freeze();
        return done[icon] = res;
    }
}
