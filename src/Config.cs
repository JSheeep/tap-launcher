using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace Tap;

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

sealed class Config
{
    public static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Tap");
    static string FilePath => Path.Combine(Folder, "config.json");

    public string Theme { get; set; } = "windows"; // windows, light or dark
    public bool Dim { get; set; } = true;
    public DateTime UpdateCheck { get; set; }
    public string WebSearch { get; set; } = "https://www.google.com/search?q={0}";
    public List<string>? Pins { get; set; }
    public Dictionary<string, int> Uses { get; set; } = new();

    public static Config Load()
    {
        try
        {
            if (File.Exists(FilePath)) return JsonSerializer.Deserialize<Config>(File.ReadAllText(FilePath)) ?? new();
        }
        catch (Exception ex)
        {
            Log.Write("config unreadable, keeping a copy", ex);
            try { File.Copy(FilePath, FilePath + ".bad", true); } catch { }
        }
        return new();
    }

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
        get { using var k = Registry.CurrentUser.OpenSubKey(RunKey); return k?.GetValue("Tap") != null; }
        set
        {
            using var k = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) k.SetValue("Tap", $"\"{Environment.ProcessPath}\" --quiet");
            else k.DeleteValue("Tap", false);
        }
    }

    /// After moving or reinstalling, point "start with Windows" at the copy that's running now.
    public static void RepairStartup()
    {
        using var k = Registry.CurrentUser.OpenSubKey(RunKey, true);
        if (k?.GetValue("Tap") is string s && !s.Contains(Environment.ProcessPath ?? "?", StringComparison.OrdinalIgnoreCase)) StartsWithWindows = true;
    }

    const string Personalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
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
