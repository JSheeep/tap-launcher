using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Winnow;

/// Connects and disconnects Bluetooth headphones and speakers, the way Windows' own quick settings do: by asking their
/// sound driver. Controllers, mice and keyboards have no such switch. They connect by themselves when turned on.
static class BtAudio
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator { }
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out ICollection list);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IDevice dev);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IDevice dev);
    }
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICollection { [PreserveSig] int GetCount(out uint n); [PreserveSig] int Item(uint i, out IDevice dev); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        [PreserveSig] int OpenPropertyStore(int mode, out IProps props);
    }
    [StructLayout(LayoutKind.Sequential)] struct PropKey { public Guid fmt; public int pid; }
    [StructLayout(LayoutKind.Sequential)] struct PropVar { public ushort vt, a, b, c; public IntPtr p, q; }
    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IProps { [PreserveSig] int GetCount(out uint n); [PreserveSig] int GetAt(uint i, out PropKey k); [PreserveSig] int GetValue(ref PropKey k, out PropVar v); }
    [ComImport, Guid("2A07407E-6497-4A18-9787-32F79BD0D98F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ITopology { [PreserveSig] int GetConnectorCount(out uint n); [PreserveSig] int GetConnector(uint i, out IConnector c); }
    [ComImport, Guid("9C2C4058-23F5-41DE-877A-DF3AF236A09E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IConnector
    {
        [PreserveSig] int _1(out int type); [PreserveSig] int _2(out int flow); [PreserveSig] int _3(IntPtr to); [PreserveSig] int _4(); [PreserveSig] int _5(out int connected); [PreserveSig] int _6(out IntPtr to);
        [PreserveSig] int _7(out IntPtr id);
        [PreserveSig] int GetDeviceIdConnectedTo([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }
    [StructLayout(LayoutKind.Sequential)] struct KsProperty { public Guid set; public uint id, flags; }
    [ComImport, Guid("28F54685-06FD-11D2-B27A-00A0C9223196"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IKsControl { [PreserveSig] int Property(ref KsProperty p, int size, IntPtr data, int dataSize, out int got); }
    [DllImport("ole32")] static extern int PropVariantClear(ref PropVar v);

    static readonly Guid BtAudioSet = new("7FA06C40-B8F6-4C7E-8556-E8C33A12E54D");

    /// Every Bluetooth sound endpoint, connected or not, with the physical device it belongs to and the driver behind it.
    static List<(string box, IDevice driver)> Endpoints()
    {
        var res = new List<(string, IDevice)>();
        var e = (IEnumerator)new Enumerator();
        if (e.EnumAudioEndpoints(2, 1 | 8, out var list) != 0) return res; // in and out, in use or unplugged
        list.GetCount(out uint n);
        for (uint i = 0; i < n; i++)
        {
            if (list.Item(i, out var dev) != 0) continue;
            var iid = typeof(ITopology).GUID;
            if (dev.Activate(ref iid, 23, IntPtr.Zero, out var o) != 0 || o is not ITopology t || t.GetConnector(0, out var c) != 0) continue;
            if (c.GetDeviceIdConnectedTo(out string id) != 0 || id == null || !id.Contains("bth", StringComparison.OrdinalIgnoreCase)) continue;
            string box = "";
            if (dev.OpenPropertyStore(0, out var props) == 0)
            {
                var key = new PropKey { fmt = new Guid("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c"), pid = 2 };
                if (props.GetValue(ref key, out var v) == 0) { if (v.vt == 72 && v.p != IntPtr.Zero) box = Marshal.PtrToStructure<Guid>(v.p).ToString(); PropVariantClear(ref v); }
            }
            if (box != "" && e.GetDevice(id, out var driver) == 0) res.Add((box, driver));
        }
        return res;
    }

    /// The devices this can connect.
    public static HashSet<string> Boxes()
    {
        var res = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try { foreach (var (box, _) in Endpoints()) res.Add(box); } catch (Exception ex) { Log.Write("bluetooth sound", ex); }
        return res;
    }

    /// Only asks. Whether it worked shows up in the device's own state a moment later.
    public static bool Ask(string box, bool connect)
    {
        bool asked = false;
        try
        {
            foreach (var (b, driver) in Endpoints())
            {
                if (!b.Equals(box, StringComparison.OrdinalIgnoreCase)) continue;
                var iid = typeof(IKsControl).GUID;
                if (driver.Activate(ref iid, 23, IntPtr.Zero, out var o) != 0 || o is not IKsControl ks) continue;
                var p = new KsProperty { set = BtAudioSet, id = connect ? 0u : 1u, flags = 1 };
                asked |= ks.Property(ref p, Marshal.SizeOf<KsProperty>(), IntPtr.Zero, 0, out _) >= 0;
            }
        }
        catch (Exception ex) { Log.Write("bluetooth connect", ex); }
        return asked;
    }
}
