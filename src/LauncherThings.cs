using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Winnow;

/// Files, scenes and links, pinned beside your apps, and a shortcut or a short name for any of those and for an app.
sealed partial class Launcher
{
    const string OfApp = "app:", OfFile = "file:", OfScene = "scene:", OfLink = "link:";
    /// Windows has apps whose names for itself begin the same way, like documents in the Start menu. Those are ordinary apps.
    internal static bool IsThing(string id) => id.StartsWith(OfFile) && !id.StartsWith("file://") || id.StartsWith(OfScene) || id.StartsWith(OfLink);

    static string FileName(string path) => Path.GetFileName(path.TrimEnd('\\')) is { Length: > 0 } n ? n : path;

    /// Its name and icon, or nothing when it isn't there right now.
    AppEntry? Thing(string id)
    {
        if (id.StartsWith(OfFile) && id[OfFile.Length..] is var f) return f.StartsWith(@"\\") || File.Exists(f) || Directory.Exists(f) ? new(id, FileName(f), f) : null;
        if (id.StartsWith(OfScene)) return Uses("scenes") && cfg.Scenes.Any(s => s.Name == id[OfScene.Length..]) ? new(id, id[OfScene.Length..], "") : null;
        return cfg.Shortcuts.FirstOrDefault(s => OfLink + s.Word == id) is { } l ? new(id, l.Name, "") : null;
    }

    Item? ThingItem(string id) =>
        id.StartsWith(OfApp) ? apps.FirstOrDefault(a => a.Id == id[OfApp.Length..]) is { } a ? AppItem(a) : null
        : Thing(id) is not { } t ? null : id.StartsWith(OfFile) ? FileItem(new(t.Name, t.Path, Directory.Exists(t.Path)))
        : id.StartsWith(OfScene) ? SceneItem(cfg.Scenes.First(s => s.Name == id[OfScene.Length..])) : ShortcutItem(cfg.Shortcuts.First(s => OfLink + s.Word == id));

    Item? PinnedThing(string id)
    {
        if (ThingItem(id) is not { } i) return null;
        string glyph = i.Glyph ?? Glyphs.File;
        (i.Key, i.AppId, i.Learn, i.Right, i.By, i.Keys, i.Chips) = (id, id, null, "", "", false, false);
        if (i.IconPath == null) i.Picture = () => Draw(glyph, 21, "Text");
        return i;
    }

    /// What it's called in the list of pins. Null for a row that can't be pinned, like an answer.
    string? PinOf(Item i) => i.CanOf is { } c ? "can:" + c.Title : i.AppId ?? i.AppOf?.Invoke()?.Id ?? (i.SceneOf is { } s ? OfScene + s.Name : i.FilePath is { } f && !OfShots ? OfFile + f : i.Key.StartsWith(OfLink) ? i.Key : null);

    void FlipPin(Item i)
    {
        if (PinOf(i) is not { } id) { Say("This can't be pinned"); return; }
        string name = i.AppId == null && i.AppOf?.Invoke() is { } a ? a.Name : i.Title;
        if (cfg.Pins?.Contains(id) == true) { Unpin(id); moved = true; Render(false); Say("Unpinned " + name); }
        else { moved = true; PinApp(id, name); }
    }

    /// What its shortcut and short name are kept under. Commands and links have their own.
    string? WayOf(Item i) => i.CanOf != null || i.Key.StartsWith(OfLink) ? null : PinOf(i) is not { } id ? null : IsThing(id) ? id : id.StartsWith("can:") ? null : OfApp + id;

    void MoreEntries(List<Entry> all, Item item)
    {
        var add = new List<Entry>();
        if (PinOf(item) is { } id && !all.Any(e => e.Text is "Pin" or "Unpin")) add.Add(new(cfg.Pins?.Contains(id) == true ? "Unpin" : "Pin", () => FlipPin(item), Key: "Ctrl P"));
        if (WayOf(item) is { } way)
        {
            var w = cfg.Ways.GetValueOrDefault(way);
            string name = ThingItem(way)?.Title ?? item.Title;
            // Said once, where it's useful, and never by itself.
            bool often = way.StartsWith(OfApp) && w is not { Keys: not 0 } && cfg.Uses.GetValueOrDefault(way[OfApp.Length..]) >= 25;
            add.Add(new(w is { Keys: not 0 } ? "Change the shortcut" : "Set a shortcut", () => BindTo(way, name), Key: w is { Keys: not 0 and var k } ? KeyName(k) : often ? "You open this a lot" : ""));
            add.Add(new(w is { Short.Length: > 0 } ? "Change the short name" : "Set a short name", () => NameTo(way, name), Key: w?.Short ?? ""));
        }
        if (add.Count == 0) return;
        int at = all.FindIndex(e => e.Text == "Delete" || e.Text.StartsWith("Uninstall"));
        if (at < 0) at = all.Count; else if (add.Count > 0) all[at] = all[at] with { Gap = true };
        all.InsertRange(at, add);
    }

