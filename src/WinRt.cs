using System;
using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace Winnow;

/// Shuffle and Repeat are null when the player doesn't let others change them. Repeat is 0 for off, 1 for this song and 2 for everything.
record MediaState(string Title, string Artist, bool Playing, TimeSpan Position, TimeSpan Length, DateTime At, byte[]? Art, string Source, bool CanSeek = false, bool? Shuffle = null, int? Repeat = null);

/// Talks to the Windows Runtime directly to see and control what's playing, so no extra packages are needed.
/// Slot numbers are the method positions in Microsoft's published interface definitions.
sealed unsafe partial class SystemLink
{
    [DllImport("combase")] static extern int RoInitialize(int type);
    [DllImport("combase")] static extern int RoGetActivationFactory(IntPtr cls, ref Guid iid, out IntPtr factory);
    [DllImport("combase", CharSet = CharSet.Unicode)] static extern int WindowsCreateString(string s, int len, out IntPtr h);
    [DllImport("combase")] static extern int WindowsDeleteString(IntPtr h);
    [DllImport("combase")] static extern char* WindowsGetStringRawBuffer(IntPtr h, out uint len);
    [DllImport("shcore")] static extern int CreateStreamOverRandomAccessStream(IntPtr ras, ref Guid iid, out IntPtr stream);

    static Guid MediaStatics = new("2050c4ee-11a0-57de-aed7-c97c70338245");
    static Guid AsyncInfo = new("00000036-0000-0000-c000-000000000046");
    static Guid StreamIid = new("0000000c-0000-0000-c000-000000000046");

    readonly BlockingCollection<Action> work = new();
    IntPtr manager;
    readonly Cover cover = new();
    volatile bool refreshing;

    public event Action<MediaState?>? Media;

    public SystemLink()
    {
        var t = new Thread(() =>
        {
            try { RoInitialize(1); } catch (Exception ex) { Log.Write("winrt init", ex); }
            foreach (var job in work.GetConsumingEnumerable())
                try { job(); } catch (Exception ex) { Log.Write("winrt", ex); }
        })
        { IsBackground = true, Name = "system-link" };
        t.SetApartmentState(ApartmentState.MTA);
        t.Start();
    }

    public void RefreshMedia()
    {
        if (refreshing) return;
        refreshing = true;
        work.Add(() =>
        {
            try { Media?.Invoke(ReadMedia()); } finally { refreshing = false; }
            if (cover.Settling(DateTime.UtcNow)) System.Threading.Tasks.Task.Delay(350).ContinueWith(_ => { if (Watched) RefreshMedia(); });
        });
    }

    /// Whether anyone is looking. While they are, a new song's cover is chased until it's right.
    public volatile bool Watched;
    public void Watch() { Watched = true; work.Add(() => cover.Recheck(DateTime.UtcNow)); RefreshMedia(); }

    public void PlayPause() => Transport(20, 0xB3);
    /// Only pauses: when nothing is playing, it stays that way.
    public void Pause() => work.Add(() =>
    {
        var s = Session();
        if (s == IntPtr.Zero) return;
        try { var op = Get(s, 11); if (op != IntPtr.Zero) { Wait(op, 1500); Marshal.Release(op); } }
        finally { Marshal.Release(s); }
        Thread.Sleep(200);
        Media?.Invoke(ReadMedia());
    });
    public void Next() => Transport(16, 0xB0);
    public void Previous() => Transport(17, 0xB1);

    void Transport(int slot, ushort mediaKey) => work.Add(() =>
    {
        var s = Session();
        if (s != IntPtr.Zero)
        {
            try { var op = Get(s, slot); if (op != IntPtr.Zero) { Wait(op, 1500); Marshal.Release(op); } }
            finally { Marshal.Release(s); }
        }
        else Native.Send(Native.Key(mediaKey, false, true), Native.Key(mediaKey, true, true));
        Thread.Sleep(200);
        Media?.Invoke(ReadMedia());
    });

