using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.Windows.Shapes.Path;

namespace Tap;

/// One search box, one list. Music, settings and results are all rows in it.
sealed class Launcher : Window
{
    const double W = 680;
    const double SlimStage = 620;
    int MaxRows => cfg.Slim ? 8 : 10;
    const string Home = "", Sound = "Sound", Screen = "Display", Rates = "Refresh rate", Devices = "Devices", Options = "Settings",
        Switcher = "Open windows", Clipboards = "Clipboard history", Rename = "Rename", PickIcon = "Choose an icon", Hidden = "Hidden apps", Appearance = "Appearance", HomeList = "Home list", Finding = "Search and results", Behavior = "Behavior";

    sealed class Row
    {
        public required Item Item;
        public required Border Box;
        public required TextBlock Title, By, Right;
        public Ticker? Song;
        public Slider? Slider;
        public TextBlock? Number;
    }

    readonly Config cfg = Config.Load();
    readonly Icons icons = new();
    readonly SystemLink link = new();
    readonly Backdrop backdrop = new();
    readonly DispatcherTimer tick = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly DispatcherTimer typing = new() { Interval = TimeSpan.FromMilliseconds(120) };
    readonly DispatcherTimer dim = new() { Interval = TimeSpan.FromMilliseconds(150) };

    readonly TextBox box = new();
    readonly TextBlock hint, status, keyHints;
    readonly Button back, gear;
    readonly StackPanel list = new() { Margin = new Thickness(8) };
    readonly Border art;
    readonly Path artNote, playIcon;
    readonly StackPanel transport, mini, pinIcons = new() { Orientation = Orientation.Horizontal };
    readonly StackPanel inner;
    readonly Grid stage = new();
    readonly Border dock, wash = new() { Opacity = 0 }, progress = new() { Height = 2, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom };
    CoverWash? cover;
    (byte[]? art, int look, bool dark) painted; // what the wash shows now
    double fit; // how tall the launcher is, or is on its way to being
    readonly Ticker miniTitle;
    readonly Border listArea, footArea;
    readonly List<Row> rows = [];

    List<AppEntry> apps = [];
    List<FileEntry> files = [], recent = [];
    List<OpenWindow> windows = [];
    readonly Timers timers;
    readonly Border shell;
    readonly ScaleTransform grow = new(1, 1);
    AudioDevice? editing;
    readonly ScaleTransform zoom = new();
    List<AudioDevice> outputs = [];
    List<AppVolume> volumes = [];
    List<BtDevice>? devices;
    List<int> rates = [];
    int rate;
    bool? hdr;
    int? brightness, wantedBrightness;
    string view = Home, filesFor = "", notice = "";
    int selected, searchId;
    Item? awaitingConfirm;
    IntPtr hwnd, before, monitor;
    MediaState? media;
    byte[]? shownArt;
    bool open, setting, menuOpen, expanded, moved; // moved: the person has picked a row themselves
    DateTime appsAt;
    Native.Rc screen;
    Release? update;
    string updateState = "";
    bool updating;

