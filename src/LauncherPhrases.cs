using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Winnow;

/// What you type as a sentence: "shut down in 30m", "turn volume down", "mute discord". Every row says exactly what it will do, and nothing happens before Enter.
sealed partial class Launcher
{
    static string First(string s) => s.Length > 0 ? char.ToUpper(s[0]) + s[1..] : s;

    static Item Do(string title, string? glyph, Action run, string verb = "Run", Func<string?>? back = null) => new() { Key = "do:" + title, Title = title, Glyph = glyph, Verb = verb, Back = back, Run = () => { run(); return true; } };

    /// Rows for a sentence. `whole` is when it can't mean anything else, so nothing else should be offered beside it.
    (List<Item> rows, bool whole) Said(string text)
    {
        var said = Exactly(text);
        if (said.rows.Any(r => r.Run != null) || text == taken || text.Length < 4) return said;
        // Numbers in words, then slips of the finger. Only when that makes sense of it.
        string plain = Sayings.Digits(text);
        if (plain != text && Exactly(plain) is var n && n.rows.Any(r => r.Run != null)) return n;
        if (said.rows.Count == 0 && Sayings.Mend(plain, w => apps.Any(a => Search.Score(a.Name, w) >= 500)) is { } mended && Exactly(mended) is var m && m.rows.Any(r => r.Run != null)) return m;
        // Not understood as it was? Then the same thing in other words.
        return said.rows.Count == 0 && text != taken && Wishes.Whole(text) is { } other && Exactly(other) is { rows.Count: > 0 } again ? again : said;
    }

    (List<Item> rows, bool whole) Exactly(string text)
    {
        var res = new List<Item>();
        if (text.Trim() == "" || text == taken) return (res, false); // selected text isn't an instruction
        var now = DateTime.Now;
        if (Phrases.Power(text, now) is { } p)
        {
            res.AddRange(cfg.Timers.Where(t => Phrases.Powers.Contains(t.Does)).Select(TimerItem));
            var atOnce = Commands().First(c => c.Title == p.what);
            if (res.Count > 0) atOnce.Title += " now"; // beside the one that's counting down
            res.Add(p.when.Any ? Later(p.what, p.what, p.what == "Lock" ? Glyphs.Lock : EntryGlyph(p.what) ?? Glyphs.Power, p.when, now) : atOnce);
            return (res, true);
        }
        if (SnipSaid(text) is { } snip) return ([snip], false);
        if (AppsIn(text) is { } place) return ([place], false);
        if (TakenBack(text, now).ToList() is { Count: > 0 } undone) return (undone, false);
        if (RuleItem(text) is { } rule) return ([rule], false);
        if (Repeated(text, now) is { } again) return ([again], false);
        if (Twice(text, now) is { } twice) return ([twice], false);
        if (Phrases.Remind(text, now) is { } r)
        {
            string about = r.about == "" ? "Reminder" : r.about;
            if (r.when.At is { } at)
                res.Add(new() { Key = "remind", Title = $"Remind me {Phrases.Say(at, now)}", By = r.about, Right = In(at - now), Glyph = Glyphs.Clock, Verb = "Set", Run = () => { timers.Add(about, at - DateTime.Now); return true; } });
            else if (r.about == "") res.Add(CanItem(Catalog.Named("Timer"))); // it asks for the rest
            else res.Add(new() { Key = "remind", Title = "Remind me", By = r.about, Right = "Add a time, like in 20m or at 5pm", Glyph = Glyphs.Clock, Verb = "" });
            return (res, false);
        }
        if (Regex.Match(Phrases.Plain(text), @"^(?:cancel|stop|abort)(?:\s+(?:the|my))?(?:\s+(.*))?$", RegexOptions.IgnoreCase) is { Success: true } c && cfg.Timers.Count > 0)
        {
            string which = Regex.Replace(c.Groups[1].Value.ToLowerInvariant(), @"\s|(?:timers?|reminders?|alarms?)$", "");
            res.AddRange(cfg.Timers.Where(t => (t.Name + t.Does).Replace(" ", "").ToLowerInvariant().Contains(which)).Select(TimerItem));
            if (res.Count > 0) return (res, false);
        }
        if (ForNow(text, now) is { } brief) return ([brief], false);
        var (rest, when) = Phrases.Split(text, now);
        if (when.Any && rest != "")
        {
            if (Regex.IsMatch(rest, "^(dark mode|light mode|hdr)$", RegexOptions.IgnoreCase)) rest += " on"; // "dark mode at 8pm"
            if (when.Unfinished && Asked(text) is { Count: > 0 } all) return (all, false); // "when an app needs me" isn't a time
            if (Asked(rest).FirstOrDefault(i => i.Run != null) is { } it) res.Add(Later(it.Title, rest, it.Glyph, when, now, it.IconPath));
            return (res, false);
        }
        res.AddRange(Asked(text));
        return (res, false);
    }

