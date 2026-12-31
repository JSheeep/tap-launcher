using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace Winnow;

/// Refresh rate, HDR and brightness of the monitor the launcher is on.
static class Display
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MonitorInfoEx { public int size; public Native.Rc monitor, work; public uint flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string device; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DevMode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string name;
        public ushort specVersion, driverVersion, size, driverExtra; public uint fields;
        public int x, y; public uint orientation, fixedOutput;
        public short color, duplex, yRes, ttOption, collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string form;
        public ushort logPixels; public uint bits, width, height, flags, frequency;
        public uint icmMethod, icmIntent, mediaType, dither, r1, r2, panW, panH;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct PhysicalMonitor { public IntPtr handle; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string text; }

    [DllImport("user32")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfoW(IntPtr mon, ref MonitorInfoEx mi);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettingsW(string dev, int mode, ref DevMode dm);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int ChangeDisplaySettingsExW(string dev, ref DevMode dm, IntPtr h, uint flags, IntPtr l);
    [DllImport("user32")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32")] static extern int QueryDisplayConfig(uint flags, ref uint np, byte[] paths, ref uint nm, byte[] modes, IntPtr topology);
    [DllImport("user32")] static extern int DisplayConfigGetDeviceInfo(byte[] packet);
    [DllImport("user32")] static extern int DisplayConfigSetDeviceInfo(byte[] packet);
    [DllImport("dxva2")] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr mon, out uint n);
    [DllImport("dxva2", CharSet = CharSet.Unicode)] static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr mon, uint n, [Out] PhysicalMonitor[] list);
    [DllImport("dxva2")] static extern bool DestroyPhysicalMonitor(IntPtr h);
    [DllImport("dxva2")] static extern bool GetMonitorBrightness(IntPtr h, out uint min, out uint cur, out uint max);
    [DllImport("dxva2")] static extern bool SetMonitorBrightness(IntPtr h, uint v);

    delegate bool MonitorProc(IntPtr mon, IntPtr dc, IntPtr rect, IntPtr l);
    [DllImport("user32")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorProc f, IntPtr l);

    /// The monitor with this device name, or zero when it isn't connected.
    public static IntPtr Find(string device)
    {
        IntPtr res = IntPtr.Zero;
        if (device != "") EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (m, _, _, _) => { if (Device(m) != device) return true; res = m; return false; }, IntPtr.Zero);
        return res;
    }

    public static List<IntPtr> All() { var res = new List<IntPtr>(); EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (m, _, _, _) => { res.Add(m); return true; }, IntPtr.Zero); return res; }
    public static IntPtr Monitor(IntPtr window) => MonitorFromWindow(window, 2);

    public static string Device(IntPtr mon)
    {
        var mi = new MonitorInfoEx { size = Marshal.SizeOf<MonitorInfoEx>() };
        return GetMonitorInfoW(mon, ref mi) ? mi.device : "";
    }

    static DevMode Mode() => new() { size = (ushort)Marshal.SizeOf<DevMode>() };

    public static int Rate(IntPtr mon)
    {
        var m = Mode();
        return EnumDisplaySettingsW(Device(mon), -1, ref m) ? (int)m.frequency : 0;
    }

    /// Rates Windows says this monitor supports at its current resolution.
    public static List<int> Rates(IntPtr mon)
    {
        string dev = Device(mon);
        DevMode now = Mode(), m = Mode();
        var res = new SortedSet<int>();
        if (!EnumDisplaySettingsW(dev, -1, ref now)) return [];
        for (int i = 0; EnumDisplaySettingsW(dev, i, ref m); i++)
            if (m.width == now.width && m.height == now.height && m.bits == now.bits && m.frequency > 1) res.Add((int)m.frequency);
        return res.Reverse().ToList();
    }

    /// Unless it's to be saved, the change lasts only until it's undone or the PC restarts.
    public static bool SetRate(string dev, int hz, bool save)
    {
        var m = Mode();
        if (!EnumDisplaySettingsW(dev, -1, ref m)) return false;
        m.frequency = (uint)hz;
        m.fields = 0x400000 | 0x80000 | 0x100000 | 0x40000; // rate, width, height, color depth
        if (ChangeDisplaySettingsExW(dev, ref m, IntPtr.Zero, 2, IntPtr.Zero) != 0) return false; // ask first
        return ChangeDisplaySettingsExW(dev, ref m, IntPtr.Zero, save ? 1u : 0, IntPtr.Zero) == 0;
    }

    static byte[] Packet(int type, int size, byte[] path, int adapterAt)
    {
        var b = new byte[size];
        BitConverter.GetBytes(type).CopyTo(b, 0);
        BitConverter.GetBytes(size).CopyTo(b, 4);
        Array.Copy(path, adapterAt, b, 8, 12); // adapter, then source or target id
        return b;
    }

    /// Null when the monitor can't do HDR.
    static (byte[] path, bool on)? Hdr(IntPtr mon)
    {
        string dev = Device(mon);
        if (GetDisplayConfigBufferSizes(2, out uint np, out uint nm) != 0) return null;
        byte[] paths = new byte[np * 72], modes = new byte[nm * 64];
        if (QueryDisplayConfig(2, ref np, paths, ref nm, modes, IntPtr.Zero) != 0) return null;
        for (int i = 0; i < np; i++)
        {
            var path = paths.AsSpan(i * 72, 72).ToArray();
            var name = Packet(1, 84, path, 0);
            if (DisplayConfigGetDeviceInfo(name) != 0 || Encoding.Unicode.GetString(name, 20, 64).TrimEnd('\0') != dev) continue;
            var info = Packet(9, 32, path, 20);
            if (DisplayConfigGetDeviceInfo(info) != 0) return null;
            int bits = BitConverter.ToInt32(info, 20);
            return (bits & 1) != 0 ? (path, (bits & 2) != 0) : null;
        }
        return null;
    }

    public static bool? HdrOn(IntPtr mon)
    {
        try { return Hdr(mon)?.on; } catch (Exception ex) { Log.Write("hdr", ex); return null; }
    }

    public static bool SetHdr(IntPtr mon, bool on)
    {
        try
        {
            if (Hdr(mon) is not { } h) return false;
            var p = Packet(10, 24, h.path, 20);
            p[20] = (byte)(on ? 1 : 0);
            return DisplayConfigSetDeviceInfo(p) == 0;
        }
        catch (Exception ex) { Log.Write("set hdr", ex); return false; }
    }

    /// Asks the monitor itself, which can take a moment. Null when it doesn't answer.
    public static int? Brightness(IntPtr mon, int? set = null)
    {
        try
        {
            if (!GetNumberOfPhysicalMonitorsFromHMONITOR(mon, out uint n) || n == 0) return null;
            var list = new PhysicalMonitor[n];
            if (!GetPhysicalMonitorsFromHMONITOR(mon, n, list)) return null;
            int? res = null;
            foreach (var m in list)
            {
                if (GetMonitorBrightness(m.handle, out uint min, out uint cur, out uint max) && max > min)
                {
                    if (set is { } v) { cur = min + (uint)Math.Round((max - min) * Math.Clamp(v, 0, 100) / 100.0); SetMonitorBrightness(m.handle, cur); }
                    res ??= (int)Math.Round((cur - min) * 100.0 / (max - min));
                }
                DestroyPhysicalMonitor(m.handle);
            }
            return res;
        }
        catch (Exception ex) { Log.Write("brightness", ex); return null; }
    }
}

