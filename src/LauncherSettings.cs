using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Winnow;

/// Settings: one page, and each one also turns up by itself in search.
sealed partial class Launcher
{
    static readonly string[] Themes = ["windows", "light", "dark"];
    static readonly (string name, string url)[] Engines =
    [
        ("Google", "https://www.google.com/search?q={0}"), ("DuckDuckGo", "https://duckduckgo.com/?q={0}"), ("Bing", "https://www.bing.com/search?q={0}"),
        ("Brave", "https://search.brave.com/search?q={0}"), ("Startpage", "https://www.startpage.com/do/search?q={0}")
    ];

    const string SunSet = "Dark mode at sunset";
    const string LookPage = "Look", YoursPage = "Yours", BarPage = "Bar", AlertsPage = "Alerts", SearchPage = "Search", CapturePage = "Capture", UpdatesPage = "Updates and backup";
    bool InSettings => view is Options or Fallbacks or Languages or RulesPage or ClipSkips or Snips or CityPage or BackupPage or OverlayPage or Sources or BrainPage;

    /// Everything that can be set, with other words people might type for it, and the page it's on.
    List<(Item item, string words, string page)> AllSettings()
    {
        var res = new List<(Item, string, string)>();
        string page = LookPage;
        void Add(Item i, string words, string note = "") { i.Note = note; res.Add((i, words, page)); }

        Add(Choice("Theme", Glyphs.Moon, ["Match Windows", "Light", "Dark"], Math.Max(0, Array.IndexOf(Themes, cfg.Theme)), i => { cfg.Theme = Themes[i]; ApplyTheme(); }), "appearance colors dark light");
        var sun = Flip(SunSet, Glyphs.Sun, cfg.DarkAtSunset, SunOn);
        sun.Right = SunSays();
        Add(sun, "dark mode night sunrise automatic schedule evening light theme", "For Windows and your apps, and light again at sunrise");
        Add(Choice("Size", Glyphs.Letter, ["Small", "Normal", "Large"], Math.Clamp(cfg.Size, 0, 2), i => cfg.Size = i), "text font scale zoom bigger smaller");
        Add(Flip("Show music", Glyphs.Note, cfg.ShowMusic, v => cfg.ShowMusic = v), "media song playing player controls bar home list hide spotify");

        if (cfg.ShowMusic) Add(Flip("Cover colors", Glyphs.Picture, cfg.CoverColors < 2, v => cfg.CoverColors = v ? 0 : 2), "music album art background theme", "The bar takes on the colors of what's playing");
        // What they match follows from the setting above: the cover while it colors the rest, and otherwise the theme.
        Add(Choice("App icons", Glyphs.Tiles, [cfg.ShowMusic && cfg.CoverColors < 2 ? "Match the cover" : "Match the theme", "Original"], cfg.OwnIcons ? 1 : 0, i => cfg.AppIcons = i * 3), "flat style theme monochrome gray tint logos colors light dark normal");

        page = BarPage;
        Add(Flip("Start with Windows", Glyphs.Power, Config.StartsWithWindows, v => Config.StartsWithWindows = v), "startup autostart boot login launch");
        Add(Flip("Replace the taskbar", Glyphs.Bar, cfg.AsTaskbar, SetTaskbar), "hide auto-hide open windows tabs dock", "Your open apps move into Winnow's bar");
        if (!cfg.AsTaskbar) Add(Choice("Start button", Glyphs.Tiles, ["Opens Start", "Opens Winnow", "Opens Winnow, with its icon"], cfg.TakeStart ? cfg.StartIcon ? 2 : 1 : 0, i => (cfg.TakeStart, cfg.StartIcon) = (i > 0, i == 2)), "taskbar icon logo menu admin");
        Add(Choice("Win key in full-screen games", Glyphs.Pad, ["Left to Windows", "Opens Winnow"], cfg.InGames ? 1 : 0, i => cfg.InGames = i == 1), "windows gaming fullscreen");
        Add(Choice("When the list opens", Glyphs.Swap, ["Grow both ways", "Grow downward"], cfg.OpensDown ? 1 : 0, i => cfg.OpensDown = i == 1), "bar position center middle down");
        int[] stay = [0, 20, 90, 300];
        Add(Choice("Come back to where you were", Glyphs.Again, ["Off", "Within 20 seconds", "Within 90 seconds", "Within 5 minutes"], Math.Max(0, Array.IndexOf(stay, cfg.ComeBack)), i => cfg.ComeBack = stay[i]), "keep my place search clicked away escape esc win remember position reset reopen last return", "The same page and text");
        Add(Choice("Open on", Glyphs.Screen, ["The screen with the mouse", "The screen with the window you're in", "The main screen"], Math.Clamp(cfg.OpensOn, 0, 2), i => cfg.OpensOn = i), "monitor display which second multiple");
        Add(Flip("Show recent files", Glyphs.File, cfg.ShowRecent, v => cfg.ShowRecent = v), "documents home list hide");
        Add(Flip("Show new downloads", Glyphs.Down, cfg.ShowNew, v => { cfg.ShowNew = v; if (!v) freshPath = ""; WatchDownloads(); }), "file recent bar drag newest", "The newest one sits by the clock, ready to drag");

        page = AlertsPage;
        Add(Flip("Alert when an app needs you", Glyphs.Chat, cfg.Alerts, v => cfg.Alerts = v), "flash attention message notification notify popup bottom orange tab wants bother warnings", "Instead of flashing on the taskbar");
        Add(Choice("Show notifications", Glyphs.Bell, ["Off", "On", "On, without the text"], cfg.News, i => { cfg.News = i; FollowToasts(true); }), "notification notify toast message popup alerts bottom private hide text discord mail");
        if (cfg.News > 0) Add(Flip("Hide Windows' own popups", Glyphs.Cross, cfg.OwnPopups, v => { cfg.OwnPopups = v; if (v) HidePopups(); else LendPopups(); }), "notification banners toast twice double corner", "So nothing shows up twice");
        int[] stays = [3, 6, 10, 20, 0];
        if (cfg.News > 0 || cfg.Alerts) Add(Choice("Alerts stay for", Glyphs.Clock, ["3 seconds", "6 seconds", "10 seconds", "20 seconds", "Until I look"], Array.IndexOf(stays, cfg.AlertTime), i => WantsTab.Stay = cfg.AlertTime = stays[i]), "how long notification notifications attention duration time seconds bottom tab show up longer shorter");
        int[] snoozes = [1, 5, 10, 15, 30];
        Add(Choice("Snooze for", Glyphs.Clock, ["1 minute", "5 minutes", "10 minutes", "15 minutes", "30 minutes"], Math.Max(0, Array.IndexOf(snoozes, cfg.Snooze)), i => cfg.Snooze = snoozes[i]), "timer reminder alarm later again length minutes");
        Add(Flip("Alert when a battery is low", Glyphs.Battery, cfg.BatteryAlerts, v => cfg.BatteryAlerts = v), "headset mouse controller notifications warnings notify low");


        page = SearchPage;
        Add(new() { Key = Fallbacks, Title = Fallbacks, Glyph = Glyphs.Search, Right = string.Join(", ", ChosenFallbacks().Select(f => f.name)), Verb = "Open", Opens = true, Run = () => { Go(Fallbacks); return false; } }, "web search engine google duckduckgo bing brave startpage fallback commands ask claude chatgpt gpt perplexity gemini grok copilot ai question else");
        page = YoursPage;
        var sites = Page(Links, Glyphs.Link, "");
        sites.Right = string.Join(", ", cfg.Shortcuts.OrderBy(s => s.Given).Take(3).Select(s => s.Word)) + (cfg.Shortcuts.Count > 3 ? "…" : "");
        Add(sites, "shortcuts links quicklinks keywords websites site searches add own custom scripts", "Your own links, searches and scripts");
        Add(Page(Snips, Glyphs.Caret, cfg.Snips.Count > 0 ? cfg.Snips.Count.ToString() : ""), "text shortcuts expander expansion abbreviation typing", "A few letters that turn into a text");
        Add(ScenesRow(), "scenes modes window layouts routine hdr", "Screen, sound, apps and window layouts with one word");
        Add(Page(RulesPage, Glyphs.Bolt, cfg.Rules.Count > 0 ? cfg.Rules.Count.ToString() : ""), "rules automations when automatic", "Things that happen by themselves");
        page = SearchPage;
        int[] days = [-1, 0, 1, 7, 30];
        // What that lets go of is only gone once you close Winnow, so going past "Off" on the way to another one does no harm.
        Add(Choice("Keep what you copy", Glyphs.Clip, ["Off", "Until Winnow quits", "For a day", "For a week", "For a month"], cfg.KeepClips ? Array.IndexOf(days, cfg.ClipDays) : 0, i =>
        {
            bool was = cfg.KeepClips;
            (cfg.KeepClips, cfg.ClipDays) = (i > 0, Math.Max(0, days[i]));
            clipsSet = true;
            if (cfg.KeepClips && !was) Clips.AddClipboardFormatListener(hwnd); else if (!cfg.KeepClips) Clips.RemoveClipboardFormatListener(hwnd);
        }), "clipboard history paste copied remember save encrypted");
        if (cfg.KeepClips)
        {
            Add(Page(ClipSkips, Glyphs.Lock, cfg.ClipSkip.Count == 0 ? "Password managers" : string.Join(", ", cfg.ClipSkip.Values.Take(3))), "clipboard private exclude ignore apps password leave out");
            page = ""; // it has its place in the table, and is found by typing it
            Add(KeyRow(4, Glyphs.Clip), "hotkey keys paste win v");
            page = SearchPage;
        }
        Add(Choice("Files in results", Glyphs.File, ["Off", "Only close matches", "Balanced", "Show more"], Math.Clamp(cfg.FileReach, 0, 3), i => { cfg.FileReach = i; files = []; filesFor = ""; }), "file search sensitivity strict loose fuzzy folders documents fewer less more matches", "Find files always looks through everything");
        Add(Flip("Show hidden files", Glyphs.File, cfg.ShowHidden, v => cfg.ShowHidden = v), "invisible dot folders explorer walk browse", "While you go through folders with Tab");
        Add(AppFolders(), "programs portable folder exe where search start menu directory");
        Add(Page(CityPage, Weather.Glyph(2), cfg.City?.Name ?? "Not set"), "weather forecast use my location where am i place zip gps");
        if (cfg.City != null) Add(Choice("Weather units", Weather.Glyph(0), ["Fahrenheit", "Celsius"], (cfg.Celsius ?? System.Globalization.RegionInfo.CurrentRegion.IsMetric) ? 1 : 0, i => cfg.Celsius = i == 1), "temperature degrees units forecast");
        Add(Flip("Find bookmarks", Glyphs.Marker, cfg.FindBookmarks, v => { cfg.FindBookmarks = v; bookmarksAt = -10_000_000; FindBookmarks(); }), "browser favorites chrome edge firefox zen search");
        Add(Flip("Find tabs in Zen and Firefox", Glyphs.Web, cfg.FoxTabs, v => (cfg.FoxTabs, tabsAsked, tabs) = (v, false, [])), "browser librewolf waterfox floorp search open", "Winnow reads the list your browser keeps on this PC");
        Add(Flip("Find tabs in Chrome and Edge", Glyphs.Web, cfg.FindTabs, v => (cfg.FindTabs, tabsAsked, tabs) = (v, false, [])), "browser brave vivaldi opera arc search open");


        page = ExtensionsPage;
        Add(LanguagesPage(), "translate translation languages spanish french german italian portuguese english language download offline español");

        page = CapturePage;
        Add(KeyRow(0, Glyphs.Camera), "capture hotkey keys snip print screen");
        Add(KeyRow(1, Glyphs.Scan), "capture hotkey keys ocr copy");
        Add(KeyRow(2, Glyphs.Film), "capture hotkey keys video recording");
        Add(KeyRow(3, Glyphs.Caret), "capture hotkey keys selection highlight ask claude");
        Add(FolderRow(false), "folder location where path pictures screenshot capture change");
        Add(FolderRow(true), "folder location where path videos recording capture change");
        Add(Flip("Find screenshots by their words", Glyphs.Scan, cfg.ReadShots == true, v => { cfg.ReadShots = v; if (v) { noReader = false; ReadShots(); } else System.Threading.Tasks.Task.Run(Shots.Forget); }), "ocr text search pictures read inside", "They're read on this PC, when it isn't busy");
        Add(Flip("Record sound", Glyphs.Speaker, cfg.RecordSound, v => cfg.RecordSound = v), "video recording audio");
        
        page = UpdatesPage;
        Add(Choice("Updates", Glyphs.Down, ["Download by themselves", "Only when I check"], cfg.AskForUpdates ? 1 : 0, i => cfg.AskForUpdates = i == 1), "automatic update check download online internet github off");
        Add(Flip("Get test versions", Glyphs.Tool, cfg.TestVersions, SetTests), "beta preview early updates pre-release", "New things first, and now and then a rough edge");
        Add(Flip("Keep a list of what isn't understood", Glyphs.File, cfg.KeepMisses, v => { cfg.KeepMisses = v; Say(v ? "Only on this PC. Type “not understood” to see it" : "Nothing new is added. The list stays until you clear it"); }), "misses missed unknown improve learn sentences private", "Only on this PC. Type “not understood” to see it");
        return res;
    }

