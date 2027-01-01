using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Winnow;

/// What was read for the AI: the words, and where they're from. Wrong: why there aren't any, for the person who asked.
sealed record Found(string Text, string From, string Wrong = "", string Link = "");

/// Reads the words in a window, a web page or a file. Each can take seconds, so none of it is for the interface's thread.
static class Readers
{
    public const int Most = 1_200_000; // letters, which is a very long book

    // ---------- a window ----------
    [DllImport("user32")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
    [DllImport("user32")] static extern bool GetWindowRect(IntPtr h, out Native.Rc r);
    [DllImport("user32")] static extern bool IsIconic(IntPtr h);

    /// The window as it looks by itself, also when something is in front of it, or as it is on the screen. Null when it doesn't show itself to others.
    public static BitmapSource? Picture(IntPtr h, bool screen = false)
    {
        if (IsIconic(h) || !GetWindowRect(h, out var r) || r.R - r.L < 20 || r.B - r.T < 20) return null;
        using var c = new Shot.Canvas(r);
        if (screen ? !c.Take(false) : !c.Draw(dc => PrintWindow(h, dc, 2))) return null;
        var bits = new byte[c.W * 4 * c.H];
        Marshal.Copy(c.Bits, bits, 0, bits.Length);
        bool same = true; // all one color means it kept itself to itself
        for (int i = 4; i < bits.Length && same; i += 4 * 37) same = Math.Abs(bits[i] - bits[0]) + Math.Abs(bits[i + 1] - bits[1]) + Math.Abs(bits[i + 2] - bits[2]) < 6;
        if (same) return null;
        var b = BitmapSource.Create(c.W, c.H, 96, 96, PixelFormats.Bgr32, null, bits, c.W * 4);
        b.Freeze();
        return b;
    }

    /// Aside: takes Winnow's own window out of what others see of the screen, for the ones that can only be read from there.
    public static Found Window(IntPtr h, Action<bool> aside)
    {
        string name = OpenWindows.TitleOf(h);
        var p = Picture(h);
        if (p == null)
        {
            aside(true);
            try { Thread.Sleep(60); p = Picture(h, true); } finally { aside(false); }
        }
        if (p == null) return new("", name, "That window can't be read. Select the text there instead");
        var (bits, w, he) = Shots.Bits(p);
        if (SystemLink.ReadNow(bits, w, he) is not { } lines) return new("", name, "Windows can't read text in your language yet");
        return lines.Count == 0 ? new("", name, "There are no words in that window") : new(string.Join("\n", lines), name);
    }

    // ---------- a web page ----------
    /// The page that's showing in this browser, from the browser itself, so nothing is asked of the website. That also works for pages you're signed in to.
    public static Found Page(OpenWindow browser)
    {
        string title = Bare(browser.Title), link = "";
        long stop = Environment.TickCount64 + 9000;
        try
        {
            var window = AutomationElement.FromHandle(browser.Handle);
            string best = "";
            // The first time someone asks, a browser needs a moment to get this ready.
            for (int i = 0; i < 6 && best.Length < 400 && Environment.TickCount64 < stop; i++)
            {
                if (i > 0) Thread.Sleep(350);
                foreach (var d in Documents(window, stop))
                {
                    if (Words(d, stop) is var t && t.Length > best.Length) best = t;
                    if (best.Length > 400) break; // the largest is the page. Something smaller can be a message on top of it
                }
            }
            link = Address(browser, window);
            if (Tidy(Apart(best)) is { Length: > 60 } text) return new(Cut(text), title, "", link);
        }
        catch (Exception ex) when (ex is ElementNotAvailableException or COMException or InvalidOperationException or ArgumentException or TimeoutException) { Log.Write("page " + ex.GetType().Name); }
        return new("", title, browser.App == "" ? "The browser didn't show the page" : $"{browser.App} didn't show the page", link);
    }

    /// Firefox gives its paragraphs without anything between them.
    internal static string Apart(string s) => s.Count(c => c == '\n') > s.Length / 600 ? s : Regex.Replace(s, @"(?<=[\p{Ll}\d][.!?:…)”""])(?=[\p{Lu}“""])", "\n");

    static string Bare(string title) => Regex.Replace(title, @"\s+[-–—]\s+(?:Google Chrome|Mozilla Firefox|Zen Browser|Brave|Vivaldi|Opera|(?:Personal|Work|Profile \d+)?\s*[-–—]?\s*Microsoft\W*Edge|LibreWolf|Waterfox|Floorp).*$", "").Trim();

    /// The pages in it that are on the screen, the largest first.
    static List<AutomationElement> Documents(AutomationElement window, long stop)
    {
        var res = new List<(AutomationElement el, double size)>();
        foreach (AutomationElement d in window.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Document)))
        {
            if (Environment.TickCount64 > stop) break;
            if (d.Current.IsOffscreen) continue;
            var r = d.Current.BoundingRectangle;
            if (!r.IsEmpty && r.Width > 150 && r.Height > 100) res.Add((d, r.Width * r.Height));
        }
        return [.. res.OrderByDescending(x => x.size).Take(3).Select(x => x.el)];
    }

    static string Words(AutomationElement page, long stop)
    {
        if (page.TryGetCurrentPattern(TextPattern.Pattern, out var p) && ((TextPattern)p).DocumentRange.GetText(Most) is { } s && s.Trim().Length > 60) return s;
        // Some only say it piece by piece.
        var ask = new CacheRequest { TreeScope = TreeScope.Element };
        ask.Add(AutomationElement.ControlTypeProperty);
        ask.Add(AutomationElement.NameProperty);
        var walk = TreeWalker.ControlViewWalker;
        var all = new StringBuilder();
        var todo = new Stack<AutomationElement>([page.GetUpdatedCache(ask)]);
        for (int n = 0; todo.Count > 0 && n < 30_000 && all.Length < Most && Environment.TickCount64 < stop; n++)
        {
            var el = todo.Pop();
            if (el.Cached.ControlType == ControlType.Text) { if (el.Cached.Name.Trim() is { Length: > 0 } t) all.Append(t).Append('\n'); continue; }
            var inside = new List<AutomationElement>();
            for (var c = walk.GetFirstChild(el, ask); c != null; c = walk.GetNextSibling(c, ask)) inside.Add(c);
            for (int i = inside.Count - 1; i >= 0; i--) todo.Push(inside[i]);
        }
        return all.ToString();
    }

    /// Its address, for when the page itself can't be read.
    static string Address(OpenWindow browser, AutomationElement window)
    {
        if (Sessions.Folder(browser.Path) != null)
        {
            string now = browser.Title;
            try { return Sessions.Of(browser.Path).Where(p => p.Title.Length > 2 && now.StartsWith(p.Title, StringComparison.Ordinal)).MaxBy(p => p.Title.Length)?.Url ?? ""; }
            catch (Exception ex) { Log.Write("page address", ex); return ""; }
        }
        var bar = window.FindFirst(TreeScope.Descendants, new AndCondition(new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit), new PropertyCondition(AutomationElement.IsValuePatternAvailableProperty, true)));
        if (bar == null || !bar.TryGetCurrentPattern(ValuePattern.Pattern, out var v)) return "";
        string at = ((ValuePattern)v).Current.Value.Trim();
        if (!at.Contains("://")) at = "https://" + at;
        return Uri.TryCreate(at, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" && u!.Host.Contains('.') ? at : "";
    }

    /// The page from its website, like a browser that isn't signed in would get it. Only when someone chooses that.
    public static Found Website(string link, string title)
    {
        if (!Uri.TryCreate(link, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https")) return new("", title, "That page has no address to read it from");
        try
        {
            using var web = new HttpClient(new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All, UseCookies = false }) { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = 12_000_000 };
            web.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) Winnow/" + Updates.Current);
            web.DefaultRequestHeaders.Accept.ParseAdd("text/html,text/plain;q=0.8");
            using var res = web.GetAsync(u).GetAwaiter().GetResult();
            if (!res.IsSuccessStatusCode) return new("", title, $"The website didn't give the page ({(int)res.StatusCode})");
            if (res.Content.Headers.ContentType?.MediaType is { } kind && !kind.StartsWith("text/") && !kind.Contains("html")) return new("", title, "That isn't a page with words in it");
            string text = FromHtml(Decode(res.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult(), res.Content.Headers.ContentType?.CharSet));
            return text.Length < 200 ? new("", title, "The website only shows that page in a browser. Select the text there instead") : new(Cut(text), title, "", link);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException) { Log.Write("website " + ex.GetType().Name); return new("", title, "The website couldn't be reached"); }
    }

    /// The words of a page, without menus and everything else around them where that can be told.
    public static string FromHtml(string html)
    {
        const RegexOptions all = RegexOptions.IgnoreCase | RegexOptions.Singleline;
        html = Regex.Replace(html, @"<!--.*?-->", "", all);
        html = Regex.Replace(html, @"<(script|style|noscript|svg|template|iframe|select|button)\b.*?</\1\s*>", " ", all);
        foreach (string part in new[] { "article", "main" })
            if (Regex.Match(html, $@"<{part}\b.*</{part}\s*>", all) is { Success: true } m && Plain(m.Value) is { Length: > 600 } t) return t;
        return Plain(Regex.Replace(Regex.Replace(html, @"<head\b.*?</head\s*>", " ", all), @"<(nav|header|footer|aside)\b.*?</\1\s*>", " ", all));
    }

    static string Plain(string html)
    {
        html = Regex.Replace(html, @"\s+", " ");
        html = Regex.Replace(html, @"<li\b[^>]*>", "\n- ", RegexOptions.IgnoreCase);
        html = Regex.Replace(html, @"<(?:br|/?(?:p|div|section|article|main|h[1-6]|tr|ul|ol|table|blockquote|pre))\b[^>]*>", "\n", RegexOptions.IgnoreCase);
        html = Regex.Replace(html, @"</t[dh]>", "\t", RegexOptions.IgnoreCase);
        return Tidy(WebUtility.HtmlDecode(Regex.Replace(html, @"<[^>]+>", "")));
    }

    // ---------- a file ----------
    static readonly HashSet<string> plain = new(StringComparer.OrdinalIgnoreCase) { ".txt", ".md", ".markdown", ".log", ".csv", ".tsv", ".json", ".xml", ".yaml", ".yml", ".ini", ".cfg", ".srt", ".vtt", ".tex", ".py", ".js", ".ts", ".tsx", ".jsx", ".cs", ".cpp", ".c", ".h", ".java", ".go", ".rs", ".rb", ".php", ".ps1", ".bat", ".cmd", ".sh", ".sql", ".css" };
    static readonly HashSet<string> other = new(StringComparer.OrdinalIgnoreCase) { ".pdf", ".docx", ".pptx", ".odt", ".rtf", ".doc", ".html", ".htm" };
    public static bool CanRead(string path) => Path.GetExtension(path) is { Length: > 0 } e && (plain.Contains(e) || other.Contains(e));
    public static readonly string Kinds = string.Join('|', plain.Concat(other).Select(e => e[1..]));
    public static readonly string Filter = "Files with words in them|" + string.Join(';', other.Concat(plain).Select(e => "*" + e));

    /// Doing: told how far it is, for a scan of many pages.
    public static Found File(string path, Action<string>? doing = null, CancellationToken stop = default)
    {
        string name = Path.GetFileName(path), ending = Path.GetExtension(path).ToLowerInvariant();
        try
        {
            var f = new FileInfo(path);
            if (!f.Exists) return new("", name, "That file isn't there anymore");
            if (f.Length > 300_000_000) return new("", name, "That file is too large to read");
            string text = plain.Contains(ending) ? Decode(Start(path, 5_000_000), null) : ending switch
            {
                ".html" or ".htm" => FromHtml(Decode(Start(path, 12_000_000), null)),
                ".docx" => Zipped(path, n => n is "word/document.xml" or "word/footnotes.xml"),
                ".pptx" => Zipped(path, n => Regex.IsMatch(n, @"^ppt/slides/slide\d+\.xml$")),
                ".odt" => Zipped(path, n => n == "content.xml"),
                _ => Filtered(path)
            };
            text = Tidy(text);
            if (ending == ".pdf" && text.Length < 100)
            {
                // A scan has no words in it, only pictures of them.
                var (seen, locked) = SystemLink.ReadPdf(path, (at, of) => doing?.Invoke($"Reading page {at} of {of}"), stop);
                if (locked) return new("", name, "That PDF has a password");
                if (Tidy(seen) is { } t && t.Length > text.Length) text = t;
            }
            return text.Length < 2 ? new("", name, "There are no words in that file") : new(Cut(text), name);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or COMException or System.Xml.XmlException) { Log.Write("reading a file", ex); return new("", name, ex is InvalidDataException or System.Xml.XmlException ? "That file is damaged, or has a password" : "That file couldn't be read. It may be open in an app"); }
    }

    static byte[] Start(string path, int most)
    {
        using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var b = new byte[(int)Math.Min(most, s.Length)];
        int n = s.ReadAtLeast(b, b.Length, false);
        return n == b.Length ? b : b[..n];
    }

    /// Text of any of the usual kinds. What isn't marked and isn't UTF-8 is from an old Windows app.
    internal static string Decode(byte[] b, string? said)
    {
        if (b is [0xEF, 0xBB, 0xBF, ..]) return Encoding.UTF8.GetString(b, 3, b.Length - 3);
        if (b is [0xFF, 0xFE, ..]) return Encoding.Unicode.GetString(b, 2, b.Length - 2);
        if (b is [0xFE, 0xFF, ..]) return Encoding.BigEndianUnicode.GetString(b, 2, b.Length - 2);
        try { if (said?.Trim('"') is { Length: > 0 } name && !name.Equals("utf-8", StringComparison.OrdinalIgnoreCase)) return Encoding.GetEncoding(name).GetString(b); } catch (ArgumentException) { }
        string s = Encoding.UTF8.GetString(b);
        return s.Count(c => c == '\uFFFD') > 1 + s.Length / 2000 ? Encoding.Latin1.GetString(b) : s;
    }

    /// Word, PowerPoint and OpenDocument files are a zip with the text in it. Only that text is taken, in order.
    static string Zipped(string path, Func<string, bool> which)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var zip = new ZipArchive(file, ZipArchiveMode.Read);
        var all = new StringBuilder();
        foreach (var e in zip.Entries.Where(e => which(e.FullName)).OrderBy(e => e.FullName.Length).ThenBy(e => e.FullName, StringComparer.Ordinal))
        {
            using var s = e.Open();
            using var x = System.Xml.XmlReader.Create(s, new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Prohibit, XmlResolver = null });
            bool odt = e.FullName == "content.xml";
            int into = 0; // inside something that holds words
            while (x.Read() && all.Length < Most)
                if (x.NodeType == System.Xml.XmlNodeType.Element)
                {
                    if (x.LocalName is "tab") all.Append('\t');
                    else if (x.LocalName is "br" or "line-break" or "cr") all.Append('\n');
                    else if (x.LocalName is "s" && odt) all.Append(' ');
                    if (!x.IsEmptyElement && (odt ? x.LocalName is "p" or "h" : x.LocalName == "t")) into++;
                }
                else if (x.NodeType == System.Xml.XmlNodeType.EndElement)
                {
                    if (odt ? x.LocalName is "p" or "h" : x.LocalName == "t") into--;
                    if (x.LocalName is "p" or "h") all.Append('\n');
                    else if (x.LocalName is "tc" or "table-cell") { while (all.Length > 0 && all[^1] == '\n') all.Length--; all.Append('\t'); }
                    else if (x.LocalName is "tr" or "table-row") all.Append('\n');
                }
                else if (into > 0 && x.NodeType is System.Xml.XmlNodeType.Text or System.Xml.XmlNodeType.SignificantWhitespace or System.Xml.XmlNodeType.Whitespace && into > 0) all.Append(x.Value);
            all.Append('\n');
        }
        return all.ToString();
    }

    // ---------- with what Windows itself reads files with, for its search ----------
    [StructLayout(LayoutKind.Sequential)] struct Chunk { public uint id; public int broken, flags; public uint locale; public Guid set; public uint kind, pad; public IntPtr prop; public uint source, start, length; }
    [ComImport, Guid("89BCB740-6119-101A-BCB7-00DD010655AF"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFilter { [PreserveSig] int Init(uint flags, uint count, IntPtr attributes, out uint res); [PreserveSig] int GetChunk(out Chunk c); [PreserveSig] int GetText(ref uint size, [Out, MarshalAs(UnmanagedType.LPArray)] char[] text); [PreserveSig] int GetValue(out IntPtr v); }
    [ComImport, Guid("00000109-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPersistStream { void GetClassID(out Guid id); [PreserveSig] int IsDirty(); [PreserveSig] int Load(IStream s); }
    [ComImport, Guid("b824b49d-22ac-4161-ac8a-9916e8fa3f7f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ITakesStream { [PreserveSig] int Initialize(IStream s, uint mode); }
    [DllImport("query", CharSet = CharSet.Unicode)] static extern int LoadIFilter(string path, IntPtr outer, [MarshalAs(UnmanagedType.IUnknown)] out object? filter);
    [DllImport("shlwapi", CharSet = CharSet.Unicode)] static extern int SHCreateStreamOnFileEx(string path, uint mode, uint attributes, bool create, IntPtr template, out IStream? s);

    static string Filtered(string path)
    {
        IFilter? f = null;
        IStream? from = null;
        try
        {
            if (LoadIFilter(path, 0, out var got) >= 0) f = got as IFilter;
            if (f == null && Reader(Path.GetExtension(path)) is { } id && Type.GetTypeFromCLSID(id) is { } t && SHCreateStreamOnFileEx(path, 0x40, 0, false, 0, out from) >= 0 && from != null)
            {
                object made = Activator.CreateInstance(t)!;
                if (made is ITakesStream a && a.Initialize(from, 0) >= 0 || made is IPersistStream b && b.Load(from) >= 0) f = made as IFilter;
            }
            if (f == null) { Log.Write("no reader for " + Path.GetExtension(path)); return ""; }
            if (f.Init(1 | 2 | 4 | 8 | 16, 0, 0, out _) < 0) return "";
            var all = new StringBuilder();
            var buf = new char[4096];
            for (int wrong = 0; all.Length < Most && wrong < 50;)
            {
                int hr = f.GetChunk(out var c);
                if (hr == unchecked((int)0x80041700)) break; // that was all
                if (hr < 0) { wrong++; continue; }
                if ((c.flags & 1) == 0) continue;
                if (c.broken is 2 or 3 or 4) all.Append('\n'); else if (c.broken == 1) all.Append(' ');
                while (true)
                {
                    uint n = (uint)buf.Length - 1;
                    hr = f.GetText(ref n, buf);
                    if (hr < 0) break;
                    all.Append(buf, 0, (int)Math.Min(n, buf.Length));
                    if (hr == 0x41709 || n == 0) break;
                }
            }
            return all.ToString();
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or DllNotFoundException or EntryPointNotFoundException or MissingMethodException) { Log.Write("reader for " + Path.GetExtension(path), ex); return ""; }
        finally { if (f != null) Marshal.ReleaseComObject(f); if (from != null) Marshal.ReleaseComObject(from); }
    }

    /// Which part of Windows reads this kind of file.
    static Guid? Reader(string ending)
    {
        static string? Said(string key) { using var k = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey(key); return k?.GetValue(null) as string; }
        return Said(ending + @"\PersistentHandler") is { } p && Said($@"CLSID\{p}\PersistentAddinsRegistered\{{89BCB740-6119-101A-BCB7-00DD010655AF}}") is { } id && Guid.TryParse(id, out var g) ? g : null;
    }

    // ---------- the words themselves ----------
    static string Cut(string s) => s.Length > Most ? s[..Most] : s;

    /// Without the empty lines and the spaces that only were for how it looked.
    public static string Tidy(string s)
    {
        s = s.Replace("\r\n", "\n").Replace('\r', '\n').Replace('\u00A0', ' ').Replace("\u200B", "").Replace("\uFFFC", "").Replace("\0", "");
        s = Regex.Replace(s, @"[ \f\v]{2,}", " ");
        s = Regex.Replace(s, @"[ \t]+\n", "\n");
        return Regex.Replace(s, @"\n{3,}", "\n\n").Trim();
    }

    // ---------- in parts ----------
    /// How much of what a model can take this is. Letters of other alphabets take more.
    public static int Weight(ReadOnlySpan<char> s) { int n = 0; foreach (char c in s) n += c < 0x80 ? 2 : c < 0x250 ? 3 : 7; return n / 2; }

    /// Cut where a paragraph ends, or else a line, a sentence or a word. After: what was between it and the next one.
    public static List<(string text, string after)> Parts(string s, int size)
    {
        var res = new List<(string, string)>();
        int at = 0;
        while (at < s.Length)
        {
            int end = at, weight = 0;
            while (end < s.Length && weight < size * 2) { char c = s[end++]; weight += c < 0x80 ? 2 : c < 0x250 ? 3 : 7; }
            if (end < s.Length)
            {
                int least = at + (end - at) / 2, cut = -1;
                foreach (string mark in new[] { "\n\n", "\n", ". ", "? ", "! ", " " })
                    if (s.LastIndexOf(mark, end - 1, end - least, StringComparison.Ordinal) is >= 0 and var m) { cut = m + (mark[0] is '.' or '?' or '!' ? 1 : 0); break; }
                if (cut > at) end = cut; else if (char.IsHighSurrogate(s[end - 1])) end--;
            }
            int next = end;
            while (next < s.Length && char.IsWhiteSpace(s[next])) next++;
            if (s[at..end].Trim() != "") res.Add((s[at..end], s[end..next]));
            at = next;
        }
        return res;
    }
}

/// A PDF without words in it, page by page, the way you'd see it.
sealed unsafe partial class SystemLink
{
    static Guid PdfStatics = new("433a0b5f-c007-4788-90f2-08143d922599");
    static Guid PdfOptions = new("3c98056f-b7cf-4c29-9a04-52d90267f425");
    static Guid RandomStream = new("905a0fe1-bc53-11df-8c49-001e4fc686da");
    [DllImport("shcore", CharSet = CharSet.Unicode)] static extern int CreateRandomAccessStreamOnFile(string path, uint mode, ref Guid iid, out IntPtr s);

    /// An object of this kind, seen as the interface that's asked for.
    static IntPtr Make(string cls, ref Guid iid)
    {
        if (WindowsCreateString(cls, cls.Length, out var h) < 0) return 0;
        int hr = RoActivateInstance(h, out var made);
        WindowsDeleteString(h);
        if (hr < 0 || made == 0) return 0;
        hr = Marshal.QueryInterface(made, in iid, out var res);
        Marshal.Release(made);
        return hr >= 0 ? res : 0;
    }

    public static (string text, bool locked) ReadPdf(string path, Action<int, int> at, CancellationToken stop, int most = 60)
    {
        IntPtr pdfs = 0, file = 0, op = 0, doc = 0;
        try
        {
            if ((pdfs = Factory("Windows.Data.Pdf.PdfDocument", ref PdfStatics)) == 0 || CreateRandomAccessStreamOnFile(path, 0, ref RandomStream, out file) < 0) { Log.Write("pdf: no reader"); return ("", false); }
            int hr = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr*, int>)Slot(pdfs, 8))(pdfs, file, &op);
            if (op == 0 || !Wait(op, 30000) || (doc = Get(op, 8)) == 0)
            {
                int why = op != 0 && Marshal.QueryInterface(op, in AsyncInfo, out var info) >= 0 ? Failure(info) : hr;
                Log.Write($"pdf: {why:x}");
                return ("", why is unchecked((int)0x8007052B) or unchecked((int)0x80070056));
            }
            int n = Math.Max(0, GetInt(doc, 7));
            var all = new System.Text.StringBuilder();
            for (int i = 0; i < n && i < most; i++)
            {
                stop.ThrowIfCancellationRequested();
                at(i + 1, Math.Min(n, most));
                if (Drawn(doc, (uint)i) is not { } png) continue;
                var (bits, w, h) = Shots.Bits(BitmapFrame.Create(new MemoryStream(png), BitmapCreateOptions.None, BitmapCacheOption.OnLoad));
                if (ReadNow(bits, w, h) is not { } lines) return (all.ToString(), false);
                all.AppendJoin('\n', lines).Append("\n\n");
            }
            return (all.ToString(), false);
        }
        finally { foreach (var o in new[] { doc, op, file, pdfs }) if (o != 0) Marshal.Release(o); }

        static int Failure(IntPtr info) { int r = GetInt(info, 8); Marshal.Release(info); return r; }
    }

    static byte[]? Drawn(IntPtr doc, uint i)
    {
        IntPtr page = 0, how = 0, into = 0, op = 0, raw = 0;
        try
        {
            if (((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)Slot(doc, 6))(doc, i, &page) < 0 || page == 0) return null;
            how = Make("Windows.Data.Pdf.PdfPageRenderOptions", ref PdfOptions);
            into = Make("Windows.Storage.Streams.InMemoryRandomAccessStream", ref RandomStream);
            if (how == 0 || into == 0) return null;
            ((delegate* unmanaged[Stdcall]<IntPtr, uint, int>)Slot(how, 9))(how, 1700); // wide enough for small print
            if (((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, IntPtr*, int>)Slot(page, 7))(page, into, how, &op) < 0 || op == 0 || !Wait(op, 20000)) return null;
            if (CreateStreamOverRandomAccessStream(into, ref StreamIid, out raw) < 0) return null;
            var s = (IStream)Marshal.GetObjectForIUnknown(raw);
            s.Seek(0, 0, 0);
            var ms = new MemoryStream();
            var buf = new byte[65536];
            int got;
            do { got = 0; s.Read(buf, buf.Length, (IntPtr)(&got)); ms.Write(buf, 0, got); } while (got > 0 && ms.Length < 60_000_000);
            Marshal.ReleaseComObject(s);
            return ms.Length > 0 ? ms.ToArray() : null;
        }
        finally { foreach (var o in new[] { raw, op, into, how, page }) if (o != 0) Marshal.Release(o); }
    }
}
