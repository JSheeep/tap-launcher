using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Winnow;

sealed record Sign(string Text, string Name, string Words, bool Symbol);

/// Emoji and symbols by name. The names come from Emojibase (MIT) and are in assets/emoji.txt.
static class Emoji
{
    // The ones a keyboard doesn't have, under what people call them.
    const string symbols = """
        ° degree|temperature
        ± plus minus|plus or minus tolerance
        × times|multiply multiplication by
        ÷ divide|division divided
        ≠ not equal|unequal different
        ≈ approximately|almost equal about
        ≤ less than or equal|at most
        ≥ greater than or equal|at least more
        √ square root|radical
        ∞ infinity|forever
        ∑ sum|sigma total
        Δ delta|change triangle
        π pi|math
        µ micro|mu
        Ω ohm|omega
        ½ one half|fraction
        ¼ one quarter|fraction fourth
        ¾ three quarters|fraction
        ⅓ one third|fraction
        ⅔ two thirds|fraction
        ² squared|superscript two
        ³ cubed|superscript three
        ¹ superscript one|footnote
        → right arrow|to
        ← left arrow|from
        ↑ up arrow|increase
        ↓ down arrow|decrease
        ↔ left right arrow|both
        ⇒ double arrow|therefore implies
        ↵ enter|return arrow
        • bullet|dot point list
        · middle dot|interpunct
        … ellipsis|dots three
        – en dash|range
        — em dash|long
        “ left quote|curly double open
        ” right quote|curly double close
        ’ apostrophe|curly single quote
        « left guillemet|quote
        » right guillemet|quote
        ✓ check mark|tick yes done
        ✗ cross mark|x no wrong
        ★ star|black filled favorite
        ☆ empty star|white outline
        ♥ heart|suit
        ♪ music note|song
        ⌘ command|mac key
        ⌥ option|mac alt key
        ⇧ shift|key
        ⌃ control|mac key
        © copyright|c
        ® registered|r trademark
        ™ trademark|tm
        § section|paragraph law
        ¶ paragraph|pilcrow
        † dagger|footnote cross
        ‡ double dagger|footnote
        € euro|money currency
        £ pound|money currency sterling
        ¥ yen|yuan money currency
        ¢ cent|money currency
        ₿ bitcoin|money currency
        ñ n with tilde|enye spanish
        Ñ capital n with tilde|enye spanish
        ¿ upside down question mark|inverted spanish
        ¡ upside down exclamation mark|inverted spanish
        á a with accent|acute spanish
        é e with accent|acute spanish
        í i with accent|acute spanish
        ó o with accent|acute spanish
        ú u with accent|acute spanish
        ü u with dots|umlaut diaeresis
        ç c with cedilla|
        """;

    // What most people mean by a word with many candidates.
    static readonly HashSet<string> common = ["😂", "❤️", "🔥", "👍️", "👍", "😭", "🙏", "😊", "🎉", "✅", "✅️", "👀", "💀", "🤔", "😍", "🙂", "😎", "💪", "👏", "🙌", "😅", "🚀", "⭐️", "✨", "💯", "👋", "😢", "😡", "🐶", "🐱", "☀️", "🎂", "🍕", "☕️", "⚠️", "❌", "👌", "🤷", "😴"];
    static List<Sign>? all;
    static readonly List<Sign> signs = symbols.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(l => { var p = l[2..].Split('|'); return new Sign(l[..1], p[0], p[1], true); }).ToList();

    public static List<Sign> All
    {
        get
        {
            if (all != null) return all;
            lock (signs)
            {
            if (all != null) return all;
            var res = signs.ToList();
            using var s = typeof(Emoji).Assembly.GetManifestResourceStream("emoji.txt");
            if (s != null)
                foreach (var line in new StreamReader(s).ReadToEnd().Split('\n'))
                    if (line.Split('\t') is [var text, var name, var words]) res.Add(new(text, name, words.Trim(), false));
            return all = Drawable(res);
            }
        }
    }

    /// Without the ones too new for this Windows, which would only show a box.
    static List<Sign> Drawable(List<Sign> signs)
    {
        try
        {
            if (!new Typeface("Segoe UI Emoji").TryGetGlyphTypeface(out var face) || !face.CharacterToGlyphMap.ContainsKey(0x1F525)) return signs;
            return signs.Where(s => s.Symbol || s.Text.EnumerateRunes().All(r => r.Value is 0xFE0F or 0x200D or >= 0xE0000 || face.CharacterToGlyphMap.ContainsKey(r.Value))).ToList();
        }
        catch (Exception ex) { Log.Write("emoji font", ex); return signs; }
    }

