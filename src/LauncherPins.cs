using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace Winnow;

/// Pins: as many as you like. The bar has room for eight, so from nine on the last place is a folder with the rest.
sealed partial class Launcher
{
    const string MorePins = "More pins";
    const int Places = 8;

    List<AppEntry> Pinned() => (cfg.Pins ?? []).Select(id => apps.FirstOrDefault(a => a.Id == id)).OfType<AppEntry>().ToList();
    List<AppEntry> Front() { var all = Pinned(); return all.Count <= Places ? all : all[..(Places - 1)]; }
    List<AppEntry> Rest() { var all = Pinned(); return all.Count <= Places ? [] : all[(Places - 1)..]; }

    readonly UniformGrid folderGrid = new() { Columns = 5 };
    readonly Border folderFace = new() { CornerRadius = new CornerRadius(11), BorderThickness = new Thickness(1), Padding = new Thickness(7) };
    readonly ScrollViewer folderScroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    readonly Border dropMark = new() { Width = 3, CornerRadius = new CornerRadius(1.5), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
    Grid folder = null!;
    Button? tile;
    bool folderOpen;

    void BuildFolder()
    {
        folderScroll.Style = Res("Scroll");
        folderScroll.Content = folderGrid;
        folderFace.Child = folderScroll;
        folderFace.SetResourceReference(Border.BackgroundProperty, "Bg");
        folderFace.SetResourceReference(Border.BorderBrushProperty, "Edge");
        var under = new Border { CornerRadius = new CornerRadius(11), Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 7, Direction = 270, Opacity = 0.36 } }; // on its own, so the icons stay sharp
        under.SetResourceReference(Border.BackgroundProperty, "Bg");
        folder = new Grid { Children = { under, folderFace }, LayoutTransform = zoom, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed };
        dropMark.SetResourceReference(Border.BackgroundProperty, "Mark");
        stage.Children.Add(folder);
        stage.Children.Add(dropMark);
        Panel.SetZIndex(dropMark, 5); // above what's being dragged
        // A press anywhere else puts it away. The tile does that itself.
        PreviewMouseDown += (_, e) => { if (folderOpen && !folder.IsMouseOver && tile?.IsMouseOver != true) CloseFolder(); };
    }

