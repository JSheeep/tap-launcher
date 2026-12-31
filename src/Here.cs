using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace Winnow;

/// Where this PC is, from Windows' own location service. Only asked when you chose that for the weather.
static class Here
{
    /// Has to start on the thread of the window, since Windows may ask you about it.
    public static Task<City> Find()
    {
        var asked = SystemLink.AskWhere();
        return Task.Run(() =>
        {
            var (lat, lon) = SystemLink.Where(asked);
            return Towns.Near(lat, lon);
        });
    }
}

/// Names for places, from a list that comes with Winnow, so nobody has to be asked what's near you.
static class Towns
{
    public static City Near(double lat, double lon)
    {
        double best = double.MaxValue, wide = Math.Cos(lat * Math.PI / 180);
        string name = "", region = "";
        using var s = new StreamReader(typeof(Towns).Assembly.GetManifestResourceStream("towns.txt")!);
        var regions = new System.Collections.Generic.List<string>();
        s.ReadLine();
        while (s.ReadLine() is { Length: > 0 } r) regions.Add(r);
        while (s.ReadLine() is { } l)
        {
            // Read backwards, so most of them are done after one number.
            int c = l.LastIndexOf('\t'), b = l.LastIndexOf('\t', c - 1), a = l.IndexOf('\t');
            double down = int.Parse(l.AsSpan(b + 1, c - b - 1)) / 100.0 - lat;
            if (Math.Abs(down) > 0.6) continue;
            double over = (int.Parse(l.AsSpan(c + 1)) / 100.0 - lon + 540) % 360 - 180;
            double far = down * down + over * wide * over * wide;
            if (far >= best || far > 0.36) continue; // about 65 kilometers
            (best, name, region) = (far, l[..a], regions[int.Parse(l.AsSpan(a + 1, b - a - 1))].Trim('\t').Replace("\t", ", "));
        }
        return new() { Name = name != "" ? name : "Your location", Region = region, Lat = Math.Round(lat, 2), Lon = Math.Round(lon, 2) };
    }
}

sealed unsafe partial class SystemLink
{
    [DllImport("combase")] static extern int RoActivateInstance(IntPtr cls, out IntPtr made);
    static Guid WhereStatics = new("9a8e7571-2df5-4591-9f87-eb5fd894e9b7"), Locator = new("a9c3bf62-4524-4989-8aa9-de019d2e551f");
    const string locator = "Windows.Devices.Geolocation.Geolocator";

    public static volatile string LastState = "";
    public static IntPtr AskWhere()
    {
        var f = Factory(locator, ref WhereStatics);
        if (f == IntPtr.Zero) return IntPtr.Zero;
        try { return Get(f, 6); } finally { Marshal.Release(f); }
    }

    /// UnauthorizedAccessException when Windows, or you, said no.
    public static (double lat, double lon) Where(IntPtr asked)
    {
        if (asked == IntPtr.Zero) throw new IOException("no location service");
        LastState = "asking";
        try { if (!Wait(asked, 45_000) || GetInt(asked, 8) != 1) throw new UnauthorizedAccessException("location isn't allowed"); }
        finally { Marshal.Release(asked); }
        if (WindowsCreateString(locator, locator.Length, out var h) < 0) throw new IOException("no name");
        int hr = RoActivateInstance(h, out var made);
        WindowsDeleteString(h);
        if (hr < 0) throw new IOException($"no locator 0x{hr:X8}");
        LastState = "allowed, looking";
        IntPtr me = IntPtr.Zero, op = IntPtr.Zero, place = IntPtr.Zero, spot = IntPtr.Zero;
        try
        {
            if ((hr = Marshal.QueryInterface(made, in Locator, out me)) < 0) throw new IOException($"no locator 0x{hr:X8}");
            hr = ((delegate* unmanaged[Stdcall]<IntPtr, long, long, IntPtr*, int>)Slot(me, 14))(me, TimeSpan.FromMinutes(30).Ticks, TimeSpan.FromSeconds(12).Ticks, &op);
            if (hr == unchecked((int)0x80070005)) throw new UnauthorizedAccessException("location is off");
            if (hr < 0 || !Wait(op, 15_000)) throw new IOException($"no location 0x{hr:X8}");
            place = Get(op, 8);
            if (place == IntPtr.Zero || (spot = Get(place, 6)) == IntPtr.Zero) throw new IOException("empty location");
            double lat = GetDouble(spot, 6), lon = GetDouble(spot, 7);
            if (double.IsNaN(lat) || double.IsNaN(lon) || lat == 0 && lon == 0) throw new IOException("empty location");
            return (lat, lon);
        }
        finally { foreach (var p in new[] { spot, place, op, me, made }) if (p != IntPtr.Zero) Marshal.Release(p); }
    }

    static double GetDouble(IntPtr o, int slot)
    {
        double r = 0;
        int hr = ((delegate* unmanaged[Stdcall]<IntPtr, double*, int>)Slot(o, slot))(o, &r);
        return hr >= 0 ? r : double.NaN;
    }
}