    /// "emoji fire", "fire emoji", "degree sign". What's left are the words to look for, and whether symbols come first.
    public static (string words, bool symbols)? Asked(string q)
    {
        q = Regex.Replace(q.Trim().ToLowerInvariant(), @"\s+", " ");
        if (Regex.Match(q, "^(emoji|emojis|symbol|symbols)(?: for)? (.+)$") is { Success: true } a) return (a.Groups[2].Value, a.Groups[1].Value.StartsWith('s'));
        if (Regex.Match(q, "^(.+) (emoji|emojis|symbol|symbols)$") is { Success: true } b) return (b.Groups[1].Value, b.Groups[2].Value.StartsWith('s'));
        // "sign" and plain names are only for the symbols, and only when it's exactly one of those.
        string bare = Regex.Replace(q, " (?:sign|character)$", "");
        return signs.Any(s => bare != q ? s.Name == bare || s.Name.StartsWith(bare + " ") : s.Name.Contains(' ') && s.Name == q) ? (bare, true) : null;
    }

    public static IEnumerable<Sign> Find(string words, bool symbols)
    {
        var q = words.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (q.Length == 0) return [];
        string whole = string.Join(' ', q);
        int Score(Sign s)
        {
            string name = s.Name.ToLowerInvariant();
            var own = name.Split([' ', ':', ',', '-'], StringSplitOptions.RemoveEmptyEntries);
            var more = s.Words.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            int sum = 0;
            foreach (var w in q)
            {
                int best = own.Contains(w) ? 100 : more.Contains(w) ? 70 : w.Length < 2 ? 0 : own.Any(x => x.StartsWith(w)) ? 60 : more.Any(x => x.StartsWith(w)) ? 35 : 0;
                if (best == 0) return 0;
                sum += best;
            }
            sum = sum / q.Length * 10 + (name == whole ? 400 : name.StartsWith(whole) ? 100 : 0) - Math.Min(90, name.Length);
            return Math.Max(1, sum + (common.Contains(s.Text) ? 450 : 0) + (s.Symbol == symbols ? symbols ? 700 : 0 : symbols ? 0 : -200));
        }
        return All.Select((s, i) => (s, i, n: Score(s))).Where(x => x.n > 0).OrderByDescending(x => x.n).ThenBy(x => x.i).Select(x => x.s);
    }

    // ---------- drawing ----------
    // WPF only draws them in black and white. Windows' own drawing part does have the colors.
    [DllImport("d2d1")] static extern int D2D1CreateFactory(int type, in Guid iid, IntPtr options, out IntPtr factory);
    [DllImport("dwrite")] static extern int DWriteCreateFactory(int type, in Guid iid, out IntPtr factory);
    [DllImport("ole32")] static extern int CoCreateInstance(in Guid cls, IntPtr outer, uint where, in Guid iid, out IntPtr res);
    [StructLayout(LayoutKind.Sequential)] struct Target { public int type, format, alpha; public float x, y; public int usage, level; }
    [StructLayout(LayoutKind.Sequential)] struct Four { public float a, b, c, d; }

    static readonly Dictionary<(string, int), BitmapSource?> drawn = new();
    static volatile bool off;

    static readonly LinkedList<(string text, int size, Action done)> asked = new();
    static int hands;

    public static bool Drawn(string text, int size) { lock (drawn) return off || drawn.ContainsKey((text, size)); }

    /// Draws it on another thread, and says so there. A few draw at the same time, in the order they were asked for.
    public static void Ask(string text, int size, Action done)
    {
        lock (asked)
        {
            asked.AddLast((text, size, done));
            if (hands >= Math.Clamp(Environment.ProcessorCount - 1, 1, 6)) return;
            hands++;
        }
        new System.Threading.Thread(() =>
        {
            using var pen = new Pen();
            while (true)
            {
                (string text, int size, Action done) next;
                lock (asked)
                {
                    if (asked.Count == 0) { hands--; return; }
                    next = asked.First!.Value;
                    asked.RemoveFirst();
                }
                Picture(next.text, next.size, pen);
                next.done();
            }
        }) { IsBackground = true, Name = "emoji", Priority = System.Threading.ThreadPriority.BelowNormal }.Start();
    }

    /// What was asked for and isn't on show anymore.
    public static void Never() { lock (asked) asked.Clear(); }
    /// Winnow has been closed for a while. The ones at the top are kept, for next time.
    public static void Forget() { lock (drawn) if (drawn.Count > 500) drawn.Clear(); }

    static readonly Pen own = new(); // the interface's

    /// In color, or null when that doesn't work here.
    public static BitmapSource? Picture(string text, int size) => Picture(text, size, own);

