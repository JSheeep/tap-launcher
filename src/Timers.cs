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

namespace Winnow;

sealed class Countdown
{
    public string Name { get; set; } = "";
    public DateTime End { get; set; }
    public string Does { get; set; } = "";  // what happens then, instead of only saying that it's time
    public string Every { get; set; } = ""; // and then again, like Sayings writes it
    public bool Steam { get; set; }         // and that's when Steam has nothing left to download
    public string Left()
    {
        if (Steam && End == DateTime.MaxValue) return "when Steam is done";
        var t = End - DateTime.Now;
        if (t < TimeSpan.Zero) t = TimeSpan.Zero;
        t = TimeSpan.FromSeconds(Math.Ceiling(t.TotalSeconds));
        if (t.TotalDays >= 2) return (int)Math.Round(t.TotalDays) + " days";
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
    }
}

/// Timers survive a restart of the app, because their end times are saved with the settings.
sealed class Timers
{
    readonly Config cfg;
    readonly DispatcherTimer watch = new() { Interval = TimeSpan.FromMilliseconds(400) };
    public event Action? Changed;
    public event Action<Countdown>? Due;
    int quiet;       // how often in a row Steam had nothing to do
    long steamAt;
    bool looking;

    public Timers(Config c)
    {
        cfg = c;
        cfg.Timers.RemoveAll(t => t.Steam); // that was about the downloads of back then
        watch.Tick += (_, _) => Look();
        if (cfg.Timers.Count > 0) watch.Start();
    }

    public void Add(string name, TimeSpan length, string every = "")
    {
        cfg.Timers.Add(new() { Name = name, End = DateTime.Now + length, Every = every });
        cfg.Timers.Sort((a, b) => a.End.CompareTo(b.End));
        cfg.Save();
        watch.Start();
        Changed?.Invoke();
    }

    public void Remove(Countdown t) { cfg.Timers.Remove(t); cfg.Save(); Changed?.Invoke(); }

    /// Something to do at that time, or once Steam is done. There's one plan for the PC itself: a new one takes the place of the last.
    public void Plan(string name, string does, DateTime? at, string every = "")
    {
        if (Phrases.Powers.Contains(does)) cfg.Timers.RemoveAll(t => Phrases.Powers.Contains(t.Does));
        cfg.Timers.Add(new() { Name = name, Does = does, End = at ?? DateTime.MaxValue, Steam = at == null, Every = every });
        cfg.Timers.Sort((a, b) => a.End.CompareTo(b.End));
        cfg.Save();
        quiet = 0;
        steamAt = Environment.TickCount64;
        watch.Start();
        Changed?.Invoke();
    }

    static string First(string s) => char.ToUpper(s[0]) + s[1..];

    /// These come with a minute to say no.
    static TimeSpan Early(Countdown t) => t.Does is "Shut down" or "Restart" or "Sleep" or "Sign out" ? TimeSpan.FromMinutes(1) : TimeSpan.Zero;

    void Look()
    {
        var now = DateTime.Now;
        if (cfg.Timers.Any(t => t.Steam && t.End == DateTime.MaxValue)) LookAtSteam();
        var done = cfg.Timers.Where(t => t.End != DateTime.MaxValue && t.End - Early(t) <= now).ToList();
        if (cfg.Timers.Count == done.Count) watch.Stop();
        if (done.Count == 0) return;
        foreach (var t in done)
        {
            cfg.Timers.Remove(t);
            if (t.Every != "") cfg.Timers.Add(new() { Name = t.Name, Does = t.Does, Every = t.Every, End = Sayings.Next(t.Every, t.End, now + Early(t)) });
        }
        cfg.Timers.Sort((a, b) => a.End.CompareTo(b.End));
        if (cfg.Timers.Count > 0) watch.Start();
        cfg.Save(); // before anything else, or it would happen again after a restart
        Changed?.Invoke();
        foreach (var t in done)
            if (t.Does == "") Notice.Show(t.Name == "" ? "Time's up" : t.Name, t.Every != "" ? First(Sayings.Often(t.Every, t.End)) : t.Name == "" ? "Your timer finished" : "Time's up",
                t.Every == "" ? null : () => { cfg.Timers.RemoveAll(o => o.Every == t.Every && o.Name == t.Name && o.Does == ""); cfg.Save(); Changed?.Invoke(); });
            else if (now - t.End < TimeSpan.FromSeconds(90)) Due?.Invoke(t); // not when the PC was off or asleep then, and that's long past
    }

