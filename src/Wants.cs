using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Winnow;

/// Windows that would be flashing on the taskbar: a message came in, or something is done. All on the interface's thread.
static class Wants
{
    [DllImport("user32")] static extern bool RegisterShellHookWindow(IntPtr h);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessageW(string s);
    [DllImport("user32")] static extern bool GetWindowRect(IntPtr h, out Native.Rc r);
    [DllImport("user32")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
    [DllImport("ntdll")] static extern int NtQueryWnfStateData(ref ulong name, IntPtr type, IntPtr scope, out uint stamp, out int data, ref uint size);

    static readonly HashSet<IntPtr> waiting = [];
    static uint message;
    public static event Action? Changed;
    public static event Action<IntPtr>? Called;
    public static event Action? Moved; // a window opened, closed or came forward

    public static bool Any(IEnumerable<OpenWindow> of) => of.Any(w => waiting.Contains(w.Handle));
    public static bool Has(IntPtr h) => waiting.Contains(h);

    public static void Start(IntPtr hwnd)
    {
        message = RegisterWindowMessageW("SHELLHOOK");
        if (!RegisterShellHookWindow(hwnd)) Log.Write("wants: couldn't listen");
        OpenWindows.Fronted += Seen;
    }

    public static void Heard(int msg, IntPtr what, IntPtr h)
    {
        if (msg == 0 || (uint)msg != message) return;
        int code = (int)what;
        if (code is 1 or 2 or 4 or 0x8004 || code == 6 && OpenWindows.IsFolder(h)) Moved?.Invoke();
        if (code == 0x8006) // flashing
        {
            if (h == IntPtr.Zero || h == Native.GetForegroundWindow() || !OpenWindows.Listed(h)) return;
            if (!waiting.Add(h)) return;
            Changed?.Invoke();
            Called?.Invoke(h);
        }
        else if (code == 2) Seen(h); // it's gone
    }

    public static void Seen(IntPtr h) { if (waiting.Remove(h)) Changed?.Invoke(); }

    /// A game or a video that has the whole screen. A maximized window doesn't count, though without a taskbar it's just as large.
    public static bool FullScreen()
    {
        if (WinKey.GameIsFullScreen()) return true;
        var h = Native.GetForegroundWindow();
        var mi = new Native.MonitorInfo { size = Marshal.SizeOf<Native.MonitorInfo>() };
        if (h == IntPtr.Zero || !OpenWindows.Listed(h) || !GetWindowRect(h, out var r) || !Native.GetMonitorInfoW(MonitorFromWindow(h, 2), ref mi)) return false;
        bool covers = r.L <= mi.monitor.L && r.T <= mi.monitor.T && r.R >= mi.monitor.R && r.B >= mi.monitor.B;
        return covers && ((long)Native.GetWindowLongPtr(h, -16) & 0x01000000) == 0;
    }

    /// Do not disturb. Windows has no official way to ask; when this one stops working, it counts as off.
    public static bool Quiet()
    {
        try
        {
            ulong name = 0x0D83063EA3BF1C75;
            uint size = 4;
            return NtQueryWnfStateData(ref name, 0, 0, out _, out int on, ref size) == 0 && size == 4 && on is 1 or 2;
        }
        catch { return false; }
    }
}

/// The little tab at the bottom of the screen with who's asking. Never takes the keyboard.
sealed class WantsTab : Window
{
    static WantsTab? now;
    public const int Lines = 3;
    readonly StackPanel lines = new(), icons = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
    readonly Border box;
    readonly DispatcherTimer end = new();
    sealed record Call(string Name, Func<FrameworkElement?> Icon, Action Open, Func<bool> Over, string? Title, string Text);
    readonly List<Call> who = [];

    /// How many seconds it stays. 0 is until you've dealt with it.
    public static int Stay = 6;

    /// How much of the bottom of the screen it takes.
    public static double Tall => now?.ActualHeight ?? 0;

    /// Another app joins the ones already there. With a title it's a notification, on a line of its own. Otherwise only its icon shows.
    /// Over: whether it has been seen somewhere else since.
    public static void Show(string name, Func<FrameworkElement?> icon, Action open, Func<bool> over, string? title = null, string text = "")
    {
        var all = now?.who.ToList() ?? [];
        if (title == null && all.Any(w => w.Name == name)) return;
        if (title != null) all.RemoveAll(w => w.Name == name && (w.Title == null || w.Title == title)); // the same person again, or the app's own call for attention
        all.Add(new(name, icon, open, over, title, text));
        while (all.Count(w => w.Title != null) > Lines) all.Remove(all.First(w => w.Title != null));
        Build(all);
    }

    /// In a new window that's the right size from the start.
    static void Build(List<Call> all)
    {
        bool first = now == null;
        now?.Close();
        now = new WantsTab();
        foreach (var w in all) now.Add(w);
        if (first) now.Slide(true);
        now.Show();
        now.end.Interval = TimeSpan.FromSeconds(Stay > 0 ? Stay : 2);
        now.end.Start();
    }

