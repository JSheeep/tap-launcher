using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Winnow;

/// Small parts of the look: one thing at a time beside the clock, menus you can type in, and answers with both sides.
sealed partial class Launcher
{
    // ---------- beside the clock ----------
    readonly List<(UIElement what, Func<string> says, Action run)> waitingInBar = [];

    /// Only the most important one shows. The rest is a number, and a click lists them.
    void OnlyOne()
    {
        int missed = unread.Count;
        barMissed.Visibility = missed > 0 && notice == "" ? Visibility.Visible : Visibility.Collapsed;
        string many = missed == 1 ? "1 message" : missed + " messages";
        var bell = Draw(Glyphs.Bell, 15, "Text");
        var n = Text(missed.ToString(), 13, "Text");
        n.Margin = new Thickness(6, 0, 0, 0);
        barMissed.Content = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(9, 0, 9, 0), Children = { bell, n } };
        System.Windows.Automation.AutomationProperties.SetName(barMissed, many);
        (UIElement, Func<string>, Action)[] order =
        [
            (barNews, () => $"What's new in {Updates.Current}", () => Go(WhatsNew)),
            (barTimer, () => Coming().FirstOrDefault() is { } t ? $"{(t.Name == "" ? "Timer" : t.Name)}, {t.Left()}" : "Timer", () => { expanded = true; Render(true); }),
            (barMissed, () => many, () => { expanded = true; Render(true); }),
            (barLow, () => LowBattery is { } d ? LowText(d) : "", () => Go(Devices)),
            (barFresh, () => System.IO.Path.GetFileName(freshPath), () => { if (Shell.Open(freshPath)) Dismiss(false); else Say("Couldn't open it. It may have been moved, or no app opens that kind"); }),
            (barUpdate, UpdateSays, () => { if (update is { } u && ready) InstallUpdate(u); else Go(UpdatesPage); })
        ];
        waitingInBar.Clear();
        waitingInBar.AddRange(order.Where(o => o.Item1.Visibility == Visibility.Visible));
        foreach (var w in waitingInBar.Skip(1)) w.what.Visibility = Visibility.Collapsed;
        barMore.Visibility = waitingInBar.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        ((TextBlock)barMore.Content).Text = $"  +{waitingInBar.Count - 1}  ";
        System.Windows.Automation.AutomationProperties.SetName(barMore, $"{waitingInBar.Count - 1} more");
    }

    void BarMore() => ShowMenu(barMore, waitingInBar.Skip(1).Select(w => new Entry(Trim(w.says()), w.run, Glyph: w.what == barMissed ? Glyphs.Bell : w.what == barLow ? Glyphs.Battery : w.what == barFresh ? Glyphs.File : w.what == barTimer ? Glyphs.Clock : Glyphs.Down)).ToList(), System.Windows.Controls.Primitives.PlacementMode.Bottom);

    /// A download goes on after Winnow closes, and this shows how far it is.
    void StillGetting()
    {
        if (open) return;
        if (Brain.Getting != "") ProgressTab.Show("Getting " + (Brain.Of(Brain.Getting)?.Name ?? "the AI"), () => Brain.Done, Percent, () => Brain.Getting == "" || open, () => { Open(); Go(BrainPage); });
        if (Translation.Now is { Length: > 0 } code) ProgressTab.Show("Getting " + Translation.NameOf(code), () => Translation.Percent / 100.0, () => Translation.Percent + "%", () => Translation.Now != code || open, () => { Open(); Go(Languages); });
    }

    // ---------- typing in a menu ----------
    /// Letters narrow it down, like they do everywhere else.
    void Finds(ContextMenu m, List<string> names)
    {
        var all = m.Items.OfType<MenuItem>().ToList();
        string typed = "";
        var says = new TextBlock { Text = "Type to find", FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center };
        says.SetResourceReference(TextBlock.ForegroundProperty, "Mut");
        // A short menu is read at a glance, so there the line only comes once you type.
        bool few = all.Count < 6;
        var line = new MenuItem { Header = says, Focusable = false, IsHitTestVisible = false, Visibility = few ? Visibility.Collapsed : Visibility.Visible };
        m.Items.Insert(0, line);
        var none = new MenuItem { Focusable = false, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        m.Items.Insert(1, none);
        void Show()
        {
            says.Text = typed == "" ? "Type to find" : typed;
            line.Visibility = few && typed == "" ? Visibility.Collapsed : Visibility.Visible;
            says.SetResourceReference(TextBlock.ForegroundProperty, typed == "" ? "Mut" : "Text");
            for (int i = 0; i < all.Count; i++) all[i].Visibility = typed.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(p => names[i].Contains(p, StringComparison.CurrentCultureIgnoreCase)) ? Visibility.Visible : Visibility.Collapsed;
            bool any = all.Any(i => i.Visibility == Visibility.Visible);
            none.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
            if (any) { all.First(i => i.Visibility == Visibility.Visible).Focus(); return; }
            var t = new TextBlock { Text = $"Nothing here called “{typed.Trim()}”", FontSize = 12.5, MaxWidth = 220, TextTrimming = TextTrimming.CharacterEllipsis };
            t.SetResourceReference(TextBlock.ForegroundProperty, "Mut");
            none.Header = t;
            m.Focusable = true;
            m.Focus(); // so Enter doesn't run one that isn't there
        }
        m.PreviewTextInput += (_, e) => { if (e.Text.Length == 0 || char.IsControl(e.Text[0])) return; typed += e.Text; e.Handled = true; Show(); };
        m.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Space && typed != "") { typed += " "; e.Handled = true; Show(); }
            else if (e.Key == Key.Back) { if (typed != "") typed = typed[..^1]; e.Handled = true; Show(); }
            else if (e.Key == Key.Escape && typed != "") { typed = ""; e.Handled = true; Show(); }
        };
    }

    // ---------- answers ----------
    FrameworkElement BothSides(string a, string b, string note)
    {
        var g = new Grid { Height = BigHeight };
        g.ColumnDefinitions.Add(new());
        g.ColumnDefinitions.Add(new() { Width = new GridLength(44) });
        g.ColumnDefinitions.Add(new());
        void Put(string t, string color, int at, string under)
        {
            var words = Text(t, t.Length > 18 ? 16 : 22, color);
            (words.FontWeight, words.TextTrimming, words.HorizontalAlignment) = (FontWeights.Medium, TextTrimming.CharacterEllipsis, HorizontalAlignment.Center);
            var side = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { words } };
            if (under != "") { var u = Text(under, 12, "Mut"); u.HorizontalAlignment = HorizontalAlignment.Center; side.Children.Add(u); }
            Grid.SetColumn(side, at);
            g.Children.Add(side);
        }
        Put(a, "Mut", 0, "");
        Put(b, "Text", 2, note);
        var arrow = Draw("M5 12h14M13 6l6 6-6 6", 18, "Mut");
        (arrow.HorizontalAlignment, arrow.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        Grid.SetColumn(arrow, 1);
        g.Children.Add(arrow);
        return g;
    }

    /// The same question the other way around, when there is one.
    static string? Turned(Item i)
    {
        if (i.Sides is not var (a, b)) return null;
        if (i.Key == "translate") return b;
        if (i.Glyph != Glyphs.Swap) return null;
        // "5 mi" and "8.05 km", or "20 usd in eur" and "€18.40"
        return Regex.Match(a, @"^[\d.,]+ (\D+)$") is { Success: true } m && Regex.IsMatch(b, @"^[\d.,]+ \D+$") ? $"{b.Replace(",", "")} in {m.Groups[1].Value}" : null;
    }
}
