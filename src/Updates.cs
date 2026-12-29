using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;

namespace Winnow;

record Release(Version Version, string Url, string? Sha256, long Size, System.Collections.Generic.List<(string text, string? tryIt)> Notes);

/// Looks for newer releases on GitHub, downloads them, and installs one when asked.
static class Updates
{
    // The project's name on GitHub, newest first. GitHub sends the old one on to the new one once it's renamed.
    static readonly string[] names = ["winnow", "tap-launcher"];
    public const string Page = "https://github.com/JSheeep/winnow";
    const string Installer = "WinnowSetup.exe";

    public static Version Current
    {
        get { var v = typeof(Updates).Assembly.GetName().Version ?? new(0, 0, 0); return new(v.Major, v.Minor, Math.Max(0, v.Build)); }
    }

    static HttpClient Client()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Winnow/" + Current);
        return c;
    }

    /// The newest release, or null when this is already the newest. Throws when GitHub can't be reached.
    public static async Task<Release?> Check(bool tests) => await Newest(tests) is { } r && r.Version > Current ? r : null;

    public static async Task<Release?> Newest(bool tests)
    {
        using var c = Client();
        c.Timeout = TimeSpan.FromSeconds(20);
        var res = await c.GetAsync($"https://api.github.com/repos/JSheeep/{names[0]}/releases{(tests ? "?per_page=15" : "/latest")}");
        for (int i = 1; i < names.Length && res.StatusCode == System.Net.HttpStatusCode.NotFound; i++)
        {
            res.Dispose();
            res = await c.GetAsync($"https://api.github.com/repos/JSheeep/{names[i]}/releases{(tests ? "?per_page=15" : "/latest")}");
        }
        using var _ = res;
        if (res.StatusCode == System.Net.HttpStatusCode.NotFound) return null; // nothing released yet
        res.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
        // Test versions are marked as pre-releases, and those are never "the latest". So with them, it's the newest of all.
        return tests ? doc.RootElement.EnumerateArray().Where(r => !r.GetProperty("draft").GetBoolean()).Select(Read).Where(r => r != null).MaxBy(r => r!.Version) : Read(doc.RootElement);
    }

    static Release? Read(JsonElement release)
    {
        if (!Version.TryParse(release.GetProperty("tag_name").GetString()?.TrimStart('v'), out var v)) return null;
        v = new(v.Major, v.Minor, Math.Max(0, v.Build));
        foreach (var a in release.GetProperty("assets").EnumerateArray())
        {
            if (a.GetProperty("name").GetString() != Installer) continue;
            string url = a.GetProperty("browser_download_url").GetString() ?? "";
            if (!names.Any(n => url.StartsWith($"https://github.com/JSheeep/{n}/releases/download/", StringComparison.OrdinalIgnoreCase))) return null;
            string? digest = a.TryGetProperty("digest", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() : null;
            return new(v, url, digest?.StartsWith("sha256:") == true ? digest[7..] : null, a.GetProperty("size").GetInt64(), Changes.Notes(release.TryGetProperty("body", out var b) ? b.GetString() ?? "" : ""));
        }
        return null; // the release is still being built
    }

    static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Winnow", "update");
    static string FileOf(Release r) => Path.Combine(Folder, $"WinnowSetup-{r.Version}.exe");

    /// Removes installers that are of no more use. One for a newer version stays.
    public static void CleanUp()
    {
        try
        {
            if (Directory.Exists(Folder))
                foreach (var f in Directory.GetFiles(Folder))
                    if (!Version.TryParse(Path.GetFileNameWithoutExtension(f).Replace("WinnowSetup-", ""), out var v) || v <= Current) File.Delete(f);
        }
        catch (Exception ex) { Log.Write("clean up", ex); }
        // The update that changed the name was downloaded by Tap Launcher.
        string old = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tap");
        try { if (Directory.Exists(old)) Directory.Delete(old, true); } catch (Exception ex) { Log.Write("clean up", ex); }
    }

    /// Told how far the download is, in percent, from another thread.
    public static volatile Action<int>? Progress;
    static Task? fetching;
    static Version? fetched;

    /// Downloads the installer and checks it, unless that's been done. Asking again while it's busy waits for the same download. Only for the interface's thread.
    public static Task Fetch(Release r)
    {
        if (fetching is { IsCompleted: false } && fetched == r.Version) return fetching;
        fetched = r.Version;
        return fetching = Task.Run(() => Download(r));
    }

    public static Task<bool> Have(Release r) => Task.Run(() =>
    {
        try { using var s = File.OpenRead(FileOf(r)); return Wrong(s, r) == null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    });

    static async Task Download(Release r)
    {
        if (await Have(r)) return;
        CleanUp();
        Directory.CreateDirectory(Folder);
        string file = FileOf(r), part = file + ".part";
        using (var c = Client())
        using (var res = await c.GetAsync(r.Url, HttpCompletionOption.ResponseHeadersRead))
        {
            res.EnsureSuccessStatusCode();
            await using var from = await res.Content.ReadAsStreamAsync();
            await using var to = File.Create(part);
            var buf = new byte[1 << 16];
            long done = 0;
            for (int n; (n = await from.ReadAsync(buf)) > 0;)
            {
                await to.WriteAsync(buf.AsMemory(0, n));
                done += n;
                if (r.Size > 0) Progress?.Invoke((int)Math.Min(100, done * 100 / r.Size));
            }
        }
        string? wrong;
        using (var s = File.OpenRead(part)) wrong = Wrong(s, r);
        if (wrong != null) { File.Delete(part); throw new IOException(wrong); }
        File.Move(part, file, true);
    }

    static string? Wrong(Stream s, Release r) =>
        s.Length != r.Size ? "The download was incomplete."
        : r.Sha256 != null && !Convert.ToHexString(SHA256.HashData(s)).Equals(r.Sha256, StringComparison.OrdinalIgnoreCase) ? "The download didn't match the release." : null;

    /// Starts the installer. The app should close right after. It may have been sitting there for days, so it's checked once more.
    public static void Launch(Release r)
    {
        string file = FileOf(r);
        using var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read); // nothing can change it from here on
        if (Wrong(s, r) is { } wrong) throw new IOException(wrong);
        Process.Start(new ProcessStartInfo(file, "/S /UPDATE") { UseShellExecute = false })?.Dispose();
    }

    [ComImport, Guid("DCB00008-570F-4A9B-8D69-199FDBA5723B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface INetworkCostManager { void GetCost(out uint cost, IntPtr destination); }

    /// Whether Windows says this connection costs money by the amount, like a phone's hotspot.
    public static bool Metered()
    {
        try
        {
            ((INetworkCostManager)Activator.CreateInstance(Type.GetTypeFromCLSID(new("DCB00C01-570F-4A9B-8D69-199FDBA5723B"))!)!).GetCost(out uint cost, IntPtr.Zero);
            return (cost & 0x50006) != 0; // a fixed amount, paid by the amount, over the limit, or roaming
        }
        catch { return false; }
    }
}
