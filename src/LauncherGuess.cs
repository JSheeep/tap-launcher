using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Winnow;

/// When nothing makes sense of what you typed, the AI on this PC can say which command you probably mean. It only ever suggests: Enter still does it, and not before.
sealed partial class Launcher
{
    readonly Dictionary<string, string> guesses = new(StringComparer.OrdinalIgnoreCase); // "?" while it's thinking, empty when it had none

    IEnumerable<Item> Guessed(string text)
    {
        if (!Brain.Ready(cfg.Model) || text.Length < 6 || !text.Contains(' ')) yield break;
        if (!guesses.TryGetValue(text, out var guess)) { yield return new() { Key = "guess", Title = "Work out what I mean", Glyph = Glyphs.Spark, Right = OnThisPc, Gap = true, Verb = "Try", Run = () => { Guess(text); return false; } }; yield break; }
        if (guess == "?") { yield return new() { Key = "guess", Title = "Working it out", Glyph = Glyphs.Spark, Right = OnThisPc, Gap = true, Verb = "" }; yield break; }
        if (guess != "" && Meant(guess) is { } it)
        {
            it.Key = "guess";
            (it.Title, it.By, it.Right, it.Gap, it.Learn, it.AppId) = (Deeds(it), $"“{guess}”", "Is this it?", true, null, null);
            it.More = [("Always do this for it", () => { cfg.Shortcuts.RemoveAll(s => s.Word == text.ToLowerInvariant()); cfg.Shortcuts.Add(new() { Word = text.ToLowerInvariant(), Name = text, Link = Own.Say + guess }); Misses.Remove(text); cfg.Save(); Render(true); Say("Saved to your commands"); })];
            yield return it;
        }
        else yield return new() { Key = "guess", Title = "That doesn't seem to be something Winnow does", Glyph = Glyphs.Spark, Right = "Ask it instead", Gap = true, Verb = "Ask", Run = () => { AskHere(text); return false; } };
    }

    /// Only a sentence Winnow understands by itself counts. Anything else the AI makes up leads nowhere.
    Item? Meant(string guess)
    {
        bool was = seeking;
        seeking = true;
        try { return Said(guess).rows.FirstOrDefault(i => i.Run != null) ?? Act(guess); } finally { seeking = was; }
    }

    async void Guess(string text)
    {
        if (Brain.Of(cfg.Model) is not { } m) return;
        guesses[text] = "?";
        Render(false);
        string got = "";
        brainRest.Start();
        bool light = Playing();
        try { got = await System.Threading.Tasks.Task.Run(() => Brain.Guess(m, text, cfg.Scenes.Select(s => s.Name), light)); }
        catch (Exception ex) { Log.Write("ai guess", ex); Brain.LetGo(); }
        guesses[text] = got;
        if (guesses.Count > 60) guesses.Remove(guesses.Keys.First());
        Refresh(open && box.Text.Trim() == text);
    }
}