    /// Four of the apps inside, small.
    FrameworkElement FolderIcon(double size)
    {
        double each = Math.Round(size * 0.37);
        var four = new UniformGrid { Columns = 2, Rows = 2, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        foreach (var a in Rest().Take(4))
        {
            var small = new Border { Width = each, Height = each, Margin = new Thickness(1), Child = new Viewbox { Child = FileIcon(AppItem(a)) } };
            four.Children.Add(small);
        }
        var b = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size * 0.28), Child = four, VerticalAlignment = VerticalAlignment.Center };
        b.SetResourceReference(Border.BackgroundProperty, "Pick");
        return b;
    }

    Button FolderTile()
    {
        var rest = Rest();
        var dot = new Border { Width = 4, Height = 4, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Visibility = rest.Any(Running) ? Visibility.Visible : Visibility.Hidden };
        dot.SetResourceReference(Border.BackgroundProperty, "Mut");
        var b = Flat(new Grid { Width = 32, Height = 44, Children = { FolderIcon(32), dot } }, $"{MorePins}, {rest.Count} apps", () => { if (folderOpen) CloseFolder(); else OpenFolder(); }, 40, 46);
        b.ToolTip = MorePins;
        b.Tag = dot;
        return tile = b;
    }

    bool Running(AppEntry a) => windows.Any(w => OpenWindows.Belongs(w, a));

    void OpenFolder()
    {
        folderOpen = true;
        folder.BeginAnimation(OpacityProperty, null);
        folder.Opacity = 0;
        folder.Visibility = Visibility.Visible; // before filling it: something hidden has no size
        FillFolder();
        if (cfg.Animate) { Ease(folder, OpacityProperty, 1, 120); } else folder.Opacity = 1;
    }

    void CloseFolder()
    {
        if (!folderOpen) return;
        folderOpen = false;
        DropGhost();
        folder.Visibility = Visibility.Collapsed;
        folderGrid.Children.Clear();
    }

    void FillFolder()
    {
        var rest = Rest();
        folderGrid.Children.Clear();
        folderGrid.Columns = Math.Clamp(rest.Count, 2, 5);
        foreach (var a in rest) folderGrid.Children.Add(FolderApp(a));
        if (tile == null) return;
        // Under its tile, inside what's left of the window below the bar.
        stage.UpdateLayout();
        var bar = shell.TranslatePoint(new Point(0, shell.ActualHeight), stage);
        double top = bar.Y + 10, middle = tile.TranslatePoint(new Point(tile.ActualWidth / 2, 0), stage).X;
        folderScroll.MaxHeight = Math.Max(74, (stage.ActualHeight - top - 34) / cfg.Zoom() - 16);
        folder.Margin = default;
        folder.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        folder.Margin = new Thickness(Math.Clamp(middle - folder.DesiredSize.Width / 2, 0, Math.Max(0, stage.ActualWidth - folder.DesiredSize.Width)), top, 0, 0);
    }

    Button FolderApp(AppEntry a)
    {
        bool open = Running(a);
        var item = AppItem(a);
        var name = Text(a.Name, 12, "Text");
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        name.HorizontalAlignment = HorizontalAlignment.Center;
        name.MaxWidth = 70;
        name.Margin = new Thickness(0, 7, 0, 0);
        var dot = new Border { Width = 4, Height = 4, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 3, 0, 0), Visibility = open ? Visibility.Visible : Visibility.Hidden };
        dot.SetResourceReference(Border.BackgroundProperty, "Mut");
        var icon = FileIcon(item, 32);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        var b = Flat(new StackPanel { Children = { icon, name, dot } }, a.Name + (open ? ", open" : ""), () => OpenPin(a), 76, 74);
        b.ToolTip = a.Name;
        b.MouseRightButtonUp += (_, e) => { ItemMenu(b, item); e.Handled = true; };
        Point? press = null;
        b.PreviewMouseLeftButtonDown += (_, e) => press = e.GetPosition(stage);
        b.PreviewMouseLeftButtonUp += (_, _) => press = null;
        b.PreviewMouseMove += (_, e) =>
        {
            if (press is not { } p || drifting != null) return;
            if (e.LeftButton != MouseButtonState.Pressed) { press = null; return; }
            var now = e.GetPosition(stage);
            if ((now - p).Length < 6) return;
            press = null;
            PickUp(a, b, item, now);
            e.Handled = true;
        };
        return b;
    }

    // ---------- dragging out of the folder, or around in it ----------
    FrameworkElement? drifting, lifted;
    string carried = "";
    int? landing; // its new place among all pins

    void PickUp(AppEntry a, FrameworkElement from, Item item, Point at)
    {
        (carried, lifted, landing) = (a.Id, from, null);
        from.Opacity = 0.3;
        drifting = FileIcon(item, 34);
        drifting.HorizontalAlignment = HorizontalAlignment.Left;
        drifting.VerticalAlignment = VerticalAlignment.Top;
        drifting.IsHitTestVisible = false;
        stage.Children.Add(drifting);
        Reorder.Hold(true);
        stage.MouseMove += Carry;
        stage.MouseLeftButtonUp += PutDown;
        stage.LostMouseCapture += LetGo;
        Mouse.Capture(stage);
        Follow(at);
    }

    void Carry(object s, MouseEventArgs e) => Follow(e.GetPosition(stage));

    void Follow(Point p)
    {
        if (drifting == null) return;
        drifting.Margin = new Thickness(p.X - 17, p.Y - 17, -60, -60);
        landing = null;
        Rect Where(FrameworkElement e) => new(e.TranslatePoint(new Point(0, 0), stage), e.TranslatePoint(new Point(e.ActualWidth, e.ActualHeight), stage));
        var icons = pinIcons.Children.OfType<FrameworkElement>().Where(i => i != tile).ToList();
        if (icons.Count > 0 && Where(dock) is var row && row.Contains(p))
        {
            double wide = Where(icons[0]).Width, left = Where(icons[0]).Left;
            int i = Math.Clamp((int)Math.Round((p.X - left) / wide), 0, icons.Count);
            landing = Math.Min(i, icons.Count - 1); // the last one makes room by moving into the folder
            Mark(left + i * wide, Where(icons[0]));
            return;
        }
        var cells = folderGrid.Children.OfType<FrameworkElement>().ToList();
        for (int n = 0; n < cells.Count; n++)
            if (Where(cells[n]) is var cell && cell.Contains(p))
            {
                bool after = p.X > cell.Left + cell.Width / 2;
                int from = cells.IndexOf(lifted!), to = n + (after ? 1 : 0);
                landing = Front().Count + (to > from ? to - 1 : to);
                Mark(after ? cell.Right : cell.Left, cell);
                return;
            }
        dropMark.Visibility = Visibility.Collapsed;
    }

    void Mark(double x, Rect beside)
    {
        dropMark.Height = beside.Height * 0.62;
        dropMark.Margin = new Thickness(x - 1.5, beside.Top + beside.Height * 0.19, 0, 0);
        dropMark.Visibility = Visibility.Visible;
    }

    void PutDown(object s, MouseButtonEventArgs e)
    {
        e.Handled = true;
        var (id, to) = (carried, landing);
        DropGhost();
        if (to is { } place) { Place(id, place); Render(false); }
    }

    void LetGo(object s, MouseEventArgs e) { if (e.OriginalSource == stage) DropGhost(); }

    bool DropGhost()
    {
        if (drifting == null) return false;
        stage.MouseMove -= Carry;
        stage.MouseLeftButtonUp -= PutDown;
        stage.LostMouseCapture -= LetGo;
        stage.Children.Remove(drifting);
        drifting = null;
        if (lifted != null) lifted.Opacity = 1;
        lifted = null;
        dropMark.Visibility = Visibility.Collapsed;
        Reorder.Hold(false);
        if (stage.IsMouseCaptured) stage.ReleaseMouseCapture();
        return true;
    }

    // ---------- order ----------
    /// Moves a pin to another place among them all. Pins for apps that aren't installed right now keep their place at the end.
    void Place(string id, int to)
    {
        var known = Pinned().Select(a => a.Id).ToList();
        if (cfg.Pins == null || !known.Remove(id)) return;
        known.Insert(Math.Clamp(to, 0, known.Count), id);
        cfg.Pins = [.. known, .. cfg.Pins.Where(p => !known.Contains(p))];
        cfg.Save();
    }

    /// Among the ones on show: in the bar, in the list, or on the page with the rest.
    void DropPin(int from, int to)
    {
        int skip = view == MorePins ? Front().Count : 0;
        var all = Pinned();
        if (from + skip < all.Count) Place(all[from + skip].Id, to + skip);
    }

    /// Dropped on the folder. It goes first in there, where you'll see it.
    void IntoFolder(int from)
    {
        var front = Front();
        if (from < front.Count) Place(front[from].Id, front.Count);
    }

    void MovePin(string id, int by)
    {
        int i = Pinned().FindIndex(a => a.Id == id), to = i + by;
        if (i < 0 || to < 0 || to >= Pinned().Count) return;
        moved = true;
        Place(id, to);
        Render(false);
    }

    void PinEntries(List<Entry> e, string id, string name)
    {
        var pins = cfg.Pins ??= [];
        if (!pins.Contains(id))
        {
            e.Add(("Pin", false, () =>
            {
                pins.RemoveAll(p => apps.All(a => a.Id != p)); // forget pins for apps that were removed
                pins.Add(id);
                cfg.Save();
                Say("Pinned " + name + (Pinned().Count > Places ? $", under {MorePins}" : ""));
            }));
            return;
        }
        var (front, rest) = (Front(), Rest());
        int place = front.FindIndex(p => p.Id == id), inside = rest.FindIndex(p => p.Id == id);
        bool shown = Query == "" && view is Home or MorePins;
        if (shown && inside >= 0) e.Add((cfg.OneLine ? "Move to the top" : "Move to the bar", false, () => { Place(id, front.Count - 1); Render(false); }));
        if (shown && (place > 0 || view == MorePins && inside > 0)) e.Add((BarOnly ? "Move left" : "Move up", false, () => MovePin(id, -1)));
        if (shown && (place >= 0 && place < front.Count - 1 || view == MorePins && inside >= 0 && inside < rest.Count - 1)) e.Add((BarOnly ? "Move right" : "Move down", false, () => MovePin(id, 1)));
        if (shown && place >= 0 && rest.Count > 0) e.Add(("Move to More pins", false, () => { Place(id, front.Count); Render(false); }));
        e.Add(("Unpin", false, () => { pins.Remove(id); cfg.Save(); Render(false); Say("Unpinned " + name); }));
    }
}
