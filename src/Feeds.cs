using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;

namespace Winnow;

/// A site you want headlines from.
sealed class Feed { public string Name { get; set; } = ""; public string Link { get; set; } = ""; }

sealed record Story(string Title, string Link, string From, DateTime At);

/// Headlines, from the feeds that sites offer for this. Each site only sees that its feed was asked for, by nobody in particular.
static class Feeds
{
    public static readonly (string group, string name, string link)[] Known =
    [
        ("World", "BBC News", "https://feeds.bbci.co.uk/news/rss.xml"), ("World", "NPR", "https://feeds.npr.org/1001/rss.xml"),
        ("World", "New York Times", "https://rss.nytimes.com/services/xml/rss/nyt/HomePage.xml"), ("World", "Wall Street Journal", "https://feeds.content.dowjones.io/public/rss/RSSWorldNews"), ("World", "Fox News", "https://moxie.foxnews.com/google-publisher/latest.xml"),
        ("World", "CBS News", "https://www.cbsnews.com/latest/rss/main"), ("World", "Al Jazeera", "https://www.aljazeera.com/xml/rss/all.xml"), ("World", "BBC Mundo", "https://feeds.bbci.co.uk/mundo/rss.xml"),
        ("Tech", "Hacker News", "https://news.ycombinator.com/rss"), ("Tech", "The Verge", "https://www.theverge.com/rss/index.xml"), ("Tech", "Ars Technica", "https://feeds.arstechnica.com/arstechnica/index"), ("Tech", "TechCrunch", "https://techcrunch.com/feed/"), ("Tech", "Wired", "https://www.wired.com/feed/rss"),
        ("Games", "PC Gamer", "https://www.pcgamer.com/rss/"), ("Games", "Eurogamer", "https://www.eurogamer.net/feed"), ("Games", "Polygon", "https://www.polygon.com/rss/index.xml"), ("Games", "Rock Paper Shotgun", "https://www.rockpapershotgun.com/feed"),
        ("Sports", "CBS Sports", "https://www.cbssports.com/rss/headlines/"), ("Sports", "Yahoo Sports", "https://sports.yahoo.com/rss/"), ("Sports", "BBC Sport", "https://feeds.bbci.co.uk/sport/rss.xml"), ("Sports", "MMA Fighting", "https://www.mmafighting.com/rss/index.xml"),
        ("Money and science", "CNBC", "https://www.cnbc.com/id/100003114/device/rss/rss.html"), ("Money and science", "NASA", "https://www.nasa.gov/feed/"), ("Money and science", "ScienceDaily", "https://www.sciencedaily.com/rss/all.xml")
    ];

    public static bool Fine(string link) => Uri.TryCreate(link, UriKind.Absolute, out var u) && u.Scheme is "http" or "https";

    /// "news" is all of it, and "news about nvidia" only what has those words. "tech news" goes by the kind of site.
    public static string? Read(string text)
    {
        string q = Regex.Replace(text.Trim().ToLowerInvariant().TrimEnd('?', '.'), @"\s+", " ");
        if (!q.Contains("news") && !q.Contains("headlines")) return null;
        if (Regex.IsMatch(q, "^(?:show (?:me )?|read (?:me )?|get |open )?(?:the |my )?(?:latest |today'?s |world )?(?:news|headlines)(?: today| headlines)?$|^what(?:'s|s| is)(?: new)? in the news(?: today)?$|^any news(?: today)?$")) return "all";
        if (Regex.Match(q, "^(?:show (?:me )?|get )?(?:the |my )?(?:latest )?(?<g>tech|technology|games?|gaming|sports?|money|business|science|world) (?:news|headlines)$") is { Success: true } g)
            return "kind " + g.Groups["g"].Value switch { "tech" or "technology" => "Tech", "game" or "games" or "gaming" => "Games", "sport" or "sports" => "Sports", "world" => "World", _ => "Money and science" };
        return Regex.Match(q, "^(?:show (?:me )?|get |any )?(?:the )?(?:latest )?(?:news|headlines) (?:about|on) (?:the )?(?<w>.{2,40})$") is { Success: true } w ? w.Groups["w"].Value : null;
    }

