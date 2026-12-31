using System;
using System.Collections.Generic;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;

namespace Winnow;

/// What RivaTuner counts in the game that's in front. It shares this with any program that wants to show it.
sealed class Frames
{
    public uint Of { get; private set; }
    public int Fps { get; private set; }
    /// The latest ones, in milliseconds, oldest first.
    public readonly List<double> Times = [];
    int at = -1;
    readonly int[] ring = new int[1024];

    // Where things are in RTSSSharedMemory.h, version 2.5 and up.
    const int Time0 = 268, Time1 = 272, Count = 276, Last = 280, Ring = 924, At = 5020;

    /// Null when RivaTuner isn't there or isn't counting this program. Otherwise the frames since the last look.
    public List<double>? Look(uint pid)
    {
        try
        {
            using var file = MemoryMappedFile.OpenExisting("RTSSSharedMemoryV2", MemoryMappedFileRights.Read);
            using var v = file.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
            return Read(v, pid, (uint)Environment.TickCount);
        }
        catch (Exception ex) when (ex is FileNotFoundException or UnauthorizedAccessException or IOException) { return null; }
    }

    internal List<double>? Read(UnmanagedMemoryAccessor v, uint pid, uint now)
    {
        if (v.Capacity < 64 || v.ReadUInt32(0) != 0x52545353 || v.ReadUInt32(4) < 0x20005) return null;
        uint size = v.ReadUInt32(8), from = v.ReadUInt32(12), n = v.ReadUInt32(16);
        if (size < At + 4 || n > 4096 || from + (long)size * n > v.Capacity) return null;
        for (uint i = 0; i < n; i++)
        {
            long e = from + (long)size * i;
            if (v.ReadUInt32(e) != pid) continue;
            uint t0 = v.ReadUInt32(e + Time0), t1 = v.ReadUInt32(e + Time1), frames = v.ReadUInt32(e + Count);
            if (t0 == 0 || t1 <= t0 || now - t1 is > 3000 and < 0x80000000) return null; // it stopped drawing a while ago
            if (Of != pid) { Of = pid; at = -1; Times.Clear(); }
            Fps = (int)Math.Round(1000.0 * frames / (t1 - t0));
            int pos = (int)(v.ReadUInt32(e + At) & 1023);
            v.ReadArray(e + Ring, ring, 0, 1024);
            var fresh = new List<double>();
            for (int k = at < 0 ? pos : at; k != pos || at < 0 && fresh.Count == 0; k = (k + 1) & 1023)
            {
                if (at < 0) break; // where it starts, there's nothing to go by yet
                if (ring[k] is > 0 and < 10_000_000) fresh.Add(ring[k] / 1000.0);
            }
            at = pos;
            Times.AddRange(fresh);
            if (Times.Count > 2000) Times.RemoveRange(0, Times.Count - 2000);
            return fresh;
        }
        return null;
    }

    /// The frame rate of the slowest one in a hundred.
    public static int Lows(List<double> times)
    {
        if (times.Count < 100) return 0;
        double slow = times.OrderDescending().Take(Math.Max(1, times.Count / 100)).Average();
        return slow > 0 ? (int)Math.Round(1000 / slow) : 0;
    }
}

/// Decides when something is worth a message in the middle of a game. Ordinary stutter never is: there's nothing to do about it.
sealed class Watch
{
    public const int GpuHot = 90, CpuHot = 95;
    double began = -1, gpuSince = -1, cpuSince = -1;
    readonly Queue<bool> bad = []; // the last seconds, and whether the game ran badly in each
    readonly List<int> usual = []; // the frame rate in the last few minutes
    readonly Dictionary<string, double> told = [];
    string now = "";

    /// Once a second, with the time in seconds. What's wrong, or empty; and whether it's new.
    public (string kind, string says, bool fresh) See(double t, int fps, List<double> frames, int? gpu, int? cpu, long video, long videoAll)
    {
        if (began < 0) began = t;
        gpuSince = gpu >= GpuHot ? gpuSince < 0 ? t : gpuSince : gpu >= GpuHot - 3 && now == "gpu" ? gpuSince : -1;
        cpuSince = cpu >= CpuHot ? cpuSince < 0 ? t : cpuSince : cpu >= CpuHot - 3 && now == "cpu" ? cpuSince : -1;
        // Badly: well under what this game usually does here, or several frames in one second that took far longer than the rest.
        double mid = frames.Count > 4 ? frames.Order().ElementAt(frames.Count / 2) : 0;
        int normal = usual.Count >= 30 ? usual.Order().ElementAt(usual.Count / 2) : 0;
        bad.Enqueue(normal > 0 && fps < normal * 0.7 || mid > 0 && frames.Count(f => f > mid * 2.5 && f > mid + 12) >= 3);
        if (bad.Count > 20) bad.Dequeue();
        usual.Add(fps);
        if (usual.Count > 300) usual.RemoveAt(0);
        bool full = videoAll > 0 && video >= videoAll * 0.96;

        string kind = t - began < 60 ? "" : gpuSince >= 0 && t - gpuSince >= 10 ? "gpu" : cpuSince >= 0 && t - cpuSince >= 10 ? "cpu" : full && (bad.Count(b => b) >= 18 || now == "video" && bad.Count(b => b) >= 8) ? "video" : "";
        if (kind != "" && kind != now && told.TryGetValue(kind, out double last) && t - last < 600) kind = "";
        bool fresh = kind != "" && kind != now;
        if (fresh) told[kind] = t;
        now = kind;
        string gb(long b) => (b / (double)(1L << 30)).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
        return (kind, kind switch { "gpu" => $"Graphics card is hot, {gpu}°", "cpu" => $"Processor is hot, {cpu}°", "video" => $"Video memory is almost full, {gb(video)} of {gb(videoAll)} GB", _ => "" }, fresh);
    }
}
