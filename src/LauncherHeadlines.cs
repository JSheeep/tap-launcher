using System;
using System.Collections.Generic;
using System.Linq;

namespace Winnow;

/// The news, only when you ask for it: headlines from the sites you chose. Enter opens one in your browser.
sealed partial class Launcher
{
    const string Headlines = "News", Sources = "News sites", AddFeed = "Add news site";
    List<Story>? stories;
    List<string> silent = [];
    string storiesOf = "", newsKind = "", addsFeed = "";
    long newsAt = -10_000_000;
    bool gettingNews;

    Item NewsRow() => new() { Key = Headlines, Learn = Headlines, Title = Headlines, Glyph = Glyphs.Rows, Right = cfg.Feeds.Count > 0 ? "The latest headlines" : "Choose your sites", Verb = "Open", Opens = true, Run = () => { ToNews("", ""); return false; } };

    void ToNews(string kind, string words)
    {
        if (cfg.Feeds.Count == 0) { Go(Sources); return; }
        Go(Headlines);
        newsKind = kind;
        if (words != "") { box.Text = words; box.CaretIndex = words.Length; }
        else Render(true);
    }

    IEnumerable<Item> NewsAsked(string text)
    {
        if (Feeds.Read(text) is not { } ask) yield break;
        if (!text.Trim().Contains(' ')) yield break; // just "news" is found by its name
        string kind = ask.StartsWith("kind ") ? ask[5..] : "", words = ask == "all" || kind != "" ? "" : ask;
        var it = NewsRow();
        if (cfg.Feeds.Count > 0) it.Title = words != "" ? $"News about “{words}”" : kind != "" ? $"{kind} news" : "News";
        it.Run = () => { ToNews(kind, words); return false; };
        yield return it;
    }

    async void GetNews()
    {
        string of = string.Join("|", cfg.Feeds.Select(f => f.Link));
        if (gettingNews || storiesOf == of && Environment.TickCount64 - newsAt < 600_000) return;
        gettingNews = true;
        try
        {
            var from = cfg.Feeds.ToList();
            (stories, silent) = await System.Threading.Tasks.Task.Run(() => Feeds.All(from));
            (storiesOf, newsAt) = (of, Environment.TickCount64);
            if (stories.Count == 0) newsAt -= 585_000; // so it soon tries again
            foreach (var f in from) if (stories.FirstOrDefault(s => s.From == f.Name) is { } s) _ = SiteIcons.Get(f.Name, s.Link, () => Refresh(open && view is Headlines or Sources));
        }
        catch (Exception ex) { Log.Write("news", ex); (stories, storiesOf, newsAt) = ([], of, Environment.TickCount64 - 585_000); }
        gettingNews = false;
        Refresh(open && view == Headlines);
    }

    IEnumerable<Item> HeadlineRows()
    {
        GetNews();
        string q = box.Text.Trim().ToLowerInvariant();
        if (stories == null || stories.Count == 0 && gettingNews) { yield return new() { Key = "news:wait", Title = "Getting the headlines", Glyph = Glyphs.Rows, Verb = "" }; yield break; }
        var kinds = Feeds.Known.Where(k => k.group == newsKind).Select(k => k.link).ToHashSet();
        var names = cfg.Feeds.Where(f => newsKind == "" || kinds.Contains(f.Link)).Select(f => f.Name).ToHashSet();
        var words = q.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var show = stories.Where(s => names.Contains(s.From) && words.All(w => s.Title.Contains(w, StringComparison.OrdinalIgnoreCase) || s.From.Contains(w, StringComparison.OrdinalIgnoreCase))).ToList();
        if (q == "" && show.Count > 4 && Brain.Ready(cfg.Model)) yield return new() { Key = "news:sum", Title = "Sum up the headlines", Glyph = Glyphs.Spark, Right = OnThisPc, Verb = "Sum up", Run = () => { SumUpNews(show); return false; } };
        var now = DateTime.UtcNow;
        foreach (var s in show)
        {
            string ago = Feeds.Ago(s.At, now);
            yield return new()
            {
                Key = "news:" + s.Link, Title = s.Title, Right = s.From + (ago != "" ? ", " + ago : ""), Glyph = Glyphs.Rows, Picture = () => SitePicture(s.From), Verb = "Read", Run = () => Shell.Open(s.Link),
                More = [("Copy the link", () => { if (Copy(s.Link)) Say("Copied"); }), ("Search the web for it", () => { if (Shell.Open(cfg.WebSearch.Replace("{0}", Esc(s.Title)))) Dismiss(false); })]
            };
        }
        if (stories.Count == 0) yield return Again1("news:none", "Couldn't get the headlines", () => (stories, storiesOf, newsAt) = (null, "", 0));
        else if (show.Count == 0) yield return new() { Key = "news:none", Title = q != "" ? "No headlines about that right now" : $"None of your sites are about {newsKind.ToLowerInvariant()}", Says = true };
        if (q != "") yield return new() { Key = "news:web", Title = $"Search the web for “{Short(box.Text.Trim())}” news", Glyph = Glyphs.Web, Gap = true, Verb = "Search", Run = () => Shell.Open(cfg.WebSearch.Replace("{0}", Esc(box.Text.Trim() + " news"))) };
        var all = Page(Sources, Glyphs.Gear, silent.Count > 0 && silent.Count < 4 ? "No answer from " + string.Join(", ", silent) : "");
        all.Title = "Choose your news sites";
        all.Gap = q == "";
        yield return all;
    }

