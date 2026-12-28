using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Tap;

sealed class Countdown
{
    public string Name { get; set; } = "";
    public DateTime End { get; set; }
    public string Left()
    {
        var t = End - DateTime.Now;
        if (t < TimeSpan.Zero) t = TimeSpan.Zero;
        t = TimeSpan.FromSeconds(Math.Ceiling(t.TotalSeconds));
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
    }
}

/// Timers survive a restart of the app, because their end times are saved with the settings.
sealed class Timers
{
    readonly Config cfg;
    readonly DispatcherTimer watch = new() { Interval = TimeSpan.FromMilliseconds(400) };
    public event Action? Changed;

    public Timers(Config c)
    {
        cfg = c;
        watch.Tick += (_, _) => Look();
        if (cfg.Timers.Count > 0) watch.Start();
    }

    public void Add(string name, TimeSpan length)
    {
        cfg.Timers.Add(new() { Name = name, End = DateTime.Now + length });
        cfg.Timers.Sort((a, b) => a.End.CompareTo(b.End));
        cfg.Save();
        watch.Start();
        Changed?.Invoke();
    }

    public void Remove(Countdown t) { cfg.Timers.Remove(t); cfg.Save(); Changed?.Invoke(); }

    void Look()
    {
        var done = cfg.Timers.Where(t => t.End <= DateTime.Now).ToList();
        if (cfg.Timers.Count == done.Count) watch.Stop();
        if (done.Count == 0) return;
        foreach (var t in done) { cfg.Timers.Remove(t); Notice.Show(t.Name == "" ? "Time's up" : t.Name, t.Name == "" ? "Your timer finished" : "Time's up"); }
        cfg.Save();
        Changed?.Invoke();
    }

    /// "timer 10m", "timer 1h 30m tea", "20 min timer". Null when it isn't about a timer, zero length when no time was given yet.
    public static (TimeSpan length, string name)? Read(string q)
    {
        q = q.Trim();
        var m = Regex.Match(q, @"^timer\b\s*(?:for\s+)?(.*)$", RegexOptions.IgnoreCase);
        string rest;
        if (m.Success) rest = m.Groups[1].Value;
        else
        {
            m = Regex.Match(q, @"^(\d.*?)\s+timer\b\s*(.*)$", RegexOptions.IgnoreCase);
            if (!m.Success) return null;
            rest = m.Groups[1].Value + " " + m.Groups[2].Value;
        }
        double seconds = 0;
        var clock = Regex.Match(rest, @"^(\d+):(\d\d)(?::(\d\d))?\b");
        if (clock.Success)
        {
            int a = int.Parse(clock.Groups[1].Value), b = int.Parse(clock.Groups[2].Value);
            seconds = clock.Groups[3].Success ? a * 3600 + b * 60 + int.Parse(clock.Groups[3].Value) : a * 60 + b;
            rest = rest[clock.Length..];
        }
        else
            while (Regex.Match(rest, @"^\s*(?:and\s+)?(\d+(?:\.\d+)?)\s*(hours|hour|hrs|hr|h|minutes|minute|mins|min|m|seconds|second|secs|sec|s)?(?![a-z])", RegexOptions.IgnoreCase) is { Success: true } p && p.Length > 0)
            {
                double n = double.Parse(p.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
                seconds += n * (p.Groups[2].Value.ToLowerInvariant() is { Length: > 0 } u ? u[0] == 'h' ? 3600 : u[0] == 's' ? 1 : 60 : 60);
                rest = rest[p.Length..];
                if (p.Groups[2].Value == "") break;
            }
        string name = Regex.Replace(rest.Trim(), @"^(for|to)\s+", "", RegexOptions.IgnoreCase);
        if (seconds > 7 * 86400) seconds = 0;
        return (TimeSpan.FromSeconds(seconds), name.Length > 0 ? char.ToUpper(name[0]) + name[1..] : "");
    }

    public static string Words(TimeSpan t)
    {
        var parts = new List<string>();
        if (t.TotalHours >= 1) parts.Add((int)t.TotalHours == 1 ? "1 hour" : (int)t.TotalHours + " hours");
        if (t.Minutes > 0) parts.Add(t.Minutes == 1 ? "1 minute" : t.Minutes + " minutes");
        if (t.Seconds > 0) parts.Add(t.Seconds == 1 ? "1 second" : t.Seconds + " seconds");
        return string.Join(" ", parts);
    }
}

/// A small card above the taskbar corner, with a sound. It never takes focus, so it can't interrupt typing or a game.
sealed class Notice : Window
{
    static readonly List<Notice> showing = [];

    public static void Show(string title, string text)
    {
        var n = new Notice(title, text);
        showing.Add(n);
        n.Show();
        Arrange();
        try
        {
            string wav = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Media", "Alarm05.wav");
            if (File.Exists(wav)) new System.Media.SoundPlayer(wav).Play(); else System.Media.SystemSounds.Exclamation.Play();
        }
        catch (Exception ex) { Log.Write("timer sound", ex); }
    }

    Notice(string title, string text)
    {
        Title = "Tap Launcher timer";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Width = 320;
        SizeToContent = SizeToContent.Height;
        FontFamily = Look.Font;
        var a = new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        a.SetResourceReference(TextBlock.ForegroundProperty, "Text");
        var b = new TextBlock { Text = text, FontSize = 13, Margin = new Thickness(0, 3, 0, 0) };
        b.SetResourceReference(TextBlock.ForegroundProperty, "Mut");
        var stop = new Button { Content = new TextBlock { Text = "Done", FontSize = 13, FontWeight = FontWeights.Medium }, Style = (System.Windows.Style)Application.Current.FindResource("Flat"), Width = 64, Height = 36 };
        AutomationProperties.SetName(stop, "Dismiss timer");
        stop.SetResourceReference(BackgroundProperty, "Sel");
        stop.Click += (_, _) => Close();
        DockPanel.SetDock(stop, Dock.Right);
        var card = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Padding = new Thickness(16, 13, 13, 13), Child = new DockPanel { Children = { stop, new StackPanel { Children = { a, b }, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center } } } };
        card.SetResourceReference(Border.BackgroundProperty, "Bg");
        card.SetResourceReference(Border.BorderBrushProperty, "Edge");
        Content = card;
        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            Native.SetWindowLongPtr(h, -20, Native.GetWindowLongPtr(h, -20) | 0x08000080);
        };
        Closed += (_, _) => { showing.Remove(this); Arrange(); };
        var gone = new DispatcherTimer { Interval = TimeSpan.FromMinutes(2) };
        gone.Tick += (_, _) => { gone.Stop(); Close(); };
        gone.Start();
    }

    static void Arrange()
    {
        var area = SystemParameters.WorkArea;
        double y = area.Bottom - 16;
        foreach (var n in showing)
        {
            n.UpdateLayout();
            y -= n.ActualHeight;
            n.Left = area.Right - n.Width - 16;
            n.Top = y;
            y -= 10;
        }
    }
}
