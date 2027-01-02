using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Winnow;

/// What a list has no room for: the whole text or picture of the chosen row, beside it. Only where there's something to see.
sealed partial class Launcher
{
    const double DetailsWide = 330;
    readonly StackPanel details = new() { Margin = new Thickness(18, 14, 16, 14) };
    Border detailArea = null!;
    string detailOn = "";

    bool HasDetails => view is Clipboards or NotesPage or GoneNotes or FolderPage || view == Inside && guest?.Of?.Title == "Find files";
    bool Detailed => cfg.Details && HasDetails;

    Border BuildDetails()
    {
        var b = new Border { Width = DetailsWide, BorderThickness = new Thickness(1, 0, 0, 0), Visibility = Visibility.Collapsed, Child = new ScrollViewer { Content = details, Style = Res("Scroll"), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled } };
        b.SetResourceReference(Border.BorderBrushProperty, "Line");
        return detailArea = b;
    }

    void FlipDetails() { cfg.Details = !cfg.Details; cfg.Save(); moved = true; Render(false); }

    /// Follows the selected row.
    void ShowDetails()
    {
        bool on = Detailed && selected < rows.Count && rows[selected].Item is { } it && (it.ClipOf != null || it.NoteOf != null || it.FilePath != null);
        detailArea.Visibility = Detailed && rows.Any(r => r.Item.ClipOf != null || r.Item.NoteOf != null || r.Item.FilePath != null) ? Visibility.Visible : Visibility.Collapsed;
        detailArea.Height = Math.Min(SettingsTall, roof); // what it shows comes in later, and shouldn't move the rest
        if (!on) { detailOn = ""; details.Children.Clear(); return; }
        var item = rows[selected].Item;
        if (detailOn == item.Key) return;
        detailOn = item.Key;
        details.Children.Clear();
        ((ScrollViewer)detailArea.Child).ScrollToTop();
        if (item.ClipOf is { } c) ClipDetails(c);
        else if (item.NoteOf is { } n) { Words(n.Text); Fact("Written", n.At == default ? "" : When(n.At)); Fact("Words", WordCount(n.Text).ToString()); }
        else if (item.FilePath is { } f) FileDetails(item, f);
    }

    static int WordCount(string s) => Regex.Matches(s, @"\S*[\p{L}\p{N}]\S*").Count; // the dashes of a list aren't words
    static string Count(int n, string what) => $"{n:#,0} {what}{(n == 1 ? "" : "s")}";
    static string When(DateTime t) => t.Date == DateTime.Today ? "Today, " + t.ToShortTimeString() : t.Date == DateTime.Today.AddDays(-1) ? "Yesterday, " + t.ToShortTimeString() : t.ToString("MMM d, ") + t.ToShortTimeString();

    static string SizeOf(long b) => b < 1024 ? b + " bytes" : b < 1 << 20 ? $"{b / 1024.0:0} KB" : b < 1 << 30 ? $"{b / 1048576.0:0.#} MB" : $"{b / 1073741824.0:0.##} GB";

    void Words(string s)
    {
        var t = Text(s.Length > 4000 ? s[..4000].TrimEnd() + "…" : s, 13.5, "Text");
        (t.TextWrapping, t.LineHeight, t.Margin) = (TextWrapping.Wrap, 20, new Thickness(0, 0, 0, 12));
        details.Children.Add(t);
    }