    void BindTo(string way, string name)
    {
        binding = "can:" + way;
        StopKeys();
        moved = true;
        Render(false);
        Say(""); Announce($"Press the keys for {name}. Backspace for none, Escape to cancel");
    }

    void NameTo(string way, string name)
    {
        naming = (way, name, false);
        Go(ShortName);
        box.Text = cfg.Ways.GetValueOrDefault(way)?.Short ?? "";
        box.SelectAll();
    }

    string NameOfWay(string way) => way.StartsWith(OfApp) ? apps.FirstOrDefault(a => a.Id == way[OfApp.Length..])?.Name ?? "an app that's gone" : way.StartsWith(OfFile) ? FileName(way[OfFile.Length..]) : IsThing(way) ? way[(way.IndexOf(':') + 1)..] : way;

    /// Its shortcut was pressed somewhere. For an app that's in front already, that puts it away again.
    void PressThing(string way)
    {
        InBackground(() => OpenWindows.All(), all =>
        {
            windows = all;
            if (way.StartsWith(OfApp) && apps.FirstOrDefault(a => a.Id == way[OfApp.Length..]) is { } app)
            {
                var front = open ? before : Native.GetForegroundWindow();
                var mine = all.Where(w => OpenWindows.Belongs(w, app)).ToList();
                if (mine.Any(w => w.Handle == front)) { Dismiss(false); foreach (var w in mine.Where(w => w.Handle == front)) OpenWindows.Down(w.Handle); return; }
                Count(app.Id);
            }
            if (ThingItem(way) is not { Run: { } run } it) { CaughtTab.Show(NameOfWay(way) + " isn't there anymore", null, null); return; }
            if (it.SceneOf != null) { run(); if (open) Dismiss(false); else CaughtTab.Show(it.Title, null, null); return; }
            if (run()) Dismiss(false);
            else if (!open) CaughtTab.Show($"{it.Title} didn't open", null, null);
        });
    }

    /// A link or a scene has another name now, and keeps its pin and its shortcut.
    void Renamed(string from, string to)
    {
        if (from == to) return;
        for (int i = 0; i < (cfg.Pins?.Count ?? 0); i++) if (cfg.Pins![i] == from) cfg.Pins[i] = to;
        if (cfg.Ways.Remove(from, out var w)) cfg.Ways[to] = w;
    }

    // ---------- where else apps are ----------
    Item AppFolders() => new()
    {
        Key = "appfolders", Title = "Look for apps in", Opens = true, Glyph = Glyphs.Folder, Right = cfg.AppFolders.Count == 0 ? "Only the Start menu" : string.Join(", ", cfg.AppFolders), Verb = "Add a folder",
        More = [.. cfg.AppFolders.Select(f => ("Stop looking in " + f, (Action)(() => { cfg.AppFolders.Remove(f); cfg.Save(); LoadApps(); Render(false); })))],
        Run = () =>
        {
            var d = new Microsoft.Win32.OpenFolderDialog { Title = "A folder with apps in it" };
            if (Ask(() => d.ShowDialog(this) == true ? d.FolderName : null) is { } f) LookIn(f);
            return false;
        }
    };

    void LookIn(string folder)
    {
        if (!cfg.AppFolders.Contains(folder, StringComparer.OrdinalIgnoreCase)) cfg.AppFolders.Add(folder);
        cfg.Save();
        LoadApps();
        Render(false);
        Say("Its apps will be in the results in a moment");
    }

    /// "look for apps in D:\Tools"
    Item? AppsIn(string text)
    {
        if (System.Text.RegularExpressions.Regex.Match(text, @"^(?<s>stop )?(?:look|search|find|looking|searching)(?: for)? apps in (?<f>.+)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase) is not { Success: true } m) return null;
        string f = Environment.ExpandEnvironmentVariables(m.Groups["f"].Value.Trim().Trim('"')).TrimEnd('\\');
        if (f.EndsWith(':')) f += "\\";
        string? had = cfg.AppFolders.FirstOrDefault(x => x.Equals(f, StringComparison.OrdinalIgnoreCase));
        if (m.Groups["s"].Success || had != null)
            return had == null ? null : new() { Key = "appsin", Title = "Stop looking for apps in " + had, Glyph = Glyphs.Folder, Verb = "Stop", Run = () => { cfg.AppFolders.Remove(had); cfg.Save(); LoadApps(); return true; } };
        return Directory.Exists(f) ? new() { Key = "appsin", Title = "Look for apps in " + f, Glyph = Glyphs.Folder, Verb = "Add", Run = () => { LookIn(f); return false; } }
            : new() { Key = "appsin", Title = "Look for apps in a folder", Right = "Add where it is, like D:\\Tools", Glyph = Glyphs.Folder, Verb = "" };
    }
}
