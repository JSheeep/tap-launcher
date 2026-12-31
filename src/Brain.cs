using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Winnow;

sealed record Model(string Id, string Name, string Maker, string For, string Link, long Size, string Sha256)
{
    public string File => Path.Combine(Brain.Folder, Id + ".gguf");
    public string Gb => (Size / 1e9).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " GB";
}

/// An AI model that runs on this PC, if you download one. It only ever writes text: it can't run anything, open anything or go online.
/// The work is done by llama.cpp, in a program of its own that is only there while it's being used.
static class Brain
{
    const string Shelf = "https://huggingface.co/unsloth/";
    public static readonly Model[] Models =
    [
        new("qwen-9b", "Qwen3.5 9B", "Alibaba", "The best answers", Shelf + "Qwen3.5-9B-GGUF/resolve/main/Qwen3.5-9B-Q4_K_M.gguf", 5_680_000_000, "03b74727a860a56338e042c4420bb3f04b2fec5734175f4cb9fa853daf52b7e8"),
        new("qwen-4b", "Qwen3.5 4B", "Alibaba", "Half the size, and faster", Shelf + "Qwen3.5-4B-GGUF/resolve/main/Qwen3.5-4B-Q4_K_M.gguf", 2_740_937_888, "00fe7986ff5f6b463e62455821146049db6f9313603938a70800d1fb69ef11a4"),
        new("phi-4-mini", "Phi-4 mini", "Microsoft", "For older PCs", Shelf + "Phi-4-mini-instruct-GGUF/resolve/main/Phi-4-mini-instruct-Q4_K_M.gguf", 2_491_874_272, "88c00229914083cd112853aab84ed51b87bdf6b9ce42f532d8c85c7c63b1730a")
    ];

    // One build of it, tried with Winnow. It uses the graphics card when it can, and the processor when it can't.
    const string EngineTag = "b12939", EngineLink = $"https://github.com/ggml-org/llama.cpp/releases/download/{EngineTag}/llama-{EngineTag}-bin-win-vulkan-x64.zip";
    const string EngineSha = "c12b1deb323c3ec7158d6c16184fcd701b7da2ec5ad1c7d929c50931d3c14edf";

    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Winnow", "ai");
    static string EngineFolder => Path.Combine(Folder, "llama-" + EngineTag);
    static string Server => Path.Combine(EngineFolder, "llama-server.exe");

    static readonly Dictionary<string, bool> there = [];
    /// Whether it's downloaded and checked.
    public static bool Ready(string id) => id != "" && Models.FirstOrDefault(m => m.Id == id) is { } m && (there.TryGetValue(id, out bool b) ? b : there[id] = File.Exists(m.File) && File.Exists(Server));
    public static Model? Of(string id) => Models.FirstOrDefault(m => m.Id == id);

    // ---------- whether this PC can ----------
    public sealed record Pc(long Memory, long Video, long Free);

    [StructLayout(LayoutKind.Sequential)] struct Ram { public uint size, load; public ulong total, free, a, b, c, d, e; }
    [DllImport("kernel32")] static extern bool GlobalMemoryStatusEx(ref Ram r);

    /// Asks the driver and the disk, so not for the interface's thread.
    public static Pc Look()
    {
        var r = new Ram { size = (uint)Marshal.SizeOf<Ram>() };
        GlobalMemoryStatusEx(ref r);
        long video = 0, free = 0;
        try { video = Stats.VideoSize(); } catch (Exception ex) { Log.Write("graphics memory", ex); }
        try { free = new DriveInfo(Path.GetPathRoot(Folder)!).AvailableFreeSpace; } catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { Log.Write("free space", ex); }
        return new((long)r.total, video, free);
    }

    /// 2: on the graphics card, so it's quick. 1: on the processor, slower. 0: it doesn't fit.
    public static int Fits(Model m, Pc pc)
    {
        const long room = 1_300_000_000; // for what it's reading and writing
        if (pc.Video >= m.Size + room) return 2;
        return pc.Memory >= m.Size + room + 3_500_000_000 ? 1 : 0;
    }

    public static bool HasRoom(Model m, Pc pc) => pc.Free > m.Size - Partly(m) + 3_000_000_000;