    /// An instruction, said exactly or loosely. What was understood before always goes first, so it never changes meaning.
    List<Item> Asked(string text)
    {
        if (Together(text) is { } all) return [all];
        if (Arranged(text) is { Count: > 0 } moves) return moves;
        // The PC's own sound, not the setting that has "sound" in its name.
        if (Regex.Match(Wishes.Loosen(text), @"^(?:turn|switch) (?:(?<w>on|off) )?(?:the |my |all )?(?:sound|audio|volume)(?: (?:back )?(?<w>on|off))?$", RegexOptions.IgnoreCase) is { Success: true } s && s.Groups["w"].Success)
            return Orders(s.Groups["w"].Value.Equals("off", StringComparison.OrdinalIgnoreCase) ? "mute" : "unmute").ToList();
        // The song itself, not the setting that shows it.
        if (media != null && Regex.IsMatch(Wishes.Loosen(text), @"^(?:turn|switch|shut) (?:off (?:the |my )?(?:music|song)|(?:the |my )?(?:music|song) off)$", RegexOptions.IgnoreCase)) return Orders("pause").ToList();
        var rows = Orders(text).ToList();
        if (rows.Count > 0) return rows;
        foreach (var wish in Wishes.Of(text)) if ((rows = Orders(wish, true).ToList()).Count > 0) break;
        return rows;
    }

    static readonly bool dayFirst = System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.ShortDatePattern.StartsWith("d", StringComparison.OrdinalIgnoreCase);

    /// Money, dates and time somewhere else.
    Item? Worked(string text)
    {
        if (Sayings.Zone(text) is { } zone) text = zone;
        text = Regex.Replace(Phrases.Plain(text), "^(?:how much is|convert) ", "", RegexOptions.IgnoreCase);
        if (Money.Read(text, Money.Home, c => Money.Known?.PerDollar.ContainsKey(c) == true) is { } m)
        {
            var rates = Money.Get(() => Refresh(Live));
            string asked = Money.Show(m.n, m.from);
            if (rates == null) return new() { Key = "unit", Title = $"{asked} in {m.to}", By = Money.Failed ? "Couldn't get today's rates" : "Getting today's rates", Glyph = Glyphs.Swap, Verb = "" };
            if (!rates.PerDollar.TryGetValue(m.from, out double from) || !rates.PerDollar.TryGetValue(m.to, out double to)) return null;
            string answer = Money.Show(m.n / from * to, m.to);
            string day = DateTime.TryParse(rates.Date, System.Globalization.CultureInfo.InvariantCulture, out var d) ? "Rate of " + d.ToString("MMM d") : "";
            return new() { Key = "unit", Title = answer, By = asked, Right = day, Glyph = Glyphs.Swap, Verb = "Copy", Run = () => Copy(answer) };
        }
        var date = Dates.Read(text, DateTime.Now, dayFirst);
        if ((date ?? Dates.Elsewhere(text, DateTime.Now, TimeZoneInfo.Local)) is not { } r) return null;
        return new() { Key = "unit", Title = r.answer, By = r.from, Glyph = Glyphs.Clock, Verb = "Copy", Run = () => Copy(r.answer) };
    }

