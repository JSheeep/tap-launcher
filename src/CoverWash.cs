using System;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Winnow;

/// A cover's two strongest colors, washing down from the top of the launcher.
/// Drawn once per song into a small picture, so showing it costs nothing.
sealed class CoverWash
{
    const int W = 340, H = 120; // it's stretched to fit, which is fine for something this soft
    readonly (double r, double g, double b) first, second;
    readonly bool plain;       // black and white, or close to it

    public CoverWash(BitmapSource cover)
    {
        var px = new FormatConvertedBitmap(cover, PixelFormats.Bgra32, null, 0);
        int w = px.PixelWidth, h = px.PixelHeight;
        var d = new byte[w * h * 4];
        px.CopyPixels(d, w * 4, 0);
        // Black where a cover has transparent parts, like players show it.
        double At(int x, int y, int c) { int i = (y * w + x) * 4; return d[i + 2 - c] * d[i + 3] / 255.0; }

        // The strongest colors: every pixel votes for its hue, louder ones count more.
        var bins = new (double weight, double r, double g, double b)[12];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                double r = At(x, y, 0), g = At(x, y, 1), b = At(x, y, 2), hi = Math.Max(r, Math.Max(g, b)), span = hi - Math.Min(r, Math.Min(g, b));
                if (span < 30) continue;
                double hue = hi == r ? (g - b) / span : hi == g ? 2 + (b - r) / span : 4 + (r - g) / span, k = span / 255;
                ref var q = ref bins[(int)Math.Floor((hue + 6) * 2) % 12];
                q = (q.weight + k, q.r + r * k, q.g + g * k, q.b + b * k);
            }
        int a = Enumerable.Range(0, 12).MaxBy(i => bins[i].weight);
        plain = bins[a].weight < w * h * 0.02;
        if (plain)
        {
            // As bright as the cover, so a black one stays dark instead of turning foggy.
            double sum = 0;
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) sum += Light(At(x, y, 0), At(x, y, 1), At(x, y, 2));
            double level = Math.Clamp(sum / (w * h) / 130, 0.34, 1);
            first = (216 * level, 216 * level, 219 * level);
            second = (141 * level, 141 * level, 146 * level);
            return;
        }
        first = Even(bins[a]);
        int far(int i) { int n = Math.Abs(i - a); return Math.Min(n, 12 - n); }
        int z = Enumerable.Range(0, 12).Where(i => far(i) >= 2).MaxBy(i => bins[i].weight);
        // One-color covers get a deeper shade of the same color as their second.
        second = bins[z].weight > bins[a].weight * 0.12 ? Even(bins[z]) : (first.r * 0.62, first.g * 0.62, first.b * 0.62);
    }

    /// Evened out in brightness, so dark covers still give a color you can see.
    static (double, double, double) Even((double weight, double r, double g, double b) q)
    {
        double top = Math.Max(q.r, Math.Max(q.g, q.b));
        double F(double v) => 228 * (0.16 + 0.84 * v / top);
        return (F(q.r), F(q.g), F(q.b));
    }

    /// For the progress line and the mark beside the selected row. Null when the cover has no real color.
    public Color? Accent(bool dark)
    {
        if (plain) return null;
        double k = dark ? 1 : Math.Min(1, 120 / Light(first.r, first.g, first.b)); // yellow on white can't be seen
        return Color.FromRgb((byte)(first.r * k), (byte)(first.g * k), (byte)(first.b * k));
    }

    static double Light(double r, double g, double b) => 0.2126 * r + 0.7152 * g + 0.0722 * b;

    /// The two colors side by side, strongest at the top and gone at the bottom, where it's exactly the launcher's own background.
    public BitmapSource Paint(Color ground, bool dark)
    {
        // Less of a bright color on the dark theme, or white text gets lost on yellow.
        double strength = dark ? Math.Min(0.5, 84 / Math.Max(Light(first.r, first.g, first.b), Light(second.r, second.g, second.b))) : 0.34;
        // A touch of noise hides the steps between nearly equal colors, which show up on dark gradients.
        var noise = new Random(7);
        var bits = new byte[W * H * 4];
        for (int y = 0; y < H; y++)
        {
            double k = strength * Math.Pow(1 - (double)y / (H - 1), 1.2);
            for (int x = 0; x < W; x++)
            {
                double u = (x + 0.5) / W, n = k > 0 ? noise.NextDouble() - noise.NextDouble() : 0;
                int i = (y * W + x) * 4;
                byte Mix(double under, double left, double right) => (byte)Math.Clamp(Math.Round(under * (1 - k) + (left * (1 - u) + right * u) * k + n), 0, 255);
                (bits[i], bits[i + 1], bits[i + 2], bits[i + 3]) = (Mix(ground.B, second.b, first.b), Mix(ground.G, second.g, first.g), Mix(ground.R, second.r, first.r), 255);
            }
        }
        var res = BitmapSource.Create(W, H, 96, 96, PixelFormats.Bgra32, null, bits, W * 4);
        res.Freeze();
        return res;
    }
}