    IEnumerable<(Item item, string words)> Preferences() => AllSettings().Where(s => s.item.Key is not (Links or Snips or Scenes or RulesPage or OverlayPage or ExtensionsPage or BrainPage or Sources)).Select(s => (s.item, s.words)); // that page is already found by itself

    IEnumerable<Item> SettingsOn(string page) => AllSettings().Where(s => s.page == page).Select(s => s.item);

    Item UpdateItem() => update is { } u
        ? new() { Key = "update", Gap = true, Title = "Update to " + u.Version, Glyph = Glyphs.Down, Right = updateState != "" ? updateState : ready ? "Downloaded" : "", Verb = ready ? "Restart" : "Install and restart", Run = updating ? null : () => { InstallUpdate(u); return false; } }
        : new() { Key = "update", Gap = true, Title = "Check for updates", Glyph = Glyphs.Down, Right = updateState != "" ? updateState : "Version " + Updates.Current, Verb = "Check", Run = () => { CheckForUpdate(); return false; } };

    bool clipsSet;

    /// New versions come here first, a while before everyone gets them.
    void SetTests(bool on)
    {
        cfg.TestVersions = on;
        if (!updating) (update, ready) = (null, false); // it may be one that only the others get
        Say(on ? "You'll get new versions first" : "You'll get what everyone gets");
        CheckForUpdate();
    }