    static string In(TimeSpan t) => "In " + Timers.Words(t.TotalMinutes > 5 ? TimeSpan.FromMinutes(Math.Round(t.TotalMinutes)) : TimeSpan.FromSeconds(Math.Max(1, Math.Round(t.TotalSeconds))));

    /// Something at a certain moment. Without one it only asks for it, since it was never meant to happen now.
    Item Later(string title, string does, string? glyph, When when, DateTime now, string? icon = null)
    {
        var item = new Item { Key = "later", Title = title, Glyph = glyph, IconPath = icon, Verb = "" };
        if (when.At is { } at)
        {
            (item.Title, item.Right, item.Verb) = ($"{title} {Phrases.Say(at, now)}", In(at - now), "Set");
            item.Run = () => { timers.Plan(title, does, at); return true; };
        }
        else if (when.Steam)
        {
            LookAtSteam();
            var busy = steamBusy;
            item.Title = title + " when Steam is done";
            if (busy == null) item.Right = "Looking at Steam";
            else if (busy.Count == 0) item.Right = "Steam isn't downloading anything";
            else
            {
                item.By = busy.Count == 1 ? busy[0].name : busy.Count + " downloads";
                item.Right = busy.Count == 1 && busy[0].part is { } part ? part + "% done" : "";
                (item.Verb, item.Run) = ("Set", () => { timers.Plan(title, does, null); return true; });
            }
        }
        else item.Right = "Add a time, like in 30m or at 11pm";
        return item;
    }

    List<(string name, int? part)>? steamBusy;
    long steamAt = -10_000;

    void LookAtSteam()
    {
        if (Environment.TickCount64 - steamAt < 3000) return;
        steamAt = Environment.TickCount64;
        InBackground(Steam.Downloading, r => { bool same = steamBusy != null && r != null && steamBusy.SequenceEqual(r); steamBusy = r ?? []; if (!same) Refresh(Live); });
    }

