using System;
using System.Collections.Generic;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Winnow;

/// How busy and how warm this PC is. What isn't known is null.
record Stat(int? Cpu, int? CpuHeat, int? Gpu, int? GpuHeat, List<(string name, int rpm)> Fans, long MemoryUsed, long Memory, long? VideoUsed, int? Power = null)
{
    public long RamUsed => MemoryUsed;
    public long RamAll => Memory;
}

/// Asks Windows for what it knows, without a driver. A processor's temperature isn't part of that: it comes from MSI Afterburner while that's running.
static unsafe class Stats
{
    [DllImport("kernel32")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [StructLayout(LayoutKind.Sequential)] struct Ram { public uint size, load; public ulong total, free, pages, freePages, space, freeSpace, more; }
    [DllImport("kernel32")] static extern bool GlobalMemoryStatusEx(ref Ram r);
    [DllImport("pdh", CharSet = CharSet.Unicode)] static extern uint PdhOpenQueryW(string? source, IntPtr user, out IntPtr query);
    [DllImport("pdh", CharSet = CharSet.Unicode)] static extern uint PdhAddEnglishCounterW(IntPtr query, string path, IntPtr user, out IntPtr counter);
    [DllImport("pdh")] static extern uint PdhCollectQueryData(IntPtr query);
    [DllImport("pdh", CharSet = CharSet.Unicode)] static extern uint PdhGetFormattedCounterArrayW(IntPtr counter, uint how, ref uint size, out uint count, IntPtr items);
    [DllImport("pdh")] static extern uint PdhCloseQuery(IntPtr query);
    [StructLayout(LayoutKind.Sequential)] struct Counted { public IntPtr name; public uint status; public double value; }

    [StructLayout(LayoutKind.Sequential)] struct Adapter { public uint handle; public uint idLow; public int idHigh; public uint sources; public int present; }
    [StructLayout(LayoutKind.Sequential)] struct Adapters { public uint count; public Adapter* all; }
    [StructLayout(LayoutKind.Sequential)] struct Question { public uint adapter; public int type; public void* data; public uint size; }
    [StructLayout(LayoutKind.Sequential)] struct Perf { public uint index; public ulong memory, most, over, bandwidth, pcie; public uint fan, power, heat; public byte state; }
    [DllImport("gdi32")] static extern int D3DKMTEnumAdapters2(ref Adapters a);
    [DllImport("gdi32")] static extern int D3DKMTQueryAdapterInfo(ref Question q);
    [DllImport("gdi32")] static extern int D3DKMTCloseAdapter(ref uint adapter);

    static readonly object one = new();
    static (long idle, long all) was;
    static IntPtr query, engines, video;

    /// How busy the processor is over this long, in percent. Waits that long too.
    public static int Cpu(int ms)
    {
        if (!GetSystemTimes(out long idle, out long kernel, out long user)) return 0;
        System.Threading.Thread.Sleep(ms);
        if (!GetSystemTimes(out long idle2, out long kernel2, out long user2) || kernel2 + user2 <= kernel + user) return 0;
        return (int)Math.Clamp(100 - (idle2 - idle) * 100 / (kernel2 + user2 - kernel - user), 0, 100);
    }

    /// Takes a few milliseconds, so not for the interface's thread. How busy it is, is since the last time.
    public static Stat Read()
    {
        lock (one)
        {
            int? cpu = null, heat = null, gpu = null, gpuHeat = null;
            long? used = null;
            int? power = null;
            var fans = new List<(string, int)>();
            if (GetSystemTimes(out long idle, out long kernel, out long user))
            {
                long all = kernel + user; // the first includes doing nothing
                if (was.all > 0 && all > was.all) cpu = (int)Math.Clamp(Math.Round(100 - (idle - was.idle) * 100.0 / (all - was.all)), 0, 100);
                was = (idle, all);
            }
            var ram = new Ram { size = (uint)sizeof(Ram) };
            GlobalMemoryStatusEx(ref ram);
            try { (gpu, used) = Busy(); } catch (Exception ex) { Log.Write("graphics use", ex); }
            try { if (Card() is { } c) { gpuHeat = c.heat; if (c.fan > 0) fans.Add(("Graphics", c.fan)); } } catch (Exception ex) { Log.Write("graphics card", ex); }
            foreach (var (name, unit, value) in Afterburner())
            {
                int v = (int)Math.Round(value);
                if (v is <= 0 or > 20000) continue;
                if (name == "CPU temperature" && v < 130) heat = v;
                else if (Regex.IsMatch(name, "^(?:GPU1? )?Power$", RegexOptions.IgnoreCase) && unit == "W" && v < 1500) power = v;
                else if (Regex.IsMatch(name, @"^GPU1? temperature$") && v < 130) gpuHeat = v;
                else if (Regex.IsMatch(name, @"^(?:GPU1 )?Fan tachometer$")) { fans.RemoveAll(f => f.Item1 == "Graphics"); fans.Add(("Graphics", v)); }
            }
            return new(cpu, heat, gpu, gpuHeat, fans, (long)(ram.total - ram.free), (long)ram.total, used, power);
        }
    }

    /// The same numbers Task Manager shows. Every program has its own, and the busiest part of the card counts.
    static (int?, long?) Busy()
    {
        if (query == 0)
        {
            if (PdhOpenQueryW(null, 0, out query) != 0) { query = 0; return (null, null); }
            if (PdhAddEnglishCounterW(query, @"\GPU Engine(*)\Utilization Percentage", 0, out engines) != 0) engines = 0;
            if (PdhAddEnglishCounterW(query, @"\GPU Adapter Memory(*)\Dedicated Usage", 0, out video) != 0) video = 0;
        }
        PdhCollectQueryData(query);
        var parts = Values(engines).Select(v => (part: Regex.Match(v.name, @"luid_\w+?_phys_\d+_eng_\d+").Value, v.value)).Where(v => v.part != "").GroupBy(v => v.part).Select(g => g.Sum(v => v.value)).ToList();
        var most = Values(video);
        return (parts.Count == 0 ? null : (int)Math.Clamp(Math.Round(parts.Max()), 0, 100), most.Count == 0 ? null : (long)most.Max(v => v.value));
    }

    static List<(string name, double value)> Values(IntPtr counter)
    {
        var res = new List<(string, double)>();
        uint size = 0;
        if (counter == 0 || PdhGetFormattedCounterArrayW(counter, 0x200, ref size, out uint n, 0) != 0x800007D2 || size == 0) return res;
        var at = Marshal.AllocHGlobal((int)size);
        try
        {
            if (PdhGetFormattedCounterArrayW(counter, 0x200, ref size, out n, at) == 0)
                for (int i = 0; i < n; i++) { var c = ((Counted*)at)[i]; if (c.status is 0 or 1) res.Add((Marshal.PtrToStringUni(c.name) ?? "", c.value)); }
        }
        finally { Marshal.FreeHGlobal(at); }
        return res;
    }

    /// What the graphics driver tells Windows. The warmest card, when there are two.
    static (int? heat, int fan)? Card()
    {
        var all = stackalloc Adapter[16];
        var list = new Adapters { count = 16, all = all };
        if (D3DKMTEnumAdapters2(ref list) != 0) return null;
        (int? heat, int fan)? res = null;
        for (int i = 0; i < list.count; i++)
        {
            var p = new Perf();
            var q = new Question { adapter = all[i].handle, type = 62, data = &p, size = (uint)sizeof(Perf) };
            if (D3DKMTQueryAdapterInfo(ref q) == 0 && p.heat is > 0 and < 1300 && !(res?.heat > p.heat / 10)) res = ((int)Math.Round(p.heat / 10.0), (int)Math.Min(20000, p.fan));
            D3DKMTCloseAdapter(ref all[i].handle);
        }
        return res;
    }

    [StructLayout(LayoutKind.Sequential)] struct Sizes { public ulong own, fromPc, shared; }
    /// How much memory the largest graphics card has of its own.
    public static long VideoSize()
    {
        var all = stackalloc Adapter[16];
        var list = new Adapters { count = 16, all = all };
        if (D3DKMTEnumAdapters2(ref list) != 0) return 0;
        ulong most = 0;
        for (int i = 0; i < list.count; i++)
        {
            var z = new Sizes();
            var q = new Question { adapter = all[i].handle, type = 3, data = &z, size = (uint)sizeof(Sizes) };
            if (D3DKMTQueryAdapterInfo(ref q) == 0) most = Math.Max(most, z.own);
            D3DKMTCloseAdapter(ref all[i].handle);
        }
        return (long)most;
    }

    /// Where it is, or empty.
    public static string AfterburnerPath
    {
        get
        {
            string usual = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "MSI Afterburner", "MSIAfterburner.exe");
            if (System.IO.File.Exists(usual)) return usual;
            string? said = Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\MSI\Afterburner", "InstallPath", null) as string;
            return said != null && System.IO.File.Exists(said) ? said : "";
        }
    }

