using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Winnow;

/// What each result is, at the right, and where it belongs, after its name. All of that is decided here, so the same thing never goes by two names.
sealed partial class Launcher
{
    const string OfWindows = "Windows settings";

    void Classify(Item i)
    {
        if (i.Kind != "" || i.Run == null || i.Big || i.Sides != null) return;
        bool control = i.Switch != null || i.Options.Length > 1 || i.Level != null; // there's no room for a word beside those
        string was = i.Right;

        if (IsFallback(i))
        {
            i.Kind = i.Key switch { "web" => "Web search", "fall:local" => "AI", "fall:todoist" => "Command", _ => i.Key.StartsWith("fall:s:") ? "Site search" : "AI" };
            if (i.By == "") i.By = i.Key == "web" ? Array.Find(Engines, e => e.url == cfg.WebSearch).name ?? "" : was;
            i.Right = "";
        }
        else if (i.Pref)
        {
            if (i.By == "") i.By = "Winnow settings"; else if (!control) i.Kind = "Winnow settings";
        }
        else if (i.CanOf != null || i.Key.StartsWith("c:") || i.Key == Options)
        {
            string group = i.CanOf?.Group ?? (i.Key == Options || i.Title == "Quit Winnow" ? "Winnow" : "This PC"), alias = i.CanOf is { } c ? WayOf(c)?.Short ?? "" : "";
            if (i.By == "" || i.By == alias) i.By = string.Join(", ", new[] { i.Title.EndsWith(group) ? "" : group, alias }.Where(t => t != ""));
            if (was == group || Tells(i)) i.Right = "";
            if (!control) i.Kind = "Command";
        }
        else if (i.AppId != null)
        {
            if (i.By == "" && i.AppId.StartsWith(Steam.Run)) i.By = "Steam";
            (i.Kind, i.Right) = (IsGame(i.AppId) ? "Game" : "Application", "");
        }
        else if (i.Key.StartsWith("gone:")) i.Kind = "Application";
        else if (i.Key.StartsWith("w:"))
        {
            (i.Kind, i.Right) = ("Window", "");
            if (i.By == "" && was != "Window" && !i.Title.Contains(was, StringComparison.OrdinalIgnoreCase)) i.By = was;
        }
        else if (i.Key.StartsWith("tab:")) (i.Kind, i.By, i.Right) = ("Tab", was, "");
        else if (i.Key.StartsWith("bm:")) (i.Kind, i.Right) = ("Bookmark", "");
        else if (i.Key.StartsWith("s:"))
        {
            (i.Kind, i.Right) = (OfWindows, "");
            if (i.By == "" && Section(i.Key[2..^Math.Min(i.Title.Length, i.Key.Length - 2)]) is var part && part != i.Title) i.By = part;
        }
        else if (i.Key.StartsWith("deep:"))
            (i.Kind, i.Right) = (Array.Find(Search.Deep, d => d.name == i.Title).run is { } run && run.StartsWith("control.exe") ? "Control Panel" : "Windows tool", "");
        else if (i.FilePath is { } path)
        {
            if (i.By == "") i.By = Near(Path.GetDirectoryName(path) ?? "");
            (i.Kind, i.Right) = (i.Found ? "" : i.Folder ? "Folder" : "File", "");
        }
        else if (i.SceneOf != null) (i.Kind, i.Right) = ("Scene", "");
        else if (i.Key.StartsWith("link:"))
        {
            string link = cfg.Shortcuts.FirstOrDefault(s => "link:" + s.Word == i.Key)?.Link ?? "";
            i.Kind = Own.Kind(link) != "web" ? "Your command" : link.Contains("%s") ? "Site search" : "Link";
            if (!i.Keys) i.Right = "";
        }
        else if (i.Key.StartsWith("snip:")) (i.Kind, i.By, i.Right) = ("Snippet", was, "");
        else if (i.Key.StartsWith("note:")) i.Kind = "Note";
        else if (i.ClipOf != null) i.Kind = "Copied";
        else if (i.Key == "goto") i.Kind = "Website";
        else if (i.Key.StartsWith("asker:")) (i.Kind, i.By, i.Right) = ("AI", was, "");
        else if (i.OutputId != null) { if (!control) (i.Kind, i.Right) = ("Sound output", ""); }
        else if (devices.Any(d => d.Name == i.Key && d.Name == i.Title)) i.Kind = "Device";
        else if (i.By == "Tray icon") (i.Kind, i.By, i.Right) = ("Tray icon", was, "");
        else if (was == OnThisPc) (i.Kind, i.Right) = (i.Key.StartsWith("translate") ? "Translation" : "AI", "");
        else if (control) { }
        else if (was == "In your browser") (i.Kind, i.Right) = ("Website", "");
        else if (i.Key.StartsWith("deed:") || i.Key == "set")
        {
            i.Kind = i.Key != "set" && i.Verb == "Search" ? "Site search" : "Command";
            if (i.By == "") i.By = was == "Winnow" ? "" : was;
            i.Right = "";
        }
        else if (was == "" || Tells(i)) (i.Kind, i.Right) = (i.Verb == "Copy" ? "Answer" : "Command", "");
    }

    /// Words at the right that explain it, rather than say how it is now. What it is says enough in a list of results.
    static bool Tells(Item i) => i.Key is SystemPage or AllCommands or BackupPage or CommandTable or ExtensionsPage or AddFeed or AddLink or SaveScene || i.Right.StartsWith(OnThisPc);

    static bool IsGame(string id) => id.StartsWith(Steam.Run) || Shell.Games.Contains(id);

    static readonly string me = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    /// A folder, with yours written short.
    static string Near(string dir) => me != "" && (dir.Equals(me, StringComparison.OrdinalIgnoreCase) || dir.StartsWith(me + "\\", StringComparison.OrdinalIgnoreCase)) ? "~" + dir[me.Length..] : dir;

    /// Which part of Windows' settings a page is in.
    internal static string Section(string uri)
    {
        string first = uri.Split('-')[0];
        return first switch
        {
            "" => "",
            "bluetooth" or "printers" or "mousetouchpad" or "typing" or "camera" or "autoplay" or "devices" or "pen" or "usb" => "Bluetooth & devices",
            "network" or "proxy" => "Network & internet",
            "personalization" or "colors" or "lockscreen" or "themes" or "fonts" or "taskbar" => "Personalization",
            "appsfeatures" or "defaultapps" or "startupapps" => "Apps",
            "yourinfo" or "signinoptions" or "emailandaccounts" or "otherusers" or "workplace" or "backup" => "Accounts",
            "dateandtime" or "regionlanguage" or "regionformatting" or "speech" => "Time & language",
            "gaming" => "Gaming",
            "easeofaccess" => "Accessibility",
            "privacy" or "windowsdefender" or "findmydevice" or "deviceencryption" => "Privacy & security",
            "windowsupdate" => "Windows Update",
            _ => "System"
        };
    }
}
