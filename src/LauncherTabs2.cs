using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Winnow;

/// What a command's row has in the table of all of them.
sealed record Line(string Short, string Keys, bool Waits, bool Clash, bool? On, Action? Rename, Action? Bind, Action? Flip);

/// The settings page: its groups on the left, and what's in the chosen one beside them. Typing looks through all of them at once.
sealed partial class Launcher
{
    const string CommandTable = "Commands and shortcuts";
    static readonly (string key, string name, string glyph)[] Groups =
    [
        (LookPage, "Look", Glyphs.Moon), (BarPage, "Bar", Glyphs.Bar), (AlertsPage, "Alerts", Glyphs.Bell), (SearchPage, "Search", Glyphs.Search), (YoursPage, "Yours", Glyphs.Person),
        (CommandTable, "Commands", Glyphs.Keys), (CapturePage, "Capture", Glyphs.Camera), (ExtensionsPage, "Extras", Glyphs.Layers), (UpdatesPage, "Winnow", Glyphs.Info)
    ];
    string group = LookPage;
    readonly StackPanel side = new() { Width = 146, Margin = new Thickness(8, 8, 9, 8), VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed };
    readonly Border sideLine = new() { Width = 1, Visibility = Visibility.Collapsed, HorizontalAlignment = HorizontalAlignment.Right };
    const double SettingsTall = 430;

    /// The groups at the left while you're in settings, the list, and what there is to see about the chosen row at the right.
    Grid BuildBody()
    {
        var body = new Grid();
        body.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        body.ColumnDefinitions.Add(new());
        body.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        foreach (var e in new FrameworkElement[] { scroll, rail, columnNames }) { Grid.SetColumn(e, 1); body.Children.Add(e); }
        body.Children.Add(new Grid { Children = { side } });
        var more = BuildDetails();
        Grid.SetColumn(more, 2);
        body.Children.Add(more);
        body.Children.Add(sideLine);
        return body;
    }

    static bool IsGroup(string page) => Groups.Any(g => g.key == page);
    bool In(string page) => view == page || view == Options && group == page;

