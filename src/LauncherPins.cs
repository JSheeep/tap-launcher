using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Winnow;

/// Pins: as many as you like. They keep the order you give them, open or not.
sealed partial class Launcher
{
    List<AppEntry> Pinned() => (cfg.Pins ?? []).Select(id => CanPin(id) is { } c ? new AppEntry(id, c.Title, id) : IsThing(id) ? Thing(id) : apps.FirstOrDefault(a => a.Id == id)).OfType<AppEntry>().ToList();
    /// One of Winnow's own commands, pinned like an app.
    Can? CanPin(string id) => id.StartsWith("can:") ? Catalog.All.FirstOrDefault(c => c.Title == id[4..] && Uses(c.Extra)) : null;
    Item PinnedCan(Can c) { var i = CanItem(c); (i.AppId, i.Learn, i.Right, i.Keys, i.Picture) = (i.Key, null, "", false, () => Draw(c.Glyph, 21, "Text")); return i; }
    void PinCan(Can c)
    {
        string id = "can:" + c.Title;
        if (cfg.Pins?.Contains(id) == true) { Unpin(id); moved = true; Render(false); Say("Unpinned " + c.Title); }
        else PinApp(id, c.Title);
    }
    int Index(AppEntry a) => Pinned().FindIndex(p => p.Id == a.Id);
    bool Running(AppEntry a) => windows.Any(w => OpenWindows.Belongs(w, a));

    /// In the full list, the open ones are there as windows already.
    List<AppEntry> ListPins() => Pinned().Where(a => !cfg.AsTaskbar || !Running(a)).ToList();
    /// The pins you can see right now, in order.
    List<AppEntry> SeenPins() => BarOnly ? inBar.Where(s => s.Pin).Select(s => s.App!).ToList() : ListPins();

    /// Shows where something that's being dragged would go.
    readonly Border dropMark = new() { Width = 3, CornerRadius = new CornerRadius(1.5), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false, Visibility = Visibility.Collapsed };

    void BuildDropMark()
    {
        dropMark.SetResourceReference(Border.BackgroundProperty, "Mark");
        stage.Children.Add(dropMark);
        Panel.SetZIndex(dropMark, 5); // above what's being dragged
    }

    void Mark(double x, Rect beside)
    {
        dropMark.Height = beside.Height * 0.62;
        dropMark.Margin = new Thickness(x - 1.5, beside.Top + beside.Height * 0.19, 0, 0);
        dropMark.Visibility = Visibility.Visible;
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

    void Unpin(string id) { if (cfg.Pins?.Remove(id) == true) cfg.Save(); }

    /// Dragged in the full list.
    void DropPin(int from, int to)
    {
        var shown = ListPins();
        if (from < shown.Count && to < shown.Count) Place(shown[from].Id, Index(shown[to]));
    }

    /// Dragged in the bar. A pin stays among the pins. An open app that's dropped among them is pinned there, and otherwise only changes places.
    void DropInBar(int from, int to)
    {
        if (from >= inBar.Count || to >= inBar.Count) return;
        var it = inBar[from];
        int pins = inBar.Count(s => s.Pin);
        if (it.Pin) Place(it.Key, Index(inBar[Math.Min(to, pins - 1)].App!));
        else if (to < pins) { if (it.App is { } app) PinApp(app.Id, app.Name, Index(inBar[to].App!)); }
        else if (openOrder.IndexOf(inBar[to].Key) is >= 0 and var at && openOrder.Remove(it.Key)) openOrder.Insert(at, it.Key);
    }

    void MovePin(string id, int by)
    {
        // Past the next one you can see. Pins in between that are elsewhere would make it look as if nothing happened.
        var shown = SeenPins();
        int at = shown.FindIndex(a => a.Id == id);
        if (at < 0 || at + by < 0 || at + by >= shown.Count) return;
        moved = true;
        Place(id, Index(shown[at + by]));
        Render(false);
    }

    void PinApp(string id, string name, int? to = null)
    {
        if (!(cfg.Pins ??= []).Contains(id)) cfg.Pins.Add(id); // ones for apps that can't be found right now stay, in case they come back
        cfg.Save();
        Place(id, to ?? int.MaxValue);
        Render(false);
        Say("Pinned " + name);
    }

    void PinEntries(List<Entry> e, string id, string name)
    {
        if (cfg.Pins?.Contains(id) != true)
        {
            e.Add(("Pin", false, () => PinApp(id, name)));
            return;
        }
        var shown = SeenPins();
        int at = Query == "" && view == Home ? shown.FindIndex(p => p.Id == id) : -1;
        if (at > 0) e.Add((BarOnly ? "Move left" : "Move up", false, () => MovePin(id, -1)));
        if (at >= 0 && at < shown.Count - 1) e.Add((BarOnly ? "Move right" : "Move down", false, () => MovePin(id, 1)));
        e.Add(("Unpin", false, () => { Unpin(id); Render(false); Say("Unpinned " + name); }));
    }
}
