using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Winnow;

record Drive(string Letter, string Name, long Free, bool Card);

/// Drives that can be unplugged.
static class Drives
{
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr sec, uint how, uint flags, IntPtr t);
    [DllImport("kernel32", SetLastError = true)] static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[]? put, int putSize, byte[]? got, int gotSize, out int n, IntPtr o);
    [DllImport("cfgmgr32", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_Interface_List_SizeW(out uint len, ref Guid cls, string? id, uint flags);
    [DllImport("cfgmgr32", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_Interface_ListW(ref Guid cls, string? id, [Out] char[] list, uint len, uint flags);
    [StructLayout(LayoutKind.Sequential)] struct Key { public Guid fmt; public int pid; }
    [DllImport("cfgmgr32", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_Interface_PropertyW(string path, ref Key k, out uint type, byte[] buf, ref int size, uint flags);
    [DllImport("cfgmgr32", CharSet = CharSet.Unicode)] static extern int CM_Locate_DevNodeW(out uint node, string id, uint flags);
    [DllImport("cfgmgr32")] static extern int CM_Get_Parent(out uint parent, uint node, uint flags);
    [DllImport("cfgmgr32", CharSet = CharSet.Unicode)] static extern int CM_Request_Device_EjectW(uint node, out int why, StringBuilder name, int size, uint flags);

    static SafeFileHandle Open(string path, uint access = 0) => CreateFileW(path, access, 3, 0, 3, 0, 0);
    static int Number(SafeFileHandle h) { var b = new byte[12]; return !h.IsInvalid && DeviceIoControl(h, 0x2D1080, null, 0, b, 12, out _, 0) ? BitConverter.ToInt32(b, 4) : -1; }
    static int Bus(SafeFileHandle h) { var b = new byte[1024]; return !h.IsInvalid && DeviceIoControl(h, 0x2D1400, new byte[12], 12, b, b.Length, out int n, 0) && n >= 32 ? BitConverter.ToInt32(b, 28) : -1; }

    public static List<Drive> All()
    {
        var res = new List<Drive>();
        foreach (var d in DriveInfo.GetDrives())
            try
            {
                if (d.DriveType is not (DriveType.Removable or DriveType.Fixed) || !d.IsReady) continue;
                string letter = d.Name[..2];
                using var h = Open(@"\\.\" + letter);
                int bus = Bus(h);
                if (bus is not (4 or 7 or 12 or 13)) continue; // FireWire, USB, and the two kinds of card slot
                res.Add(new(letter, d.VolumeLabel is { Length: > 0 } n ? n : d.DriveType == DriveType.Removable ? "USB drive" : "Drive", d.AvailableFreeSpace, bus is 12 or 13));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return res;
    }

    /// Everything Windows does before saying it's safe to unplug.
    public static bool Eject(Drive d)
    {
        int number;
        using (var h = Open(@"\\.\" + d.Letter)) number = Number(h);
        if (number < 0) return false;
        if (d.Card) // only the card leaves, not the slot
        {
            using var h = Open(@"\\.\" + d.Letter, 0xC0000000);
            if (h.IsInvalid) return false;
            for (int i = 0; !DeviceIoControl(h, 0x90018, null, 0, null, 0, out _, 0); i++) { if (i == 10) return false; System.Threading.Thread.Sleep(150); } // nobody else may be in it
            return DeviceIoControl(h, 0x90020, null, 0, null, 0, out _, 0) && DeviceIoControl(h, 0x2D4808, null, 0, null, 0, out _, 0);
        }
        var disks = new Guid("53f56307-b6bf-11d0-94f2-00a0c91efb8b");
        if (CM_Get_Device_Interface_List_SizeW(out uint len, ref disks, null, 0) != 0 || len < 2) return false;
        var all = new char[len];
        if (CM_Get_Device_Interface_ListW(ref disks, null, all, len, 0) != 0) return false;
        foreach (var path in new string(all).Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            using (var h = Open(path)) if (Number(h) != number) continue;
            var key = new Key { fmt = new("78c34fc8-104a-4aca-9ea4-524d52996e57"), pid = 256 };
            var id = new byte[800];
            int size = id.Length;
            if (CM_Get_Device_Interface_PropertyW(path, ref key, out _, id, ref size, 0) != 0) return false;
            if (CM_Locate_DevNodeW(out uint node, Encoding.Unicode.GetString(id, 0, size).TrimEnd('\0'), 0) != 0 || CM_Get_Parent(out uint parent, node, 0) != 0) return false;
            for (int i = 0; i < 3; i++) // the first time often fails, while Windows is still writing
            {
                var name = new StringBuilder(260);
                if (CM_Request_Device_EjectW(parent, out int why, name, name.Capacity, 0) == 0 && why == 0) return true;
                System.Threading.Thread.Sleep(300);
            }
            return false;
        }
        return false;
    }
}
