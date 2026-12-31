using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Winnow;

/// OBS Studio, by way of the remote control that comes with it (obs-websocket). It only listens on this PC, once you've turned it on in OBS.
static class Obs
{
    static string Settings => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "obs-studio", "plugin_config", "obs-websocket", "config.json");

    sealed class Refused(string says) : Exception(says);
    public const string Off = "Turn on OBS's remote control first: Tools, WebSocket Server Settings, Enable";

    static (int port, string password)? Way()
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Settings));
            var r = doc.RootElement;
            if (!r.TryGetProperty("server_enabled", out var on) || !on.GetBoolean()) return null;
            bool locked = !r.TryGetProperty("auth_required", out var a) || a.GetBoolean();
            return (r.TryGetProperty("server_port", out var p) ? p.GetInt32() : 4455, locked && r.TryGetProperty("server_password", out var w) ? w.GetString() ?? "" : "");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException) { return null; }
    }
    public static bool Enabled => Way() != null;

    static ClientWebSocket? line;
    static readonly SemaphoreSlim one = new(1, 1);
    static int count;

    static async Task<JsonDocument> Hear(ClientWebSocket s, CancellationToken stop)
    {
        using var all = new MemoryStream();
        var buf = new byte[1 << 14];
        while (true)
        {
            var got = await s.ReceiveAsync(buf, stop).ConfigureAwait(false);
            if (got.MessageType == WebSocketMessageType.Close) throw new Refused((int?)s.CloseStatus == 4009 ? "OBS didn't accept the password. Close OBS and open it again" : "OBS closed the connection");
            all.Write(buf, 0, got.Count);
            if (all.Length > 8_000_000) throw new IOException("Too much from OBS.");
            if (got.EndOfMessage) return JsonDocument.Parse(all.ToArray());
        }
    }

    static Task Tell(ClientWebSocket s, object what, CancellationToken stop) => s.SendAsync(JsonSerializer.SerializeToUtf8Bytes(what), WebSocketMessageType.Text, true, stop);
    static string Hash(string s) => Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(s)));

    internal static async Task<ClientWebSocket> Connect(int port, string password, CancellationToken stop)
    {
        var s = new ClientWebSocket();
        try
        {
            s.Options.Proxy = null;
            s.Options.AddSubProtocol("obswebsocket.json");
            await s.ConnectAsync(new Uri($"ws://127.0.0.1:{port}"), stop).ConfigureAwait(false);
            using var hello = await Hear(s, stop).ConfigureAwait(false);
            string? proof = null;
            if (hello.RootElement.GetProperty("d").TryGetProperty("authentication", out var a)) proof = Hash(Hash(password + a.GetProperty("salt").GetString()) + a.GetProperty("challenge").GetString());
            await Tell(s, new { op = 1, d = proof == null ? (object)new { rpcVersion = 1, eventSubscriptions = 0 } : new { rpcVersion = 1, authentication = proof, eventSubscriptions = 0 } }, stop).ConfigureAwait(false);
            using var fine = await Hear(s, stop).ConfigureAwait(false);
            if (fine.RootElement.GetProperty("op").GetInt32() != 2) throw new Refused("OBS didn't let Winnow in");
            return s;
        }
        catch { s.Dispose(); throw; }
    }

    /// One thing for OBS to do or say. Throws with words that can be shown when it won't.
    public static async Task<JsonElement> Do(string what, object? with = null)
    {
        using var stop = new CancellationTokenSource(4000);
        await one.WaitAsync(stop.Token).ConfigureAwait(false);
        try
        {
            if (line is not { State: WebSocketState.Open })
            {
                line?.Dispose();
                line = null;
                if (Way() is not { } way) throw new Refused(Off);
                line = await Connect(way.port, way.password, stop.Token).ConfigureAwait(false);
            }
            string id = (++count).ToString();
            await Tell(line, new { op = 6, d = new { requestType = what, requestId = id, requestData = with ?? new { } } }, stop.Token).ConfigureAwait(false);
            while (true)
            {
                using var doc = await Hear(line, stop.Token).ConfigureAwait(false);
                var d = doc.RootElement.GetProperty("d");
                if (doc.RootElement.GetProperty("op").GetInt32() != 7 || d.GetProperty("requestId").GetString() != id) continue;
                var how = d.GetProperty("requestStatus");
                if (!how.GetProperty("result").GetBoolean()) throw new Refused(how.TryGetProperty("comment", out var c) && c.GetString() is { Length: > 0 } why ? why : $"OBS couldn't do that ({how.GetProperty("code").GetInt32()})");
                return d.TryGetProperty("responseData", out var r) ? r.Clone() : default;
            }
        }
        catch (Exception ex) when (ex is not Refused)
        {
            line?.Dispose();
            line = null;
            if (ex is WebSocketException or OperationCanceledException or IOException) throw new Refused("Couldn't reach OBS. Is it open?");
            throw;
        }
        finally { one.Release(); }
    }

    public static string Says(Exception ex) => ex is Refused ? ex.Message : "OBS couldn't do that";

    // ---------- how it's going, for the overlay ----------
    static long asked, heard;
    static TimeSpan at;
    static bool records, busy;
    /// How long it's been recording. Null when it isn't, or nobody knows.
    public static TimeSpan? Recording => records && Environment.TickCount64 - heard < 8000 ? at + TimeSpan.FromMilliseconds(Environment.TickCount64 - heard) : null;

    /// Asks every few seconds, while OBS is open.
    public static async void Follow()
    {
        if (busy || Environment.TickCount64 - asked < 3000) return;
        (busy, asked) = (true, Environment.TickCount64);
        try
        {
            await Task.Run(async () =>
            {
                var there = System.Diagnostics.Process.GetProcessesByName("obs64");
                foreach (var p in there) p.Dispose();
                if (there.Length == 0 || !Enabled) { records = false; asked = Environment.TickCount64 + 12_000; return; }
                var r = await Do("GetRecordStatus").ConfigureAwait(false);
                (records, at, heard) = (r.GetProperty("outputActive").GetBoolean() && !(r.TryGetProperty("outputPaused", out var p2) && p2.GetBoolean()), TimeSpan.FromMilliseconds(r.GetProperty("outputDuration").GetDouble()), Environment.TickCount64);
            });
        }
        catch (Exception ex) { records = false; asked = Environment.TickCount64 + 27_000; if (ex is not Refused) Log.Write("obs", ex); }
        finally { busy = false; }
    }

    public static void AskAgain() => asked = 0;
    public static void Rest() { records = false; if (one.Wait(0)) try { line?.Dispose(); line = null; } finally { one.Release(); } }

    // ---------- what's asked ----------
    /// record, stop, pause, resume, replay, stream, unstream, mute, unmute, open, or "scene" with its name.
    public static (string does, string name)? Read(string text)
    {
        if (!new[] { "obs", "replay", "clip", "stream", "live" }.Any(w => text.Contains(w, StringComparison.OrdinalIgnoreCase))) return null; // most of what's typed, so the patterns below are never even read
        string q = Regex.Replace(text.Trim().ToLowerInvariant().TrimEnd('.', '!'), @"\s+", " ");
        bool Is(string p) => Regex.IsMatch(q, "^(?:please )?(?:" + p + ")$", RegexOptions.CultureInvariant);
        if (Is("obs (?:start )?record(?:ing)?|start obs(?: recording)?|(?:start )?record(?:ing)? (?:with|in|on) obs|start (?:an )?obs recording")) return ("record", "");
        if (Is("obs stop(?: record(?:ing)?)?|stop (?:the )?obs(?: recording)?|stop record(?:ing)? (?:with|in|on) obs")) return ("stop", "");
        if (Is("obs pause(?: recording)?|pause (?:the )?obs(?: recording)?")) return ("pause", "");
        if (Is("obs (?:resume|continue)(?: recording)?|(?:resume|continue) (?:the )?obs(?: recording)?")) return ("resume", "");
        if (Is("(?:obs )?save (?:the |a |that )?replay(?: in obs)?|obs replay|clip (?:that|it)|save (?:that|the last) clip")) return ("replay", "");
        if (Is("obs (?:start )?stream(?:ing)?|(?:start )?stream(?:ing)? (?:with|in|on) obs|start streaming|go live")) return ("stream", "");
        if (Is("obs (?:stop|end) stream(?:ing)?|(?:stop|end) (?:the )?stream(?:ing)?(?: in obs)?")) return ("unstream", "");
        if (Is("obs mute(?: (?:my |the )?mic(?:rophone)?)?|mute (?:my |the )?mic(?:rophone)? in obs")) return ("mute", "");
        if (Is("obs unmute(?: (?:my |the )?mic(?:rophone)?)?|unmute (?:my |the )?mic(?:rophone)? in obs")) return ("unmute", "");
        return Regex.Match(q, "^(?:obs scene|obs switch to|switch obs to|(?:switch to )?obs scene) (?:the )?(?<n>.+?)(?: scene)?$") is { Success: true } m ? ("scene", m.Groups["n"].Value) : null;
    }

    /// Does it, and says what happened.
    public static async Task<string> Run(string does, string name = "")
    {
        async Task<string> Mic()
        {
            var r = await Do("GetSpecialInputs").ConfigureAwait(false);
            return new[] { "mic1", "mic2", "mic3", "mic4" }.Select(k => r.TryGetProperty(k, out var v) ? v.GetString() : null).FirstOrDefault(v => !string.IsNullOrEmpty(v)) ?? throw new Refused("OBS has no microphone set up");
        }
        async Task<bool> Active(string of) => (await Do(of).ConfigureAwait(false)).GetProperty("outputActive").GetBoolean();
        switch (does)
        {
            case "record": if (await Active("GetRecordStatus").ConfigureAwait(false)) return "OBS is recording already"; await Do("StartRecord").ConfigureAwait(false); await Task.Delay(1200).ConfigureAwait(false); return await Active("GetRecordStatus").ConfigureAwait(false) ? "OBS is recording" : "OBS couldn't start recording. Look at OBS to see why"; // it says yes before it knows
            case "stop":
                if (!await Active("GetRecordStatus").ConfigureAwait(false)) return "OBS isn't recording";
                await Do("StopRecord").ConfigureAwait(false);
                return "Recording saved";
            case "pause": await Do("PauseRecord").ConfigureAwait(false); return "Recording paused";
            case "resume": await Do("ResumeRecord").ConfigureAwait(false); return "Recording again";
            case "stream": if (await Active("GetStreamStatus").ConfigureAwait(false)) return "You're live already"; await Do("StartStream").ConfigureAwait(false); return "OBS is going live";
            case "unstream": if (!await Active("GetStreamStatus").ConfigureAwait(false)) return "You aren't live"; await Do("StopStream").ConfigureAwait(false); return "The stream has ended";
            case "mute" or "unmute": await Do("SetInputMute", new { inputName = await Mic().ConfigureAwait(false), inputMuted = does == "mute" }).ConfigureAwait(false); return does == "mute" ? "Muted your mic in OBS" : "Your mic is on in OBS";
            case "scene": await Do("SetCurrentProgramScene", new { sceneName = name }).ConfigureAwait(false); return "OBS shows " + name;
            case "replay":
                bool on;
                try { on = await Active("GetReplayBufferStatus").ConfigureAwait(false); } catch (Refused ex) when (ex.Message != Off && !ex.Message.StartsWith("Couldn't")) { return "Turn on the replay buffer in OBS first: Settings, Output"; }
                if (on) { await Do("SaveReplayBuffer").ConfigureAwait(false); return "Replay saved"; }
                await Do("StartReplayBuffer").ConfigureAwait(false);
                return "The replay buffer was off. It's on now, for the next one";
        }
        return "";
    }

    public static async Task<(string now, List<string> all)> Scenes()
    {
        var r = await Do("GetSceneList").ConfigureAwait(false);
        return (r.TryGetProperty("currentProgramSceneName", out var n) ? n.GetString() ?? "" : "", [.. r.GetProperty("scenes").EnumerateArray().Select(s => s.GetProperty("sceneName").GetString() ?? "").Where(s => s != "").Reverse()]);
    }
}
