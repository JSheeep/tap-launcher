using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Winnow;

/// A command of your own: a name for a link, a file or program, or something Winnow does. %s is where the rest of what's typed goes.
sealed class Shortcut
{
    public string Word { get; set; } = "";
    public string Name { get; set; } = "";
    public string Link { get; set; } = "";
    public bool Quiet { get; set; } // without its window
    public string Pick { get; set; } = "";      // which of what's found it is, when it isn't a sentence
    public string PickTitle { get; set; } = "";
    public bool Pastes { get; set; }            // what the AI answers goes where you were
    public int Keys { get; set; }               // a shortcut that runs it from anywhere
    static readonly HashSet<string> came = ["yt YouTube", "maps Google Maps", "amz Amazon", "reddit Reddit", "gh GitHub", "wiki Wikipedia"];
    [JsonIgnore] public bool Given => came.Contains(Word + " " + Name); // it came with Winnow
}

/// A command that asks for words, also the ones for Claude, Spotify and others: what's typed next is for that.
sealed partial class Launcher
{
    const string Inside = "Inside";

    /// Tab: what the footer promises. Deeds: what can be done with the text so far.
    sealed record Guest(string Name, string Tab, string Prompt, AppEntry? App, string Glyph, Func<string, IEnumerable<Item>> Deeds)
    {
        public Can? Of;            // one of Winnow's commands
        public bool Bare;          // without the row for the app itself
        public Guest? Up;          // where Esc goes back to
        public string From = Home, Words = "";
    }

    Guest? guest;
    string cameFrom = "";
    bool sending;

    static string Esc(string s) => Uri.EscapeDataString(s);
    static string Short(string s) => s.Length > 46 ? s[..45].TrimEnd() + "…" : s;

    static bool Takes(string scheme)
    {
        try { using var k = Registry.ClassesRoot.OpenSubKey(scheme); return k?.GetValue("URL Protocol") != null; }
        catch { return false; }
    }

    static Item Deed(string title, string glyph, Func<bool> run, string right = "", string verb = "Open") => new() { Key = "deed:" + right + glyph, Title = title, Right = right, Glyph = glyph, Verb = verb, Run = run };

    Guest? GuestOf(Item? item)
    {
        if (item == null) return null;
        if (item.CanOf is { Ask: not "" } can) return AskFor(can);
        if (item.LinkOf is { } l) return GuestOf(l);
        return null; // an app only opens. What else it can do is in the rows under it
    }

    Guest? GuestOf(Shortcut s) => !s.Link.Contains("%s") ? null : Own.Kind(s.Link) != "web" ? new(s.Name, "Add your words", "What goes with it", null, Glyphs.Code, t => t == "" ? [] : [LinkItem(s, t)]) : new(s.Name, "Search " + s.Name, "Search " + s.Name, null, Glyphs.Web, t => t == ""
        ? [Deed("Open " + s.Name, Glyphs.Web, () => Shell.Open(Regex.Match(s.Link, @"^[a-z][\w+.-]*://[^/%]+", RegexOptions.IgnoreCase) is { Success: true } home ? home.Value : s.Link.Replace("%s", "")))]
        : [LinkItem(s, t)]);

    static readonly Regex browser = new(@"^(Google Chrome|Microsoft Edge|Brave|Firefox|Mozilla Firefox|Zen|Vivaldi|Opera|LibreWolf|Floorp|Chromium)( Browser)?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// Fantastical for Windows has no way in for other apps: its links only work on Apple's. So this opens it, asks for a new event
    /// with its own shortcut, and types. It stops the moment another window is in front, so nothing lands in the wrong place.
    static bool TypeInto(AppEntry app, string text)
    {
        if (!Shell.Open(app.Path)) return false;
        Task.Run(() =>
        {
            bool There() => OpenWindows.All().FirstOrDefault(w => w.Handle == Native.GetForegroundWindow()) is { } w && OpenWindows.Belongs(w, app);
            void Stop(string why)
            {
                Log.Write($"{app.Name}: {why}. In front: {OpenWindows.All().FirstOrDefault(w => w.Handle == Native.GetForegroundWindow())?.Path}");
                System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => Notice.Ask(app.Name, _ => "Couldn't type the event for you", 10, () => { }, ("OK", null)));
            }
            var until = DateTime.UtcNow.AddSeconds(12); // it can take a while to start
            int steady = 0;
            while (steady < 4) // in front, and settled there
            {
                Thread.Sleep(120);
                steady = There() ? steady + 1 : 0;
                if (DateTime.UtcNow > until) { Stop("didn't come to the front"); return; }
            }
            Native.Send(Native.Key(0x11, false), Native.Key(0x4E, false), Native.Key(0x4E, true), Native.Key(0x11, true)); // Ctrl+N
            Thread.Sleep(450);
            int n = 0;
            foreach (char c in text)
            {
                if (n++ % 8 == 0 && !There()) { Stop("went away while typing"); return; }
                Native.Send(Native.Letter(c, false), Native.Letter(c, true));
                Thread.Sleep(12);
            }
        });
        return true;
    }

