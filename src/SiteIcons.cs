using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Winnow;

/// The small icons of the sites you get headlines from. Only those are asked for one, once, and it's kept.
static class SiteIcons
{
    static readonly Dictionary<string, BitmapSource?> known = [];
    static readonly HashSet<string> asked = [];
    static string At(string name) => Path.Combine(Config.Folder, "sites", string.Concat(name.Select(c => char.IsLetterOrDigit(c) ? c : '-')) + ".ico");

    public static BitmapSource? Icon(string name)
    {
        if (known.TryGetValue(name, out var had)) return had;
        BitmapSource? icon = null;
        try { if (File.Exists(At(name))) icon = Read(File.ReadAllBytes(At(name))); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Write("site icon", ex); }
        return known[name] = icon;
    }

    /// The one that's closest to the size it's shown at, without being smaller.
    static BitmapSource? Read(byte[] bytes)
    {
        try
        {
            var all = BitmapDecoder.Create(new MemoryStream(bytes), BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad).Frames;
            var one = all.Where(f => f.PixelWidth >= 32).MinBy(f => f.PixelWidth) ?? all.MaxBy(f => f.PixelWidth);
            if (one == null || one.PixelWidth > 512 || one.PixelWidth < 8) return null;
            one.Freeze();
            return one;
        }
        catch (Exception ex) when (ex is NotSupportedException or FileFormatException or ArgumentException or System.Runtime.InteropServices.COMException or OverflowException or InvalidOperationException) { return null; }
    }

    public static async Task Get(string name, string story, Action done)
    {
        if (Icon(name) != null || !asked.Add(name) || !Uri.TryCreate(story, UriKind.Absolute, out var at) || at.Scheme != "https") return;
        try
        {
            var bytes = await Feeds.Small($"https://{at.Host}/favicon.ico");
            if (bytes == null || Read(bytes) is not { } icon) return;
            Directory.CreateDirectory(Path.GetDirectoryName(At(name))!);
            await File.WriteAllBytesAsync(At(name), bytes);
            known[name] = icon;
            done();
        }
        catch (Exception ex) { Log.Write("site icon", ex); } // then it keeps its letter
    }
}

sealed partial class Launcher
{
    /// A letter or two on a small tile, for what has no icon.
    static FrameworkElement Tile(string letters)
    {
        var t = Text(letters, letters.Length > 1 ? 10 : 12, "Mut");
        (t.HorizontalAlignment, t.FontWeight) = (HorizontalAlignment.Center, FontWeights.Medium);
        var b = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(6), Child = t };
        b.SetResourceReference(Border.BackgroundProperty, "Tile");
        return b;
    }

    static FrameworkElement SitePicture(string name)
    {
        if (SiteIcons.Icon(name) is not { } icon) return Tile(name[..1].ToUpperInvariant());
        var img = new Image { Source = icon, Width = 20, Height = 20 };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        return img;
    }
}