    void ShowSide()
    {
        bool on = view == Options;
        side.Visibility = sideLine.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (!on) return;
        side.Children.Clear();
        foreach (var (key, name, glyph) in Groups)
        {
            bool here = key == group && Filter == "";
            var icon = Draw(glyph, 16, here ? "Text" : "Mut");
            icon.Margin = new Thickness(10, 0, 10, 0);
            var t = Text(name, 13.5, here ? "Text" : "Mut");
            t.FontWeight = FontWeights.Medium;
            var b = new Button { Style = Res("Row"), Height = 34, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Content = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-10, 0, 0, 0), Children = { icon, t } } };
            AutomationProperties.SetName(b, name + (here ? ", selected" : ""));
            b.Click += (_, _) => ToGroup(key);
            var back = new Border { CornerRadius = new CornerRadius(Look.Within), Margin = new Thickness(0, 0, 0, 2), Child = b };
            if (here) back.SetResourceReference(Border.BackgroundProperty, "Sel");
            else { back.MouseEnter += (_, _) => back.SetResourceReference(Border.BackgroundProperty, "Sel"); back.MouseLeave += (_, _) => back.Background = null; }
            side.Children.Add(back);
        }
    }

    void ToGroup(string key)
    {
        group = key;
        LeaveBinding();
        box.Text = "";
        Render(true);
        Announce(Groups.First(g => g.key == key).name);
        box.Focus();
    }

    void NextGroup(int by) { int i = Array.FindIndex(Groups, g => g.key == group); ToGroup(Groups[(i + by + Groups.Length) % Groups.Length].key); }

    IEnumerable<Item> OptionsPage()
    {
        string q = Filter;
        if (q == "") return InGroup(group);
        // The name counts for more than the other words people use for it, and every word has to be somewhere.
        var parts = q.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var more = AllSettings().ToDictionary(s => s.item.Key, s => s.words, StringComparer.Ordinal);
        int Points(Item i, string name)
        {
            string title = i.Title.ToLowerInvariant(), rest = $"{i.Note} {i.By} {more.GetValueOrDefault(i.Key)} {name} {i.CanOf?.Words} {i.CanOf?.Group}".ToLowerInvariant();
            int sum = 0;
            foreach (var p in parts)
            {
                int s = title.StartsWith(p) ? 5 : title.Contains(" " + p) ? 4 : title.Contains(p) ? 2 : rest.Contains(p) ? 1 : 0;
                if (s == 0) return 0;
                sum += s;
            }
            return sum;
        }
        var res = new List<Item>();
        // The group with the best match goes first.
        foreach (var (name, fits) in Groups.Select(g => (g.name, fits: InGroup(g.key, true).Select(i => (i, s: Points(i, g.name))).Where(x => x.s > 0).OrderByDescending(x => x.s).ToList())).Where(g => g.fits.Count > 0).OrderByDescending(g => g.fits[0].s))
        {
            bool first = true;
            foreach (var i in fits.Select(x => x.i))
            {
                (i.Heading, i.Gap) = (first ? name : null, false);
                first = false;
                res.Add(i);
            }
        }
        return res.DistinctBy(i => i.Key);
    }

    IEnumerable<Item> InGroup(string key, bool found = false)
    {
        if (key == LookPage && !found) for (int n = 0; n < 3; n++) yield return ThemeCell(n);
        if (key == CommandTable) foreach (var i in TableRows(found)) yield return i;
        if (key == ExtensionsPage) foreach (var i in ExtensionRows()) yield return i;
        foreach (var i in SettingsOn(key)) if (found || i.Key != "Theme") yield return i;
        if (key != UpdatesPage) yield break;
        yield return UpdateItem();
        yield return NewsPage();
        yield return Page(ReportPage, Glyphs.Info, "");
        yield return Page(BackupPage, Glyphs.Disk, "Your setup in one file");
        yield return new() { Key = "more:github", Title = "Open on GitHub", Glyph = Glyphs.Web, Right = "In your browser", Run = () => Shell.Open(Updates.Page) };
        yield return new() { Key = "more:folder", Title = "Open the settings folder", Glyph = Glyphs.Folder, Run = () => { System.IO.Directory.CreateDirectory(Config.Folder); return Shell.Open(Config.Folder); } };
        yield return new() { Key = "more:forget", Title = "Forget what I pick most", Glyph = Glyphs.Trash, Verb = "Forget", Confirm = "Press again to forget", Run = () => { cfg.Uses.Clear(); cfg.UsedAt.Clear(); cfg.Habits.Clear(); cfg.Save(); Say("Forgotten"); Render(false); return false; } };
        yield return new() { Key = "more:quit", Title = "Quit Winnow", Glyph = Glyphs.Power, Verb = "Quit", Confirm = "Press again to quit Winnow", Run = () => { Application.Current.Shutdown(); return false; } };
    }

    // ---------- the theme, in pictures ----------
    Item ThemeCell(int n) => new()
    {
        Key = "theme:" + Themes[n], Title = ThemeNames[n], Cell = true, Verb = "Use", Heading = n == 0 ? "Theme" : null, Picture = () => ThemePicture(n),
        Run = () => { cfg.Theme = Themes[n]; cfg.Save(); ApplyTheme(); moved = true; Render(false); return false; }
    };
    static readonly string[] ThemeNames = ["Match Windows", "Light", "Dark"];

    readonly Border?[] themeRings = new Border?[3];
    FrameworkElement ThemePicture(int n)
    {
        static SolidColorBrush Of(string hex) => new((Color)ColorConverter.ConvertFromString(hex));
        bool used = cfg.Theme == Themes[n];
        Border Half(bool dark, bool left, bool right)
        {
            var lines = new StackPanel { Margin = new Thickness(10, 12, 10, 0) };
            foreach (var (wide, clear) in new[] { (0.55, 0.55), (0.85, 0.25), (0.7, 0.25) })
                lines.Children.Add(new Border { Height = 6, Width = (left && right ? 120 : 52) * wide, CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Background = Of(dark ? "#EDEDEE" : "#1B1B1C"), Opacity = clear, Margin = new Thickness(0, 0, 0, 7) });
            return new Border { Background = Of(dark ? "#232325" : "#F4F4F5"), CornerRadius = new CornerRadius(left ? 7 : 0, right ? 7 : 0, right ? 7 : 0, left ? 7 : 0), Child = lines };
        }
        var inside = new Grid { Height = 58 };
        if (n == 0)
        {
            inside.ColumnDefinitions.Add(new());
            inside.ColumnDefinitions.Add(new());
            var dark = Half(true, false, true);
            Grid.SetColumn(dark, 1);
            inside.Children.Add(Half(false, true, false));
            inside.Children.Add(dark);
        }
        else inside.Children.Add(Half(n == 2, true, true));
        var ring = new Border { CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1.5), Padding = new Thickness(1), Child = inside };
        ring.SetResourceReference(Border.BorderBrushProperty, "Edge");
        themeRings[n] = ring;
        var name = Text(ThemeNames[n], 12.5, used ? "Text" : "Mut");
        // The outline is the one you're on, and the check is the one in use.
        var said = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 7, 0, 0) };
        if (used) { var tick = Draw(Glyphs.Check, 13, "Text", 2.4); tick.Margin = new Thickness(0, 0, 5, 0); said.Children.Add(tick); }
        said.Children.Add(name);
        return new StackPanel { Width = 146, Children = { ring, said } };
    }

    // ---------- every command, with its letters and its keys ----------
    readonly HashSet<string> unfolded = [];
    const string NotHere = "Apps you don't have";

    /// A heading in the table. Enter opens it, and an app's has the switch that lets Winnow work with it.
    Item FoldRow(string name, string glyph, int count, bool found, Extension? x = null, int away = 0)
    {
        bool open = unfolded.Contains(name), on = x != null && !cfg.ExtensionsOff.Contains(x.Id);
        void Turn()
        {
            if (found) unfolded.Add(name); else if (!unfolded.Remove(name)) unfolded.Add(name);
            if (found) { ToGroup(CommandTable); if (rows.FindIndex(r => r.Item.Key == "fold:" + name) is >= 0 and var at) Pick(at); return; }
            moved = true;
            Render(false);
            // What came out at the bottom of the page should be seen as well.
            if (!open && selected + 1 < rows.Count) { UpdateLayout(); rows[Math.Min(rows.Count - 1, selected + Math.Min(count, 4))].Box.BringIntoView(); }
        }
        void Flip() { if (on) cfg.ExtensionsOff.Add(x!.Id); else cfg.ExtensionsOff.Remove(x!.Id); cfg.Save(); moved = true; Render(false); }
        return new()
        {
            Key = "fold:" + name, Title = name, Glyph = glyph, IconPath = x == null || x.Id == "browsers" ? null : AppFor(x)?.Path ?? (x.Program?.Invoke() is { Length: > 0 } p ? p : null),
            Fold = open, Verb = open ? "Close" : "Open", Right = x != null && Has(x) || name == NotHere ? "" : count == 1 ? away == 0 ? "Shows" : "Hidden" : away == 0 ? $"All {count} show" : $"{count - away} of {count} show", Cells = x == null || !Has(x) ? null : new("", "", false, false, on, null, null, Flip),
            More = x == null || !Has(x) ? null : [(on ? "Turn off" : "Turn on", Flip)], Run = () => { Turn(); return false; }
        };
    }

    IEnumerable<Item> TableRows(bool found)
    {
        // The same keys twice, or keys another app has, are both worth seeing.
        var used = Enumerable.Range(0, keyRows.Length).Select(KeysFor).Concat(cfg.Ways.Values.Select(w => w.Keys)).Concat(cfg.Shortcuts.Select(s => s.Keys)).Where(k => k != 0).GroupBy(k => k).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        bool Clash(int k) => k != 0 && (used.Contains(k) || keysTaken.Contains(k));
        bool Open(string name) => found || unfolded.Contains(name);
        Item Row(Can c)
        {
            int keys = CanKeys(c);
            bool has = Uses(c.Extra), hidden = WayOf(c)?.Hidden == true;
            string waits = KeyRowOf(c) is >= 0 and var n ? keyRows[n] : "can:" + c.Title;
            void Flip() { if (!has) { Do(c); return; } OwnWay(c).Hidden = !hidden; KeepWays(); moved = true; Render(false); }
            return new()
            {
                Key = "can:" + c.Title, CanOf = c, Title = c.Title, Glyph = c.Glyph, Inset = !found, More = CanMore(c), Verb = !has ? "Turn it on first" : hidden ? "Show in search" : "Hide from search",
                Cells = new(WayOf(c)?.Short ?? "", keys == 0 ? "" : KeyName(keys), binding == waits, Clash(keys), has && !hidden, () => { naming = (c.Title, c.Title, c.Ask != ""); Go(ShortName); box.Text = WayOf(c)?.Short ?? ""; box.SelectAll(); }, () => BindCan(c), Flip),
                Run = () => { Flip(); return false; }
            };
        }
        var groups = Catalog.All.GroupBy(c => c.Group).ToList();
        foreach (var g in groups.Where(g => AllExtensions.All(x => x.Name != g.Key)))
        {
            yield return FoldRow(g.Key, g.Key switch { "Everyday" => Glyphs.Sun, "Capture" => Glyphs.Camera, "This PC" => Glyphs.Screen, "AI" => Glyphs.Spark, "Apps and files" => Glyphs.Folder, "Extras" => Glyphs.Layers, _ => Glyphs.Gear }, g.Count(), found, null, g.Count(c => WayOf(c)?.Hidden == true));
            if (Open(g.Key)) foreach (var c in g) yield return Row(c);
        }

        bool first = true;
        foreach (var x in AllExtensions.Where(x => Has(x) || x.Id == "claude").OrderBy(x => x.Name))
        {
            var mine = groups.FirstOrDefault(g => g.Key == x.Name)?.ToList() ?? [];
            var head = FoldRow(x.Name, x.Glyph, mine.Count, found, x);
            if (first) head.Heading = "Your apps";
            first = false;
            yield return head;
            if (Open(x.Name)) foreach (var c in mine) yield return Row(c);
        }
        var others = AllExtensions.Where(x => !Has(x) && x.Id != "claude").OrderBy(x => x.Name).ToList();
        if (others.Count > 0)
        {
            const string none = NotHere;
            yield return FoldRow(none, Glyphs.Tiles, others.Count, found);
            if (Open(none)) foreach (var x in others) yield return new() { Key = "ext:" + x.Id, Title = x.Name, Glyph = x.Glyph, Inset = !found, Right = x.About, Verb = "" };
        }

        first = true;
        var select = KeyRow(3, Glyphs.Caret);
        yield return new() { Key = select.Key, Title = select.Title, Glyph = Glyphs.Caret, Heading = "More shortcuts", Verb = "Set a shortcut", Cells = new("", KeysFor(3) == 0 ? "" : KeyName(KeysFor(3)), binding == keyRows[3], Clash(KeysFor(3)), null, null, () => select.Run!(), null), Run = select.Run };
        foreach (var (key, way) in cfg.Ways.Where(w => w.Key.StartsWith(OfApp) || IsThing(w.Key)).ToList())
        {
            string name = NameOfWay(key);
            yield return new()
            {
                Key = "way:" + key, Title = name, Glyph = key.StartsWith(OfFile) ? Glyphs.File : key.StartsWith(OfScene) ? Glyphs.Layers : Glyphs.Tiles, Heading = first ? "Your apps, files and scenes" : null, Verb = "Set a shortcut",
                Cells = new(way.Short, way.Keys == 0 ? "" : KeyName(way.Keys), binding == "can:" + key, Clash(way.Keys), null, () => NameTo(key, name), () => BindTo(key, name), null), Run = () => { BindTo(key, name); return false; }
            };
            first = false;
        }
        first = true;
        foreach (var s in cfg.Shortcuts.Where(s => !s.Given || s.Keys != 0))
        {
            yield return new()
            {
                Key = "own:" + s.Word, Title = s.Name != "" ? s.Name : s.Word, Glyph = Glyphs.Link, Heading = first ? "Your own commands" : null, Verb = "Set a shortcut",
                Cells = new(s.Word, s.Keys == 0 ? "" : KeyName(s.Keys), binding == "own:" + s.Word, Clash(s.Keys), null, null, () => BindOwn(s), null), Run = () => { BindOwn(s); return false; }
            };
            first = false;
        }
    }

    /// The short name, the keys and the switch, each in its own column.
    FrameworkElement Columns(Line l)
    {
        var res = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 10, 0) };
        FrameworkElement Cell(FrameworkElement inside, string spoken, Action? run, double wide)
        {
            inside.HorizontalAlignment = HorizontalAlignment.Left;
            if (run == null) return new Grid { Width = wide, Children = { inside } };
            var b = Flat(inside, spoken, run, double.NaN, 28);
            (b.HorizontalAlignment, b.MinWidth) = (HorizontalAlignment.Left, 30);
            inside.Margin = new Thickness(7, 0, 7, 0);
            return new Grid { Width = wide, Children = { b } };
        }
        TextBlock Quiet(string t) { var q = Text(t, 13, "Mut"); return q; }
        res.Children.Add(Cell(l.Short != "" ? Text(l.Short, 13, "Text") : l.Rename != null ? Quiet("Add") : new Grid(), l.Short != "" ? "Short name " + l.Short : "Add a short name", l.Rename, 82));
        FrameworkElement keys = l.Bind == null ? new Grid() : l.Waits ? Text("Press the keys", 13, "Text") : l.Keys == "" ? Quiet("Add") : l.Clash ? Text(l.Keys, 13, "Low") : Caps(l.Keys);
        res.Children.Add(Cell(keys, l.Keys != "" ? "Shortcut " + l.Keys + (l.Clash ? ", already in use" : "") : "Add a shortcut", l.Bind, 132));
        var end = new Grid { Width = 36 };
        if (l.On is { } on)
        {
            var b = new Button { Style = Res("Flat"), Width = 36, Height = 28, Content = SwitchFor(on) };
            AutomationProperties.SetName(b, on ? "Shown in search" : "Hidden from search");
            b.Click += (_, _) => l.Flip?.Invoke();
            end.Children.Add(b);
        }
        res.Children.Add(end);
        return res;
    }

    /// Above the table, and it stays put while the list moves.
    readonly DockPanel columnNames = new() { Visibility = Visibility.Collapsed, LastChildFill = false, Height = 30, Margin = new Thickness(19, 0, 28, 0), VerticalAlignment = VerticalAlignment.Top };
    void NameColumns()
    {
        bool on = view == Options && group == CommandTable && Filter == "";
        columnNames.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        scroll.Margin = new Thickness(0, on ? 28 : 0, 0, 0);
        if (!on || columnNames.Children.Count > 0) return;
        foreach (var (t, wide, dock) in new[] { ("Show", 36.0, Dock.Right), ("Shortcut", 125, Dock.Right), ("Short name", 82, Dock.Right), ("Command", double.NaN, Dock.Left) })
        {
            var h = Text(t, 12, "Mut");
            h.Width = wide;
            DockPanel.SetDock(h, dock);
            columnNames.Children.Add(h);
        }
    }
}
