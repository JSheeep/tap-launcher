using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Winnow;

/// Something typed or selected, in the other language.
sealed partial class Launcher
{
    const string Languages = "Languages";
    (string words, string code, string answer) said = ("", "", "");
    Translation.Request? asking; // the latest one that's still to be done
    bool translating;
    string askedFor = ""; // selected text that a translation was chosen for

    /// Only the latest request counts: while one is being worked on, typing on just replaces the next.
    void Ask(Translation.Request r)
    {
        asking = r;
        if (translating) return;
        translating = true;
        InBackground(() =>
        {
            try { return Translation.Do(r.Words, r.From, r.Code); }
            catch (Exception ex) { Log.Write("translate", ex); return ""; }
        }, answer =>
        {
            translating = false;
            var next = asking;
            if (next == r) { asking = null; said = (r.Words, r.Code, answer); if (!open) Translation.LetGo(); Refresh(Live); }
            else if (next != null && open) Ask(next);
        });
    }

    static string Online(Translation.Request r) => $"https://translate.google.com/?sl=auto&tl={r.Code}&op=translate&text={Uri.EscapeDataString(r.Words)}";

    Item WithGoogle(Translation.Request r) => new() { Key = "translate:web", Title = $"Translate to {r.To} with Google", Glyph = Glyphs.Web, Right = "In your browser", Run = () => Shell.Open(Online(r)) };

    IEnumerable<Item> Translated(Translation.Request r)
    {
        if (r.Missing is not { } missing || r.Words.Length > 10_000) { if (Brain.Ready(cfg.Model)) yield return WithAi(r); yield return WithGoogle(r); yield break; }
        if (missing.Count > 0)
        {
            foreach (var code in missing) yield return LanguageRow(code, $"Get {Translation.NameOf(code)} on this PC");
            if (Brain.Ready(cfg.Model)) yield return WithAi(r);
            yield return WithGoogle(r);
            yield break;
        }
        if (said.words == r.Words && said.code == r.Code)
        {
            string answer = said.answer, ready = answer.Replace("\n", Environment.NewLine);
            if (answer == "") { yield return new() { Key = "translate", Title = "Couldn't translate that", Glyph = Glyphs.Trans, Verb = "" }; yield return WithGoogle(r); yield break; }
            yield return new()
            {
                Key = "translate", Title = answer, Wraps = r.Words.Length > 34 || answer.Length > 34 || answer.Contains('\n'), Sides = r.Words.Length > 34 || answer.Length > 34 || answer.Contains('\n') ? null : (r.Words, answer), Right = r.To, Glyph = Glyphs.Trans, Verb = "Paste", Run = () => { Paste(ready); return false; },
                More = [("Copy", () => { if (Copy(ready)) Say("Copied"); }), ("Compare with Google", () => { if (Shell.Open(Online(r))) Dismiss(false); })]
            };
            yield break;
        }
        Ask(r);
        // What was there stays until the new one is ready, so it doesn't flicker while typing.
        yield return new() { Key = "translate", Title = said.code == r.Code && said.answer != "" && r.Words.StartsWith(said.words) ? said.answer : "Translating", Wraps = true, Right = r.To, Glyph = Glyphs.Trans, Verb = "" };
    }

    /// Selected text in another language is nearly always there to be understood. For English it's one of the choices.
    IEnumerable<Item> TranslateTaken(string text, bool first)
    {
        var r = Translation.Guess(takenWhole);
        bool foreign = r.Code == "en", now = foreign && r.Missing is { Count: 0 } || askedFor == text;
        if ((foreign || now) != first || !Regex.IsMatch(text, @"\p{L}{2}")) yield break;
        if (now) foreach (var i in Translated(r)) yield return i;
        else yield return new() { Key = "translate", Title = $"Translate to {r.To}", Glyph = Glyphs.Trans, Verb = "Translate", Run = () => { askedFor = text; Render(true); return false; } };
    }

    // ---------- the languages ----------
    Item LanguagesPage()
    {
        var have = Translation.Packs.Where(p => Translation.Have.Contains(p.code)).Select(p => p.name).ToList();
        return Page(Languages, Glyphs.Trans, have.Count == 0 ? "On this PC, once downloaded" : have.Count < 4 ? string.Join(", ", have) : have.Count + " languages");
    }

    /// One language: to download, on its way, or here and to remove.
    Item LanguageRow(string code, string? title = null)
    {
        var (_, name, mb) = Translation.Packs.First(p => p.code == code);
        var it = new Item { Key = "lang:" + code, Title = title ?? name, By = title != null ? "Nothing you translate is sent anywhere" : "", Glyph = Glyphs.Trans, Picture = () => Tile(code[..Math.Min(2, code.Length)].ToUpperInvariant()), Right = $"{mb} MB", Verb = "Download", Run = () => { GetLanguages([code]); return false; } };
        if (Translation.Now == code) (it.Right, it.ReadRight, it.Verb, it.Run) = (Translation.Percent + "%", () => Translation.Now == code ? Translation.Percent + "%" : "", "", null);
        else if (Translation.Waits(code)) (it.Right, it.Verb, it.Run) = ("Next", "", null);
        else if (Translation.Have.Contains(code)) (it.Right, it.Verb, it.Confirm, it.Run) = ("Downloaded", "Remove", "Press again to remove " + name, () =>
        {
            try { Translation.Remove(code); Say("Removed " + name); } catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { Log.Write("translate", ex); Say("Couldn't remove it"); }
            Render(false);
            return false;
        });
        return it;
    }

    void GetLanguages(IEnumerable<string> codes)
    {
        Translation.Fetch(codes, (code, wrong) =>
        {
            if (wrong != null) { Log.Write("translate download", wrong); Translation.Stop(); if (open) Say($"Couldn't download {Translation.NameOf(code)}. Try again later"); }
            if (!open && wrong == null && !Translation.Fetching) CaughtTab.Show(Translation.NameOf(code) + " is ready", null, () => { Open(); Go(Languages); }); else if (!open) StillGetting();
            Refresh(open);
        });
        moved = true;
        Render(false);
    }

    IEnumerable<Item> LanguageRows()
    {
        var here = Translation.Packs.Where(p => Translation.Have.Contains(p.code)).ToList();
        if (here.Count > 1) yield return UsualLanguage();
        var basic = Translation.Basic.Where(c => !Translation.Have.Contains(c) && !Translation.Waits(c) && Translation.Now != c).ToList();
        if (basic.Count > 1)
            yield return new() { Key = "lang:basic", Title = "Get the basic pack", By = string.Join(", ", basic.Select(Translation.NameOf)), Glyph = Glyphs.Down, Right = Translation.Packs.Where(p => basic.Contains(p.code)).Sum(p => p.mb) + " MB", Verb = "Download", Run = () => { GetLanguages(basic); return false; } };
        bool first = true;
        foreach (var p in here.Concat(Translation.Packs.Except(here)))
        {
            var it = LanguageRow(p.code);
            if (first) it.Heading = "To and from English";
            first = false;
            yield return it;
        }
    }

    /// Which one plain English goes to, when it isn't said.
    Item UsualLanguage()
    {
        var here = Translation.Packs.Where(p => Translation.Have.Contains(p.code)).ToList();
        return Choice("Translate English to", Glyphs.Trans, here.Select(p => p.name).ToArray(), here.FindIndex(p => p.code == cfg.TranslateTo), i => Translation.Usual = cfg.TranslateTo = here[i].code);
    }
}
