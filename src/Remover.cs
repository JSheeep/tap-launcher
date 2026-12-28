using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Winnow;

/// Finds the uninstaller an app registered with Windows, the same one that Settings runs.
static class Remover
{
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
    static string Plain(string s) => new(s.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());

    /// Null unless it's certain which entry belongs to the app.
    public static string? Find(string name, string program)
    {
        string? byName = null;
        foreach (var (hive, view) in new[] { (RegistryHive.CurrentUser, RegistryView.Default), (RegistryHive.LocalMachine, RegistryView.Registry64), (RegistryHive.LocalMachine, RegistryView.Registry32) })
            try
            {
                using var root = RegistryKey.OpenBaseKey(hive, view);
                using var all = root.OpenSubKey(Key);
                if (all == null) continue;
                foreach (var sub in all.GetSubKeyNames())
                {
                    using var k = all.OpenSubKey(sub);
                    if (k?.GetValue("UninstallString") is not string command || command.Trim() == "" || k.GetValue("SystemComponent") is 1 || k.GetValue("ParentKeyName") is string) continue;
                    // An app that lives in the folder this entry installed.
                    string home = (k.GetValue("InstallLocation") as string ?? "").Trim('"', ' ').TrimEnd('\\');
                    if (program != "" && Specific(home) && program.StartsWith(home + "\\", StringComparison.OrdinalIgnoreCase)) return command;
                    string icon = Regex.Replace((k.GetValue("DisplayIcon") as string ?? "").Trim(), @",-?\d+$", "").Trim('"');
                    if (program != "" && icon.Equals(program, StringComparison.OrdinalIgnoreCase)) return command;
                    // "7-Zip 24.08 (x64)" is 7-Zip.
                    string title = Regex.Replace(k.GetValue("DisplayName") as string ?? "", @"\s+(version\s+)?v?\d+(\.\d+)+.*$|\s*\((x64|x86|64-bit|32-bit|user)[^)]*\)\s*$", "", RegexOptions.IgnoreCase);
                    if (Plain(title) != "" && Plain(title) == Plain(name)) byName ??= command;
                }
            }
            catch (Exception ex) { Log.Write("uninstall list", ex); }
        return byName;
    }

    /// Not a folder that many apps share.
    static bool Specific(string folder)
    {
        if (folder.Length < 5) return false;
        string[] shared = [Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Environment.GetFolderPath(Environment.SpecialFolder.Windows), Environment.GetFolderPath(Environment.SpecialFolder.System), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)];
        return !shared.Any(s => s.TrimEnd('\\').Equals(folder, StringComparison.OrdinalIgnoreCase));
    }

    /// Splits the registered command into a program and what to pass it. Paths with spaces often come without quotes.
    public static (string program, string args) Split(string command)
    {
        command = Environment.ExpandEnvironmentVariables(command.Trim());
        if (command.StartsWith('"') && command.IndexOf('"', 1) is > 0 and var end) return (command[1..end], command[(end + 1)..].Trim());
        var m = Regex.Match(command, @"^(.*?\.(?:exe|cmd|bat|msi))(?:\s+(.*))?$", RegexOptions.IgnoreCase);
        return m.Success ? (m.Groups[1].Value, m.Groups[2].Value.Trim()) : (command, "");
    }

    public static bool Run(string command)
    {
        var (program, args) = Split(command);
        // Some register their repair screen. The same tool removes with /X.
        if (Path.GetFileNameWithoutExtension(program).Equals("msiexec", StringComparison.OrdinalIgnoreCase)) args = Regex.Replace(args, @"^/I", "/X", RegexOptions.IgnoreCase);
        return Shell.Open(program, false, args);
    }
}
