using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace Winnow;

record AudioDevice(string Id, string Name, bool Current, string Icon);
record AppVolume(string Path, string Name, int Level, bool Active);

/// System volume, mute and output device.
static class Audio
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator { }
    [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")] class PolicyClient { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out ICollection list);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IDevice dev);
    }
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICollection { [PreserveSig] int GetCount(out uint n); [PreserveSig] int Item(uint i, out IDevice dev); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        [PreserveSig] int OpenPropertyStore(int mode, out IProps props);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }
    [StructLayout(LayoutKind.Sequential)] struct PropKey { public Guid fmt; public int pid; }
    [StructLayout(LayoutKind.Sequential)] struct PropVar { public ushort vt, a, b, c; public IntPtr p, q; }
    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IProps { [PreserveSig] int GetCount(out uint n); [PreserveSig] int GetAt(uint i, out PropKey k); [PreserveSig] int GetValue(ref PropKey k, out PropVar v); }
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVolume
    {
        [PreserveSig] int _1(IntPtr p); [PreserveSig] int _2(IntPtr p); [PreserveSig] int _3(out uint n); [PreserveSig] int _4(float f, IntPtr g);
        [PreserveSig] int SetScalar(float v, IntPtr ctx);
        [PreserveSig] int _6(out float f);
        [PreserveSig] int GetScalar(out float v);
        [PreserveSig] int _8(uint c, float f, IntPtr g); [PreserveSig] int _9(uint c, float f, IntPtr g); [PreserveSig] int _10(uint c, out float f); [PreserveSig] int _11(uint c, out float f);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, IntPtr ctx);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
    }
    // Windows has no documented way to change the default output. This interface is what every audio switcher uses.
    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicy
    {
        void _1(); void _2(); void _3(); void _4(); void _5(); void _6(); void _7(); void _8(); void _9(); void _10();
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
    }
    [DllImport("ole32")] static extern int PropVariantClear(ref PropVar v);

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISessionManager
    {
        [PreserveSig] int _1(IntPtr g, uint f, out IntPtr c); [PreserveSig] int _2(IntPtr g, uint f, out IntPtr v);
        [PreserveSig] int GetSessionEnumerator(out ISessions list);
    }
    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISessions { [PreserveSig] int GetCount(out int n); [PreserveSig] int GetSession(int i, [MarshalAs(UnmanagedType.IUnknown)] out object s); }
    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISession
    {
        [PreserveSig] int GetState(out int state);
        [PreserveSig] int _2(out IntPtr s); [PreserveSig] int _3(IntPtr s, IntPtr g); [PreserveSig] int _4(out IntPtr s); [PreserveSig] int _5(IntPtr s, IntPtr g);
        [PreserveSig] int _6(out Guid g); [PreserveSig] int _7(IntPtr g, IntPtr c); [PreserveSig] int _8(IntPtr n); [PreserveSig] int _9(IntPtr n);
        [PreserveSig] int _10(out IntPtr s); [PreserveSig] int _11(out IntPtr s);
        [PreserveSig] int GetProcessId(out uint pid);
        [PreserveSig] int IsSystemSounds();
    }
    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISimpleVolume { [PreserveSig] int Set(float v, IntPtr ctx); [PreserveSig] int Get(out float v); }

    static IEnumerable<(ISession session, ISimpleVolume volume, string path, bool active)> Sessions()
    {
        var e = (IEnumerator)new Enumerator();
        if (e.GetDefaultAudioEndpoint(0, 1, out var d) != 0) yield break;
        var iid = typeof(ISessionManager).GUID;
        if (d.Activate(ref iid, 23, IntPtr.Zero, out var o) != 0 || ((ISessionManager)o).GetSessionEnumerator(out var list) != 0) yield break;
        list.GetCount(out int n);
        for (int i = 0; i < n; i++)
        {
            if (list.GetSession(i, out var raw) != 0 || raw is not ISession s || raw is not ISimpleVolume v) continue;
            if (s.IsSystemSounds() == 0 || s.GetState(out int state) != 0 || state == 2 || s.GetProcessId(out uint pid) < 0 || pid == 0) continue;
            string path = Native.ProcessPath(pid);
            if (path != "") yield return (s, v, path, state == 1);
        }
    }

    /// One entry per program that can make sound right now; a browser's many sessions count as one.
    public static List<AppVolume> AppVolumes()
    {
        var res = new List<AppVolume>();
        try
        {
            foreach (var g in Sessions().GroupBy(x => x.path, StringComparer.OrdinalIgnoreCase))
            {
                g.First().volume.Get(out float f);
                string name = "";
                try { name = System.Diagnostics.FileVersionInfo.GetVersionInfo(g.Key).FileDescription ?? ""; } catch { }
                if (name.Trim() == "") name = System.IO.Path.GetFileNameWithoutExtension(g.Key);
                res.Add(new(g.Key, name.Trim(), (int)Math.Round(f * 100), g.Any(x => x.active)));
            }
        }
        catch (Exception ex) { Log.Write("app volumes", ex); }
        return res.OrderByDescending(a => a.Active).ThenBy(a => a.Name).ToList();
    }

    public static void SetApp(string path, int level)
    {
        try { foreach (var s in Sessions()) if (s.path.Equals(path, StringComparison.OrdinalIgnoreCase)) s.volume.Set(Math.Clamp(level, 0, 100) / 100f, IntPtr.Zero); }
        catch (Exception ex) { Log.Write("app volume", ex); }
    }

    static IVolume? Volume()
    {
        var e = (IEnumerator)new Enumerator();
        if (e.GetDefaultAudioEndpoint(0, 1, out var d) != 0) return null;
        var iid = typeof(IVolume).GUID;
        return d.Activate(ref iid, 23, IntPtr.Zero, out var o) == 0 ? (IVolume)o : null;
    }

    public static (int level, bool mute)? Get()
    {
        try
        {
            var v = Volume();
            if (v == null || v.GetScalar(out float f) != 0) return null;
            v.GetMute(out bool m);
            return ((int)Math.Round(f * 100), m);
        }
        catch (Exception ex) { Log.Write("volume", ex); return null; }
    }

    public static void Set(int level)
    {
        try { var v = Volume(); v?.SetScalar(Math.Clamp(level, 0, 100) / 100f, IntPtr.Zero); if (level > 0) v?.SetMute(false, IntPtr.Zero); }
        catch (Exception ex) { Log.Write("volume", ex); }
    }

    public static void Mute(bool on)
    {
        try { Volume()?.SetMute(on, IntPtr.Zero); } catch (Exception ex) { Log.Write("mute", ex); }
    }

    public static List<AudioDevice> Outputs()
    {
        var res = new List<AudioDevice>();
        try
        {
            var e = (IEnumerator)new Enumerator();
            string cur = "";
            if (e.GetDefaultAudioEndpoint(0, 1, out var d) == 0) d.GetId(out cur);
            if (e.EnumAudioEndpoints(0, 1, out var list) != 0) return res;
            list.GetCount(out uint n);
            for (uint i = 0; i < n; i++)
            {
                list.Item(i, out var dev);
                dev.GetId(out string id);
                string name = "Audio device";
                int form = 0;
                if (dev.OpenPropertyStore(0, out var props) == 0)
                {
                    var key = new PropKey { fmt = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 14 };
                    if (props.GetValue(ref key, out var v) == 0)
                    {
                        if (v.vt == 31) name = Marshal.PtrToStringUni(v.p) ?? name;
                        PropVariantClear(ref v);
                    }
                    var shape = new PropKey { fmt = new Guid("1DA5D803-D492-4EDD-8C23-E0C0FFEE7F0E"), pid = 0 }; // what kind of device it says it is
                    if (props.GetValue(ref shape, out var f) == 0 && f.vt == 19) form = (int)(f.p.ToInt64() & 0xFFFF);
                }
                res.Add(new(id, name, id == cur, Guess(name, form)));
            }
            res = Tidy(res);
        }
        catch (Exception ex) { Log.Write("outputs", ex); }
        return res;
    }

    /// A starting icon. Many headsets call themselves speakers, so the name counts first.
    static string Guess(string name, int form)
    {
        bool Says(string words) => System.Text.RegularExpressions.Regex.IsMatch(name, words, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (Says("earbud|buds|airpods|earphone")) return "Earbuds";
        if (Says(@"headset|\bA[1345]0\b|astro|arctis|hyperx|blackshark|kraken|g ?pro x")) return "Headset";
        if (Says("headphone|WH-|QuietComfort")) return "Headphones";
        return form switch { 3 => "Headphones", 5 => "Headset", 9 => "Monitor", _ => "Speaker" };
    }

    /// "Speakers (2- Realtek(R) Audio)" becomes "Speakers"; "Headphones (Arctis 7)" becomes "Arctis 7".
    static List<AudioDevice> Tidy(List<AudioDevice> all)
    {
        (string name, string maker) Short(string full)
        {
            int i = full.IndexOf(" (");
            if (i <= 0 || !full.EndsWith(')')) return (full, "");
            string what = full[..i], by = System.Text.RegularExpressions.Regex.Replace(full[(i + 2)..^1], @"^\d+- ", "").Replace("(R)", "").Replace("(TM)", "").Replace("  ", " ").Trim();
            bool chip = System.Text.RegularExpressions.Regex.IsMatch(by, "Realtek|High Definition|NVIDIA|AMD|Intel|USB Audio|USB PnP|Audio Device", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            bool plain = what is "Speakers" or "Speaker" or "Headphones" or "Headphone" or "Headset" or "Headset Earphone" or "Earphone" or "Digital Output";
            return plain && !chip && by != "" ? (by, what) : (what, by);
        }
        var s = all.Select(d => Short(d.Name)).ToList();
        // Two outputs with the same short name keep the part that tells them apart.
        return all.Select((d, i) => d with { Name = s.Count(x => x.name == s[i].name) > 1 && s[i].maker != "" ? $"{s[i].name}, {s[i].maker}" : s[i].name }).ToList();
    }

    public static bool SetOutput(string id)
    {
        try
        {
            var p = (IPolicy)new PolicyClient();
            int hr = 0;
            for (int role = 0; role < 3; role++) hr |= p.SetDefaultEndpoint(id, role);
            return hr == 0;
        }
        catch (Exception ex) { Log.Write("set output", ex); return false; }
    }
}
