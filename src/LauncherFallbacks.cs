using System;
using System.Collections.Generic;
using System.Linq;

namespace Winnow;

/// What to do with something that isn't an app, a file or a setting: search for it, or ask someone. You choose which, and in what order.
sealed partial class Launcher
{
    const string Fallbacks = "Search elsewhere";

    /// Link: where your words go in place of %s. Paste: these don't take them from a link, so they're copied for you.
    static readonly (string id, string name, string link, bool paste)[] askers =
    [
        ("claude", "Claude", "", false), ("chatgpt", "ChatGPT", "https://chatgpt.com/?q=%s", false), ("perplexity", "Perplexity", "https://www.perplexity.ai/search?q=%s", false),
        ("grok", "Grok", "https://grok.com/?q=%s", false), ("googleai", "Google AI Mode", "https://www.google.com/search?udm=50&q=%s", false),
        ("gemini", "Gemini", "https://gemini.google.com/app", true), ("copilot", "Copilot", "https://copilot.microsoft.com", true)
    ];

    /// Each of them, also the ones that are off. Your own come from Shortcuts.
    List<(string id, string name)> AllFallbacks() => [("web", Array.Find(Engines, e => e.url == cfg.WebSearch).name ?? "Web search"), .. askers.Select(a => (a.id, a.name)), .. Brain.Ready(cfg.Model) ? [("local", "AI on this PC")] : Array.Empty<(string, string)>(), .. cfg.TodoistKey != "" ? [("todoist", "Todoist")] : Array.Empty<(string, string)>(), .. cfg.Shortcuts.Where(s => s.Link.Contains("%s") && Own.Kind(s.Link) == "web").Select(s => ("s:" + s.Word, s.Name))];

    List<(string id, string name)> ChosenFallbacks() { var all = AllFallbacks(); return cfg.Fallbacks.Select(id => all.FirstOrDefault(a => a.id == id)).Where(a => a.id != null).ToList(); }

    Item? Fallback(string id, string text)
    {
        if (id == "web") return new() { Key = "web", Title = "Search the web", Glyph = Glyphs.Web, Verb = "Search", Run = () => Shell.Open(cfg.WebSearch.Replace("{0}", Esc(text))) };
        if (id == "local") return new() { Key = "fall:local", Title = "Ask the AI on this PC", Glyph = Glyphs.Spark, Verb = "Ask", Run = () => { AskHere(text); return false; } };
        if (id == "todoist") { var add = InTodoist(text).FirstOrDefault(); if (add != null) (add.Key, add.Title, add.Right) = ("fall:todoist", "Add to Todoist", ""); return add; }
        if (id.StartsWith("s:")) return cfg.Shortcuts.FirstOrDefault(s => s.Word == id[2..]) is { } own ? new() { Key = "fall:" + id, Title = "Search " + own.Name, Glyph = Glyphs.Web, Verb = "Search", Run = () => Shell.Open(own.Link.Replace("%s", Esc(text))) } : null;
        var a = askers.FirstOrDefault(a => a.id == id);
        if (a.id == null) return null;
        return new()
        {
            Key = "fall:" + id, Title = "Ask " + a.name, Glyph = Glyphs.Chat, IconPath = apps.FirstOrDefault(x => x.Name == a.name)?.Path, Right = a.paste ? "Copies it, to paste there" : "", Verb = "Ask",
            Run = () => id == "claude" ? AskClaude(text).First().Run!() : a.paste ? Copy(text) && Shell.Open(a.link) : Shell.Open(a.link.Replace("%s", Esc(text)))
        };
    }

    static bool IsFallback(Item i) => i.Key == "web" || i.Key.StartsWith("fall:");

    /// What was found, then files, then where else your words can go. Whatever has a line of its own above it keeps that.
    List<Item> Grouped(List<Item> all, string text)
    {
        foreach (var i in all) Classify(i);
        int last = -1;
        foreach (var i in all)
        {
            int part = IsFallback(i) ? 2 : i.Found ? 1 : 0;
            if (part < last) break; // what comes after that is a suggestion, with its own line
            if (part != last && i.Heading == null)
            {
                i.Heading = part == 0 ? "Results" : part == 1 ? "Files" : $"Use “{Short(text)}” with";
                i.Gap = false;
                if (part == 2) i.HeadRun = () => Go(Fallbacks);
            }
            last = part;
        }
        return all;
    }

    /// All of them when that's likely what you're after. Otherwise only the first, out of the way at the end.
    List<Item> FallbackRows(string text, bool nothing)
    {
        bool question = text.EndsWith('?') || text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length > 2;
        var some = ChosenFallbacks().Where(f => !(f.id == "claude" && text == taken)); // that one is at the top then
        return (nothing || question ? some.Take(5) : some.Take(1)).Select(f => Fallback(f.id, text)).OfType<Item>().ToList();
    }

    IEnumerable<Item> FallbackPage()
    {
        var on = ChosenFallbacks();
        bool first = true;
        foreach (var (id, name) in on.Concat(AllFallbacks().Where(a => on.All(o => o.id != a.id))))
        {
            bool used = on.Any(o => o.id == id);
            var it = new Item
            {
                Key = "use:" + id, Title = id == "web" ? "Web search" : name, Switch = used, Sorted = used, Heading = id == on.FirstOrDefault().id ? "Offer these, in this order" : !used && first ? "More you can offer" : null, Verb = used ? "Turn off" : "Turn on",
                Glyph = id == "web" || id.StartsWith("s:") ? Glyphs.Web : id == "todoist" ? Glyphs.Check : id == "local" ? Glyphs.Spark : Glyphs.Chat, 
                Run = () =>
                {
                    if (used && on.Count == 1) { Say("Keep at least one"); return false; }
                    if (used) cfg.Fallbacks.Remove(id); else cfg.Fallbacks.Add(id);
                    cfg.Save();
                    moved = true;
                    Render(false);
                    return false;
                }
            };
            if (askers.Any(a => a.id == id))
            {
                it.IconPath = apps.FirstOrDefault(x => x.Name == name)?.Path;
                if (it.IconPath == null) it.Picture = () => Tile(name[..1]);
            }
            if (id == "web")
            {
                var which = Choice("", Glyphs.Web, Engines.Select(e => e.name).ToArray(), Array.FindIndex(Engines, e => e.url == cfg.WebSearch), i => cfg.WebSearch = Engines[i].url);
                (it.Options, it.At, it.Take, it.Right) = (which.Options, which.At, which.Take, which.Right);
            }
            yield return it;
            if (!used) first = false;
        }
        yield return new() { Key = "use:add", Title = "Add site", Right = "A link with %s for your words", Glyph = Glyphs.Plus, Gap = true, Verb = "Add", Run = () => { newLink = oldWord = named = ""; Go(AddLink); return false; } };
    }

    void MoveSorted(int from, int to) { if (view == Fallbacks) MoveFallback(from, to); else MoveTrayRest(from, to); }

    void MoveFallback(int from, int to)
    {
        var on = ChosenFallbacks().Select(f => f.id).ToList();
        if (from < 0 || from >= on.Count || to < 0 || to >= on.Count) return;
        string it = on[from];
        on.RemoveAt(from);
        on.Insert(to, it);
        cfg.Fallbacks = on;
        cfg.Save();
        moved = true;
        Render(false);
    }
}
