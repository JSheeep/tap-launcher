using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Winnow;

/// What there is to show at one moment. Anything that isn't known is left out.
sealed record Reading(int? Fps, int Lows, List<double> Times, Stat? Pc, long VideoAll, double? Cap, TimeSpan? Recording, string Wrong, string Note);

/// The frame rate over a game: a slim bar, or everything in a card. Clicks go through it, and it never takes the keyboard.
sealed class Overlay : Window
{
    /// What the slim bar can show, in this order. The frame rate is always there.
    public static readonly (string id, string name, string about)[] Parts =
    [
        ("lows", "Slowest frames", "The slowest one in a hundred frames"), ("graph", "Frame times", "A small graph, where spikes are stutter"), ("gpu", "Graphics temperature", ""), ("gpuuse", "Graphics use", ""),
        ("cpu", "Processor temperature", ""), ("cpuuse", "Processor use", ""), ("video", "Video memory", ""), ("ram", "Memory", ""), ("fan", "Graphics fan", "")
    ];

    static Brush B(byte a, byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromArgb(a, r, g, b)); x.Freeze(); return x; }
    // Always dark, whatever the theme: a game behind it can be any color.
    static readonly Brush back = B(0xF2, 0x20, 0x20, 0x22), edge = B(0x1C, 255, 255, 255), text = B(255, 0xF0, 0xF0, 0xF1), quiet = B(255, 0xA3, 0xA3, 0xA8), track = B(0x26, 255, 255, 255), red = B(255, 0xEF, 0x4B, 0x46);
    readonly Border box;
    int corner;
    Native.Rc screen;

    public Overlay()
    {
        Title = "Winnow overlay";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = ShowActivated = Focusable = false;
        IsHitTestVisible = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        FontFamily = Look.Font;
        FontSize = 14;
        Foreground = text;
        Left = Top = -4000;
        AutomationProperties.SetName(this, "Game overlay");
        Content = box = new Border { Background = back, BorderBrush = edge, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(9) };
        SourceInitialized += (_, _) => { var h = Handle; Native.SetWindowLongPtr(h, -20, Native.GetWindowLongPtr(h, -20) | 0x080800A0); }; // no focus, not in Alt+Tab, and clicks go to the game
        SizeChanged += (_, _) => Put();
    }

    public IntPtr Handle => new WindowInteropHelper(this).Handle;

    /// Corner: 0 top left, 1 top right, 2 bottom left, 3 bottom right.
    public void At(Native.Rc on, int where) { if (on.L == screen.L && on.T == screen.T && on.R == screen.R && on.B == screen.B && where == corner) return; (screen, corner) = (on, where); Put(); }

    /// Games can put themselves above everything again.
    public void Raise() => Native.SetWindowPos(Handle, -1, 0, 0, 0, 0, 0x13);

    void Put()
    {
        if (Handle == 0 || screen.R <= screen.L) return;
        double s = VisualTreeHelper.GetDpi(this).DpiScaleX;
        int gap = (int)(20 * s), w = (int)Math.Ceiling(ActualWidth * s), h = (int)Math.Ceiling(ActualHeight * s);
        Native.SetWindowPos(Handle, -1, corner is 0 or 2 ? screen.L + gap : screen.R - gap - w, corner < 2 ? screen.T + gap : screen.B - gap - h, 0, 0, 0x11);
    }

    static TextBlock T(string s, bool dim = false, bool bold = false, double size = 14, double left = 0) => new() { Text = s, FontSize = size, Foreground = dim ? quiet : text, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, Margin = new Thickness(left, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };

    /// The latest frames as a line, where up is slower.
    static Polyline Graph(List<double> times, double w, double h, int points)
    {
        var some = times.Skip(Math.Max(0, times.Count - points * 4)).Chunk(4).Select(c => c.Max()).ToList(); // the worst of every four, or a spike would fall between two points
        double mid = some.Count > 0 ? some.Order().ElementAt(some.Count / 2) : 1, most = Math.Max(mid * 3, 1);
        var line = new Polyline { Width = w, Height = h, Stroke = text, StrokeThickness = 1.5, StrokeLineJoin = PenLineJoin.Round, SnapsToDevicePixels = false };
        for (int i = 0; i < some.Count; i++) line.Points.Add(new(w - (some.Count - 1 - i) * w / Math.Max(1, points - 1), h - 1 - Math.Min(1, some[i] / most) * (h - 2)));
        return line;
    }

    static string Gb(long b) => (b / (double)(1L << 30)).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " GB";

    public void Show(Reading r, List<string> shows, bool big)
    {
        box.CornerRadius = new CornerRadius(big ? 12 : 9);
        box.Child = big ? Card(r) : Slim(r, shows);
        if (!IsVisible) { Show(); Put(); }
    }

    static StackPanel Slim(Reading r, List<string> shows)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(11, 7, 11, 7), Height = 18 };
        Ellipse Dot(Brush c) => new() { Width = 7, Height = 7, Fill = c, Margin = new Thickness(0, 0, 9, 0), VerticalAlignment = VerticalAlignment.Center };
        if (r.Wrong != "") row.Children.Add(Dot(Launcher.Orange));
        if (r.Recording != null) row.Children.Add(Dot(red));
        string says = r.Note != "" ? r.Note : r.Wrong.TrimStart('.');
        if (r.Fps == null && !shows.Any(s => s is not ("lows" or "graph" or "cpu"))) shows = ["gpu", "gpuuse"]; // without a frame rate there'd be nothing on it
        if (r.Fps is { } n) row.Children.Add(T(n.ToString(), bold: true));
        bool more = r.Fps != null && (says != "" || shows.Count > 0);
        if (more) row.Children.Add(T("fps", true, left: 6));
        if (r.Recording is { } on) row.Children.Add(T(on.ToString(on.TotalHours >= 1 ? @"h\:mm\:ss" : @"m\:ss"), true, left: 8));
        void Add(string name, string value) { if (value == "") return; row.Children.Add(T(name, true, left: row.Children.Count == 0 || row.Children[^1] is Ellipse ? 0 : 14)); row.Children.Add(T(value, left: 5)); }
        static string Deg(int? v) => v is { } d ? d + "°" : "";
        static string Per(int? v) => v is { } d ? d + "%" : "";
        if (shows.Contains("lows")) Add("Lows", r.Lows > 0 ? r.Lows.ToString() : "");
        if (shows.Contains("graph") && r.Times.Count > 20) { var g = Graph(r.Times, 64, 18, 48); g.Margin = new Thickness(14, 0, 0, 0); row.Children.Add(g); }
        string Two(string a, string b) => string.Join(" ", new[] { a, b }.Where(x => x != ""));
        Add("GPU", Two(shows.Contains("gpu") ? Deg(r.Pc?.GpuHeat) : "", shows.Contains("gpuuse") ? Per(r.Pc?.Gpu) : ""));
        Add("CPU", Two(shows.Contains("cpu") ? Deg(r.Pc?.CpuHeat) : "", shows.Contains("cpuuse") ? Per(r.Pc?.Cpu) : ""));
        if (shows.Contains("video") && r.Pc?.VideoUsed is { } v) Add("VRAM", Gb(v));
        if (shows.Contains("ram") && r.Pc is { } pc) Add("RAM", Gb(pc.RamUsed));
        if (shows.Contains("fan") && r.Pc?.Fans.Count > 0) Add("Fan", r.Pc.Fans[0].rpm.ToString("N0"));
        if (says != "") row.Children.Add(T(says, left: 14));
        return row;
    }

    static StackPanel Card(Reading r)
    {
        var all = new StackPanel { Width = 214, Margin = new Thickness(15, 12, 15, 11) };
        static DockPanel Line(FrameworkElement left, FrameworkElement? right, double top = 0)
        {
            var d = new DockPanel { Margin = new Thickness(0, top, 0, 0), LastChildFill = false };
            if (right != null) { DockPanel.SetDock(right, Dock.Right); d.Children.Add(right); }
            d.Children.Add(left);
            return d;
        }
        static StackPanel Pair(params TextBlock[] of) { var p = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom }; foreach (var t in of) p.Children.Add(t); return p; }
        if (r.Fps is { } n)
        {
        var fps = T("fps", true, left: 7);
        fps.VerticalAlignment = VerticalAlignment.Bottom;
        fps.Margin = new Thickness(7, 0, 0, 4);
        all.Children.Add(Line(Pair(T(n.ToString(), bold: true, size: 26), fps), r.Cap > 0 ? Pair(T("Cap", true), T(Rtss.Say(r.Cap.Value), left: 5)) : null));
        if (r.Times.Count > 20) { var g = Graph(r.Times, 214, 34, 107); g.Margin = new Thickness(0, 6, 0, 0); all.Children.Add(g); }
        double ms = r.Times.Count > 0 ? r.Times.TakeLast(60).Average() : 0;
        all.Children.Add(Line(Pair(T("Frame time", true, size: 13), T(ms.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " ms", size: 13, left: 6)), r.Lows > 0 ? Pair(T("Lows", true, size: 13), T(r.Lows.ToString(), size: 13, left: 6)) : null, 7));
        }
        if (r.Fps != null) all.Children.Add(new Border { Height = 1, Background = edge, Margin = new Thickness(0, 11, 0, 5) });
        void Row(string name, string value, double? full = null)
        {
            if (value == "") return;
            var right = new StackPanel { Orientation = Orientation.Horizontal };
            if (full is { } f) right.Children.Add(new Border { Width = 46, Height = 4, CornerRadius = new CornerRadius(2), Background = track, Child = new Border { Width = 46 * Math.Clamp(f, 0.04, 1), CornerRadius = new CornerRadius(2), Background = text, HorizontalAlignment = HorizontalAlignment.Left } });
            var v = T(value);
            (v.MinWidth, v.TextAlignment) = (66, TextAlignment.Right);
            right.Children.Add(v);
            all.Children.Add(Line(T(name, true), right, 5));
        }
        if (r.Pc is { } p)
        {
            string Heat(int? heat, int? use) => heat is { } h ? h + "°" : use is { } u ? u + "%" : "";
            Row("Graphics", Heat(p.GpuHeat, p.Gpu), p.Gpu / 100.0);
            Row("Processor", Heat(p.CpuHeat, p.Cpu), p.Cpu / 100.0);
            if (p.VideoUsed is { } u) Row("Video memory", Gb(u), r.VideoAll > 0 ? u / (double)r.VideoAll : null);
            Row("Memory", Gb(p.RamUsed), p.RamUsed / (double)Math.Max(1, p.RamAll));
            if (p.Fans.Count > 0) Row("Fan", p.Fans[0].rpm.ToString("N0") + " rpm");
            if (p.Power is { } w) Row("Power", w + " W");
        }
        if (r.Recording is { } on) Row("Recording", on.ToString(on.TotalHours >= 1 ? @"h\:mm\:ss" : @"m\:ss"));
        string says = r.Note != "" ? r.Note : r.Wrong.TrimStart('.');
        if (says != "") { var t = T(says, size: 13); (t.TextWrapping, t.Margin) = (TextWrapping.Wrap, new Thickness(0, 9, 0, 1)); if (r.Wrong != "" && r.Note == "") t.Foreground = Launcher.Orange; all.Children.Add(t); }
        return all;
    }
}
