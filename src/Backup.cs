using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Winnow;

/// Your setup in one readable file, for another PC or after reinstalling Windows.
sealed class Backup
{
    public string Winnow { get; set; } = ""; // the version that made it. Also how a file is recognized
    public DateTime Made { get; set; }
    public bool StartsWithWindows { get; set; }
    public Config? Settings { get; set; }
    public List<string>? Notes { get; set; }

    static readonly JsonSerializerOptions neat = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    static string Old => Path.Combine(Config.Folder, "config.before.json");
    static string OldNotes => Path.Combine(Config.Folder, "notes.before.txt");
    static string Now => Path.Combine(Config.Folder, "config.json");

    static Config Copy(Config c) => JsonSerializer.Deserialize<Config>(JsonSerializer.Serialize(c))!;

    /// Leaves out what only means something on this PC, right now, and the one thing that's a secret.
    public static string Make(Config cfg, bool startup, IEnumerable<string>? notes)
    {
        var c = Copy(cfg);
        c.TodoistKey = "";
        c.HidPopups.Clear();
        c.TaskbarHid = false;
        (c.SceneOn, c.SceneBack, c.SceneAt) = ("", null, default);
        c.Timers.RemoveAll(t => t.Every == "");
        return JsonSerializer.Serialize(new Backup { Winnow = Updates.Current.ToString(), Made = DateTime.Now, StartsWithWindows = startup, Settings = c, Notes = notes?.ToList() }, neat);
    }

    /// Null when it's some other file.
    public static Backup? Read(string text)
    {
        try { return JsonSerializer.Deserialize<Backup>(text) is { Winnow.Length: > 0, Settings: not null } b ? b : null; }
        catch (JsonException) { return null; }
    }

    /// Those settings, with what belongs to this PC as it is here.
    public Config For(Config here, bool tucked)
    {
        var c = Copy(Settings!);
        // Nothing in a file somebody edited may be missing altogether.
        c.Pins = c.Pins?.Where(p => p != null).ToList();
        (c.Shortcuts, c.Snips, c.Scenes, c.Rules, c.Timers, c.Fallbacks) = (Whole(c.Shortcuts), Whole(c.Snips), Whole(c.Scenes), Whole(c.Rules), Whole(c.Timers), Whole(c.Fallbacks));
        c.Shortcuts.RemoveAll(s => string.IsNullOrWhiteSpace(s.Word) || string.IsNullOrWhiteSpace(s.Link));
        c.Welcomed = true;
        c.TodoistKey = here.TodoistKey;
        c.Model = here.Model; // that's a download
        (c.Feeds, c.ExtensionsOff) = (Whole(c.Feeds), Whole(c.ExtensionsOff));
        c.Feeds.RemoveAll(f => string.IsNullOrWhiteSpace(f.Name) || !Feeds.Fine(f.Link));
        c.HidPopups = [];
        c.TaskbarHid = here.AsTaskbar ? here.TaskbarHid : tucked;
        (c.SceneOn, c.SceneBack, c.SceneAt) = (here.SceneOn, here.SceneBack, here.SceneAt);
        c.Timers = [.. here.Timers, .. c.Timers.Where(t => here.Timers.All(h => h.Every != t.Every || h.Name != t.Name || h.Does != t.Does))];
        if (c.PictureFolder != "" && !Directory.Exists(c.PictureFolder)) c.PictureFolder = here.PictureFolder;
        if (c.VideoFolder != "" && !Directory.Exists(c.VideoFolder)) c.VideoFolder = here.VideoFolder;
        foreach (var (id, name) in here.OutputNames) c.OutputNames.TryAdd(id, name);
        foreach (var (id, icon) in here.OutputIcons) c.OutputIcons.TryAdd(id, icon);
        return c;
    }

    static List<T> Whole<T>(List<T>? l) where T : class => (l ?? []).Where(x => x != null).ToList();

