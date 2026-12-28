using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Winnow;

/// Finds wireless receivers and bases, and asks them for battery levels.
static class Receivers
{
    static readonly object one = new();
    static readonly HashSet<string> said = [];

    /// Can take a few seconds. Null when the last answer is newer than `age`, or another look is still going on.
    public static List<BtDevice>? Look(TimeSpan age)
    {
        if (!System.Threading.Monitor.TryEnter(one)) return null;
        try
        {
            if (Environment.TickCount64 - looked < age.TotalMilliseconds) return null;
            var (hub, taken) = Hub();
            HubIsOpen = hub != null;
            var res = hub ?? [];
            foreach (var box in HidPort.Paths().Where(p => Dongles.Known(p.vendor, p.product) && !taken.Contains((p.vendor, p.product))).GroupBy(p => (p.vendor, p.product)))
            {
                var ports = box.Select(p => HidPort.Open(p.path, p.vendor, p.product)).OfType<HidPort>().ToList();
                try
                {
                    var found = Dongles.Read(ports);
                    foreach (var c in found) res.Add(new(c.Name, !c.Off, c.Level, "", false, c.Kind, c.Charging, true, c.Silent));
                    string note = $"{box.Key.vendor:x4}:{box.Key.product:x4} {(found.Count == 0 || found[0].Silent ? $"no answer, {ports.Count} of {box.Count()} channels open: " + string.Join(" ", ports.Select(p => p.About + (p.Heard.Count > 0 ? " heard " + string.Join(",", p.Heard) : " heard nothing"))) : string.Join(", ", found.Select(c => c.Name + (c.Off ? " off" : " answers"))))}";
                    lock (said) if (said.Add(note)) Log.Write("receiver " + note);
                }
                catch (Exception ex) { Log.Write("receiver", ex); }
                finally { foreach (var p in ports) p.Dispose(); }
            }
            looked = Environment.TickCount64;
            return res.OrderByDescending(d => d.Connected).ThenBy(d => d.Name).ToList();
        }
        catch (Exception ex) { Log.Write("receivers", ex); return null; }
        finally { System.Threading.Monitor.Exit(one); }
    }
    static long looked = -3_600_000;

    /// Battery Hub, if it's running, reads far more models than Winnow does and gives its own alerts.
    public static volatile bool HubIsOpen;

    /// What Battery Hub last read. Two programs asking the same device can take each other's answers, so those are left to it.
    static (List<BtDevice>? list, HashSet<(int, int)> taken) Hub()
    {
        var taken = new HashSet<(int, int)>();
        var running = Process.GetProcessesByName("Battery Hub");
        foreach (var p in running) p.Dispose();
        if (running.Length == 0) return (null, taken);
        try
        {
            string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "battery-hub", "battery-hub.json");
            using var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return (FromHub(s, DateTimeOffset.UtcNow, taken), taken);
        }
        catch (Exception ex) { Log.Write("battery hub", ex); taken.Clear(); return (null, taken); }
    }

    public static List<BtDevice> FromHub(Stream file, DateTimeOffset now, HashSet<(int, int)> taken)
    {
        var res = new List<BtDevice>();
        using var doc = JsonDocument.Parse(file);
        foreach (var entry in doc.RootElement.GetProperty("devices").EnumerateObject())
        {
            var d = entry.Value;
            string Word(string key) => d.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()!.Trim() : "";
            bool Is(string key) => d.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.True;
            var id = entry.Name.Split(':');
            if (Word("driverId") == "system" || id.Length < 2 || !int.TryParse(id[0], out int vendor) || !int.TryParse(id[1], out int product)) continue; // Windows knows those
            taken.Add((vendor, product));
            if (Is("hidden")) continue;
            string name = Word("customName"), maker = Word("manufacturer");
            if (name == "")
            {
                name = Word("product");
                if (name == "A50") name = "Astro A50";
                else if (maker != "" && !name.Contains(maker, StringComparison.OrdinalIgnoreCase)) name = maker + " " + name;
            }
            if (name == "") continue;
            int? level = null;
            bool charging = false, on = false;
            if (d.TryGetProperty("lastReading", out var r) && r.ValueKind == JsonValueKind.Object && r.TryGetProperty("capacity", out var c) && c.TryGetDouble(out double full))
            {
                level = (int)Math.Clamp(Math.Round(full), 0, 100);
                charging = r.TryGetProperty("charging", out var ch) && ch.ValueKind == JsonValueKind.True;
                on = Is("online") && d.TryGetProperty("lastReadingAt", out var at) && at.TryGetDouble(out double ms) && now.ToUnixTimeMilliseconds() - ms < 40 * 60_000;
            }
            res.Add(new(name, on, on ? level : null, "", false, Word("deviceType"), on && charging, true));
        }
        return res;
    }
}

