using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Winnow;

/// Several screenshots and recordings at once: to copy, drag or delete them together. They stay chosen when you search, and when you go from one of the two pages to the other.
sealed partial class Launcher
{
    readonly List<string> picked = [];                  // in the order you chose them
    readonly Dictionary<string, Action> circles = [];     // shows on each picture whether it's chosen
    readonly HashSet<string> ranged = [];               // what the last Shift added
    string anchor = "";                                 // where a range starts
    bool onCircle;                                      // the mouse is on the circle of a picture

    void ShowPicks() { foreach (var show in circles.Values) show(); ShowHints(); }

    void ClearPicks() { picked.Clear(); ranged.Clear(); anchor = ""; ShowPicks(); }

    void FlipPick(string file)
    {
        if (!picked.Remove(file)) picked.Add(file);
        ranged.Clear();
        anchor = file;
        ShowPicks();
        Announce(picked.Count + " selected");
    }

    /// Everything from where you started up to here, in place of what the last range was.
    void PickTo(int to)
    {
        int from = rows.FindIndex(r => r.Item.FilePath == anchor);
        if (from < 0) { from = selected; anchor = rows[selected].Item.FilePath ?? ""; }
        picked.RemoveAll(ranged.Contains);
        ranged.Clear();
        int step = to < from ? -1 : 1;
        for (int i = from; i != to + step; i += step) if (rows[i].Item.FilePath is { } f && !picked.Contains(f)) { picked.Add(f); ranged.Add(f); }
        ShowPicks();
        Announce(picked.Count + " selected");
    }

    /// A click on a picture, when it's for choosing it. Once one is chosen, a plain click adds the next.
    bool PickClick(int i, Item item)
    {
        if (!OfShots || item.FilePath is not { } file) return false;
        if (Keyboard.Modifiers == ModifierKeys.Shift) { PickTo(i); return true; }
        if (Keyboard.Modifiers != ModifierKeys.Control && !onCircle && picked.Count == 0) return false;
        FlipPick(file);
        return true;
    }

    /// Ctrl+Space chooses one, and Shift with the arrows goes on from there.
    bool PickKey(KeyEventArgs e)
    {
        if (!OfShots || selected >= rows.Count || rows[selected].Item.FilePath is not { } file) return false;
        if (e.Key == Key.Space && Keyboard.Modifiers == ModifierKeys.Control) { if (!e.IsRepeat) FlipPick(file); return true; }
        if (Keyboard.Modifiers != ModifierKeys.Shift || e.Key is not (Key.Left or Key.Right or Key.Up or Key.Down) || box.Text != "" && !arrowed) return false;
        if (rows.FindIndex(r => r.Item.FilePath == anchor) < 0 || !picked.Contains(anchor)) { anchor = file; ranged.Clear(); }
        int was = selected;
        if (e.Key is Key.Up or Key.Down) Step(e.Key == Key.Down ? 1 : -1); else if (selected + (e.Key == Key.Right ? 1 : -1) is var next && next >= 0 && next < rows.Count) Pick(next);
        if (e.Key == Key.Down && selected < was || e.Key == Key.Up && selected > was || rows[selected].Item.FilePath == null) Pick(was); // not around the end
        arrowed = true;
        PickTo(selected);
        return true;
    }

    static DataObject FilesData(IEnumerable<string> files)
    {
        var list = new StringCollection();
        list.AddRange([.. files]);
        var d = new DataObject();
        d.SetFileDropList(list);
        return d;
    }

    void CopyPicked()
    {
        var there = picked.Where(File.Exists).ToList();
        if (there.Count == 0) { ClearPicks(); Say("They're not there anymore"); return; }
        if (there.Count == 1 && shots.FirstOrDefault(p => p.Path == there[0]) is { } one) { picked.Clear(); CopyShot(one); return; }
        if (!CopyData(FilesData(there))) return;
        picked.Clear();
        Leave(true);
    }

    void PickedMenu(FrameworkElement at)
    {
        int n = picked.Count;
        ShowMenu(at,
        [
            new("Copy " + n, CopyPicked, Key: "Enter"),
            new("Copy their paths", () => { if (Copy(string.Join(Environment.NewLine, picked))) Say("Paths copied"); }),
            new("Clear the selection", ClearPicks, Key: "Esc"),
            new("Delete " + n, () =>
            {
                int gone = 0;
                foreach (string f in picked.ToList()) if (Cleaning.ToBin(f)) { gone++; picked.Remove(f); shots.RemoveAll(p => p.Path == f); }
                moved = true;
                Render(false);
                Say(picked.Count > 0 ? $"{picked.Count} couldn't be deleted" : gone + " are in the Recycle Bin");
            }, Confirm: $"Press again to delete {n}", Gap: true)
        ], System.Windows.Controls.Primitives.PlacementMode.Bottom);
    }

    /// The circle in the corner: there when you point at the picture, and on all of them once one is chosen.
    void Markable(Grid on, string file)
    {
        var check = Draw(Glyphs.Check, 12, "Bg", 3);
        var circle = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(11), BorderThickness = new Thickness(1.5), Child = check };
        // Easier to hit than it looks.
        var spot = new Border { Background = System.Windows.Media.Brushes.Transparent, Padding = new Thickness(6), Child = circle, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        var ring = new Border { CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(2), IsHitTestVisible = false };
        ring.SetResourceReference(Border.BorderBrushProperty, "Text");
        void Show()
        {
            bool yes = picked.Contains(file);
            circle.SetResourceReference(Border.BackgroundProperty, yes ? "Text" : "Bg");
            circle.SetResourceReference(Border.BorderBrushProperty, yes ? "Bg" : "Mut");
            circle.Opacity = yes ? 1 : 0.85;
            check.Visibility = yes ? Visibility.Visible : Visibility.Hidden;
            ring.Visibility = yes ? Visibility.Visible : Visibility.Hidden;
            spot.Visibility = yes || picked.Count > 0 || on.IsMouseOver ? Visibility.Visible : Visibility.Hidden;
        }
        spot.MouseEnter += (_, _) => onCircle = true;
        spot.MouseLeave += (_, _) => onCircle = false;
        on.Background = System.Windows.Media.Brushes.Transparent;
        on.MouseEnter += (_, _) => Show();
        on.MouseLeave += (_, _) => { onCircle = false; Show(); };
        on.Children.Add(ring);
        on.Children.Add(spot);
        circles[file] = Show;
        Show();
    }
}
