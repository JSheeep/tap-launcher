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

    /// Everything that can be set, in the order it's shown, with other words people might type for it.
    List<(Item item, string words)> Preferences()
    {
        var res = new List<(Item, string)>();
        void Add(Item i, string words, string? heading = null) { i.Heading = heading; res.Add((i, words)); }

        Add(Choice("Bar layout", Glyphs.Bar, ["Two rows", "One line"], cfg.OneLine ? 1 : 0, i => cfg.OneLine = i == 1), "slim mode compact small minimal search pins", "Look");
        Add(Choice("Theme", Glyphs.Moon, ["Match Windows", "Light", "Dark"], Math.Max(0, Array.IndexOf(Themes, cfg.Theme)), i => { cfg.Theme = Themes[i]; ApplyTheme(); }), "appearance colors dark light");
        Add(Choice("Size", Glyphs.Letter, ["Small", "Normal", "Large"], Math.Clamp(cfg.Size, 0, 2), i => cfg.Size = i), "text font scale zoom bigger smaller");
        Add(Choice("Bar opens", Glyphs.Swap, ["From the middle", "Below the search box"], cfg.OpensDown ? 1 : 0, i => cfg.OpensDown = i == 1), "position center middle down grow");
        Add(Flip("Cover colors", Glyphs.Note, cfg.CoverColors < 2, v => cfg.CoverColors = v ? 0 : 2), "music album art background theme");

        Add(Choice("App icons", Glyphs.Tiles, ["The cover's color", "Light", "Dark", "Normal"], Math.Clamp(cfg.AppIcons, 0, 3), i => cfg.AppIcons = i), "flat style theme monochrome gray tint logos colors");

        Add(Flip("Start with Windows", Glyphs.Power, Config.StartsWithWindows, v => Config.StartsWithWindows = v), "startup autostart boot login launch", "Windows");
        Add(Flip("Replace the taskbar", Glyphs.Windows, cfg.AsTaskbar, v =>
        {
            cfg.AsTaskbar = v;
            if (v) { cfg.TaskbarHid = Taskbar.Tucked; Taskbar.Remove(); } else { Taskbar.Return(cfg.TaskbarHid); Tray.Stop(); }
        }), "hide auto-hide open windows tabs dock");
        if (!cfg.AsTaskbar) Add(Choice("Start button", Glyphs.Tiles, ["Opens Start", "Opens Winnow", "Opens Winnow, with its icon"], cfg.TakeStart ? cfg.StartIcon ? 2 : 1 : 0, i => (cfg.TakeStart, cfg.StartIcon) = (i > 0, i == 2)), "taskbar icon logo menu admin");
        Add(Choice("Win key in full-screen games", Glyphs.Pad, ["Left to Windows", "Opens Winnow"], cfg.InGames ? 1 : 0, i => cfg.InGames = i == 1), "windows gaming fullscreen");
        Add(Flip("Low battery alerts", Glyphs.Battery, cfg.BatteryAlerts, v => cfg.BatteryAlerts = v), "headset mouse controller notifications");

        (string name, Func<bool> on, Action<bool> set)[] home =
        [
            ("Music", () => cfg.ShowMusic, v => cfg.ShowMusic = v), ("Recent files", () => cfg.ShowRecent, v => cfg.ShowRecent = v), ("All apps", () => cfg.ShowAllApps, v => cfg.ShowAllApps = v), ("Sound", () => cfg.ShowSound, v => cfg.ShowSound = v),
            ("Display", () => cfg.ShowDisplay, v => cfg.ShowDisplay = v), ("Devices", () => cfg.ShowDevices, v => cfg.ShowDevices = v), ("Scenes", () => cfg.ShowScenes, v => cfg.ShowScenes = v), ("Shortcuts", () => cfg.ShowLinks, v => cfg.ShowLinks = v)
        ];
        int shown = home.Count(h => h.on());
        var many = Choice("What shows on Home", Glyphs.Rows, home.Select(h => h.name).ToArray(), -1, i => { home[i].set(!home[i].on()); });
        many.Many = true;
        many.Ticks = home.Select(h => h.on()).ToArray();
        many.Right = shown == home.Length ? "Everything" : shown == 0 ? "Only pinned apps" : $"{shown} of {home.Length}";
        Add(many, "list hide music recent files", "Home and search");
        Add(Choice("Web search", Glyphs.Web, Engines.Select(e => e.name).ToArray(), Array.FindIndex(Engines, e => e.url == cfg.WebSearch), i => cfg.WebSearch = Engines[i].url), "engine google duckduckgo bing brave startpage");
        Add(Flip("Keep clipboard history", Glyphs.Clip, cfg.KeepClips, v =>
        {
            cfg.KeepClips = v;
            if (v) Clips.AddClipboardFormatListener(hwnd); else { Clips.RemoveClipboardFormatListener(hwnd); Clips.All.Clear(); }
        }), "copy paste remember");
        return res;
    }

    IEnumerable<Item> OptionsPage()
    {
        foreach (var (item, _) in Preferences()) yield return item;
        yield return update is { } u
            ? new() { Key = "update", Gap = true, Title = "Update to " + u.Version, Glyph = Glyphs.Down, Right = updateState != "" ? updateState : ready ? "Downloaded" : "", Verb = ready ? "Restart" : "Install and restart", Run = updating ? null : () => { InstallUpdate(u); return false; } }
            : new() { Key = "update", Gap = true, Title = "Check for updates", Glyph = Glyphs.Down, Right = updateState != "" ? updateState : "Version " + Updates.Current, Verb = "Check", Run = () => { CheckForUpdate(); return false; } };
        yield return new()
        {
            Key = "more", Title = "More", Glyph = Glyphs.More, Verb = "Show", Run = () =>
            {
                ShowMenu(rows.First(r => r.Item.Key == "more").Box,
                [
                    new("Open on GitHub", () => { if (Shell.Open(Updates.Page)) Dismiss(false); }),
                    new("Open the settings folder", () => { Directory.CreateDirectory(Config.Folder); if (Shell.Open(Config.Folder)) Dismiss(false); }),
                    new("Forget what I pick most", () => { cfg.Uses.Clear(); cfg.Habits.Clear(); cfg.Save(); Say("Forgotten"); }, Confirm: "Press again to forget"),
                    new("Quit Winnow", () => Application.Current.Shutdown(), Gap: true)
                ], PlacementMode.Bottom);
                return false;
            }
        };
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
                if (!me!.Many) Render(false);
            },
            Run = () => { if (rows.FirstOrDefault(r => r.Item == me) is { } row) OptionMenu(row); return false; }
        };
        return me;
    }

    Item Flip(string name, string glyph, bool on, Action<bool> set) => new()
    {
        Key = name, Title = name, Glyph = glyph, Switch = on, Verb = on ? "Turn off" : "Turn on",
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
        ShowMenu(row.Pick ?? row.Box, item.Options.Select((o, i) => new Entry(o, () => item.Take!(i), item.Many ? item.Ticks[i] : i == item.At, Stays: item.Many)), row.Pick != null ? PlacementMode.Custom : PlacementMode.Bottom, item.Many ? () => Render(false) : null);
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
