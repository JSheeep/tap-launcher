using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace Winnow;

static class Log
{
    static readonly object gate = new();
    public static void Write(string where, Exception? ex = null)
    {
        try
        {
            lock (gate)
            {
                Directory.CreateDirectory(Config.Folder);
                string f = Path.Combine(Config.Folder, "log.txt");
                if (File.Exists(f) && new FileInfo(f).Length > 500_000) File.Delete(f);
                File.AppendAllText(f, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {where}  {ex}\r\n");
            }
        }
        catch { }
    }
}

sealed class Habit { public string Pick { get; set; } = ""; public int Times { get; set; } }

sealed class Config
{
    public static bool WasTap; // the settings were just brought over
    public static readonly string Folder = Home();

    /// Settings from when this was called Tap Launcher come along the first time.
    static string Home()
    {
        string all = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), here = Path.Combine(all, "Winnow"), old = Path.Combine(all, "Tap");
        try
        {
            if (!File.Exists(Path.Combine(here, "config.json")) && File.Exists(Path.Combine(old, "config.json")))
            {
                Directory.CreateDirectory(here);
                foreach (var f in Directory.GetFiles(old)) File.Copy(f, Path.Combine(here, Path.GetFileName(f)), true);
                WasTap = true;
                Directory.Delete(old, true);
            }
        }
        catch { } // whatever was copied is used, and the old folder stays
        return here;
    }

    static string FilePath => Path.Combine(Folder, "config.json");

    public string Theme { get; set; } = "windows"; // windows, light or dark
    public bool AsTaskbar { get; set; }              // open windows beside the pins, and Windows' taskbar tucked away
    public bool TaskbarHid { get; set; }             // it already did that by itself, so leave it like that afterwards
    public int AppIcons { get; set; }                // 3 as they are, anything else to match. 1 and 2 used to be always light and always dark
    [System.Text.Json.Serialization.JsonIgnore] public bool OwnIcons => AppIcons == 3;
    public bool OpensDown { get; set; }              // the search box stays put, instead of opening from the middle
    public int Size { get; set; } = 1;               // 0 small, 1 normal, 2 large
    public bool InGames { get; set; }
    public bool StartIcon { get; set; }              // and put Winnow's icon on its button
    public bool TakeStart { get; set; }              // open instead of Start, however Start was opened
    public bool BatteryAlerts { get; set; } = true;
    public bool ShowMusic { get; set; } = true;
    public int FileReach { get; set; } = 2;          // files in the results: 0 none, 1 only close matches, 2 balanced, 3 more
    public bool ShowRecent { get; set; }
    public bool Alerts { get; set; } = true;         // the little tab at the bottom of the screen when an app wants you
    public int News { get; set; }                    // notifications from other apps: 0 off, 1 on, 2 without what they say
    public int AlertTime { get; set; } = 6;          // seconds that notifications and apps that need you stay up. 0 is until you've looked
    public int Snooze { get; set; } = 5;             // minutes
    public bool OwnPopups { get; set; }              // and Windows doesn't show them as well
    public List<string> HidPopups { get; set; } = new(); // the apps whose popups Winnow turned off, to turn on again
    public int PictureKeys { get; set; }             // shortcuts that work anywhere: which of Ctrl, Alt, Shift and Win, and the key
    public int TextKeys { get; set; }
    public bool? ReadShots { get; set; }             // the words in screenshots, to find them by. Null until you've opened that page
    public bool DarkAtSunset { get; set; }           // and light again at sunrise, by the weather city
    public bool? SunLast { get; set; }               // how that left it, to know when you've changed it yourself
    public DateTime SunHold { get; set; }            // and until when it then stays like that
    public int VideoKeys { get; set; }
    public int SelectKeys { get; set; }
    public bool KeysGiven { get; set; }              // the ones it comes with have been set, so an empty one is empty on purpose
    public bool RecordSound { get; set; } = true;
    public bool ShowNew { get; set; }                // the newest download, in the bar
    public string PictureFolder { get; set; } = "";  // where screenshots and recordings go, when it isn't the usual place
    public string VideoFolder { get; set; } = "";
    public bool FoxTabs { get; set; } = true;        // Firefox, Zen and the like: from a file they keep, so it costs them nothing
    public bool FindTabs { get; set; }               // Chrome, Edge and the like: off, since they do more work once something reads their windows
    public bool AskForUpdates { get; set; }          // and never goes looking for them by itself
    public string UpdateTold { get; set; } = "";     // the version you were told about
    public bool TestVersions { get; set; }           // the ones that not everyone gets yet
    public bool FindBookmarks { get; set; } = true;
    public Dictionary<string, int> Signs { get; set; } = new(); // emoji, and how often each was used
    public bool KeepClips { get; set; } = true;
    public int ClipDays { get; set; }                // how long that stays. 0 is until Winnow quits
    public Dictionary<string, string> ClipSkip { get; set; } = new(); // programs it leaves out, and what they're called
    public int ClipKeys { get; set; }
    public City? City { get; set; }                  // for the weather
    public bool Follow { get; set; }                 // that city is wherever this PC is
    public bool? Celsius { get; set; }               // null is what's usual in this country
    public List<Snip> Snips { get; set; } = new();   // letters that turn into text
    public int CoverColors { get; set; } // 2 is off. 0 and 1 used to be different looks
    public List<Countdown> Timers { get; set; } = new();
    public Dictionary<string, string> OutputNames { get; set; } = new();
    public Dictionary<string, string> OutputIcons { get; set; } = new();
    public Dictionary<string, string> HiddenVolumes { get; set; } = new(); // program path, name