    /// These say whether the player went along with it, on another thread.
    public void SetShuffle(bool on, Action<bool> done) => Ask((s, op) => ((delegate* unmanaged[Stdcall]<IntPtr, byte, IntPtr*, int>)Slot(s, 23))(s, (byte)(on ? 1 : 0), op), done);
    public void SetRepeat(int mode, Action<bool> done) => Ask((s, op) => ((delegate* unmanaged[Stdcall]<IntPtr, int, IntPtr*, int>)Slot(s, 21))(s, mode, op), done);
    public void Seek(TimeSpan to, Action<bool> done) => Ask((s, op) =>
    {
        long start = 0;
        var line = Get(s, 8);
        if (line != IntPtr.Zero) { start = GetLong(line, 6); Marshal.Release(line); }
        return ((delegate* unmanaged[Stdcall]<IntPtr, long, IntPtr*, int>)Slot(s, 24))(s, start + to.Ticks, op);
    }, done);

    delegate int Request(IntPtr session, IntPtr* op);
    void Ask(Request ask, Action<bool> done) => work.Add(() =>
    {
        bool ok = false;
        var s = Session();
        if (s != IntPtr.Zero)
            try
            {
                IntPtr op = IntPtr.Zero;
                if (ask(s, &op) >= 0 && op != IntPtr.Zero) { ok = Wait(op, 1500) && GetBool(op, 8); Marshal.Release(op); }
            }
            finally { Marshal.Release(s); }
        done(ok);
        Thread.Sleep(200);
        Media?.Invoke(ReadMedia());
    });

    // ---- calling helpers ----
    static void* Slot(IntPtr o, int i) => (*(void***)o)[i];