    IEnumerable<Item> SourceRows()
    {
        Item One(string name, string link, string? head, bool own)
        {
            bool on = cfg.Feeds.Any(f => f.Link == link);
            return new()
            {
            Key = "feed:" + link, Title = name, Glyph = Glyphs.Rows, Picture = () => SitePicture(name), By = own ? new Uri(link).Host : "", Heading = head, Switch = on, Verb = on ? "Turn off" : "Turn on",
            Run = () =>
            {
                if (on) cfg.Feeds.RemoveAll(f => f.Link == link); else cfg.Feeds.Add(new() { Name = name, Link = link });
                cfg.Save();
                moved = true;
                Render(false);
                return false;
            }
            };
        }
        if (cfg.Feeds.Count > 0) yield return new() { Key = "feed:go", Title = "See the headlines", Glyph = Glyphs.Rows, Right = cfg.Feeds.Count == 1 ? "1 site" : cfg.Feeds.Count + " sites", Run = () => { ToNews("", ""); return false; } };
        yield return new() { Key = AddFeed, Title = AddFeed, Glyph = Glyphs.Plus, Right = "Any site or blog with a feed", Verb = "Add", Run = () => { Go(AddFeed); return false; } };
        bool first = true;
        foreach (var f in cfg.Feeds.Where(f => Feeds.Known.All(k => k.link != f.Link)).ToList()) { yield return One(f.Name, f.Link, first ? "Yours" : null, true); first = false; }
        string group = "";
        foreach (var (g, name, link) in Feeds.Known) { yield return One(name, link, g != group ? g : null, false); group = g; }
    }

    IEnumerable<Item> FeedDraft()
    {
        string t = box.Text.Trim();
        if (t == "") yield break;
        if (addsFeed == t) { yield return new() { Key = "feed:wait", Title = "Looking for its feed", Says = true }; yield break; }
        bool fits = !t.Contains(' ') && t.Contains('.');
        if (!fits) yield break;
        yield return new() { Key = "feed:add", Title = $"Add {Short(t)}", Glyph = Glyphs.Plus, Verb = "Add", Run = () => { LookForFeed(t); return false; } };
    }

    async void LookForFeed(string t)
    {
        addsFeed = t;
        Render(false);
        Feed? found = null;
        string wrong = "This site doesn't offer a feed";
        try { found = await System.Threading.Tasks.Task.Run(() => Feeds.Find(t)); }
        catch (Exception ex) { Log.Write("add news: " + ex.Message); wrong = "Couldn't reach that site"; }
        addsFeed = "";
        if (!open || view != AddFeed || box.Text.Trim() != t) return;
        if (found == null) { Render(false); Say(wrong); return; }
        if (cfg.Feeds.All(f => f.Link != found.Link)) { cfg.Feeds.Add(found); cfg.Save(); }
        Go(Sources);
        Say($"Added {found.Name}");
    }
}
