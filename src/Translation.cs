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

/// Between English and other languages, on this PC, once a language has been downloaded. Between two others it goes by way of English. Only for one thread at a time.
static class Translation
{
    // Spanish, as Mozilla made it, both ways, packed together and kept with Winnow's releases. The other languages come from Mozilla itself.
    public const string Link = "https://github.com/JSheeep/winnow/releases/download/translate-1/translate-en-es.zip";
    const string Sha256 = "a506b7de4c9c4d1e2ed7aed7b08fc0f675d8ea2d8c793f91b223408bc548aa7d";
    const long Size = 46378937;
    static readonly string[] files = ["en-es.bin", "es-en.bin", "words.spm"];

    /// What can be downloaded, and about how many MB that is.
    public static readonly (string code, string name, int mb)[] Packs = [("es", "Spanish", 46), ("fr", "French", 65), ("de", "German", 65), ("it", "Italian", 65), ("pt", "Portuguese", 65), ("nl", "Dutch", 65), ("pl", "Polish", 65), ("ru", "Russian", 65), ("uk", "Ukrainian", 51), ("tr", "Turkish", 36), ("sv", "Swedish", 36), ("el", "Greek", 36)];
    public static readonly string[] Basic = ["es", "fr", "de", "it", "pt"];
    public static string NameOf(string code) => code == "en" ? "English" : Packs.FirstOrDefault(p => p.code == code).name ?? languages.FirstOrDefault(l => l.code == code).name ?? code;

    static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Winnow", "translate");
    static string FolderOf(string code) => code == "es" ? Folder : Path.Combine(Folder, code);
    static bool There(string code) => code == "es" ? files.All(f => File.Exists(Path.Combine(Folder, f))) : File.Exists(Path.Combine(Folder, code, "done"));
    static HashSet<string>? have;
    /// The languages that are on this PC, besides English.
    public static HashSet<string> Have => have ??= [.. Packs.Select(p => p.code).Where(There)];
    static (string model, string words) FilesOf(string from, string to)
    {
        string other = from == "en" ? to : from, dir = FolderOf(other);
        return other == "es" ? (Path.Combine(dir, from == "en" ? files[0] : files[1]), Path.Combine(dir, files[2])) : (Path.Combine(dir, $"{from}-{to}.bin"), Path.Combine(dir, $"{from}-{to}.spm"));
    }

    // ---------- what's asked ----------
    static readonly (string name, string code, string words)[] languages =
    [
        ("Spanish", "es", "spanish español espanol castellano"), ("English", "en", "english inglés ingles"), ("French", "fr", "french français"), ("German", "de", "german deutsch"),
        ("Italian", "it", "italian italiano"), ("Portuguese", "pt", "portuguese português"), ("Chinese", "zh-CN", "chinese mandarin"), ("Japanese", "ja", "japanese"), ("Korean", "ko", "korean"),
        ("Arabic", "ar", "arabic"), ("Hebrew", "iw", "hebrew"), ("Russian", "ru", "russian"), ("Ukrainian", "uk", "ukrainian"), ("Polish", "pl", "polish"), ("Dutch", "nl", "dutch"), ("Greek", "el", "greek"),
        ("Turkish", "tr", "turkish"), ("Hindi", "hi", "hindi"), ("Vietnamese", "vi", "vietnamese"), ("Tagalog", "tl", "tagalog filipino"), ("Haitian Creole", "ht", "creole"), ("Swedish", "sv", "swedish"), ("Latin", "la", "latin"),
        ("Indonesian", "id", "indonesian"), ("Thai", "th", "thai"), ("Czech", "cs", "czech"), ("Hungarian", "hu", "hungarian"), ("Romanian", "ro", "romanian"), ("Danish", "da", "danish"), ("Norwegian", "no", "norwegian"), ("Finnish", "fi", "finnish"),
        ("Bulgarian", "bg", "bulgarian"), ("Croatian", "hr", "croatian"), ("Serbian", "sr", "serbian"), ("Slovak", "sk", "slovak"), ("Catalan", "ca", "catalan"), ("Persian", "fa", "persian farsi"), ("Urdu", "ur", "urdu"), ("Bengali", "bn", "bengali"),
        ("Punjabi", "pa", "punjabi"), ("Tamil", "ta", "tamil"), ("Malay", "ms", "malay"), ("Swahili", "sw", "swahili")
    ];

