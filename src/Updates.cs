using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;

namespace Tap;

record Release(Version Version, string Url, string? Sha256, long Size);

/// Looks for newer releases on GitHub, and installs one when asked.
static class Updates
{
    public const string Page = "https://github.com/JSheeep/tap-launcher";
    const string Latest = "https://api.github.com/repos/JSheeep/tap-launcher/releases/latest";
    const string Downloads = Page + "/releases/download/";
    const string Installer = "TapLauncherSetup.exe";

    public static Version Current
    {
        get { var v = typeof(Updates).Assembly.GetName().Version ?? new(0, 0, 0); return new(v.Major, v.Minor, Math.Max(0, v.Build)); }
    }

    static HttpClient Client()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("TapLauncher/" + Current);
        return c;
    }

    /// The newest release, or null when this is already the newest. Throws when GitHub can't be reached.
    public static async Task<Release?> Check()
    {
        using var c = Client();
        c.Timeout = TimeSpan.FromSeconds(20);
        using var res = await c.GetAsync(Latest);
        if (res.StatusCode == System.Net.HttpStatusCode.NotFound) return null; // nothing released yet
        res.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
        if (!Version.TryParse(doc.RootElement.GetProperty("tag_name").GetString()?.TrimStart('v'), out var v)) return null;
        v = new(v.Major, v.Minor, Math.Max(0, v.Build));
        if (v <= Current) return null;
        foreach (var a in doc.RootElement.GetProperty("assets").EnumerateArray())
        {
            if (a.GetProperty("name").GetString() != Installer) continue;
            string url = a.GetProperty("browser_download_url").GetString() ?? "";
            if (!url.StartsWith(Downloads, StringComparison.OrdinalIgnoreCase)) return null;
            string? digest = a.TryGetProperty("digest", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() : null;
            return new(v, url, digest?.StartsWith("sha256:") == true ? digest[7..] : null, a.GetProperty("size").GetInt64());
        }
        return null; // the release is still being built
    }

    static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tap", "update");

    /// Removes the installer that was downloaded for the last update.
    public static void CleanUp()
    {
        try { File.Delete(Path.Combine(Folder, Installer)); } catch (Exception ex) { Log.Write("clean up", ex); }
    }

    /// Downloads and checks the installer, then starts it. The app should close right after.
    public static async Task Install(Release r, Action<int> progress)
    {
        Directory.CreateDirectory(Folder);
        string file = Path.Combine(Folder, Installer);
        using (var c = Client())
        using (var res = await c.GetAsync(r.Url, HttpCompletionOption.ResponseHeadersRead))
        {
            res.EnsureSuccessStatusCode();
            await using var from = await res.Content.ReadAsStreamAsync();
            await using var to = File.Create(file);
            var buf = new byte[1 << 16];
            long done = 0;
            for (int n; (n = await from.ReadAsync(buf)) > 0;)
            {
                await to.WriteAsync(buf.AsMemory(0, n));
                done += n;
                if (r.Size > 0) progress((int)Math.Min(100, done * 100 / r.Size));
            }
        }
        if (new FileInfo(file).Length != r.Size) throw new IOException("The download was incomplete.");
        if (r.Sha256 != null)
        {
            await using var s = File.OpenRead(file);
            if (!Convert.ToHexString(await SHA256.HashDataAsync(s)).Equals(r.Sha256, StringComparison.OrdinalIgnoreCase)) throw new IOException("The download didn't match the release.");
        }
        Process.Start(new ProcessStartInfo(file, "/S /UPDATE") { UseShellExecute = false })?.Dispose();
    }
}
