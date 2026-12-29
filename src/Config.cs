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
    public bool Dim { get; set; } = true;
    public bool Slim { get; set; }
    public int? DimLevel { get; set; }               // 0 off, 1 light, 2 medium, 3 strong
    public int Size { get; set; } = 1;               // 0 small, 1 normal, 2 large
    public int Rows { get; set; } = 1;               // 0 tight, 1 normal, 2 roomy
    public bool WindowsFont { get; set; }
    public bool Centered { get; set; }
    public bool MainMonitor { get; set; }
    public bool InGames { get; set; }
    public bool StartIcon { get; set; }              // and put Winnow's icon on its button
    public bool TakeStart { get; set; }              // open instead of Start, however Start was opened
    public bool BatteryAlerts { get; set; } = true;
    public bool AutoCheck { get; set; } = true;
    public bool ShowMusic { get; set; } = true;
    public bool ShowRecent { get; set; }
    public bool ShowSound { get; set; } = true;
    public bool ShowDisplay { get; set; } = true;
    public bool ShowAllApps { get; set; } = true;
    public bool ShowDevices { get; set; } = true;
    public bool FindFiles { get; set; } = true;
    public bool FindSettings { get; set; } = true;
    public bool SteamGames { get; set; } = true;
    public bool FindWindows { get; set; } = true;
    public bool KeepClips { get; set; } = true;
    public bool Animate { get; set; } = true;
    public int CoverColors { get; set; } // 0 the cover blurred, 1 a glow, 2 none
    public bool ScrollTitles { get; set; } = true;
    public List<Countdown> Timers { get; set; } = new();
    public Dictionary<string, string> OutputNames { get; set; } = new();
    public Dictionary<string, string> OutputIcons { get; set; } = new();
    public Dictionary<string, string> HiddenVolumes { get; set; } = new(); // program path, name

    int DimNow => DimLevel ?? (Dim ? 2 : 0);
    public int DimChoice() => Math.Clamp(DimNow, 0, 3);
    public double DimAmount() => new[] { 0, 0.07, 0.13, 0.28 }[DimChoice()];
    public double Zoom() => new[] { 0.88, 1, 1.15 }[Math.Clamp(Size, 0, 2)];
    public double RowHeight() => new[] { 33.0, 38, 44 }[Math.Clamp(Rows, 0, 2)];
    public bool? Welcomed { get; set; }              // has seen the line about what the Windows key does now
    public Dictionary<string, Habit> Habits { get; set; } = new(); // what was typed, and what was picked for it
    public DateTime UpdateCheck { get; set; }
    public string WebSearch { get; set; } = "https://www.google.com/search?q={0}";
    public string TodoistKey { get; set; } = "";     // encrypted for this Windows account
    public List<Shortcut> Shortcuts { get; set; } =
    [
        new() { Word = "yt", Name = "YouTube", Link = "https://www.youtube.com/results?search_query=%s" }, new() { Word = "maps", Name = "Google Maps", Link = "https://www.google.com/maps/search/%s" },
        new() { Word = "amz", Name = "Amazon", Link = "https://www.amazon.com/s?k=%s" }, new() { Word = "reddit", Name = "Reddit", Link = "https://www.reddit.com/search/?q=%s" },
        new() { Word = "gh", Name = "GitHub", Link = "https://github.com/search?q=%s" }, new() { Word = "wiki", Name = "Wikipedia", Link = "https://en.wikipedia.org/w/index.php?search=%s" }
    ];
    public List<Scene> Scenes { get; set; } = new();
    public string SceneOn { get; set; } = "";        // the one started last
    public Scene? SceneBack { get; set; }            // how things were before it
    public DateTime SceneAt { get; set; }
    public List<string>? Pins { get; set; }
    public Dictionary<string, int> Uses { get; set; } = new();

    public static Config Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var c = JsonSerializer.Deserialize<Config>(File.ReadAllText(FilePath)) ?? new();
                c.Welcomed ??= true; // someone who was here before that line existed
                return c;
            }
        }
        catch (Exception ex)
        {
            Log.Write("config unreadable, keeping a copy", ex);
            try { File.Copy(FilePath, FilePath + ".bad", true); } catch { }
        }
        // A fresh start follows Windows' own animation setting. After that it's up to the switches in Appearance.
        bool move = System.Windows.SystemParameters.ClientAreaAnimation;
        return new() { Animate = move, ScrollTitles = move };
    }

    /// Remembers that this was picked for what was typed. A different pick takes over only once it's been chosen as often.
    public void Learn(string typed, string pick)
    {
        if (!Habits.TryGetValue(typed, out var h)) Habits[typed] = new() { Pick = pick, Times = 1 };
        else if (h.Pick == pick) h.Times = Math.Min(8, h.Times + 1);
        else if (--h.Times <= 0) (h.Pick, h.Times) = (pick, 1);
        if (Habits.Count > 400) foreach (var old in new List<string>(Habits.Keys)) if (Habits.Count > 300 && Habits[old].Times < 2 && old != typed) Habits.Remove(old);
    }

    /// What this has led to at least twice.
    public string? Usual(string typed) => Habits.TryGetValue(typed, out var h) && h.Times >= 2 ? h.Pick : null;

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(tmp, FilePath, true);
        }
        catch (Exception ex) { Log.Write("save", ex); }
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
