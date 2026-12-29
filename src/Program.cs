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
        try { Native.SetProcessDpiAwarenessContext(-4); } catch { } // sharp on every monitor
        if (args.Contains("--quit")) { StopRunning(); return 0; }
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
            // Come back by itself, unless it failed right away (that would loop).
            if ((DateTime.Now - Process.GetCurrentProcess().StartTime).TotalSeconds > 20)
                try { Process.Start(Environment.ProcessPath!, "--quiet --restarted"); } catch { }
        };
        return Run(args.Contains("--quiet"), args.Contains("--updated"), show);
    }

    /// Used by the installer: asks a running copy to close and waits for it.
    static void StopRunning()
    {
        if (!EventWaitHandle.TryOpenExisting("Winnow.Quit", out var quit)) return;
        quit.Set();
        for (int i = 0; i < 50 && Mutex.TryOpenExisting("Winnow.Single", out var m); i++) { m.Dispose(); Thread.Sleep(100); }
    }

    // Kept apart so nothing from WPF loads before the screen-scaling call above.
    [MethodImpl(MethodImplOptions.NoInlining)]
    static int Run(bool quiet, bool updated, EventWaitHandle show)
    {
        var app = new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown };
        app.DispatcherUnhandledException += (_, e) => { Log.Write("ui", e.Exception); e.Handled = true; };
        app.Resources = (System.Windows.ResourceDictionary)System.Windows.Markup.XamlReader.Parse(Look.Xaml);
        var w = new Launcher();
        var key = new WinKey(() => app.Dispatcher.BeginInvoke(w.Toggle));
        var start = new StartMenu(w);
        var button = new StartButton(() => app.Dispatcher.BeginInvoke(w.Toggle));
        var icon = new StartIcon(w);
        using var quit = new EventWaitHandle(false, EventResetMode.AutoReset, "Winnow.Quit");
        new Thread(() => { try { if (quit.WaitOne()) app.Dispatcher.BeginInvoke(() => app.Shutdown()); } catch (ObjectDisposedException) { } }) { IsBackground = true }.Start();
        try { Config.RepairStartup(); } catch (Exception ex) { Log.Write("startup entry", ex); }
        new Thread(() => { while (show.WaitOne()) app.Dispatcher.BeginInvoke(() => w.Open()); }) { IsBackground = true }.Start();
        if (!quiet) app.Dispatcher.BeginInvoke(() => w.Start(updated), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        int code = app.Run();
        GC.KeepAlive(key);
        GC.KeepAlive(start);
        GC.KeepAlive(button);
        GC.KeepAlive(icon);
        return code;
    }
}