    public sealed record Request(string Words, string To, string Code, string From)
    {
        /// The languages this needs that aren't here yet. Null when it can't be done on this PC at all.
        public List<string>? Missing => new[] { From, Code }.Where(c => c != "en").ToList() is var need && need.All(c => Packs.Any(p => p.code == c)) ? need.Where(c => !Have.Contains(c)).ToList() : null;
    }

    /// What English goes to when nobody says.
    public static string Usual = "es";

    static readonly string named = string.Join('|', languages.SelectMany(l => l.words.Split(' ')));
    static (string name, string code)? Language(string word) => languages.Where(l => l.words.Split(' ').Contains(word.ToLowerInvariant())).Select(l => ((string, string)?)(l.name, l.code)).FirstOrDefault();
    const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.Singleline;

    /// "translate see you tomorrow", "how do you say thank you in spanish", "good night in spanish". Null when it's something else.
    public static Request? Read(string text)
    {
        text = text.Trim();
        Request? As(string words, string language) => words.Trim().Trim('"', '“', '”') is { Length: > 0 } w && Language(language) is { } l ? new(w, l.name, l.code, Detect(w) is var from && from != l.code ? from : "en") : null;
        if (Regex.Match(text, $@"^(?:translate|traduce|traducir)\s+(?:this\s+)?(?:in)?(?:to|al?)\s+({named})\s*[:,]?\s+(.+)$", Loose) is { Success: true } a) return As(a.Groups[2].Value, a.Groups[1].Value);
        if (Regex.Match(text, $@"^(?:translate|traduce|traducir)\s+(.+?)\s+(?:(?:in)?to|in|al?|en)\s+({named})[?.]?$", Loose) is { Success: true } b) return As(b.Groups[1].Value, b.Groups[2].Value);
        if (Regex.Match(text, @"^(?:translate|traduce|traducir)\s*:?\s+(.+)$", Loose) is { Success: true } c && !Regex.IsMatch(c.Groups[1].Value, $@"^(?:(?:in)?to|in|al?|en)(?:\s+(?:{named}))?$", Loose)) return Guess(c.Groups[1].Value);
        if (Regex.Match(text, $@"^(?:how (?:do|would|can) (?:you|i) say|how to say|what(?:'s|’s| is)|c[oó]mo se dice)\s+(.+?)\s+(?:in|en)\s+({named})\??$", Loose) is { Success: true } d) return As(d.Groups[1].Value, d.Groups[2].Value);
        if (Regex.Match(text, @"^(.+?)\s+(?:in|en)\s+(spanish|español)$", Loose) is { Success: true } e) return As(e.Groups[1].Value, e.Groups[2].Value);
        return null;
    }

    /// To the other language than it's in.
    public static Request Guess(string words) => Detect(words) is var from && from != "en" ? new(words.Trim(), "English", "en", from) : new(words.Trim(), NameOf(Usual), Usual, "en");

    static readonly HashSet<string> es = [.. "el la los las un una unos unas de del al que y e o u en es son está estan están soy eres somos por para con sin sobre como cómo cuando cuándo donde dónde quien quién qué se su sus mi mis tu tus te lo le les nos ya muy más mas pero si sí hay ser tiene tengo hola gracias buenos buenas días tardes noches hasta mañana hoy ayer usted ustedes ella ellos esto esta este ese esa eso porque también favor señor señora ahora casa agua tiempo todo todos nada algo bien puede puedo quiero necesito no entiendo sé".Split(' ')];
    static readonly HashSet<string> en = [.. "the a an of to and or in is are was were be been i you he she it we they my your his her its our their this that these those for with without on at by from as if but not do does did have has had will would can could should what when where who how why which there here please thanks thank hello good morning night tomorrow today yesterday yes him them us so just about out up now need want".Split(' ')];

