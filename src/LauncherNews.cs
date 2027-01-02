using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;

namespace Winnow;

/// What's new, for every version.
sealed partial class Launcher
{
    const string WhatsNew = "What's new";
    bool older;      // the versions from before the last few
    bool justUpdated; // said in the bar, until it's closed once

    Item NewsPage() => Page(WhatsNew, Glyphs.Gift, "In every version");

    IEnumerable<Item> News()
    {
        if (update is { } u && u.Notes.Count > 0)
        {
            foreach (var item in Rows(u.Version + (ready ? ", ready to install" : ", available"), u.Version.ToString(), u.Notes, false)) yield return item;
            yield return new() { Key = "news:get", Title = $"Update to {u.Version}", Glyph = Glyphs.Down, Verb = ready ? "Restart" : "Install and restart", Run = () => { Go(Options); InstallUpdate(u); return false; } };
        }
        const int few = 6;
        foreach (var (c, at) in Changes.All.Take(older ? int.MaxValue : few).Select((c, at) => (c, at)))
            foreach (var (item, n) in Rows($"{c.Version}   {c.Date}", c.Version.ToString(), c.Lines, true).Select((item, n) => (item, n)))
            {
                if (at == few && n == 0) item.Key = "news:older"; // where that row was, so you go on reading from there
                yield return item;
            }
        if (!older && Changes.All.Count > few) yield return new() { Key = "news:older", Title = "Older versions", Glyph = Glyphs.More, Gap = true, Verb = "Show", Run = () => { older = true; moved = true; Render(false); return false; } };
    }

    IEnumerable<Item> Rows(string heading, string version, List<(string text, string? tryIt)> lines, bool here) => lines.Select((l, n) => new Item
    {
        Key = $"news:{version}:{n}", Title = l.text, Wraps = true, Rich = l.text.Contains("**"), Heading = n == 0 ? heading : null, Picture = Dot, Right = here ? l.tryIt ?? "" : "", Verb = here && l.tryIt != null ? "Try it" : "",
        Run = !here || l.tryIt == null ? null : () => { view = Home; box.Text = l.tryIt; box.CaretIndex = box.Text.Length; return false; }
    });

    static FrameworkElement Dot()
    {
        var d = new Ellipse { Width = 5, Height = 5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        d.SetResourceReference(Shape.FillProperty, "Mut");
        return d;
    }
}