    static IntPtr Get(IntPtr o, int slot)
    {
        IntPtr r = IntPtr.Zero;
        int hr = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)Slot(o, slot))(o, &r);
        return hr >= 0 ? r : IntPtr.Zero;
    }

    static int GetInt(IntPtr o, int slot)
    {
        int r = 0;
        int hr = ((delegate* unmanaged[Stdcall]<IntPtr, int*, int>)Slot(o, slot))(o, &r);
        return hr >= 0 ? r : -1;
    }

    static bool GetBool(IntPtr o, int slot)
    {
        byte r = 0;
        int hr = ((delegate* unmanaged[Stdcall]<IntPtr, byte*, int>)Slot(o, slot))(o, &r);
        return hr >= 0 && r != 0;
    }

    static long GetLong(IntPtr o, int slot)
    {
        long r = 0;
        int hr = ((delegate* unmanaged[Stdcall]<IntPtr, long*, int>)Slot(o, slot))(o, &r);
        return hr >= 0 ? r : 0;
    }

    static string GetString(IntPtr o, int slot)
    {
        var h = Get(o, slot);
        if (h == IntPtr.Zero) return "";
        var p = WindowsGetStringRawBuffer(h, out uint n);
        var s = new string(p, 0, (int)n);
        WindowsDeleteString(h);
        return s;
    }

    static bool Wait(IntPtr op, int ms)
    {
        if (Marshal.QueryInterface(op, in AsyncInfo, out var info) < 0) return false;
        try
        {
            int status;
            for (int t = 0; (status = GetInt(info, 7)) == 0 && t < ms; t += 5) Thread.Sleep(5);
            return status == 1;
        }
        finally { Marshal.Release(info); }
    }

    /// Runs an async getter and returns its result, or zero.
    static IntPtr Await(IntPtr o, int slot, int ms = 3000)
    {
        var op = Get(o, slot);
        if (op == IntPtr.Zero) return IntPtr.Zero;
        try { return Wait(op, ms) ? Get(op, 8) : IntPtr.Zero; }
        finally { Marshal.Release(op); }
    }

    static IntPtr Factory(string cls, ref Guid iid)
    {
        if (WindowsCreateString(cls, cls.Length, out var h) < 0) return IntPtr.Zero;
        int hr = RoGetActivationFactory(h, ref iid, out var f);
        WindowsDeleteString(h);
        return hr >= 0 ? f : IntPtr.Zero;
    }

    // ---- now playing ----
    IntPtr Session()
    {
        if (manager == IntPtr.Zero)
        {
            var f = Factory("Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager", ref MediaStatics);
            if (f == IntPtr.Zero) return IntPtr.Zero;
            manager = Await(f, 6);
            Marshal.Release(f);
        }
        return manager == IntPtr.Zero ? IntPtr.Zero : Get(manager, 6);
    }

    MediaState? ReadMedia()
    {
        var s = Session();
        if (s == IntPtr.Zero) return null;
        try
        {
            var props = Await(s, 7);
            if (props == IntPtr.Zero) return null;
            try
            {
                string title = GetString(props, 6), artist = GetString(props, 9);
                if (artist == "") artist = GetString(props, 8);
                if (title == "") return null;
                bool playing = false, seek = false;
                bool? shuffle = null;
                int? repeat = null;
                var info = Get(s, 9);
                if (info != IntPtr.Zero)
                {
                    playing = GetInt(info, 7) == 4;
                    var can = Get(info, 6);
                    if (can != IntPtr.Zero)
                    {
                        seek = GetBool(can, 20);
                        if (GetBool(can, 17)) { var on = Get(info, 11); shuffle = on != IntPtr.Zero && GetBool(on, 6); if (on != IntPtr.Zero) Marshal.Release(on); }
                        if (GetBool(can, 18)) { var mode = Get(info, 9); repeat = mode != IntPtr.Zero ? Math.Max(0, GetInt(mode, 6)) : 0; if (mode != IntPtr.Zero) Marshal.Release(mode); }
                        Marshal.Release(can);
                    }
                    Marshal.Release(info);
                }
                long pos = 0, len = 0, at = 0;
                var line = Get(s, 8);
                if (line != IntPtr.Zero) { long start = GetLong(line, 6); len = GetLong(line, 7) - start; pos = GetLong(line, 10) - start; at = GetLong(line, 11); Marshal.Release(line); }
                var art = cover.For(title + "\n" + artist, DateTime.UtcNow, () => ReadArt(props));
                var when = at > 0 && at < DateTime.MaxValue.ToFileTimeUtc() ? DateTime.FromFileTimeUtc(at) : DateTime.UtcNow;
                return new(title, artist, playing, TimeSpan.FromTicks(pos), TimeSpan.FromTicks(Math.Max(0, len)), when, art, GetString(s, 6), seek && len > 0, shuffle, repeat);
            }
            finally { Marshal.Release(props); }
        }
        finally { Marshal.Release(s); }
    }

    static byte[]? ReadArt(IntPtr props)
    {
        var reference = Get(props, 15);
        if (reference == IntPtr.Zero) return null;
        IntPtr ras = IntPtr.Zero, raw = IntPtr.Zero;
        try
        {
            ras = Await(reference, 6);
            if (ras == IntPtr.Zero || CreateStreamOverRandomAccessStream(ras, ref StreamIid, out raw) < 0) return null;
            var stream = (System.Runtime.InteropServices.ComTypes.IStream)Marshal.GetObjectForIUnknown(raw);
            var ms = new MemoryStream();
            var buf = new byte[65536];
            int got = 0;
            do
            {
                stream.Read(buf, buf.Length, (IntPtr)(&got));
                ms.Write(buf, 0, got);
            } while (got > 0 && ms.Length < 20_000_000);
            Marshal.ReleaseComObject(stream);
            return ms.Length > 0 ? ms.ToArray() : null;
        }
        finally
        {
            if (raw != IntPtr.Zero) Marshal.Release(raw);
            if (ras != IntPtr.Zero) Marshal.Release(ras);
            Marshal.Release(reference);
        }
    }
}
