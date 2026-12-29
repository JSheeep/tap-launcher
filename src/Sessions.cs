using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Winnow;

/// The open tabs as Firefox and its relatives write them down, a few seconds behind. Unlike their windows, that has the ones
/// in closed folders and groups, and the addresses. Only read, and kept in memory only while Winnow is open.
static class Sessions
{
    /// Label is what the browser shows, which someone may have renamed it to. Away: in another space than the one that's showing, or was a few seconds ago.
    public sealed record Page(string Label, string Title, string Url, string Folder = "", string Space = "", bool Away = false);

    public static string? Folder(string app)
    {
        string? at = Path.GetFileNameWithoutExtension(app).ToLowerInvariant() switch { "zen" => "zen", "firefox" => @"Mozilla\Firefox", "librewolf" => "LibreWolf", "waterfox" => "Waterfox", "floorp" => "Floorp", _ => null };
        return at == null ? null : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), at, "Profiles");
    }

    public static List<Page> Of(string app)
    {
        if (Folder(app) is not { } dir || !Directory.Exists(dir)) return [];
        // The profile that's in use is the one that was written to last.
        var file = Directory.EnumerateDirectories(dir).Select(d => new FileInfo(Path.Combine(d, "sessionstore-backups", "recovery.jsonlz4"))).Where(f => f.Exists).MaxBy(f => f.LastWriteTimeUtc);
        if (file is not { Length: < 64 << 20 }) return [];
        using var s = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var packed = new byte[s.Length];
        s.ReadExactly(packed);
        return Read(Unpack(packed));
    }

    internal static List<Page> Read(ReadOnlyMemory<byte> json)
    {
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 512 });
        var res = new List<Page>();
        if (!doc.RootElement.TryGetProperty("windows", out var windows)) return res;
        static string? Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString()?.Trim() is { Length: > 0 } s ? s : null;
        static Dictionary<string, string> Names(JsonElement w, string list, string id)
        {
            var names = new Dictionary<string, string>();
            if (w.TryGetProperty(list, out var all) && all.ValueKind == JsonValueKind.Array)
                foreach (var x in all.EnumerateArray()) if (Str(x, id) is { } key && Str(x, "name") is { } name) names[key] = name;
            return names;
        }
        foreach (var w in windows.EnumerateArray())
            if (w.TryGetProperty("tabs", out var tabs))
            {
                var folders = Names(w, "groups", "id");
                var spaces = Names(w, "spaces", "uuid");
                string? showing = Str(w, "activeZenSpace");
                foreach (var t in tabs.EnumerateArray())
                {
                    if (!t.TryGetProperty("entries", out var all) || all.GetArrayLength() is var n && n == 0) continue;
                    int at = t.TryGetProperty("index", out var i) && i.TryGetInt32(out int x) ? Math.Clamp(x, 1, n) : n;
                    var e = all[at - 1];
                    if (Str(e, "url") is not { } url || !Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https")) continue;
                    string title = Str(e, "title") ?? u.Host;
                    string? space = Str(t, "zenWorkspace");
                    res.Add(new(Str(t, "zenStaticLabel") ?? title, title, url, Str(t, "groupId") is { } g ? folders.GetValueOrDefault(g, "") : "", space == null ? "" : spaces.GetValueOrDefault(space, ""), space != null && space != showing));
                }
            }
        return res.DistinctBy(p => (p.Label, p.Url)).ToList();
    }

    /// Mozilla's own wrapping around LZ4: eight letters, the size it will be, then one block.
    internal static byte[] Unpack(ReadOnlySpan<byte> d)
    {
        if (d.Length < 12 || !d[..8].SequenceEqual("mozLz40\0"u8)) throw new InvalidDataException("not a session");
        int size = BinaryPrimitives.ReadInt32LittleEndian(d[8..]);
        if (size is < 0 or > 256 << 20) throw new InvalidDataException("session size");
        var res = new byte[size];
        int i = 12, o = 0;
        while (i < d.Length)
        {
            int token = d[i++], n = token >> 4;
            if (n == 15) for (int b = 255; b == 255; n += b) b = d[i++];
            d.Slice(i, n).CopyTo(res.AsSpan(o));
            i += n;
            o += n;
            if (i >= d.Length) break; // the last one has no copy after it
            int back = d[i] | d[i + 1] << 8;
            i += 2;
            n = token & 15;
            if (n == 15) for (int b = 255; b == 255; n += b) b = d[i++];
            n += 4;
            if (back == 0 || back > o || o + n > size) throw new InvalidDataException("session copy");
            for (; n > 0; n--, o++) res[o] = res[o - back]; // one at a time: it may run into itself
        }
        return o == size ? res : throw new InvalidDataException("session end");
    }
}
