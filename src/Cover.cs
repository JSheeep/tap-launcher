using System;

namespace Winnow;

/// Decides which cover goes with which song. Players announce a new title first and its cover a moment later,
/// so the cover read right after a change is often still the last song's. It's read again until things settle.
sealed class Cover
{
    static readonly TimeSpan settle = TimeSpan.FromSeconds(10);
    string song = "";
    byte[]? art;
    DateTime until;

    /// True while the cover might still change.
    public bool Settling(DateTime now) => now < until;

    /// Look again for a while, for when nobody has been watching.
    public void Recheck(DateTime now) => until = now + settle;

    public byte[]? For(string title, DateTime now, Func<byte[]?> read)
    {
        if (title != song) { song = title; until = now + settle; }
        if (art != null && now >= until) return art;
        var fresh = read();
        if (fresh == null) { if (now >= until) art = null; } // a cover that never came: don't leave the last one up
        else if (art == null || !art.AsSpan().SequenceEqual(fresh)) art = fresh; // the same bytes keep the same array, so nothing redraws
        return art;
    }
}
