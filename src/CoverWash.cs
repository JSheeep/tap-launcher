using System;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Winnow;

/// Paints the slim bar from a cover: either the cover itself, blurred, or a soft glow in its two strongest colors.
/// Drawn once per song into a small picture, so showing it costs nothing.
sealed class CoverWash
{
    const int W = 340, H = 56; // half the bar's size, which is plenty for something this soft
    const int N = 36;          // the cover is averaged down to this many cells a side
    readonly double[,,] cells = new double[N, N, 3];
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

        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                int x0 = x * w / N, x1 = Math.Max(x0 + 1, (x + 1) * w / N), y0 = y * h / N, y1 = Math.Max(y0 + 1, (y + 1) * h / N);
                for (int c = 0; c < 3; c++)
                {
                    double sum = 0;
                    for (int v = y0; v < y1; v++) for (int u = x0; u < x1; u++) sum += At(u, v, c);
                    cells[y, x, c] = sum / ((x1 - x0) * (y1 - y0));
                }
            }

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
        if (plain) { first = (216, 216, 219); second = (141, 141, 146); return; }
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

    /// For the progress line. Null when the cover has no real color.
    public Color? Accent => plain ? null : Color.FromRgb((byte)first.r, (byte)first.g, (byte)first.b);

    public BitmapSource Paint(bool blurred, Color bar, bool dark)
    {
        var image = blurred ? Blurred(dark) : Glow(bar, dark);
        // A touch of noise hides the steps between nearly equal colors, which show up on dark gradients.
        var noise = new Random(7);
        var bits = new byte[W * H * 4];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                double n = noise.NextDouble() - noise.NextDouble();
                int i = (y * W + x) * 4;
                for (int c = 0; c < 3; c++) bits[i + 2 - c] = (byte)Math.Clamp(Math.Round(image[y, x, c] + n), 0, 255);
                bits[i + 3] = 255;
            }
        var res = BitmapSource.Create(W, H, 96, 96, PixelFormats.Bgra32, null, bits, W * 4);
        res.Freeze();
        return res;
    }

    double[,,] Blurred(bool dark)
    {
        // The cover is stretched well past the bar and only its middle shows, so the blur is wider down than across.
        var soft = Smooth(Smooth(cells, 1.8, false), 2.8, true);
        var res = new double[H, W, 3];
        var light = new double[W * H];
        var p = new double[3];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                double u = ((x + 0.5) / W + 0.08) / 1.16 * N - 0.5, v = (((y + 0.5) / H) + 1.6) / 4.2 * N - 0.5;
                int x0 = (int)u, y0 = (int)v;
                double fu = u - x0, fv = v - y0;
                fu = fu * fu * (3 - 2 * fu);
                fv = fv * fv * (3 - 2 * fv);
                int x1 = Math.Min(N - 1, x0 + 1), y1 = Math.Min(N - 1, y0 + 1);
                for (int c = 0; c < 3; c++) p[c] = (soft[y0, x0, c] * (1 - fu) + soft[y0, x1, c] * fu) * (1 - fv) + (soft[y1, x0, c] * (1 - fu) + soft[y1, x1, c] * fu) * fv;
                double grey = Light(p[0], p[1], p[2]);
                for (int c = 0; c < 3; c++) res[y, x, c] = Math.Clamp(grey + (p[c] - grey) * 1.45, 0, 255);
                light[y * W + x] = Light(res[y, x, 0], res[y, x, 1], res[y, x, 2]);
            }
        // Laid under a veil that thickens for bright covers (or dark ones, on the light theme), so text always reads.
        Array.Sort(light);
        double tone = dark ? 18 : 252, veil = dark ? 0.52 : 0.64, limit = dark ? 84 : 186, worst = light[(int)(light.Length * (dark ? 0.95 : 0.05))];
        if (dark ? worst > limit : worst < limit) veil = Math.Max(veil, (worst - limit) / (worst - tone));
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) for (int c = 0; c < 3; c++) res[y, x, c] = res[y, x, c] * (1 - veil) + tone * veil;
        return res;
    }

    double[,,] Glow(Color bar, bool dark)
    {
        var res = new double[H, W, 3];
        double strength = dark ? 0.46 : 0.36;
        double Fall(double x, double y, double cx, double cy, double rx, double ry)
        {
            double t = 1 - Math.Min(1, Math.Sqrt(Math.Pow((x - cx) / rx, 2) + Math.Pow((y - cy) / ry, 2)));
            return t * t * (3 - 2 * t) * strength;
        }
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                double u = (x + 0.5) / W * 680, v = (y + 0.5) / H * 112;
                double a = Fall(u, v, 500, 132, 270, 138), b = Fall(u, v, 690, 108, 235, 124);
                (res[y, x, 0], res[y, x, 1], res[y, x, 2]) = (Mix(bar.R, first.r, second.r), Mix(bar.G, first.g, second.g), Mix(bar.B, first.b, second.b));
                double Mix(double ground, double one, double two) { double m = ground * (1 - b) + two * b; return m * (1 - a) + one * a; }
            }
        return res;
    }

    static double Light(double r, double g, double b) => 0.2126 * r + 0.7152 * g + 0.0722 * b;

    static double[,,] Smooth(double[,,] from, double spread, bool down)
    {
        int reach = (int)Math.Ceiling(spread * 3);
        var k = Enumerable.Range(-reach, reach * 2 + 1).Select(i => Math.Exp(-i * i / (2 * spread * spread))).ToArray();
        double all = k.Sum();
        var res = new double[N, N, 3];
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
                for (int c = 0; c < 3; c++)
                {
                    double sum = 0;
                    for (int i = -reach; i <= reach; i++) sum += k[i + reach] * (down ? from[Math.Clamp(y + i, 0, N - 1), x, c] : from[y, Math.Clamp(x + i, 0, N - 1), c]);
                    res[y, x, c] = sum / all;
                }
        return res;
    }
}
