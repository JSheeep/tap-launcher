using System;

namespace Winnow;

/// Puts an icon on a tile of its own when a loose part of it would vanish or float on its own, like a white bar with nothing dark around it.
/// The same on both themes, so an icon doesn't change shape between them. Light parts that touch something darker are fine as they are.
static class IconTile
{
    /// Whether a noticeable part stands on its own and is light all over. Dim: on the dark theme, where one that's dark all over can't be seen either.
    /// Shade goes from 0, the darkest, to 2, the lightest.
    public static bool Needed(byte[] px, double[] shade, int w, int h, bool dim)
    {
        var seen = new bool[w * h];
        var todo = new int[w * h];
        int solid = 0, lost = 0;
        for (int start = 0; start < seen.Length; start++)
        {
            if (seen[start] || px[start * 4 + 3] <= 128) continue;
            int count = 1, light = 0, dark = 0;
            todo[0] = start;
            seen[start] = true;
            for (int at = 0; at < count; at++)
            {
                int i = todo[at], x = i % w, y = i / w;
                if (shade[i] > 1.6) light++; else if (shade[i] < 0.35) dark++;
                void Next(int nx, int ny)
                {
                    if (nx < 0 || ny < 0 || nx >= w || ny >= h) return;
                    int n = ny * w + nx;
                    if (seen[n] || px[n * 4 + 3] <= 128) return;
                    seen[n] = true;
                    todo[count++] = n;
                }
                Next(x - 1, y); Next(x + 1, y); Next(x, y - 1); Next(x, y + 1);
            }
            solid += count;
            if (light > count * 0.8 || dim && dark > count * 0.8) lost += count;
        }
        return lost > solid * 0.08;
    }

    /// The icon, smaller, in the middle of a round-cornered tile as big as the other apps' tiles.
    public static byte[] On(byte[] px, int w, int h, (double r, double g, double b) tile)
    {
        double side = Math.Min(w, h) * 0.96, l = (w - side) / 2, t = (h - side) / 2, round = side * 0.22;
        const double Size = 0.62;
        const int Fine = 4; // looks at 16 points for every pixel, for smooth edges
        var res = new byte[px.Length];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                double r = 0, g = 0, b = 0, inside = 0;
                for (int k = 0; k < Fine * Fine; k++)
                {
                    double sx = x + (k % Fine + .5) / Fine, sy = y + (k / Fine + .5) / Fine;
                    double dx = Math.Max(Math.Max(l + round - sx, sx - (l + side - round)), 0), dy = Math.Max(Math.Max(t + round - sy, sy - (t + side - round)), 0);
                    if (dx * dx + dy * dy > round * round) continue;
                    inside++;
                    int ix = (int)Math.Floor((sx - w / 2.0) / Size + w / 2.0), iy = (int)Math.Floor((sy - h / 2.0) / Size + h / 2.0);
                    int i = ix < 0 || iy < 0 || ix >= w || iy >= h ? -1 : (iy * w + ix) * 4;
                    double a = i < 0 ? 0 : px[i + 3] / 255.0;
                    b += i < 0 ? tile.b : px[i] * a + tile.b * (1 - a);
                    g += i < 0 ? tile.g : px[i + 1] * a + tile.g * (1 - a);
                    r += i < 0 ? tile.r : px[i + 2] * a + tile.r * (1 - a);
                }
                if (inside == 0) continue;
                int o = (y * w + x) * 4;
                (res[o], res[o + 1], res[o + 2], res[o + 3]) = ((byte)Math.Round(b / inside), (byte)Math.Round(g / inside), (byte)Math.Round(r / inside), (byte)Math.Round(255 * inside / (Fine * Fine)));
            }
        return res;
    }
}
