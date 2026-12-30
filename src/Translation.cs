using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Winnow;

/// Between English and Spanish, on this PC, once the two models have been downloaded. Only for one thread at a time.
static class Translation
{
    // The models as Mozilla made them, both ways, packed together and kept with Winnow's releases.
    public const string Link = "https://github.com/JSheeep/winnow/releases/download/translate-1/translate-en-es.zip";
    const string Sha256 = "a506b7de4c9c4d1e2ed7aed7b08fc0f675d8ea2d8c793f91b223408bc548aa7d";
    const long Size = 46378937;
    public static string SizeText => $"{Size / 1_000_000} MB";
    static readonly string[] files = ["en-es.bin", "es-en.bin", "words.spm"];

    static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Winnow", "translate");
    public static bool Here => files.All(f => File.Exists(Path.Combine(Folder, f)));

    // ---------- what's asked ----------
    static readonly (string name, string code, string words)[] languages =
    [
        ("Spanish", "es", "spanish español espanol castellano"), ("English", "en", "english inglés ingles"), ("French", "fr", "french français"), ("German", "de", "german deutsch"),
        ("Italian", "it", "italian italiano"), ("Portuguese", "pt", "portuguese português"), ("Chinese", "zh-CN", "chinese mandarin"), ("Japanese", "ja", "japanese"), ("Korean", "ko", "korean"),
        ("Arabic", "ar", "arabic"), ("Hebrew", "iw", "hebrew"), ("Russian", "ru", "russian"), ("Ukrainian", "uk", "ukrainian"), ("Polish", "pl", "polish"), ("Dutch", "nl", "dutch"), ("Greek", "el", "greek"),
        ("Turkish", "tr", "turkish"), ("Hindi", "hi", "hindi"), ("Vietnamese", "vi", "vietnamese"), ("Tagalog", "tl", "tagalog filipino"), ("Haitian Creole", "ht", "creole"), ("Swedish", "sv", "swedish"), ("Latin", "la", "latin")
    ];

    public sealed record Request(string Words, string To, string Code)
    {
        public bool Ours => Code is "es" or "en";
    }

    static readonly string named = string.Join('|', languages.SelectMany(l => l.words.Split(' ')));
    static (string name, string code)? Language(string word) => languages.Where(l => l.words.Split(' ').Contains(word.ToLowerInvariant())).Select(l => ((string, string)?)(l.name, l.code)).FirstOrDefault();
    const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.Singleline;

    /// "translate see you tomorrow", "how do you say thank you in spanish", "good night in spanish". Null when it's something else.
    public static Request? Read(string text)
    {
        text = text.Trim();
        Request? As(string words, string language) => words.Trim().Trim('"', '“', '”') is { Length: > 0 } w && Language(language) is { } l ? new(w, l.name, l.code) : null;
        if (Regex.Match(text, $@"^(?:translate|traduce|traducir)\s+(?:this\s+)?(?:in)?(?:to|al?)\s+({named})\s*[:,]?\s+(.+)$", Loose) is { Success: true } a) return As(a.Groups[2].Value, a.Groups[1].Value);
        if (Regex.Match(text, $@"^(?:translate|traduce|traducir)\s+(.+?)\s+(?:(?:in)?to|in|al?|en)\s+({named})[?.]?$", Loose) is { Success: true } b) return As(b.Groups[1].Value, b.Groups[2].Value);
        if (Regex.Match(text, @"^(?:translate|traduce|traducir)\s*:?\s+(.+)$", Loose) is { Success: true } c && !Regex.IsMatch(c.Groups[1].Value, $@"^(?:(?:in)?to|in|al?|en)(?:\s+(?:{named}))?$", Loose)) return Guess(c.Groups[1].Value);
        if (Regex.Match(text, $@"^(?:how (?:do|would|can) (?:you|i) say|how to say|what(?:'s|’s| is)|c[oó]mo se dice)\s+(.+?)\s+(?:in|en)\s+({named})\??$", Loose) is { Success: true } d) return As(d.Groups[1].Value, d.Groups[2].Value);
        if (Regex.Match(text, @"^(.+?)\s+(?:in|en)\s+(spanish|español)$", Loose) is { Success: true } e) return As(e.Groups[1].Value, e.Groups[2].Value);
        return null;
    }

    /// To the other language than it's in.
    public static Request Guess(string words) => Spanish(words) ? new(words.Trim(), "English", "en") : new(words.Trim(), "Spanish", "es");

    static readonly HashSet<string> es = [.. "el la los las un una unos unas de del al que y e o u en es son está estan están soy eres somos por para con sin sobre como cómo cuando cuándo donde dónde quien quién qué se su sus mi mis tu tus te lo le les nos ya muy más mas pero si sí hay ser tiene tengo hola gracias buenos buenas días tardes noches hasta mañana hoy ayer usted ustedes ella ellos esto esta este ese esa eso porque también favor señor señora ahora casa agua tiempo todo todos nada algo bien puede puedo quiero necesito".Split(' ')];
    static readonly HashSet<string> en = [.. "the a an of to and or in is are was were be been i you he she it we they my your his her its our their this that these those for with without on at by from as if but not do does did have has had will would can could should what when where who how why which there here please thanks thank hello good morning night tomorrow today yesterday yes him them us so just about out up now need want".Split(' ')];

