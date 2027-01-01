using System;
using System.Collections.Generic;

namespace Winnow;

/// Reads the text in a picture, with the reader that's part of Windows. Nothing leaves the PC.
sealed unsafe partial class SystemLink
{
    static Guid OcrStatics = new("5bffa85a-3384-3540-9940-699120d428a8");
    static Guid BitmapStatics = new("df0385db-672f-4a9d-806e-c2442f343e86");
    static Guid BufferStatics = new("320b7e22-3cb0-4cdf-8663-1d28910065eb");

    /// The lines it finds, or null when Windows has no reader for your languages. Pixels: blue, green, red and one more byte, from the top.
    public void ReadText(byte[] pixels, int w, int h, Action<List<string>?> done) => work.Add(() =>
    {
        List<string>? res = null;
        try { res = Lines(pixels, w, h); } catch (Exception ex) { Log.Write("reading text", ex); }
        done(res);
    });

    /// The same, and waits for it. Not for the interface's thread.
    public static List<string>? ReadNow(byte[] pixels, int w, int h)
    {
        try { return Lines(pixels, w, h); } catch (Exception ex) { Log.Write("reading text", ex); return null; }
    }

    static List<string>? Lines(byte[] pixels, int w, int h)
    {
        IntPtr ocr = 0, reader = 0, buffers = 0, buffer = 0, bitmaps = 0, bitmap = 0, op = 0, result = 0, lines = 0;
        try
        {
            if ((ocr = Factory("Windows.Media.Ocr.OcrEngine", ref OcrStatics)) == 0) { Log.Write("reading text: no reader"); return null; }
            if ((reader = Get(ocr, 10)) == 0) { Log.Write("reading text: none for these languages"); return null; }
            buffers = Factory("Windows.Security.Cryptography.CryptographicBuffer", ref BufferStatics);
            bitmaps = Factory("Windows.Graphics.Imaging.SoftwareBitmap", ref BitmapStatics);
            if (buffers == 0 || bitmaps == 0) return null;
            fixed (byte* p = pixels) ((delegate* unmanaged[Stdcall]<IntPtr, uint, byte*, IntPtr*, int>)Slot(buffers, 9))(buffers, (uint)pixels.Length, p, &buffer);
            if (buffer == 0) return null;
            int hr = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int, int, int, IntPtr*, int>)Slot(bitmaps, 9))(bitmaps, buffer, 87, w, h, &bitmap); // 87: the pixels as they are here
            if (bitmap == 0) { Log.Write($"reading text: picture {hr:x}"); return null; }
            hr = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr*, int>)Slot(reader, 6))(reader, bitmap, &op);
            if (op == 0 || !Wait(op, 15000) || (result = Get(op, 8)) == 0) { Log.Write($"reading text: {hr:x}"); return null; }
            var res = new List<string>();
            if ((lines = Get(result, 6)) == 0) return res;
            int n = GetInt(lines, 7);
            for (uint i = 0; i < n; i++)
            {
                IntPtr line = 0;
                if (((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)Slot(lines, 6))(lines, i, &line) < 0 || line == 0) continue;
                if (GetString(line, 7).Trim() is { Length: > 0 } s) res.Add(s);
                System.Runtime.InteropServices.Marshal.Release(line);
            }
            return res;
        }
        finally
        {
            foreach (var o in new[] { lines, result, op, bitmap, bitmaps, buffer, buffers, reader, ocr }) if (o != 0) System.Runtime.InteropServices.Marshal.Release(o);
        }
    }
}
