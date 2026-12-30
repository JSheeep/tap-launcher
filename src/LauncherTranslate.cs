using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Winnow;

/// Something typed or selected, in the other language.
sealed partial class Launcher
{
    const string Offline = "Offline translation";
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
            try { return Translation.Do(r.Words, r.Code); }
            catch (Exception ex) { Log.Write("translate", ex); return ""; }
        }, answer =>
        {
            translating = false;
            var next = asking;
            if (next == r) { asking = null; said = (r.Words, r.Code, answer); if (!open) Translation.LetGo(); Refresh(view == Home && Query != ""); }
            else if (next != null && open) Ask(next);
        });
    }

    static string Online(Translation.Request r) => $"https://translate.google.com/?sl=auto&tl={r.Code}&op=translate&text={Uri.EscapeDataString(r.Words)}";

    Item WithGoogle(Translation.Request r) => new() { Key = "translate:web", Title = $"Translate to {r.To} with Google", Glyph = Glyphs.Web, Right = "In your browser", Run = () => Shell.Open(Online(r)) };

    IEnumerable<Item> Translated(Translation.Request r)
    {
        if (!r.Ours || r.Words.Length > 10_000) { yield return WithGoogle(r); yield break; }
        if (!Translation.Here)
        {
            yield return GetTranslation($"Translate to {r.To} on this PC");
            yield return WithGoogle(r);
            yield break;
        }
        if (said.words == r.Words && said.code == r.Code)
        {
            string answer = said.answer, ready = answer.Replace("\n", Environment.NewLine);
            if (answer == "") { yield return new() { Key = "translate", Title = "Couldn't translate that", Glyph = Glyphs.Swap, Verb = "" }; yield return WithGoogle(r); yield break; }
            yield return new()
            {
                Key = "translate", Title = answer, Wraps = true, Right = r.To, Glyph = Glyphs.Swap, Verb = "Paste", Run = () => { Paste(ready); return false; },
                More = [("Copy", () => { if (Copy(ready)) Say("Copied"); }), ("Compare with Google", () => { if (Shell.Open(Online(r))) Dismiss(false); })]
            };
            yield break;
        }
        Ask(r);
        // What was there stays until the new one is ready, so it doesn't flicker while typing.
        yield return new() { Key = "translate", Title = said.code == r.Code && said.answer != "" && r.Words.StartsWith(said.words) ? said.answer : "Translating", Wraps = true, Right = r.To, Glyph = Glyphs.Swap, Verb = "" };
    }

    /// Selected text that's in Spanish is nearly always there to be understood. For English it's one of the choices.
    IEnumerable<Item> TranslateTaken(string text, bool first)
    {
        var r = Translation.Guess(takenWhole);
        bool spanish = r.Code == "en", now = spanish && Translation.Here || askedFor == text;
        if ((spanish || now) != first || !Regex.IsMatch(text, @"\p{L}{2}")) yield break;
        if (now) foreach (var i in Translated(r)) yield return i;
        else yield return new() { Key = "translate", Title = $"Translate to {r.To}", Glyph = Glyphs.Swap, Verb = "Translate", Run = () => { askedFor = text; Render(true); return false; } };
    }

    Item GetTranslation(string title) => new()
    {
        Key = "translate:get", Title = Translation.Fetching ? "Downloading" : title, By = Translation.Fetching ? "" : "Nothing you translate is sent anywhere", Glyph = Glyphs.Swap,
        Right = Translation.Fetching ? "" : Translation.SizeText, ReadRight = Translation.Fetching ? () => Translation.Fetching ? Translation.Percent + "%" : "" : null,
        Verb = Translation.Fetching ? "" : "Download",
        Run = Translation.Fetching ? null : () =>
        {
            _ = GetIt();
            Render(false);
            return false;
        }
    };

    async System.Threading.Tasks.Task GetIt()
    {
        try { await Translation.Fetch(); }
        catch (Exception ex) { Log.Write("translate download", ex); if (open) Say("Couldn't download it. Try again later"); }
        Refresh(open);
    }

    Item OfflineItem()
    {
        if (!Translation.Here || Translation.Fetching) { var get = GetTranslation(Offline); if (!Translation.Fetching) get.By = "English and Spanish"; get.Key = Offline; return get; }
        return new()
        {
            Key = Offline, Title = Offline, By = "English and Spanish", Glyph = Glyphs.Swap, Right = "Downloaded", Verb = "Remove", Confirm = "Press Enter again to remove it",
            Run = () => { try { Translation.Remove(); Say("Removed"); } catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { Log.Write("translate", ex); Say("Couldn't remove it"); } Render(false); return false; }
        };
    }
}
