using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Winnow;

/// The weather, and sums that go on from the last answer.
sealed partial class Launcher
{
    const string CityPage = "Weather city";
    readonly Dictionary<string, City?> places = new(StringComparer.OrdinalIgnoreCase); // looked up while it runs. Null: there's no such place
    string skyAsked = "", skyFailed = "", thenAsk = "";

    /// Waits until you've stopped typing, so a half-typed place is never looked up.
    void Fetch(string key, Func<System.Threading.Tasks.Task> get)
    {
        if (skyAsked == key || skyFailed == key) return;
        skyAsked = key;
        string typed = box.Text;
        Motion.Soon(async () =>
        {
            if (skyAsked != key) return;
            if (!open || box.Text != typed) { skyAsked = ""; return; }
            try { await get(); }
            catch (Exception ex) { Log.Write("weather", ex); skyFailed = key; Motion.Soon(() => { if (skyFailed == key) skyFailed = ""; }, 15_000); }
            skyAsked = "";
            Refresh(open);
        }, 550);
    }

    /// What didn't work, and Enter tries it once more.
    Item Again1(string key, string title, Action? first = null) => new() { Key = key, Title = title, Right = "Check your internet", Glyph = Glyphs.Again, Verb = "Try again", Run = () => { skyFailed = ""; first?.Invoke(); moved = true; Render(false); return false; } };

    IEnumerable<Item> WeatherRows(string text)
    {
        if (Weather.Read(text, DateTime.Now) is not { } ask) yield break;
        Weather.Celsius = cfg.Celsius ?? RegionInfo.CurrentRegion.IsMetric;
        Item Wait(string title, string by = "") => title.StartsWith("Couldn't") ? Again1("wx", title) : new() { Key = "wx", Title = title, By = by, Glyph = Weather.Glyph(3), Verb = "" };
        var city = cfg.City;
        if (ask.Place != "")
        {
            string key = "place " + ask.Place;
            if (!places.TryGetValue(ask.Place, out city))
            {
                Fetch(key, async () => places[ask.Place] = (await Weather.Find(ask.Place)).FirstOrDefault());
                yield return Wait(skyFailed == key ? "Couldn't get the weather" : "Looking up the weather", skyFailed == key ? "Check your internet" : "");
                yield break;
            }
            if (city == null) yield break; // not a place, so it's about something else
        }
        else if (cfg.Follow && DateTime.UtcNow - foundAt > TimeSpan.FromMinutes(30) && skyFailed != "here")
        {
            Fetch("here", Locate);
            yield return Wait("Finding where you are");
            yield break;
        }
        city = ask.Place == "" ? cfg.City : city;
        if (city == null)
        {
            yield return new() { Key = "wx", Title = "Choose your city for the weather", By = "Only once, without an account", Glyph = Weather.Glyph(2), Verb = "Choose", Run = () => { thenAsk = text; Go(CityPage); return false; } };
            yield break;
        }
        if (Weather.Known(city) is not { } f)
        {
            string key = FormattableString.Invariant($"sky {city.Lat} {city.Lon} {Weather.Celsius}");
            Fetch(key, () => Weather.Get(city));
            yield return Wait(skyFailed == key ? "Couldn't get the weather" : "Getting the weather", skyFailed == key ? "Check your internet" : city.Name);
            yield break;
        }
        var rows = Weather.Say(ask, f, DateTime.UtcNow + f.Offset);
        bool list = ask.When is "week" or "weekend";
        for (int i = 0; i < rows.Count; i++)
        {
            var (title, by, glyph, right) = rows[i];
            // The source has to be named wherever its numbers are.
            yield return new() { Key = "wx:" + i, Title = title, By = by, Glyph = glyph, Big = i == 0 && !list, Heading = i == 0 && list ? city.Name + ", Open-Meteo" : null, Right = i == 0 && !list ? city.Name + ", Open-Meteo" : right, Verb = "Copy", Run = () => Copy($"{title}{(right != "" ? " " + right : "")}{(by != "" ? ", " + by : "")}") };
        }
    }

    // ---------- where you are ----------
    DateTime foundAt;
    string locationOff = "";
    string hereSays = ""; // what's going on with it, on the page where you turn it on

    /// Where the PC is now. When that doesn't work, the last place is still a good guess.
    async System.Threading.Tasks.Task Locate()
    {
        try { cfg.City = await Here.Find(); cfg.Save(); foundAt = DateTime.UtcNow; }
        catch (Exception ex) when (cfg.City != null) { Log.Write("location: " + ex.Message); foundAt = DateTime.UtcNow; }
    }