    // Small words that give the other ones away, and letters that few of the others have.
    static readonly (string code, HashSet<string> words, string letters)[] marks =
    [
        ("fr", [.. "le la les un une des du de et est sont je tu il elle nous vous ils elles que qui quoi dans pour avec sur pas ne ce cette mon ma mes ton ta tes son sa ses au aux mais où comment pourquoi quand bonjour merci très bien oui été avoir être fait c'est j'ai d'accord s'il n'est qu'il l'heure".Split(' ')], "çœèêëùû"),
        ("de", [.. "der die das ein eine einen einem und ist sind ich du er sie es wir ihr nicht mit für auf von zu im in den dem des wie was wer wo wann warum guten tag danke bitte ja nein haben sein auch aber oder wenn dass mein dein kein sehr gut heute morgen".Split(' ')], "ßäöü"),
        ("it", [.. "il lo la gli le un uno una di del della dei e è sono sei siamo dov'è c'è cos'è com'è capisco voglio posso può puoi io tu lui lei noi voi loro che chi cosa dove quando come perché per con su non mi ti si ci mio mia tuo tua buongiorno ciao grazie prego sì molto bene questo questa oggi domani ho hai ha abbiamo".Split(' ')], "ìòè"),
        ("pt", [.. "o a os as um uma de do da dos das e é são eu tu você ele ela nós eles que quem onde quando como porque por para com em no na nos nas não meu minha seu sua bom dia obrigado obrigada sim muito bem este esta hoje amanhã está estou tenho tem olá".Split(' ')], "ãõçâ"),
        ("nl", [.. "de het een en is zijn kunt kan kunnen u na uur wil willen ben bent heb heeft gaat gaan begrijp ik jij je hij zij wij jullie niet met voor op van naar in dat dit die wat wie waar wanneer waarom hoe goedemorgen dank bedankt alstublieft ja nee hebben ook maar of als mijn jouw geen heel goed vandaag morgen".Split(' ')], ""),
        ("pl", [.. "i w na z do nie to jest są ja ty on ona my wy oni że co kto gdzie kiedy dlaczego jak dzień dobry dziękuję proszę tak mój moja twój bardzo dobrze dziś jutro się o po za od ale czy mam".Split(' ')], "ąęłśżźćń"),
        ("tr", [.. "ve bir bu şu ben sen o biz siz onlar değil ile için ne kim nerede zaman neden nasıl merhaba teşekkür ederim lütfen evet hayır çok iyi bugün yarın var yok benim senin mi mı da de ama".Split(' ')], "ğışİ"),
        ("sv", [.. "och en ett är jag du han hon vi ni kan de inte med för på av till i att det den som vad vem var när varför hur god morgon tack ja nej har också men eller om min din mycket bra idag imorgon".Split(' ')], "å")
    ];

