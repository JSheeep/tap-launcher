using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;

namespace Winnow;

/// More that can be done with an app or a file, behind Ctrl+K.
sealed partial class Launcher
{
    const string NewWindow = "New window", Renew = "Restart it", ForceQuit = "Force quit", TerminalHere = "Open a terminal there";

    /// Ends it without asking, for an app that doesn't answer anymore.
    void EndApp(string name, List<OpenWindow> mine)
    {
        Say("Ending " + name);
        InBackground(() => OpenWindows.End(mine), ok =>
        {
            if (!ok && !Shell.Open(Environment.ProcessPath!, true, "--end " + string.Join(',', OpenWindows.Programs(mine)))) Say("Windows didn't allow that");
            else if (ok) Say($"{name} is closed");
            LoadState();
        });
    }

    /// Quits it the way its X does, so it can still ask about unsaved work, and opens it again once it's gone.
    void RenewApp(AppEntry app, List<OpenWindow> mine)
    {
        Dismiss(false);
        InBackground(() => OpenWindows.Quit(mine, h => Dispatcher.BeginInvoke(() => OpenWindows.Focus(h))), end =>
        {
            if (end == Ending.Gone) { if (!Shell.Open(app.Path)) CaughtTab.Show($"{app.Name} didn't open again", null, () => Shell.Open(app.Path)); }
            else CaughtTab.Show(end == Ending.Admin ? $"{app.Name} runs as administrator, so Winnow can't restart it" : $"{app.Name} is still open", null, null);
        });
    }

    void FileEntries(List<Entry> e, string f)
    {
        bool folder = Directory.Exists(f);
        if (!folder) e.Add(("Open with", false, () => { if (Shell.Open("rundll32.exe", false, "shell32.dll,OpenAs_RunDLL " + f)) Dismiss(false); else Say("Windows couldn't show its list of apps"); }));
        if (!folder) AiEntries(e, f);
        e.Add((TerminalHere, false, () => { if (Terminal(folder ? f : Path.GetDirectoryName(f) ?? f)) Dismiss(false); else Say("No terminal could be started"); }));
        e.Add(new(folder ? "Copy the folder" : "Copy the file", () =>
        {
            var d = new DataObject();
            d.SetFileDropList([f]);
            if (CopyData(d)) Say("Copied. Paste it in a folder or an app");
        }, Gap: true));
        e.Add(("Copy path", false, () => { if (Copy(f)) Say("Path copied"); }));
        e.Add(("Copy name", false, () => { if (Copy(Path.GetFileName(f.TrimEnd('\\')))) Say("Name copied"); }));
        if (Path.GetPathRoot(f) == f) return; // a whole drive
        e.Add(new("Delete", () =>
        {
            bool gone = Cleaning.ToBin(f);
            if (gone) { files.RemoveAll(x => x.Path == f); lately.RemoveAll(x => x.Path == f); sought.RemoveAll(x => x.Path == f); filesFound?.RemoveAll(x => x.file.Path == f); moved = true; Render(false); }
            Say(gone ? "It's in the Recycle Bin" : "Couldn't delete it. It may be open in an app");
        }, Confirm: "Press again to delete", Gap: true));
    }

    /// Windows Terminal when it's there, and PowerShell otherwise.
    static bool Terminal(string dir) => Shell.Open("wt.exe", false, $"-d \"{dir.TrimEnd('\\')}\"", dir) || Shell.Open("powershell.exe", false, "-NoExit", dir);

    static string Copied() { try { return Clipboard.ContainsText() ? Clipboard.GetText() : ""; } catch (COMException) { return ""; } }

    /// One that's picked here, filled in the same as when its letters are typed.
    void PasteSnip(Snip s)
    {
        Dismiss(true);
        string text = Typist.Fill(s.Text, DateTime.Now);
        Motion.Soon(() => PasteOver(text), 140);
    }
}