    static readonly HttpClient web = Client();
    static HttpClient Client()
    {
        var c = new HttpClient(new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All, MaxAutomaticRedirections = 5, UseCookies = false }) { Timeout = TimeSpan.FromSeconds(10) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; Winnow/" + Updates.Current + "; +https://github.com/JSheeep/winnow)");
        c.DefaultRequestHeaders.Accept.ParseAdd("application/rss+xml, application/atom+xml, application/xml;q=0.9, text/xml;q=0.9, text/html;q=0.5, */*;q=0.1");
        return c;
    }

    /// A small file, or nothing when it isn't there or isn't small.
    public static async Task<byte[]?> Small(string link)
    {
        using var res = await web.GetAsync(link, HttpCompletionOption.ResponseHeadersRead);
        if (!res.IsSuccessStatusCode) return null;
        using var from = await res.Content.ReadAsStreamAsync();
        var all = new MemoryStream();
        var part = new byte[16_384];
        for (int n; (n = await from.ReadAsync(part)) > 0;) { all.Write(part, 0, n); if (all.Length > 300_000) return null; }
        return all.ToArray();
    }

    static async Task<(string text, Uri at)> Load(string link)
    {
        using var res = await web.GetAsync(link, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
        res.EnsureSuccessStatusCode();
        await using var s = await res.Content.ReadAsStreamAsync().ConfigureAwait(false);
        using var all = new MemoryStream();
        using var late = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var buf = new byte[1 << 15];
        for (int n; (n = await s.ReadAsync(buf, late.Token).ConfigureAwait(false)) > 0;)
        {
            all.Write(buf, 0, n);
            if (all.Length > 6_000_000) throw new IOException("Too large for a list of headlines.");
        }
        all.Position = 0;
        string? said = res.Content.Headers.ContentType?.CharSet?.Trim('"');
        var enc = System.Text.Encoding.UTF8;
        // What the file says about itself goes first.
        var head = System.Text.Encoding.ASCII.GetString(all.GetBuffer(), 0, (int)Math.Min(200, all.Length));
        try { if ((Regex.Match(head, "encoding=[\"']([\\w-]+)").Groups[1].Value is { Length: > 0 } own ? own : said) is { } name) enc = System.Text.Encoding.GetEncoding(name); } catch (ArgumentException) { }
        using var r = new StreamReader(all, enc, true);
        return (r.ReadToEnd(), res.RequestMessage?.RequestUri ?? new Uri(link));
    }

    /// One line of plain text, without tags or anything that isn't seen.
    static string Plain(string s)
    {
        s = WebUtility.HtmlDecode(Regex.Replace(WebUtility.HtmlDecode(s), "<[^>]{0,2000}>", " "));
        s = new string([.. s.Select(c => char.IsControl(c) || char.IsWhiteSpace(c) ? ' ' : c).Where(c => char.GetUnicodeCategory(c) != UnicodeCategory.Format)]);
        return Regex.Replace(s, " +", " ").Trim();
    }

    /// What's in a feed, in either of the two ways these are written. And what the site calls itself.
    public static (string name, List<Story> stories) Parse(string xml, string from)
    {
        var res = new List<Story>();
        using var r = XmlReader.Create(new StringReader(xml.TrimStart('\uFEFF', ' ', '\r', '\n', '\t')), new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null, CheckCharacters = false });
        var root = XDocument.Load(r).Root ?? throw new XmlException("Empty.");
        if (root.Name.LocalName is not ("rss" or "feed" or "RDF")) throw new XmlException("Not a feed.");
        static string? In(XElement e, params string[] names) => names.Select(n => e.Elements().FirstOrDefault(x => x.Name.LocalName == n && !x.Name.NamespaceName.Contains("mrss") && !x.Name.NamespaceName.Contains("itunes"))?.Value).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
        string name = Plain(In(root.Name.LocalName == "feed" ? root : root.Elements().FirstOrDefault(e => e.Name.LocalName == "channel") ?? root, "title") ?? "");
        foreach (var e in root.Descendants().Where(e => e.Name.LocalName is "item" or "entry").Take(80))
        {
            string title = Plain(In(e, "title") ?? "");
            string link = (root.Name.LocalName == "feed" ? e.Elements().Where(x => x.Name.LocalName == "link").OrderBy(x => (string?)x.Attribute("rel") is null or "alternate" ? 0 : 1).Select(x => (string?)x.Attribute("href")).FirstOrDefault() : In(e, "link") ?? In(e, "guid"))?.Trim() ?? "";
            if (title == "" || !Fine(link)) continue;
            res.Add(new(title, link, from, When(In(e, "pubDate", "published", "date", "updated"))));
        }
        return (name, res);
    }