    void Fact(string name, string value)
    {
        if (value == "") return;
        var (a, b) = (Text(name, 12.5, "Mut"), Text(value, 12.5, "Text"));
        DockPanel.SetDock(a, Dock.Left);
        (b.TextTrimming, b.TextAlignment, b.Margin) = (TextTrimming.CharacterEllipsis, TextAlignment.Right, new Thickness(14, 0, 0, 0));
        var line = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 7, 0, 7), Child = new DockPanel { Children = { a, b } } };
        line.SetResourceReference(Border.BorderBrushProperty, "Line");
        details.Children.Add(line);
    }

    /// Read somewhere else, since it can be large. It only shows if that row is still the chosen one.
    void Picture(Func<byte[]?> read)
    {
        string mine = detailOn;
        var spot = new Border { MinHeight = 120, Margin = new Thickness(0, 0, 0, 12) };
        details.Children.Add(spot);
        InBackground<BitmapSource?>(() =>
        {
            try
            {
                if (read() is not { } bytes) return null;
                var size = BitmapFrame.Create(new MemoryStream(bytes), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                var b = new BitmapImage();
                b.BeginInit();
                b.CacheOption = BitmapCacheOption.OnLoad;
                b.StreamSource = new MemoryStream(bytes);
                b.DecodePixelWidth = Math.Min(size.PixelWidth, 600);
                b.EndInit();
                b.Freeze();
                return b;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException or ArgumentException or System.Runtime.InteropServices.COMException) { return null; }
        }, b =>
        {
            if (b == null || detailOn != mine) { if (detailOn == mine) spot.MinHeight = 0; return; }
            var img = new Image { Source = b, MaxHeight = 220, MaxWidth = Math.Min(b.PixelWidth, DetailsWide - 36), Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            (spot.MinHeight, spot.Child) = (0, img);
        });
    }

    void ClipDetails(Clip c)
    {
        var kind = Kinds.Of(c);
        if (c.IsPicture) Picture(() => Clips.Full(c));
        else if (kind == Kind.Color && Kinds.Color(c.Text) is { } color)
        {
            details.Children.Add(new Border { Height = 96, CornerRadius = new CornerRadius(Look.Within), Background = new SolidColorBrush(color), Margin = new Thickness(0, 0, 0, 12) });
            Words(c.Text.Trim());
        }
        else if (kind == Kind.Files) Words(string.Join("\n", c.Text.Split('\n').Select(Path.GetFileName)));
        else Words(c.Text.Trim());
        if (c.Name != "") Fact("Name", c.Name);
        Fact("Kind", Kinds.Name(kind));
        if (c.App != "") Fact("From", ClipApp(c));
        Fact("Copied", When(c.At));
        if (c.IsPicture) Fact("Size", $"{c.W} × {c.H}");
        else if (kind == Kind.Files) Fact("Folder", Path.GetDirectoryName(c.Text.Split('\n')[0]) ?? "");
        else if (kind == Kind.Text) Fact("Length", $"{Count(WordCount(c.Text), "word")}, {Count(c.Text.Trim().Length, "letter")}");
    }

    static readonly HashSet<string> pictures = [".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".ico", ".tif", ".tiff"], plain = [".txt", ".md", ".csv", ".json", ".log", ".ini", ".xml", ".yml", ".yaml", ".ps1", ".bat", ".py", ".js", ".ts", ".cs", ".html", ".css"];

    void FileDetails(Item item, string f)
    {
        string mine = detailOn, kind = Path.GetExtension(f).ToLowerInvariant();
        bool online = f.StartsWith(@"\\"); // a folder on another computer can keep you waiting
        if (pictures.Contains(kind) && !online) Picture(() => new FileInfo(f).Length < 40_000_000 ? File.ReadAllBytes(f) : null);
        else if (item.IconPath != null) { var icon = FileIcon(item, 48); (icon.HorizontalAlignment, icon.Margin) = (HorizontalAlignment.Left, new Thickness(0, 4, 0, 12)); details.Children.Add(icon); }
        var name = Text(Path.GetFileName(f.TrimEnd('\\')), 14, "Text");
        (name.FontWeight, name.TextWrapping, name.Margin) = (FontWeights.SemiBold, TextWrapping.Wrap, new Thickness(0, 0, 0, 12));
        details.Children.Add(name);
        InBackground<(string size, string when, string start)?>(() =>
        {
            try
            {
                if (online) return null;
                if (Directory.Exists(f)) return ("", When(Directory.GetLastWriteTime(f)), "");
                var i = new FileInfo(f);
                if (!i.Exists) return null;
                // A file that only lives in the cloud would be downloaded by reading it.
                if (!plain.Contains(kind) || ((int)i.Attributes & 0x441000) != 0) return (SizeOf(i.Length), When(i.LastWriteTime), "");
                var some = new char[900];
                using var r = new StreamReader(f);
                return (SizeOf(i.Length), When(i.LastWriteTime), new string(some, 0, r.ReadBlock(some)).Trim());
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
        }, got =>
        {
            if (detailOn != mine) return;
            if (got is { start: not "" } s) Words(s.start);
            Fact("Folder", Path.GetDirectoryName(f) ?? "");
            if (got is { } g) { Fact("Size", g.size); Fact("Changed", g.when); }
        });
    }
}

enum Kind { Text, Link, Email, Color, Files, Picture }

/// What something you copied is.
static class Kinds
{
    public static Kind Of(Clip c) => c.IsPicture ? Kind.Picture : c.Files ? Kind.Files : Of(c.Text);

    internal static Kind Of(string text)
    {
        string t = text.Trim();
        if (t.Length > 2000 || t.Any(char.IsWhiteSpace) && t.Length > 40) return Kind.Text;
        if (Color(t) != null) return Kind.Color;
        if (t.Any(char.IsWhiteSpace)) return Kind.Text;
        if (Regex.IsMatch(t, @"^(?:https?://|www\.)[^\s.]+\.?\S*$", RegexOptions.IgnoreCase)) return Kind.Link;
        return Regex.IsMatch(t, @"^[\w.+-]+@[\w-]+(?:\.[\w-]+)+$") ? Kind.Email : Kind.Text;
    }

    internal static Color? Color(string text)
    {
        string t = text.Trim();
        if (t.Length < 4 || t[0] is not ('#' or 'r' or 'R')) return null;
        if (Regex.Match(t, "^#([0-9a-f]{3}|[0-9a-f]{6})$", RegexOptions.IgnoreCase) is { Success: true } h)
        {
            string x = h.Groups[1].Value;
            if (x.Length == 3) x = string.Concat(x.Select(c => $"{c}{c}"));
            return System.Windows.Media.Color.FromRgb(Convert.ToByte(x[..2], 16), Convert.ToByte(x[2..4], 16), Convert.ToByte(x[4..], 16));
        }
        if (Regex.Match(t, @"^rgba?\(\s*(\d{1,3})[,\s]+(\d{1,3})[,\s]+(\d{1,3})(?:\s*[,/]\s*[\d.]+%?)?\s*\)$", RegexOptions.IgnoreCase) is { Success: true } m && Enumerable.Range(1, 3).All(i => int.Parse(m.Groups[i].Value) < 256))
            return System.Windows.Media.Color.FromRgb(byte.Parse(m.Groups[1].Value), byte.Parse(m.Groups[2].Value), byte.Parse(m.Groups[3].Value));
        return null;
    }

    public static string Name(Kind k) => k switch { Kind.Link => "Link", Kind.Email => "Email address", Kind.Color => "Color", Kind.Files => "Files", Kind.Picture => "Picture", _ => "Text" };

    /// "links from zen": only those, and what to look for in them.
    internal static (Kind? only, string rest) Asked(string q)
    {
        var parts = q.Split(' ', 2);
        Kind? k = parts[0] switch { "links" or "urls" => Kind.Link, "emails" => Kind.Email, "colors" or "colours" => Kind.Color, "files" => Kind.Files, "pictures" or "images" or "screenshots" => Kind.Picture, _ => null };
        return k == null ? (null, q) : (k, parts.Length > 1 ? Regex.Replace(parts[1], "^(?:from|with|about) ", "").Trim() : "");
    }
}