    /// Moves only if Windows itself does. That switch is under Accessibility, Visual effects.
    [System.Text.Json.Serialization.JsonIgnore] public bool Animate => System.Windows.SystemParameters.ClientAreaAnimation;
    public bool Details { get; set; } = true;  // the whole of the chosen row, beside the list
    public const double Dim = 0.13, RowHeight = 38;
    public double Zoom() => Math.Min(new[] { 0.88, 1, 1.15 }[Math.Clamp(Size, 0, 2)] * TextSize(), 1.8);

    /// How much bigger text should be everywhere, from Windows' accessibility settings. 1 is as usual.
    static double TextSize()
    {
        try { using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Accessibility"); return k?.GetValue("TextScaleFactor") is int p ? Math.Clamp(p, 100, 225) / 100.0 : 1; }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException) { return 1; }
    }
    public bool? Welcomed { get; set; }              // has seen the welcome
    public bool KeepMisses { get; set; }              // what nothing was found for, in a file on this PC
    public Dictionary<string, Habit> Habits { get; set; } = new(); // what was typed, and what was picked for it
    public string WebSearch { get; set; } = "https://www.google.com/search?q={0}";
    public List<string> Fallbacks { get; set; } = ["web", "claude", "chatgpt"]; // in order
    public Dictionary<string, string> AiSays { get; set; } = new(); // what you've changed in what the AI is told, for each of its commands
    public int AiLength { get; set; }                // short, normal or detailed
    public int AiFormat { get; set; } = 1;           // plain, with lists, or everything
    public string AiAbout { get; set; } = "";        // about you, and how to answer
    public string TodoistKey { get; set; } = "";     // encrypted for this Windows account
    public List<Shortcut> Shortcuts { get; set; } =
    [
        new() { Word = "yt", Name = "YouTube", Link = "https://www.youtube.com/results?search_query=%s" }, new() { Word = "maps", Name = "Google Maps", Link = "https://www.google.com/maps/search/%s" },
        new() { Word = "amz", Name = "Amazon", Link = "https://www.amazon.com/s?k=%s" }, new() { Word = "reddit", Name = "Reddit", Link = "https://www.reddit.com/search/?q=%s" },
        new() { Word = "gh", Name = "GitHub", Link = "https://github.com/search?q=%s" }, new() { Word = "wiki", Name = "Wikipedia", Link = "https://en.wikipedia.org/w/index.php?search=%s" }
    ];
    public Dictionary<string, Way> Ways { get; set; } = new(); // what you've set for Winnow's own commands
    public int ComeBack { get; set; } = 90;          // seconds in which what you were doing is still there. 0 is never
    public int? KeepPlace { get; set; }              // what that was before 0.62.1, when it was only for clicking away
    public int OpensOn { get; set; }                 // the screen with the mouse, with the window you're in, or the main one
    public bool? UseScenes { get; set; }             // null is when there are any
    public List<Scene> Scenes { get; set; } = new();
    public string SceneOn { get; set; } = "";        // the one started last
    public Scene? SceneBack { get; set; }            // how things were before it
    public DateTime SceneAt { get; set; }
    public List<string>? Pins { get; set; }
    public List<string> NetFolders { get; set; } = new(); // ones on other computers that you've been in
    public bool ShowHidden { get; set; }             // hidden files, while going through folders
    public List<string> AppFolders { get; set; } = new(); // where else there are apps, besides the Start menu
    public List<string> TrayPins { get; set; } = new(); // tray icons that are always beside the time, in order
    public List<string> TrayOrder { get; set; } = new(); // the rest of them, once you've put those in an order
    public List<Rule> Rules { get; set; } = new();   // things to do when something else happens
    public Dictionary<string, Lesson> Taught { get; set; } = new(); // words it didn't know, and what they mean
    public string TranslateTo { get; set; } = "es";  // what English goes to when you don't say
    public Dictionary<string, int> Uses { get; set; } = new();
    public Dictionary<string, DateTime> UsedAt { get; set; } = new(); // and when that was last
    public List<string> ExtensionsOff { get; set; } = ["rtss", "obs"]; // apps it could work with, but shouldn't, or not until you say so
    public List<Feed> Feeds { get; set; } = new();   // where the headlines come from
    public bool Overlay { get; set; }                // the frame rate over games
    public int OverlayCorner { get; set; }           // top left, top right, bottom left, bottom right
    public int OverlayKey { get; set; }              // expands it
    public bool OverlayWarns { get; set; } = true;
    public List<string> OverlayShows { get; set; } = new(); // on the slim bar, besides the frame rate
    public string Model { get; set; } = "";          // the AI on this PC
    public string ModelText { get; set; } = "";      // another one for work on text, if you chose that
    public List<string> AiMine { get; set; } = new(); // model files of your own
    public bool KeepChats { get; set; }              // what you asked the AI, encrypted

    public static Config Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var c = JsonSerializer.Deserialize<Config>(File.ReadAllText(FilePath)) ?? new();
                c.Welcomed ??= true; // someone who was here before there was one
                foreach (var (word, t) in c.Taught) // these used to be kept by themselves
                    if (c.Shortcuts.TrueForAll(s => s.Word != word)) c.Shortcuts.Add(new() { Word = word, Name = word, Link = Own.Say + t.Phrase, Pick = t.Pick, PickTitle = t.Title });
                c.Taught.Clear();
                if (c.KeepPlace == 0) c.ComeBack = 0; // it was off, and stays off
                c.KeepPlace = null;
                // What this page was called before.
                if (c.Ways.Remove("Automations", out var way)) c.Ways["Rules"] = way;
                for (int i = 0; i < (c.Pins?.Count ?? 0); i++) if (c.Pins![i] == "can:Automations") c.Pins[i] = "can:Rules";
                foreach (var h in c.Habits.Values) if (h.Pick is "Automations" or "can:Automations") h.Pick = h.Pick.Replace("Automations", "Rules");
                return c;
            }
        }
        catch (Exception ex)
        {
            Log.Write("config unreadable, keeping a copy", ex);
            try { File.Copy(FilePath, FilePath + ".bad", true); } catch { }
        }
        return new();
    }

    /// Remembers that this was picked for what was typed. A different pick takes over only once it's been chosen as often.
    public void Learn(string typed, string pick)
    {
        if (!Habits.TryGetValue(typed, out var h)) Habits[typed] = new() { Pick = pick, Times = 1 };
        else if (h.Pick == pick) h.Times = Math.Min(8, h.Times + 1);
        else if (--h.Times <= 0) (h.Pick, h.Times) = (pick, 1);
        if (Habits.Count > 400) foreach (var old in new List<string>(Habits.Keys)) if (Habits.Count > 300 && Habits[old].Times < 2 && old != typed) Habits.Remove(old);
    }

    public void Count(string app) { Uses[app] = Uses.GetValueOrDefault(app) + 1; UsedAt[app] = DateTime.Now; }

    /// How much using it a lot, and lately, counts. Something from long ago makes room for what you use these days.
    public int Often(string app) => Often(Uses.GetValueOrDefault(app), UsedAt.TryGetValue(app, out var at) ? (DateTime.Now - at).TotalDays : null);
    internal static int Often(int times, double? days) => times == 0 ? 0 : days is not { } d ? Math.Min(150, times * 15) : (int)(Math.Min(150, times * 15) * (0.3 + 0.7 * Math.Pow(0.5, Math.Max(0, d) / 21)) + 40 * Math.Pow(0.5, Math.Max(0, d)));

    /// What this has led to at least twice.
    public string? Usual(string typed) => Habits.TryGetValue(typed, out var h) && h.Times >= 2 ? h.Pick : null;

    /// Another setup has been put in place, and this one is only here until Winnow starts again.
    public static bool Closed;
    public void Save() { if (!Closed) try { Write(); } catch (Exception ex) { Log.Write("save", ex); } }

    internal void Write()
    {
        Directory.CreateDirectory(Folder);
        string tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, FilePath, true);
    }

    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public static bool StartsWithWindows
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(RunKey); return k?.GetValue("Winnow") != null; }
        set
        {
            using var k = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) k.SetValue("Winnow", $"\"{Environment.ProcessPath}\" --quiet");
            else k.DeleteValue("Winnow", false);
        }
    }

    /// After moving or reinstalling, point "start with Windows" at the copy that's running now.
    public static void RepairStartup()
    {
        using var k = Registry.CurrentUser.OpenSubKey(RunKey, true);
        if (k?.GetValue("Winnow") is string s && !s.Contains(Environment.ProcessPath ?? "?", StringComparison.OrdinalIgnoreCase)) StartsWithWindows = true;
    }

    const string Personalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    /// The taskbar has a theme of its own, which can differ from the one apps use.
    public static bool TaskbarIsDark { get { using var k = Registry.CurrentUser.OpenSubKey(Personalize); return k?.GetValue("SystemUsesLightTheme") is not int v || v == 0; } }

    public static bool WindowsIsDark
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(Personalize); return k?.GetValue("AppsUseLightTheme") is int v && v == 0; }
        set
        {
            using var k = Registry.CurrentUser.CreateSubKey(Personalize);
            k.SetValue("AppsUseLightTheme", value ? 0 : 1, RegistryValueKind.DWord);
            k.SetValue("SystemUsesLightTheme", value ? 0 : 1, RegistryValueKind.DWord);
            System.Threading.Tasks.Task.Run(() => Native.SendMessageTimeoutW(0xFFFF, 0x1A, 0, "ImmersiveColorSet", 2, 500, out _));
        }
    }
}
