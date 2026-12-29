using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Winnow;

/// "180 lb in kg", "72 f", "5'10 in cm". Money is on its own, since that needs the internet.
static class Units
{
    // name, kind, size compared with the kind's base unit, what to show when no target is given, ways to write it
    static readonly (string name, string kind, double size, string other, string words)[] All =
    [
        ("kg", "mass", 1, "lb", "kg kgs kilo kilos kilogram kilograms"), ("g", "mass", 0.001, "oz", "g gram grams"), ("mg", "mass", 1e-6, "g", "mg milligram milligrams"),
        ("lb", "mass", 0.45359237, "kg", "lb lbs pound pounds"), ("oz", "mass", 0.028349523125, "g", "oz ounce ounces"), ("st", "mass", 6.35029318, "kg", "st stone"),
        ("m", "length", 1, "ft", "m meter meters metre metres"), ("km", "length", 1000, "mi", "km kms kilometer kilometers kilometre kilometres"), ("cm", "length", 0.01, "in", "cm centimeter centimeters"), ("mm", "length", 0.001, "in", "mm millimeter millimeters"),
        ("mi", "length", 1609.344, "km", "mi mile miles"), ("yd", "length", 0.9144, "m", "yd yds yard yards"), ("ft", "length", 0.3048, "m", "ft foot feet"), ("in", "length", 0.0254, "cm", "in inch inches"),
        ("L", "volume", 1, "gal", "l liter liters litre litres"), ("ml", "volume", 0.001, "fl oz", "ml milliliter milliliters"), ("gal", "volume", 3.785411784, "L", "gal gallon gallons"), ("qt", "volume", 0.946352946, "L", "qt quart quarts"),
        ("cups", "volume", 0.2365882365, "ml", "cup cups"), ("fl oz", "volume", 0.0295735295625, "ml", "floz fl.oz"), ("tbsp", "volume", 0.01478676478125, "ml", "tbsp tablespoon tablespoons"), ("tsp", "volume", 0.00492892159375, "ml", "tsp teaspoon teaspoons"),
        ("mph", "speed", 0.44704, "km/h", "mph"), ("km/h", "speed", 1 / 3.6, "mph", "km/h kmh kph"), ("m/s", "speed", 1, "mph", "m/s"),
        ("GB", "data", 1e9, "MB", "gb gigabyte gigabytes"), ("MB", "data", 1e6, "GB", "mb megabyte megabytes"), ("TB", "data", 1e12, "GB", "tb terabyte terabytes"), ("KB", "data", 1e3, "MB", "kb kilobyte kilobytes"),
        ("hours", "time", 3600, "minutes", "h hr hrs hour hours"), ("minutes", "time", 60, "hours", "min mins minute minutes"), ("seconds", "time", 1, "minutes", "s sec secs second seconds"), ("days", "time", 86400, "hours", "day days"), ("weeks", "time", 604800, "days", "week weeks"),
        ("sq ft", "area", 0.09290304, "m²", "sqft sqfoot sqfeet sf"), ("m²", "area", 1, "sq ft", "sqm sqmeter sqmeters sqmetre sqmetres"), ("sq in", "area", 0.00064516, "cm²", "sqin sqinch sqinches"), ("cm²", "area", 0.0001, "sq in", "sqcm"),
        ("sq yd", "area", 0.83612736, "m²", "sqyd sqyard sqyards"), ("acres", "area", 4046.8564224, "sq ft", "acre acres"), ("ha", "area", 10000, "acres", "ha hectare hectares"), ("sq mi", "area", 2589988.110336, "km²", "sqmi sqmile sqmiles"), ("km²", "area", 1e6, "sq mi", "sqkm"),
        ("psi", "pressure", 6894.757293168, "bar", "psi"), ("bar", "pressure", 1e5, "psi", "bar bars"), ("kPa", "pressure", 1000, "psi", "kpa"), ("mmHg", "pressure", 133.322387415, "kPa", "mmhg"), ("atm", "pressure", 101325, "psi", "atm"),
        ("kcal", "energy", 4184, "kJ", "kcal cal cals calorie calories"), ("kJ", "energy", 1000, "kcal", "kj kilojoule kilojoules"), ("kWh", "energy", 3.6e6, "kJ", "kwh"), ("BTU", "energy", 1055.05585262, "kJ", "btu"),
        ("hp", "power", 745.69987158, "kW", "hp horsepower"), ("kW", "power", 1000, "hp", "kw kilowatt kilowatts"), ("W", "power", 1, "hp", "watt watts"),
        ("°F", "heat", 0, "°C", "f °f fahrenheit"), ("°C", "heat", 0, "°F", "c °c celsius"), ("K", "heat", 0, "°C", "k kelvin")
    ];
    static readonly Dictionary<string, int> byWord = All.SelectMany((u, i) => u.words.Split(' ').Append(u.name.ToLowerInvariant()).Select(w => (w, i))).GroupBy(x => x.w).ToDictionary(g => g.Key, g => g.First().i);