    public Launcher()
    {
        Title = "Tap Launcher";
        Width = W;
        SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true; // needed for the opening fade; the rounded corners are drawn here too
        Ticker.Scrolls = cfg.ScrollTitles;
        timers = new Timers(cfg);
        timers.Changed += () => Refresh(view == Home && Query == "");
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        FontSize = 14;
        UseLayoutRounding = true;
        ApplyTheme();
        Background = Brushes.Transparent;
        SetResourceReference(ForegroundProperty, "Text");

        // search
        back = Flat(Draw(Glyphs.Back, 16, "Text", 2.2), "Back", GoBack, 30, 30);
        back.SetResourceReference(BackgroundProperty, "Sel");
        back.Margin = new Thickness(0, 0, 10, 0);
        DockPanel.SetDock(back, Dock.Left);
        hint = Text("", 18, "Mut");
        hint.IsHitTestVisible = false;
        hint.Margin = new Thickness(2, 0, 0, 0);
        box.FontSize = 18;
        box.BorderThickness = new Thickness(0);
        box.Padding = new Thickness(0);
        box.Background = Brushes.Transparent;
        box.VerticalContentAlignment = VerticalAlignment.Center;
        AutomationProperties.SetName(box, "Search");
        box.SetResourceReference(ForegroundProperty, "Text");
        box.SetResourceReference(TextBoxBase.CaretBrushProperty, "Text");
        box.TextChanged += (_, _) =>
        {
            if (box.Text != "" && view is not (Rename or Switcher or Clipboards)) view = Home; // elsewhere, typing searches everything
            notice = "";
            Render(true);
            typing.Stop();
            if (Query != "") typing.Start();
        };
        // slim mode: a row under the search bar, with pinned apps on the left and what's playing on the right
        miniTitle = new Ticker(() => Text("", 13, "Mut"));
        miniTitle.MaxWidth = 150;
        miniTitle.Margin = new Thickness(10, 0, 6, 0);
        miniTitle.Cursor = Cursors.Hand;
        miniTitle.Background = Brushes.Transparent;
        miniTitle.MouseLeftButtonUp += (_, _) => OpenPlaying();
        mini = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 0, 0, 0) };
        DockPanel.SetDock(mini, Dock.Right);
        dock = Lined(new DockPanel { Height = 56, Margin = new Thickness(12, 0, 9, 0), LastChildFill = false, Children = { mini, pinIcons } });
        var top = new DockPanel { Height = 54, Margin = new Thickness(18, 0, 18, 0), Children = { back, new Grid { Children = { hint, box } } } };

        // music row parts, kept alive so they update in place
        artNote = Draw(Glyphs.Note, 16, "Mut");
        artNote.HorizontalAlignment = HorizontalAlignment.Center;
        art = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(6), Child = artNote };
        playIcon = Draw(Glyphs.Play, 16, "Text", 3, true);
        transport = new StackPanel
        {
            Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 4, 0),
            Children =
            {
                Flat(Draw(Glyphs.Prev, 15, "Text", 2, true), "Previous track", link.Previous),
                Flat(playIcon, "Play or pause", link.PlayPause),
                Flat(Draw(Glyphs.Next, 15, "Text", 2, true), "Next track", link.Next)
            }
        };

        // footer
        gear = Flat(Draw(Glyphs.Gear, 15, "Mut"), "Settings", () => Go(Options), 30, 28);
        gear.Margin = new Thickness(-7, 0, 6, 0);
        DockPanel.SetDock(gear, Dock.Left);
        keyHints = Text("", 12, "Mut");
        DockPanel.SetDock(keyHints, Dock.Right);
        status = Text("", 12, "Text");
        status.TextTrimming = TextTrimming.CharacterEllipsis;
        var foot = new DockPanel { Height = 36, Margin = new Thickness(18, 0, 18, 0), Children = { gear, keyHints, status } };

        listArea = Lined(list);
        footArea = Lined(foot);
        shell = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Opacity = 0, RenderTransform = grow, RenderTransformOrigin = new Point(0.5, 0.5) };
        inner = new StackPanel { Children = { top, dock, listArea, footArea }, LayoutTransform = zoom, VerticalAlignment = VerticalAlignment.Top };
        var glow = new Grid { Children = { wash, progress }, IsHitTestVisible = false };
        glow.SizeChanged += (_, e) => glow.Clip = new RectangleGeometry(new Rect(e.NewSize), 9, 9);
        shell.Child = new Grid { Children = { glow, inner } };
        shell.SetResourceReference(Border.BackgroundProperty, "Bg");
        shell.SetResourceReference(Border.BorderBrushProperty, "Edge");
        stage.Children.Add(shell);
        Content = stage;
        ApplyLayout();

        PreviewKeyDown += OnKey;
        Deactivated += (_, _) => { if (!menuOpen) Dismiss(false); };
        Closing += (_, e) => { e.Cancel = true; Dismiss(false); }; // Alt+F4 only hides it
        tick.Tick += (_, _) => { link.RefreshMedia(); ReadLevels(); ShowProgress(); };
        typing.Tick += (_, _) => { typing.Stop(); FindFiles(); };
        dim.Tick += (_, _) =>
        {
            dim.Stop();
            if (wantedBrightness is { } v) { var m = monitor; InBackground(() => Display.Brightness(m, v), _ => { }); }
        };
        link.Media += m => Dispatcher.BeginInvoke(() => ShowMedia(m));

        hwnd = new WindowInteropHelper(this) { Owner = backdrop.Owner }.EnsureHandle();
        HwndSource.FromHwnd(hwnd)!.AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool done) =>
        {
            if (msg == 0x47) FloatAbove(); // moved or resized
            if (msg == 0x31D && cfg.KeepClips) TakeClip(4); // something was copied
            return IntPtr.Zero;
        });
        if (cfg.KeepClips) Clips.AddClipboardFormatListener(hwnd);
        Native.SetWindowLongPtr(hwnd, -20, Native.GetWindowLongPtr(hwnd, -20) | 0x80); // keep it out of Alt+Tab
        ApplyTheme();
        Render(true);
        LoadApps();
        link.RefreshMedia();
    }

    string Query => view is Rename or Switcher or Clipboards ? "" : box.Text.Trim();
    string Filter => box.Text.Trim().ToLowerInvariant();

    /// Size, font and behavior that can change while it's running.
    void ApplyLayout()
    {
        zoom.ScaleX = zoom.ScaleY = cfg.Zoom();
        Width = W * cfg.Zoom();
        FontFamily = cfg.WindowsFont ? Look.System : Look.Font;
        WinKey.InGames = cfg.InGames;
        if (open) { Place(); FloatAbove(); }
    }

    string NameOf(AudioDevice o) => cfg.OutputNames.GetValueOrDefault(o.Id) is { Length: > 0 } n ? n : o.Name;
    string IconOf(AudioDevice o) => cfg.OutputIcons.GetValueOrDefault(o.Id) ?? o.Icon;

    /// Sizes the launcher to what it's showing. In slim mode it stays in the middle of the screen and grows both ways,
    /// inside a window that's already big enough, because resizing the window itself would stutter.
    void Fit()
    {
        double was = fit;
        if (!cfg.Slim)
        {
            shell.BeginAnimation(HeightProperty, null);
            shell.Height = double.NaN;
            shell.VerticalAlignment = VerticalAlignment.Stretch;
            listArea.MinHeight = 0;
            if (double.IsNaN(stage.Height)) return;
            stage.Height = double.NaN;
            if (open) { UpdateLayout(); Place(); FloatAbove(); }
            return;
        }
        // One size for any number of results, so it moves once when you start typing and then holds still.
        listArea.MinHeight = MaxRows * cfg.RowHeight() + 17;
        shell.VerticalAlignment = VerticalAlignment.Center;
        // A change inside only reaches the elements around it at the next layout, which is too late here.
        foreach (var e in new UIElement[] { list, listArea, pinIcons, mini, dock.Child, dock, inner }) e.InvalidateMeasure();
        inner.Measure(new Size(Width - 2, double.PositiveInfinity));
        fit = 2 * Math.Ceiling((inner.DesiredSize.Height + 2) / 2);
        double room = Math.Max(SlimStage * cfg.Zoom(), fit);
        bool moved = stage.Height != room;
        stage.Height = room;
        if (!open || !IsVisible || !cfg.Animate || was == 0 || moved)
        {
            shell.BeginAnimation(HeightProperty, null);
            shell.Height = fit;
        }
        else if (fit != was)
            shell.BeginAnimation(HeightProperty, new System.Windows.Media.Animation.DoubleAnimation(shell.ActualHeight, fit, TimeSpan.FromMilliseconds(170)) { EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut } });
        if (!open || !IsVisible) return;
        if (moved) { UpdateLayout(); Place(); }
        if (fit == was && !moved) return;
        backdrop.Resettle(FloatAbove, cfg.Animate);
    }

    /// Slim mode at rest: the search bar and the row under it, until you type or press Down.
    bool BarOnly => cfg.Slim && !expanded && view == Home && box.Text == "";

    // ---------- opening and closing ----------
    public void Toggle() { if (open) Dismiss(true); else Open(); }

    public void Open()
    {
        if (!open)
        {
            before = Native.GetForegroundWindow();
            open = true;
            ApplyTheme();
            Place();
            monitor = Display.Monitor(hwnd);
            Ticker.Hz = Display.Rate(monitor);
            backdrop.Animate = cfg.Animate;
            link.Watch();
            LoadState();
            if (apps.Count == 0 || DateTime.Now - appsAt > TimeSpan.FromMinutes(2)) LoadApps();
            Show();
            tick.Start();
            FloatAbove();
            bool animate = cfg.Animate;
            backdrop.Appear(animate);
            if (animate) Motion.Play(shell, grow); else Motion.Set(shell, grow, 1);
            CheckForUpdate(false);
        }
        Activate();
        Native.Focus(hwnd);
        box.Focus();
        Keyboard.Focus(box);
    }

    /// First open after starting; says so when an update has just been installed.
    public void Start(bool updated)
    {
        Open();
        if (!updated) return;
        Say("Updated to " + Updates.Current);
        Task.Delay(15000).ContinueWith(_ => Updates.CleanUp());
    }

    void FloatAbove() { if (open && IsVisible) backdrop.Follow(hwnd, screen, cfg.DimAmount(), cfg.Slim ? fit : null); }

    void Place()
    {
        Native.GetCursorPos(out var p);
        var mon = cfg.MainMonitor ? Native.MonitorFromPoint(default, 1) : Native.MonitorFromPoint(p, 2);
        var mi = new Native.MonitorInfo { size = Marshal.SizeOf<Native.MonitorInfo>() };
        Native.GetMonitorInfoW(mon, ref mi);
        screen = mi.monitor;
        double scale = 1;
        try { if (Native.GetDpiForMonitor(mon, 0, out uint d, out _) == 0) scale = d / 96.0; } catch { }
        int areaW = mi.work.R - mi.work.L, areaH = mi.work.B - mi.work.T;
        int x = mi.work.L + (areaW - (int)(W * cfg.Zoom() * scale)) / 2;
        // The top edge stays put while the list grows and shrinks, so leave room for the tallest list.
        int y = mi.work.T + Math.Max(8, Math.Min(cfg.Centered ? (int)(areaH - 480 * cfg.Zoom() * scale) / 2 : (int)(areaH * 0.17), areaH - (int)(620 * cfg.Zoom() * scale)));
        if (cfg.Slim) y = mi.work.T + (areaH - (int)(stage.Height * scale)) / 2;
        Native.SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0, 0x15);
        Native.SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0, 0x15); // again, once that monitor's scaling applies
    }

    void Dismiss(bool giveFocusBack)
    {
        if (!open) return;
        Reorder.Cancel();
        open = false;
        link.Watched = false;
        Motion.Set(shell, grow, 0);
        backdrop.Clear();
        tick.Stop();
        typing.Stop();
        view = Home;
        expanded = false;
        notice = "";
        box.Text = "";
        Render(true);
        UpdateLayout();
        if (giveFocusBack && Native.IsWindow(before)) Native.SetForegroundWindow(before);
        Motion.Soon(() => { if (!open) Hide(); }); // once the clear frame is on screen
    }

    void TakeClip(int tries)
    {
        if (Clips.Take()) Refresh(view == Clipboards);
        else if (tries > 0) Motion.Soon(() => TakeClip(tries - 1), 80);
    }

    /// Puts it back on the clipboard and pastes it where you were.
    void Paste(string text)
    {
        if (!Copy(text)) return;
        var to = before;
        Dismiss(true);
        Motion.Soon(() =>
        {
            if (Native.GetForegroundWindow() != to) return; // it stays on the clipboard, ready to paste by hand
            Native.Send(Native.Key(0x11, false), Native.Key(0x56, false), Native.Key(0x56, true), Native.Key(0x11, true));
        }, 140);
    }

    bool Copy(string text)
    {
        for (int i = 0; ; i++)
            try { Clipboard.SetDataObject(text, true); return true; }
            catch (COMException) when (i < 5) { Thread.Sleep(30); }
            catch (Exception ex) { Log.Write("copy", ex); Say("The clipboard is busy. Try again"); return false; }
    }

    /// Brings up the app the music is coming from.
    void OpenPlaying()
    {
        if (media is not { } m) return;
        var known = apps;
        InBackground(() => OpenWindows.Playing(m.Source, m.Title, known), h =>
        {
            if (!open) return;
            if (h != IntPtr.Zero) { OpenWindows.Focus(h); Dismiss(false); return; }
            // No window, like Spotify closed to the tray: open the app itself.
            string exe = System.IO.Path.GetFileNameWithoutExtension(m.Source);
            var app = known.FirstOrDefault(a => a.Id.Equals(m.Source, StringComparison.OrdinalIgnoreCase)) ?? known.FirstOrDefault(a => a.Name.Equals(exe, StringComparison.OrdinalIgnoreCase));
            if (app != null && Shell.Open(app.Path)) Dismiss(false);
            else Say("Couldn't tell which app is playing");
        });
    }

    void Go(string to)
    {
        view = to;
        expanded = true; // coming back from a page shows the list again
        notice = "";
        if (box.Text != "") { box.Text = ""; view = to; }
        Render(true);
        LoadState();
        box.Focus();
    }

    void GoBack()
    {
        string from = view;
        string to = view switch { Rates => Screen, Rename or PickIcon or Hidden => Sound, Appearance or HomeList or Finding or Behavior => Options, _ => Home };
        Go(to);
        if (from is Rename or PickIcon) from = editing?.Id ?? "";
        int i = rows.FindIndex(r => r.Item.Key == from);
        if (i >= 0) Pick(i);
    }

    // ---------- keyboard ----------
    void OnKey(object sender, KeyEventArgs e)
    {
        bool ctrl = Keyboard.Modifiers == ModifierKeys.Control;
        var cur = selected < rows.Count ? rows[selected] : null;
        bool handled = true;
        if (e.Key == Key.Escape && Reorder.Cancel()) { }
        else if (ctrl && e.Key is Key.Up or Key.Down && cur?.Item.AppId is { } pin && Query == "" && view == Home) MovePin(pin, e.Key == Key.Down ? 1 : -1);
        else if (e.Key == Key.Escape)
        {
            if (view == Rename) GoBack(); else if (box.Text != "") box.Text = ""; else if (view != Home) GoBack(); else if (cfg.Slim && expanded) { expanded = false; Render(true); } else Dismiss(true);
        }
        else if (e.Key == Key.Back && box.Text == "" && view is not (Home or Rename)) GoBack();
        else if (e.Key == Key.Down && BarOnly) { expanded = true; Render(true); }
        else if (e.Key is Key.Down or Key.Up && rows.Count > 0) Pick((selected + (e.Key == Key.Down ? 1 : rows.Count - 1)) % rows.Count);
        else if (e.Key is Key.Left or Key.Right && box.Text == "" && cur != null && (cur.Item.IsMedia || cur.Slider != null || cur.Item.Step != null))
        {
            bool right = e.Key == Key.Right;
            if (cur.Slider != null) cur.Slider.Value = Math.Clamp(cur.Slider.Value + (right ? 5 : -5), 0, 100);
            else if (e.IsRepeat) { }
            else if (cur.Item.Step != null) cur.Item.Step(right ? 1 : -1);
            else if (right) link.Next();
            else link.Previous();
        }
        else if (e.Key == Key.Tab && Keyboard.Modifiers == ModifierKeys.None && view is Home or Switcher or Clipboards)
            Go(view == Home ? Switcher : view == Switcher && cfg.KeepClips ? Clipboards : Home);
        else if (e.Key == Key.Space && box.Text == "" && cur != null && cur.Item.IsMedia) { if (!e.IsRepeat) link.PlayPause(); }
        else if (e.Key == Key.Enter && cur != null) { if (!e.IsRepeat) Run(cur.Item, Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift)); }
        else if (ctrl && e.Key == Key.K && cur != null) ItemMenu(cur.Box, cur.Item);
        else if (ctrl && e.Key is >= Key.D1 and <= Key.D8)
        {
            int n = e.Key - Key.D1;
            var pins = Pinned();
            if (n < pins.Count) OpenPin(pins[n]);
        }
        else handled = false;
        e.Handled = handled;
    }

    void Pick(int i) { moved = true; Select(i); }

    void Select(int i)
    {
        if (awaitingConfirm != null)
        {
            if (i < rows.Count && rows[i].Item == awaitingConfirm) return;
            foreach (var r in rows) if (r.Item == awaitingConfirm) r.Title.Text = r.Item.Title;
            awaitingConfirm = null;
        }
        selected = rows.Count == 0 ? 0 : Math.Clamp(i, 0, rows.Count - 1);
        for (int n = 0; n < rows.Count; n++)
            if (n == selected) rows[n].Box.SetResourceReference(Border.BackgroundProperty, "Sel");
            else rows[n].Box.Background = Brushes.Transparent;
        ShowHints();
    }

    void ShowHints()
    {
        keyHints.Inlines.Clear();
        void Add(string what, string key)
        {
            if (keyHints.Inlines.Count > 0) keyHints.Inlines.Add("      ");
            keyHints.Inlines.Add(what + "  ");
            var k = new System.Windows.Documents.Run(key);
            k.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Text");
            keyHints.Inlines.Add(k);
        }
        var cur = selected < rows.Count ? rows[selected].Item : null;
        if (view != Home) Add("Back", "Esc");
        if (cur == null) return;
        if (view == Home && box.Text == "") Add("Windows", "Tab");
        if (view == Switcher && cfg.KeepClips) Add("Clipboard", "Tab");
        if (cur.More != null || cur.AppId != null || cur.FilePath != null || cur.OutputId != null || cur.VolumePath != null) Add("More", "Ctrl K");
        if (cur.IsMedia) { Add("Skip", "Left or Right"); Add(media?.Playing == true ? "Pause" : "Play", "Space"); }
        if (cur.Level != null) Add("Adjust", "Left or Right");
        else if (cur.Step != null) Add("Change", "Left or Right");
        else if (cur.Run != null) Add(cur.Verb, "Enter");
    }

    void Run(Item item, bool admin = false)
    {
        if (item.Run == null) return;
        if (item.Confirm != null && awaitingConfirm != item)
        {
            awaitingConfirm = item;
            foreach (var r in rows) if (r.Item == item) r.Title.Text = item.Confirm;
            return;
        }
        if (item.AppId != null)
        {
            cfg.Uses[item.AppId] = cfg.Uses.GetValueOrDefault(item.AppId) + 1;
            cfg.Save();
            if (!(admin ? Shell.Open(item.IconPath!, true) : item.Run())) { Say("Couldn't open " + item.Title); return; }
            Dismiss(false);
        }
        else if (item.Run()) Dismiss(false);
    }

    void Say(string s) { notice = s; status.Text = s; }

    // ---------- loading ----------
    void InBackground<T>(Func<T> work, Action<T> done)
    {
        var t = new Thread(() =>
        {
            try { var r = work(); Dispatcher.BeginInvoke(() => done(r)); }
            catch (Exception ex) { Log.Write("background", ex); }
        })
        { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

    void LoadApps()
    {
        appsAt = DateTime.Now;
        bool games = cfg.SteamGames;
        InBackground(() =>
        {
            var all = Shell.Apps();
            // Games with a Start menu shortcut are in the list already.
            if (games) all.AddRange(Steam.Games().Where(g => all.All(a => a.Id != g.Id && !a.Name.Equals(g.Name, StringComparison.OrdinalIgnoreCase))).ToList());
            return all;
        }, found =>
        {
            if (found.Count == 0 || found.SequenceEqual(apps)) return;
            apps = found;
            if (cfg.Pins == null) { cfg.Pins = FirstPins(); cfg.Save(); }
            foreach (var a in Pinned()) if (icons.Cached(a.Path) == null) icons.Load(a.Path, a.Name, _ => { });
            Refresh(view == Home);
        });
    }

    /// Current sound, display and Bluetooth state, for the page being shown.
    void LoadState()
    {
        var mon = monitor;
        InBackground(OpenWindows.All, w =>
        {
            if (w.SequenceEqual(windows)) return;
            windows = w;
            Refresh(view == Switcher || Query != "" || BarOnly);
        });
        if (view is Home or Sound) InBackground(() => (Audio.Outputs(), view == Sound ? Audio.AppVolumes() : volumes), r =>
        {
            bool same = r.Item1.SequenceEqual(outputs) && r.Item2.Select(v => v.Path).SequenceEqual(volumes.Select(v => v.Path));
            (outputs, volumes) = r;
            if (!same) Refresh(view is Home or Sound);
        });
        if (view is Home or Screen or Rates) InBackground(() => (Display.Rate(mon), Display.Rates(mon), Display.HdrOn(mon)), r =>
        {
            bool same = r.Item1 == rate && r.Item3 == hdr && r.Item2.SequenceEqual(rates);
            (rate, rates, hdr) = r;
            if (!same) Refresh(view is Home or Screen or Rates);
        });
        if (view == Screen) InBackground(() => Display.Brightness(mon), b =>
        {
            if (dim.IsEnabled || b == brightness) return;
            bool appeared = b == null != (brightness == null);
            brightness = b;
            if (appeared) Refresh(view == Screen); else ReadLevels();
        });
        if (view == Home && cfg.ShowRecent) InBackground(() => Shell.Recent(3), r =>
        {
            if (r.SequenceEqual(recent)) return;
            recent = r;
            Refresh(view == Home && Query == "");
        });
        if (view is Home or Devices) InBackground(Bluetooth.Devices, d =>
        {
            if (devices != null && d.SequenceEqual(devices)) return;
            devices = d;
            Refresh(view is Home or Devices);
        });
    }

    void Refresh(bool relevant) { if (relevant && !Reorder.Busy && awaitingConfirm == null) Render(!moved); }

    void FindFiles()
    {
        string q = Query.ToLowerInvariant();
        if (q.Length < 2 || !cfg.FindFiles) return;
        int id = ++searchId;
        InBackground(() => Shell.Files(q, 5), f =>
        {
            if (id != searchId || q != Query.ToLowerInvariant()) return;
            files = f;
            filesFor = q;
            if (f.Count > 0) Refresh(true);
        });
    }

    List<string> FirstPins()
    {
        string[] likely = ["Google Chrome", "Firefox", "Brave", "Arc", "Vivaldi", "Microsoft Edge", "Steam", "Spotify", "Discord", "File Explorer", "Claude", "Visual Studio Code", "Terminal", "Windows Terminal", "Notepad", "Photos", "Calculator", "Microsoft Store"];
        return likely.Select(n => apps.FirstOrDefault(a => a.Name.Equals(n, StringComparison.OrdinalIgnoreCase))).OfType<AppEntry>()
                     .Concat(apps).DistinctBy(a => a.Id).Take(6).Select(a => a.Id).ToList();
    }

    List<AppEntry> Pinned() => (cfg.Pins ?? []).Select(id => apps.FirstOrDefault(a => a.Id == id)).OfType<AppEntry>().Take(8).ToList();

    // ---------- what goes in the list ----------
    static Item AppItem(AppEntry a) => new() { Key = a.Id, Title = a.Name, Right = a.Id.StartsWith(Steam.Run) ? "Steam" : "", IconPath = a.Path, AppId = a.Id, Run = () => Shell.Open(a.Path) };
    static Item FileItem(FileEntry f) => new() { Key = f.Path, Title = f.Name, Right = f.Folder ? "Folder" : "File", IconPath = f.Path, FilePath = f.Path, Run = () => Shell.Open(f.Path) };

    Item Page(string name, string glyph, string right, bool gap = false) => new() { Key = name, Title = name, Glyph = glyph, Right = right, Verb = "Show", Gap = gap, Run = () => { Go(name); return false; } };

    Item WindowItem(OpenWindow w, AppEntry? app = null) => new()
    {
        Key = "w:" + w.Handle, Title = w.Title, Right = w.App, Glyph = Glyphs.Windows, IconPath = w.Path == "" ? null : w.Path, Verb = "Switch to it",
        Run = () => { OpenWindows.Focus(w.Handle); return true; },
        More = app == null ? [("Close window", () => OpenWindows.Close(w.Handle))] : [("Open another", () => { if (Shell.Open(app.Path)) Dismiss(false); }), ("Close window", () => OpenWindows.Close(w.Handle))]
    };

    Item TimerItem(Countdown t) => new()
    {
        Key = "t:" + t.End.Ticks, Title = t.Name == "" ? "Timer" : t.Name, Glyph = Glyphs.Clock, Right = t.Left(), ReadRight = t.Left, Verb = "Cancel", Confirm = "Press Enter again to cancel",
        Run = () => { timers.Remove(t); return false; }
    };

    Item[] Pages()
    {
        int on = devices?.Count(d => d.Connected) ?? 0;
        return
        [
            Page(Sound, Glyphs.Speaker, outputs.FirstOrDefault(o => o.Current) is { } now ? NameOf(now) : "", true),
            Page(Screen, Glyphs.Screen, rate > 1 ? rate + " Hz" : ""),
            Page(Devices, Glyphs.Bluetooth, devices == null ? "" : devices.Count == 0 ? "None paired" : on == 0 ? "None connected" : on + " connected")
        ];
    }

    List<Item> Items()
    {
        var res = new List<Item>();
        if (Query != "") return Results(Query);
        if (view == Home)
        {
            if (media != null && cfg.ShowMusic) res.Add(new() { Key = "media", Title = media.Title, By = media.Artist, IsMedia = true, Verb = "Open app", Run = () => { OpenPlaying(); return false; } });
            foreach (var t in cfg.Timers) res.Add(TimerItem(t));
            res.AddRange(Pinned().Select(AppItem));
            if (cfg.ShowRecent) foreach (var f in recent) { var i = FileItem(f); i.Gap = f == recent[0]; res.Add(i); }
            var pages = Pages().Zip(new[] { cfg.ShowSound, cfg.ShowDisplay, cfg.ShowDevices }).Where(p => p.Second).Select(p => p.First).ToList();
            for (int i = 0; i < pages.Count; i++) pages[i].Gap = i == 0;
            res.AddRange(pages);
        }
        else if (view == Sound)
        {
            foreach (var o in outputs)
                res.Add(new() { Key = o.Id, Title = NameOf(o), Glyph = Glyphs.Outputs.FirstOrDefault(g => g.name == IconOf(o)).path ?? Glyphs.Output, OutputId = o.Id, Tick = o.Current, Verb = "Use this output", Run = () =>
                {
                    if (!Audio.SetOutput(o.Id)) Say("Windows didn't allow that change");
                    LoadState();
                    return false;
                } });
            if (Audio.Get() is { } v) res.Add(new() { Key = "volume", Title = "Volume", Glyph = Glyphs.Speaker, Gap = true, Level = v.level, SetLevel = Audio.Set, ReadLevel = () => Audio.Get()?.level });
            foreach (var a in volumes.Where(v => !cfg.HiddenVolumes.ContainsKey(v.Path)).Take(8))
                res.Add(new() { Key = a.Path, Title = a.Name, IconPath = a.Path, VolumePath = a.Path, Level = a.Level, SetLevel = l => Audio.SetApp(a.Path, l) });
            if (cfg.HiddenVolumes.Count > 0) { var h = Page(Hidden, Glyphs.Muted, cfg.HiddenVolumes.Count.ToString(), true); res.Add(h); }
        }
        else if (view == Switcher)
        {
            string q = Filter;
            res.AddRange(windows.Where(w => q == "" || Search.Score(w.Title, q) > 0 || Search.Score(w.App, q) > 0).Take(12).Select(w => WindowItem(w)));
        }
        else if (view == Clipboards)
        {
            string q = Filter;
            foreach (var c in Clips.All.Where(c => q == "" || c.Text.Contains(q, StringComparison.OrdinalIgnoreCase)).Take(12))
                res.Add(new()
                {
                    Key = "clip:" + c.Text, Title = Clips.Line(c.Text), Glyph = Glyphs.Clip, Right = Clips.Ago(c.At), Verb = "Paste", Tip = c.Text.Length > 800 ? c.Text[..800] + "…" : c.Text,
                    Run = () => { Paste(c.Text); return false; },
                    More = [("Copy", () => { if (Copy(c.Text)) Say("Copied"); }), ("Remove", () => { Clips.All.Remove(c); Render(false); }), ("Clear all", () => { Clips.All.Clear(); Render(true); })]
                });
        }
        else if (view == Rename && editing is { } dev)
        {
            string name = box.Text.Trim();
            if (name != "") res.Add(new() { Key = "save", Title = $"Save as “{name}”", Glyph = Glyphs.Check, Verb = "Save", Run = () => { cfg.OutputNames[dev.Id] = name; cfg.Save(); GoBack(); return false; } });
            res.Add(new() { Key = "original", Title = $"Use the original name, “{dev.Name}”", Glyph = Glyphs.Back, Verb = "Use", Run = () => { cfg.OutputNames.Remove(dev.Id); cfg.Save(); GoBack(); return false; } });
        }
        else if (view == PickIcon && editing is { } which)
        {
            foreach (var (name, path) in Glyphs.Outputs)
                res.Add(new() { Key = name, Title = name, Glyph = path, Tick = name == IconOf(which), Verb = "Use this icon", Run = () => { cfg.OutputIcons[which.Id] = name; cfg.Save(); GoBack(); return false; } });
        }
        else if (view == Hidden)
        {
            foreach (var (path, name) in cfg.HiddenVolumes)
                res.Add(new() { Key = path, Title = name, IconPath = path, Verb = "Show again", Run = () => { cfg.HiddenVolumes.Remove(path); cfg.Save(); if (cfg.HiddenVolumes.Count == 0) GoBack(); else Render(false); return false; } });
        }
        else if (view == Screen)
        {
            if (rate > 1) res.Add(new() { Key = Rates, Title = Rates, Glyph = Glyphs.Screen, Right = rate + " Hz", Verb = "Change", Run = () => { Go(Rates); return false; } });
            if (brightness is { } b) res.Add(new() { Key = "brightness", Title = "Brightness", Glyph = Glyphs.Sun, Level = b, ReadLevel = () => brightness, SetLevel = l => { brightness = wantedBrightness = l; dim.Stop(); dim.Start(); } });
            if (hdr is { } h) res.Add(new() { Key = "hdr", Title = "HDR", Glyph = Glyphs.Screen, Right = h ? "On" : "Off", Verb = h ? "Turn off" : "Turn on", Run = () =>
            {
                if (!Display.SetHdr(monitor, !h)) Say("Windows didn't allow that change");
                LoadState();
                return false;
            } });
            bool dark = Config.WindowsIsDark;
            res.Add(new() { Key = "dark", Title = "Dark mode", Glyph = Glyphs.Moon, Right = dark ? "On" : "Off", Verb = dark ? "Turn off" : "Turn on", Run = () => { Config.WindowsIsDark = !dark; ApplyTheme(); Render(false); return false; } });
            res.Add(Setting("Night light", "nightlight", Glyphs.Moon));
            res.Add(Setting("All display settings", "display", Glyphs.Gear));
        }
        else if (view == Rates)
        {
            foreach (int hz in rates)
                res.Add(new() { Key = hz.ToString(), Title = hz + " Hz", Glyph = Glyphs.Screen, Tick = hz == rate, Verb = "Use this rate", Run = () =>
                {
                    if (hz != rate && !Display.SetRate(monitor, hz)) Say("Windows didn't allow that change");
                    LoadState();
                    return false;
                } });
        }
        else if (view == Options)
        {
            res.Add(Flip("Start with Windows", Glyphs.Power, Config.StartsWithWindows, v => Config.StartsWithWindows = v));
            res.Add(Flip("Slim mode", Glyphs.Search, cfg.Slim, v => cfg.Slim = v));
            res.Add(Page(Appearance, Glyphs.Moon, "Theme, size, font, dim", true));
            res.Add(Page(HomeList, Glyphs.File, "What shows before you type"));
            res.Add(Page(Finding, Glyphs.Web, "Search engine, files"));
            res.Add(Page(Behavior, Glyphs.Pad, "Position, monitor, games"));
            res.Add(update is { } u
                ? new() { Key = "update", Gap = true, Title = "Update to " + u.Version, Glyph = Glyphs.Down, Right = updateState, Verb = "Install and restart", Run = updating ? null : () => { InstallUpdate(u); return false; } }
                : new() { Key = "update", Gap = true, Title = "Check for updates", Glyph = Glyphs.Down, Right = updateState != "" ? updateState : "Version " + Updates.Current, Verb = "Check", Run = () => { CheckForUpdate(true); return false; } });
            res.Add(new() { Key = "github", Title = "Open on GitHub", Glyph = Glyphs.Web, Run = () => Shell.Open(Updates.Page) });
            res.Add(new() { Key = "folder", Title = "Open the settings folder", Glyph = Glyphs.File, Run = () => { Directory.CreateDirectory(Config.Folder); return Shell.Open(Config.Folder); } });
            res.Add(new() { Key = "quit", Title = "Quit Tap Launcher", Glyph = Glyphs.Power, Verb = "Quit", Run = () => { Application.Current.Shutdown(); return true; } });
        }
        else if (view == Appearance)
        {
            res.Add(Choice("Theme", Glyphs.Moon, ["Match Windows", "Light", "Dark"], Math.Max(0, Array.IndexOf(Themes, cfg.Theme)), i => { cfg.Theme = Themes[i]; ApplyTheme(); }));
            res.Add(Choice("Size", Glyphs.Search, ["Small", "Normal", "Large"], cfg.Size, i => cfg.Size = i));
            res.Add(Choice("Row spacing", Glyphs.File, ["Tight", "Normal", "Roomy"], cfg.Rows, i => cfg.Rows = i));
            res.Add(Choice("Font", Glyphs.Letter, ["Geist", "Windows"], cfg.WindowsFont ? 1 : 0, i => cfg.WindowsFont = i == 1));
            if (cfg.Slim) res.Add(Choice("Cover colors", Glyphs.Note, ["Blurred cover", "Glow", "Off"], Math.Clamp(cfg.CoverColors, 0, 2), i => cfg.CoverColors = i));
            res.Add(Flip("Opening animation", Glyphs.Windows, cfg.Animate, v => cfg.Animate = v));
            res.Add(Flip("Scroll long song titles", Glyphs.Swap, cfg.ScrollTitles, v => Ticker.Scrolls = cfg.ScrollTitles = v));
            res.Add(Choice("Background dim", Glyphs.Sun, ["Off", "Light", "Medium", "Strong"], cfg.DimChoice(), i => cfg.DimLevel = i));
        }
        else if (view == HomeList)
        {
            res.Add(Flip("Music", Glyphs.Note, cfg.ShowMusic, v => cfg.ShowMusic = v));
            res.Add(Flip("Recent files", Glyphs.File, cfg.ShowRecent, v => cfg.ShowRecent = v));
            res.Add(Flip("Sound", Glyphs.Speaker, cfg.ShowSound, v => cfg.ShowSound = v));
            res.Add(Flip("Display", Glyphs.Screen, cfg.ShowDisplay, v => cfg.ShowDisplay = v));
            res.Add(Flip("Devices", Glyphs.Bluetooth, cfg.ShowDevices, v => cfg.ShowDevices = v));
        }
        else if (view == Finding)
        {
            res.Add(Choice("Web search", Glyphs.Web, Engines.Select(e => e.name).ToArray(), Array.FindIndex(Engines, e => e.url == cfg.WebSearch), i => cfg.WebSearch = Engines[i].url));
            res.Add(Flip("Files in results", Glyphs.File, cfg.FindFiles, v => { cfg.FindFiles = v; files = []; }));
            res.Add(Flip("Steam games in results", Glyphs.Pad, cfg.SteamGames, v => { cfg.SteamGames = v; LoadApps(); }));
            res.Add(Flip("Open windows in results", Glyphs.Windows, cfg.FindWindows, v => cfg.FindWindows = v));
            res.Add(Flip("Windows settings in results", Glyphs.Gear, cfg.FindSettings, v => cfg.FindSettings = v));
            res.Add(new() { Key = "forget", Title = "Forget which apps I use most", Glyph = Glyphs.Back, Gap = true, Verb = "Forget", Confirm = "Press Enter again to forget", Run = () => { cfg.Uses.Clear(); cfg.Save(); Render(false); Say("Forgotten"); return false; } });
        }
        else if (view == Behavior)
        {
            res.Add(Choice("Opens on", Glyphs.Screen, ["The monitor with the mouse", "The main monitor"], cfg.MainMonitor ? 1 : 0, i => cfg.MainMonitor = i == 1));
            if (!cfg.Slim) res.Add(Choice("Position", Glyphs.File, ["Near the top", "Middle"], cfg.Centered ? 1 : 0, i => cfg.Centered = i == 1));
            res.Add(Choice("Win key in full-screen games", Glyphs.Pad, ["Leave it to Windows", "Open Tap Launcher"], cfg.InGames ? 1 : 0, i => cfg.InGames = i == 1));
            res.Add(Flip("Clipboard history", Glyphs.Clip, cfg.KeepClips, v =>
            {
                cfg.KeepClips = v;
                if (v) Clips.AddClipboardFormatListener(hwnd); else { Clips.RemoveClipboardFormatListener(hwnd); Clips.All.Clear(); }
            }));
            res.Add(Flip("Look for updates every day", Glyphs.Down, cfg.AutoCheck, v => cfg.AutoCheck = v));
        }
        else
        {
            foreach (var d in (devices ?? []).Take(9))
                res.Add(new() { Key = d.Name, Title = d.Name, Glyph = Glyphs.Bluetooth, Right = !d.Connected ? "Not connected" : d.Battery is { } p ? p + "%" : "Connected", Verb = "Open settings", Run = () => Shell.Open("ms-settings:bluetooth") });
            res.Add(Setting(devices is not { Count: > 0 } ? "No paired devices. Open Bluetooth settings" : "Bluetooth settings", "bluetooth", Glyphs.Gear));
        }
        return res;
    }

    static readonly string[] Themes = ["windows", "light", "dark"];
    static readonly (string name, string url)[] Engines =
    [
        ("Google", "https://www.google.com/search?q={0}"), ("DuckDuckGo", "https://duckduckgo.com/?q={0}"), ("Bing", "https://www.bing.com/search?q={0}"),
        ("Brave", "https://search.brave.com/search?q={0}"), ("Startpage", "https://www.startpage.com/do/search?q={0}")
    ];

    /// A setting with a few choices. Enter or Right goes to the next one, Left to the one before.
    Item Choice(string name, string glyph, string[] options, int at, Action<int> set)
    {
        void Move(int by)
        {
            set(((at < 0 ? -1 : at) + by + options.Length) % options.Length);
            cfg.Save();
            ApplyLayout();
            moved = true;
            Render(false);
        }
        return new() { Key = name, Title = name, Glyph = glyph, Right = at >= 0 && at < options.Length ? options[at] : "Custom", Verb = "Next", Step = Move, Run = () => { Move(1); return false; } };
    }

    Item Flip(string name, string glyph, bool on, Action<bool> set)
    {
        var i = Choice(name, glyph, ["Off", "On"], on ? 1 : 0, n => set(n == 1));
        i.Verb = on ? "Turn off" : "Turn on";
        return i;
    }

    static Item Setting(string name, string uri, string glyph) => new() { Key = "s:" + uri + name, Title = name, Right = "Windows settings", Glyph = glyph, Run = () => Shell.Open("ms-settings:" + uri) };

    IEnumerable<Item> Commands()
    {
        static Item C(string name, string? confirm, Action run) => new() { Key = "c:" + name, Title = name, Right = "Command", Glyph = Glyphs.Power, Confirm = confirm, Verb = "Run", Run = () => { run(); return true; } };
        yield return C("Lock", null, () => Native.LockWorkStation());
        yield return C("Sleep", null, () => Task.Run(() => { Thread.Sleep(400); Native.SetSuspendState(false, false, false); }));
        yield return C("Restart", "Press Enter again to restart", () => Shell.Open("shutdown.exe", false, "/r /t 0"));
        yield return C("Shut down", "Press Enter again to shut down", () => Shell.Open("shutdown.exe", false, "/s /t 0"));
        yield return C("Sign out", "Press Enter again to sign out", () => Shell.Open("shutdown.exe", false, "/l"));
        yield return C("Quit Tap Launcher", null, () => Application.Current.Shutdown());
    }

    List<Item> Results(string text)
    {
        var res = new List<Item>();
        string q = text.ToLowerInvariant();
        if (Timers.Read(text) is { } timer)
            res.Add(timer.length > TimeSpan.Zero
                ? new() { Key = "timer", Title = $"Start a timer for {Timers.Words(timer.length)}", By = timer.name, Glyph = Glyphs.Clock, Verb = "Start", Run = () => { timers.Add(timer.name, timer.length); return true; } }
                : new() { Key = "timer", Title = "Timer", By = "Add a time, like 10m or 1h 30m laundry", Glyph = Glyphs.Clock });
        if (Units.Convert(text) is { } unit)
            res.Add(new() { Key = "unit", Title = unit.answer, By = unit.from, Right = "Conversion", Glyph = Glyphs.Swap, Verb = "Copy", Run = () => Copy(unit.answer) });
        else if (Search.Calculate(text) is { } answer)
            res.Add(new() { Key = "calc", Title = answer, Right = "Answer", Glyph = Glyphs.Calc, Verb = "Copy", Run = () => { Clipboard.SetText(answer.Replace(",", "")); return true; } });
        string path = Environment.ExpandEnvironmentVariables(text.Trim('"'));
        if (path.Length > 2 && path[1] == ':' && (Directory.Exists(path) || File.Exists(path)))
            res.Add(FileItem(new(path, path, Directory.Exists(path))));

        var scored = new List<(int score, Item item)>();
        var shown = new HashSet<IntPtr>();
        foreach (var a in apps)
        {
            int s = Search.Score(a.Name, q);
            if (s <= 0) continue;
            s += 40 + Math.Min(150, cfg.Uses.GetValueOrDefault(a.Id) * 15);
            // Already open: show its windows in place of the app, with the one you're looking at last.
            var mine = cfg.FindWindows ? windows.Where(w => !shown.Contains(w.Handle) && OpenWindows.Belongs(w, a)).OrderBy(w => w.Handle == before).Take(4).ToList() : [];
            foreach (var w in mine) { shown.Add(w.Handle); scored.Add((s, WindowItem(w, a))); }
            if (mine.Count == 0) scored.Add((s, AppItem(a)));
        }
        int Words(string name, string words) => Math.Max(Search.Score(name, q), q.Length > 2 && words.Split(' ').Any(w => w.StartsWith(q)) ? 350 : 0);
        string[] about = ["volume audio mixer headphones speakers output", "monitor screen refresh rate hz hdr brightness", "bluetooth headphones controller battery"];
        foreach (var (p, words) in Pages().Zip(about))
        {
            int s = Words(p.Title, words);
            p.Gap = false;
            if (s > 0) scored.Add((s + 60, p));
        }
        if (Words("Tap Launcher settings", "preferences options update theme dim slim compact startup version size font appearance animation") is > 0 and var own)
            scored.Add((own + 50, new() { Key = Options, Title = "Tap Launcher settings", Glyph = Glyphs.Gear, Verb = "Show", Run = () => { Go(Options); return false; } }));
        if (cfg.FindSettings) foreach (var (name, uri, words) in Search.Settings)
        {
            int s = name is Sound or Screen ? 0 : Words(name, words);
            if (s > 0) scored.Add((s, Setting(name, uri, Glyphs.Gear)));
        }
        if (cfg.FindWindows)
            foreach (var (w, s) in windows.Where(w => !shown.Contains(w.Handle)).Select(w => (w, s: Math.Max(Search.Score(w.Title, q), Search.Score(w.App, q)))).Where(x => x.s > 0).OrderByDescending(x => x.s).Take(4))
                scored.Add((s + 20, WindowItem(w)));
        if (Words(Switcher, "switch windows alt tab") is > 0 and var sw) scored.Add((sw, Page(Switcher, Glyphs.Windows, "Tab")));
        if (cfg.KeepClips && Words(Clipboards, "clipboard copied paste") is > 0 and var cl) scored.Add((cl + 60, Page(Clipboards, Glyphs.Clip, "Tab, Tab")));
        foreach (var c in Commands())
        {
            int s = Search.Score(c.Title, q);
            if (s > 0) scored.Add((s, c));
        }

        var found = filesFor == q ? files : [];
        res.AddRange(scored.OrderByDescending(x => x.score).Select(x => x.item).Take(MaxRows - 1 - res.Count - Math.Min(3, found.Count)));
        res.AddRange(found.Take(MaxRows - 1 - res.Count).Select(FileItem));
        res.Add(new() { Key = "web", Title = $"Search the web for “{text}”", Glyph = Glyphs.Web, Verb = "Search", Run = () => Shell.Open(cfg.WebSearch.Replace("{0}", Uri.EscapeDataString(text))) });
        return res;
    }

    // ---------- drawing the list ----------
    void Render(bool fromTop)
    {
        string keep = fromTop || selected >= rows.Count ? "" : rows[selected].Item.Key;
        if (fromTop) moved = false;
        awaitingConfirm = null;
        hint.Text = view switch { Home => "Search", Rename => "New name", Switcher => "Search open windows", Clipboards => "Search what you've copied", _ => view };
        hint.Visibility = box.Text == "" ? Visibility.Visible : Visibility.Collapsed;
        back.Visibility = view != Home ? Visibility.Visible : Visibility.Collapsed;
        status.Text = notice != "" ? notice : update != null && view == Home ? $"Update {update.Version} is ready in settings" : "";
        list.Children.Clear();
        rows.Clear();
        listArea.Visibility = footArea.Visibility = BarOnly ? Visibility.Collapsed : Visibility.Visible;
        mini.Children.Clear();
        pinIcons.Children.Clear();
        dock.Visibility = Visibility.Collapsed;
        art.Width = art.Height = BarOnly ? 28 : 24;
        if (BarOnly)
        {
            foreach (var a in Pinned()) pinIcons.Children.Add(PinIcon(a));
            if (media != null && cfg.ShowMusic)
            {
                miniTitle.Text = media.Title;
                Free(transport);
                mini.Children.Add(Free(art));
                mini.Children.Add(miniTitle);
                mini.Children.Add(transport);
            }
            dock.Visibility = pinIcons.Children.Count + mini.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            Select(0);
            ShowGlow();
            Fit();
            return;
        }
        ShowGlow();
        foreach (var item in Items()) AddRow(item);
        if (rows.Count == 0)
        {
            var t = Text(apps.Count == 0 && view == Home ? "Finding your apps" : view == Clipboards && Clips.All.Count == 0 ? "Text you copy will show up here." : "Nothing here", 14, "Mut");
            t.Margin = new Thickness(10, 12, 10, 12);
            list.Children.Add(t);
        }
        int at = keep == "" ? -1 : rows.FindIndex(r => r.Item.Key == keep);
        if (at < 0 && view is PickIcon or Rates) at = rows.FindIndex(r => r.Item.Tick);
        // Start on the first app, past the music and timers.
        Select(at >= 0 ? at : view == Home && Query == "" ? Math.Max(0, rows.FindIndex(r => !r.Item.IsMedia && r.Item.Confirm == null)) : 0);
        Fit();
    }

    void AddRow(Item item)
    {
        var icon = item.IsMedia ? Free(art) : item.IconPath != null ? FileIcon(item) : new Grid { Width = 24, Children = { Draw(item.Glyph ?? Glyphs.File, 19, "Mut") } };
        ((FrameworkElement)icon).HorizontalAlignment = HorizontalAlignment.Left;
        var title = Text(item.Title, 14, "Text");
        title.FontWeight = FontWeights.Medium;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        Ticker? song = null;
        if (item.IsMedia) song = new Ticker(() => { var t = Text("", 14, "Text"); t.FontWeight = FontWeights.Medium; return t; }) { Text = item.Title, VerticalAlignment = VerticalAlignment.Center };
        FrameworkElement name = song != null ? song : title;
        name.MaxWidth = item.IsMedia ? 300 : 460;
        name.Margin = new Thickness(12, 0, 0, 0);
        var by = Text(item.By, 14, "Mut");
        by.TextTrimming = TextTrimming.CharacterEllipsis;
        by.Margin = new Thickness(10, 0, 10, 0);
        var right = Text(item.Right, 13, "Mut");
        DockPanel.SetDock(icon, Dock.Left);
        DockPanel.SetDock(name, Dock.Left);
        DockPanel.SetDock(right, Dock.Right);
        var line = new DockPanel { Children = { icon, name } };
        if (item.Tick)
        {
            var tickMark = Draw(Glyphs.Check, 17, "Text", 2.2);
            DockPanel.SetDock(tickMark, Dock.Right);
            line.Children.Add(tickMark);
        }
        line.Children.Add(right);
        line.Children.Add(by);

        var press = new Button { Style = Res("Row"), Height = cfg.RowHeight(), HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = line };
        AutomationProperties.SetName(press, string.Join(", ", new[] { item.Title, item.By, item.Right, item.Tick ? "selected" : "" }.Where(s => s != "")));
        if ((item.Tip ?? item.FilePath) is { } tip) press.ToolTip = tip;
        var whole = new DockPanel();
        var row = new Row { Item = item, Box = new Border { CornerRadius = new CornerRadius(8), Height = cfg.RowHeight(), Margin = new Thickness(0, item.Gap ? 9 : 0, 0, 0), Child = whole }, Title = title, Song = song, By = by, Right = right };
        if (item.IsMedia)
        {
            Free(transport);
            DockPanel.SetDock(transport, Dock.Right);
            whole.Children.Add(transport);
        }
        if (item.Level is { } level)
        {
            row.Number = Text(level.ToString(), 13, "Mut");
            row.Number.Width = 34;
            row.Number.TextAlignment = TextAlignment.Right;
            row.Number.Margin = new Thickness(0, 0, 10, 0);
            row.Slider = new Slider { Maximum = 100, LargeChange = 5, SmallChange = 1, Value = level, Width = 180, Style = Res("Vol") };
            AutomationProperties.SetName(row.Slider, item.Title);
            row.Slider.ValueChanged += (_, e) =>
            {
                int v = (int)Math.Round(e.NewValue);
                row.Number.Text = v.ToString();
                if (!setting) item.SetLevel?.Invoke(v);
            };
            DockPanel.SetDock(row.Number, Dock.Right);
            DockPanel.SetDock(row.Slider, Dock.Right);
            whole.Children.Add(row.Number);
            whole.Children.Add(row.Slider);
            row.Box.MouseWheel += (_, e) => row.Slider.Value += e.Delta > 0 ? 2 : -2;
        }
        whole.Children.Add(press);

        int index = rows.Count;
        // Only a real mouse movement selects: rows appearing under a still pointer shouldn't.
        Point? last = null;
        row.Box.MouseMove += (_, e) =>
        {
            var p = e.GetPosition(this);
            if (last is { } l && l != p && selected != index) Pick(index);
            last = p;
        };
        press.Click += (_, _) => { Pick(index); Run(item); };
        row.Box.MouseRightButtonUp += (_, e) => { Pick(index); ItemMenu(row.Box, item); e.Handled = true; };
        if (view == Home && Query == "" && item.AppId != null)
            Reorder.Attach(row.Box, list, () => rows.Where(r => r.Item.AppId != null).Select(r => (FrameworkElement)r.Box).ToList(), true, () => cfg.Animate, DropPin, () => Render(false));
        rows.Add(row);
        list.Children.Add(row.Box);
    }

    /// Takes a reused element out of the row it was last shown in.
    static T Free<T>(T e) where T : FrameworkElement
    {
        if (e.Parent is Panel p) p.Children.Remove(e);
        return e;
    }

    FrameworkElement FileIcon(Item item, double size = 24)
    {
        var img = new Image { Width = size, Height = size };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        var letter = Text(item.Title[..1].ToUpperInvariant(), 12, "Mut");
        letter.HorizontalAlignment = HorizontalAlignment.Center;
        var blank = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(6), Child = letter };
        blank.SetResourceReference(Border.BackgroundProperty, "Line");
        void Fill(BitmapSource s) { img.Source = s; blank.Visibility = Visibility.Collapsed; }
        if (icons.Cached(item.IconPath!) is { } ready) Fill(ready);
        else icons.Load(item.IconPath!, item.AppId != null || item.Level != null ? item.Title : null, s => Dispatcher.BeginInvoke(() => Fill(s)));
        return new Grid { Width = size, VerticalAlignment = VerticalAlignment.Center, Children = { blank, img } };
    }

    /// Keeps sliders in step with changes made elsewhere, like the volume keys.
    void ReadLevels()
    {
        foreach (var r in rows)
        {
            if (r.Item.ReadRight != null && awaitingConfirm != r.Item) r.Right.Text = r.Item.ReadRight();
            if (r.Slider == null || r.Slider.IsMouseCaptureWithin || r.Item.ReadLevel?.Invoke() is not { } v) continue;
            setting = true;
            r.Slider.Value = v;
            setting = false;
        }
    }

    void ShowMedia(MediaState? m)
    {
        bool cameOrWent = media == null != (m == null);
        media = m;
        if (m != null)
        {
            playIcon.Data = Geometry.Parse(m.Playing ? Glyphs.Pause : Glyphs.Play);
            if (shownArt == null || !ReferenceEquals(shownArt, m.Art)) ShowArt(m.Art);
            ShowGlow();
        }
        if (cameOrWent) { Refresh(view == Home && Query == ""); return; }
        if (m != null) miniTitle.Text = m.Title;
        var row = rows.FirstOrDefault(r => r.Item.IsMedia);
        if (row == null || m == null) return;
        if (row.Song != null) row.Song.Text = m.Title;
        row.By.Text = m.Artist;
        if (awaitingConfirm == null) ShowHints();
    }

    /// Goes to the app if it's open, like the taskbar does, or starts it.
    void OpenPin(AppEntry a)
    {
        if (windows.Where(w => OpenWindows.Belongs(w, a)).OrderBy(w => w.Handle == before).FirstOrDefault() is { } w && Native.IsWindow(w.Handle)) { OpenWindows.Focus(w.Handle); Dismiss(false); }
        else Run(AppItem(a));
    }

    /// Moves a pin among the ones on show. Pins for apps that aren't installed right now keep their place at the end.
    void DropPin(int from, int to)
    {
        var shown = Pinned().Select(a => a.Id).ToList();
        if (cfg.Pins == null || from >= shown.Count || to >= shown.Count) return;
        var rest = cfg.Pins.Where(p => !shown.Contains(p)).ToList();
        string id = shown[from];
        shown.RemoveAt(from);
        shown.Insert(to, id);
        cfg.Pins = [.. shown, .. rest];
        cfg.Save();
    }

    void MovePin(string id, int by)
    {
        int i = Pinned().FindIndex(a => a.Id == id), to = i + by;
        if (i < 0 || to < 0 || to >= Pinned().Count) return;
        moved = true;
        DropPin(i, to);
        Render(false);
    }

    Button PinIcon(AppEntry a)
    {
        bool running = windows.Any(w => OpenWindows.Belongs(w, a));
        var dot = new Border { Width = 4, Height = 4, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Visibility = running ? Visibility.Visible : Visibility.Hidden };
        dot.SetResourceReference(Border.BackgroundProperty, "Mut");
        var item = AppItem(a);
        var b = Flat(new Grid { Width = 28, Height = 44, Children = { FileIcon(item, 28), dot } }, a.Name + (running ? ", open" : ""), () => OpenPin(a), 40, 46);
        b.ToolTip = a.Name;
        b.Tag = dot;
        b.MouseRightButtonUp += (_, e) => { ItemMenu(b, item); e.Handled = true; };
        Reorder.Attach(b, pinIcons, () => pinIcons.Children.OfType<FrameworkElement>().ToList(), false, () => cfg.Animate, DropPin, () => Render(false));
        return b;
    }

    /// Slim mode at rest takes its color from the cover, with a line along the bottom for how far in you are.
    void ShowGlow()
    {
        bool playing = BarOnly && media != null && cfg.ShowMusic, on = playing && cover != null && cfg.CoverColors < 2, blurred = on && cfg.CoverColors == 0;
        if (on)
        {
            var bar = ((SolidColorBrush)Application.Current.Resources["Bg"]).Color;
            var want = (shownArt, cfg.CoverColors, bar.R < 128);
            if (painted != want)
            {
                wash.Background = new ImageBrush(cover!.Paint(blurred, bar, want.Item3)) { Stretch = Stretch.Fill };
                painted = want;
            }
            wash.BeginAnimation(OpacityProperty, null);
            wash.Opacity = 1;
        }
        else if (wash.Opacity == 1 && open && cfg.Animate) wash.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(140)));
        else if (!open || !cfg.Animate) { wash.BeginAnimation(OpacityProperty, null); wash.Opacity = 0; }
        // Gray text and lines get lost on color.
        hint.SetResourceReference(TextBlock.ForegroundProperty, blurred ? "Text" : "Mut");
        hint.Opacity = blurred ? 0.86 : 1;
        miniTitle.Paint = on ? "Text" : "Mut";
        if (blurred) dock.BorderBrush = new SolidColorBrush(painted.dark ? Color.FromArgb(34, 255, 255, 255) : Color.FromArgb(28, 0, 0, 0));
        else dock.SetResourceReference(Border.BorderBrushProperty, "Line");
        foreach (var d in pinIcons.Children.OfType<Button>().Select(b => b.Tag).OfType<Border>()) d.SetResourceReference(Border.BackgroundProperty, blurred ? "Text" : "Mut");
        if (on && cover!.Accent is { } accent) progress.Background = new SolidColorBrush(accent);
        else progress.SetResourceReference(Border.BackgroundProperty, on ? "Text" : "Mut");
        progress.Visibility = playing ? Visibility.Visible : Visibility.Collapsed;
        ShowProgress();
    }

    void ShowProgress()
    {
        if (progress.Visibility != Visibility.Visible || media is not { } m) return;
        var at = m.Position + (m.Playing ? DateTime.UtcNow - m.At : TimeSpan.Zero);
        progress.Width = m.Length.TotalSeconds < 1 ? 0 : (Width - 2) * Math.Clamp(at / m.Length, 0, 1);
    }

    void ShowArt(byte[]? bytes)
    {
        shownArt = bytes;
        cover = null;
        ImageBrush? b = null;
        if (bytes != null)
            try
            {
                var img = new BitmapImage();
                img.BeginInit();
                img.StreamSource = new MemoryStream(bytes);
                img.DecodePixelWidth = 72;
                img.CacheOption = BitmapCacheOption.OnLoad;
                img.EndInit();
                img.Freeze();
                b = new ImageBrush(img) { Stretch = Stretch.UniformToFill };
                cover = new CoverWash(img);
            }
            catch (Exception ex) { Log.Write("art", ex); }
        if (b != null) art.Background = b; else art.SetResourceReference(Border.BackgroundProperty, "Line");
        artNote.Visibility = b == null ? Visibility.Visible : Visibility.Collapsed;
    }

    // ---------- menus ----------
    void ShowMenu(FrameworkElement at, IEnumerable<(string text, bool ticked, Action run)> entries, PlacementMode where)
    {
        var m = new ContextMenu { PlacementTarget = at, Placement = where, FontFamily = FontFamily };
        foreach (var (text, ticked, run) in entries)
        {
            var i = new MenuItem { Header = new TextBlock { Text = text }, IsChecked = ticked };
            i.Click += (_, _) => run();
            m.Items.Add(i);
        }
        m.Opened += (_, _) => ((MenuItem)m.Items[0]!).Focus();
        m.Closed += (_, _) =>
        {
            menuOpen = false;
            Dispatcher.BeginInvoke(() => { if (IsActive) box.Focus(); else if (!menuOpen) Dismiss(false); }, DispatcherPriority.Input);
        };
        menuOpen = true;
        m.IsOpen = true;
    }

    void ItemMenu(FrameworkElement at, Item item)
    {
        if (item.More is { } extra)
        {
            ShowMenu(at, extra.Select(x => (x.text, false, x.run)).Prepend((item.Verb, false, () => Run(item))), PlacementMode.Bottom);
            return;
        }
        if (outputs.FirstOrDefault(o => o.Id == item.OutputId) is { } dev)
        {
            ShowMenu(at,
            [
                ("Use this output", dev.Current, () => Run(item)),
                ("Rename", false, () => { editing = dev; Go(Rename); box.Text = NameOf(dev); box.SelectAll(); }),
                ("Choose an icon", false, () => { editing = dev; Go(PickIcon); })
            ], PlacementMode.Bottom);
            return;
        }
        if (item.VolumePath is { } program)
        {
            ShowMenu(at, [("Hide from this list", false, () => { cfg.HiddenVolumes[program] = item.Title; cfg.Save(); Render(false); })], PlacementMode.Bottom);
            return;
        }
        if (item.AppId == null && item.FilePath == null) return;
        var e = new List<(string, bool, Action)> { ("Open", false, () => Run(item)) };
        if (item.AppId is { } id)
        {
            if (!id.StartsWith(Steam.Run)) e.Add(("Run as administrator", false, () => Run(item, true)));
            var pins = cfg.Pins ??= [];
            int i = pins.IndexOf(id);
            if (i < 0) e.Add(("Pin", false, () =>
            {
                pins.RemoveAll(p => apps.All(a => a.Id != p)); // forget pins for apps that were removed
                if (pins.Count >= 8) { Say("All 8 pins are used. Unpin one first."); return; }
                pins.Add(id);
                cfg.Save();
                Say("Pinned " + item.Title);
            }));
            else
            {
                int place = Pinned().FindIndex(p => p.Id == id);
                if (Query == "" && place > 0) e.Add((BarOnly ? "Move left" : "Move up", false, () => MovePin(id, -1)));
                if (Query == "" && place >= 0 && place < Pinned().Count - 1) e.Add((BarOnly ? "Move right" : "Move down", false, () => MovePin(id, 1)));
                e.Add(("Unpin", false, () => { pins.Remove(id); cfg.Save(); Render(false); Say("Unpinned " + item.Title); }));
            }
        }
        if (item.FilePath is { } f)
        {
            e.Add(("Show in folder", false, () => { Shell.Reveal(f); Dismiss(false); }));
            e.Add(("Copy path", false, () => { Clipboard.SetText(f); Say("Path copied"); }));
        }
        ShowMenu(at, e, PlacementMode.Bottom);
    }

    // ---------- updates ----------
    /// Looks once a day by itself, or right away when asked. Never installs without being told to.
    async void CheckForUpdate(bool asked)
    {
        if (updating || !asked && !cfg.AutoCheck || !asked && DateTime.Now - cfg.UpdateCheck < TimeSpan.FromDays(1)) return;
        if (asked) { updateState = "Checking"; Refresh(view == Options); }
        try
        {
            update = await Updates.Check();
            cfg.UpdateCheck = DateTime.Now;
            cfg.Save();
            updateState = update != null || !asked ? "" : $"{Updates.Current} is the newest";
        }
        catch (Exception ex)
        {
            Log.Write("update check", ex);
            if (asked) updateState = "Couldn't reach GitHub";
        }
        Refresh(view == Options || update != null && view == Home && Query == "");
    }

    async void InstallUpdate(Release r)
    {
        if (updating) return;
        updating = true;
        void Tell(string s)
        {
            updateState = s;
            if (view == Options && rows.FirstOrDefault(x => x.Item.Key == "update") is { } row) row.Right.Text = s;
        }
        Render(false);
        Tell("Downloading");
        try
        {
            var progress = new Progress<int>(p => { if (updating) Tell($"Downloading, {p}%"); });
            await Task.Run(() => Updates.Install(r, ((IProgress<int>)progress).Report));
            Application.Current.Shutdown(); // the installer opens the new version when it's done
        }
        catch (Exception ex)
        {
            Log.Write("update", ex);
            updating = false;
            updateState = "Didn't work. Try again";
            Refresh(view == Options);
        }
    }

    void ApplyTheme()
    {
        bool d = cfg.Theme == "dark" || cfg.Theme == "windows" && Config.WindowsIsDark;
        Look.Apply(Application.Current.Resources, d);
    }

    // ---------- small building blocks ----------
    static Style Res(string key) => (Style)Application.Current.FindResource(key);

    static TextBlock Text(string s, double size, string color)
    {
        var t = new TextBlock { Text = s, FontSize = size, VerticalAlignment = VerticalAlignment.Center };
        t.SetResourceReference(TextBlock.ForegroundProperty, color);
        return t;
    }

    static Path Draw(string d, double size, string color, double weight = 1.9, bool filled = false)
    {
        // Drawn on a 24-unit grid, then scaled as a whole so every icon keeps its proportions.
        var p = new Path
        {
            Data = Geometry.Parse(d), StrokeThickness = weight, Width = 24, Height = 24, VerticalAlignment = VerticalAlignment.Center,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
            LayoutTransform = new ScaleTransform(size / 24, size / 24)
        };
        p.SetResourceReference(Shape.StrokeProperty, color);
        if (filled) p.SetResourceReference(Shape.FillProperty, color);
        return p;
    }

    static Border Lined(UIElement child)
    {
        var b = new Border { Child = child, BorderThickness = new Thickness(0, 1, 0, 0) };
        b.SetResourceReference(Border.BorderBrushProperty, "Line");
        return b;
    }

    static Button Flat(UIElement content, string name, Action click, double w = 36, double h = 36)
    {
        var b = new Button { Style = Res("Flat"), Content = content, Width = w, Height = h, ToolTip = name };
        AutomationProperties.SetName(b, name);
        b.Click += (_, _) => click();
        return b;
    }
}