/// Box tells physical devices apart. CanConnect: whether it can be connected from this side.
/// Own: it has its own USB receiver or base, so Windows' Bluetooth has nothing to do with it.
/// Silent: its base is plugged in but didn't say anything about it.
record BtDevice(string Name, bool Connected, int? Battery, string Box, bool CanConnect, string Kind = "", bool Charging = false, bool Own = false, bool Silent = false);

/// Paired Bluetooth devices, with battery level for the ones that report it to Windows.
static class Bluetooth
{
    [StructLayout(LayoutKind.Sequential)] struct DevInfo { public int size; public Guid cls; public uint inst; public IntPtr res; }
    [StructLayout(LayoutKind.Sequential)] struct Key { public Guid fmt; public uint pid; }
    [DllImport("setupapi", CharSet = CharSet.Unicode)] static extern IntPtr SetupDiGetClassDevsW(IntPtr cls, string? enumerator, IntPtr parent, uint flags);
    [DllImport("setupapi")] static extern bool SetupDiEnumDeviceInfo(IntPtr set, uint i, ref DevInfo d);
    [DllImport("setupapi")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    [DllImport("setupapi", CharSet = CharSet.Unicode)] static extern bool SetupDiGetDeviceInstanceIdW(IntPtr set, ref DevInfo d, StringBuilder id, int size, out int need);
    [DllImport("setupapi")] static extern bool SetupDiGetDevicePropertyW(IntPtr set, ref DevInfo d, ref Key k, out uint type, byte[] buf, int size, out int need, uint flags);

    static byte[]? Prop(IntPtr set, ref DevInfo d, string fmt, uint pid)
    {
        var k = new Key { fmt = new Guid(fmt), pid = pid };
        var buf = new byte[1024];
        return SetupDiGetDevicePropertyW(set, ref d, ref k, out _, buf, buf.Length, out int n, 0) && n > 0 ? buf[..n] : null;
    }

    public static List<BtDevice> Devices()
    {
        var found = new List<(string name, bool on, string box)>();
        var battery = new Dictionary<string, int>();
        try
        {
            foreach (var bus in new[] { "BTHENUM", "BTHLE" })
            {
                var set = SetupDiGetClassDevsW(IntPtr.Zero, bus, IntPtr.Zero, 6);
                if (set == -1) continue;
                var d = new DevInfo { size = Marshal.SizeOf<DevInfo>() };
                for (uint i = 0; SetupDiEnumDeviceInfo(set, i, ref d); i++)
                {
                    var id = new StringBuilder(400);
                    SetupDiGetDeviceInstanceIdW(set, ref d, id, id.Capacity, out _);
                    string box = Prop(set, ref d, "8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c", 2) is { Length: 16 } g ? new Guid(g).ToString() : id.ToString();
                    if (Prop(set, ref d, "104ea319-6ee2-4701-bd47-8ddbf425bbe5", 2) is { } b && b[0] <= 100) battery[box] = b[0];
                    if (!id.ToString().StartsWith(bus + @"\DEV_", StringComparison.OrdinalIgnoreCase)) continue;
                    string name = Prop(set, ref d, "a45c254e-df1c-4efd-8020-67d146a850e0", 14) is { } s ? Encoding.Unicode.GetString(s).TrimEnd('\0') : "";
                    bool on = Prop(set, ref d, "83da6326-97a6-4088-9453-a1923f573b29", 15) is { } c && c[0] != 0;
                    if (name != "") found.Add((name, on, box));
                }
                SetupDiDestroyDeviceInfoList(set);
            }
        }
        catch (Exception ex) { Log.Write("bluetooth", ex); }
        var sound = found.Count > 0 ? BtAudio.Boxes() : [];
        return found.GroupBy(f => f.name).Select(g => new BtDevice(g.Key, g.Any(x => x.on), g.Select(x => battery.TryGetValue(x.box, out int b) ? b : (int?)null).FirstOrDefault(b => b != null),
                        g.Select(x => x.box).FirstOrDefault(sound.Contains) ?? g.First().box, g.Any(x => sound.Contains(x.box))))
                    .OrderByDescending(d => d.Connected).ThenBy(d => d.Name).ToList();
    }
}