    /// The language something is in, going by its letters and small words. What's unclear counts as English.
    public static string Detect(string text)
    {
        if (text.Count(c => c is >= '\u0370' and <= '\u03FF') * 2 > text.Count(char.IsLetter)) return "el";
        if (text.Count(c => c is >= '\u0400' and <= '\u04FF') * 2 > text.Count(char.IsLetter)) return text.Any(c => "іїєґІЇЄҐ".Contains(c)) ? "uk" : "ru";
        // Letters that only one language here has, or nearly.
        int written = text.Count(char.IsLetter);
        bool Mostly(char from, char to, double share = 0.5) => written > 0 && text.Count(c => c >= from && c <= to) > written * share;
        if (Mostly('\u3040', '\u30FF', 0.15)) return "ja";
        if (Mostly('\u4E00', '\u9FFF')) return "zh-CN";
        if (Mostly('\uAC00', '\uD7AF')) return "ko";
        if (Mostly('\u0590', '\u05FF')) return "iw";
        if (Mostly('\u0600', '\u06FF')) return text.Any(c => "ٹڈڑےں".Contains(c)) ? "ur" : text.Any(c => "پچژگ".Contains(c)) ? "fa" : "ar";
        if (Mostly('\u0E00', '\u0E7F')) return "th";
        if (Mostly('\u0900', '\u097F', 0.3)) return "hi";
        if (Mostly('\u0980', '\u09FF', 0.3)) return "bn";
        if (Mostly('\u0A00', '\u0A7F', 0.3)) return "pa";
        if (Mostly('\u0B80', '\u0BFF', 0.3)) return "ta";
        var words = Regex.Matches(text.ToLowerInvariant(), @"\p{L}+(?:['’]\p{L}+)?").Select(m => m.Value.Replace('’', '\'')).Distinct().ToList();
        if (words is ["no"]) return "en";
        int english = words.Sum(w => en.Contains(w) || w is "hard" or "land" or "me" || w.EndsWith("'s") || w.EndsWith("n't") ? 2 : 0), best = 0;
        string res = "en";
        void Try(string code, HashSet<string> small, string letters)
        {
            int score = words.Sum(w => small.Contains(w) ? 2 : 0) + Math.Min(6, text.Count(c => letters.Contains(char.ToLowerInvariant(c))) * 3);
            if (score > best) (best, res) = (score, code);
        }
        Try("es", es, "ñ¿¡");
        foreach (var (code, small, letters) in marks) Try(code, small, letters);
        // Accents alone could be a few languages. Of those, Spanish is the one that's asked for most.
        if (best == 0 && text.Any(c => "áéíóúÁÉÍÓÚ".Contains(c))) return "es";
        return best > english ? res : "en";
    }

    // ---------- doing it ----------
    static Translator? loaded;
    static string which = "";
    static readonly object busy = new();