    /// The best one that's quick here. Without any, a small one.
    public static Model? Best(Pc pc) => Models.FirstOrDefault(m => Fits(m, pc) == 2) ?? Models.LastOrDefault(m => Fits(m, pc) == 1 && (pc.Memory < 10_000_000_000 || m.Id == "qwen-4b"));

    // ---------- getting one ----------
    static string Part(Model m) => m.File + ".part";
    public static long Partly(Model m) => new FileInfo(Part(m)) is { Exists: true } f ? f.Length : 0;

    public static string Getting { get; private set; } = "";
    public static double Done { get; private set; }
    public static bool Checking { get; private set; }
    static CancellationTokenSource? stop;

    static HttpClient Client()
    {
        var c = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Winnow/" + Updates.Current);
        return c;
    }

    public static void Pause() => stop?.Cancel();

    /// Downloads the engine and then the model, and goes on where it left off last time. Throws OperationCanceledException when it's stopped.
    public static async Task Get(Model m)
    {
        if (Getting != "") return;
        (Getting, Done, Checking) = (m.Id, 0, false);
        using var token = stop = new CancellationTokenSource();
        try { await Task.Run(() => Download(m, token.Token)); }
        finally { (Getting, stop, Checking) = ("", null, false); there.Clear(); }
    }

