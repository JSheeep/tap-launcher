using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;

namespace Winnow;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        System.Text.RegularExpressions.Regex.CacheSize = 900; // the sentences alone take a few hundred patterns, and reading those again for every letter is slow
        try { Native.SetProcessDpiAwarenessContext(-4); } catch { } // sharp on every monitor
        if (args.Contains("--quit")) { StopRunning(); return 0; }
        if (args is ["--check", var folder]) return Check.Run(folder);
        if (args is ["--cap", var game, var fps, var who]) return Rtss.Allow(game, fps, who);
        if (args is ["--check-cap", var said]) { System.IO.File.WriteAllText(said, $"allowed {Rtss.Allowed("")} {Rtss.Allowed("game.exe")} {Rtss.Allowed("other.exe")}, all to 72: {Rtss.Set("", 72) ?? "set"}, now {Rtss.Get("")}, game to 59.94: {Rtss.Set("game.exe", 59.94) ?? "set"}, now {Rtss.Get("game.exe")}, other: {Rtss.Set("other.exe", 50) ?? "set"}"); return 0; }
        if (args is ["--check-reads", var reads]) return Check.Reads(reads);
        if (args is ["--check-ai", var ai]) return Check.Ai(ai);
        if (args is ["--check-online", var there]) return Check.Online(there);
        if (args is ["--guard", var pid] && int.TryParse(pid, out int main)) return Keeper.Run(main);
        if (args.Contains("--restore")) { Taskbar.Rescue(true); Popups.Return(Config.Load().HidPopups); return 0; } // before it's uninstalled
        if (args is ["--end", var programs]) { End(programs); return 0; }
        using var one = new Mutex(true, "Winnow.Single", out bool first);
        using var show = new EventWaitHandle(false, EventResetMode.AutoReset, "Winnow.Show");
        if (!first)
        {
            // Already running: just open it. If that one turns out to be closing, take over from it.
            bool instead = args.Contains("--restarted") || args.Contains("--updated");
            if (!instead) show.Set();
            try { if (!one.WaitOne(instead ? 10000 : 3000)) return 0; } catch (AbandonedMutexException) { }
        }
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            Log.Write("crash", e.ExceptionObject as Exception);
            Keeper.Leave(); // this looks after itself
            Taskbar.Return(true);
            // Come back by itself, unless it failed right away (that would loop).
            if ((DateTime.Now - Process.GetCurrentProcess().StartTime).TotalSeconds > 20)
                try { Process.Start(Environment.ProcessPath!, "--quiet --restarted"); } catch { }
        };
        return Run(args.Contains("--quiet"), args.Contains("--updated"), args.Contains("--restored"), show);
    }

    /// Quits a program that runs as administrator. Winnow starts itself for this, after Windows has asked you, and it's over when the program is gone.
    static void End(string programs)
    {
        var ids = programs.Split(',').Select(p => uint.TryParse(p, out uint id) ? id : 0).Where(id => id != 0).ToHashSet();
        if (OpenWindows.Of(ids) is { Count: > 0 } mine) OpenWindows.Quit(mine, OpenWindows.Focus);
    }

    /// Used by the installer: asks a running copy to close and waits for it.
    static void StopRunning()
    {
        if (!EventWaitHandle.TryOpenExisting("Winnow.Quit", out var quit)) return;
        quit.Set();
        for (int i = 0; i < 50 && (Mutex.TryOpenExisting("Winnow.Single", out var m) || Mutex.TryOpenExisting("Winnow.Guard.Single", out m)); i++) { m.Dispose(); Thread.Sleep(100); }
    }

    // Kept apart so nothing from WPF loads before the screen-scaling call above.
    [MethodImpl(MethodImplOptions.NoInlining)]
    static int Run(bool quiet, bool updated, bool restored, EventWaitHandle show)
    {
        var app = new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown };
        app.DispatcherUnhandledException += (_, e) => { Log.Write("ui", e.Exception); e.Handled = true; };
        app.Resources = (System.Windows.ResourceDictionary)System.Windows.Markup.XamlReader.Parse(Look.Xaml);
        var w = new Launcher();
        OpenWindows.Watch();
        var key = new WinKey(() => app.Dispatcher.BeginInvoke(w.Toggle));
        // Windows tends to drop what listens to the keyboard while it's asleep or locked.
        Microsoft.Win32.SystemEvents.PowerModeChanged += (_, e) => { if (e.Mode == Microsoft.Win32.PowerModes.Resume) WinKey.Renew(); };
        Microsoft.Win32.SystemEvents.SessionSwitch += (_, e) => { if (e.Reason is Microsoft.Win32.SessionSwitchReason.SessionUnlock or Microsoft.Win32.SessionSwitchReason.ConsoleConnect) WinKey.Renew(); };
        var start = new StartMenu(w);
        var button = new StartButton(() => app.Dispatcher.BeginInvoke(w.Toggle));
        var icon = new StartIcon(w);
        using var quit = new EventWaitHandle(false, EventResetMode.AutoReset, "Winnow.Quit");
        new Thread(() => { try { if (quit.WaitOne()) app.Dispatcher.BeginInvoke(() => app.Shutdown()); } catch (ObjectDisposedException) { } }) { IsBackground = true }.Start();
        try { Config.RepairStartup(); } catch (Exception ex) { Log.Write("startup entry", ex); }
        new Thread(() => { while (show.WaitOne()) app.Dispatcher.BeginInvoke(() => w.Open(IntPtr.Zero, true)); }) { IsBackground = true }.Start();
        if (!quiet) app.Dispatcher.BeginInvoke(() => { w.Start(updated); if (restored) w.Restored(); }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        app.Exit += (_, _) => { Keeper.Leave(); Clips.Finish(); Brain.LetGo(); Obs.Rest(); w.FinishRecording(); w.LendPopups(); Taskbar.Return(true); Tray.Stop(); };
        int code = app.Run();
        GC.KeepAlive(key);
        GC.KeepAlive(start);
        GC.KeepAlive(button);
        GC.KeepAlive(icon);
        return code;
    }
}
