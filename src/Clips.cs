using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Winnow;

/// Something you copied: text, or a picture.
sealed class Clip
{
    public string Text { get; set; } = "";
    public DateTime At { get; set; }
    public bool Pin { get; set; }
    public string App { get; set; } = "";      // the program it came from
    public string Picture { get; set; } = "";  // its name, when it's one
    public int W { get; set; }
    public int H { get; set; }
    public bool Files { get; set; }            // the text is where they are, one on each line
    public string Name { get; set; } = "";     // one you gave it
    [JsonIgnore] public byte[]? Png;           // only while it isn't on the disk
    [JsonIgnore] public BitmapSource? Small;
    [JsonIgnore] public bool Asked;
    [JsonIgnore] public bool IsPicture => Picture != "";
    [JsonIgnore] public string Key => IsPicture ? Picture : Text;
}

/// What you've copied, newest first. In memory only, unless you chose to keep it longer or pinned something. What's kept is encrypted for your Windows account.
/// Everything here is for the interface's thread, apart from what's marked.
static class Clips
{
    const int Longest = 200_000, LargestPicture = 12_000_000;
    public static readonly List<Clip> All = [];
    static Config cfg = new();
    static int Most => cfg.ClipDays > 0 ? 1000 : 60;
    static int MostPictures => cfg.ClipDays > 0 ? 60 : 12;
    static string Index => Path.Combine(Config.Folder, "clips.dat");
    static string Folder => Path.Combine(Config.Folder, "clips");
    static string FileOf(Clip c) => Path.Combine(Folder, c.Picture + ".dat");
    static bool Stays(Clip c) => cfg.KeepClips && (c.Pin || cfg.ClipDays > 0);
    public static event Action? Changed;

    /// Programs whose whole job is secrets. Most of them say so themselves, but not all.
    static readonly HashSet<string> secret = new(StringComparer.OrdinalIgnoreCase) { "1password", "bitwarden", "keepass", "keepassxc", "dashlane", "lastpass", "proton pass", "protonpass", "nordpass", "roboform", "enpass" };

    [DllImport("user32")] public static extern bool AddClipboardFormatListener(IntPtr h);
    [DllImport("user32")] public static extern bool RemoveClipboardFormatListener(IntPtr h);