    /// Between two games, or while one is being put in place, Steam can look done for a moment. So it has to be quiet three times in a row.
    void LookAtSteam()
    {
        if (looking || Environment.TickCount64 - steamAt < 15_000) return;
        looking = true;
        steamAt = Environment.TickCount64;
        System.Threading.Tasks.Task.Run(Steam.Downloading).ContinueWith(r => watch.Dispatcher.BeginInvoke(() =>
        {
            looking = false;
            quiet = r.IsCompletedSuccessfully && r.Result is { Count: 0 } ? quiet + 1 : 0;
            if (quiet < 3) return;
            foreach (var t in cfg.Timers.Where(t => t.Steam && t.End == DateTime.MaxValue)) t.End = DateTime.Now + Early(t);
        }));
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
        var clock = Regex.Match(rest, @"^(\d{1,4}):(\d\d)(?::(\d\d))?\b");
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

    /// "10m tea" and "1h 30m", without the word timer. Needs a unit, or every number would be one.
    public static (TimeSpan length, string name)? Short(string q)
    {
        if (!Regex.IsMatch(q, @"^\s*\d+(?:\.\d+)?\s*(hours|hour|hrs|hr|h|minutes|minute|mins|min|m|seconds|second|secs|sec|s)(?![a-z])(?!\s*(in|to|as|per)\b)(?!\s*[-+*/^=:.\\])", RegexOptions.IgnoreCase)) return null;
        return Read("timer " + q) is { } t && t.length > TimeSpan.Zero ? t : null;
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

/// A small card above the taskbar corner. It never takes focus, so it can't interrupt typing or a game.
sealed class Notice : Window
{
    static readonly List<Notice> showing = [];
    readonly DispatcherTimer beat = new() { Interval = TimeSpan.FromMilliseconds(250) };

    /// A finished timer. It stays until it's dismissed, and rings once more after a minute.
    public static void Show(string title, string text, Action? stop = null)
    {
        var n = new Notice(title, text, null, stop == null ? [("Done", null)] : [("Stop these", stop), ("Done", null)]);
        n.Put();
        Ring();
        var again = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        again.Tick += (_, _) => { again.Stop(); if (showing.Contains(n)) Ring(); };
        again.Start();
    }

    /// A question that answers itself: `late` runs unless a button is pressed in time.
    public static Notice Ask(string title, Func<int, string> text, int seconds, Action late, params (string label, Action? run)[] buttons)
    {
        var end = DateTime.Now.AddSeconds(seconds);
        int Left() => Math.Max(0, (int)Math.Ceiling((end - DateTime.Now).TotalSeconds));
        var n = new Notice(title, text(seconds), () => text(Left()), buttons);
        n.beat.Tick += (_, _) => { if (Left() == 0 && showing.Contains(n)) { n.Close(); late(); } };
        n.Put();
        return n;
    }

    static void Ring()
    {
        try
        {
            string wav = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Media", "Alarm05.wav");
            if (File.Exists(wav)) new System.Media.SoundPlayer(wav).Play(); else System.Media.SystemSounds.Exclamation.Play();
        }
        catch (Exception ex) { Log.Write("timer sound", ex); }
    }

    void Put() { showing.Add(this); Show(); Arrange(); }

    Notice(string title, string text, Func<string>? live, (string label, Action? run)[] buttons)
    {
        Title = "Winnow notice";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Width = buttons.Length > 1 ? 400 : 320;
        SizeToContent = SizeToContent.Height;
        FontFamily = Look.Font;
        var a = new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        a.SetResourceReference(TextBlock.ForegroundProperty, "Text");
        var b = new TextBlock { Text = text, FontSize = 13, Margin = new Thickness(0, 3, 0, 0) };
        b.SetResourceReference(TextBlock.ForegroundProperty, "Mut");
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (label, run) in buttons)
        {
            var press = new Button { Content = new TextBlock { Text = label, FontSize = 13, FontWeight = FontWeights.Medium }, Style = (System.Windows.Style)Application.Current.FindResource("Flat"), MinWidth = 64, Height = 36, Width = double.NaN, Margin = new Thickness(actions.Children.Count > 0 ? 8 : 0, 0, 0, 0) };
            ((TextBlock)press.Content).Margin = new Thickness(12, 0, 12, 0);
            AutomationProperties.SetName(press, label + ", " + title);
            press.SetResourceReference(BackgroundProperty, "Sel");
            press.Click += (_, _) => { Close(); run?.Invoke(); };
            actions.Children.Add(press);
        }
        DockPanel.SetDock(actions, Dock.Right);
        var card = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Padding = new Thickness(16, 13, 13, 13), Child = new DockPanel { Children = { actions, new StackPanel { Children = { a, b }, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center } } } };
        card.SetResourceReference(Border.BackgroundProperty, "Bg");
        card.SetResourceReference(Border.BorderBrushProperty, "Edge");
        Content = card;
        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            Native.SetWindowLongPtr(h, -20, Native.GetWindowLongPtr(h, -20) | 0x08000080);
        };
        Closed += (_, _) => { beat.Stop(); showing.Remove(this); Arrange(); };
        if (live != null) { beat.Tick += (_, _) => b.Text = live(); beat.Start(); }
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