    /// The text in the other language, with its lines and spaces kept.
    public static string Do(string text, string from, string to)
    {
        if (from != "en" && to != "en") return Do(Do(text, from, "en"), "en", to);
        lock (busy)
        {
            if (loaded == null || which != from + to) { loaded = null; var (model, words) = FilesOf(from, to); loaded = new(model, words); which = from + to; }
            var res = new StringBuilder();
            foreach (var (sentence, after) in Sentences(text)) res.Append(sentence == "" ? "" : Whole(loaded.Translate(sentence))).Append(after);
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
    static readonly List<string> waiting = [];
    static Task? fetching;
    public static bool Fetching => fetching is { IsCompleted: false };
    /// The one that's coming in now, and how far it is.
    public static volatile string Now = "";
    public static volatile int Percent;
    public static bool Waits(string code) => waiting.Contains(code);

    /// Downloads these one after another and checks them. Only for the interface's thread. Done: after each, with what went wrong.
    public static void Fetch(IEnumerable<string> codes, Action<string, Exception?> done)
    {
        foreach (var c in codes) if (!Have.Contains(c) && !waiting.Contains(c) && Now != c) waiting.Add(c);
        if (!Fetching) fetching = Go();
        async Task Go()
        {
            while (waiting.Count > 0)
            {
                string code = waiting[0];
                waiting.RemoveAt(0);
                (Now, Percent) = (code, 0);
                Exception? wrong = null;
                try { await Task.Run(() => code == "es" ? FetchSpanish() : Fetch(code)); } catch (Exception ex) { wrong = ex; }
                Now = "";
                have = null;
                done(code, wrong);
            }
        }
    }

    public static void Stop() => waiting.Clear();

    static async Task Save(HttpClient c, string link, string to, long before, long all)
    {
        using var res = await c.GetAsync(link, HttpCompletionOption.ResponseHeadersRead);
        res.EnsureSuccessStatusCode();
        await using var from = await res.Content.ReadAsStreamAsync();
        await using var file = File.Create(to);
        var buf = new byte[1 << 16];
        for (int n; (n = await from.ReadAsync(buf)) > 0;)
        {
            await file.WriteAsync(buf.AsMemory(0, n));
            Percent = (int)Math.Min(100, (before += n) * 100 / Math.Max(1, all));
        }
    }

    static HttpClient Client()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Winnow/" + Updates.Current);
        return c;
    }

    static string Fresh(string dir)
    {
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        Directory.CreateDirectory(dir);
        return dir;
    }

    // Where Firefox gets them too.
    const string Shelf = "https://firefox.settings.services.mozilla.com/v1/buckets/main/collections/translations-models/records", Store = "https://firefox-settings-attachments.cdn.mozilla.net/";

    /// A language from Mozilla, both ways: for each, the newest model and the list of words that belongs to it.
    static async Task Fetch(string code)
    {
        string dir = Fresh(Path.Combine(Folder, code + ".new"));
        try
        {
            using var c = Client();
            var want = new List<(string link, string file, string hash, long size)>();
            foreach (var (from, to) in new[] { ("en", code), (code, "en") })
            {
                using var doc = System.Text.Json.JsonDocument.Parse(await c.GetStringAsync($"{Shelf}?fromLang={from}&toLang={to}"));
                var best = doc.RootElement.GetProperty("data").EnumerateArray().Where(r => Version.TryParse(r.GetProperty("version").GetString(), out _)).GroupBy(r => Version.Parse(r.GetProperty("version").GetString()!)).OrderByDescending(g => g.Key)
                    .Select(g => (model: g.FirstOrDefault(r => r.GetProperty("fileType").GetString() == "model"), words: g.FirstOrDefault(r => r.GetProperty("fileType").GetString() == "vocab"))).FirstOrDefault(g => g.model.ValueKind != 0 && g.words.ValueKind != 0);
                if (best.model.ValueKind == 0) throw new IOException($"No model for {from} to {to}.");
                foreach (var (r, end) in new[] { (best.model, ".bin"), (best.words, ".spm") })
                {
                    var a = r.GetProperty("attachment");
                    string at = a.GetProperty("location").GetString() ?? "";
                    if (!at.StartsWith("main-workspace/translations-models/") || at.Contains("..")) throw new IOException("An address that doesn't look right.");
                    want.Add((Store + at, $"{from}-{to}{end}", a.GetProperty("hash").GetString() ?? "", a.GetProperty("size").GetInt64()));
                }
            }
            long all = want.Sum(w => w.size), done = 0;
            if (all > 400_000_000) throw new IOException("Larger than expected.");
            foreach (var w in want)
            {
                string file = Path.Combine(dir, w.file);
                await Save(c, w.link, file, done, all);
                using (var s = File.OpenRead(file)) if (s.Length != w.size || !Convert.ToHexString(SHA256.HashData(s)).Equals(w.hash, StringComparison.OrdinalIgnoreCase)) throw new IOException("The download didn't match.");
                done += w.size;
            }
            File.WriteAllText(Path.Combine(dir, "done"), "Made by Mozilla for Firefox. Mozilla Public License 2.0, https://mozilla.org/MPL/2.0/");
            LetGo();
            if (Directory.Exists(FolderOf(code))) Directory.Delete(FolderOf(code), true);
            Directory.Move(dir, FolderOf(code));
        }
        catch { try { Directory.Delete(dir, true); } catch (IOException) { } throw; }
    }

    static async Task FetchSpanish()
    {
        string dir = Fresh(Folder + ".new"), zip = Path.Combine(dir, "all.zip");
        try
        {
            using (var c = Client()) await Save(c, Link, zip, 0, Size);
            using (var s = File.OpenRead(zip)) if (!Convert.ToHexString(SHA256.HashData(s)).Equals(Sha256, StringComparison.OrdinalIgnoreCase)) throw new IOException("The download didn't match.");
            LetGo();
            Directory.CreateDirectory(Folder);
            using (var z = ZipFile.OpenRead(zip)) foreach (var e in z.Entries.Where(e => files.Contains(e.FullName) || e.FullName == "LICENSE.txt")) e.ExtractToFile(Path.Combine(Folder, e.Name), true);
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }

    public static void Remove(string code)
    {
        LetGo();
        if (code == "es") foreach (var f in files) File.Delete(Path.Combine(Folder, f)); else if (Directory.Exists(FolderOf(code))) Directory.Delete(FolderOf(code), true);
        have = null;
    }
}
