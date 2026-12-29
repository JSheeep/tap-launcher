using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace Winnow;

/// What an app had open lately, from the same list its taskbar button would show.
static class Recents
{
    [ComImport, Guid("3c594f9f-9f30-47a1-979a-c9e83d3d0a06"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDocLists { void SetAppID([MarshalAs(UnmanagedType.LPWStr)] string id); [PreserveSig] int GetList(int kind, uint most, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object list); }
    [ComImport, Guid("92CA9DCD-5622-4bba-A805-5E9F541BD8C9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IObjectArray { void GetCount(out uint n); [PreserveSig] int GetAt(uint i, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object item); }
    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem { void BindToHandler(IntPtr bc, ref Guid h, ref Guid iid, out IntPtr p); void GetParent(out IShellItem p); [PreserveSig] int GetDisplayName(uint form, out IntPtr name); }

    static bool broken;

    public static List<string> Of(IEnumerable<string> ids, int most)
    {
        var res = new List<string>();
        foreach (var id in ids)
        {
            if (broken || id == "" || res.Count > 0) break;
            try
            {
                var lists = (IDocLists)Activator.CreateInstance(Type.GetTypeFromCLSID(new("86bec222-30f2-47e0-9f25-60d11cd75c28"), true)!)!;
                lists.SetAppID(id);
                var (many, one) = (typeof(IObjectArray).GUID, typeof(IShellItem).GUID);
                if (lists.GetList(0, 12, ref many, out var found) != 0 || found is not IObjectArray all) continue;
                all.GetCount(out uint n);
                for (uint i = 0; i < n && res.Count < most; i++)
                {
                    if (all.GetAt(i, ref one, out var got) != 0 || got is not IShellItem item || item.GetDisplayName(0x80058000, out var p) != 0) continue; // links to pages and such have no path
                    string path = Marshal.PtrToStringUni(p) ?? "";
                    Marshal.FreeCoTaskMem(p);
                    if (path != "" && !path.StartsWith(@"\\") && (File.Exists(path) || Directory.Exists(path)) && !res.Contains(path)) res.Add(path); // a network drive that's away would take ages
                }
            }
            catch (Exception ex) { Log.Write("recents " + id, ex); broken = ex is InvalidCastException || (uint)ex.HResult == 0x80040154; }
        }
        return res;
    }
}