    /// Things that are done right away: "volume 30", "mute", "turn off hdr", "120 hz", "quit chrome".
    IEnumerable<Item> Orders(string text, bool loosely = false)
    {
        string q = Phrases.Plain(text).ToLowerInvariant();
        if (Phrases.Level(q) is { } level)
        {
            int? has = level.what == "volume" ? Audio.Get()?.level : brightness;
            if (level.what == "brightness" && has == null) { FindBrightness(); yield break; }
            if (level.to == null && has == null) yield break;
            int to = Math.Clamp(level.to ?? has!.Value + level.by, 0, 100);
            string way = level.to != null ? "to" : level.by > 0 ? "up to" : "down to";
            string? was = has is { } h ? $"{level.what} {h}" : null;
            if (level.what == "volume") yield return Do($"{(level.to != null ? "Set volume" : "Volume")} {way} {to}%", Glyphs.Speaker, () => Audio.Set(level.to ?? Math.Clamp((Audio.Get()?.level ?? has!.Value) + level.by, 0, 100)), "Set", () => Audio.Get() is { } l ? "volume " + l.level : null);
            else yield return Do($"{(level.to != null ? "Set brightness" : "Brightness")} {way} {to}%", Glyphs.Sun, () => { brightness = to; var m = monitor; InBackground(() => Display.Brightness(m, to), _ => { }); }, "Set", () => was);
            yield break;
        }
        if (q == "put the scene back") { if (cfg.SceneBack != null) yield return Do($"Put back what “{cfg.SceneOn}” changed", Glyphs.Layers, PutBack); yield break; }
        if (q is "mute" or "unmute" or "mut" or "unmut" or "mute sound" or "unmute sound" && Audio.Get() is { } v)
        {
            bool on = q.StartsWith("mut");
            yield return Do(on ? "Mute" : "Unmute", on ? Glyphs.Muted : Glyphs.Speaker, () => Audio.Mute(on), on ? "Mute" : "Unmute", () => Audio.Get() is { } l && l.mute != on ? on ? "unmute" : "mute" : null);
            yield break;
        }
        var m = Regex.Match(q, @"^(?:(?:switch|change|go) to |(?:set )?(?:the )?refresh rate (?:to )?)?(\d{2,3})\s*(hz)?$");
        if (m.Success && (m.Groups[2].Success || q.Contains("refresh")) && int.Parse(m.Groups[1].Value) is var hz && rates.Contains(hz) && hz != rate) { yield return Do($"Switch to {hz} Hz", Glyphs.Screen, () => TryRate(hz), "Switch", () => rate + " hz"); yield break; }
        if (q is "pause" or "pause music" or "pause the music" or "stop music" or "stop the music") { yield return Do("Pause the music", Glyphs.Pause, link.Pause, "Pause", () => media is { Playing: true } ? "play music" : null); yield break; }
        if (media is { } from && Regex.Match(q, @"^(pause|stop playing|resume|play|unpause) ([a-z]{4,})$") is { Success: true } pl && from.Source.Contains(pl.Groups[2].Value, StringComparison.OrdinalIgnoreCase)) { foreach (var i in Orders(pl.Groups[1].Value is "pause" or "stop playing" ? "pause" : "resume")) yield return i; yield break; }
        if (media != null && q is "resume" or "resume music" or "play music" or "play the music") { yield return Do("Play the music", Glyphs.Play, () => { if (media is not { Playing: true }) link.PlayPause(); }, "Play", () => media is { Playing: false } ? "pause" : null); yield break; }
        if (media != null && q is "next song" or "skip" or "skip song" or "skip this song" or "next track") { yield return Do("Next track", Glyphs.Next, link.Next, "Skip", () => "previous song"); yield break; }
        if (media != null && q is "previous song" or "last song" or "previous track") { yield return Do("Previous track", Glyphs.Prev, link.Previous, "Go back", () => "next song"); yield break; }

        if (Phrases.Switched(q) is { } s)
        {
            string says = s.on ? "Turn on " : "Turn off ", verb = s.on ? "Turn on" : "Turn off";
            if (s.what == "hdr") { if (hdr != null) yield return Do(says + "HDR", Glyphs.Half, () => SetHdr(s.on), verb, () => hdr == s.on ? null : s.on ? "turn off hdr" : "turn on hdr"); yield break; }
            if (s.what is "dark mode" or "light mode") { bool dark = s.on == (s.what == "dark mode"); yield return Do(dark ? "Turn on dark mode" : "Turn off dark mode", Glyphs.Moon, () => SetDark(dark), dark ? "Turn on" : "Turn off", () => Config.WindowsIsDark == dark ? null : dark ? "turn off dark mode" : "turn on dark mode"); yield break; }
            if (s.what is "notifications" or "all notifications" or "private notifications" && (cfg.News > 0) != s.on)
            {
                int to = !s.on ? 0 : s.what.StartsWith("private") ? 2 : 1;
                yield return Ours($"{says}“Show notifications”", Glyphs.Bell, () => { cfg.News = to; cfg.Save(); FollowToasts(true); return true; }, verb, () => cfg.News switch { 0 => "turn off notifications", 2 => "turn on private notifications", _ => "turn on notifications" });
                yield break;
            }
            // The settings whose names have all these words, from the one it fits best. "alerts" can be two of them, and then both are here.
            var words = s.what.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var all = AllSettings().Select(x => x.item).Where(i => i.Switch != null).ToList();
            var fit = q.StartsWith("show ") && all.Any(i => i.Title.StartsWith(q, StringComparison.OrdinalIgnoreCase)) || words.All(w => w.Length < 3) ? [] // that's just its name
                : all.Where(i => words.All(w => i.Title.ToLowerInvariant().Split(' ').Any(t => w.Length > 2 ? t.StartsWith(w) : t == w))).OrderBy(i => i.Title.Length).Take(3);
            var found = fit.ToList();
            if (found.Count == 0 && loosely)
            {
                // By its other words too, unless it's an app you named: "turn off chrome" isn't about bookmarks.
                bool app = apps.Any(a => Search.Score(a.Name, s.what) >= 500);
                found = Wishes.Fits(s.what, AllSettings().Where(x => x.item.Switch != null).Select(x => (x.item.Title, app || q.StartsWith("show ") ? "" : x.words)).ToList()).Take(3).Select(n => all[n]).ToList();
            }
            foreach (var i in found)
                yield return i.Switch == s.on ? Ours($"“{i.Title}” is {(s.on ? "on" : "off")}", i.Glyph, null, "") : Ours($"{says}“{i.Title}”", i.Glyph, i.Run, verb, () => $"turn {(s.on ? "off" : "on")} {i.Title.ToLowerInvariant()}");
        }
        if (Regex.Match(q, "^sound to (.+)$") is { Success: true } so && outputs.FirstOrDefault(o => NameOf(o).Equals(so.Groups[1].Value, StringComparison.OrdinalIgnoreCase)) is { } to2) { yield return OutputItem(to2); yield break; }
        if (Regex.Match(text.Trim(), "^(?:please )?(?:play|put on) (?<x>.+?) (?:on|in|with) (?<w>spotify|youtube)$", RegexOptions.IgnoreCase) is { Success: true } song)
        {
            string find = Regex.Replace(song.Groups["x"].Value, "^(?:some|the song|a) ", "", RegexOptions.IgnoreCase);
            if (song.Groups["w"].Value.Equals("youtube", StringComparison.OrdinalIgnoreCase)) yield return Deed($"Search YouTube for “{Short(find)}”", Glyphs.Play, () => Shell.Open("https://www.youtube.com/results?search_query=" + Esc(find)), verb: "Search");
            else { var it = InSpotify(find).First(); it.Title = $"Search Spotify for “{Short(find)}”"; yield return it; }
            yield break;
        }
        bool its = false;
        foreach (var i in ToApps(text)) { its = true; yield return i; }
        if (its) yield break;
        foreach (var i in Chosen(q)) yield return i;
        foreach (var i in OnApp(q)) yield return i;
    }