    /// By the letters and small words only Spanish has. What's unclear counts as English.
    public static bool Spanish(string text)
    {
        int score = text.Count(c => "ñÑ¿¡".Contains(c)) * 3 + text.Count(c => "áéíóúÁÉÍÓÚ".Contains(c));
        foreach (Match m in Regex.Matches(text.ToLowerInvariant(), @"\p{L}+(?:['’]\p{L}+)?")) score += (es.Contains(m.Value) ? 1 : 0) - (en.Contains(m.Value) || m.Value.Contains('\'') ? 1 : 0);
        return score > 0;
    }

    // ---------- doing it ----------
    static Translator? loaded;
    static string which = "";
    static readonly object busy = new();

    /// The text in the other language, with its lines and spaces kept.
    public static string Do(string text, string to)
    {
        lock (busy)
        {
            if (loaded == null || which != to) { loaded = null; loaded = new(Path.Combine(Folder, to == "es" ? files[0] : files[1]), Path.Combine(Folder, files[2])); which = to; }
            var res = new StringBuilder();
            foreach (var (words, after) in Sentences(text)) res.Append(words == "" ? "" : Whole(loaded.Translate(words))).Append(after);
            return res.ToString();
        }
    }

    /// Typed without its question mark, a question comes back with only the first of the two that Spanish has.
    internal static string Whole(string s) => s.LastIndexOf('¿') > s.LastIndexOf('?') ? s.TrimEnd('.') + "?" : s.LastIndexOf('¡') > s.LastIndexOf('!') ? s.TrimEnd('.') + "!" : s;

    /// Gives back the 40 MB or so one takes. Loading it again takes a moment nobody notices.
    public static void LetGo() { if (System.Threading.Monitor.TryEnter(busy)) try { loaded = null; } finally { System.Threading.Monitor.Exit(busy); } }

    /// One sentence at a time is what the models know. After is the space or the new line that followed it.
    internal static IEnumerable<(string words, string after)> Sentences(string text)
    {
        int from = 0;
        foreach (Match m in Regex.Matches(text, @"(?<=[.!?…]['""”’)\]]*)[ \t]+(?=['""“‘(\[¿¡]*[\p{Lu}\d¿¡])|\s*\n\s*"))
        {
            // Not after "Dr." or an initial, unless a new line follows.
            if (!m.Value.Contains('\n') && Regex.IsMatch(text[from..m.Index], @"(?:^|[\s(])(?:Mr|Mrs|Ms|Dr|Dra|Sr|Sra|Srta|St|Prof|Ave|vs|No|Núm|approx|aprox|e\.g|i\.e|p\. ?ej|Ud|Uds|\p{Lu})\.$")) continue;
            foreach (var part in Short(text[from..m.Index])) yield return part;
            yield return ("", m.Value);
            from = m.Index + m.Length;
        }
        foreach (var part in Short(text[from..])) yield return part;
    }

    /// Something very long without a full stop is cut at a comma, or else between two words.
    static IEnumerable<(string, string)> Short(string s)
    {
        while (s.Length > 600)
        {
            int cut = s.LastIndexOfAny([',', ';', ':'], 600);
            if (cut < 200) cut = s.LastIndexOf(' ', 600);
            if (cut < 1) cut = 600; else if (s[cut] != ' ') cut++;
            yield return (s[..cut].Trim(), " ");
            s = s[cut..].TrimStart();
        }
        if (s.Trim() != "") yield return (s.Trim(), "");
    }

    // ---------- getting it ----------
    static Task? fetching;
    public static bool Fetching => fetching is { IsCompleted: false };
    public static volatile int Percent;

    /// Downloads both ways and checks them. Only for the interface's thread.
    public static Task Fetch() => Fetching ? fetching! : fetching = Task.Run(async () =>
    {
        Percent = 0;
        string dir = Folder + ".new", zip = Path.Combine(dir, "all.zip");
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        Directory.CreateDirectory(dir);
        try
        {
            using (var c = new HttpClient { Timeout = TimeSpan.FromMinutes(30) })
            {
                c.DefaultRequestHeaders.UserAgent.ParseAdd("Winnow/" + Updates.Current);
                using var res = await c.GetAsync(Link, HttpCompletionOption.ResponseHeadersRead);
                res.EnsureSuccessStatusCode();
                await using var from = await res.Content.ReadAsStreamAsync();
                await using var to = File.Create(zip);
                var buf = new byte[1 << 16];
                long done = 0;
                for (int n; (n = await from.ReadAsync(buf)) > 0;)
                {
                    await to.WriteAsync(buf.AsMemory(0, n));
                    Percent = (int)Math.Min(100, (done += n) * 100 / Size);
                }
            }
            Unpack(zip, dir);
        }
        catch { try { Directory.Delete(dir, true); } catch (IOException) { } throw; }
    });

    internal static void Unpack(string zip, string dir)
    {
        using (var s = File.OpenRead(zip)) if (!Convert.ToHexString(SHA256.HashData(s)).Equals(Sha256, StringComparison.OrdinalIgnoreCase)) throw new IOException("The download didn't match.");
        using (var z = ZipFile.OpenRead(zip)) foreach (var e in z.Entries.Where(e => files.Contains(e.FullName) || e.FullName == "LICENSE.txt")) e.ExtractToFile(Path.Combine(dir, e.Name), true);
        File.Delete(zip);
        Remove();
        Directory.Move(dir, Folder);
    }

    public static void Remove() { LetGo(); if (Directory.Exists(Folder)) Directory.Delete(Folder, true); }
}
