using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Winnow;

/// Something you closed. Open: how to get it back.
record Gone(string Name, string Path, bool Folder, DateTime At);

/// Remembers what was open, to bring back what you closed. Only while Winnow runs, and never written down.
static class Lately
{
    static readonly Dictionary<IntPtr, (OpenWindow window, string folder)> open = [];
    static readonly object gate = new();
    public static readonly List<Gone> All = []; // the last one first

    static bool Files(OpenWindow w) => Path.GetFileName(w.Path).Equals("explorer.exe", StringComparison.OrdinalIgnoreCase);

    /// Which folder each File Explorer window shows.
    public static Dictionary<IntPtr, string> Folders()
    {
        var res = new Dictionary<IntPtr, string>();
        try
        {
            var all = Late.Call(Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!, "Windows")!;
            for (int i = 0, n = Convert.ToInt32(Late.Get(all, "Count")); i < n; i++)
                try { if (Late.Call(all, "Item", i) is { } w && Uri.TryCreate(Late.Get(w, "LocationURL") as string, UriKind.Absolute, out var u) && u.IsFile) res[(IntPtr)Convert.ToInt64(Late.Get(w, "HWND"))] = u.LocalPath; } catch { }
        }
        catch (Exception ex) { Log.Write("folders " + ex.GetType().Name); }
        return res;
    }

    /// Looks at what's open now. Whatever was there last time and isn't anymore has been closed. Can take a moment.
    public static void Look()
    {
        lock (gate)
        {
            var now = OpenWindows.All();
            var gone = open.Values.Where(o => !Native.IsWindow(o.window.Handle) || !now.Any(w => w.Handle == o.window.Handle)).ToList(); // hidden counts too: that's how some apps close
            foreach (var (w, folder) in gone)
            {
                open.Remove(w.Handle);
                if (folder != "") Add(new(Path.GetFileName(folder.TrimEnd('\\')) is { Length: > 0 } n ? n : folder, folder, true, DateTime.Now));
                else if (!Files(w) && w.Path != "" && !now.Any(o => o.Path.Equals(w.Path, StringComparison.OrdinalIgnoreCase)))
                    Add(new(w.App != "" ? w.App : w.Title, w.Path, false, DateTime.Now));
            }
            // It's back by itself.
            lock (All) All.RemoveAll(g => !g.Folder && now.Any(w => w.Path.Equals(g.Path, StringComparison.OrdinalIgnoreCase)));
            var folders = now.Any(Files) ? Folders() : [];
            foreach (var w in now) open[w.Handle] = (w, folders.GetValueOrDefault(w.Handle, ""));
        }
    }

    static void Add(Gone g)
    {
        lock (All)
        {
            All.RemoveAll(o => o.Path.Equals(g.Path, StringComparison.OrdinalIgnoreCase));
            All.Insert(0, g);
            if (All.Count > 12) All.RemoveAt(12);
        }
    }

    public static List<Gone> Latest() { lock (All) return All.Where(g => g.Folder ? Directory.Exists(g.Path) : File.Exists(g.Path)).ToList(); }
    public static void Forget(Gone g) { lock (All) All.Remove(g); }
}
