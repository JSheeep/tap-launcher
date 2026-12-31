using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Winnow;

/// "150 yuan to usd", "€40". The whole list of rates is fetched at most once a day, and only once you type a currency. What you type stays here.
static class Money
{
    // code, and ways to say it. The first ones are also understood without saying what to turn them into.
    static readonly (string code, string words)[] known =
    [
        ("USD", "usd us$ dollar dollars buck bucks"), ("EUR", "eur € euro euros"), ("GBP", "gbp £ quid sterling"), ("JPY", "jpy ¥ yen"), ("CNY", "cny rmb yuan renminbi"), ("CAD", "cad c$ ca$"),
        ("AUD", "aud a$ au$"), ("MXN", "mxn mx$"), ("INR", "inr ₹ rupee rupees"), ("KRW", "krw ₩ won"), ("CHF", "chf franc francs"), ("BRL", "brl r$ reais"), ("SEK", "sek"), ("NOK", "nok"), ("DKK", "dkk"),
        ("PLN", "pln zloty zł"), ("TRY", "₺ lira"), ("THB", "thb baht ฿"), ("VND", "vnd dong ₫"), ("PHP", "php ₱"), ("HKD", "hkd hk$"), ("SGD", "sgd s$"), ("TWD", "twd nt$"), ("NZD", "nzd nz$"), ("ILS", "ils shekel shekels ₪"),
        ("CZK", "czk koruna"), ("HUF", "huf forint"), ("ZAR", "zar"), ("AED", "aed dirham dirhams"), ("SAR", "sar riyal"), ("DOP", "dop"), ("COP", "cop"), ("ARS", "ars"), ("CLP", "clp"), ("PEN", "pen"), ("UAH", "uah hryvnia ₴"), ("IDR", "idr rupiah"), ("MYR", "myr ringgit")
    ];
    // Also everyday words or other units, so these only count when both sides are money.
    static readonly Dictionary<string, string> unsure = new() { ["pound"] = "GBP", ["pounds"] = "GBP", ["peso"] = "MXN", ["pesos"] = "MXN", ["real"] = "BRL", ["rand"] = "ZAR", ["mexican pesos"] = "MXN", ["dominican pesos"] = "DOP", ["colombian pesos"] = "COP", ["cuban pesos"] = "CUP", ["canadian dollars"] = "CAD", ["australian dollars"] = "AUD", ["us dollars"] = "USD", ["$"] = "USD" };
    public static IEnumerable<string> Codes => known.Select(k => k.code);
    static readonly HashSet<string> notAlone = ["COP", "PEN", "SAR", "won"];
    static readonly Dictionary<string, string> byWord = known.SelectMany(k => k.words.Split(' ').Select(w => (w, k.code))).ToDictionary(x => x.w, x => x.code);

    static string? Code(string w, bool both, Func<string, bool>? listed)
    {
        w = w.Trim();
        if (byWord.TryGetValue(w, out var c)) return both || !notAlone.Contains(c) && !notAlone.Contains(w) ? c : null;
        if (!both) return null;
        if (unsure.TryGetValue(w, out c)) return c;
        return w.Length == 3 && listed?.Invoke(w.ToUpperInvariant()) == true ? w.ToUpperInvariant() : null;
    }

