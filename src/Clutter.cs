using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Winnow;

/// Folders that tools fill with thousands of files nobody opens by hand.
static class Clutter
{
    static readonly HashSet<string> folders = new(StringComparer.OrdinalIgnoreCase)
    {
        "node_modules", "bower_components", ".git", ".svn", ".hg", "__pycache__", ".venv", "venv", "site-packages", ".tox", ".mypy_cache", ".pytest_cache",
        ".npm", ".pnpm-store", ".yarn", ".nuget", ".cargo", ".rustup", ".gradle", ".m2", ".cache", ".next", ".nuxt", ".svelte-kit", ".turbo", ".parcel-cache", "$Recycle.Bin", ".godot", ".vs", ".idea", "steamapps", "WindowsApps", "WinSxS", "assembly"
    };

    /// True for things inside one of them. The folder itself can still be found.
    public static bool Holds(string path)
    {
        var parts = path.Split('\\');
        for (int i = 0; i < parts.Length - 1; i++) if (folders.Contains(parts[i])) return true;
        return false;
    }

    /// What programs keep for themselves.
    static readonly HashSet<string> theirs = new(StringComparer.OrdinalIgnoreCase)
    {
        ".vdf", ".acf", ".meta", ".uid", ".import", ".res", ".tres", ".tscn", ".cache", ".tmp", ".log", ".lock", ".dll", ".sys", ".pdb", ".obj", ".o", ".lib", ".map", ".tgz", ".pak", ".manifest", ".mui", ".cat", ".etl", ".db-wal", ".db-shm", ".bak", ".d", ".pyc", ".resx", ".ini", ".dat", ".bin"
    };
    static readonly HashSet<string> code = new(StringComparer.OrdinalIgnoreCase)
    {
        ".c", ".h", ".cpp", ".hpp", ".cs", ".gd", ".js", ".mjs", ".cjs", ".jsx", ".ts", ".tsx", ".py", ".rs", ".go", ".java", ".kt", ".lua", ".rb", ".php", ".css", ".scss", ".json", ".xml", ".yml", ".yaml", ".toml", ".sh", ".shader", ".shadergraph", ".hlsl", ".glsl", ".csproj", ".sln"
    };
    static readonly HashSet<string> papers = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf", ".docx", ".doc", ".xlsx", ".xls", ".csv", ".pptx", ".ppt", ".txt", ".md", ".rtf", ".odt", ".png", ".jpg", ".jpeg", ".heic", ".gif", ".webp", ".svg", ".psd", ".mp4", ".mov", ".mkv", ".mp3", ".wav", ".flac", ".m4a", ".zip", ".exe", ".msi", ".lnk", ".url"
    };
    static readonly HashSet<string> workings = new(StringComparer.OrdinalIgnoreCase) { "obj", "bin", "build", "dist", "out", "target", "Library", "Temp", "tmp", "cache", "captures", "imported", "vendor", "third_party", "addons", "Plugins", "tests", "test", "fixtures", "samples", "references" };

    static readonly string[] yours = Yours().Where(p => p.Length > 3).Select(p => p.TrimEnd('\\') + "\\").Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    static IEnumerable<string> Yours()
    {
        foreach (var f in new[] { Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.MyPictures, Environment.SpecialFolder.MyVideos, Environment.SpecialFolder.MyMusic }) yield return Environment.GetFolderPath(f);
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        foreach (var f in new[] { "Downloads", "Documents", "Desktop", "Pictures", "Videos", "Music", "iCloudDrive", "OneDrive", "Dropbox", "Google Drive" }) yield return home + "\\" + f;
    }
    static readonly string[] system = new[] { Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData }
        .Select(Environment.GetFolderPath).Where(p => p.Length > 3).Select(p => p + "\\").ToArray();

    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> projects = new(StringComparer.OrdinalIgnoreCase);

    static bool InProject(string path)
    {
        if (projects.Count > 8000) projects.Clear();
        for (var dir = Path.GetDirectoryName(path); dir is { Length: > 3 }; dir = Path.GetDirectoryName(dir))
            if (projects.GetOrAdd(dir, d => Directory.Exists(d + @"\.git") || Directory.Exists(d + @"\ProjectSettings") || File.Exists(d + @"\package.json") || File.Exists(d + @"\project.godot") || File.Exists(d + @"\Cargo.toml"))) return true;
        return false;
    }

    /// "a50ae14a97940a8e10ee7c449d53c19c" and the like: named by a program, for itself.
    public static bool Random(string bare) => bare.Length > 11 && System.Text.RegularExpressions.Regex.IsMatch(bare, @"^(?=.*\d)(?=.*[a-f])(?:[0-9a-f]{12,}|\{?[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}\}?)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// Whether it fits well enough to come up while you search for anything: its name starts with what was typed or has it as a whole word, and it's not far down in your own folders.
    static bool Close(FileEntry f, string q, string[] words, string bare, string ext, bool asked)
    {
        const StringComparison any = StringComparison.OrdinalIgnoreCase;
        if (!f.Folder && !asked && !papers.Contains(ext)) return false;
        if (yours.Where(y => f.Path.StartsWith(y, any)).MaxBy(y => y.Length) is not { } home || f.Path[home.Length..].Count(c => c == '\\') > 2 && !asked) return false;
        var parts = System.Text.RegularExpressions.Regex.Split(bare.ToLowerInvariant(), @"[^\p{L}\p{N}]+");
        return bare.StartsWith(q, any) || f.Name.StartsWith(q, any) || words.All(w => parts.Contains(w.ToLowerInvariant()));
    }

    /// How likely it is that this is the file someone means, or 0 when it isn't worth showing. Newest: how many newer ones there were. Reach: 1 only close matches, 2 balanced, 3 more.
    public static double Worth(FileEntry f, string q, string[] words, int newest, int reach = 2)
    {
        const StringComparison any = StringComparison.OrdinalIgnoreCase;
        string ext = f.Folder ? "" : Path.GetExtension(f.Name), bare = f.Folder ? f.Name : Path.GetFileNameWithoutExtension(f.Name);
        bool asked = ext.Length > 1 && q.Contains(ext, any); // typed the ending, so it's meant
        if (reach == 3) // whatever has it in its name, with the better ones still first
        {
            double fits = bare.Equals(q, any) || f.Name.Equals(q, any) ? 100 : bare.StartsWith(q, any) ? 60 : 30;
            if (yours.Any(y => f.Path.StartsWith(y, any))) fits += 40;
            if (!asked && (theirs.Contains(ext) || Holds(f.Path))) fits -= 50;
            if (!asked && system.Any(s => f.Path.StartsWith(s, any))) fits -= 30;
            if (f.Folder || papers.Contains(ext) || asked) fits += 15;
            return Math.Max(1, fits + 100 + 20 * Math.Exp(-newest / 20.0));
        }
        if (reach == 1 && !Close(f, q, words, bare, ext, asked)) return 0;
        if (!asked && (theirs.Contains(ext) || Holds(f.Path) || system.Any(s => f.Path.StartsWith(s, any)))) return 0;

        if (q.Length < 8 && Random(bare)) return 0;
        var parts = System.Text.RegularExpressions.Regex.Split(bare.ToLowerInvariant(), @"[^\p{L}\p{N}]+");
        double score = bare.Equals(q, any) || f.Name.Equals(q, any) ? 100 : bare.StartsWith(q, any) ? 60 : words.All(w => parts.Contains(w)) ? 45 : 20;
        if (yours.Where(y => f.Path.StartsWith(y, any)).MaxBy(y => y.Length) is { } home) score += 40 - 5 * Math.Min(5, f.Path[home.Length..].Count(c => c == '\\'));
        else score -= 15;
        score += f.Folder ? 10 : papers.Contains(ext) ? 15 : asked ? 40 : code.Contains(ext) ? -40 : -15;
        if (f.Path.Split('\\')[..^1].Any(workings.Contains)) score -= 60;
        else if (f.Folder && score < 100 && workings.Contains(f.Name) && !f.Name.Equals(q, any)) score -= 60;
        if (score <= 20) return 0;
        // What's inside a coding or game project is found by whoever types most of its name.
        if (!asked && InProject(f.Path)) score -= q.Length < 6 ? 70 : 45;
        return score + 20 * Math.Exp(-newest / 20.0) - 40;
    }
}