    /// Takes out what has been seen by now, and keeps the rest.
    public static void Tidy() => Without(w => w.Over());

    static void Without(Func<Call, bool> gone)
    {
        if (now is not { } tab) return;
        var rest = tab.who.Where(w => !gone(w)).ToList();
        if (rest.Count == tab.who.Count) return;
        if (rest.Count > 0) { Build(rest); return; }
        now = null;
        tab.end.Stop();
        tab.Slide(false);
    }

    /// Winnow is opening, where the same thing shows under the icons. Goes a moment later, once Winnow is there.
    public static void Away()
    {
        if (now is not { } tab) return;
        now = null;
        tab.end.Stop();
        Motion.Soon(tab.Close, 700);
    }

    WantsTab()
    {
        Title = "Winnow calls";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = ShowActivated = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        box = new Border { CornerRadius = new CornerRadius(12, 12, 0, 0), BorderThickness = new Thickness(1, 1, 1, 0), Padding = new Thickness(6, 6, 6, 0), HorizontalAlignment = HorizontalAlignment.Center, Child = new StackPanel { Children = { lines, icons } } };
        box.SetResourceReference(Border.BackgroundProperty, "Bg");
        box.SetResourceReference(Border.BorderBrushProperty, "Edge");
        Content = box;
        SourceInitialized += (_, _) => { var h = new global::System.Windows.Interop.WindowInteropHelper(this).Handle; Native.SetWindowLongPtr(h, -20, Native.GetWindowLongPtr(h, -20) | 0x08000080); }; // no focus, not in Alt+Tab
        SizeChanged += (_, _) => { var a = SystemParameters.WorkArea; Left = a.Left + (a.Width - ActualWidth) / 2; Top = a.Bottom - ActualHeight; Notice.Arrange(); };
        end.Tick += (_, _) =>
        {
            if (IsMouseOver || Stay == 0 && !Wants.FullScreen()) return; // one that stays still makes way for a game or a video
            end.Stop();
            Slide(false);
        };
        MouseRightButtonUp += (_, e) => { end.Stop(); Slide(false); e.Handled = true; };
        Closed += (_, _) => { end.Stop(); if (now == this) now = null; Notice.Arrange(); };
    }

    /// Comes up from the edge of the screen, and goes back down there.
    void Slide(bool up)
    {
        if (!SystemParameters.ClientAreaAnimation) { if (!up) Close(); return; }
        var way = new TranslateTransform(0, up ? 70 : 0);
        box.RenderTransform = way;
        var move = new DoubleAnimation(up ? 0 : 70, TimeSpan.FromMilliseconds(up ? 260 : 200)) { EasingFunction = new CubicEase { EasingMode = up ? EasingMode.EaseOut : EasingMode.EaseIn } };
        if (!up) move.Completed += (_, _) => Close();
        way.BeginAnimation(TranslateTransform.YProperty, move);
    }

    void Add(Call c)
    {
        who.Add(c);
        if (c.Title != null) { AddLine(c, c.Title); return; }
        var line = Launcher.Mark();
        line.Margin = new Thickness(0, 5, 0, 2);
        var face = c.Icon() ?? new TextBlock { Text = c.Name[..1].ToUpperInvariant(), FontFamily = Look.Font, FontSize = 16, Height = 26, HorizontalAlignment = HorizontalAlignment.Center };
        var press = new Button { Style = (Style)Application.Current.Resources["Flat"], Width = 42, Height = 42, Content = new StackPanel { Children = { face, line } } };
        global::System.Windows.Automation.AutomationProperties.SetName(press, c.Name + " wants you");
        press.Click += (_, _) => { Without(w => w == c); c.Open(); };
        icons.Children.Add(press);
    }

    void AddLine(Call c, string title)
    {
        string text = c.Text;
        TextBlock Words(string s, string color, double most) { var t = new TextBlock { Text = s, FontFamily = Look.Font, FontSize = 14, MaxWidth = most, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center }; t.SetResourceReference(TextBlock.ForegroundProperty, color); return t; }
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 10, 0) };
        if (c.Icon() is { } face) { face.VerticalAlignment = VerticalAlignment.Center; row.Children.Add(face); }
        var from = Words(title, "Text", text == "" ? 460 : 180);
        from.FontWeight = FontWeights.SemiBold;
        from.Margin = new Thickness(11, 0, 0, 0);
        row.Children.Add(from);
        if (text != "") { var says = Words(text, "Mut", 340); says.Margin = new Thickness(8, 0, 0, 0); row.Children.Add(says); }
        var press = new Button { Style = (Style)Application.Current.Resources["Row"], Height = 38, HorizontalContentAlignment = HorizontalAlignment.Left, HorizontalAlignment = HorizontalAlignment.Stretch, Content = row };
        global::System.Windows.Automation.AutomationProperties.SetName(press, $"{c.Name}: {title}, {text}");
        press.Click += (_, _) => { Without(w => w == c); c.Open(); };
        lines.Children.Add(press);
    }
}