    static IEnumerable<Item> AskClaude(string t)
    {
        string q = t == "" ? "" : "?q=" + Esc(t);
        yield return Deed(t == "" ? "New chat" : $"Ask “{Short(t)}”", Glyphs.Chat, () => Shell.Open((Takes("claude") ? "claude://claude.ai/new" : "https://claude.ai/new") + q), t == "" ? "" : "New chat", t == "" ? "Open" : "Ask");
        if (Takes("claude")) yield return Deed(t == "" ? "New Code session" : "Start a Code session with it", Glyphs.Code, () => Shell.Open("claude://code/new" + q), t == "" ? "" : "Claude Code", "Start");
    }

    IEnumerable<Item> InSpotify(string t)
    {
        if (t != "") { yield return Deed($"Search for “{Short(t)}”", Glyphs.Search, () => Shell.Open(Takes("spotify") ? "spotify:search:" + Esc(t) : "https://open.spotify.com/search/" + Esc(t)), verb: "Search"); yield break; }
        if (media is not { } m || !m.Source.Contains("spotify", StringComparison.OrdinalIgnoreCase)) yield break;
        yield return Deed(m.Playing ? "Pause" : "Play", m.Playing ? Glyphs.Pause : Glyphs.Play, () => { link.PlayPause(); return false; }, Short(m.Title), m.Playing ? "Pause" : "Play");
        yield return Deed("Next track", Glyphs.Next, () => { link.Next(); return false; }, verb: "Skip");
        yield return Deed("Previous track", Glyphs.Prev, () => { link.Previous(); return false; }, verb: "Go back");
    }

    IEnumerable<Item> InSteam(string t)
    {
        bool Fits(string name) => t == "" || Search.Score(name, t.ToLowerInvariant()) > 0;
        foreach (var g in apps.Where(a => a.Id.StartsWith(Steam.Run) && Fits(a.Name)).OrderByDescending(a => cfg.Often(a.Id)).ThenBy(a => a.Name).Take(5)) yield return AppItem(g);
        if (t != "") yield return Deed($"Search the store for “{Short(t)}”", Glyphs.Search, () => Shell.Open("steam://openurl/https://store.steampowered.com/search/?term=" + Esc(t)), verb: "Search");
        foreach (var (name, glyph, to) in new[] { ("Library", Glyphs.Tiles, "games"), ("Downloads", Glyphs.Down, "downloads"), ("Friends", Glyphs.Chat, "friends") })
            if (Fits(name)) yield return Deed(name, glyph, () => Shell.Open("steam://open/" + to));
    }

    static IEnumerable<Item> InFiles(string t)
    {
        foreach (var (name, to) in new[] { ("Downloads", "Downloads"), ("Documents", "Personal"), ("Desktop", "Desktop"), ("Pictures", "My Pictures"), ("Videos", "My Video"), ("Music", "My Music"), ("Home folder", "Profile"), ("This PC", "MyComputerFolder"), ("Recycle Bin", "RecycleBinFolder") })
            if (t == "" || Search.Score(name, t.ToLowerInvariant()) > 0) { var i = Deed(name, name == "Recycle Bin" ? Glyphs.Trash : Glyphs.Folder, () => Shell.Open("shell:" + to)); i.Key = name; yield return i; }
        if (t != "") yield return Deed($"Search files for “{Short(t)}”", Glyphs.Search, () => Shell.Open("search-ms:query=" + Esc(t)), verb: "Search");
    }