    /// Only what it says, without the rate. Home is what it's turned into when that's left out.
    public static (double n, string from, string to)? Read(string text, string home, Func<string, bool>? listed = null)
    {
        string q = Regex.Replace(text.Trim().ToLowerInvariant(), @"(?<=\d),(?=\d{3}\b)", "");
        const string num = @"(?<n>\d+(?:\.\d+)?|\.\d+)(?<k>k|m)?", word = @"[a-z$€£¥₹₩₺₱₪₴₫฿ł]+(?: (?:pesos|dollars))?";
        var m = Regex.Match(q, $@"^(?:{num}\s*(?<a>{word})|(?<a>(?:[a-z]{{1,2}})?[$€£¥₹₩₺₱₪₴₫฿])\s*{num}|(?<a>{word}))(?:\s+(?:in|to|as|into)\s+(?<b>{word}))?$");
        if (!m.Success) return null;
        bool number = m.Groups["n"].Success, both = m.Groups["b"].Success;
        if (!number && !both) return null;
        double n = number ? double.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture) : 1;
        if (m.Groups["k"].Success) n *= m.Groups["k"].Value == "k" ? 1e3 : 1e6;
        string? to = both ? Code(m.Groups["b"].Value, true, listed) : home;
        if (to == null) return null;
        string? from = Code(m.Groups["a"].Value, both, listed);
        if (from == null && m.Groups["k"].Success && Code(m.Groups["k"].Value + m.Groups["a"].Value, both, listed) is { } glued) // "5krw"
            (from, n) = (glued, double.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture));
        if (from == null && !both && m.Groups["a"].Value == "$") from = "USD";
        if (from != null && from == to && !both) to = to == "EUR" ? "USD" : "EUR"; // your own money, so into the one it's mostly compared with
        if (from == null || from == to) return null;
        return (n, from, to);
    }

    public static string Home { get { try { return RegionInfo.CurrentRegion.ISOCurrencySymbol is { Length: 3 } s && s != "XXX" ? s : "USD"; } catch { return "USD"; } } }

    static readonly HashSet<string> whole = ["JPY", "KRW", "VND", "CLP", "IDR", "HUF", "ISK", "PYG", "COP"];
    public static string Show(double v, string code) =>
        (v != 0 && Math.Abs(v) < 0.1 ? v.ToString("0.####", CultureInfo.InvariantCulture) : v.ToString(whole.Contains(code) && Math.Abs(v) >= 10 ? "#,0" : "#,0.00", CultureInfo.InvariantCulture)) + " " + code;

    // ---------- the rates ----------
    public sealed class Rates { public DateTime Fetched { get; set; } public string Date { get; set; } = ""; public Dictionary<string, double> PerDollar { get; set; } = new(); }
    static Rates? rates;
    static bool read, busy;
    static DateTime tried;
    static string FilePath => Path.Combine(Config.Folder, "rates.json");
    public static bool Failed { get; private set; }
    public static Rates? Known => rates;

    /// What's known, or null. Gets a newer list when this one is over a day old, and then calls back on the thread this was asked from.
    public static Rates? Get(Action changed)
    {
        if (!read)
        {
            read = true;
            try { if (File.Exists(FilePath)) rates = JsonSerializer.Deserialize<Rates>(File.ReadAllText(FilePath)); } catch (Exception ex) { Log.Write("rates", ex); }
            if (rates is { PerDollar.Count: < 5 }) rates = null;
        }
        if (!busy && (rates == null || DateTime.Now - rates.Fetched > TimeSpan.FromDays(1) || rates.Fetched > DateTime.Now) && DateTime.Now - tried > TimeSpan.FromMinutes(rates == null ? 0.5 : 10))
        {
            (busy, tried) = (true, DateTime.Now);
            var back = TaskScheduler.FromCurrentSynchronizationContext();
            Fetch().ContinueWith(t =>
            {
                busy = false;
                Failed = !t.IsCompletedSuccessfully;
                if (t.IsCompletedSuccessfully) rates = t.Result; else Log.Write("rates", t.Exception?.GetBaseException());
                changed();
            }, back);
        }
        return rates;
    }

    public static async Task<Rates> Fetch()
    {
        using var c = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Winnow");
        var r = Parse(await c.GetStringAsync("https://api.frankfurter.dev/v2/rates?base=usd"));
        r.Fetched = DateTime.Now;
        try { Directory.CreateDirectory(Config.Folder); File.WriteAllText(FilePath, JsonSerializer.Serialize(r)); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        return r;
    }

    /// A row per currency: [{ date, base, quote, rate }], or all in one: { date, rates: { EUR: 0.9 } }.
    internal static Rates Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var r = new Rates();
        r.PerDollar["USD"] = 1;
        var e = doc.RootElement;
        if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty("rates", out var inside))
        {
            if (e.TryGetProperty("date", out var d)) r.Date = d.GetString() ?? "";
            if (inside.ValueKind == JsonValueKind.Object) foreach (var p in inside.EnumerateObject()) if (p.Value.TryGetDouble(out double v) && v > 0) r.PerDollar[p.Name.ToUpperInvariant()] = v;
            e = inside;
        }
        if (e.ValueKind == JsonValueKind.Array)
            foreach (var row in e.EnumerateArray())
                if (row.TryGetProperty("quote", out var code) && row.TryGetProperty("rate", out var rate) && rate.TryGetDouble(out double v) && v > 0)
                {
                    r.PerDollar[code.GetString()!.ToUpperInvariant()] = v;
                    if (row.TryGetProperty("date", out var d) && string.CompareOrdinal(d.GetString(), r.Date) > 0) r.Date = d.GetString()!;
                }
        if (r.PerDollar.Count < 5) throw new InvalidDataException("No rates in the answer: " + json[..Math.Min(200, json.Length)]);
        return r;
    }
}