    static BitmapSource? Picture(string text, int size, Pen pen)
    {
        if (off) return null;
        lock (drawn) if (drawn.TryGetValue((text, size), out var known)) return known;
        BitmapSource? res = null;
        try { res = pen.Draw(text, size); } catch (Exception ex) { Log.Write("emoji", ex); off = true; }
        lock (drawn) return drawn[(text, size)] = res;
    }

    static unsafe void* Slot(IntPtr o, int n) => (*(void***)o)[n];
    static void Ok(int hr) => Marshal.ThrowExceptionForHR(hr);

    /// One surface to draw them on. Only for one thread.
    sealed unsafe class Pen : IDisposable
    {
    IntPtr draws, writes, makes, bitmap, target, brush, format;
    int surface;

    public void Dispose()
    {
        foreach (var o in new[] { format, brush, target, bitmap, makes, writes, draws }) if (o != 0) Marshal.Release(o);
        draws = writes = makes = bitmap = target = brush = format = 0;
    }

    public BitmapSource Draw(string text, int size)
    {
        if (draws == 0) Ok(D2D1CreateFactory(0, new("06152247-6f50-465a-9245-118bfd3b6007"), 0, out draws));
        if (writes == 0) Ok(DWriteCreateFactory(1, new("b859ee5a-d838-4b5b-a2e8-1adc7d93db48"), out writes));
        if (makes == 0) Ok(CoCreateInstance(new("cacaf262-9370-4615-a13b-9f5539da4c0a"), 0, 1, new("ec5ec8a9-c395-4314-9c77-54d7a935ff70"), out makes));
        // One surface for all of them. Making one takes far longer than drawing on it.
        if (surface != size)
        {
            surface = 0;
            foreach (var o in new[] { format, brush, target, bitmap }) if (o != 0) Marshal.Release(o);
            bitmap = target = brush = format = 0;
            fixed (IntPtr* bitmap = &this.bitmap, target = &this.target, brush = &this.brush, format = &this.format)
            {
                Guid pixels = new("6fddc324-4e03-4bfe-b185-3d77768dc910");
                Ok(((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, Guid*, int, IntPtr*, int>)Slot(makes, 17))(makes, (uint)size, (uint)size, &pixels, 2, bitmap));
                var how = new Target { format = 87, alpha = 1, x = 96, y = 96 };
                Ok(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, Target*, IntPtr*, int>)Slot(draws, 13))(draws, *bitmap, &how, target));
                var gray = new Four { a = 0.6f, b = 0.6f, c = 0.6f, d = 1 }; // for the few without colors: Windows draws flags as two letters
                Ok(((delegate* unmanaged[Stdcall]<IntPtr, Four*, void*, IntPtr*, int>)Slot(*target, 8))(*target, &gray, null, brush));
                fixed (char* font = "Segoe UI Emoji") fixed (char* lang = "en-us")
                    Ok(((delegate* unmanaged[Stdcall]<IntPtr, char*, IntPtr, int, int, int, float, char*, IntPtr*, int>)Slot(writes, 15))(writes, font, 0, 400, 0, 5, size * 0.74f, lang, format));
                ((delegate* unmanaged[Stdcall]<IntPtr, int, int>)Slot(*format, 3))(*format, 2);
                ((delegate* unmanaged[Stdcall]<IntPtr, int, int>)Slot(*format, 4))(*format, 2);
                ((delegate* unmanaged[Stdcall]<IntPtr, int, int>)Slot(*format, 5))(*format, 1);
                ((delegate* unmanaged[Stdcall]<IntPtr, int, void>)Slot(*target, 34))(*target, 2);
            }
            surface = size;
        }
        ((delegate* unmanaged[Stdcall]<IntPtr, void>)Slot(target, 48))(target);
        var clear = new Four();
        ((delegate* unmanaged[Stdcall]<IntPtr, Four*, void>)Slot(target, 47))(target, &clear);
        var area = new Four { c = size, d = size };
        fixed (char* t = text) ((delegate* unmanaged[Stdcall]<IntPtr, char*, uint, IntPtr, Four*, IntPtr, int, int, void>)Slot(target, 27))(target, t, (uint)text.Length, format, &area, brush, 4, 0);
        Ok(((delegate* unmanaged[Stdcall]<IntPtr, void*, void*, int>)Slot(target, 49))(target, null, null));
        var bits = new byte[size * size * 4];
        fixed (byte* b = bits) Ok(((delegate* unmanaged[Stdcall]<IntPtr, void*, uint, uint, byte*, int>)Slot(bitmap, 7))(bitmap, null, (uint)size * 4, (uint)bits.Length, b));
        var res = BitmapSource.Create(size, size, 96, 96, PixelFormats.Pbgra32, null, bits, size * 4);
        res.Freeze();
        return res;
    }
}
}
