using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Winnow;

/// Everyday money, hours and fractions: "mortgage 400k at 6.5% for 30 years", "15% raise on 82k", "8:30am to 5:15pm".
static class Sums
{
    const RegexOptions Any = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    static readonly CultureInfo en = CultureInfo.InvariantCulture;
    const string N = @"\$?(?:\d+(?:\.\d+)?|\.\d+) ?(?:k|m|mil|million|thousand|grand)?(?![a-z])";

    static double Num(string s)
    {
        var m = Regex.Match(s.Trim().ToLowerInvariant(), @"^\$?(\d*\.?\d+) ?([a-z]*)$");
        return double.Parse(m.Groups[1].Value, en) * (m.Groups[2].Value switch { "" => 1, "k" or "thousand" or "grand" => 1e3, _ => 1e6 });
    }

    static string Money(double v) => "$" + v.ToString(Math.Abs(v % 1) < 0.005 ? "#,0" : "#,0.00", en);
    static string Round(double v) => "$" + Math.Round(v).ToString("#,0", en);

    public static (string answer, string by)? Read(string text, DateTime now)
    {
        if (!text.Any(char.IsDigit) || text.Length < 5) return null;
        string q = Regex.Replace(Sayings.Digits(text).ToLowerInvariant().Trim().TrimEnd('?'), @"(?<=\d),(?=\d{3}\b)", "");
        q = Regex.Replace(q, @"\s+", " ");
        q = Regex.Replace(q, @"^(?:what(?:'s|s| is| would)(?: the| a| my)? |how much is(?: a)? |calculate(?: a)? |a |the )+", "");
        Match M(string p) => Regex.Match(q, "^(?:" + p + ")$", Any);

        // A loan
        var loan = Regex.Match(q, $@"^(?<w>mortgage|(?:car |auto |student |home |personal )?loan|monthly payment|payment|payments|borrow)(?: payments?)?(?: (?:of|for|on))?(?: an?)? (?<a>{N})(?<rest>.*)$", Any);
        if (!loan.Success && Regex.Match(q, $@"^(?<a>{N}) (?<w>mortgage|(?:car |auto |student |home |personal )?loan)(?<rest>.*)$", Any) is { Success: true } turned) loan = turned;
        if (loan.Success)
        {
            string rest = loan.Groups["rest"].Value;
            double sum = Num(loan.Groups["a"].Value), down = 0;
            if (Regex.Match(rest, $@"(?:,? ?(?:with|and|minus|less))? (?<d>{N}|\d+(?:\.\d+)?%) down(?: payment)?", Any) is { Success: true } d)
            {
                down = d.Groups["d"].Value.EndsWith('%') ? sum * double.Parse(d.Groups["d"].Value.TrimEnd('%'), en) / 100 : Num(d.Groups["d"].Value);
                rest = rest.Remove(d.Index, d.Length);
            }
            var rate = Regex.Match(rest, @"(?:at |@ ?|with )?(?<r>\d+(?:\.\d+)?) ?%(?: (?:interest|apr|rate))?", Any);
            if (!rate.Success) return down == 0 && rest.Trim() == "" ? ("Add the rate", "Like at 6.5% for 30 years") : null;
            rest = rest.Remove(rate.Index, rate.Length);
            var time = Regex.Match(rest, @"(?:for|over|in)? ?(?<n>\d+)[ -]?(?<u>years?|yrs?|y|months?|mo)\b", Any);
            if (time.Success) rest = rest.Remove(time.Index, time.Length);
            if (rest.Trim(' ', ',') != "") return null;
            bool home = loan.Groups["w"].Value.Contains("mortgage");
            int months = time.Success ? int.Parse(time.Groups["n"].Value) * (time.Groups["u"].Value[0] == 'y' ? 12 : 1) : home ? 360 : 60;
            double r = double.Parse(rate.Groups["r"].Value, en) / 1200, left = sum - down;
            if (months is < 1 or > 1200 || left <= 0) return null;
            double each = r == 0 ? left / months : left * r / (1 - Math.Pow(1 + r, -months));
            return (Money(Math.Round(each, 2)) + " a month", $"{(down > 0 ? $"{Round(left)} borrowed, " : "")}{Round(each * months - left)} interest{(time.Success ? "" : months == 360 ? " over 30 years" : " over 5 years")}{(home ? ", without taxes or insurance" : "")}");
        }
        // A raise
        if (M($@"(?<p>\d+(?:\.\d+)?)% (?:raise|increase|bump|hike)(?: (?:on|of|to|from|for))? (?<a>{N})(?<y> (?:a year|yearly|per year|salary))?|(?<a>{N}) with an? (?<p>\d+(?:\.\d+)?)% (?:raise|increase|bump|hike)") is { Success: true } raise)
        {
            double was = Num(raise.Groups["a"].Value), more = was * double.Parse(raise.Groups["p"].Value, en) / 100;
            return (Money(Math.Round(was + more, 2)), $"{Money(Math.Round(more, 2))} more{(was >= 10_000 ? $", {Round(more / 12)} a month before tax" : "")}");
        }
        // What that is an hour, a month or a year
        const string each1 = "an hour|per hour|hourly|/ ?h(?:ou)?r?|a week|per week|weekly|a month|per month|monthly|a year|per year|yearly|annually|/ ?y(?:ea)?r?|salary";
        if (M($@"(?<a>{N}) ?(?<f>{each1}) (?:(?:in|to|as|is|per|a|an) )*(?<t>hour|hourly|week|weekly|month|monthly|year|yearly|annually|annual)(?: (?:at|with) (?<h>\d+) hours(?: a week)?)?") is { Success: true } pay)
        {
            double week = pay.Groups["h"].Success ? Math.Clamp(double.Parse(pay.Groups["h"].Value, en), 1, 168) : 40;
            double Year(string u) => u.Contains('h') && (u.Contains("hour") || u.Contains("hr") || u.EndsWith("/h") || u.EndsWith("/ h")) && !u.Contains("month") ? week * 52 : u.Contains("week") ? 52 : u.Contains("month") ? 12 : 1;
            string t = pay.Groups["t"].Value;
            double yearly = Num(pay.Groups["a"].Value) * Year(pay.Groups["f"].Value), v = yearly / Year(t);
            return (Money(Math.Round(v, 2)) + (t.Contains("hour") ? " an hour" : t.Contains("week") ? " a week" : t.Contains("month") ? " a month" : " a year"), $"Before tax, at {week.ToString(en)} hours a week");
        }
        // Money that grows
        if (M($@"(?:(?:invest|investing|save|saving|put away) )?(?<a>{N})(?<m> (?:a|per|every|each) month| monthly)?(?: (?:invested|saved))? at (?<r>\d+(?:\.\d+)?)%(?: (?:interest|return|a year))? (?:for|over|after|in) (?<n>\d+) ?(?:years?|yrs?)|(?:compound )?interest on (?<a>{N}) at (?<r>\d+(?:\.\d+)?)% (?:for|over|after) (?<n>\d+) ?(?:years?|yrs?)") is { Success: true } grow && int.Parse(grow.Groups["n"].Value) is >= 1 and <= 100 and var years)
        {
            double a = Num(grow.Groups["a"].Value), r = double.Parse(grow.Groups["r"].Value, en) / 1200;
            bool monthly = grow.Groups["m"].Success;
            double end = monthly ? r == 0 ? a * 12 * years : a * (Math.Pow(1 + r, 12 * years) - 1) / r : a * Math.Pow(1 + r, 12 * years), put = monthly ? a * 12 * years : a;
            return (Round(end), $"{Round(end - put)} earned on {Round(put)}, compounded monthly");
        }
        // Hours worked
        const string clock = @"\d{1,2}(?::\d\d)? ?(?:am|pm|a|p)?|noon|midnight";
        if (M($@"(?:(?:hours|time) (?:from|between) |from )?(?<a>{clock}) ?(?:to|until|till|-|–|and) ?(?<b>{clock})(?:,? (?:minus|less|with|without)(?: an?)? (?:(?<h>half) (?:an )?hour|(?<n>\d+) ?(?<u>min(?:ute)?s?|hours?|h|m)|(?<one>hour))(?: (?:for )?(?:lunch|break))?)?") is { Success: true } work
            && (Regex.IsMatch(q, @"\d ?[ap]m?\b|noon|midnight") || Regex.IsMatch(q, @"\d:\d\d.*\d:\d\d")) && At(work.Groups["a"].Value) is { } start && At(work.Groups["b"].Value) is { } stop)
        {
            // "8:30 to 5:15" without am or pm is a day's work
            var span = stop.t - start.t;
            if (!stop.sure && span <= TimeSpan.Zero) span += TimeSpan.FromHours(12);
            if (span <= TimeSpan.Zero) span += TimeSpan.FromHours(24);
            var off = work.Groups["h"].Success ? TimeSpan.FromMinutes(30) : work.Groups["one"].Success ? TimeSpan.FromHours(1) : work.Groups["n"].Success ? TimeSpan.FromMinutes(int.Parse(work.Groups["n"].Value) * (work.Groups["u"].Value[0] == 'h' ? 60 : 1)) : TimeSpan.Zero;
            span -= off;
            if (span <= TimeSpan.Zero) return null;
            int h = (int)span.TotalHours;
            return (string.Join(" ", new[] { h > 0 ? h + (h == 1 ? " hour" : " hours") : "", span.Minutes > 0 ? span.Minutes + " min" : "" }.Where(x => x != "")), $"{span.TotalHours.ToString("0.##", en)} hours{(off > TimeSpan.Zero ? $", without {off.TotalMinutes} min" : "")}");
        }
        // Fractions
        if (M(@"(?<a>\d+) ?/ ?(?<b>\d+) (?:as|in|to) (?:an? )?(?:%|percent(?:age)?)") is { Success: true } part && double.Parse(part.Groups["b"].Value, en) is > 0 and var under) return ((double.Parse(part.Groups["a"].Value, en) / under * 100).ToString("0.##", en) + "%", q.Split(' ')[0]);
        if (M(@"(?<a>\d*\.\d+) (?:as|in|to) (?:an? )?fraction") is { Success: true } dec)
        {
            double v = double.Parse(dec.Groups["a"].Value, en);
            for (int b = 1; b <= 1000; b++) if (Math.Abs(v * b - Math.Round(v * b)) < 1e-6 * b) return ($"{Math.Round(v * b)}/{b}", dec.Groups["a"].Value);
        }
        return null;

        static (TimeSpan t, bool sure)? At(string s)
        {
            if (s == "noon") return (TimeSpan.FromHours(12), true);
            if (s == "midnight") return (TimeSpan.Zero, true);
            var m = Regex.Match(s, @"^(\d{1,2})(?::(\d\d))? ?([ap])?m?$");
            int h = int.Parse(m.Groups[1].Value), min = m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : 0;
            if (h > 23 || min > 59 || m.Groups[3].Success && h is 0 or > 12 && m.Groups[3].Success) return null;
            return (new(m.Groups[3].Success ? h % 12 + (m.Groups[3].Value == "p" ? 12 : 0) : h, min, 0), m.Groups[3].Success || h > 12);
        }
    }

    /// "how many ounces in a pound" as "1 pound in ounces", which Units reads.
    public static string? HowMany(string s) => !s.Contains("how many", StringComparison.OrdinalIgnoreCase) ? null :
        Regex.Match(s.Trim().TrimEnd('?'), @"^how many (?<a>[a-z .]+?)(?: are)?(?: there)? in (?:(?<n>\d+(?:\.\d+)?)|an?|one) (?<b>[a-z .]+)$", Any) is { Success: true } m ? $"{(m.Groups["n"].Success ? m.Groups["n"].Value : "1")} {m.Groups["b"].Value} in {m.Groups["a"].Value}" : null;

    /// What goes on from dollars is dollars.
    public static string Dollars(string answer) => double.TryParse(answer, NumberStyles.Number, en, out double v) ? (v < 0 ? "-$" : "$") + Math.Abs(v).ToString("#,0.00", en).Replace(".00", "") : answer;

    /// "* 2", "+ 20", "half of that", "20% of that": with the last answer in it. Null when it isn't about that.
    public static string? Onward(string s, double last, bool money = false)
    {
        string n = last.ToString("0.##########", en), q = s.Trim();
        if (last < 0) n = $"({n})"; else if (money) n = "$" + n;
        if (Regex.IsMatch(q, @"^(?:[*/×÷^] ?[\d(.]|\+ ?[\d(.]+%?$|x ?\d+(?:\.\d+)?$|- [\d(.]|(?:times|plus|minus|divided by|multiplied by) \$?\d)", Any)) return n + " " + q;
        return Regex.IsMatch(q, @"\b(?:that|ans|the (?:last )?answer|last answer)\b", Any) && Regex.IsMatch(q, @"\d|\b(?:half|third|quarter|squared|cubed|root)\b", Any) && !Regex.IsMatch(q, @"\b(?:that|ans|answer) \d", Any) && Regex.IsMatch(q, @"^(?:what(?:'s|s| is) )?(?:\$?[\d.]+%? ?(?:of|[*/+x-]|times|plus|minus|divided by)|half of|an? (?:third|quarter|half) of|(?:the )?square root of|that|ans|(?:the )?(?:last )?answer|split)\b", Any)
            ? Regex.Replace(q, @"\b(?:that|ans|the (?:last )?answer|last answer)\b", n, Any) : null;
    }
}
