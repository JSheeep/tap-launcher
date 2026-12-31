using System;
using System.Collections.Generic;
using System.Linq;

namespace Winnow;

/// What Winnow can do with one other app. It's only there when you have that app, and you can turn it off.
/// To add one: put it in the list in LauncherExtensions.cs. Everything else, like scenes, rules, timers, undo and shortcuts, follows from what's said here.
sealed record Extension(string Id, string Name, string Glyph, string About)
{
    /// Whether an app is the one this is for.
    public required Func<AppEntry, bool> Fits { get; init; }
    /// For something that isn't in the list of apps: where it is, or empty.
    public Func<string>? Program { get; init; }
    /// What Tab goes into: what to do with the words typed there. The texts are what the footer and the empty box say.
    public (string tab, string prompt, Func<AppEntry, string, IEnumerable<Item>> deeds)? Inside { get; init; }
    /// Rows for a sentence, like "cap 60". Give each a Back, the sentence that undoes it, and it also works for a while, in scenes and with undo.
    public Func<string, IEnumerable<Item>>? Said { get; init; }
    /// What a scene can set: its name, and the choices, each with the sentence that does it.
    public Func<(string title, (string shown, string says)[] choices, int now)?>? InScene { get; init; }
    /// Things to type, to show what it can do.
    public string[] Try { get; init; } = [];
}
