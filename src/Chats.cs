using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace Winnow;

/// One question and its answer, as much as it takes to go on with it later.
sealed class Said
{
    public string Shown { get; set; } = "";
    public string Asks { get; set; } = "";
    public string Answer { get; set; } = "";
    public string Told { get; set; } = "";
    public string Model { get; set; } = "";
    public string Job { get; set; } = "";
    public string Text { get; set; } = "";
    public double Heat { get; set; } = 0.5;
    public bool Rich { get; set; }
}

sealed class KeptChat
{
    public string Id { get; set; } = "";
    public DateTime At { get; set; }
    public List<Said> Turns { get; set; } = [];
    public string Title => Turns.Count == 0 ? "" : Turns[0].Shown;
}

/// What you asked the AI, if you want that kept. Encrypted for your Windows account, in one file on this PC.
static class Chats
{
    public const int Most = 500, TextMost = 60_000;
    public static string FilePath => Path.Combine(Config.Folder, "chats.dat");

    public static bool Any => all != null ? all.Count > 0 : File.Exists(FilePath);

    static List<KeptChat>? all;
    /// Newest first.
    public static List<KeptChat> All => all ??= Load();

    static List<KeptChat> Load()
    {
        try { if (File.Exists(FilePath)) return [.. (JsonSerializer.Deserialize<List<KeptChat>>(ProtectedData.Unprotect(File.ReadAllBytes(FilePath), null, DataProtectionScope.CurrentUser)) ?? []).Where(c => c.Turns.Count > 0).OrderByDescending(c => c.At)]; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or JsonException)
        {
            Log.Write("chats", ex);
            try { File.Copy(FilePath, FilePath + ".old", true); } catch (Exception no) when (no is IOException or UnauthorizedAccessException) { } // in case it can still be read some day
        }
        return [];
    }

    static bool Save()
    {
        try
        {
            if (All.Count == 0) { File.Delete(FilePath); File.Delete(FilePath + ".old"); return true; }
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllBytes(FilePath + ".tmp", ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(All), null, DataProtectionScope.CurrentUser));
            File.Move(FilePath + ".tmp", FilePath, true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException) { Log.Write("chats", ex); return false; }
    }

    public static void Keep(string id, List<Said> turns)
    {
        All.RemoveAll(c => c.Id == id);
        All.Insert(0, new() { Id = id, At = DateTime.Now, Turns = turns });
        if (All.Count > Most) All.RemoveRange(Most, All.Count - Most);
        Save();
    }

    public static bool Remove(KeptChat c) { All.Remove(c); return Save(); }
    public static bool Clear() { All.Clear(); return Save(); }
}