    static DateTime When(string? s)
    {
        if (s == null) return DateTime.MinValue;
        s = Regex.Replace(s.Trim(), @"\b(?:UT|UTC|Z)$", "GMT").Replace("EDT", "-0400").Replace("EST", "-0500").Replace("CDT", "-0500").Replace("CST", "-0600").Replace("MDT", "-0600").Replace("MST", "-0700").Replace("PDT", "-0700").Replace("PST", "-0800");
        if (Regex.IsMatch(s, @"^\d{4}-.*GMT$")) s = s[..^3] + "Z";
        return DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d) && d.UtcDateTime < DateTime.UtcNow.AddHours(1) ? d.UtcDateTime : DateTime.MinValue;
    }

    /// The newest from all of them, and which ones didn't answer. No site gets more than its share, or the busiest would be all you see.
    public static async Task<(List<Story> stories, List<string> silent)> All(List<Feed> from, int most = 60)
    {
        var got = await Task.WhenAll(from.Select(async f =>
        {
            try { return (f.Name, all: (List<Story>?)Parse((await Load(f.Link).ConfigureAwait(false)).text, f.Name).stories); }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException or XmlException or InvalidOperationException) { Log.Write($"news from {f.Name}: {ex.Message}"); return (f.Name, all: null); }
        })).ConfigureAwait(false);
        int each = Math.Max(10, most * 2 / Math.Max(1, from.Count));
        var stories = got.SelectMany(g => (g.all ?? []).Take(each)).GroupBy(s => s.Link).Select(g => g.First()).GroupBy(s => s.Title.ToLowerInvariant()).Select(g => g.First());
        return ([.. stories.OrderByDescending(s => s.At).Take(most)], [.. got.Where(g => g.all is not { Count: > 0 }).Select(g => g.Name)]);
    }

    /// The feed of a site: the address itself, or the one its page points to.
    public static async Task<Feed?> Find(string address)
    {
        if (!address.Contains("://")) address = "https://" + address;
        if (!Fine(address)) return null;
        var tries = new List<string> { address };
        for (int i = 0; i < tries.Count && i < 6; i++)
        {
            try
            {
                var (text, at) = await Load(tries[i]).ConfigureAwait(false);
                try { if (Parse(text, "") is { stories.Count: > 0 } p) return new() { Name = Short(p.name != "" ? p.name : at.Host), Link = tries[i] }; } catch (XmlException) { }
                if (i > 0) continue;
                foreach (Match m in Regex.Matches(text, "<link\\b[^>]{0,600}>", RegexOptions.IgnoreCase))
                    if (Regex.IsMatch(m.Value, @"application/(?:rss|atom)\+xml", RegexOptions.IgnoreCase) && Regex.Match(m.Value, "href=[\"']?([^\"' >]+)", RegexOptions.IgnoreCase) is { Success: true } h && Uri.TryCreate(at, WebUtility.HtmlDecode(h.Groups[1].Value), out var u) && Fine(u.ToString()) && tries.Count < 4) tries.Add(u.ToString());
                foreach (var guess in new[] { "/feed", "/rss" }) tries.Add(new Uri(at, guess).ToString());
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException or InvalidOperationException) { if (i == 0) throw; }
        }
        return null;
    }

    static string Short(string s) => (Regex.Split(s, @" [-|–—:»] ")[0] is { Length: > 2 } a ? a : s) is var n && n.Length > 30 ? n[..29].TrimEnd() + "…" : n;

    public static string Ago(DateTime at, DateTime now)
    {
        if (at == DateTime.MinValue) return "";
        var t = now - at;
        return t.TotalMinutes < 2 ? "now" : t.TotalMinutes < 60 ? $"{(int)t.TotalMinutes} min" : t.TotalHours < 24 ? $"{(int)t.TotalHours} h" : t.TotalDays < 7 ? $"{(int)t.TotalDays} d" : at.ToLocalTime().ToString("MMM d", CultureInfo.InvariantCulture);
    }
}