    /// A setting with a few choices. Enter lists them, Left and Right go through them.
    Item Choice(string name, string glyph, string[] options, int at, Action<int> set)
    {
        Item? me = null;
        me = new()
        {
            Key = name, Title = name, Glyph = glyph, Options = options, At = at, Right = at >= 0 && at < options.Length ? options[at] : "Custom", Verb = "Choose",
            Take = i =>
            {
                set(i);
                cfg.Save();
                ApplyLayout();
                moved = true;
                Render(false);
            },
            Run = () => { if (rows.FirstOrDefault(r => r.Item == me) is { } row) OptionMenu(row); return false; }
        };
        return me;
    }

    Item Flip(string name, string glyph, bool on, Action<bool> set) => new()
    {
        Key = name, Title = name, Glyph = glyph, Back = () => $"turn {(on ? "on" : "off")} {name.ToLowerInvariant()}", Switch = on, Verb = on ? "Turn off" : "Turn on",
        Run = () =>
        {
            set(!on);
            cfg.Save();
            ApplyLayout();
            moved = true;
            Render(false);
            return false;
        }
    };

    /// The choices of a row, under the value they change.
    void OptionMenu(Row row)
    {
        var item = row.Item;
        ShowMenu(row.Pick ?? row.Box, item.Options.Select((o, i) => new Entry(o, () => item.Take!(i), i == item.At)), row.Pick != null ? PlacementMode.Custom : PlacementMode.Bottom);
    }

    static Border SwitchFor(bool on)
    {
        var knob = new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(6), Margin = new Thickness(3, 0, 3, 0), HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        knob.SetResourceReference(Border.BackgroundProperty, on ? "Bg" : "Mut");
        var track = new Border { Width = 32, Height = 18, CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(on ? 0 : 1.5), Padding = new Thickness(0), Child = knob, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 2, 0) };
        if (on) track.SetResourceReference(Border.BackgroundProperty, "Text");
        track.SetResourceReference(Border.BorderBrushProperty, "Mut");
        return track;
    }
}