    public static (string answer, string from)? Convert(string q)
    {
        q = q.Trim().ToLowerInvariant().Replace(",", "");
        q = Regex.Replace(q, @"\b(?:square|sq\.?) (?=[a-z])", "sq");                                   // "square feet", "sq ft"
        q = Regex.Replace(q, @"(?<=\d ?|\b)(ft|km|cm|in|mi|yd|m)(?:²|\^2|2)(?![\w.])", "sq$1");       // "ft2", "m²"
        double n;
        int a;
        string rest;
        var tall = Regex.Match(q, @"^(\d+)\s*(?:'|ft|feet|foot)\s*(\d+(?:\.\d+)?)\s*(?:""|''|in|inch|inches)?(?:\s+(?:in|to|as)\s+(.+))?$");
        if (tall.Success)
        {
            n = double.Parse(tall.Groups[1].Value, CultureInfo.InvariantCulture) * 12 + double.Parse(tall.Groups[2].Value, CultureInfo.InvariantCulture);
            a = byWord["in"];
            rest = tall.Groups[3].Success ? tall.Groups[3].Value : "cm";
        }
        else
        {
            var m = Regex.Match(q, @"^(-?\d*\.?\d+)\s*(fl\.? ?oz|[a-z°]+(?:/[a-z]+)?)(?:\s+(?:in|to|as)\s+(.+))?$");
            if (!m.Success || !byWord.TryGetValue(m.Groups[2].Value.Replace(" ", "").Replace("fl.oz", "floz"), out a)) return null;
            n = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            if (All[a].kind == "time" && !m.Groups[3].Success) return null; // "10 min" is more likely the start of something else
            rest = m.Groups[3].Success ? m.Groups[3].Value : All[a].other;
        }
        rest = rest.Trim().ToLowerInvariant();
        if (!byWord.TryGetValue(rest is "fl oz" ? rest : rest.Replace(" ", ""), out int b) || All[a].kind != All[b].kind || a == b) return null;
        double v = All[a].kind == "heat" ? Heat(n, All[a].name, All[b].name) : n * All[a].size / All[b].size;
        string Show(double x) => Math.Abs(x) >= 100 ? Math.Round(x, 1).ToString("#,0.#", CultureInfo.InvariantCulture) : Math.Abs(x) >= 0.1 || x == 0 ? Math.Round(x, 2).ToString("0.##", CultureInfo.InvariantCulture) : x.ToString("0.####", CultureInfo.InvariantCulture);
        return (Show(v) + " " + All[b].name, tall.Success ? $"{tall.Groups[1].Value} ft {tall.Groups[2].Value} in" : Show(n) + " " + All[a].name);
    }

    static double Heat(double v, string from, string to)
    {
        double c = from switch { "°F" => (v - 32) / 1.8, "K" => v - 273.15, _ => v };
        return to switch { "°F" => c * 1.8 + 32, "K" => c + 273.15, _ => c };
    }
}