    /// "5 commands, 3 snippets and 8 pinned apps"
    public string Holds()
    {
        static string N(int n, string one, string many) => n == 0 ? "" : n + " " + (n == 1 ? one : many);
        var s = Settings!;
        var parts = new[] { N(s.Shortcuts?.Count(x => !x.Given) ?? 0, "command", "commands"), N(s.Snips?.Count ?? 0, "snippet", "snippets"), N(s.Scenes?.Count ?? 0, "scene", "scenes"), N(s.Rules?.Count ?? 0, "rule", "rules"), N(s.Pins?.Count ?? 0, "pinned app", "pinned apps"), N(Notes?.Count ?? 0, "note", "notes") }.Where(p => p != "").Prepend("settings").ToList();
        string all = parts.Count == 1 ? parts[0] : string.Join(", ", parts.SkipLast(1)) + " and " + parts[^1];
        return char.ToUpperInvariant(all[0]) + all[1..];
    }

    /// What it names that isn't on this PC: files of commands, and pinned apps.
    public List<string> Missing(ICollection<string> apps)
    {
        var res = (Settings!.Shortcuts ?? []).Where(s => s?.Link != null && Own.Kind(s.Link) == "file" && Own.File(s.Link) == null).Select(s => s.Name).ToList();
        int pins = apps.Count == 0 ? 0 : (Settings.Pins ?? []).Count(p => !apps.Contains(p) && !p.StartsWith("can:") && !p.StartsWith("file:") && !p.StartsWith("scene:") && !p.StartsWith("link:"));
        if (pins > 0) res.Add(pins == 1 ? "1 pinned app" : pins + " pinned apps");
        return res;
    }

    public static DateTime? Before => File.Exists(Old) ? File.GetLastWriteTime(Old) : null;

    /// Puts it in place, and keeps what was there. Nothing may save the old settings over it after this.
    public void Restore(Config here, bool tucked)
    {
        var c = For(here, tucked);
        here.Save();
        Config.Closed = true;
        try
        {
            File.Copy(Now, Old, true);
            File.SetLastWriteTime(Old, DateTime.Now);
            if (File.Exists(global::Winnow.Notes.FilePath)) File.Copy(global::Winnow.Notes.FilePath, OldNotes, true); else File.Delete(OldNotes);
            Config.Closed = false;
            c.Write();
            Config.Closed = true;
            if (Notes is { Count: > 0 }) AddNotes(Notes);
        }
        catch { Config.Closed = false; throw; }
    }

    /// Yours stay, and the ones you don't have yet come with them.
    static void AddNotes(List<string> more)
    {
        var have = File.Exists(global::Winnow.Notes.FilePath) ? File.ReadAllLines(global::Winnow.Notes.FilePath).ToList() : [];
        var known = global::Winnow.Notes.Blocks(have).Select(global::Winnow.Notes.Read).OfType<Note>().Select(n => n.Text).ToHashSet();
        var add = more.Where(l => l != null).Select(l => global::Winnow.Notes.Read(l)).OfType<Note>().Where(n => known.Add(n.Text)).Select(global::Winnow.Notes.Line).ToList();
        if (add.Count > 0) File.WriteAllLines(global::Winnow.Notes.FilePath, have.Concat(add));
    }

    /// The one before and the one now change places, so this can be undone as well.
    public static void Swap(Config here)
    {
        here.Save();
        Config.Closed = true;
        try
        {
            Trade(Now, Old);
            Trade(global::Winnow.Notes.FilePath, OldNotes);
        }
        catch { Config.Closed = false; throw; }
        static void Trade(string a, string b)
        {
            string tmp = a + ".swap";
            bool hadA = File.Exists(a), hadB = File.Exists(b);
            if (hadA) File.Move(a, tmp, true);
            if (hadB) File.Move(b, a, true);
            if (hadA) File.Move(tmp, b, true);
        }
    }
}
