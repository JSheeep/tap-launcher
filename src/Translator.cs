using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using System.Text;

namespace Winnow;

/// Translates one way, entirely on this PC, with a model Mozilla trained for Firefox: a transformer with six layers that read
/// the sentence, and a few that write the new one piece by piece. https://github.com/mozilla/translations
sealed class Translator
{
    // Whole numbers of 8 bits, each the real one times Scale. A row holds what one output is made of.
    sealed record Table(int At, int Rows, int Width, float Scale);

    readonly byte[] data;
    readonly Dictionary<string, Table> tables = [];
    readonly Dictionary<string, float[]> lists = [];
    readonly Words words;
    readonly int d, writers;
    readonly float[] rows; // each piece's own scale, to turn it into real numbers
    const int Heads = 8, End = 0, Unknown = 1;

    public Translator(string model, string vocabulary)
    {
        data = File.ReadAllBytes(model);
        words = new(File.ReadAllBytes(vocabulary));
        // The file: a version, how many parts, a description of each, then their names, sizes and numbers.
        long Long(int i) => BinaryPrimitives.ReadInt64LittleEndian(data.AsSpan(i));
        int n = (int)Long(8), at = 16 + 32 * n;
        if (Long(0) != 1 || n is < 1 or > 5000) throw new InvalidDataException("not a model");
        var names = new string[n];
        var shapes = new int[n][];
        for (int i = 0; i < n; at += (int)Long(16 + 32 * i++)) names[i] = Encoding.UTF8.GetString(data, at, (int)Long(16 + 32 * i) - 1);
        for (int i = 0; i < n; i++)
        {
            shapes[i] = MemoryMarshal.Cast<byte, int>(data.AsSpan(at, 4 * (int)Long(32 + 32 * i))).ToArray();
            at += 4 * shapes[i].Length;
        }
        at += 8 + (int)Long(at);
        for (int i = 0; i < n; at += (int)Long(40 + 32 * i++))
        {
            int size = shapes[i].Aggregate(1, (a, b) => a * b);
            if (Long(24 + 32 * i) == 0x4101 && size > 1)
            {
                float scale = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(at + size));
                bool pieces = names[i] == "Wemb"; // the only one that isn't turned on its side
                tables[names[i]] = pieces ? new(at, shapes[i][0], shapes[i][1], scale) : new(at, shapes[i][1], shapes[i][0], scale);
            }
            else if (Long(24 + 32 * i) == 0x404) lists[names[i]] = MemoryMarshal.Cast<byte, float>(data.AsSpan(at, 4 * size)).ToArray();
        }
        d = tables["Wemb"].Width;
        while (tables.ContainsKey($"decoder_l{writers + 1}_rnn_W")) writers++;
        rows = new float[d];
    }

    public string Translate(string sentence)
    {
        var from = words.Split(sentence);
        if (from.Count == 0) return "";
        from.Add(End);
        int n = from.Count;
        var x = new float[n * d];
        for (int i = 0; i < n; i++) Piece(from[i], i, x.AsSpan(i * d, d));
        for (int l = 1; l <= 6; l++)
        {
            var (k, v) = Known(x, n, $"encoder_l{l}_self");
            Look(x, n, k, v, n, $"encoder_l{l}_self");
            Think(x, n, $"encoder_l{l}_ffn");
        }
        var seen = Enumerable.Range(1, writers).Select(l => Known(x, n, $"decoder_l{l}_context")).ToArray();
        var memory = Enumerable.Range(0, writers).Select(_ => new float[d]).ToArray();
        float[] h = new float[d], keep = new float[d], add = new float[d], all = new float[tables["Wemb"].Rows], bias = lists["decoder_ff_logit_out_b"];
        var made = new List<int>();
        for (int i = 0; i < 2 * n + 20; i++)
        {
            Piece(i == 0 ? -1 : made[^1], i, h);
            for (int l = 0; l < writers; l++)
            {
                string p = $"decoder_l{l + 1}";
                Times(h, 1, p + "_rnn_Wf", p + "_rnn_bf", keep);
                Times(h, 1, p + "_rnn_W", null, add);
                for (int j = 0; j < d; j++)
                {
                    float f = 1 / (1 + MathF.Exp(-keep[j]));
                    memory[l][j] = f * memory[l][j] + (1 - f) * add[j];
                    h[j] += MathF.Max(memory[l][j], 0);
                }
                Even(h, p + "_rnn_ffn");
                Look(h, 1, seen[l].k, seen[l].v, n, p + "_context");
                Think(h, 1, p + "_ffn");
            }
            Times(h, 1, "Wemb", null, all);
            int best = End;
            for (int j = 0; j < all.Length; j++) if (j != Unknown && all[j] + bias[j] > all[best] + bias[best]) best = j;
            if (best == End) break;
            made.Add(best);
            if (made.Count > 12 && made[^12..].Distinct().Count() == 1) break; // stuck
        }
        return words.Join(made);
    }

    /// What a piece means, plus where in the sentence it is. The very first step has no piece yet.
    void Piece(int id, int place, Span<float> to)
    {
        var t = tables["Wemb"];
        float by = MathF.Sqrt(d) / t.Scale;
        int half = d / 2;
        for (int i = 0; i < d; i++)
        {
            float v = place * MathF.Exp(i % half * -MathF.Log(10000) / (half - 1));
            to[i] = (i < half ? MathF.Sin(v) : MathF.Cos(v)) + (id < 0 ? 0 : (sbyte)data[t.At + id * d + i] * by);
        }
    }

    (float[] k, float[] v) Known(float[] x, int n, string p)
    {
        float[] k = new float[n * d], v = new float[n * d];
        Times(x, n, p + "_Wk", p + "_bk", k);
        Times(x, n, p + "_Wv", p + "_bv", v);
        return (k, v);
    }

    /// Attention: every piece gathers something from the ones that matter to it.
    void Look(float[] x, int n, float[] k, float[] v, int m, string p)
    {
        int w = d / Heads;
        float[] q = new float[n * d], got = new float[n * d], res = new float[n * d], much = new float[m];
        Times(x, n, p + "_Wq", p + "_bq", q);
        for (int i = 0; i < n; i++)
            for (int c = 0; c < Heads; c++)
            {
                var mine = q.AsSpan(i * d + c * w, w);
                float max = float.MinValue, sum = 0;
                for (int j = 0; j < m; j++) max = MathF.Max(max, much[j] = Dot(mine, k.AsSpan(j * d + c * w, w)) / MathF.Sqrt(w));
                for (int j = 0; j < m; j++) sum += much[j] = MathF.Exp(much[j] - max);
                for (int j = 0; j < m; j++) Add(got.AsSpan(i * d + c * w, w), v.AsSpan(j * d + c * w, w), much[j] / sum);
            }
        Times(got, n, p + "_Wo", p + "_bo", res);
        for (int i = 0; i < res.Length; i++) x[i] += res[i];
        Even(x, p + "_Wo");
    }

    void Think(float[] x, int n, string p)
    {
        var wide = new float[n * tables[p + "_W1"].Rows];
        var res = new float[n * d];
        Times(x, n, p + "_W1", p + "_b1", wide);
        for (int i = 0; i < wide.Length; i++) wide[i] = MathF.Max(wide[i], 0);
        Times(wide, n, p + "_W2", p + "_b2", res);
        for (int i = 0; i < res.Length; i++) x[i] += res[i];
        Even(x, p + "_ffn");
    }

    /// Layer normalization.
    void Even(float[] x, string p)
    {
        float[] scale = lists[p + "_ln_scale"], bias = lists[p + "_ln_bias"];
        for (int r = 0; r < x.Length; r += d)
        {
            var row = x.AsSpan(r, d);
            float mean = 0, sq = 0;
            foreach (float f in row) mean += f;
            mean /= d;
            foreach (float f in row) sq += (f - mean) * (f - mean);
            float by = 1 / MathF.Sqrt(sq / d + 1e-6f);
            for (int i = 0; i < d; i++) row[i] = (row[i] - mean) * by * scale[i] + bias[i];
        }
    }

    static float Dot(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        var s = Vector256<float>.Zero;
        for (int i = 0; i + 8 <= a.Length; i += 8) s += Vector256.Create(a[i..]) * Vector256.Create(b[i..]);
        return Vector256.Sum(s);
    }

    static void Add(Span<float> to, ReadOnlySpan<float> what, float by)
    {
        for (int i = 0; i + 8 <= to.Length; i += 8) (Vector256.Create((ReadOnlySpan<float>)to[i..]) + Vector256.Create(what[i..]) * by).CopyTo(to[i..]);
    }

    /// Matrix times each row of x. The row becomes whole numbers of 14 bits first: that's exact enough, and 16 fit in one step.
    unsafe void Times(float[] x, int n, string table, string? bias, float[] to)
    {
        var t = tables[table];
        var b = bias == null ? null : lists[bias];
        int w = t.Width, h = t.Rows;
        var whole = new short[w];
        fixed (byte* all = data)
        fixed (short* a = whole)
            for (int r = 0; r < n; r++)
            {
                var row = x.AsSpan(r * w, w);
                float max = 1e-9f;
                foreach (float f in row) max = MathF.Max(max, MathF.Abs(f));
                float up = 8000 / max, down = 1 / (up * t.Scale);
                for (int i = 0; i < w; i++) whole[i] = (short)MathF.Round(row[i] * up);
                for (int j = 0; j < h; j++) to[r * h + j] = Sum(a, (sbyte*)all + t.At + (long)j * w, w) * down + (b == null ? 0 : b[j]);
            }
    }

    static unsafe int Sum(short* a, sbyte* b, int n)
    {
        int i = 0, sum = 0;
        if (Avx2.IsSupported)
        {
            Vector256<int> s = default, t = default;
            for (; i + 32 <= n; i += 32)
            {
                s = Avx2.Add(s, Avx2.MultiplyAddAdjacent(Avx.LoadVector256(a + i), Avx2.ConvertToVector256Int16(b + i)));
                t = Avx2.Add(t, Avx2.MultiplyAddAdjacent(Avx.LoadVector256(a + i + 16), Avx2.ConvertToVector256Int16(b + i + 16)));
            }
            sum = Vector256.Sum(s + t);
        }
        for (; i < n; i++) sum += a[i] * b[i];
        return sum;
    }

    /// The 32,000 pieces of words it knows, and how likely each is. SentencePiece's own file, read without SentencePiece.
    sealed class Words
    {
        readonly List<string> all = [];
        readonly List<float> odds = [];
        readonly Dictionary<string, int> ids = [];
        readonly int[] bytes = new int[256]; // for letters it doesn't know, like emoji
        readonly int longest;

        public Words(ReadOnlySpan<byte> f)
        {
            int at = 0;
            while (at < f.Length)
            {
                int tag = Number(f, ref at), size = Number(f, ref at);
                if (tag != 10) { at += size; continue; } // after the pieces come notes on how they were made
                int end = at + size;
                string piece = "";
                float odd = 0;
                int kind = 1;
                while (at < end)
                    switch (Number(f, ref at))
                    {
                        case 10: int n = Number(f, ref at); piece = Encoding.UTF8.GetString(f.Slice(at, n)); at += n; break;
                        case 21: odd = BinaryPrimitives.ReadSingleLittleEndian(f[at..]); at += 4; break;
                        case 24: kind = Number(f, ref at); break;
                        default: throw new InvalidDataException("vocabulary");
                    }
                if (kind == 6) bytes[Convert.ToByte(piece[3..5], 16)] = all.Count;
                else if (kind == 1) ids[piece] = all.Count;
                longest = Math.Max(longest, piece.Length);
                all.Add(piece);
                odds.Add(odd);
            }
            if (all.Count < 1000) throw new InvalidDataException("vocabulary");
        }

        static int Number(ReadOnlySpan<byte> f, ref int at)
        {
            int res = 0;
            for (int shift = 0; ; shift += 7) { int b = f[at++]; res |= (b & 127) << shift; if (b < 128) return res; }
        }

        /// The likeliest way to put the text together from known pieces.
        public List<int> Split(string text)
        {
            text = string.Join('\u2581', text.Normalize(NormalizationForm.FormKC).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            if (text == "") return [];
            text = "\u2581" + text;
            var best = new float[text.Length + 1];
            var from = new (int at, int id)[text.Length + 1];
            Array.Fill(best, float.MinValue, 1, text.Length);
            var known = ids.GetAlternateLookup<ReadOnlySpan<char>>();
            float worst = odds.Min() - 10;
            for (int i = 0; i < text.Length; i++)
            {
                if (best[i] == float.MinValue) continue; // halfway an emoji
                int one = char.IsHighSurrogate(text[i]) && i + 1 < text.Length ? 2 : 1;
                bool single = false;
                for (int n = 1; n <= Math.Min(longest, text.Length - i); n++)
                    if (known.TryGetValue(text.AsSpan(i, n), out int id))
                    {
                        single |= n == one;
                        if (best[i] + odds[id] > best[i + n]) { best[i + n] = best[i] + odds[id]; from[i + n] = (i, id); }
                    }
                if (!single && best[i] + worst > best[i + one]) { best[i + one] = best[i] + worst; from[i + one] = (i, Unknown); }
            }
            var res = new List<int>();
            for (int i = text.Length; i > 0; i = from[i].at)
                if (from[i].id != Unknown) res.Add(from[i].id);
                else foreach (byte b in Encoding.UTF8.GetBytes(text, from[i].at, i - from[i].at).Reverse()) res.Add(bytes[b]);
            res.Reverse();
            return res;
        }

        public string Join(List<int> pieces)
        {
            var res = new List<byte>();
            foreach (int i in pieces) if (Array.IndexOf(bytes, i) is >= 0 and var b) res.Add((byte)b); else res.AddRange(Encoding.UTF8.GetBytes(all[i]));
            return Encoding.UTF8.GetString([.. res]).Replace('\u2581', ' ').Trim();
        }
    }
}
