using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using Microsoft.Win32;

namespace Winnow;

/// Taking your setup to another PC, or back.
sealed partial class Launcher
{
    const string BackupPage = "Back up and restore";
    bool withNotes;
    Backup? toRestore;

    IEnumerable<Item> BackupRows()
    {
        if (toRestore is { } b)
        {
            yield return new() { Key = "backup:holds", Title = b.Holds(), By = "", Right = "From " + b.Made.ToString("MMM d, yyyy"), Glyph = Glyphs.Disk, Wraps = true, Verb = "" };
            if (b.Missing(apps.Select(a => a.Id).ToHashSet()) is { Count: > 0 } gone)
                yield return new() { Key = "backup:gone", Title = $"Not on this PC: {string.Join(", ", gone.Take(5))}{(gone.Count > 5 ? $" and {gone.Count - 5} more" : "")}. They come along, and work once you have them here.", Glyph = Glyphs.Info, Wraps = true, Verb = "" };
            yield return new() { Key = "backup:go", Title = "Use this setup", Right = "Winnow starts again", Glyph = Glyphs.Check, Gap = true, Verb = "Restore", Confirm = "Press Enter again to replace your settings", Run = () => { PutBack(() => b.Restore(cfg, Taskbar.Tucked), b.Settings!, b.StartsWithWindows); return false; } };
            yield return new() { Key = "backup:no", Title = "Cancel", Glyph = Glyphs.Cross, Verb = "Cancel", Run = () => { toRestore = null; Render(true); return false; } };
            yield break;
        }
        yield return new() { Key = "backup:save", Title = "Back up settings", Right = "To a file", Glyph = Glyphs.Disk, Verb = "Save", Run = () => { SaveBackup(); return false; } };
        yield return new() { Key = "backup:notes", Title = "Include my notes", Glyph = Glyphs.File, Switch = withNotes, Verb = withNotes ? "Leave out" : "Include", Run = () => { withNotes = !withNotes; moved = true; Render(false); return false; } };
        yield return new() { Key = "backup:load", Title = "Restore settings", Right = "From a file", Glyph = Glyphs.Up, Gap = true, Verb = "Choose", Run = () => { LoadBackup(); return false; } };
        if (Backup.Before is { } then)
            yield return new() { Key = "backup:undo", Title = "Go back to the setup before that", Right = "From " + then.ToString("MMM d, h:mm tt"), Glyph = Glyphs.Again, Verb = "Go back", Confirm = "Press Enter again to go back", Run = () => { PutBack(() => Backup.Swap(cfg), null, null); return false; } };
        yield return new() { Key = "backup:info", Title = "Anyone who opens the file can read what's in your commands, snippets and notes. What you copied and your Todoist key aren't in it.", Glyph = Glyphs.Info, Wraps = true, Gap = true, Verb = "" };
    }

    T? Ask<T>(Func<T?> dialog) where T : class
    {
        menuOpen = true; // the dialog comes to the front, which isn't you clicking away
        try { return dialog(); }
        finally
        {
            Activate();
            box.Focus();
            Motion.Soon(() => { menuOpen = false; if (open && !IsActive) Dismiss(false); }, 400); // Windows may give another window its turn first
        }
    }

    void SaveBackup()
    {
        var d = new SaveFileDialog { Title = "Where to keep your settings", FileName = "Winnow settings.json", Filter = "Winnow settings|*.json", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) };
        if (Ask(() => d.ShowDialog(this) == true ? d.FileName : null) is not { } to) return;
        try
        {
            File.WriteAllText(to, Backup.Make(cfg, Config.StartsWithWindows, withNotes && File.Exists(Notes.FilePath) ? File.ReadAllLines(Notes.FilePath).Where(l => l.Trim() != "") : null));
            Say("Saved as " + Path.GetFileName(to));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Write("backup", ex); Say("Winnow isn't allowed to save there"); }
    }

    void LoadBackup()
    {
        var d = new OpenFileDialog { Title = "Choose the file you saved", Filter = "Winnow settings|*.json", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) };
        if (Ask(() => d.ShowDialog(this) == true ? d.FileName : null) is not { } from) return;
        try { toRestore = new FileInfo(from).Length < 20_000_000 ? Backup.Read(File.ReadAllText(from)) : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Write("backup", ex); Say("Couldn't open that file"); return; }
        if (toRestore == null) { Say("That file isn't a Winnow backup"); return; }
        notice = "";
        Render(true);
        if (rows.FindIndex(r => r.Item.Key == "backup:go") is >= 0 and var go) Pick(go);
    }

    /// Everything is read again by starting over, which is surer than changing it all while it runs.
    void PutBack(Action change, Config? to, bool? startup)
    {
        LendPopups();
        try { change(); }
        catch (Exception ex) { Log.Write("restore", ex); Say("Couldn't restore that. Nothing changed"); return; }
        // A taskbar that was replaced here, and isn't in the other setup.
        if (cfg.AsTaskbar && (to ?? Config.Load()) is { AsTaskbar: false }) { Taskbar.Return(cfg.TaskbarHid); Tray.Stop(); Keeper.Stop(); }
        if (startup is { } on && on != Config.StartsWithWindows) try { Config.StartsWithWindows = on; } catch (Exception ex) { Log.Write("startup entry", ex); }
        Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, ArgumentList = { "--restarted", "--restored" } })?.Dispose();
        Application.Current.Shutdown();
    }

    public void Restored()
    {
        expanded = true;
        Render(true);
        Say("This is the other setup. Type restore to go back");
    }
}