    async void FollowMe()
    {
        hereSays = "Finding where you are";
        menuOpen = true; // Windows may come to the front to ask you
        Render(false);
        try
        {
            cfg.City = await Here.Find();
            (cfg.Follow, foundAt, hereSays) = (true, DateTime.UtcNow, "");
            cfg.Save();
        }
        catch (UnauthorizedAccessException) { hereSays = "no"; locationOff = Here.Off(); }
        catch (Exception ex) { Log.Write("location", ex); hereSays = "Windows couldn't tell. Type your city instead"; }
        finally
        {
            if (open) { Activate(); box.Focus(); }
            Motion.Soon(() => { menuOpen = false; if (open && !IsActive) Dismiss(false); }, 400);
        }
        if (!open || view != CityPage) return;
        if (cfg.Follow && hereSays == "" && cfg.City is { } c)
        {
            if (thenAsk != "") { Chosen(); return; }
            Say("Found " + c.Name);
        }
        Render(false);
    }

    /// On to what you asked, or back to the page.
    void Chosen()
    {
        string ask = thenAsk;
        thenAsk = "";
        FollowSun();
        if (ask == "") { Go(CityPage); Say("Saved. Type “weather” to see it"); return; }
        Go(Home);
        box.Text = ask;
        box.CaretIndex = ask.Length;
    }

    // ---------- your city ----------
    List<City>? cities;
    string citiesFor = "";

    IEnumerable<Item> CityRows()
    {
        string q = box.Text.Trim();
        if (q.Length < 2)
        {
            bool finding = hereSays.StartsWith("Finding");
            yield return new()
            {
                Key = "city:here", Title = "Use my location", By = hereSays == "no" ? "" : hereSays, Glyph = Glyphs.Target, Switch = cfg.Follow, Verb = cfg.Follow ? "Turn off" : "Turn on",
                Run = finding ? null : () => { if (cfg.Follow) { cfg.Follow = false; cfg.Save(); moved = true; Render(false); } else FollowMe(); return false; }
            };
            if (hereSays == "no") yield return new() { Key = "city:allow", Title = locationOff != "" ? $"Turn on “{locationOff}”" : "Windows said no. Look at its settings", Right = "Windows settings", Glyph = Glyphs.Gear, Run = () => { hereSays = ""; return Shell.Open("ms-settings:privacy-location"); } };
            if (cfg.City is { } now)
            {
                yield return new() { Key = "city:now", Title = now.Name, By = now.Region, Glyph = Glyphs.Check, Right = cfg.Follow ? "Where you are" : "Now", Gap = true, Verb = "" };
                yield return new() { Key = "city:forget", Title = "Forget it", Glyph = Glyphs.Trash, Verb = "Forget", Run = () => { (cfg.City, cfg.Follow) = (null, false); cfg.Save(); Render(false); return false; } };
            }
            yield return new() { Key = "city:how", Title = "Or type your city or ZIP code. Forecasts come from Open-Meteo, which only gets the place.", Says = true };
            yield break;
        }
        string key = "city " + q;
        if (citiesFor != q)
        {
            Fetch(key, async () => { var found = await Weather.Find(q); (cities, citiesFor) = (found, q); });
            yield return skyFailed == key ? Again1("city:wait", "Couldn't look that up") : new() { Key = "city:wait", Title = "Looking", Says = true };
            yield break;
        }
        foreach (var c in cities ?? [])
            yield return new()
            {
                Key = $"city:{c.Lat},{c.Lon}", Title = c.Name, By = c.Region, Glyph = "M12 21c5-6 7-8 7-11a7 7 0 0 0-14 0c0 3 2 5 7 11zM12 8a2 2 0 1 0 0 4a2 2 0 0 0 0-4", Verb = "Choose",
                Run = () =>
                {
                    (cfg.City, cfg.Follow, hereSays) = (c, false, "");
                    cfg.Save();
                    Chosen();
                    return false;
                }
            };
        if (cities is not { Count: > 0 }) yield return new() { Key = "city:none", Title = $"No place called “{Short(q)}”", Says = true };
    }

    // ---------- on from the last answer ----------
    (string q, double v, bool money, bool on)? shownSum; // the one that's on screen
    (double v, bool money)? lastSum;

    /// Once you type something else, it's the last answer.
    void KeepSum(string q)
    {
        // Going back over "/ 2" to make it "/ 5" is still about the answer before.
        if (shownSum is { on: true } was && q != "" && q.Length < was.q.Length && was.q.StartsWith(q, StringComparison.OrdinalIgnoreCase)) shownSum = null;
        if (shownSum is not { } s || q.StartsWith(s.q, StringComparison.OrdinalIgnoreCase) || q != "" && s.q.StartsWith(q, StringComparison.OrdinalIgnoreCase)) return;
        (lastSum, shownSum) = ((s.v, s.money), null);
    }

    void ShowsSum(string q, string answer, string by, bool on)
    {
        if (answer.Contains(" min") || answer.Contains(" hour") && by.Contains(" hours")) answer = by; // "8 hours 15 min" is 8.25
        if (Regex.Match(answer.Replace(",", ""), @"^(-?)\$?(\d+(?:\.\d+)?)(?!\S*/)") is { Success: true } m && double.TryParse(m.Groups[1].Value + m.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double v)) shownSum = (q, v, answer.Contains('$'), on);
    }
}