    static async Task Download(Model m, CancellationToken stop)
    {
        Directory.CreateDirectory(Folder);
        using var web = Client();
        if (!File.Exists(Server))
        {
            string zip = Path.Combine(Folder, "engine.part"), fresh = EngineFolder + ".new";
            if (File.Exists(zip)) File.Delete(zip);
            await Save(web, EngineLink, zip, EngineSha, 0, _ => { }, stop);
            if (Directory.Exists(fresh)) Directory.Delete(fresh, true);
            ZipFile.ExtractToDirectory(zip, fresh); // refuses anything that would land outside of it
            File.Delete(zip);
            string at = Directory.GetFiles(fresh, "llama-server.exe", SearchOption.AllDirectories).FirstOrDefault() ?? throw new IOException("The engine isn't in there.");
            if (Directory.Exists(EngineFolder)) Directory.Delete(EngineFolder, true);
            Directory.Move(Path.GetDirectoryName(at)!, EngineFolder);
            if (Directory.Exists(fresh)) Directory.Delete(fresh, true);
            foreach (var old in Directory.GetDirectories(Folder, "llama-*")) if (!old.Equals(EngineFolder, StringComparison.OrdinalIgnoreCase)) try { Directory.Delete(old, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        if (File.Exists(m.File)) return;
        await Save(web, m.Link, Part(m), m.Sha256, m.Size, d => Done = d, stop);
        File.Move(Part(m), m.File, true);
    }

    static async Task Save(HttpClient web, string link, string to, string sha, long size, Action<double> done, CancellationToken stop)
    {
        for (int tries = 0; ; tries++)
        {
            long had = new FileInfo(to) is { Exists: true } f ? f.Length : 0;
            try
            {
                using var ask = new HttpRequestMessage(HttpMethod.Get, link);
                if (had > 0) ask.Headers.Range = new RangeHeaderValue(had, null);
                using var res = await web.SendAsync(ask, HttpCompletionOption.ResponseHeadersRead, stop);
                if (res.StatusCode != System.Net.HttpStatusCode.RequestedRangeNotSatisfiable) // it was all here already
                {
                    res.EnsureSuccessStatusCode();
                    if (res.StatusCode != System.Net.HttpStatusCode.PartialContent) had = 0;
                    long all = had + (res.Content.Headers.ContentLength ?? Math.Max(0, size - had));
                    await using var from = await res.Content.ReadAsStreamAsync(stop);
                    await using var file = new FileStream(to, had > 0 ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 20);
                    var buf = new byte[1 << 18];
                    while (true)
                    {
                        using var quiet = CancellationTokenSource.CreateLinkedTokenSource(stop);
                        quiet.CancelAfter(45_000); // nothing for that long means the connection is gone
                        int n;
                        try { n = await from.ReadAsync(buf, quiet.Token); } catch (OperationCanceledException) when (!stop.IsCancellationRequested) { throw new IOException("Nothing came for a while."); }
                        if (n == 0) break;
                        await file.WriteAsync(buf.AsMemory(0, n), stop);
                        had += n;
                        tries = 0;
                        if (all > 0) done(Math.Min(1, had / (double)all));
                    }
                    if (all > 0 && had < all) throw new IOException("It stopped early.");
                }
                break;
            }
            catch (Exception ex) when (ex is HttpRequestException { StatusCode: null } or IOException && tries < 4) { Log.Write("ai download, trying again: " + ex.Message); await Task.Delay(2000 * (tries + 1), stop); }
        }
        Checking = true;
        string got;
        await using (var file = File.OpenRead(to)) got = Convert.ToHexString(await SHA256.HashDataAsync(file, stop)).ToLowerInvariant();
        Checking = false;
        if (got == sha) return;
        File.Delete(to);
        throw new InvalidDataException($"{Path.GetFileName(to)} isn't what it should be: {got}");
    }

    /// Takes it off this PC, and the engine with it when no other model is left.
    public static void Remove(Model m)
    {
        LetGo();
        foreach (var f in new[] { m.File, Part(m) }) if (File.Exists(f)) File.Delete(f);
        there.Clear();
        if (!Models.Any(o => File.Exists(o.File)) && Directory.Exists(Folder)) Directory.Delete(Folder, true);
    }

    // ---------- the program that thinks ----------
    [StructLayout(LayoutKind.Sequential)] struct JobLimits { public long perProcess, perJob; public uint flags; public UIntPtr least, most; public uint active; public UIntPtr affinity; public uint priority, scheduling; public ulong a, b, c, d, e, f; public UIntPtr process, job, peakProcess, peakJob; }
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObjectW(IntPtr security, string? name);
    [DllImport("kernel32")] static extern bool SetInformationJobObject(IntPtr job, int kind, ref JobLimits limits, int size);
    [DllImport("kernel32")] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
    static IntPtr job;

    sealed class Running { public required Process P; public required string Model, Key; public required int Port; public bool Light; }
    static Running? now;
    static readonly SemaphoreSlim one = new(1, 1);
    static int asked; // how many are being answered
    static long last;

    public static bool Awake => now != null;
    public static bool Busy => asked > 0;
    public static bool OnCard => now is { Light: false };
    public static long Idle => Environment.TickCount64 - last;

    static int FreePort() { var l = new TcpListener(System.Net.IPAddress.Loopback, 0); l.Start(); int p = ((System.Net.IPEndPoint)l.LocalEndpoint).Port; l.Stop(); return p; }

    public static string Said = ""; // the last lines the engine wrote, for the log when it doesn't start

    /// Light: on the processor and with half of it, so a game keeps the graphics card to itself.
    static async Task<Running> Wake(Model m, bool light, CancellationToken stop)
    {
        if (now is { } r && r.Model == m.Id && !r.P.HasExited && (r.Light || !light)) return r;
        LetGo();
        string key = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        int port = FreePort();
        var start = new ProcessStartInfo(Server) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true, WorkingDirectory = EngineFolder };
        var args = new List<string> { "-m", m.File, "--host", "127.0.0.1", "--port", port.ToString(), "-c", "8192", "-np", "1", "--jinja", "--offline", "--no-ui", "--no-slots" };
        if (m.Id.StartsWith("qwen")) args.AddRange(["--reasoning", "off"]); // straight to the answer
        if (light) args.AddRange(["-ngl", "0", "--device", "none", "-t", Math.Max(2, Environment.ProcessorCount / 4).ToString()]);
        foreach (var a in args) start.ArgumentList.Add(a);
        start.Environment["LLAMA_API_KEY"] = key; // so no other program on this PC can use it
        var p = Process.Start(start) ?? throw new IOException("The engine didn't start.");
        if (job == 0)
        {
            job = CreateJobObjectW(0, null);
            var limits = new JobLimits { flags = 0x2000 }; // goes when Winnow does, whatever happens to it
            SetInformationJobObject(job, 9, ref limits, Marshal.SizeOf<JobLimits>());
        }
        AssignProcessToJobObject(job, p.Handle);
        if (light) try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        var lines = new Queue<string>();
        void Heard(object _, DataReceivedEventArgs e) { if (e.Data == null) return; lock (lines) { lines.Enqueue(e.Data); if (lines.Count > 40) lines.Dequeue(); Said = string.Join("\n", lines); } }
        p.ErrorDataReceived += Heard;
        p.OutputDataReceived += Heard;
        p.BeginErrorReadLine();
        p.BeginOutputReadLine();
        var mine = now = new() { P = p, Model = m.Id, Key = key, Port = port, Light = light };
        long since = Environment.TickCount64;
        while (true)
        {
            stop.ThrowIfCancellationRequested();
            if (p.HasExited) { LetGo(); throw new IOException($"The engine stopped with {p.ExitCode}.\n{Said}"); }
            try { using var res = await local.GetAsync($"http://127.0.0.1:{port}/health", stop); if (res.IsSuccessStatusCode) break; } catch (HttpRequestException) { }
            if (Environment.TickCount64 - since > 180_000) { LetGo(); throw new IOException("The engine took too long.\n" + Said); }
            await Task.Delay(150, stop);
        }
        return mine;
    }

    static readonly HttpClient local = new(new SocketsHttpHandler { UseProxy = false }) { Timeout = Timeout.InfiniteTimeSpan };

    /// Gives its memory back.
    public static void LetGo()
    {
        if (now is not { } r) return;
        now = null;
        try { if (!r.P.HasExited) { r.P.Kill(); r.P.WaitForExit(3000); } } catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        r.P.Dispose();
    }

    /// The answer to the last of these, bit by bit. Who: user or assistant.
    public static async Task Ask(Model m, List<(string who, string text)> talk, bool light, Action<string> more, CancellationToken stop, string? instead = null)
    {
        Interlocked.Increment(ref asked);
        bool mine = false;
        try
        {
            await one.WaitAsync(stop);
            mine = true;
            var r = await Wake(m, light, stop);
            string about = $"You are a helpful assistant in a small window on someone's PC. Answer in plain text without Markdown, as briefly as the question allows. Today is {DateTime.Now.ToString("dddd, MMMM d, yyyy", System.Globalization.CultureInfo.InvariantCulture)}. You can't go online, open anything or do anything on the PC. Say so when you don't know something, or when it may have changed since you were trained.";
            var body = JsonSerializer.Serialize(new { messages = talk.Select(t => new { role = t.who, content = t.text }).Prepend(new { role = "system", content = instead ?? about }), stream = true, max_tokens = instead != null ? 60 : 1500, temperature = instead != null ? 0.1 : 0.6, top_p = 0.9, cache_prompt = true });
            using var ask = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{r.Port}/v1/chat/completions") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            ask.Headers.Authorization = new("Bearer", r.Key);
            using var res = await local.SendAsync(ask, HttpCompletionOption.ResponseHeadersRead, stop);
            if (!res.IsSuccessStatusCode) throw new IOException($"The engine said {(int)res.StatusCode}: {await res.Content.ReadAsStringAsync(stop)}");
            using var from = new StreamReader(await res.Content.ReadAsStreamAsync(stop));
            while (await from.ReadLineAsync(stop) is { } line)
            {
                if (!line.StartsWith("data: ") || line == "data: [DONE]") continue;
                using var doc = JsonDocument.Parse(line[6..]);
                if (doc.RootElement.TryGetProperty("choices", out var c) && c.GetArrayLength() > 0 && c[0].TryGetProperty("delta", out var d) && d.TryGetProperty("content", out var t) && t.ValueKind == JsonValueKind.String) more(t.GetString()!);
            }
        }
        finally { last = Environment.TickCount64; if (mine) one.Release(); Interlocked.Decrement(ref asked); }
    }

    /// The command that was probably meant, in words Winnow understands. Empty when there's none.
    public static async Task<string> Guess(Model m, string text, IEnumerable<string> scenes, bool light, CancellationToken stop = default)
    {
        var all = new StringBuilder("You turn what someone typed into one command of an app called Winnow. These are its commands, each with examples of how to type it. You can change the numbers, times and names in an example to fit.\n\n");
        foreach (var c in Catalog.All) all.Append($"{c.Title}: {string.Join(" | ", c.Also.Prepend(c.Try))}\n");
        foreach (var s in scenes) all.Append($"Start the scene {s}: {s}\n");
        all.Append("\nAnswer with only the command, in the form of its examples, on one line. If no command does what they want, answer with only the word none. Never explain.\n\nExamples:\nmy ears hurt this is way too loud -> turn volume down\nkill the music in half an hour -> pause music in 30 min\nwho won the game last night -> none");
        string got = "";
        await Ask(m, [("user", text)], light, b => got += b, stop, all.ToString());
        got = Clean(got).Split('\n')[0].Trim().Trim('`', '"', '“', '”', '.').Trim();
        got = Regex.Replace(got, "^.*-> ?", "");
        return got.Equals("none", StringComparison.OrdinalIgnoreCase) || got.Length > 120 ? "" : got;
    }

    /// Without the marks these like to put in, which would only show as stars here.
    public static string Clean(string s)
    {
        s = Regex.Replace(s, @"<think>.*?(?:</think>|$)", "", RegexOptions.Singleline);
        s = Regex.Replace(s, @"\*\*(.+?)\*\*", "$1");
        s = Regex.Replace(s, @"^\s{0,3}#{1,6}\s+", "", RegexOptions.Multiline);
        s = Regex.Replace(s, @"^(\s*)[*•]\s+", "$1- ", RegexOptions.Multiline);
        s = Regex.Replace(s.TrimStart(), @"^(?:the (?:new |fixed )?text|fixed text|summary):\s*\n\s*", "", RegexOptions.IgnoreCase); // some say again what they were given
        return s.Replace("\r", "").Trim();
    }

    // ---------- what's asked ----------
    public static readonly (string does, string title, string glyph, string says)[] Jobs =
    [
        ("sum", "Sum it up", Glyphs.Rows, "Sum up this text in a few short sentences, in the language it's written in. Keep names, numbers and dates as they are."),
        ("fix", "Fix the writing", Glyphs.Check, "Fix the spelling, grammar and punctuation of this text. Keep its words, tone, language and line breaks where they're fine already. Answer with only the fixed text."),
        ("short", "Make it shorter", Glyphs.Caret, "Make this text shorter and clearer. Keep the meaning, the tone, the language, and every name, number and date. Answer with only the new text."),
        ("reply", "Draft a reply", Glyphs.Out, "Write a reply to this message, for the person who got it to send. Keep it short, natural and friendly, in the language of the message. Don't make up facts, names, times or reasons: if the reply can't do without one you don't know, put a word for it in square brackets, and otherwise use no brackets at all. Answer with only the reply, without a subject line."),
        ("explain", "Explain it", Glyphs.Bulb, "Explain this in simple words, in a few sentences.")
    ];

    /// "ai why is the sky blue", or something with what you copied: "sum up what i copied".
    public static (string does, string words)? Read(string text)
    {
        text = text.Trim();
        if (!text.Contains(' ') || !text.Contains("ai", StringComparison.OrdinalIgnoreCase) && !text.Contains("copied", StringComparison.OrdinalIgnoreCase) && !text.Contains("clipboard", StringComparison.OrdinalIgnoreCase)) return null;
        if (Regex.Match(text, @"^(?:ai|ask (?:the )?(?:local )?ai|local ai)[,:]?\s+(?!on this pc$|chat$|model)(\S.*)$", RegexOptions.IgnoreCase | RegexOptions.Singleline) is { Success: true } a) return ("ask", a.Groups[1].Value.Trim());
        var m = Regex.Match(text.TrimEnd('?', '.'), @"^(?:please )?(?<d>sum up|summari[sz]e|fix|correct|proofread|shorten|explain|make|reply to|answer|draft (?:a )?reply to|write (?:a )?reply to)\s+(?:the )?(?:what(?: i|'s| is)?(?: just| have)? (?:copied|on my clipboard|on the clipboard)|(?:text|thing) i(?: just)? copied|(?:my |the )?clipboard)(?<s> shorter)?$", RegexOptions.IgnoreCase);
        if (!m.Success) return null;
        string d = m.Groups["d"].Value.ToLowerInvariant();
        if (d == "make" != m.Groups["s"].Success) return null;
        return (d.StartsWith("sum") ? "sum" : d is "shorten" or "make" ? "short" : d == "explain" ? "explain" : d.Contains("reply") || d == "answer" ? "reply" : "fix", "");
    }
}