    static Item Ours(string title, string? glyph, Func<bool>? run, string verb, Func<string?>? back = null) => new() { Key = "set", Back = back, Title = title, Right = "Winnow", Glyph = glyph, Run = run, Verb = verb };

    void FindBrightness() { var m = monitor; InBackground(() => Display.Brightness(m), b => { if (b == null || b == brightness) return; brightness = b; Refresh(Live); }); }

    /// "theme light", "set size to small", "light theme"
    IEnumerable<Item> Chosen(string q)
    {
        if (q is "size bigger" or "size smaller")
        {
            var size = AllSettings().Select(x => x.item).First(i => i.Title == "Size");
            int next = size.At + (q == "size bigger" ? 1 : -1);
            yield return next < 0 || next >= size.Options.Length ? Ours($"“Size” is {size.Options[size.At]} already", size.Glyph, null, "") : Ours($"Set “Size” to {size.Options[next]}", size.Glyph, () => { size.Take!(next); return false; }, "Set", () => "set size to " + size.Options[size.At].ToLowerInvariant());
            yield break;
        }
        q = Regex.Replace(q, "^(?:set|change|make) (?:the )?", "");
        if (Regex.Match(q, "^(light|dark) theme$") is { Success: true } t) q = "theme " + t.Groups[1].Value;
        if (!q.Contains(' ')) yield break;
        foreach (var i in AllSettings().Select(x => x.item).Append(Choice("Web search", Glyphs.Web, Engines.Select(e => e.name).ToArray(), Array.FindIndex(Engines, e => e.url == cfg.WebSearch), n => cfg.WebSearch = Engines[n].url)).Where(i => i.Take != null))
        {
            string name = i.Title.ToLowerInvariant() + " ";
            if (!q.StartsWith(name)) continue;
            string to = Regex.Replace(q[name.Length..], "^to ", "").Trim();
            int n = to.Length < 2 ? -1 : Array.FindIndex(i.Options, o => o.StartsWith(to, StringComparison.OrdinalIgnoreCase));
            if (n < 0) continue;
            yield return n == i.At ? Ours($"“{i.Title}” is {i.Options[n]}", i.Glyph, null, "") : Ours($"Set “{i.Title}” to {i.Options[n]}", i.Glyph, () => { i.Take!(n); return false; }, "Set", () => i.At < 0 ? null : $"set {i.Title.ToLowerInvariant()} to {i.Options[i.At].ToLowerInvariant()}");
        }
    }

