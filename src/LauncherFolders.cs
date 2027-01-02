using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Winnow;

/// Going through folders without leaving, and a large look at a file.
sealed partial class Launcher
{
    const string FolderPage = "Folder";
    sealed record Inside1(string Name, string Path, bool Folder, long Size, DateTime At);
    List<Inside1>? inFolder;
    string folderAt = "", folderSays = "";
    (string view, string text) walkedFrom = (Home, "");

    void WalkInto(string path, string back = "")
    {
        if (view != FolderPage) walkedFrom = (view is Home or ShotsPage or RecordsPage ? view : Home, view == Home ? box.Text : "");
        (folderAt, inFolder, folderSays) = (path.Length == 2 ? path + "\\" : path, null, "");
        if (view != FolderPage) Go(FolderPage); else { box.Text = ""; Render(true); }
        bool hidden = cfg.ShowHidden;
        InBackground<(List<Inside1>? all, string says)>(() =>
        {
            try
            {
                var how = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = hidden ? FileAttributes.System : FileAttributes.Hidden | FileAttributes.System };
                return (new DirectoryInfo(path.Length == 2 ? path + "\\" : path).EnumerateFileSystemInfos("*", how).Take(5000).Select(i => new Inside1(i.Name, i.FullName, i is DirectoryInfo, i is FileInfo f ? f.Length : 0, i.LastWriteTime)).ToList(), "");
            }
            catch (UnauthorizedAccessException) { return (null, "Windows doesn't let you look in there"); }
            catch (Exception ex) when (ex is IOException or ArgumentException or System.Security.SecurityException) { return (null, path.StartsWith(@"\\") ? "Couldn't reach it. Is that computer on?" : "It isn't there anymore"); }
        }, got =>
        {
            if (folderAt.TrimEnd('\\') != path.TrimEnd('\\') || view != FolderPage) return;
            (inFolder, folderSays) = (got.all ?? [], got.says);
            // Found again by its name, the next time.
            if (got.all != null && path.StartsWith(@"\\") && !cfg.NetFolders.Contains(path, StringComparer.OrdinalIgnoreCase)) { cfg.NetFolders.Insert(0, path); if (cfg.NetFolders.Count > 12) cfg.NetFolders.RemoveAt(12); cfg.Save(); }
            Refresh(open);
            if (back != "" && rows.FindIndex(r => r.Item.FilePath == back) is >= 0 and var i) Pick(i);
        });
    }

    /// Up to the folder this is in, and from a whole drive back to where you came from.
    void WalkOut()
    {
        string was = folderAt.TrimEnd('\\');
        if (Path.GetDirectoryName(folderAt) is { Length: > 0 } up && !(up.StartsWith(@"\\") && up.Count(c => c == '\\') < 3)) WalkInto(up, was);
        else LeaveFolder();
    }

    void LeaveFolder()
    {
        var (to, text) = walkedFrom;
        Go(to);
        if (text == "") return;
        box.Text = text;
        box.CaretIndex = text.Length;
    }

    IEnumerable<Item> FolderRows()
    {
        if (inFolder == null) yield break;
        string q = Filter;
        // "newest" and "largest" sort it, with what to look for after that.
        string first = q.Split(' ', 2)[0], rest = q;
        string sort = first is "newest" or "oldest" or "largest" or "smallest" ? first : "";
        if (sort != "") rest = q[first.Length..].Trim();
        var some = inFolder.Where(f => rest == "" || f.Name.Contains(rest, StringComparison.OrdinalIgnoreCase));
        some = sort switch
        {
            "newest" => some.OrderByDescending(f => f.At), "oldest" => some.OrderBy(f => f.At), "largest" => some.Where(f => !f.Folder).OrderByDescending(f => f.Size), "smallest" => some.Where(f => !f.Folder).OrderBy(f => f.Size),
            _ => some.OrderByDescending(f => rest != "" && f.Name.StartsWith(rest, StringComparison.OrdinalIgnoreCase)).ThenByDescending(f => f.Folder).ThenBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase)
        };
        foreach (var f in some.Take(200))
        {
            var i = FileItem(new(f.Name, f.Path, f.Folder));
            i.Right = f.Folder ? sort is "newest" or "oldest" ? Clips.Ago(f.At) : "" : sort is "largest" or "smallest" ? SizeOf(f.Size) : Clips.Ago(f.At);
            yield return i;
        }
    }

    // ---------- a large look ----------
    Window? look;
    string lookAt = "";
    bool arrowed; // you're going through the list, not typing

    /// What a key does while it's open. True when that was all.
    bool LookKey(KeyEventArgs e)
    {
        if (look == null) return false;
        if (e.Key is Key.Space or Key.Escape) { CloseLook(); return true; }
        if (e.Key is Key.Up or Key.Down or Key.Left or Key.Right) { Dispatcher.BeginInvoke(() => { if (look != null && selected < rows.Count && rows[selected].Item.FilePath is { } f) ShowLook(f); else CloseLook(); }, System.Windows.Threading.DispatcherPriority.Background); return false; }
        CloseLook();
        return false;
    }

    void CloseLook() { look?.Close(); look = null; lookAt = ""; }

    void ShowLook(string path)
    {
        lookAt = path;
        var area = SystemParameters.WorkArea;
        double wide = Math.Min(900, area.Width * 0.7), tall = Math.Min(680, area.Height * 0.78);
        if (look == null)
        {
            look = new Window { Owner = this, WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ShowInTaskbar = false, ShowActivated = false, Topmost = true, ResizeMode = ResizeMode.NoResize, Width = wide, Height = tall, FontFamily = FontFamily };
            look.Resources.MergedDictionaries.Add(Resources);
            (look.Left, look.Top) = (Left + (ActualWidth - wide) / 2, area.Top + (area.Height - tall) / 2);
            look.MouseDown += (_, _) => CloseLook();
        }
        var spot = new Grid { Margin = new Thickness(18, 4, 18, 18) };
        var name = Text(FileName(path), 14, "Text");
        (name.FontWeight, name.Margin, name.TextTrimming) = (FontWeights.SemiBold, new Thickness(18, 14, 18, 8), TextTrimming.CharacterEllipsis);
        DockPanel.SetDock(name, Dock.Top);
        var face = new Border { CornerRadius = new CornerRadius(Look.Outside), BorderThickness = new Thickness(1), Child = new DockPanel { Children = { name, spot } } };
        face.SetResourceReference(Border.BackgroundProperty, "Bg");
        face.SetResourceReference(Border.BorderBrushProperty, "Edge");
        look.Content = face;
        if (!look.IsVisible) look.Show();
        string kind = Path.GetExtension(path).ToLowerInvariant();
        InBackground<(BitmapSource? picture, string text)>(() =>
        {
            try
            {
                if (Directory.Exists(path)) return (null, string.Join("\n", new DirectoryInfo(path).EnumerateFileSystemInfos("*", new EnumerationOptions { IgnoreInaccessible = true }).Take(60).Select(f => f.Name)));
                var i = new FileInfo(path);
                if (((int)i.Attributes & 0x441000) != 0) return (Shell.Thumb(path, 256), "");
                if (pictures.Contains(kind) && i.Length < 60_000_000) return (Shots.Open(path, 1800), "");
                if (plain.Contains(kind)) { var some = new char[20_000]; using var r = new StreamReader(path); return (null, new string(some, 0, r.ReadBlock(some))); }
                return (Shell.Thumb(path, 1024) ?? Shell.Icon(path, 256), "");
            }
            catch (Exception ex) { Log.Write("looking at a file", ex); return (null, ""); }
        }, got =>
        {
            if (look == null || lookAt != path) return;
            if (got.picture is { } p)
            {
                var img = new Image { Source = p, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                spot.Children.Add(img);
                return;
            }
            var words = Text(got.text == "" ? "Nothing to show for this one" : got.text, 13, got.text == "" ? "Mut" : "Text");
            (words.TextWrapping, words.LineHeight) = (TextWrapping.Wrap, 20);
            spot.Children.Add(new ScrollViewer { Content = words, Style = Res("Scroll"), VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        });
    }
}
