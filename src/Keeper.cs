using System;
using System.Diagnostics;
using System.Threading;

namespace Winnow;

/// A second, tiny Winnow that only waits. While Winnow stands in for the taskbar, being ended from Task Manager or by a crash would leave
/// the PC without one. This notices, and brings both back. It's only there while the taskbar is replaced, and it's gone when Winnow is.
static class Keeper
{
    static Process? mine;
    static EventWaitHandle? leaving; // set when Winnow closes on purpose, and then there's nothing to rescue
    static string Name(int pid) => "Winnow.Leaving." + pid;

    public static void Start()
    {
        try
        {
            if (mine is { HasExited: false }) return;
            mine?.Dispose();
            leaving ??= new(false, EventResetMode.ManualReset, Name(Environment.ProcessId));
            var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
            start.ArgumentList.Add("--guard");
            start.ArgumentList.Add(Environment.ProcessId.ToString());
            // It has next to nothing to do, so it may take its time and keep to very little.
            start.Environment["DOTNET_GCHeapHardLimit"] = "0x2000000";
            mine = Process.Start(start);
        }
        catch (Exception ex) { Log.Write("guard", ex); }
    }

    /// The taskbar is back, or Winnow is closing.
    public static void Leave() => leaving?.Set();

    /// Windows' taskbar is back while Winnow goes on.
    public static void Stop()
    {
        try { if (mine is { HasExited: false }) mine.Kill(); } catch { }
        mine?.Dispose();
        mine = null;
    }

    /// This is all the second one does.
    public static int Run(int pid)
    {
        using var here = new Mutex(false, "Winnow.Guard.Single"); // the installer waits for this too
        TimeSpan lived;
        try
        {
            using var on = new EventWaitHandle(false, EventResetMode.ManualReset, Name(pid));
            using var p = Process.GetProcessById(pid);
            var since = p.StartTime;
            Native.Trim();
            p.WaitForExit();
            if (on.WaitOne(0) || Native.GetSystemMetrics(0x2000) != 0) return 0; // on purpose, or Windows is closing
            lived = DateTime.Now - since;
        }
        catch (ArgumentException) { lived = TimeSpan.Zero; } // gone before this could even look
        Log.Write("Winnow was ended, bringing the taskbar back");
        // Ended twice within a minute is either meant, or it can't stay up. Then the taskbar has to do, the way it was before Winnow.
        bool again = lived > TimeSpan.FromMinutes(1);
        Taskbar.Rescue(!again);
        if (again) Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, ArgumentList = { "--quiet", "--restarted" } })?.Dispose();
        return 0;
    }
}