    // ---------- something with an app ----------
    IEnumerable<Item> OnApp(string q)
    {
        if (Phrases.WithApp(q) is not { } x || x.app.Length < 2) yield break;
        string name = x.app;
        if (name == "music" && x.deed is "volume" or "shift" or "mute" or "unmute")
        {
            // Whatever plays it. When that can't be told, it's the PC's own volume.
            string exe = media is { } playing ? System.IO.Path.GetFileNameWithoutExtension(playing.Source) : "";
            if ((apps.FirstOrDefault(a => media is { } m && a.Id.Equals(m.Source, StringComparison.OrdinalIgnoreCase)) ?? apps.FirstOrDefault(a => a.Name.Equals(exe, StringComparison.OrdinalIgnoreCase))) is { } player) name = player.Name.ToLowerInvariant();
            else { foreach (var i in Orders(x.deed switch { "volume" => "volume " + x.level, "shift" => $"volume {(x.level > 0 ? "up" : "down")} {Math.Abs(x.level)}", var d => d })) yield return i; yield break; }
        }
        var near = apps.Select(a => (a, s: Search.Score(a.Name, name), open: windows.Any(w => OpenWindows.Belongs(w, a)))).Where(a => a.s >= 450 && a.a.Name != "Winnow").ToList();
        if (near.Count == 0 && x.deed != "open" && Named(name, true) is { } meant) near = [(meant, 450, windows.Any(w => OpenWindows.Belongs(w, meant)))]; // "mute spotfy"
        if (near.Count == 0) yield break;
        // For these it's most likely about something that's running.
        bool running = x.deed is "quit" or "end" or "renew" or "down" or "mute" or "unmute" or "volume" or "shift";
        near = near.OrderByDescending(a => (running && a.open ? 2000 : 0) + a.s + cfg.Often(a.a.Id)).ToList();
        if (x.deed == "open" && Switcher.StartsWith("open " + name, StringComparison.OrdinalIgnoreCase)) yield break; // "open windows" is a page here
        if (x.deed == "open") { foreach (var (a, _, _) in near.Take(3)) yield return windows.Where(w => OpenWindows.Belongs(w, a)).OrderBy(w => w.Handle == before).FirstOrDefault() is { } w ? WindowItem(w, a) : AppItem(a); yield break; }
        var app = near[0].a;
        var mine = windows.Where(w => OpenWindows.Belongs(w, app)).ToList();
        var item = x.deed switch
        {
            "quit" or "end" or "renew" or "down" when mine.Count == 0 => new() { Title = $"{app.Name} has no window open", Verb = "" },
            "quit" => Do("Quit " + app.Name, null, () => QuitApp(app.Name, windows.Where(w => OpenWindows.Belongs(w, app)).ToList()), "Quit"),
            "end" => Do("Force quit " + app.Name, null, () => EndApp(app.Name, windows.Where(w => OpenWindows.Belongs(w, app)).ToList()), "Force quit"),
            "renew" => Do("Restart " + app.Name, null, () => RenewApp(app, windows.Where(w => OpenWindows.Belongs(w, app)).ToList()), "Restart"),
            "down" => Do("Minimize " + app.Name, null, () => { foreach (var w in windows.Where(w => OpenWindows.Belongs(w, app))) OpenWindows.Down(w.Handle); }, "Minimize"),
            "volume" => Hush($"Set {app.Name} to {x.level}%", "Set", null, x.level),
            "shift" => Hush($"Turn {app.Name} {(x.level > 0 ? "up" : "down")} by {Math.Abs(x.level)}%", "Set", null, 0, x.level),
            "mute" => Hush("Mute " + app.Name, "Mute", true, 0),
            "unmute" => Hush("Unmute " + app.Name, "Unmute", false, 0),
            "pin" when cfg.Pins?.Contains(app.Id) == true => new() { Title = app.Name + " is pinned", Verb = "" },
            "pin" => new() { Title = "Pin " + app.Name, Verb = "Pin", Run = () => { PinApp(app.Id, app.Name); return false; } },
            _ when cfg.Pins?.Contains(app.Id) != true => new() { Title = app.Name + " isn't pinned", Verb = "" },
            _ => new() { Title = "Unpin " + app.Name, Verb = "Unpin", Run = () => { Unpin(app.Id); Render(false); Say("Unpinned " + app.Name); return false; } }
        };
        string low = app.Name.ToLowerInvariant();
        int? Now() => Audio.AppVolumes().FirstOrDefault(v => v.Path.Equals(app.Path, StringComparison.OrdinalIgnoreCase) || mine.Any(w => w.Path.Equals(v.Path, StringComparison.OrdinalIgnoreCase)) || Search.Score(app.Name, v.Name.ToLowerInvariant()) >= 600)?.Level;
        if (item.Run != null) item.Back = x.deed switch
        {
            "quit" or "end" or "down" => () => "open " + low, "mute" => () => "unmute " + low, "unmute" => () => "mute " + low, "pin" => () => "unpin " + low, "unpin" => () => "pin " + low,
            "volume" or "shift" => () => Now() is { } l ? $"{low} volume {l}" : null, _ => null
        };
        (item.Key, item.IconPath, item.Right) = ("app:" + x.deed, app.Path, "");
        if (x.deed == "end" && item.Run != null) item.Confirm = "Press again to force quit. Unsaved work is lost";
        yield return item;

        Item Hush(string title, string verb, bool? mute, int level, int by = 0) => new()
        {
            Title = title, Verb = verb, Run = () =>
            {
                InBackground(() =>
                {
                    var paths = OpenWindows.All().Where(w => OpenWindows.Belongs(w, app)).Select(w => w.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
                    var all = Audio.AppVolumes();
                    var heard = all.Where(v => paths.Contains(v.Path) || v.Path.Equals(app.Path, StringComparison.OrdinalIgnoreCase) || Search.Score(app.Name, v.Name.ToLowerInvariant()) >= 600).Select(v => v.Path).ToList();
                    if (mute is { } on) Audio.MuteApp(heard, on); else foreach (var path in heard) Audio.SetApp(path, by == 0 ? level : all.First(v => v.Path == path).Level + by);
                    return heard;
                }, heard =>
                {
                    if (heard.Count == 0) { Say(app.Name + " isn't playing anything"); return; }
                    foreach (var path in heard) if (mute == true) mutedApps.Add(path); else if (mute == false) { mutedApps.Remove(path); loudAt[path] = Environment.TickCount64; }
                    Dismiss(true);
                });
                return false;
            }
        };
    }

    // ---------- when it's time ----------
    void Due(Countdown t)
    {
        string what = t.Does;
        if (what is "Shut down" or "Restart" or "Sleep" or "Sign out")
        {
            void Now() => Commands().First(c => c.Title == what).Run!();
            string title = what switch { "Shut down" => "Shutting down", "Restart" => "Restarting", "Sleep" => "Going to sleep", _ => "Signing out" };
            System.Media.SystemSounds.Exclamation.Play();
            Notice.Ask(title + " soon", left => t.Steam ? $"Steam is done. In {left} s" : $"In {left} s", Math.Clamp((int)Math.Ceiling((t.End - DateTime.Now).TotalSeconds), 5, 60), Now, ("Cancel", null), ("Do it now", Now));
            return;
        }
        if (what == "Lock") { Native.LockWorkStation(); return; }
        // What's open may have changed since this was closed.
        InBackground(() => (all: OpenWindows.All(), sounds: Audio.Outputs()), n =>
        {
            (windows, outputs) = (n.all, n.sounds);
            if (Act(what) is { } it) it.Run!(); else Notice.Show("Couldn't do it", t.Name);
        });
    }
}