/// A real USB channel.
sealed unsafe class HidPort : Port, IDisposable
{
    [StructLayout(LayoutKind.Sequential)] struct Caps
    {
        public ushort usage, page, inLen, outLen, featureLen;
        public fixed ushort rest[27];
    }
    [DllImport("hid")] static extern void HidD_GetHidGuid(out Guid g);
    [DllImport("hid")] static extern bool HidD_GetPreparsedData(IntPtr h, out IntPtr data);
    [DllImport("hid")] static extern bool HidD_FreePreparsedData(IntPtr data);
    [DllImport("hid")] static extern int HidP_GetCaps(IntPtr data, out Caps caps);
    [DllImport("hid")] static extern bool HidD_GetProductString(IntPtr h, byte* text, uint size);
    [DllImport("hid")] static extern bool HidD_SetFeature(IntPtr h, byte* report, uint size);
    [DllImport("hid")] static extern bool HidD_GetFeature(IntPtr h, byte* report, uint size);
    [DllImport("cfgmgr32", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_Interface_List_SizeW(out uint len, ref Guid cls, string? id, uint flags);
    [DllImport("cfgmgr32", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_Interface_ListW(ref Guid cls, string? id, [Out] char[] list, uint len, uint flags);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr CreateFileW(string path, uint access, uint share, IntPtr sec, uint how, uint flags, IntPtr template);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr CreateEventW(IntPtr sec, bool manual, bool set, string? name);
    [DllImport("kernel32", SetLastError = true)] static extern bool ReadFile(IntPtr h, byte* buf, uint size, uint* got, Wait* o);
    [DllImport("kernel32", SetLastError = true)] static extern bool WriteFile(IntPtr h, byte* buf, uint size, uint* put, Wait* o);
    [DllImport("kernel32")] static extern bool GetOverlappedResult(IntPtr h, Wait* o, out uint n, bool wait);
    [DllImport("kernel32")] static extern bool CancelIoEx(IntPtr h, Wait* o);
    [DllImport("kernel32")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
    [StructLayout(LayoutKind.Sequential)] struct Wait { public IntPtr a, b; public ulong offset; public IntPtr done; }

    readonly IntPtr file, done;
    readonly int inLen, outLen, featureLen;
    bool readable;
    public string About => $"{Page:x4}/{Usage:x} in {inLen} out {outLen}{(readable ? "" : " closed")}";

    /// Every connected USB channel, with the ids of the device it belongs to. Nothing is opened for this.
    public static List<(string path, int vendor, int product)> Paths()
    {
        HidD_GetHidGuid(out var cls);
        if (CM_Get_Device_Interface_List_SizeW(out uint len, ref cls, null, 0) != 0 || len < 2) return [];
        var all = new char[len];
        if (CM_Get_Device_Interface_ListW(ref cls, null, all, len, 0) != 0) return [];
        return new string(all).Split('\0', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => (p, m: Regex.Match(p, "vid_([0-9a-f]{4})&pid_([0-9a-f]{4})", RegexOptions.IgnoreCase)))
            .Where(x => x.m.Success).Select(x => (x.p, Convert.ToInt32(x.m.Groups[1].Value, 16), Convert.ToInt32(x.m.Groups[2].Value, 16))).ToList();
    }

    public static HidPort? Open(string path, int vendor, int product)
    {
        var h = CreateFileW(path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
        bool full = h != -1;
        if (!full) h = CreateFileW(path, 0, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero); // Windows keeps mice and keyboards to itself, except for features
        if (h == -1) return null;
        if (!HidD_GetPreparsedData(h, out var data)) { CloseHandle(h); return null; }
        bool ok = HidP_GetCaps(data, out var caps) == 0x110000;
        HidD_FreePreparsedData(data);
        if (!ok) { CloseHandle(h); return null; }
        return new HidPort(h, caps) { Vendor = vendor, Product = product, readable = full };
    }

    HidPort(IntPtr h, Caps c)
    {
        file = h;
        done = CreateEventW(IntPtr.Zero, true, false, null);
        (Page, Usage, inLen, outLen, featureLen) = (c.page, c.usage, c.inLen, c.outLen, c.featureLen);
        var text = stackalloc byte[256];
        if (HidD_GetProductString(h, text, 254)) Name = new string((char*)text, 0, 127).Split('\0')[0];
    }

    byte[]? Move(byte[]? send, int size, int ms)
    {
        if (size == 0) return null;
        // Kept outside .NET's memory, because Windows writes here while we wait.
        byte* room = (byte*)NativeMemory.AllocZeroed((nuint)(size + sizeof(Wait)));
        try
        {
            var o = (Wait*)room;
            byte* buf = room + sizeof(Wait);
            o->done = done;
            send?.AsSpan(0, Math.Min(size, send.Length)).CopyTo(new Span<byte>(buf, size));
            bool now = send != null ? WriteFile(file, buf, (uint)size, null, o) : ReadFile(file, buf, (uint)size, null, o);
            if (!now)
            {
                if (Marshal.GetLastWin32Error() != 997) { System.Threading.Thread.Sleep(Math.Min(ms, 50)); return null; }
                if (WaitForSingleObject(done, (uint)ms) != 0) CancelIoEx(file, o);
            }
            // Waits until Windows is finished with the memory, whether it arrived or was cancelled.
            return GetOverlappedResult(file, o, out uint n, true) ? new Span<byte>(buf, (int)Math.Min(n, (uint)size)).ToArray() : null;
        }
        finally { NativeMemory.Free(room); }
    }

    public override bool Write(byte[] report) => Move(report, outLen, 1000) != null;
    public override byte[]? Read(int ms) => Move(null, inLen, ms);

    public override bool SetFeature(byte[] report)
    {
        if (featureLen == 0) return false;
        var full = new byte[Math.Max(featureLen, report.Length)];
        report.CopyTo(full, 0);
        fixed (byte* p = full) return HidD_SetFeature(file, p, (uint)full.Length);
    }

    public override byte[]? GetFeature(byte id, int size)
    {
        if (featureLen == 0) return null;
        var full = new byte[Math.Max(featureLen, size)];
        full[0] = id;
        fixed (byte* p = full) return HidD_GetFeature(file, p, (uint)full.Length) ? full : null;
    }

    public void Dispose() { CloseHandle(file); CloseHandle(done); }
}