    /// MSI Afterburner shares what it measures with any program that wants to show it.
    static List<(string name, string unit, float value)> Afterburner()
    {
        var res = new List<(string, string, float)>();
        try
        {
            using var file = MemoryMappedFile.OpenExisting("MAHMSharedMemory", MemoryMappedFileRights.Read);
            using var v = file.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
            if (v.ReadUInt32(0) != 0x4D41484D) return res; // it's closing
            uint head = v.ReadUInt32(8), n = v.ReadUInt32(12), size = v.ReadUInt32(16);
            if (size < 1304 || n > 500 || head + (long)n * size > v.Capacity) return res;
            var text = new byte[260];
            string Text(long at) { v.ReadArray(at, text, 0, 260); int end = Array.IndexOf(text, (byte)0); return Encoding.Latin1.GetString(text, 0, end < 0 ? 260 : end); }
            for (uint i = 0; i < n; i++)
            {
                long at = head + (long)i * size;
                float value = v.ReadSingle(at + 1300);
                if (float.IsFinite(value) && value < 1e30f) res.Add((Text(at), Text(at + 260), value));
            }
        }
        catch (Exception ex) when (ex is System.IO.FileNotFoundException or UnauthorizedAccessException or System.IO.IOException) { }
        return res;
    }

    public static void LetGo() { lock (one) { if (query != 0) PdhCloseQuery(query); query = 0; was = default; } }

    static string? processor, graphics;
    /// Which one it is, without the words that are on every box.
    public static string Processor => processor ??= Bare(Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", "") as string);
    public static string Graphics
    {
        get
        {
            if (graphics != null) return graphics;
            string best = "";
            long most = -1;
            for (int i = 0; i < 8; i++)
            {
                string key = $@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Class\{{4d36e968-e325-11ce-bfc1-08002be10318}}\{i:0000}";
                if (Microsoft.Win32.Registry.GetValue(key, "DriverDesc", null) is not string name) continue;
                long has = Microsoft.Win32.Registry.GetValue(key, "HardwareInformation.qwMemorySize", null) is long l ? l : 0;
                if (has > most) (best, most) = (name, has);
            }
            return graphics = Bare(best);
        }
    }

    internal static string Bare(string? name) => Regex.Replace(Regex.Replace(name ?? "", @"\((?:R|TM|C)\)|®|™|\b(?:CPU|Processor|\d+-Core|with Radeon Graphics|w/.*)\b|@.*$", "", RegexOptions.IgnoreCase), @"\s+", " ").Trim();
}
