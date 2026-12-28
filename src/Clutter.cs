using System;
using System.Collections.Generic;

namespace Winnow;

/// Folders that tools fill with thousands of files nobody opens by hand.
static class Clutter
{
    static readonly HashSet<string> folders = new(StringComparer.OrdinalIgnoreCase)
    {
        "node_modules", "bower_components", ".git", ".svn", ".hg", "__pycache__", ".venv", "venv", "site-packages", ".tox", ".mypy_cache", ".pytest_cache",
        ".npm", ".pnpm-store", ".yarn", ".nuget", ".cargo", ".rustup", ".gradle", ".m2", ".cache", ".next", ".nuxt", ".svelte-kit", ".turbo", ".parcel-cache", "$Recycle.Bin"
    };

    /// True for things inside one of them. The folder itself can still be found.
    public static bool Holds(string path)
    {
        var parts = path.Split('\\');
        for (int i = 0; i < parts.Length - 1; i++) if (folders.Contains(parts[i])) return true;
        return false;
    }
}
