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
    public const string OfFile = "file:", OfOllama = "ollama:";
    /// Yours: a file of your own, or one in Ollama. Winnow uses those, and never changes or deletes them.
    public bool Mine => Id.StartsWith(OfFile) || Id.StartsWith(OfOllama);
    public string File => Id.StartsWith(OfFile) ? Id[OfFile.Length..] : Path.Combine(Brain.Folder, Id + ".gguf");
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
    public static bool Ready(string id) => id.StartsWith(Model.OfOllama) || id != "" && Of(id) is { } m && (there.TryGetValue(id, out bool b) ? b : there[id] = File.Exists(m.File) && File.Exists(Server));
    public static Model? Of(string id) => Models.FirstOrDefault(m => m.Id == id) ?? (id.StartsWith(Model.OfFile) || id.StartsWith(Model.OfOllama) ? Own(id) : null);

    // ---------- your own ----------
    static Model Own(string id)
    {
        if (id.StartsWith(Model.OfOllama)) return new(id, id[Model.OfOllama.Length..], "", "In Ollama", "", 0, "");
        string path = id[Model.OfFile.Length..];
        long size = 0;
        try { size = new FileInfo(path) is { Exists: true } f ? f.Length : 0; } catch (Exception ex) when (ex is IOException or ArgumentException or NotSupportedException or UnauthorizedAccessException) { }
        return new(id, Path.GetFileNameWithoutExtension(path), "", "Your file", "", size, "");
    }

    /// Whether it says it's one of these files at all.
    public static bool IsModel(string path)
    {
        try { using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite); var b = new byte[4]; return f.Read(b) == 4 && b.AsSpan().SequenceEqual("GGUF"u8); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    public static bool HasEngine => File.Exists(Server);

    /// Where Ollama listens. Only ever on this PC, also when it's set to be somewhere else.
    static string Ollama
    {
        get
        {
            string set = Environment.GetEnvironmentVariable("OLLAMA_HOST") ?? "";
            return Regex.Match(set, @":(\d{2,5})/?$") is { Success: true } m ? $"http://127.0.0.1:{m.Groups[1].Value}" : "http://127.0.0.1:11434";
        }
    }

    /// What's in Ollama, without the ones that answer from its cloud: those would get what you ask. Null when it isn't running.
    public static async Task<List<Model>?> InOllama()
    {
        try
        {
            using var stop = new CancellationTokenSource(2500);
            return Listed(await local.GetStringAsync(Ollama + "/api/tags", stop.Token));
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or InvalidOperationException) { return null; }
    }

    internal static List<Model> Listed(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var res = new List<Model>();
        if (!doc.RootElement.TryGetProperty("models", out var all) || all.ValueKind != JsonValueKind.Array) return res;
        static string Str(JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
        foreach (var m in all.EnumerateArray())
        {
            string name = Str(m, "name");
            if (name == "" || Elsewhere(name) || Str(m, "remote_host") != "" || Str(m, "remote_model") != "") continue;
            if (m.TryGetProperty("capabilities", out var can) && can.ValueKind == JsonValueKind.Array && can.GetArrayLength() > 0 && !can.EnumerateArray().Any(c => c.ValueKind == JsonValueKind.String && c.GetString() == "completion")) continue;
            if (name.Contains("embed", StringComparison.OrdinalIgnoreCase) || m.TryGetProperty("details", out var d) && Str(d, "family").Contains("bert", StringComparison.OrdinalIgnoreCase)) continue; // these don't write
            res.Add(new(Model.OfOllama + name, name, "", "In Ollama", "", m.TryGetProperty("size", out var s) && s.TryGetInt64(out long n) ? n : 0, ""));
        }
        return res;
    }
    static bool Elsewhere(string name) => Regex.IsMatch(name, @"[:-]cloud$", RegexOptions.IgnoreCase);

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
            await Save(web, EngineLink, zip, EngineSha, 0, d => { if (m.Mine) Done = d; }, stop);
            if (Directory.Exists(fresh)) Directory.Delete(fresh, true);
            ZipFile.ExtractToDirectory(zip, fresh); // refuses anything that would land outside of it
            File.Delete(zip);
            string at = Directory.GetFiles(fresh, "llama-server.exe", SearchOption.AllDirectories).FirstOrDefault() ?? throw new IOException("The engine isn't in there.");
            if (Directory.Exists(EngineFolder)) Directory.Delete(EngineFolder, true);
            Directory.Move(Path.GetDirectoryName(at)!, EngineFolder);
            if (Directory.Exists(fresh)) Directory.Delete(fresh, true);
            foreach (var old in Directory.GetDirectories(Folder, "llama-*")) if (!old.Equals(EngineFolder, StringComparison.OrdinalIgnoreCase)) try { Directory.Delete(old, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        if (m.Mine || File.Exists(m.File)) return;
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

    public static bool KeepEngine; // a file of your own still needs it

    /// Takes it off this PC, and the engine with it when no other model is left.
    public static void Remove(Model m)
    {
        if (m.Mine) return; // that's someone's own file
        LetGo();
        foreach (var f in new[] { m.File, Part(m) }) if (File.Exists(f)) File.Delete(f);
        there.Clear();
        if (!Models.Any(o => File.Exists(o.File)) && !KeepEngine && Directory.Exists(Folder)) Directory.Delete(Folder, true);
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

    static string lent = ""; // the one Ollama has loaded for us
    public static bool Awake => now != null || lent != "";
    public static bool Busy => asked > 0;
    public static bool OnCard => now is { Light: false } || lent != "";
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
        if (m.Id.StartsWith("qwen") || m.Mine) args.AddRange(["--reasoning", "off"]); // straight to the answer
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
        if (lent != "")
        {
            string body = JsonSerializer.Serialize(new { model = lent, keep_alive = 0 });
            lent = "";
            _ = Task.Run(async () => { try { using var stop = new CancellationTokenSource(5000); using var _ = await local.PostAsync(Ollama + "/api/generate", new StringContent(body, Encoding.UTF8, "application/json"), stop.Token); } catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException) { } });
        }
        if (now is not { } r) return;
        now = null;
        try { if (!r.P.HasExited) { r.P.Kill(); r.P.WaitForExit(3000); } } catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        r.P.Dispose();
    }

    /// What it's told before anything else. The last part is always there, or it would say it did things it can't do.
    public static string Rules(int length, int format, string about)
    {
        string how = (length, format) switch { (2, _) => "Answer thoroughly, with the reasons, and examples where they help.", (1, _) => "Answer in one to three short paragraphs.", _ => "Answer as briefly as the question allows." };
        string looks = format switch { 2 => "You may use Markdown: headings, bold and lists.", 1 => "Answer in plain text without Markdown. Where there are several things to name, put each on a line of its own starting with a dash.", _ => "Answer in plain text without Markdown." };
        return $"You are a helpful assistant in a small window on someone's PC. {looks} {how}{(about.Trim() == "" ? "" : "\nAbout the person asking, in their own words: " + about.Trim())}\n{Fixed}";
    }
    public static string Fixed => $"Today is {DateTime.Now.ToString("dddd, MMMM d, yyyy", System.Globalization.CultureInfo.InvariantCulture)}. You can't go online, open anything or do anything on the PC. Say so when you don't know something, or when it may have changed since you were trained.";

    /// For work on a text, or on what it's given. Today's date isn't in there: the small models put it into the text.
    public static string OnText(string about) => "You work on text for someone on their PC. Answer in plain text without Markdown." + (about.Trim() == "" ? "" : "\nAbout them, in their own words: " + about.Trim()) + "\n" + FixedText;
    public const string FixedText = "Never add a date, name or number that you weren't given.";

    /// The answer to the last of these, bit by bit. Who: user or assistant. True when it had to stop before it was done.
    public static async Task<bool> Ask(Model m, List<(string who, string text)> talk, bool light, Action<string> more, CancellationToken stop, string? rules = null, double heat = 0.5)
    {
        bool cut = false;
        Interlocked.Increment(ref asked);
        bool mine = false;
        try
        {
            await one.WaitAsync(stop);
            mine = true;
            string about = rules ?? Rules(0, 0, "");
            if (m.Id.StartsWith(Model.OfOllama)) return await AskOllama(m.Name, talk.Prepend(("system", about)), light, more, stop, heat);
            if (lent != "") LetGo();
            var r = await Wake(m, light, stop);
            var body = JsonSerializer.Serialize(new { messages = talk.Select(t => new { role = t.who, content = t.text }).Prepend(new { role = "system", content = about }), stream = true, max_tokens = 1500, temperature = heat, top_p = 0.9, cache_prompt = true });
            using var ask = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{r.Port}/v1/chat/completions") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            ask.Headers.Authorization = new("Bearer", r.Key);
            using var res = await local.SendAsync(ask, HttpCompletionOption.ResponseHeadersRead, stop);
            if (!res.IsSuccessStatusCode) throw new IOException($"The engine said {(int)res.StatusCode}: {await res.Content.ReadAsStringAsync(stop)}");
            using var from = new StreamReader(await res.Content.ReadAsStreamAsync(stop));
            while (await from.ReadLineAsync(stop) is { } line)
            {
                if (!line.StartsWith("data: ") || line == "data: [DONE]") continue;
                using var doc = JsonDocument.Parse(line[6..]);
                if (doc.RootElement.TryGetProperty("choices", out var ends) && ends.GetArrayLength() > 0 && ends[0].TryGetProperty("finish_reason", out var why) && why.ValueKind == JsonValueKind.String && why.GetString() == "length") cut = true;
                if (doc.RootElement.TryGetProperty("choices", out var c) && c.GetArrayLength() > 0 && c[0].TryGetProperty("delta", out var d) && d.TryGetProperty("content", out var t) && t.ValueKind == JsonValueKind.String) more(t.GetString()!);
            }
            return cut;
        }
        finally { last = Environment.TickCount64; if (mine) one.Release(); Interlocked.Decrement(ref asked); }
    }

    static async Task<bool> AskOllama(string name, IEnumerable<(string who, string text)> talk, bool light, Action<string> more, CancellationToken stop, double heat)
    {
        if (Elsewhere(name)) throw new InvalidOperationException("That one isn't on this PC.");
        if (now != null || lent != name) LetGo();
        lent = name;
        var options = new Dictionary<string, object> { ["temperature"] = heat, ["top_p"] = 0.9, ["num_ctx"] = 8192, ["num_predict"] = 1500 };
        if (light) options["num_gpu"] = 0;
        string body = JsonSerializer.Serialize(new { model = name, messages = talk.Select(t => new { role = t.who, content = t.text }), stream = true, think = false, keep_alive = "5m", options });
        using var ask = new HttpRequestMessage(HttpMethod.Post, Ollama + "/api/chat") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        using var res = await local.SendAsync(ask, HttpCompletionOption.ResponseHeadersRead, stop);
        if (!res.IsSuccessStatusCode) throw new IOException($"Ollama said {(int)res.StatusCode}: {await res.Content.ReadAsStringAsync(stop)}");
        using var from = new StreamReader(await res.Content.ReadAsStreamAsync(stop));
        bool cut = false;
        while (await from.ReadLineAsync(stop) is { } line)
        {
            if (line.Trim() == "") continue;
            using var doc = JsonDocument.Parse(line);
            var e = doc.RootElement;
            if (e.TryGetProperty("error", out var wrong)) throw new IOException("Ollama: " + wrong);
            if (e.TryGetProperty("message", out var said) && said.TryGetProperty("content", out var t) && t.ValueKind == JsonValueKind.String && t.GetString() is { Length: > 0 } s) more(s);
            if (e.TryGetProperty("done_reason", out var why) && why.ValueKind == JsonValueKind.String && why.GetString() == "length") cut = true;
        }
        return cut;
    }

    /// Without the marks these like to put in, which would only show as stars here.
    public static string Clean(string s, bool marks = false)
    {
        s = Regex.Replace(s, @"<think>.*?(?:</think>|$)", "", RegexOptions.Singleline);
        if (marks) return s.Replace("\r", "").Trim();
        s = Regex.Replace(s, @"^\s*```\w*\s*$\n?", "", RegexOptions.Multiline);
        s = Regex.Replace(s, @"\*\*(.+?)\*\*", "$1");
        s = Regex.Replace(s, @"^\s{0,3}#{1,6}\s+", "", RegexOptions.Multiline);
        s = Regex.Replace(s, @"^(\s*)[*•]\s+", "$1- ", RegexOptions.Multiline);
        s = Regex.Replace(s.TrimStart(), @"^(?:the (?:new |fixed )?text|fixed text|summary):\s*\n\s*", "", RegexOptions.IgnoreCase); // some say again what they were given
        return s.Replace("\r", "").Trim();
    }
}