    static string Front()
    {
        Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out uint pid);
        return pid == Environment.ProcessId ? "" : Path.GetFileNameWithoutExtension(Native.ProcessPath(pid)).ToLowerInvariant();
    }

    /// Called whenever something is copied. False means the clipboard was busy and it's worth trying again.
    public static bool Take()
    {
        try
        {
            string app = Front();
            if (secret.Contains(app) || cfg.ClipSkip.ContainsKey(app)) return true;
            var d = Clipboard.GetDataObject();
            if (d == null) return true;
            // Password managers mark what they copy so that history tools leave it alone.
            if (d.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing") || d.GetDataPresent("Clipboard Viewer Ignore")) return true;
            if (d.GetDataPresent("CanIncludeInClipboardHistory") && d.GetData("CanIncludeInClipboardHistory") is MemoryStream m && m.ReadByte() == 0) return true;
            if (d.GetDataPresent(DataFormats.FileDrop))
            {
                if (d.GetData(DataFormats.FileDrop) is string[] { Length: > 0 and < 500 } files) Add(new() { Text = string.Join("\n", files), Files = true, At = DateTime.Now, App = app });
                return true;
            }
            if (d.GetDataPresent(DataFormats.UnicodeText))
            {
                if (d.GetData(DataFormats.UnicodeText) is string s && s.Trim() != "" && s.Length <= Longest) Add(new() { Text = s, At = DateTime.Now, App = app });
                return true;
            }
            byte[]? png = d.GetDataPresent("PNG") && d.GetData("PNG") is MemoryStream p ? p.ToArray() : null;
            BitmapSource? raw = null;
            if (png == null && d.GetDataPresent(DataFormats.Bitmap) && Clipboard.GetImage() is { } image)
            {
                raw = new FormatConvertedBitmap(image, PixelFormats.Bgr32, null, 0); // its transparency can't be trusted
                raw = new WriteableBitmap(raw);
                raw.Freeze();
            }
            if (png == null && raw == null) return true;
            var ui = Dispatcher.CurrentDispatcher;
            var at = DateTime.Now;
            Task.Run(() =>
            {
                try
                {
                    png ??= Encode(raw!);
                    if (png.Length > LargestPicture) return;
                    var (small, w, h) = Shrink(png);
                    var c = new Clip { Picture = Convert.ToHexString(SHA256.HashData(png))[..24], At = at, App = app, W = w, H = h, Png = png, Small = small, Asked = true };
                    ui.BeginInvoke(() => Add(c));
                }
                catch (Exception ex) { Log.Write("copied picture", ex); }
            });
            return true;
        }
        catch (COMException) { return false; }
        catch (Exception ex) { Log.Write("clipboard", ex); return true; }
    }

    static byte[] Encode(BitmapSource b)
    {
        var e = new PngBitmapEncoder();
        e.Frames.Add(BitmapFrame.Create(b));
        using var s = new MemoryStream();
        e.Save(s);
        return s.ToArray();
    }

    /// Not only for the interface's thread.
    static (BitmapSource small, int w, int h) Shrink(byte[] png)
    {
        var frame = BitmapFrame.Create(new MemoryStream(png), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
        int w = frame.PixelWidth, h = frame.PixelHeight;
        var b = new BitmapImage();
        b.BeginInit();
        b.CacheOption = BitmapCacheOption.OnLoad;
        b.StreamSource = new MemoryStream(png);
        if (w < h) b.DecodePixelWidth = Math.Min(w, 120); else b.DecodePixelHeight = Math.Min(h, 120);
        b.EndInit();
        b.Freeze();
        return (b, w, h);
    }

    static void Add(Clip c)
    {
        if (All.FirstOrDefault(o => o.Key == c.Key && o.IsPicture == c.IsPicture) is { } same) { (c.Pin, c.Name) = (same.Pin, same.Name); c.Png ??= same.Png; All.Remove(same); }
        All.Insert(0, c);
        Trim();
        Touch();
    }

    /// Lets go of what's too old or too much. Pinned ones always stay.
    static void Trim()
    {
        var oldest = cfg.ClipDays > 0 ? DateTime.Now.AddDays(-cfg.ClipDays) : DateTime.MinValue;
        int texts = 0, pictures = 0;
        All.RemoveAll(c => !c.Pin && (c.At < oldest || (c.IsPicture ? ++pictures > MostPictures : ++texts > Most)));
    }

    public static void Remove(Clip c) { All.Remove(c); Touch(); }
    /// Everything since then, apart from what's pinned.
    public static int Forget(DateTime since) { int n = All.RemoveAll(c => !c.Pin && c.At >= since); Touch(); return n; }
    public static void Clear() { All.RemoveAll(c => !c.Pin); Touch(); }

    /// The whole picture, from memory or the disk.
    public static byte[]? Full(Clip c)
    {
        if (c.Png != null) return c.Png;
        try { return ProtectedData.Unprotect(File.ReadAllBytes(FileOf(c)), null, DataProtectionScope.CurrentUser); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException) { Log.Write("clip picture", ex); return null; }
    }

    /// Loads its small version once, and calls back when it's there.
    public static void Ask(Clip c, Action done)
    {
        if (c.Asked) return;
        c.Asked = true;
        var ui = Dispatcher.CurrentDispatcher;
        Task.Run(() => { try { if (Full(c) is { } png) { c.Small = Shrink(png).small; ui.BeginInvoke(done); } } catch (Exception ex) { Log.Write("clip picture", ex); } });
    }

    // ---------- keeping it ----------
    static DispatcherTimer? soon;
    static bool loaded;
    static readonly object writing = new();

    /// Writes it down in a moment, with everything that changes until then.
    public static void Touch()
    {
        Changed?.Invoke();
        if (!loaded) return;
        if (soon == null) { soon = new() { Interval = TimeSpan.FromMilliseconds(1500) }; soon.Tick += (_, _) => { soon.Stop(); var go = Plan(); Task.Run(go); }; }
        soon.Stop();
        soon.Start();
    }

    /// Before Winnow quits.
    public static void Finish() { if (loaded) Plan()(); }

    static Action Plan()
    {
        Trim();
        var keep = All.Where(Stays).ToList();
        string text = JsonSerializer.Serialize(keep);
        var pictures = keep.Where(c => c.IsPicture).Select(c => (c, file: FileOf(c), png: c.Png)).ToList();
        return () =>
        {
            lock (writing)
                try
                {
                    if (keep.Count == 0)
                    {
                        File.Delete(Index);
                        if (Directory.Exists(Folder)) Directory.Delete(Folder, true);
                        return;
                    }
                    Directory.CreateDirectory(Folder);
                    foreach (var (c, file, png) in pictures)
                    {
                        if (png == null) continue;
                        if (!File.Exists(file)) Put(file, png);
                        c.Png = null; // it's there now
                    }
                    var wanted = pictures.Select(p => Path.GetFileName(p.file)).ToHashSet(StringComparer.OrdinalIgnoreCase);
                    foreach (var f in Directory.GetFiles(Folder)) if (!wanted.Contains(Path.GetFileName(f))) File.Delete(f);
                    Put(Index, System.Text.Encoding.UTF8.GetBytes(text));
                }
                catch (Exception ex) { Log.Write("keeping what was copied", ex); }
        };
        static void Put(string file, byte[] bytes)
        {
            File.WriteAllBytes(file + ".tmp", ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser));
            File.Move(file + ".tmp", file, true);
        }
    }

    /// Reads what was kept last time.
    public static void Start(Config c)
    {
        cfg = c;
        var ui = Dispatcher.CurrentDispatcher;
        Task.Run(() =>
        {
            var had = new List<Clip>();
            try { if (File.Exists(Index)) had = JsonSerializer.Deserialize<List<Clip>>(ProtectedData.Unprotect(File.ReadAllBytes(Index), null, DataProtectionScope.CurrentUser)) ?? []; }
            catch (Exception ex) { Log.Write("reading what was copied", ex); try { File.Move(Index, Index + ".old", true); } catch { } }
            ui.BeginInvoke(() =>
            {
                loaded = true;
                foreach (var o in had) if (Stays(o) && All.All(a => a.Key != o.Key)) All.Add(o);
                Touch(); // and what's too old by now goes
            });
        });
    }

    public static string Line(string s)
    {
        string t = string.Join(" ", s.Split((char[]?)null, 60, StringSplitOptions.RemoveEmptyEntries));
        return t.Length > 160 ? t[..160] + "…" : t;
    }

    public static string Ago(DateTime at)
    {
        var d = DateTime.Now - at;
        return d.TotalMinutes < 1 ? "Just now" : d.TotalHours < 1 ? $"{(int)d.TotalMinutes} min ago" : d.TotalDays < 1 ? $"{(int)d.TotalHours} hr ago" : at.ToString("MMM d");
    }
}