    IEnumerable<Item> InBrowser(AppEntry a, string t)
    {
        bool address = Regex.IsMatch(t, @"^(https?://\S+|[\w-]+(\.[\w-]+)*\.[a-z]{2,}(:\d+)?(/\S*)?|localhost(:\d+)?(/\S*)?)$", RegexOptions.IgnoreCase);
        string to = t == "" ? "" : !address ? cfg.WebSearch.Replace("{0}", Esc(t)) : t.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? t : (t.StartsWith("localhost", StringComparison.OrdinalIgnoreCase) ? "http://" : "https://") + t;
        bool Start(string flag)
        {
            string exe = Shell.Program(a.Path, a.Name);
            if (exe == "") return to == "" ? Shell.Open(a.Path) : Shell.Open(to);
            return Shell.Open(exe, false, (flag + (to == "" ? "" : $" \"{to.Replace("\"", "%22")}\"")).Trim());
        }
        if (t != "") yield return Deed(address ? $"Go to {Short(t)}" : $"Search for “{Short(t)}”", address ? Glyphs.Web : Glyphs.Search, () => Start(""), verb: address ? "Go" : "Search");
        string secret = Regex.IsMatch(a.Name, "Edge") ? "--inprivate" : Regex.IsMatch(a.Name, "Firefox|Zen|LibreWolf|Floorp", RegexOptions.IgnoreCase) ? "-private-window" : a.Name.StartsWith("Opera") ? "--private" : "--incognito";
        yield return Deed(t == "" ? "New private window" : "In a private window", Glyphs.Lock, () => Start(secret));
    }

    // ---------- Todoist ----------
    IEnumerable<Item> InTodoist(string t)
    {
        if (cfg.TodoistKey == "")
        {
            bool key = Regex.IsMatch(t, "^[0-9a-fA-F]{40}$");
            if (key) yield return Deed("Save this key", Glyphs.Check, () =>
            {
                cfg.TodoistKey = Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(t), null, DataProtectionScope.CurrentUser));
                cfg.Save();
                Clips.All.RemoveAll(c => c.Text.Trim() == t); Clips.Touch(); // it was just copied, and shouldn't sit in the history
                AskAgain();
                Say("Saved. Type a task");
                return false;
            }, "Kept encrypted on this PC", "Save");
            else if (t != "") yield return new() { Key = "deed:not", Title = "That doesn't look like a key", Right = "It's 40 letters and numbers", Glyph = Glyphs.Cross };
            yield return Deed("Get your key from Todoist", Glyphs.Web, () => Shell.Open("https://app.todoist.com/app/settings/integrations/developer"), "Settings, Integrations, Developer");
            yield break;
        }
        if (t != "") yield return Deed($"Add “{Short(t)}”", Glyphs.Plus, () => { AddTask(t); return false; }, "Dates, #project and p1 work", "Add");
        else yield return Deed("Forget the API key", Glyphs.Trash, () => { cfg.TodoistKey = ""; cfg.Save(); AskAgain(); return false; });
    }

    static readonly HttpClient todoist = new() { Timeout = TimeSpan.FromSeconds(12) };

    async void AddTask(string text)
    {
        if (sending) return;
        sending = true;
        Say("Adding");
        string problem = "";
        try
        {
            string key = Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(cfg.TodoistKey), null, DataProtectionScope.CurrentUser));
            using var ask = new HttpRequestMessage(HttpMethod.Post, "https://api.todoist.com/api/v1/tasks/quick") { Content = new StringContent(JsonSerializer.Serialize(new { text }), Encoding.UTF8, "application/json") };
            ask.Headers.Authorization = new("Bearer", key);
            using var r = await todoist.SendAsync(ask);
            if ((int)r.StatusCode is 401 or 403) problem = "Todoist didn't accept the key";
            else if (!r.IsSuccessStatusCode) { problem = "Todoist couldn't add that"; Log.Write("todoist " + (int)r.StatusCode); }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { problem = "Couldn't reach Todoist"; Log.Write("todoist " + ex.GetType().Name); }
        catch (Exception ex) { problem = "Couldn't read the saved key. Add it again"; Log.Write("todoist key", ex); cfg.TodoistKey = ""; cfg.Save(); }
        sending = false;
        if (!open)
        {
            if (problem != "") Notice.Ask(problem, _ => Short(text), 15, () => { }, ("Copy it", () => Copy(text)), ("OK", null)); // what was typed shouldn't get lost
            return;
        }
        if (problem != "") { Say(problem); return; }
        box.Text = "";
        Say("Added to Todoist");
        Motion.Soon(() => { if (open && box.Text == "" && view == Inside) Dismiss(true); }, 700);
    }

    // ---------- going in and out ----------
    void EnterGuest(Guest g)
    {
        if (view == Home)
        {
            cameFrom = box.Text;
            if (Query != "" && selected < rows.Count && rows[selected].Item.Learn is { } pick) { cfg.Learn(Query.ToLowerInvariant(), pick); cfg.Save(); }
        }
        if (view == Inside && guest != g && guest?.Of != null) (g.Up, guest.Words) = (guest, box.Text);
        else if (view != Inside) g.From = view == AllCommands ? AllCommands : Home;
        guest = g;
        if (view == Inside && box.Text != "") { box.Text = ""; }
        Go(Inside);
        Announce(g.Prompt);
    }

    /// The same one from the start, since what it asks for has changed.
    void AskAgain() { if (guest is not { Of: { } c, App: { } a }) return; guest = AskFor(c, a) with { Up = guest.Up, From = guest.From, Words = guest.Words }; if (box.Text != "") box.Text = ""; Go(Inside); }

    void LeaveGuest()
    {
        if (guest?.Up is { } up)
        {
            guest = up;
            Go(Inside);
            box.Text = up.Words;
            box.CaretIndex = box.Text.Length;
            return;
        }
        var (from, title) = (guest?.From ?? Home, guest?.Of?.Title);
        guest = null;
        Go(from);
        if (from != Home) { if (rows.FindIndex(r => r.Item.Key == "can:" + title) is >= 0 and var at) Pick(at); return; }
        box.Text = cameFrom;
        box.CaretIndex = box.Text.Length;
    }

    IEnumerable<Item> GuestItems()
    {
        if (guest is not { } g) yield break;
        string t = box.Text.Trim();
        foreach (var i in g.Deeds(t)) yield return i;
        if (g.App is { } a && t == "" && !g.Bare) { var i = AppItem(a); i.Right = i.Verb == "Open" ? "Open the app" : i.Verb; i.Gap = true; yield return i; }
    }

    /// The name in the search box, so it's plain who's being talked to.
    void ShowGuest()
    {
        inside.Children.Clear();
        inside.Visibility = view == Inside ? Visibility.Visible : Visibility.Collapsed;
        if (view != Inside || guest is not { } g) return;
        FrameworkElement icon = g.App is { } a ? FileIcon(new Item { Title = a.Name, IconPath = a.Path, AppId = a.Id }, 18) : Draw(g.Glyph, 16, "Mut", 2.2);
        var name = Text(g.Name, 14, "Text");
        name.FontWeight = FontWeights.Medium;
        name.Margin = new Thickness(8, 0, 0, 0);
        var chip = new Border { Height = 32, CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 0, 11, 0), Margin = new Thickness(-6, 0, 11, 0), Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { icon, name } } };
        chip.SetResourceReference(Border.BackgroundProperty, "Sel");
        inside.Children.Add(chip);
    }

    // ---------- shortcuts ----------
    /// "yt lofi" and "claude plan my week" work without Tab as well.
    IEnumerable<(int score, Item item)> Shortcuts(string text)
    {
        string q = text.ToLowerInvariant();
        foreach (var s in cfg.Shortcuts)
        {
            int fit = s.Word == q ? 980 : Math.Max(Search.Score(s.Name, q), q.Length > 1 && s.Word.StartsWith(q) ? 500 : 0);
            if (fit > 0) yield return (fit, ShortcutItem(s));
            if (q.StartsWith(s.Word + " ") && text[(s.Word.Length + 1)..].Trim() is { Length: > 0 } rest && s.Link.Contains("%s")) yield return (985, LinkItem(s, rest));
        }
        // By name, for the ones you ask on the web and don't have as an app.
        if (q.Length > 2)
            foreach (var (id, name, link, _) in askers)
                if (cfg.Fallbacks.Contains(id) && apps.All(a => a.Name != name) && Search.Score(name, q) is >= 600 and var near)
                    yield return (near + 60, new() { Key = "asker:" + id, Learn = "asker:" + id, Title = name, Right = "In your browser", Glyph = Glyphs.Chat, Run = () => Shell.Open(id == "claude" ? "https://claude.ai/new" : Regex.Replace(link, @"[?&]q=%s$", "")) });
        if (Bare(text) != null) yield break; // "spotify top right" is about its window
        var m = Regex.Match(text, @"^(claude|ask|spotify|todo|task|todoist|event|fantastical)\s+(\S.*)$", RegexOptions.IgnoreCase);
        if (!m.Success) yield break;
        string who = m.Groups[1].Value.ToLowerInvariant() switch { "claude" or "ask" => "Claude", "spotify" => "Spotify", "event" or "fantastical" => "Fantastical", _ => "Todoist" };
        if (who == "Todoist" && cfg.TodoistKey == "") yield break;
        if (who == "Claude" && apps.All(a => a.Name != "Claude")) // in the browser then
        {
            var ask = AskClaude(m.Groups[2].Value.Trim()).First();
            ask.Right = "In your browser";
            yield return (840, ask);
            yield break;
        }
        if (apps.FirstOrDefault(a => a.Name == who) is not { } app || GuestOf(app) is not { } g || g.Deeds(m.Groups[2].Value.Trim()).FirstOrDefault() is not { } first) yield break;
        first.Glyph = null;
        first.IconPath = app.Path;
        first.Right = who;
        yield return (840, first);
    }
}
