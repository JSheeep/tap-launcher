using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Winnow;

/// Records a part of the screen, and the sound if you like, with the video maker that's part of Windows.
/// Slot numbers are the method positions in Microsoft's published interface definitions.
sealed unsafe class Recorder
{
    [DllImport("mfplat")] static extern int MFStartup(uint version, uint flags);
    [DllImport("mfplat")] static extern int MFShutdown();
    [DllImport("mfplat")] static extern int MFCreateMediaType(out IntPtr type);
    [DllImport("mfplat")] static extern int MFCreateAttributes(out IntPtr a, uint size);
    [DllImport("mfplat")] static extern int MFCreateSample(out IntPtr s);
    [DllImport("mfplat")] static extern int MFCreateMemoryBuffer(uint size, out IntPtr b);
    [DllImport("mfreadwrite", CharSet = CharSet.Unicode)] static extern int MFCreateSinkWriterFromURL(string url, IntPtr stream, IntPtr attributes, out IntPtr writer);
    [DllImport("winmm")] static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm")] static extern uint timeEndPeriod(uint ms);

    static Guid Media(uint n) => new(n, 0, 0x10, 0x80, 0, 0, 0xaa, 0, 0x38, 0x9b, 0x71);
    static readonly Guid major = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), subtype = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"), bitrate = new("20332624-fb0d-4d9e-bd0d-cbf6786c102e"),
        interlace = new("e2724bb8-e676-4806-b4b2-a8d6efb44ccd"), frameSize = new("1652c33d-d6b2-4012-b834-72030849a37d"), frameRate = new("c459a2e8-3d2c-4e44-b132-fee5156c7bb0"), aspect = new("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6"),
        channels = new("37e48bf5-645e-4c5b-89de-ada9e29b696a"), rate = new("5faeeae7-0290-4c31-9e8a-c534f68d9dba"), sampleBits = new("f2deb57f-40fa-4764-aa33-ed4f2d1ff669"),
        bytesPerSecond = new("1aab75c8-cfef-451c-ab95-ac034b8e1731"), block = new("322de230-9eeb-43bd-ab7a-ff412251541d"), hardware = new("a634a91c-822b-41b9-a494-4de4643612b0");
    static readonly Guid video = Media(0x73646976), audio = Media(0x73647561), h264 = Media(0x34363248), nv12 = Media(0x3231564e), aac = Media(0x1610), pcm = Media(1);
    const int Fps = 30, Hz = 48000;

    static void* Slot(IntPtr o, int i) => (*(void***)o)[i];
    static void Ok(int hr, string what) { if (hr < 0) throw new COMException(what, hr); }
    static void Set(IntPtr a, Guid key, uint v) => Ok(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, uint, int>)Slot(a, 21))(a, &key, v), "set");
    static void Set(IntPtr a, Guid key, uint high, uint low) => Ok(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, ulong, int>)Slot(a, 22))(a, &key, (ulong)high << 32 | low), "set");
    static void Set(IntPtr a, Guid key, Guid v) => Ok(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, Guid*, int>)Slot(a, 24))(a, &key, &v), "set");

    readonly ManualResetEventSlim stop = new();
    readonly object gate = new(); // one at a time into the file
    readonly Stopwatch clock = new();
    readonly Thread thread;
    public string Path { get; private set; }
    public TimeSpan Length => clock.Elapsed;
    public int Frames { get; private set; }

    /// Done: on its own thread, with whether there's a video.
    public Recorder(Native.Rc from, bool sound, string path, Action<bool> done)
    {
        Path = path;
        var r = from;
        r.R -= (r.R - r.L) % 2; // video wants even sizes
        r.B -= (r.B - r.T) % 2;
        thread = new Thread(() =>
        {
            bool good = false;
            try { Run(r, sound); good = true; } catch (Exception ex) { Log.Write("recording", ex); }
            if (!good) try { File.Delete(Path); } catch { }
            done(good);
        }) { IsBackground = false, Name = "recording", Priority = ThreadPriority.AboveNormal }; // not cut off halfway when Winnow quits
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
    }

    public void Stop() => stop.Set();
    public void Wait() { stop.Set(); thread.Join(8000); }

    void Run(Native.Rc r, bool sound)
    {
        Ok(MFStartup(0x20070, 0), "start");
        IntPtr writer = 0;
        try
        {
            uint pictures = 0, sounds = 0;
            // The graphics card first. When it won't, Windows' own way always works.
            for (int go = 0; writer == 0; go++)
                try { writer = Begin(r, sound, go == 0, out pictures, out sounds); }
                catch (COMException ex) when (go == 0)
                {
                    Log.Write("recording without the graphics card", ex);
                    string first = Path;
                    Path = Path[..^4] + " 2.mp4"; // the first one can still be held on to
                    try { File.Delete(first); } catch (IOException) { }
                }
            Thread? hearing = null;
            using var canvas = new Shot.Canvas(r);
            clock.Start();
            if (sound) (hearing = new Thread(() => { try { Hear(writer, sounds); } catch (Exception ex) { Log.Write("recording sound", ex); } }) { IsBackground = true, Name = "recording sound" }).Start();
            timeBeginPeriod(1);
            try { See(writer, pictures, canvas); }
            finally { timeEndPeriod(1); stop.Set(); clock.Stop(); hearing?.Join(3000); }
            lock (gate) Ok(((delegate* unmanaged[Stdcall]<IntPtr, int>)Slot(writer, 11))(writer), "finish");
        }
        finally { if (writer != 0) Marshal.Release(writer); MFShutdown(); }
    }

    IntPtr Begin(Native.Rc r, bool sound, bool card, out uint pictures, out uint sounds)
    {
        uint w = (uint)(r.R - r.L), h = (uint)(r.B - r.T);
        IntPtr writer = 0;
        var made = new List<IntPtr>();
        IntPtr Type(Guid kind, Guid sub) { Ok(MFCreateMediaType(out var t), "type"); made.Add(t); Set(t, major, kind); Set(t, subtype, sub); return t; }
        try
        {
            Ok(MFCreateAttributes(out var a, 1), "options");
            made.Add(a);
            if (card) Set(a, hardware, 1);
            Ok(MFCreateSinkWriterFromURL(Path, 0, a, out writer), "file");
            void Stream(IntPtr from, IntPtr to, out uint index)
            {
                uint i;
                Ok(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint*, int>)Slot(writer, 3))(writer, to, &i), "stream");
                Ok(((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr, IntPtr, int>)Slot(writer, 4))(writer, i, from, 0), "format");
                index = i;
            }
            var (vin, vout) = (Type(video, nv12), Type(video, h264));
            foreach (var t in new[] { vin, vout }) { Set(t, frameSize, w, h); Set(t, frameRate, Fps, 1); Set(t, aspect, 1, 1); Set(t, interlace, 2); }
            Set(vout, bitrate, (uint)Math.Clamp(w * (long)h * Fps / 9, 1_500_000, 24_000_000));
            Stream(vin, vout, out pictures);
            sounds = 0;
            if (sound)
            {
                var (ain, aout) = (Type(audio, pcm), Type(audio, aac));
                foreach (var t in new[] { ain, aout }) { Set(t, channels, 2); Set(t, rate, Hz); Set(t, sampleBits, 16); }
                Set(ain, block, 4);
                Set(ain, bytesPerSecond, Hz * 4);
                Set(aout, bytesPerSecond, 24000);
                Stream(ain, aout, out sounds);
            }
            Ok(((delegate* unmanaged[Stdcall]<IntPtr, int>)Slot(writer, 5))(writer), "begin");
            return writer;
        }
        catch { if (writer != 0) Marshal.Release(writer); throw; }
        finally { foreach (var t in made) Marshal.Release(t); }
    }

    delegate void Fill(byte* to);

    void Write(IntPtr writer, uint stream, int size, long at, long length, Fill fill)
    {
        IntPtr sample = 0;
        Ok(MFCreateMemoryBuffer((uint)size, out var buffer), "room");
        try
        {
            byte* p;
            Ok(((delegate* unmanaged[Stdcall]<IntPtr, byte**, uint*, uint*, int>)Slot(buffer, 3))(buffer, &p, null, null), "room");
            fill(p);
            ((delegate* unmanaged[Stdcall]<IntPtr, int>)Slot(buffer, 4))(buffer);
            ((delegate* unmanaged[Stdcall]<IntPtr, uint, int>)Slot(buffer, 6))(buffer, (uint)size);
            Ok(MFCreateSample(out sample), "sample");
            Ok(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)Slot(sample, 42))(sample, buffer), "sample");
            ((delegate* unmanaged[Stdcall]<IntPtr, long, int>)Slot(sample, 36))(sample, at);
            ((delegate* unmanaged[Stdcall]<IntPtr, long, int>)Slot(sample, 38))(sample, length);
            lock (gate) Ok(((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr, int>)Slot(writer, 6))(writer, stream, sample), "write");
        }
        finally { if (sample != 0) Marshal.Release(sample); Marshal.Release(buffer); }
    }

    void See(IntPtr writer, uint stream, Shot.Canvas c)
    {
        long frame = 0;
        var longest = TimeSpan.FromHours(3);
        while (!stop.IsSet && clock.Elapsed < longest)
        {
            long now = clock.ElapsedTicks * 10_000_000 / Stopwatch.Frequency, due = frame * 10_000_000 / Fps;
            if (now < due) { Thread.Sleep((int)Math.Min(15, (due - now) / 10_000)); if (due - now < 10_000) Thread.Yield(); continue; }
            frame = now * Fps / 10_000_000 + 1; // behind? Then skip, and stay in step with the sound
            c.Take(true);
            Frames++;
            Write(writer, stream, c.W * c.H * 3 / 2, now, 10_000_000 / Fps, p => ToNv12((byte*)c.Bits, p, c.W, c.H));
        }
    }

    /// Video keeps brightness for every pixel, and color for every four.
    public static void ToNv12(byte* from, byte* to, int w, int h)
    {
        var (yr, yg, yb, ur, ug, vg, vb) = h >= 720 ? (47, 157, 16, -26, -87, -102, -10) : (66, 129, 25, -38, -74, -94, -18); // the two standards, for large and small video
        IntPtr src = (IntPtr)from, dst = (IntPtr)to; // a lambda can't hold a pointer
        int parts = Math.Clamp(Environment.ProcessorCount / 2, 1, 6);
        Parallel.For(0, parts, n =>
        {
            for (int y = h / 2 * n / parts * 2; y < h / 2 * (n + 1) / parts * 2; y += 2)
            {
                byte* a = (byte*)src + (long)y * w * 4, b = a + w * 4, ya = (byte*)dst + (long)y * w, yb2 = ya + w, uv = (byte*)dst + (long)w * h + (long)(y / 2) * w;
                for (int x = 0; x < w; x += 2, a += 8, b += 8, uv += 2)
                {
                    ya[x] = (byte)((yb * a[0] + yg * a[1] + yr * a[2] + 4224) >> 8);
                    ya[x + 1] = (byte)((yb * a[4] + yg * a[5] + yr * a[6] + 4224) >> 8);
                    yb2[x] = (byte)((yb * b[0] + yg * b[1] + yr * b[2] + 4224) >> 8);
                    yb2[x + 1] = (byte)((yb * b[4] + yg * b[5] + yr * b[6] + 4224) >> 8);
                    int bl = a[0] + a[4] + b[0] + b[4], gr = a[1] + a[5] + b[1] + b[5], rd = a[2] + a[6] + b[2] + b[6];
                    uv[0] = (byte)((ur * rd + ug * gr + 112 * bl + 131584) >> 10);
                    uv[1] = (byte)((112 * rd + vg * gr + vb * bl + 131584) >> 10);
                }
            }
        });
    }

    /// Whatever the PC is playing. Nothing comes in while it's quiet, so the gaps are filled with silence to stay in step.
    void Hear(IntPtr writer, uint stream)
    {
        Audio.Ear? ear = null;
        try { ear = Audio.Listen(Hz); } catch (Exception ex) { Log.Write("nothing to listen to", ex); } // then it's silent, since a promised sound track can't stay empty
        using var _ = ear;
        long written = 0; // moments so far, of which there are Hz a second
        void Put(byte[]? data, int n)
        {
            if (n <= 0) return;
            Write(writer, stream, n * 4, written * 10_000_000 / Hz, n * 10_000_000L / Hz, p => { if (data == null) new Span<byte>(p, n * 4).Clear(); else data.AsSpan(0, n * 4).CopyTo(new Span<byte>(p, n * 4)); });
            written += n;
        }
        while (!stop.IsSet)
        {
            Thread.Sleep(15);
            while (ear?.Read() is { } d) Put(d.data, d.moments);
            long behind = clock.ElapsedMilliseconds * Hz / 1000 - written;
            if (behind > Hz / 5) Put(null, (int)Math.Min(behind - Hz / 20, Hz));
        }
    }
}
