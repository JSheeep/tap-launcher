using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.Windows.Shapes.Path;

namespace Winnow;

/// One search box, one list. Music, settings and results are all rows in it.
sealed partial class Launcher : Window
{
    const double W = 680;
    const int MaxRows = 8;
    const double BarStage = 620; // the window behind the bar when it opens from the middle
    const string Home = "", Sound = "Sound", Screen = "Display", Rates = "Refresh rate", Devices = "Devices", Options = "Settings",
        AllApps = "All apps", Switcher = "Switch windows", Clipboards = "Clipboard history", Rename = "Rename", PickIcon = "Choose an icon", Hidden = "Hidden apps";

    sealed class Row
    {
        public required Item Item;
        public required Border Box;
        public required TextBlock Title, By, Right;
        public required Border Mark;
        public required string Spoken;
        public Ticker? Song;
        public Slider? Slider;
        public TextBlock? Number;
        public FrameworkElement? Pick; // opens its choices
        public FrameworkElement? Pin;  // pins or unpins it. On the selected row, and always on pinned ones
    }

    readonly Config cfg = Config.Load();
    readonly Icons icons = new();
    readonly SystemLink link = new();
    readonly Backdrop backdrop = new();
    readonly DispatcherTimer tick = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly DispatcherTimer typing = new() { Interval = TimeSpan.FromMilliseconds(120) };
    readonly DispatcherTimer settle = new() { Interval = TimeSpan.FromMilliseconds(350) };
    readonly DispatcherTimer dim = new() { Interval = TimeSpan.FromMilliseconds(150) };

    readonly TextBox box = new();
    readonly TextBlock hint, status, keyHints, wayOut;
    readonly Button back;
    readonly StackPanel list = new() { Margin = new Thickness(8) };
    readonly Border art;
    readonly Path artNote, playIcon;
    readonly StackPanel inside = new() { Orientation = Orientation.Horizontal, Visibility = Visibility.Collapsed };
    readonly StackPanel transport, mini, pinIcons = new() { Orientation = Orientation.Horizontal };
    readonly StackPanel inner;
    readonly Grid stage = new() { Height = BarStage };
    readonly Border dock, wash = new() { Opacity = 0, VerticalAlignment = VerticalAlignment.Top }, progress = new() { Height = 2, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom };
    CoverWash? cover;
    (byte[]? art, bool dark) painted; // what the wash shows now
    // the bar's own corner, on the right of the search box
    readonly StackPanel barTools = new() { Orientation = Orientation.Horizontal };
    readonly TextBlock barNote;
    readonly Button barNews;
    readonly Button barTimer, barUpdate, barMissed, barMore;
    readonly Border barLowText;
    readonly TextBlock clock = new() { FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
    readonly StackPanel barLow;
    readonly UniformGrid rail = new() { Columns = 1, Width = 24, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 12, 8), Visibility = Visibility.Collapsed };
    Panel into; // where new rows go
    readonly Dictionary<string, (bool want, DateTime until)> asked = new(); // Bluetooth devices that were told to connect or disconnect
    readonly DispatcherTimer noteGone = new() { Interval = TimeSpan.FromSeconds(4) };
    readonly ScrollViewer scroll;
    double workDip = 900, roof = 700, rest; // the monitor's usable height, how tall the list may get on it, and how far down the launcher's top edge is
    double listTall; // how tall the list is now
    double kept;     // how tall it was when you closed it, until you go on from there
    bool returning;  // setting all of that up again, which shouldn't be seen
    double held; // how tall the list is being kept while you type
    long typedAt;
    bool looking; // for files
    (string dev, int was, int now, Notice card)? trial; // a refresh rate that hasn't been kept yet
    string spoken = "";
    double fit; // how tall the launcher is, or is on its way to being
    readonly Ticker miniTitle;
    readonly Border listArea, footArea;
    readonly TranslateTransform footSlide = new();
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
    List<BtDevice>? devices, paired, own; // paired over Bluetooth, and on their own receiver; devices is both
    readonly HashSet<string> warned = [];
    readonly DispatcherTimer closedFor = new() { Interval = TimeSpan.FromSeconds(10) };
    readonly DispatcherTimer lookOut = new() { Interval = TimeSpan.FromMinutes(5) };
    List<int> rates = [];
    int rate;
    bool? hdr;
    int? brightness, wantedBrightness;
    DockPanel topRow = null!;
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
    bool updating, ready, quiet; // ready: the update is downloaded. quiet: looking for one by itself
    DateTime nextLook;

    public Launcher()
    {
        Title = "Winnow";
        Width = W;
        SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true; // needed for the opening fade; the rounded corners are drawn here too
        Ticker.Scrolls = cfg.Animate;
        if (cfg.Ways.Remove("OBS", out var obsWay)) cfg.Ways["Control OBS"] = obsWay; // it has a new name
        timers = new Timers(cfg);
        timers.Due += Due;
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
        back = Flat(Draw(Glyphs.Back, 16, "Text", 2.2), "Back", () => StepBack(), 30, 30);
        back.SetResourceReference(BackgroundProperty, "Sel");
        back.Margin = new Thickness(0, 0, 10, 0);
        DockPanel.SetDock(back, Dock.Left);
        DockPanel.SetDock(inside, Dock.Left);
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
        box.IsInactiveSelectionHighlightEnabled = true; // so what you cut or copy is still seen with the menu open
        box.ContextMenu = null; // Windows' own doesn't look like the rest
        box.PreviewMouseRightButtonUp += (_, e) => { e.Handled = true; Dispatcher.BeginInvoke(BoxMenu, DispatcherPriority.Input); };
        box.TextChanged += (_, _) =>
        {
            if (box.Text != "" && view is not (Rename or Switcher or Clipboards or AllApps or SaveScene or AddApp or Inside or AddLink or AddWord or Emojis or NotesPage or EditNote or GoneNotes or ShotsPage or RecordsPage or FolderPage or AiPage or HowPage or ToldPage or SaysPage or MePage or ChatsPage or AddSnip or SnipWord or CityPage or AllCommands or Headlines or AddFeed or Chat or ShortName or NameClip or EditClip or Options)) view = Home; // elsewhere, typing searches everything
            if (box.Text == "?" && view == Home) { Go(AllCommands); return; }
            notice = "";
            arrowed = false;
            settle.Stop();
            looking = false;
            kept = 0;
            Render(true);
            typedAt = Environment.TickCount64;
            if (Sifting) settle.Start();
            typing.Stop();
            if (Query != "") typing.Start();
        };
        // two rows: one under the search bar, with pinned apps on the left and what's playing on the right
        miniTitle = new Ticker(() => Text("", 13, "Mut")) { Eager = true };
        mini = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 0, 0, 0) };
        DockPanel.SetDock(mini, Dock.Right);
        dock = Lined(new DockPanel { Height = 56, Margin = new Thickness(12, 0, 9, 0), LastChildFill = false, Children = { mini, pinIcons } });
        barNote = Text("", 13, "Text");
        barNote.Margin = new Thickness(10, 0, 4, 0);
        barTimer = Flat(Text("", 13, "Text"), "Timer", () => { expanded = true; Render(true); }, double.NaN, 32);
        barUpdate = Flat(Draw(Glyphs.Down, 16, "Text", 2.2), "Update", () => { if (update is { } u && ready) InstallUpdate(u); else Go(Options); }, 32, 32);
        barNews = Flat(Text("", 13, "Text"), WhatsNew, () => Go(WhatsNew), double.NaN, 32);
        var lowText = Text("", 13, "Text");
        lowText.Margin = new Thickness(0, 0, 8, 0);
        lowText.TextWrapping = TextWrapping.NoWrap;
        barLowText = new Border { Child = lowText, ClipToBounds = true, Width = 0, Opacity = 0 };
        barLow = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent, Height = 36, Margin = new Thickness(6, 0, 0, 0), Children = { barLowText, new Border() } };
        BuildFresh();
        barMissed = Flat(Text("", 13, "Text"), "Missed messages", () => { expanded = true; Render(true); }, double.NaN, 32);
        barMore = Flat(Text("", 13, "Mut"), "More", BarMore, double.NaN, 32);
        barTimer.SetResourceReference(BackgroundProperty, "Sel");
        foreach (var e in new UIElement[] { barNews, barNote, barLow, barTimer, barMissed, barFresh, barUpdate, barMore }) barTools.Children.Add(e);
        DockPanel.SetDock(barTools, Dock.Right);
        noteGone.Tick += (_, _) => { noteGone.Stop(); if (BarOnly) { notice = ""; ShowBar(); } };
        BuildCorner();
        foreach (var e in new UIElement[] { corner, trayBox }) DockPanel.SetDock(e, Dock.Right);
        var top = topRow = new DockPanel { Height = 54, Margin = new Thickness(18, 0, 18, 0), Children = { back, inside, corner, barTools, trayBox, new Grid { Children = { hint, box } } } };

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
        foreach (var (name, glyph, run) in new (string, string, Action)[]
        {
            (Options, Glyphs.Gear, () => Go(Options)), ("Power", Glyphs.Power, () => PowerMenu(feet[1].button, PlacementMode.Top)),
            (AllCommands, Glyphs.Bulb, () => Go(AllCommands)), (AllApps, Glyphs.Tiles, () => Go(AllApps)), (Sound, Glyphs.Speaker, () => Go(Sound)), (Screen, Glyphs.Screen, () => Go(Screen)), (Devices, Glyphs.Devices, () => Go(Devices))
        }) feet = [.. feet, Foot(name, glyph, run)];
        feet[0].button.Margin = new Thickness(-7, 0, 0, 0);
        feet[^1].button.Margin = new Thickness(0, 0, 10, 0);
        var between = new Border { Width = 1, Height = 14, Margin = new Thickness(7, 0, 7, 0) };
        between.SetResourceReference(Border.BackgroundProperty, "Edge");
        DockPanel.SetDock(between, Dock.Left);
        keyHints = Text("", 12, "Mut");
        DockPanel.SetDock(keyHints, Dock.Right);
        wayOut = Text("", 12, "Mut");
        wayOut.Margin = new Thickness(0, 0, 18, 0);
        DockPanel.SetDock(wayOut, Dock.Left);
        status = Text("", 12, "Text");
        status.TextTrimming = TextTrimming.CharacterEllipsis;
        var footer = new DockPanel { Height = 36, Margin = new Thickness(18, 0, 18, 0) };
        foreach (var (f, i) in feet.Select((f, i) => (f, i))) { if (i == FirstPage) footer.Children.Add(between); footer.Children.Add(f.button); }
        feetLine = between;
        footer.Children.Add(wayOut);
        footer.Children.Add(keyHints);
        footer.Children.Add(status);

        scroll = new ScrollViewer { Content = list, Style = Res("Scroll"), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        // Its bar only shows while you scroll. A list that's filled again also moves, but nobody did that.
        scroll.ScrollChanged += (_, _) => { if (signsLeft.Count > 0 && view == Emojis && scroll.ScrollableHeight - scroll.VerticalOffset < 200 && scroll.ScrollableHeight > 0) MoreSigns(); };
        scroll.ScrollChanged += (_, _) => { if (shotsLeft.Count > 0 && OfShots && scroll.ScrollableHeight - scroll.VerticalOffset < 300 && scroll.ScrollableHeight > 0) MoreShots(); };
        scroll.ScrollChanged += (_, e) => { if (e.VerticalChange != 0 && e.ExtentHeightChange == 0 && e.ViewportHeightChange == 0 && open) ShowScroll(); };
        scrolled.Tick += (_, _) => { if (ScrollBarOf() is { IsMouseOver: true }) return; scrolled.Stop(); if (ScrollBarOf() is { } b) Ease(b, OpacityProperty, 0, 260); };
        into = list;
        sideLine.SetResourceReference(Border.BackgroundProperty, "Line");
        listArea = Lined(BuildBody());
        footArea = Lined(footer);
        footArea.RenderTransform = footSlide;
        shell = new Border { CornerRadius = new CornerRadius(Look.Outside), BorderThickness = new Thickness(1), Opacity = 0, RenderTransform = grow, RenderTransformOrigin = new Point(0.5, 0.5) };
        inner = new StackPanel { Children = { top, dock, listArea, footArea }, LayoutTransform = zoom, VerticalAlignment = VerticalAlignment.Top };
        var glow = new Grid { Children = { wash, lane, ghost, progress }, IsHitTestVisible = false };
        glow.SizeChanged += (_, e) =>
        {
            glow.Clip = new RectangleGeometry(new Rect(e.NewSize), Look.Outside - 1, Look.Outside - 1);
            wash.Height = Math.Max(118 * cfg.Zoom(), e.NewSize.Height * 0.86); // reaches further down a longer list
        };
        BuildMusic();
        shell.Child = new Grid { Children = { glow, inner, seek } };
        shell.SetResourceReference(Border.BackgroundProperty, "Bg");
        shell.SetResourceReference(Border.BorderBrushProperty, "Edge");
        shell.MouseEnter += (_, _) => Hover(true);
        shell.MouseWheel += (_, e) => { if (e.Delta < 0 && BarOnly && !Reorder.Busy) { e.Handled = true; expanded = true; Render(true); } }; // the same as Down
        shell.MouseLeave += (_, _) => Hover(false);
        stage.Children.Add(shell);
        stage.Children.Add(seekTip);
        BuildDropMark();
        BuildPeek();
        BuildMix();
        PreviewKeyUp += (_, e) => { if (e.Key is Key.LeftCtrl or Key.RightCtrl) ShowNumbers(false); };
        PreviewKeyUp += (_, e) => { if (e.Key == Key.Snapshot || e.SystemKey == Key.Snapshot) Bind(e); }; // that key only shows itself when it's let go
        Content = stage;
        ApplyLayout();

        // Pressing a menu's own button closes the menu first, and that same press shouldn't open it again.
        PreviewMouseDown += (_, _) => closedByPress = menuOpen || Environment.TickCount64 - menuClosed < 200 ? menuAt : null;
        PreviewKeyDown += (_, _) => closedByPress = null;
        PreviewKeyDown += OnKey;
        DataObject.AddPastingHandler(box, (_, e) =>
        {
            if (box.Text != "" || view != Home || e.DataObject.GetData(DataFormats.UnicodeText) is not string s) return;
            string whole = s;
            s = string.Join(" ", s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)); // the box would stop at the end of the first line
            if (!s.Contains(' ')) return;
            if (s.Length > 2000) s = s[..2000];
            e.CancelCommand();
            Take(s, whole);
            box.Text = s;
            box.CaretIndex = s.Length;
        });
        hold.Tick += (_, _) => { hold.Stop(); if (open && holding != null && ButtonDown) held500?.Invoke(); };
        Deactivated += (_, _) =>
        {
            if (open && card != null)
            {
                // The tour's own card isn't somewhere else. Windows only says a moment later who's in front now.
                Dispatcher.BeginInvoke(() =>
                {
                    if (!open || IsActive) return;
                    if (card != null && Native.GetForegroundWindow() == new System.Windows.Interop.WindowInteropHelper(card).Handle) { Native.Focus(hwnd); Keyboard.Focus(box); }
                    else if (!menuOpen && !carrying) { Dismiss(false); lostAt = ClosedAt; }
                }, DispatcherPriority.Input);
                return;
            }
            if (!menuOpen && open && !carrying) { Keep4Later(false); Dismiss(false); lostAt = ClosedAt; }
        };
        Closing += (_, e) => { e.Cancel = true; Keep4Later(true); Dismiss(false); }; // Alt+F4 only hides it
        tick.Tick += (_, _) => { link.RefreshMedia(); LookAtStats(); ReadLevels(); ShowProgress(); if (BarOnly || cfg.AsTaskbar) ShowBar(); if (view == Switcher || view == Home && !BarOnly && Query == "") LoadWindows(); Hear(); };
        typing.Tick += (_, _) => { typing.Stop(); FindFiles(); FindTabs(); FindBookmarks(); };
        settle.Tick += (_, _) => Settle();
        guard.Tick += (_, _) => Guard();
        dim.Tick += (_, _) =>
        {
            dim.Stop();
            if (wantedBrightness is { } v) { var m = monitor; InBackground(() => Display.Brightness(m, v), _ => { }); }
        };
        lookOut.Tick += (_, _) => { FollowSun(); ReadShots(); if (cfg.AsTaskbar && !lent) Taskbar.Remove(); KeepUpToDate(); if (cfg.BatteryAlerts && !open) LoadDevices(TimeSpan.FromMinutes(4)); };
        lookOut.Start();
        closedFor.Tick += (_, _) => { closedFor.Stop(); Translation.LetGo(); Emoji.Forget(); Stats.LetGo(); stat = null; if (Environment.TickCount64 - newsAt > 1_800_000) stories = null; GiveBack(); };
        closedFor.Start();
        link.Media += m => Dispatcher.BeginInvoke(() => ShowMedia(m));

        hwnd = new WindowInteropHelper(this) { Owner = backdrop.Owner }.EnsureHandle();
        HwndSource.FromHwnd(hwnd)!.AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool done) =>
        {
            if (msg == 0x47) FloatAbove(); // moved or resized
            Wants.Heard(msg, w, l);
            if (msg == 0x312)
            {
                Native.Send(Native.Key(WinKey.Unassigned, false), Native.Key(WinKey.Unassigned, true)); // or letting go of Alt would open that app's menu
                if ((int)w >= OwnKeys) { if ((int)w - OwnKeys < ownKeys.Count) PressOwn(ownKeys[(int)w - OwnKeys]); } else if ((int)w == 6) ExpandOverlay(); else if ((int)w == 5) OpenClips(); else if ((int)w == 4) UseSelected(); else Catch((Catch)((int)w - 1));
                done = true;
            }
            if (msg == 0x31D && cfg.KeepClips && Environment.TickCount64 > ownClip) TakeClip(4); // something was copied
            if (msg == Taskbar.Made && cfg.AsTaskbar && !lent) Taskbar.Remove(); // Explorer started again, with a new one
            return IntPtr.Zero;
        });
        ListenForCalls();
        GiveKeys();
        ListenForKeys();
        BuildTour();
        WatchClosing();
        Mind();
        MindBrain();
        MindOverlay();
        WatchDownloads();
        Motion.Soon(FollowSun, 3000);
        Motion.Soon(() => System.Threading.Tasks.Task.Run(Notes.Tidy), 20_000);
        if (cfg.KeepClips) Clips.AddClipboardFormatListener(hwnd);
        Clips.Start(cfg);
        Clips.Changed += () => { if (open) Refresh(view == Clipboards); };
        ListenForSnips();
        Native.SetWindowLongPtr(hwnd, -20, Native.GetWindowLongPtr(hwnd, -20) | 0x80); // keep it out of Alt+Tab
        if (cfg.AsTaskbar) Taskbar.Remove();
        ApplyTheme();
        Render(true);
        LoadApps();
        link.RefreshMedia();
    }

    string Query => view is Rename or Switcher or Clipboards or AllApps or SaveScene or AddApp or Inside or AddLink or AddWord or Emojis or NotesPage or EditNote or GoneNotes or ShotsPage or RecordsPage or FolderPage or AiPage or HowPage or ToldPage or SaysPage or MePage or ChatsPage or AddSnip or SnipWord or CityPage or AllCommands or Headlines or AddFeed or Chat or ShortName or NameClip or EditClip or Options ? "" : box.Text.Trim();
    string Filter => box.Text.Trim().ToLowerInvariant();

    /// Size, font and behavior that can change while it's running.
    void ApplyLayout()
    {
        zoom.ScaleX = zoom.ScaleY = cfg.Zoom();
        Width = W * cfg.Zoom();
        FontFamily = Look.Font;
        WinKey.InGames = cfg.InGames;
        StartMenu.On = cfg.TakeStart || cfg.AsTaskbar; // without a taskbar, Start only ever comes up by accident
        StartIcon.On = cfg.TakeStart && cfg.StartIcon && !cfg.AsTaskbar;
        if (open) { Place(); FloatAbove(); }
    }

    string NameOf(AudioDevice o) => cfg.OutputNames.GetValueOrDefault(o.Id) is { Length: > 0 } n ? n : o.Name;
    string IconOf(AudioDevice o) => cfg.OutputIcons.GetValueOrDefault(o.Id) ?? o.Icon;

    /// Opens out from the middle of the screen. Otherwise the search box stays where it is and the list opens below it.
    bool Middle => !cfg.OpensDown;
    bool Sifting => Query != "" || view == AllApps && Filter != "";

    readonly DispatcherTimer scrolled = new() { Interval = TimeSpan.FromMilliseconds(900) };
    ScrollBar? ScrollBarOf() => scroll.Template?.FindName("PART_VerticalScrollBar", scroll) as ScrollBar;
    void ShowScroll()
    {
        if (ScrollBarOf() is not { } b) return;
        if (!scrolled.IsEnabled) Ease(b, OpacityProperty, 1, 90);
        scrolled.Stop();
        scrolled.Start();
    }

    /// Sizes the launcher to what it's showing, inside a window that's already big enough, because resizing the window itself would stutter.
    void Fit()
    {
        TourSees();
        double was = fit;
        void Measure()
        {
            // A change inside only reaches the elements around it at the next layout, which is too late here.
            foreach (var deep in new UIElement[] { list, pinIcons, mini, barTools, trayBox })
                for (DependencyObject? e = deep; e != null && e != shell; e = VisualTreeHelper.GetParent(e)) (e as UIElement)?.InvalidateMeasure();
            inner.Measure(new Size(Width - 2, double.PositiveInfinity));
        }
        listArea.MinHeight = view == Options || detailArea.Visibility == Visibility.Visible ? Math.Min(SettingsTall, roof) + 1 : Math.Min(kept, scroll.MaxHeight + 1); // the same for every group, so the page holds still
        Measure();
        // Results come and go with every letter, so there's one size for them all until you pause. Then it closes up to what was found.
        double need = listArea.DesiredSize.Height;
        if (!Sifting) held = 0;
        else
        {
            held = Math.Max(need, Math.Min(held == 0 ? Query != "" ? SearchHeight : scroll.MaxHeight + 1 : held, scroll.MaxHeight + 1));
            listArea.MinHeight = held;
            Measure();
        }
        listTall = listArea.DesiredSize.Height;
        double tall = Math.Ceiling(inner.DesiredSize.Height + 2), room = Math.Max(200, Math.Floor(workDip - rest));
        if (Middle) // even numbers, so that both ends land on whole pixels
        {
            tall = 2 * Math.Ceiling(tall / 2);
            room = 2 * Math.Floor(Math.Min(workDip, Math.Max(BarStage * cfg.Zoom(), tall)) / 2);
        }
        fit = Math.Min(room, tall);
        var side = Middle ? VerticalAlignment.Center : VerticalAlignment.Top;
        bool other = stage.Height != room || shell.VerticalAlignment != side;
        shell.VerticalAlignment = side;
        stage.Height = room;
        if (!open || !IsVisible || returning || !cfg.Animate || was == 0 || other)
        {
            shell.BeginAnimation(HeightProperty, null);
            footSlide.BeginAnimation(TranslateTransform.YProperty, null);
            shell.Height = fit;
        }
        else if (fit != was)
        {
            double from = shell.ActualHeight;
            System.Windows.Media.Animation.DoubleAnimation Slide(double a, double b) => new(a, b, TimeSpan.FromMilliseconds(170)) { EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut } };
            shell.BeginAnimation(HeightProperty, Slide(from, fit));
            footSlide.BeginAnimation(TranslateTransform.YProperty, from > fit ? Slide((from - fit) / cfg.Zoom(), 0) : null); // closing up, the footer comes along with the edge
        }
        if (!open || !IsVisible) return;
        if (other) { UpdateLayout(); Place(); }
        if (fit == was && !other) return;
        backdrop.Resettle(FloatAbove, cfg.Animate);
    }

    /// You've stopped typing. If files are still being looked for, give them a moment first, or it would close up and open again.
    void Settle()
    {
        if (looking && Environment.TickCount64 - typedAt < 1000) return;
        settle.Stop();
        if (!open || !Sifting) return;
        if (held - rows.Sum(r => r.Box.ActualHeight + r.Box.Margin.Top) < 28) return; // full already, give or take a rounded pixel
        held = 1;
        Fit();
    }

    /// At rest: only the bar, until you type or press Down.
    bool BarOnly => !expanded && view == Home && box.Text == "";

    // ---------- opening and closing ----------
    public void Toggle() { var from = WinKey.From(); if (open) { Keep4Later(true); Dismiss(true); } else Open(from, true); }

    public bool IsOpen => open;
    public bool Is(IntPtr window) => window != 0 && window == hwnd;
    /// Whether the launcher is over any of this.
    public bool Covers(Native.Rc r) => open && backdrop.Panel is var p && r.L < p.R && r.R > p.L && r.T < p.B && r.B > p.T;
    public bool InFront => open && Native.GetForegroundWindow() == hwnd;
    long lostAt; // when it closed because something else came to the front
    public long ClosedAt { get; private set; } = -10_000;

    /// Under: the window to go back to, when it isn't simply the one in front.
    public void Open() => Open(IntPtr.Zero);
    /// Back: to what you were doing, when that was just now.
    public void Open(IntPtr under, bool back = false)
    {
        if (!open && cfg.Welcomed != true) { Hello(); return; }
        if (!open)
        {
            before = under != IntPtr.Zero ? under : Native.GetForegroundWindow();
            Wants.Seen(before);
            carrying = under == IntPtr.Zero && ButtonDown;
            WantsTab.Away();
            open = true;
            closedFor.Stop();
            lent = false;
            if (cfg.AsTaskbar) Taskbar.Remove(); // also after you asked to see it for a moment
            ApplyTheme();
            if (called) Render(true); else { ShowBar(); ReadLevels(); } // a countdown went on in the meantime
            called = false;
            ShowGlow(); // the icons and lines go by the theme too, and it may have changed since
            Place();
            double scrolledTo = 0;
            cameIn = "";
            if (back) { returning = true; try { scrolledTo = BackToIt(); } catch (Exception ex) { Log.Write("coming back", ex); view = Home; box.Text = ""; } returning = false; } else left = null; // before it shows, so that it's there at once
            returning = true; Fit(); returning = false; Place(); // this monitor may be shorter than the last
            monitor = Display.Monitor(hwnd);
            Ticker.Hz = Display.Rate(monitor);
            backdrop.Animate = cfg.Animate;
            link.Watch();
            LoadState();
            if (cfg.News > 0 && toastWatch == null) FollowToasts(false); // it may be allowed by now
            if (apps.Count == 0 || DateTime.Now - appsAt > TimeSpan.FromSeconds(20)) LoadApps();
            Show();
            tick.Start();
            (wasFront, away, openedAt) = (false, 0, Environment.TickCount64);
            PressedElsewhere(); // forget earlier clicks
            guard.Start();
            FloatAbove();
            bool animate = cfg.Animate;
            backdrop.Appear(animate);
            if (animate) Motion.Play(shell, grow); else Motion.Set(shell, grow, 1);
            KeepUpToDate();
            Hear();
            TourOpened();
            if (scrolledTo > 0) { UpdateLayout(); scroll.ScrollToVerticalOffset(scrolledTo); }
        }
        arriving = true;
        Dispatcher.BeginInvoke(() => arriving = false);
        Activate();
        Native.Focus(hwnd);
        box.Focus();
        Keyboard.Focus(box);
        Motion.Soon(() => Insist(4), 60);
    }

    /// Windows only lets whoever had the last key press come to the front, so press one that means nothing. Without the front, typing would go elsewhere.
    void Insist(int tries)
    {
        if (!open || InFront || menuOpen) return;
        Native.Send(Native.Key(WinKey.Unassigned, false), Native.Key(WinKey.Unassigned, true));
        Activate();
        Native.Focus(hwnd);
        box.Focus();
        if (tries > 0) Motion.Soon(() => Insist(tries - 1), 60);
    }

    readonly DispatcherTimer guard = new() { Interval = TimeSpan.FromMilliseconds(100) };
    bool wasFront;
    int away;
    long openedAt;

    /// Closes it once something else is in front. Normally Windows says so, but not when Winnow never got the front to begin with.
    void Guard()
    {
        if (!open) { guard.Stop(); return; }
        if (carrying)
        {
            if (ButtonDown) return;
            (carrying, away) = (false, 0);
            LetGo();
            PressedElsewhere(); // letting go isn't clicking somewhere else
            return;
        }
        var front = Native.GetForegroundWindow();
        Native.GetWindowThreadProcessId(front, out uint pid);
        if (front == 0 || pid == Environment.ProcessId) { wasFront |= pid == Environment.ProcessId; away = 0; return; }
        if (menuOpen || Reorder.Busy) return;
        bool gone = wasFront ? ++away > 2 : Environment.TickCount64 - openedAt is var since and > 400 && (since > 800 && front != before || PressedElsewhere()); // the click that opened it doesn't count
        if (!gone) return;
        Keep4Later(false);
        Dismiss(false);
        lostAt = ClosedAt;
    }

    bool PressedElsewhere()
    {
        bool pressed = ((Native.GetAsyncKeyState(1) | Native.GetAsyncKeyState(2)) & 0x8001) != 0; // down now, or since the last time it was asked
        return pressed && Native.GetCursorPos(out var p) && !Covers(new() { L = p.X, T = p.Y, R = p.X + 1, B = p.Y + 1 });
    }

    /// First open after starting; says so when an update has just been installed.
    public void Start(bool updated)
    {
        Open();
        // Another window can come to the front just then, like the one it was started from. That isn't you clicking away.
        long began = Environment.TickCount64;
        Motion.Soon(() => { if (!open && lostAt == ClosedAt && ClosedAt - began is >= 0 and < 700) Open(); }, 900);
        if (!updated) return;
        justUpdated = true; // stays there for this once
        Announce("Updated to " + Updates.Current);
        Refresh(true);
        Task.Delay(15000).ContinueWith(_ => Updates.CleanUp());
    }

    void FloatAbove() { if (!open || !IsVisible) return; backdrop.Follow(hwnd, screen, Config.Dim, fit, Middle); card?.Under(backdrop.Panel); }

    /// The list scrolls once it can't fit the screen. The two long histories scroll sooner, with half a row showing that there's more.
    /// The list's height while searching, whatever is found. Results come and go with every letter, and the window shouldn't.
    double SearchHeight => Math.Min(MaxRows * Config.RowHeight + 17 + (view == Home ? HeadsHeight : 0), roof + 1);
    const double HeadsHeight = 64; // the lines above what was found, and above where else to look

    /// No list gets taller than this, whatever is in it. The half row at the end says there's more.
    void CapList() => scroll.MaxHeight = Math.Min(roof, view == Options || Detailed ? SettingsTall - (columnNames.Visibility == Visibility.Visible ? 28 : 0) : 12.5 * Config.RowHeight + 8);

    void Place()
    {
        Native.GetCursorPos(out var p);
        var mon = cfg.OpensOn == 2 ? Native.MonitorFromPoint(new() { X = 0, Y = 0 }, 1) : cfg.OpensOn == 1 && before != IntPtr.Zero ? Display.Monitor(before) : Native.MonitorFromPoint(p, 2);
        var mi = new Native.MonitorInfo { size = Marshal.SizeOf<Native.MonitorInfo>() };
        Native.GetMonitorInfoW(mon, ref mi);
        screen = mi.monitor;
        double scale = 1;
        try { if (Native.GetDpiForMonitor(mon, 0, out uint d, out _) == 0) scale = d / 96.0; } catch { }
        int areaW = mi.work.R - mi.work.L, areaH = mi.work.B - mi.work.T;
        workDip = areaH / scale;
        int x = mi.work.L + (areaW - (int)(W * cfg.Zoom() * scale)) / 2;
        // Opening downwards, it's high enough to be in the middle of the screen once there are results.
        rest = Middle ? 16 : Math.Floor(Math.Max(8, (workDip - (MaxRows * Config.RowHeight + 17 + HeadsHeight + 94) * cfg.Zoom()) / 2));
        int y = mi.work.T + (int)(rest * scale);
        // Everything but the list: the search bar, the footer, and a little air around the edge.
        roof = Math.Max(120, (workDip - rest - (Middle ? 16 : 12)) / cfg.Zoom() - 94);
        CapList();
        if (Middle) y = mi.work.T + (areaH - (int)(stage.Height * scale)) / 2;
        Native.SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0, 0x15);
        Native.SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0, 0x15); // again, once that monitor's scaling applies
    }

    void Dismiss(bool giveFocusBack)
    {
        if (!open) return;
        Reorder.Cancel();
        LetHeldGo();
        ForgetUseful();
        if (told1 && update != null) { cfg.UpdateTold = update.Version.ToString(); cfg.Save(); }
        told1 = false;
        ShowNumbers(false);
        ShowTray(false, true);
        HidePeek();
        CloseLook();
        open = justUpdated = older = false;
        ClosedAt = Environment.TickCount64;
        closedFor.Stop(); closedFor.Start();
        bool found = Query.Length > 1;
        if (view == Home) KeepMissed();
        link.Watched = false;
        Motion.Set(shell, grow, 0);
        backdrop.Clear();
        tick.Stop();
        typing.Stop();
        view = Home;
        watchingShots = false;
        shotsLeft.Clear();
        shotSmall.Clear();
        guest = null;
        expanded = false;
        footOver = footFrom = -1;
        notice = "";
        box.Text = "";
        Render(true);
        UpdateLayout();
        TourClosed(found);
        StillUpdating();
        StillGetting();
        if (giveFocusBack) Native.GoBack(before);
        Motion.Soon(() => { if (!open) Hide(); }); // once the clear frame is on screen
    }

    /// What searching and drawing left behind goes back to Windows, once you're done with it. Not in a full-screen game: it's a hiccup of a few milliseconds.
    static void GiveBack()
    {
        if (WinKey.GameIsFullScreen()) return;
        Task.Run(() => { GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, true, true); Native.SpareMemory(); });
    }

    void TakeClip(int tries)
    {
        if (!Clips.Take() && tries > 0) Motion.Soon(() => TakeClip(tries - 1), 80);
    }

    /// Puts it back on the clipboard and pastes it where you were.
    void Paste(string text)
    {
        if (Copy(text)) PasteNow();
    }

    void PasteNow()
    {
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
            if (h != IntPtr.Zero)
            {
                OpenWindows.Focus(h);
                Dismiss(false);
                var (fox, other) = (cfg.FoxTabs, cfg.FindTabs);
                InBackground(() =>
                {
                    // It may be in another tab than the one that's showing.
                    if (OpenWindows.All().FirstOrDefault(w => w.Handle == h) is { } w && Others.Browser(w) && !w.Title.Contains(m.Title, StringComparison.OrdinalIgnoreCase)
                        && Others.Playing(Others.Tabs([w], fox, other), m.Title, m.Artist) is { } tab) Others.Go(tab);
                    return true;
                }, _ => { });
                return;
            }
            // No window, like Spotify closed to the tray: open the app itself.
            string exe = System.IO.Path.GetFileNameWithoutExtension(m.Source);
            var app = known.FirstOrDefault(a => a.Id.Equals(m.Source, StringComparison.OrdinalIgnoreCase)) ?? known.FirstOrDefault(a => a.Name.Equals(exe, StringComparison.OrdinalIgnoreCase));
            if (app != null && Shell.Open(app.Path)) Dismiss(false);
            else Say("Couldn't tell which app is playing");
        });
    }

    readonly Dictionary<string, string> up = []; // pages can be reached from settings or by themselves, and go back to where you were
    bool goingBack;

    void Go(string to)
    {
        if (IsGroup(to)) (group, to) = (to, Options); // the groups are all on one page
        if (to == Home) cameIn = ""; else if (arriving) cameIn = to;
        if (view == Home && to != Home && !returning) (searched, searchedOn, searchedTall) = (box.Text == "?" ? "" : box.Text, selected < rows.Count ? rows[selected].Item.Key : "", listTall);
        if (!goingBack && to != view) { if ((InSettings || view is Links or AllCommands or Headlines or Chat or AiPage or HowPage or ToldPage or ChatsPage) && to is not (Options or Home or Inside)) up[to] = view; else up.Remove(to); }
        view = to;
        (kept, shotsDown) = (0, 0);
        expanded = wasList; // back to where you came from, the bar or the list
        notice = "";
        if (box.Text != "") { box.Text = ""; view = to; }
        Render(true);
        LoadState();
        if (to == BackupPage) toRestore = null;
        if (to == CityPage && !hereSays.StartsWith("Finding")) hereSays = "";
        watchingShots = to == ShotsPage;
        if (OfShots) LoadShots(); else { shotSmall.Clear(); picked.Clear(); }
        if (to == CleanUp) { (inBin, inTemp) = (null, null); Weigh(); }
        box.Focus();
    }

    void GoBack()
    {
        string from = view;
        if (view == AddApp) { BackToDraft(); return; }
        if (view == Inside) { LeaveGuest(); return; }
        if (view == FolderPage) { LeaveFolder(); return; }
        string to = up.TryGetValue(view, out var above) ? above : view switch { AddLink => Links, AddWord => AddLink, AddSnip or SnipWord => Snips, EditNote or GoneNotes => NotesPage, MePage => HowPage, ToldPage or ChatsPage => Chat, NameClip or EditClip => Clipboards, SaveScene => Scenes, AddFeed => Sources, Sources or OverlayPage or BrainPage => ExtensionsPage, ExtensionsPage => Options, Rates => Screen, Rename or PickIcon or Hidden => Sound, ShortName => AllCommands, _ => Home };
        up.Remove(view);
        goingBack = true;
        Go(to);
        goingBack = false;
        if (from is Rename or PickIcon) from = editing?.Id ?? "";
        if (from == AboutPage && about != null) { box.Text = cameWith; box.CaretIndex = cameWith.Length; from = "can:" + about.Title; }
        int i = rows.FindIndex(r => r.Item.Key == from);
        if (i < 0 && footFrom >= 0 && feet[footFrom].name == from && view == Home && !BarOnly) { FootPick(footFrom); return; }
        if (i >= 0) Pick(i);
    }

    // ---------- one step back ----------
    string cameIn = "";                       // the page it opened on by itself, like with a shortcut
    bool arriving;                            // opened just now, and nothing has been pressed yet
    string searched = "", searchedOn = "";    // what was typed when you left the search for a page, and the row
    double searchedTall;

    /// There's nothing before this page to go back to.
    bool Outermost => view == cameIn && view != Home && guest?.Up == null;

    /// Each press undoes one thing: what's typed, then the page, then the list. At the bar, or the page it opened on, it closes.
    void Escape()
    {
        if (view is Rename or SaveScene) GoBack();
        else if (picked.Count > 0) ClearPicks();
        else if (box.Text != "") box.Text = "";
        else if (view != Home && !Outermost) StepBack();
        else if (view == Home && !BarOnly) { expanded = false; Render(true); }
        else Dismiss(true);
    }

    /// To the page before, and from there to what you'd searched for.
    void StepBack()
    {
        if (view == Chat) replyTo = "";
        string from = view;
        GoBack();
        if (view != Home || from == Home || searched == "") return;
        if (box.Text == "")
        {
            box.Text = searched;
            box.CaretIndex = box.Text.Length;
            if (rows.FindIndex(r => r.Item.Key == searchedOn) is > 0 and var at) Pick(at);
        }
        if (box.Text != searched) return;
        settle.Stop(); // as tall as it was, instead of opening out and closing up again
        held = kept = searchedTall;
        Fit();
    }

    // ---------- keyboard ----------
    void OnKey(object sender, KeyEventArgs e)
    {
        if (Bind(e)) return;
        if (LookKey(e)) { e.Handled = true; return; }
        bool ctrl = Keyboard.Modifiers == ModifierKeys.Control;
        if (e.Key is Key.LeftCtrl or Key.RightCtrl) { if (!e.IsRepeat) ShowNumbers(true); return; }
        var cur = foot < 0 && selected < rows.Count ? rows[selected] : null;
        bool handled = true;
        if (e.Key == Key.Escape && (Reorder.Cancel() || LetHeldGo())) { }
        else if (PickKey(e)) { }
        else if (e.Key == Key.Escape && peekOn == MixPeek) HidePeek();
        else if (ctrl && e.Key is Key.Up or Key.Down && cur?.Item.Sorted == true)
        {
            int at = rows.Where(r => r.Item.Sorted).ToList().IndexOf(cur);
            MoveSorted(at, at + (e.Key == Key.Down ? 1 : -1));
        }
        else if (ctrl && e.Key is Key.Up or Key.Down && cur?.Item.Pinned == true && view is not (Clipboards or NotesPage))
        {
            int at = rows.Where(r => r.Item.Pinned).ToList().IndexOf(cur), to = at + (e.Key == Key.Down ? 1 : -1);
            moved = true;
            MoveTrayPin(at, to);
        }
        else if (e.Key == Key.Escape && trayOpen) ShowTray(false);
        else if (ctrl && e.Key is Key.Up or Key.Down && cur?.Item.AppId is { } pin && Query == "" && view == Home) MovePin(pin, e.Key == Key.Down ? 1 : -1);
        else if (e.Key == Key.Escape)
        {
            if (!e.IsRepeat) Escape(); // held down, it shouldn't run all the way out
        }
        else if (e.Key == Key.Back && e.IsRepeat && box.Text == "") { } // held down to clear the box, which shouldn't go on to leave the page
        else if (view == FolderPage && box.Text == "" && e.Key == Key.Back || view == FolderPage && e.Key == Key.Tab && Keyboard.Modifiers == ModifierKeys.Shift) WalkOut();
        else if (e.Key == Key.Tab && Keyboard.Modifiers == ModifierKeys.None && cur?.Item is { Folder: true, FilePath: { } inside }) WalkInto(inside);
        else if (e.Key == Key.Space && arrowed && Keyboard.Modifiers == ModifierKeys.None && cur?.Item.FilePath is { } seen) ShowLook(seen);
        else if (e.Key == Key.Back && box.Text == "" && view is not (Home or Rename or SaveScene)) StepBack();
        else if (e.Key == Key.Back && BarOnly is false && view == Home && Query == "") { expanded = false; Render(true); }
        else if (e.Key == Key.Down && BarOnly) { expanded = true; Render(true); }
        else if (foot < 0 && e.Key is Key.Left or Key.Right && Keyboard.Modifiers == ModifierKeys.None && box.Text == "" && cur?.Item.Fold is { } opened) { if (opened != (e.Key == Key.Right)) cur.Item.Run!(); }
        else if (foot >= 0 && e.Key is Key.Left or Key.Right) FootPick((foot + (e.Key == Key.Right ? 1 : feet.Length - 1)) % feet.Length);
        else if (foot >= 0 && e.Key == Key.Enter) { if (!e.IsRepeat) { footFrom = foot; feet[foot].run(); } }
        else if (foot >= 0 && e.Key is Key.Down or Key.Up) { if (rows.Count > 0) Pick(e.Key == Key.Down ? 0 : rows.Count - 1); }
        else if (view == Home && Query == "" && !BarOnly && (rows.Count == 0 && e.Key is Key.Down or Key.Up || e.Key == Key.Down && selected == rows.Count - 1 || e.Key == Key.Up && selected == 0)) FootPick(FirstPage);
        else if (ctrl && e.Key is Key.Left or Key.Right && cur is { Item: { Cell: true, AppId: { } side } }) MovePin(side, e.Key == Key.Right ? 1 : -1);
        else if (e.Key is Key.Left or Key.Right && Keyboard.Modifiers == ModifierKeys.None && cur?.Item.Cell == true)
        {
            int next = selected + (e.Key == Key.Right ? 1 : -1);
            if (next >= 0 && next < rows.Count && rows[next].Item.Cell) Pick(next);
        }
        else if (e.Key == Key.Right && Keyboard.Modifiers == ModifierKeys.None && HasDetails && box.CaretIndex == box.Text.Length && box.SelectionLength == 0 && (cur?.Item.ClipOf ?? cur?.Item.NoteOf ?? (object?)cur?.Item.FilePath) != null) FlipDetails();
        else if (e.Key is Key.PageDown or Key.PageUp && rows.Count > 0 && !BarOnly) Pick(Math.Clamp(selected + (e.Key == Key.PageDown ? 8 : -8), 0, rows.Count - 1));
        else if (e.Key is Key.Down or Key.Up && ManyLines && box.LineCount > 1 && !(e.Key == Key.Down && box.GetLineIndexFromCharacterIndex(box.CaretIndex) == box.LineCount - 1)) handled = false;
        else if (e.Key is Key.Down or Key.Up && rows.Count > 0) Step(e.Key == Key.Down ? 1 : -1);
        else if (e.Key is Key.Left or Key.Right && cur?.Item.Options.Length > 1) // even with something typed: these rows are all about the value
        {
            var (i, n) = (cur.Item, cur.Item.Options.Length);
            i.Take!((i.At + (e.Key == Key.Right ? 1 : n - 1)) % n);
        }
        else if (e.Key is Key.Left or Key.Right && Query != "" && cur?.Slider != null) cur.Slider.Value = Math.Clamp(cur.Slider.Value + (e.Key == Key.Right ? 5 : -5), 0, 100);
        else if (e.Key is Key.Left or Key.Right && box.Text == "" && cur != null && (cur.Item.IsMedia || cur.Slider != null))
        {
            bool right = e.Key == Key.Right;
            if (cur.Slider != null) cur.Slider.Value = Math.Clamp(cur.Slider.Value + (right ? 5 : -5), 0, 100);
            else if (e.IsRepeat) { }
            else if (right) link.Next();
            else link.Previous();
        }
        else if (e.Key == Key.Tab && Keyboard.Modifiers == ModifierKeys.None && view == Inside && guest?.Of?.Title == "Calculate" && cur?.Item.Key == "calc") { Worked(box.Text.Trim(), cur.Item.Title); box.Text = cur.Item.Title.Replace(",", ""); box.CaretIndex = box.Text.Length; }
        else if (e.Key == Key.Tab && Keyboard.Modifiers == ModifierKeys.None && cur?.Item is { Sides: not null } two && Turned(two) is { } turned) { box.Text = turned; box.CaretIndex = turned.Length; }
        else if (e.Key == Key.Tab && Keyboard.Modifiers == ModifierKeys.None && cur?.Item.CanOf is { Ask: "" } && cur.Item.Run != null && cur.Item.Opens) Run(cur.Item);
        else if (e.Key == Key.System && e.SystemKey is >= Key.D1 and <= Key.D4 && Keyboard.Modifiers == ModifierKeys.Alt && view == Chat) Adjust(e.SystemKey - Key.D1);
        else if (e.Key == Key.System && e.SystemKey is Key.Up or Key.Down && Keyboard.Modifiers == ModifierKeys.Alt) Recall(e.SystemKey == Key.Up ? 1 : -1);
        else if (e.Key == Key.Tab && Keyboard.Modifiers == ModifierKeys.None && view is Home or AllCommands && !BarOnly && GuestOf(cur?.Item) is { } g) EnterGuest(g);
        else if (e.Key == Key.Right && view == Home && box.Text == "" && !BarOnly && GuestOf(cur?.Item) is { } pinned) EnterGuest(pinned);
        else if (e.Key == Key.Tab && OfShots) OtherShots();
        else if (e.Key == Key.Tab && view == Options) NextGroup((Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? -1 : 1);
        else if (e.Key == Key.Tab) { } // it only ever goes inside an app
        else if (e.Key == Key.Space && box.Text == "" && cur != null && cur.Item.IsMedia) { if (!e.IsRepeat) link.PlayPause(); }
        else if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Shift && NewLine()) { }
        else if (e.Key == Key.Enter && ctrl && cur != null && Second(cur.Item) is { } second) { if (!e.IsRepeat) { Typed(box.Text.Trim()); if (cur.Item.Key == "calc") Worked(box.Text.Trim(), cur.Item.Title); if (second.run()) { if (Browsed(cur.Item)) Leave(false); else Dismiss(false); } } }
        else if (e.Key == Key.Enter && cur != null) { if (!e.IsRepeat) Run(cur.Item, Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift)); }
        else if (ctrl && e.Key == Key.Z && BringBack()) { }
        else if (e.Key == Key.T && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift)) { if (!e.IsRepeat) { if (Lately.Latest().FirstOrDefault() is { } shut) { if (Reopen(shut)) Dismiss(false); } else Say("Nothing to reopen yet"); } }
        else if (ctrl && e.Key == Key.K && cur != null) ItemMenu(cur.Box, cur.Item);
        else if (ctrl && e.Key == Key.P && cur != null) { if (!e.IsRepeat) { if (cur.Item.TogglePin is { } toggle) toggle(); else FlipPin(cur.Item); } }
        else if (ctrl && e.Key is >= Key.D1 and <= Key.D9)
        {
            int n = e.Key - Key.D1;
            var row = Slots();
            if (n < row.Count) Run(SlotItem(row[n]));
        }
        else handled = false;
        if (e.Key is Key.Up or Key.Down || OfShots && e.Key is Key.Left or Key.Right) arrowed = true;
        e.Handled = handled;
    }

    void Pick(int i, bool byMouse = false) { moved = true; Select(i, byMouse); }

    void Select(int i, bool byMouse = false)
    {
        if (awaitingConfirm != null)
        {
            if (i < rows.Count && rows[i].Item == awaitingConfirm) return;
            foreach (var r in rows) if (r.Item == awaitingConfirm) r.Title.Text = r.Item.Title;
            awaitingConfirm = null;
        }
        selected = rows.Count == 0 ? 0 : Math.Clamp(i, 0, rows.Count - 1);
        foot = -1;
        ShowFoot();
        for (int n = 0; n < rows.Count; n++)
        {
            rows[n].Mark.Visibility = n == selected ? Visibility.Visible : Visibility.Hidden;
            if (rows[n].Item.Key.StartsWith("theme:") && Array.IndexOf(Themes, rows[n].Item.Key[6..]) is >= 0 and var look)
            {
                if (themeRings[look] is { } ring) { ring.SetResourceReference(Border.BorderBrushProperty, n == selected ? "Text" : "Edge"); ring.BorderThickness = new Thickness(n == selected ? 2 : 1); ring.Padding = new Thickness(n == selected ? 1 : 2); }
                rows[n].Box.Background = Brushes.Transparent;
            }
            else if (n == selected) rows[n].Box.SetResourceReference(Border.BackgroundProperty, "Pick");
            else rows[n].Box.Background = Brushes.Transparent;
            Look.Picked(rows[n].Box, n == selected && !rows[n].Item.Key.StartsWith("theme:"));
            if (rows[n].Pin is { } pin) pin.Opacity = rows[n].Item.Pinned ? 0.85 : n == selected ? 0.7 : 0;
        }
        if (rows.Count > 0 && !byMouse) // a half-hidden row under the mouse shouldn't jump
        {
            if (selected == 0) scroll.ScrollToTop(); else if (selected == rows.Count - 1) scroll.ScrollToBottom(); else rows[selected].Box.BringIntoView();
        }
        ShowDetails();
        string more = saying != "" && saidOn != view + saying ? saying + ". " : "";
        saidOn = view + saying;
        if (open && (rows.Count > 0 || more != "")) Announce(more + (rows.Count > 0 ? rows[selected].Spoken : ""));
        ShowHints();
    }

    // The icons at the bottom left. Past the last row, the arrow keys go there too.
    (string name, Button button, Action run)[] feet = [];
    readonly Border feetLine;
    const int FirstPage = 2; // after settings and power
    int foot = -1, footOver = -1, footFrom = -1; // the one selected with the keys, the one under the mouse, and the one last opened with the keys

    (string, Button, Action) Foot(string name, string glyph, Action run)
    {
        int i = feet.Length;
        var b = Flat(Draw(glyph, 15, "Mut"), name, run, 30, 28);
        b.MouseEnter += (_, _) => { footOver = i; ShowHints(); };
        b.MouseLeave += (_, _) => { if (footOver == i) footOver = -1; ShowHints(); };
        DockPanel.SetDock(b, Dock.Left);
        return (name, b, run);
    }

    void FootPick(int i)
    {
        Select(selected, true);
        moved = true;
        if (selected < rows.Count)
        {
            rows[selected].Mark.Visibility = Visibility.Hidden;
            rows[selected].Box.Background = Brushes.Transparent;
        }
        scroll.ScrollToBottom();
        foot = i;
        ShowFoot();
        Announce(feet[i].name);
        ShowHints();
    }

    void ShowFoot()
    {
        for (int i = 0; i < feet.Length; i++)
            if (i == foot) feet[i].button.SetResourceReference(BackgroundProperty, "Pick");
            else feet[i].button.Background = Brushes.Transparent;
    }

    /// Tells a screen reader what's selected. Focus itself stays in the search box, so nothing else would.
    void Announce(string what)
    {
        if (what == spoken) return;
        spoken = what;
        if (!AutomationPeer.ListenerExists(AutomationEvents.Notification)) return;
        (UIElementAutomationPeer.FromElement(box) ?? UIElementAutomationPeer.CreatePeerForElement(box))?.RaiseNotificationEvent(AutomationNotificationKind.Other, AutomationNotificationProcessing.MostRecent, what, "winnow-selected");
    }

    void ShowHints()
    {
        keyHints.Inlines.Clear();
        wayOut.Inlines.Clear();
        // The icons are for the main list. A page has the way out there instead, and all the room for its own keys.
        bool main = view == Home;
        foreach (var f in feet) f.button.Visibility = main ? Visibility.Visible : Visibility.Collapsed;
        feetLine.Visibility = main ? Visibility.Visible : Visibility.Collapsed;
        wayOut.Visibility = main ? Visibility.Collapsed : Visibility.Visible;
        if (!main) (foot, footOver) = (-1, -1);
        if (!main) Put(wayOut, binding != "" ? "Cancel" : picked.Count > 0 || box.Text != "" && !Writing ? "Clear" : Outermost ? "Close" : "Back", "Esc");
        int named = footOver >= 0 ? footOver : foot; // the icons at the bottom say what they are over here
        if (named >= 0)
        {
            Add(feet[named].name, footOver < 0 ? "Enter" : "");
            return;
        }
        Hints(Add);
        // Only as much as fits beside the icons. What Enter does is last, and always stays.
        keyHints.Measure(new Size(double.PositiveInfinity, 40));
        while (keyHints.DesiredSize.Width > W - (main ? 300 : 130) && keyHints.Inlines.Count > 5) { for (int i = 0; i < 3; i++) keyHints.Inlines.Remove(keyHints.Inlines.FirstInline); keyHints.InvalidateMeasure(); keyHints.Measure(new Size(double.PositiveInfinity, 40)); }
        if (status.Text != "") while (keyHints.Inlines.Count > 5) keyHints.Inlines.Remove(keyHints.Inlines.FirstInline); // the last two leave room for a message

        void Add(string what, string key) => Put(keyHints, what, key);

        static void Put(TextBlock at, string what, string key)
        {
            if (at.Inlines.Count > 0) at.Inlines.Add("      ");
            at.Inlines.Add(what + (key == "" ? "" : "  "));
            var k = new System.Windows.Documents.Run(key);
            k.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Text");
            at.Inlines.Add(k);
        }
    }

    void Hints(Action<string, string> Add)
    {
        var cur = selected < rows.Count ? rows[selected].Item : null;
        if (binding != "")
        {
            Add("No shortcut", "Backspace");
            if (view == Home) Add("Cancel", "Esc");
            return;
        }
        if (cur?.Cell == true)
        {
            if (OfShots && picked.Count > 0)
            {
                Add(picked.Count + " selected", "");
                Add("Copy " + picked.Count, "Enter");
                return;
            }
            if (view == Options) Add("Next group", "Tab");
            Add(cur.Title.Length > 40 ? cur.Title[..38].TrimEnd() + "…" : cur.Title, "");
            if (OfShots) { Add("Select", "Ctrl Space"); Add(view == ShotsPage ? RecordsPage : ShotsPage, "Tab"); }
            if (Second(cur) is { } also) Add(also.verb, "Ctrl Enter");
            Add(cur.Verb, "Enter");
            return;
        }
        if (view == Options) Add("Next group", "Tab");
        if (view is NotesPage or EditNote or SaysPage or MePage && cur is { Verb: "Save" }) Add("New line", "Shift Enter");
        if (cur == null) return;
        var into = view is Home or AllCommands ? GuestOf(cur) : null;
        if (cur.Sides != null && Turned(cur) != null) Add("Swap", "Tab");
        if (cur.Sorted) Add("Move", "Ctrl Up or Down");
        if (cur.TogglePin != null) Add(cur.Key.StartsWith("tray:") ? cur.Pinned ? "Hide from the clock" : "Keep by the clock" : cur.Pinned ? "Unpin" : "Pin", "Ctrl P");
        if (!(cur.Sorted && cur.TogglePin != null) && (cur.More != null || cur.AppId != null || cur.FilePath != null || cur.OutputId != null || cur.VolumePath != null || cur.SceneOf != null)) Add("More", "Ctrl K");
        if (cur.Options.Length > 1) Add("Change", "Left or Right");
        if (into != null) Add(into.Tab, "Tab");
        if (view == Inside && guest?.Of?.Title == "Calculate" && cur.Key == "calc") Add("Go on with it", "Tab");
        if (Second(cur) is { } second) Add(second.verb, "Ctrl Enter");
        if (HasDetails && (cur.ClipOf ?? cur.NoteOf ?? (object?)cur.FilePath) != null) Add(cfg.Details ? "Hide details" : "Details", "Right");
        if (cur is { Folder: true, FilePath: not null }) Add("Look inside", "Tab"); else if (arrowed && cur.FilePath != null) Add("Preview", "Space");
        if (cur.IsMedia) { Add("Skip", "Left or Right"); Add(media?.Playing == true ? "Pause" : "Play", "Space"); }
        if (cur.Level != null) { Add("Adjust", "Left or Right"); if (cur.Run != null) Add(cur.Verb, "Enter"); }
        else if (cur.Run != null) Add(cur.Verb, "Enter");
    }

    void Run(Item item, bool admin = false)
    {
        if (item.Run == null) return;
        if (item.Confirm != null && awaitingConfirm != item)
        {
            awaitingConfirm = item;
            foreach (var r in rows) if (r.Item == item) r.Title.Text = item.Confirm;
            Announce(item.Confirm);
            return;
        }
        if (Query != "" && item.Learn != null) { cfg.Learn(Query.ToLowerInvariant(), item.Learn); cfg.Save(); }
        string said = Query;
        if (view is Home or Inside) Typed(view == Inside && guest?.Of is { Ask: not "" } ? "" : box.Text.Trim());
        actedAt = Environment.TickCount64;
        if (item.Key == "calc") Worked(box.Text.Trim(), item.Title);
        var (back, had) = (item.Back?.Invoke(), cfg.Timers.ToList());
        if (item.AppId != null && item.CanOf == null && !IsThing(item.AppId))
        {
            Count(item.AppId);
            Keep(item, said, back, had);
            if (!(admin ? Shell.Open(item.IconPath!, true) : item.Run())) { Say($"Couldn\'t open {item.Title}. It may have been moved or removed"); return; }
            Dismiss(false);
        }
        else
        {
            bool close = item.Run();
            Keep(item, said, back, had);
            if (close) { if (Browsed(item)) Leave(false); else Dismiss(false); }
        }
    }

    void Count(string app) { cfg.Count(app); cfg.Save(); }

    void Say(string s)
    {
        notice = s;
        status.Text = s;
        ShowHints();
        Announce(s);
        if (BarOnly) ShowBar();
    }

    /// The bar has no footer, so messages, the next timer and updates sit in the search bar.
    void ShowBar()
    {
        bool on = BarOnly;
        ShowCorner();
        barTools.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (!on) { noteGone.Stop(); Hover(shell.IsMouseOver); return; }
        string line = notice;
        if (notice != "" && barNote.Text != notice) { noteGone.Stop(); noteGone.Start(); }
        barNote.Text = line;
        barNote.Visibility = line != "" ? Visibility.Visible : Visibility.Collapsed;
        barNews.Visibility = justUpdated && line == "" ? Visibility.Visible : Visibility.Collapsed;
        if (justUpdated) ((TextBlock)barNews.Content).Text = $"  See what's new in {Updates.Current}  ";
        var next = Coming().FirstOrDefault();
        barTimer.Visibility = next != null && line == "" ? Visibility.Visible : Visibility.Collapsed;
        if (next != null) ((TextBlock)barTimer.Content).Text = $"  {(next.Name == "" ? "Timer" : next.Name.Length > 18 ? next.Name[..18] + "…" : next.Name)}  {next.Left()}  ";
        barLow.Visibility = LowBattery is { } low && line == "" ? Visibility.Visible : Visibility.Collapsed;
        if (LowBattery is { } d)
        {
            var drawn = Draw(DeviceGlyph(d), 17, "Low");
            drawn.Margin = new Thickness(0, 0, 7, 0);
            barLow.Children.RemoveAt(1);
            barLow.Children.Add(drawn);
            ((TextBlock)barLowText.Child).Text = LowText(d);
            AutomationProperties.SetName(barLow, LowText(d));
        }
        AutomationProperties.SetName(barTimer, next is { Name: not "" } ? next.Name : "Timer");
        ShowLow();
        barFresh.Visibility = freshPath != "" && line == "" ? Visibility.Visible : Visibility.Collapsed;
        freshSeen |= open && barFresh.Visibility == Visibility.Visible;
        ShowUpdate();
        OnlyOne();
        // Next to nothing, it shouldn't take room: the arrow belongs right beside the tray's icons.
        bool any = barTools.Children.OfType<UIElement>().Any(e => e.Visibility == Visibility.Visible);
        barTools.Margin = new Thickness(any ? 8 : 0, 0, corner.Visibility != Visibility.Visible ? -8 : any ? 4 : 0, 0);
        Hover(shell.IsMouseOver);
    }

    /// The connected device that needs charging the most, if any does.
    BtDevice? LowBattery => devices?.Where(d => d.Connected && !d.Charging && d.Battery <= 15).MinBy(d => d.Battery);
    static string LowText(BtDevice d) => $"{(d.Name.Length > 24 ? d.Name[..24].TrimEnd() + "…" : d.Name)}, {d.Battery}% left";

    static string DeviceGlyph(BtDevice d)
    {
        string name = d.Name + " " + d.Kind;
        bool Says(string words) => Regex.IsMatch(name, words, RegexOptions.IgnoreCase);
        return Says("mouse") ? Glyphs.Mouse : Says("keyboard") ? Glyphs.Keys : Says("controller|gamepad|dualsense|dualshock|xbox|joy-con|8bitdo") ? Glyphs.Pad : Says("head|bud|airpods|arctis|WH-|WF-|QuietComfort|\\bQC") ? Glyphs.Output : Says("speaker|soundcore|boom|JBL|flip|charge") ? Glyphs.Speaker : Glyphs.Bluetooth;
    }

    void Hover(bool over)
    {
        bool tools = shell.IsMouseOver || trayOpen; // at rest there's only search, the time, your apps and the music
        trayArrow.Opacity = tools ? 1 : 0;
        trayArrow.IsHitTestVisible = tools;
    }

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
        var mineToo = cfg.AppFolders.ToList();
        InBackground(() =>
        {
            var all = Shell.Apps();
            all.AddRange(Shell.AppsIn(mineToo).Where(f => all.All(a => !a.Name.Equals(f.Name, StringComparison.OrdinalIgnoreCase))).DistinctBy(f => f.Name).ToList());
            // Games with a Start menu shortcut are in the list already.
            all.AddRange(Steam.Games().Where(g => all.All(a => a.Id != g.Id && !a.Name.Equals(g.Name, StringComparison.OrdinalIgnoreCase))).ToList());
            return (all, icons.DropOld());
        }, got =>
        {
            var (found, newIcons) = got;
            if (found.Count == 0 || (found.SequenceEqual(apps) && !newIcons)) return;
            apps = found;
            trayWords.Clear(); // they go by these names
            if (cfg.Pins == null) { cfg.Pins = FirstPins(); cfg.Save(); }
            foreach (var a in Pinned()) if (a.Path != "" && icons.Cached(a.Path) == null) icons.Load(a.Path, a.Name, _ => { });
            Refresh(view is Home or AllApps);
        });
    }

    /// Current sound, display and Bluetooth state, for the page being shown.
    void LoadState()
    {
        LoadWindows();
        var mon = monitor;
        if (view is Home or Sound or Scenes) InBackground(() => (Audio.Outputs(), view == Sound ? Audio.AppVolumes() : volumes), r =>
        {
            bool same = r.Item1.SequenceEqual(outputs) && r.Item2.Select(v => v.Path).SequenceEqual(volumes.Select(v => v.Path));
            (outputs, volumes) = r;
            if (!same) Refresh(view is Home or Sound or Scenes);
        });
        if (view is Home or Screen or Rates or Scenes) InBackground(() => (Display.Rate(mon), Display.Rates(mon), Display.HdrOn(mon)), r =>
        {
            bool same = r.Item1 == rate && r.Item3 == hdr && r.Item2.SequenceEqual(rates);
            (rate, rates, hdr) = r;
            if (!same) Refresh(view is Home or Screen or Rates or Scenes);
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
        if (view is Home or Devices) LoadDevices(TimeSpan.FromSeconds(view == Devices ? 15 : 60));
    }

    void LoadWindows()
    {
        InBackground(() => { Lately.Look(); return OpenWindows.All(); }, w =>
        {
            if (quitting.Count > 0) w = w.Where(o => !quitting.Contains(o.Handle)).ToList();
            if (w.SequenceEqual(windows)) return;
            windows = w;
            Refresh(view is Switcher or Home);
        });
    }

    /// Receivers can take a few seconds to answer, so what's paired shows without waiting for them.
    void LoadDevices(TimeSpan age)
    {
        InBackground(Bluetooth.Devices, d => { paired = d; ShowDevices(); });
        InBackground(() => Receivers.Look(age), d => { if (d != null) { own = d; ShowDevices(); } });
    }

    void ShowDevices()
    {
        var all = (paired ?? []).Concat((own ?? []).Where(o => paired?.Any(p => p.Name == o.Name && p.Connected) != true)).OrderByDescending(d => d.Connected).ToList();
        WarnLow(all);
        if (devices != null && all.SequenceEqual(devices)) return;
        devices = all;
        Refresh(open && view is Home or Devices);
    }

    /// Once for each time it runs low, and not at all if Battery Hub is there to do it.
    void WarnLow(List<BtDevice> all)
    {
        foreach (var d in all)
        {
            if (d.Charging || d.Battery > 25) warned.Remove(d.Name);
            else if (d.Connected && d.Battery <= 15 && warned.Add(d.Name) && cfg.BatteryAlerts && !open && !Receivers.HubIsOpen)
                Notice.Ask(d.Name, _ => $"{d.Battery}% battery left", 12, () => { }, ("OK", null));
        }
    }

    /// Takes an app out of the list as soon as its uninstaller is done with it. Nothing changes if that's cancelled.
    void Leaving(string id, string name, string exe, bool registered)
    {
        var until = DateTime.Now.AddMinutes(15);
        void Look() => InBackground(() =>
        {
            if (exe != "") return !System.IO.File.Exists(exe);
            if (registered) return Remover.Find(name, exe) == null;
            return (id.StartsWith(Steam.Run) ? Steam.Games() : Shell.Apps()).All(a => a.Id != id);
        }, gone =>
        {
            if (!gone) { if (DateTime.Now < until) Motion.Soon(Look, 2000); return; }
            apps = apps.Where(a => a.Id != id).ToList();
            Unpin(id);
            Refresh(open && view is Home or AllApps);
            Motion.Soon(LoadApps, 3000); // and anything else that went with it
        });
        Motion.Soon(Look, 2000);
    }

    bool waiting;
    /// Shows what changed, without moving the list under you.
    void Refresh(bool relevant)
    {
        if (!relevant || Reorder.Busy || awaitingConfirm != null) return;
        // Not under an open menu or a finger on the button: the menu would lose its place, and the click would miss.
        if (open && (menuOpen || carrying || Mouse.LeftButton == MouseButtonState.Pressed || Mouse.RightButton == MouseButtonState.Pressed))
        {
            if (waiting) return;
            waiting = true;
            Motion.Soon(() => { waiting = false; Refresh(open); }, 150);
            return;
        }
        double at = scroll.VerticalOffset;
        int below = foot;
        Render(!moved);
        if (below >= 0 && view == Home && !BarOnly) FootPick(below);
        if (at > 0) scroll.ScrollToVerticalOffset(at);
    }

    void FindFiles()
    {
        string q = Query.ToLowerInvariant();
        if (q.Length < 2) return;
        int reach = cfg.FileReach;
        if (reach == 0) { ++searchId; looking = false; files = []; return; }
        int id = ++searchId;
        looking = true;
        InBackground(() => Shell.Files(q, 5, () => id != Volatile.Read(ref searchId), reach), f =>
        {
            if (id != searchId || q != Query.ToLowerInvariant()) return;
            looking = false;
            // Shortcuts to apps are in the list as the apps themselves.
            files = f.Where(x => !x.Path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) || !apps.Any(a => a.Name.Equals(System.IO.Path.GetFileNameWithoutExtension(x.Path), StringComparison.OrdinalIgnoreCase))).ToList();
            filesFor = q;
            if (rows.Count(r => r.Item.FilePath != null) > 0 || f.Count > 0) Refresh(true);
        });
    }

    List<string> FirstPins()
    {
        string[] likely = ["Google Chrome", "Firefox", "Brave", "Arc", "Vivaldi", "Microsoft Edge", "Steam", "Spotify", "Discord", "File Explorer", "Claude", "Visual Studio Code", "Terminal", "Windows Terminal", "Notepad", "Photos", "Calculator", "Microsoft Store"];
        return likely.Select(n => apps.FirstOrDefault(a => a.Name.Equals(n, StringComparison.OrdinalIgnoreCase))).OfType<AppEntry>()
                     .Concat(apps).DistinctBy(a => a.Id).Take(6).Select(a => a.Id).ToList();
    }

    // ---------- what goes in the list ----------
    /// An app that's open is switched to, like on the taskbar. A new window is behind Ctrl+K.
    Item AppItem(AppEntry a)
    {
        if (CanPin(a.Id) is { } can) return PinnedCan(can);
        if (IsThing(a.Id) && PinnedThing(a.Id) is { } thing) return thing;
        var w = windows.Where(w => OpenWindows.Belongs(w, a)).OrderBy(w => w.Handle == before).FirstOrDefault();
        return new()
        {
            Key = a.Id, Title = a.Name, Dot = w != null, Right = IsGame(a.Id) ? "Game" : a.Name == Options && view == Home && Query != "" ? OfWindows : "", IconPath = a.Path, AppId = a.Id, Learn = a.Id, Verb = w != null ? "Switch" : "Open",
            Run = () => { if (w == null || !Native.IsWindow(w.Handle)) return Shell.Open(a.Path); OpenWindows.Focus(w.Handle); return true; }
        };
    }

    static Item FileItem(FileEntry f)
    {
        string home = System.IO.Path.GetDirectoryName(f.Path) ?? "", name = System.IO.Path.GetFileName(home);
        return new() { Key = f.Path, Title = f.Name, Right = name != "" ? name : home, IconPath = f.Path, FilePath = f.Path, Folder = f.Folder, Run = () => Shell.Open(f.Path) };
    }

    Item Page(string name, string glyph, string right, bool gap = false) => new() { Opens = true, Key = name, Learn = name, Title = name, Glyph = glyph, Right = right, Verb = "Open", Gap = gap, Run = () => { Go(name); return false; } };

    Item WindowItem(OpenWindow w, AppEntry? app = null) => new()
    {
        Key = "w:" + w.Handle, Title = w.Title, Right = w.App, Glyph = Glyphs.Windows, IconPath = w.Path == "" ? null : w.Path, Verb = "Switch", Learn = app?.Id,
        AppOf = () => app ?? apps.FirstOrDefault(a => OpenWindows.Belongs(w, a)),
        Run = () =>
        {
            if ((app ?? apps.FirstOrDefault(a => OpenWindows.Belongs(w, a))) is { } of) Count(of.Id); // switching is using it too
            OpenWindows.Focus(w.Handle);
            return true;
        },
        More = app == null && !apps.Any(a => OpenWindows.Belongs(w, a)) ? [("Close window", () => OpenWindows.Close(w.Handle)), ("Quit", () => QuitApp(w.App == "" ? w.Title : w.App, w.Path == "" ? [w] : windows.Where(o => o.Path == w.Path).ToList()))]
            : app == null ? [("Close window", () => OpenWindows.Close(w.Handle))] : [(NewWindow, () => Another(app)), ("Close window", () => OpenWindows.Close(w.Handle))]
    };

    readonly HashSet<IntPtr> quitting = [];

    bool wasList; // whether Home was showing the list or only the bar
    const string ShowTaskbar = "Show the taskbar";
    bool lent; // the taskbar is back until the next time Winnow opens

    void QuitApp(string name, List<OpenWindow> mine)
    {
        var handles = mine.Select(w => w.Handle).ToList();
        // It's gone from here right away. When it has a question first, or doesn't want to go, it comes back.
        quitting.UnionWith(handles);
        windows = windows.Where(w => !quitting.Contains(w.Handle)).ToList();
        Refresh(view is Switcher or Home);
        InBackground(() => OpenWindows.Quit(mine, h => Dispatcher.BeginInvoke(() => { quitting.ExceptWith(handles); Dismiss(false); OpenWindows.Focus(h); })), end =>
        {
            quitting.ExceptWith(handles);
            // Windows doesn't let an ordinary app close one that runs as administrator, so ask for that once, for this.
            if (end == Ending.Admin && !Shell.Open(Environment.ProcessPath!, true, "--end " + string.Join(',', OpenWindows.Programs(mine)))) Say("Couldn't quit " + name);
            else if (end == Ending.Open) Say(name + " is still open");
            LoadState();
            if (end == Ending.Admin) Motion.Soon(LoadState, 1500);
        });
    }

    void Another(AppEntry a) { Count(a.Id); if (Shell.Open(a.Path)) Dismiss(false); else Say($"Couldn\'t open {a.Name}. It may have been moved or removed"); }

    Item TimerItem(Countdown t) => new()
    {
        Key = "t:" + t.End.Ticks, Title = t.Name == "" ? "Timer" : t.Name, By = t.Every != "" ? First(Sayings.Often(t.Every, t.End)) : t.Does == "" || t.Steam ? "" : Phrases.Say(t.End, DateTime.Now), Glyph = Glyphs.Clock, Right = t.Left(), ReadRight = t.Left, Verb = "Cancel", More = [],
        Run = () => { CancelTimer(t); return false; }
    };

    Countdown? canceled; // the last one, for as long as the line about it is there
    void CancelTimer(Countdown t)
    {
        timers.Remove(t);
        canceled = t;
        did.Add(new("cancel " + (t.Name == "" ? "the timer" : t.Name), "", null, [], Environment.TickCount64) { Gone = t });
        Render(false);
        Say($"{(t.Name == "" ? "Timer" : t.Name.Length > 24 ? t.Name[..24] + "…" : t.Name)} canceled. Ctrl+Z brings it back");
    }

    bool BringBack()
    {
        if (canceled is not { } t || !notice.Contains("canceled")) return false;
        canceled = null;
        did.RemoveAll(d => d.Gone == t);
        timers.Return(t);
        Render(false);
        Say("It's back");
        return true;
    }

    Item AllPage() => Page(AllApps, Glyphs.Tiles, apps.Count > 0 ? apps.Count.ToString() : "");

    static string Letter(string name) => name.Length > 0 && char.IsLetter(name[0]) ? char.ToUpperInvariant(name.Normalize(System.Text.NormalizationForm.FormD)[0]).ToString() : "#";

    Item DeviceItem(BtDevice d)
    {
        bool waiting = asked.TryGetValue(d.Name, out var a);
        return new()
        {
            Key = d.Name, Title = d.Name, Glyph = DeviceGlyph(d), By = waiting ? a.want ? "Connecting" : "Disconnecting" : d.Charging ? "Charging" : d.Connected ? "Connected" : d.Silent ? "Not answering" : d.Own ? "Off or asleep" : "Not connected", Battery = d.Connected ? d.Battery : null,
            Verb = d.Own ? "Check again" : !d.CanConnect ? "Open settings" : d.Connected ? "Disconnect" : "Connect",
            Run = () => { if (d.Own) { LoadDevices(TimeSpan.Zero); return false; } if (d.CanConnect) Connect(d, !d.Connected); else return Shell.Open("ms-settings:bluetooth"); return false; }
        };
    }

    /// Windows doesn't say when it's done, so look a few times and give up out loud.
    void Connect(BtDevice d, bool on)
    {
        if (asked.ContainsKey(d.Name)) return;
        asked[d.Name] = (on, DateTime.Now.AddSeconds(9));
        Refresh(view == Devices);
        InBackground(() => BtAudio.Ask(d.Box, on), ok =>
        {
            if (!ok) { asked.Remove(d.Name); Refresh(view == Devices); Say("Windows couldn't do that. Try Bluetooth settings"); return; }
            void Look()
            {
                InBackground(Bluetooth.Devices, now =>
                {
                    paired = now;
                    ShowDevices();
                    if (!asked.TryGetValue(d.Name, out var a)) return;
                    bool done = now.FirstOrDefault(x => x.Name == d.Name)?.Connected == a.want, late = DateTime.Now > a.until;
                    if (done || late) asked.Remove(d.Name); else Motion.Soon(Look, 900);
                    Refresh(view is Home or Devices);
                    if (late && !done) Say(on ? d.Name + " didn't answer. Is it turned on?" : d.Name + " is still connected");
                });
            }
            Motion.Soon(Look, 700);
        });
    }

    Item[] Pages()
    {
        int on = devices?.Count(d => d.Connected) ?? 0;
        return
        [
            Page(Sound, Glyphs.Speaker, outputs.FirstOrDefault(o => o.Current) is { } now ? NameOf(now) : "", true),
            Page(Screen, Glyphs.Screen, rate > 1 ? rate + " Hz" : ""),
            Page(Devices, Glyphs.Devices, devices == null ? "" : devices.Count == 0 ? "None" : on == 0 ? "None connected" : on + " connected")
        ];
    }

    Item? VolumeItem() => Audio.Get() is not { } v ? null : new() { Key = "volume", Title = "Volume", By = v.mute ? "Muted" : "", Glyph = v.mute ? Glyphs.Muted : Glyphs.Speaker, Level = v.level, SetLevel = Audio.Set, ReadLevel = () => Audio.Get()?.level, Verb = v.mute ? "Unmute" : "Mute", Run = () => { Audio.Mute(!v.mute); Render(false); return false; } };

    Item? BrightnessItem() => brightness is not { } b ? null : new() { Key = "brightness", Title = "Brightness", Glyph = Glyphs.Sun, Level = b, ReadLevel = () => brightness, SetLevel = l => { brightness = wantedBrightness = l; dim.Stop(); dim.Start(); } };

    /// A speaker or headset. Choosing it sends the sound there, and the list stays so you see the check move.
    Item OutputItem(AudioDevice o) => new()
    {
        Key = o.Id, Learn = o.Id, Title = NameOf(o), Glyph = Glyphs.Outputs.FirstOrDefault(g => g.name == IconOf(o)).path ?? Glyphs.Output, OutputId = o.Id, Tick = o.Current, Verb = "Use", Back = () => outputs.FirstOrDefault(x => x.Current) is { } was && was.Id != o.Id ? "sound to " + NameOf(was).ToLowerInvariant() : null,
        Run = o.Current ? null : () =>
        {
            if (!Audio.SetOutput(o.Id)) Say("Windows didn't allow that change");
            LoadState();
            return false;
        }
    };

    /// Speakers and headsets by their own name, the one you gave them, or what they are: "speakers", "headset", "switch to my a50".
    IEnumerable<(int, Item)> OutputRows(string q)
    {
        var m = System.Text.RegularExpressions.Regex.Match(q, "^(?:(?:switch|change|go|move|put|play|send)(?: (?:the |my )?(?:sound|audio|output|music|it))?(?: over| back)? (?:to|on|through) |use )(?:the |my )?(.+)$");
        string name = m.Success ? m.Groups[1].Value : q;
        if (name.Length < 3) yield break;
        foreach (var o in outputs)
        {
            string kind = IconOf(o) switch { "Speaker" => "speakers", "Headphones" or "Headset" or "Earbuds" => "headphones headset earbuds", _ => "" };
            int s = Math.Max(Search.Words(NameOf(o), kind, name), Search.Score(o.Name, name));
            if (s < 300) continue;
            var it = OutputItem(o);
            it.Right = o.Current ? "In use" : "Sound output";
            yield return (s + 320, it); // ahead of the page it's on
        }
    }

    Item? RateItem() => rate <= 1 ? null : new() { Opens = true, Key = Rates, Title = Rates, Glyph = Glyphs.Pulse, Right = rate + " Hz", Verb = "Open", Learn = Rates, Run = () => { Go(Rates); return false; } };

    Item? HdrItem() => hdr is not { } h ? null : new() { Key = "hdr", Title = "HDR", Glyph = Glyphs.Half, Switch = h, Back = () => h ? "turn on hdr" : "turn off hdr", Verb = h ? "Turn off" : "Turn on", Learn = "hdr", Run = () => { SetHdr(!h); return false; } };

    Item DarkItem()
    {
        bool dark = Config.WindowsIsDark;
        return new() { Key = "dark", Title = "Dark mode", Glyph = Glyphs.Moon, Switch = dark, Back = () => dark ? "turn on dark mode" : "turn off dark mode", Verb = dark ? "Turn off" : "Turn on", Learn = "dark", Run = () => { SetDark(!dark); return false; } };
    }

    void SetHdr(bool on)
    {
        if (!Display.SetHdr(monitor, on)) Say("Windows didn't allow that change");
        LoadState();
    }

    void SetDark(bool on) { Config.WindowsIsDark = on; ApplyTheme(); FollowSun(); Render(false); }

    /// A rate the monitor can't really show would leave a black screen, so it undoes itself unless it's kept.
    void TryRate(int hz)
    {
        if (hz == rate) return;
        string dev = Display.Device(monitor);
        int was = trial?.was ?? rate; // trying a second one still goes back to where it started
        trial?.card.Close();
        trial = null;
        if (!Display.SetRate(dev, hz, false)) { Say("Windows didn't allow that change"); LoadState(); return; }
        if (hz != was) trial = (dev, was, hz, Notice.Ask($"Keep {hz} Hz?", left => $"Back to {was} Hz in {left} s", 15, UndoRate, ("Go back", UndoRate), ("Keep", KeepRate)));
        rate = hz;
        moved = false;
        Refresh(view == Rates);
        LoadState();
    }

    void KeepRate() { if (trial is { } t) Display.SetRate(t.dev, t.now, true); trial = null; LoadState(); Refresh(view == Rates); }

    void UndoRate() { if (trial is { } t) { Display.SetRate(t.dev, t.was, false); rate = t.was; } trial = null; LoadState(); Refresh(view == Rates); }

    List<Item> Items()
    {
        var res = new List<Item>();
        if (Query != "") return Grouped(Results(Query), Query);
        if (view == Home)
        {
            if (media != null && cfg.ShowMusic) res.Add(new() { Key = "media", Title = media.Title, By = media.Artist, IsMedia = true, Verb = "Open", Run = () => { OpenPlaying(); return false; } });
            foreach (var t in Coming()) res.Add(TimerItem(t));
            res.AddRange(ToastRows());
            if (cfg.AsTaskbar)
            {
                // The pins that aren't open, as icons, so what is open has the room.
                foreach (var a in ListPins()) { var i = AppItem(a); i.Cell = true; if (unread.Count > 0 && res.Count > 0 && !res[^1].Cell) i.Heading = "Pinned"; res.Add(i); }
                int first = res.Count;
                res.AddRange(OpenRows());
                if (res.Count > first) res[first].Heading = "Open";
            }
            else res.AddRange(ListPins().Select(AppItem));
            if (cfg.ShowRecent) foreach (var f in recent) { var i = FileItem(f); if (f == recent[0]) i.Heading = "Recent"; res.Add(i); }
        }
        else if (view == Sound)
        {
            if (VolumeItem() is { } loud) res.Add(loud);
            foreach (var o in outputs) { var i = OutputItem(o); if (o == outputs[0]) i.Heading = "Play through"; res.Add(i); }
            bool lead = true;
            foreach (var a in volumes.Where(v => !cfg.HiddenVolumes.ContainsKey(v.Path)).OrderByDescending(v => v.Active).Take(8))
            {
                res.Add(new()
                {
                    Key = a.Path, Title = a.Name, IconPath = a.Path, VolumePath = a.Path, Level = a.Level, SetLevel = l => Audio.SetApp(a.Path, l), Heading = lead ? "Apps" : null, By = a.Muted ? "Muted" : "", Verb = a.Muted ? "Unmute" : "Mute",
                    Run = () =>
                    {
                        InBackground(() => { Audio.MuteApp([a.Path], !a.Muted); return Audio.AppVolumes(); }, v => { volumes = v; moved = true; Refresh(view == Sound); });
                        return false;
                    }
                });
                lead = false;
            }
            if (cfg.HiddenVolumes.Count > 0) { var h = Page(Hidden, Glyphs.Muted, cfg.HiddenVolumes.Count.ToString(), true); res.Add(h); }
            var more = Setting("All sound settings", "sound"); more.Gap = cfg.HiddenVolumes.Count == 0; res.Add(more);
        }
        else if (view == AllApps)
        {
            string q = Filter, last = "";
            var show = q == "" ? apps.Select(a => (a, lead: Letter(a.Name))).OrderBy(x => x.lead == "#" ? "" : x.lead, StringComparer.Ordinal).ThenBy(x => x.a.Name, StringComparer.CurrentCultureIgnoreCase)
                               : apps.Select(a => (a, lead: "", s: Search.Score(a.Name, q))).Where(x => x.s > 0).OrderByDescending(x => x.s).Select(x => (x.a, x.lead));
            foreach (var (a, lead) in show)
            {
                var i = AppItem(a);
                i.Right = "";
                i.Lead = lead == last ? "" : lead;
                last = lead;
                res.Add(i);
            }
        }
        else if (view == Switcher)
        {
            string q = Filter;
            res.AddRange(windows.Where(w => q == "" || Search.Score(w.Title, q) > 0 || Search.Score(w.App, q) > 0).Select(w => WindowItem(w)));
        }
        else if (view == Clipboards)
        {
            res.AddRange(ClipRows());
        }
        else if (view == CityPage) res.AddRange(CityRows());
        else if (view == ClipSkips) res.AddRange(SkipRows());
        else if (view == Snips) res.AddRange(SnipRows());
        else if (view is AddSnip or SnipWord) res.AddRange(SnipDraft());
        else if (view == Inside) res.AddRange(GuestItems());
        else if (view == Links)
        {
            res.AddRange(OwnRows());
        }
        else if (view is AddLink or AddWord) res.AddRange(LinkDraft());
        else if (view == Scenes)
        {
            res.AddRange(cfg.Scenes.Select(SceneItem));
            var add = NewSceneItem();
            add.Gap = res.Count > 0;
            res.Add(add);
        }
        else if (view == SaveScene) res.AddRange(SceneDraft());
        else if (view == AddApp) res.AddRange(AppChoices());
        else if (view == Rename && editing is { } dev)
        {
            string name = box.Text.Trim();
            if (name != "") res.Add(new() { Key = "save", Title = $"Save as “{name}”", Glyph = Glyphs.Check, Verb = "Save", Run = () => { cfg.OutputNames[dev.Id] = name; cfg.Save(); GoBack(); return false; } });
            res.Add(new() { Key = "original", Title = $"Use the original name, “{dev.Name}”", Glyph = Glyphs.Back, Verb = "Use", Run = () => { cfg.OutputNames.Remove(dev.Id); cfg.Save(); GoBack(); return false; } });
        }
        else if (view == PickIcon && editing is { } which)
        {
            foreach (var (name, path) in Glyphs.Outputs)
                res.Add(new() { Key = name, Title = name, Glyph = path, Tick = name == IconOf(which), Verb = "Use", Run = () => { cfg.OutputIcons[which.Id] = name; cfg.Save(); GoBack(); return false; } });
        }
        else if (view == Hidden)
        {
            foreach (var (path, name) in cfg.HiddenVolumes)
                res.Add(new() { Key = path, Title = name, IconPath = path, Verb = "Show", Run = () => { cfg.HiddenVolumes.Remove(path); cfg.Save(); if (cfg.HiddenVolumes.Count == 0) GoBack(); else Render(false); return false; } });
        }
        else if (view == Screen)
        {
            var (first, second) = (RateItem(), HdrItem());
            if (first != null) res.Add(first);
            if (BrightnessItem() is { } bright) res.Add(bright);
            if (second != null) res.Add(second);
            res.Add(DarkChoice());
            res.Add(Setting("Night light", "nightlight"));
            res.Add(Setting("All display settings", "display"));
        }
        else if (view == Rates)
        {
            if (trial is { } t)
            {
                res.Add(new() { Key = "keep", Title = $"Keep {t.now} Hz", Glyph = Glyphs.Check, Right = "Goes back by itself", Verb = "Keep", Run = () => { t.card.Close(); KeepRate(); return false; } });
                res.Add(new() { Key = "revert", Title = $"Go back to {t.was} Hz", Glyph = Glyphs.Back, Verb = "Go back", Run = () => { t.card.Close(); UndoRate(); return false; } });
            }
            bool gap = trial != null;
            foreach (int hz in rates)
            {
                res.Add(new() { Key = hz.ToString(), Title = hz + " Hz", Glyph = Glyphs.Screen, Gap = gap, Tick = hz == rate, Verb = "Use", Run = () => { TryRate(hz); return false; } });
                gap = false;
            }
        }
        else if (view == Options) res.AddRange(OptionsPage());
        else if (view == Fallbacks) res.AddRange(FallbackPage());
        else if (view == AllCommands) res.AddRange(CommandRows());
        else if (view == ShortName) res.AddRange(ShortDraft());
        else if (view == BackupPage) res.AddRange(BackupRows());
        else if (view == AboutPage) res.AddRange(AboutRows());
        else if (view == Emojis) res.AddRange(EmojiRows());
        else if (view == NotesPage) res.AddRange(NoteRows());
        else if (view == GoneNotes) res.AddRange(GoneRows());
        else if (view == FolderPage) res.AddRange(FolderRows());
        else if (view == AiPage) res.AddRange(AiRows());
        else if (view == HowPage) res.AddRange(HowRows());
        else if (view == ChatsPage) res.AddRange(ChatsRows());
        else if (view == ToldPage) res.AddRange(ToldRows());
        else if (view == SaysPage) res.AddRange(SaysDraft());
        else if (view == MePage) res.AddRange(MeDraft());
        else if (OfShots) res.AddRange(ShotRows());
        else if (view == EditNote) res.AddRange(NoteDraft());
        else if (view is NameClip or EditClip) res.AddRange(ClipDraft());
        else if (view == CleanUp) res.AddRange(CleanRows());
        else if (view == WhatsNew) res.AddRange(News());
        else if (view == ReportPage) res.AddRange(ReportRows());
        else if (view == SystemPage) res.AddRange(StatRows());
        else if (view == OverlayPage) res.AddRange(OverlayRows());
        else if (view == Headlines) res.AddRange(HeadlineRows());
        else if (view == Sources) res.AddRange(SourceRows());
        else if (view == AddFeed) res.AddRange(FeedDraft());
        else if (view == Chat) res.AddRange(ChatRows());
        else if (view == BrainPage) res.AddRange(BrainRows());
        else if (view == Languages) res.AddRange(LanguageRows());
        else if (view == RulesPage) res.AddRange(RuleRows());
        else if (view == MissedPage) res.AddRange(MissedRows());
        else
        {
            res.AddRange((devices ?? []).Select(DeviceItem));
            res.Add(Setting(devices is not { Count: > 0 } ? "No devices yet. Pair one in settings" : "Pair a new device", "bluetooth", Glyphs.Plus));
        }
        if (res.Count == 0 && box.Text.Trim() is { Length: > 0 } && view is Clipboards or AllApps or Switcher or Emojis) res.Add(Everywhere(box.Text.Trim()));
        return res;
    }

    static Item Setting(string name, string uri, string? glyph = null) => new() { Key = "s:" + uri + name, Learn = "s:" + uri + name, Title = name, Right = "Windows settings", Glyph = glyph ?? Search.GlyphOf(uri), Run = () => Shell.Open("ms-settings:" + uri) };

    IEnumerable<Item> Commands()
    {
        static Item C(string name, string? confirm, Action run) => new() { Key = "c:" + name, Title = name, Glyph = EntryGlyph(name) ?? Glyphs.Power, Confirm = confirm, Verb = "Run", Run = () => { run(); return true; } };
        if (cfg.AsTaskbar) yield return C(ShowTaskbar, null, () => { lent = true; Taskbar.Return(false); });
        yield return C("Lock", null, () => Native.LockWorkStation());
        yield return C("Sleep", null, () => Task.Run(() => { Thread.Sleep(400); Native.SetSuspendState(false, false, false); }));
        yield return C("Restart", "Press again to restart", () => Shell.Open("shutdown.exe", false, "/r /t 0"));
        yield return C("Shut down", "Press again to shut down", () => Shell.Open("shutdown.exe", false, "/s /t 0"));
        yield return C("Sign out", "Press again to sign out", () => Shell.Open("shutdown.exe", false, "/l"));
        yield return C("Quit Winnow", "Press again to quit Winnow", () => Application.Current.Shutdown());
    }

    const string NearWords = "Closest thing Winnow does";
    bool seeking; // looking again, for only a part of what was typed

    /// What fits exactly, or, when nothing does, what comes near.
    List<Item> Results(string text)
    {
        bool was = Search.Strict;
        Search.Strict = true;
        try { var res = Match(text); OwnFirst(text, res); ShortFirst(text, res); return res; } finally { Search.Strict = was; }
    }

    List<Item> Match(string text)
    {
        var res = new List<Item>();
        string q = text.ToLowerInvariant();
        string asked = text;
        if (!seeking) KeepSum(q);
        bool dollars = false;
        string typed = q;
        if (lastSum is { } had && Sums.Onward(text, had.v, had.money) is { } more) (text, q, dollars) = (more, more.ToLowerInvariant(), had.money);
        text = Phrases.Timer(q.Contains("timer") ? Sayings.Digits(text) : text);
        if (Timers.Read(text) is { } timer && !Regex.IsMatch(text, @"^timer (until|till|til|at)\b", RegexOptions.IgnoreCase))
            res.Add(timer.length > TimeSpan.Zero
                ? new() { Key = "timer", Title = $"Start a timer for {Timers.Words(timer.length)}", By = timer.name, Glyph = Glyphs.Clock, Verb = "Start", Run = () => { timers.Add(timer.name, timer.length); return true; } }
                : CanItem(Catalog.Named("Timer")));
        if (cfg.AsTaskbar && TrayAsked(q) && Tray.Icons.Count > 0)
        {
            // All of them, and nothing else.
            res.AddRange(TrayItems());
            res.Add(Commands().First(c => c.Title == ShowTaskbar));
            return res;
        }
        var (said, whole) = Said(text);
        res.AddRange(said);
        if (q == "undo") res.RemoveAll(r => r.Run == null); // its own command says so when you press Enter
        if (!seeking) missed = "";
        if (whole) { res.AddRange(FallbackRows(text, false).Take(1)); return res; }
        if (q.Length > 2 && "volume".StartsWith(q) && VolumeItem() is { } loud) res.Add(loud);
        if (q.Length > 3 && "brightness".StartsWith(q) && BrightnessItem() is { } bright) res.Add(bright);
        if ((Units.Convert(text) ?? Units.Convert(Sayings.Digits(text)) ?? (Sums.HowMany(text) is { } many1 ? Units.Convert(many1) : null)) is { } unit)
            res.Add(new() { Key = "unit", Title = unit.answer, By = unit.from, Glyph = Glyphs.Swap, Verb = "Copy", Run = () => Copy(unit.answer) });
        else if (Worked(text) is { } worked) res.Add(worked);
        else if (Search.Calculate(dollars ? text.Replace("$", "") : text) is { } plain && (dollars ? Sums.Dollars(plain) : plain) is var answer)
            res.Add(new() { Key = "calc", Title = answer, By = text, Glyph = Glyphs.Calc, Verb = "Copy", Run = () => Copy(answer.Replace(",", "").Replace("$", "")) });
        else if (said.Count == 0 && (Sums.Read(text, DateTime.Now) ?? Sayings.Sum(text, Search.Calculate)) is { } sum)
        {
            if (dollars) sum.answer = Sums.Dollars(sum.answer);
            res.Add(new() { Key = "calc", Title = sum.answer, By = sum.by, Glyph = Glyphs.Calc, Verb = "Copy", Run = () => Copy((sum.answer.Contains("hour") && sum.answer.Contains("min") ? sum.answer : sum.answer.Split(' ')[0].Replace(",", ""))) });
        }
        if (Timers.Read(text) == null && Timers.Short(text) is { } quick)
            res.Add(new() { Key = "timer", Title = $"Start a timer for {Timers.Words(quick.length)}", By = quick.name, Glyph = Glyphs.Clock, Verb = "Start", Run = () => { timers.Add(quick.name, quick.length); return true; } });
        if (!seeking && res.Count > 0 && res[^1].Key == "calc") ShowsSum(typed, res[^1].Title, res[^1].By, typed != q);
        string path = Environment.ExpandEnvironmentVariables(text.Trim('"'));
        if (path.Length > 2 && path[1] == ':' && (Directory.Exists(path) || File.Exists(path)))
            res.Add(FileItem(new(path, path, Directory.Exists(path))));
        // On another computer. Whether it's there takes too long to ask while you type.
        if (System.Text.RegularExpressions.Regex.IsMatch(path, @"^\\\\[^\\\s]+\\[^\\]+"))
            res.Add(FileItem(new(path, path, true)));

        if (said.Count == 0 && !seeking && Own.Address(asked) is { } address)
            res.Insert(0, new() { Key = "goto", Title = "Go to " + Short(Regex.Replace(asked.Trim(), "^https?://(?:www\\.)?|/$", "", RegexOptions.IgnoreCase)), Glyph = Glyphs.Web, Verb = TabOf(tabs, address) != null ? "Go to its tab" : "Open", Run = () => OpenPage(address), More = [("Open in a new tab", () => { if (Shell.Open(address)) Dismiss(false); }), ("Copy the link", () => { if (Copy(address)) Say("Copied"); })] });
        if (said.Count == 0 && !seeking && (res.Count == 0 || res[0].Key != "goto"))
        {
            res.AddRange(MoreAnswers(asked));
            if (res.Count == 0 && FilesFrom(asked) is { Count: > 0 } dated)
            {
                var others = FallbackRows(asked, false).Take(1).ToList();
                foreach (var i in dated) i.Found = i.FilePath != null;
                return [.. dated, .. others];
            }
        }
        if (said.Count == 0 && res.Count == 0) res.AddRange(Answers(asked));
        if (said.Count == 0) res.AddRange(StatAnswers(q));
        var daily = Daily(asked).ToList();
        res.AddRange(daily);
        res.AddRange(WithTaken(text));
        var scored = new List<(int score, Item item)>();
        var shown = new HashSet<IntPtr>();
        var under = new List<(Item item, AppEntry app)>(); // what Winnow can do with an app, right below it
        // Only the letters of it, when no app is called that. Once you've picked one, it's remembered like any other.
        var loose = seeking || said.Count + res.Count > 0 || apps.Any(a => Search.Score(a.Name, q) > 0) ? [] : apps.Select(a => (a, s: Search.Loose(a.Name, q))).Where(x => x.s > 0).OrderByDescending(x => x.s + cfg.Often(x.a.Id)).Take(3).ToDictionary(x => x.a, x => x.s);
        foreach (var a in apps)
        {
            int s = Search.Score(a.Name, q);
            if (s <= 0 && (s = loose.GetValueOrDefault(a)) <= 0) continue;
            s += (q.Length < 3 ? 240 : 40) + cfg.Often(a.Id);
            scored.Add((s, AppItem(a)));
            // With more than one window open, each of them is right below it, with the one you're looking at last.
            var mine = windows.Where(w => !shown.Contains(w.Handle) && OpenWindows.Belongs(w, a)).OrderBy(w => w.Handle == before).ToList();
            foreach (var w in mine) shown.Add(w.Handle);
            if (mine.Count > 1) foreach (var w in mine.Take(4)) { var i = WindowItem(w, a); i.Right = "Window"; scored.Add((s, i)); }
            if (q.Length > 1 && !seeking) foreach (var c in CansOf(a)) { var i = CanItem(c, a); under.Add((i, a)); scored.Add((s - 1, i)); }
        }
        int Words(string name, string words) => Search.Words(name, words, q);
        // Your own folders, without waiting for the file search.
        if (q.Length > 3) foreach (var (name, folder) in OwnFolders().Concat(cfg.NetFolders.Select(f => (FileName(f), f)))) if (Search.Score(name, q.EndsWith(" folder") ? q[..^7] : q) is >= 700 and var fs) scored.Add((fs + 40, FileItem(new(name, folder, true))));
        int ours = q.Length > 3 ? 200 : 0; // once it's clear what's meant, Winnow's own page beats the Windows one with the same name
        var sets = new List<(int score, Item item)>(); // Winnow's own settings: under what can be done, and above those of Windows
        var aside = new List<(int score, Item item)>(); // settings that only have it among their keywords
        string[] about = ["volume audio mixer headphones headset speakers output", "monitor screen refresh rate hz hdr brightness", "bluetooth headphones headset controller battery"];
        foreach (var (p, words) in Pages().Zip(about))
        {
            int s = Words(p.Title, words);
            p.Gap = false;
            if (s > 0) scored.Add((s + 60 + ours, p));
        }
        foreach (var (it, words) in new (Item?, string)[] { (RateItem(), "hz display monitor screen fps"), (HdrItem(), "display color"), (DarkItem(), "theme light") })
            if (it != null && q.Length > 2 && Words(it.Title, words) is > 0 and var d) scored.Add((d + 40 + ours, it));
        var sounds = OutputRows(q).ToList();
        scored.AddRange(sounds);
        // Each setting by itself, ready to change right here. It only leads when its name is what's being typed: otherwise "battery" and Enter
        // would switch off the alerts, when it's the battery you wanted to see.
        if (q.Length > 2) foreach (var (it, words) in Preferences())
            if (Words(it.Title, words) is > 0 and var pr)
            {
                (it.Heading, it.Gap, it.Pref) = (null, false, true);
                if (Search.Score(it.Title, q) is > 0 and var named) sets.Add((named, it)); else aside.Add((1, it));
            }
        if (Words("Power", "lock sleep restart shut down off turn") is > 0 and var pw && Search.Score("Power", q) > 0)
            scored.Add((pw + 60 + ours, new() { Key = "power", Learn = "power", Title = "Power", By = "Lock, sleep, restart, shut down", Glyph = Glyphs.Power, Kind = "Command", Verb = "Choose", Run = () => { PowerMenu(rows[selected].Box, PlacementMode.Bottom); return false; } }));
        if (Words("Winnow settings", "preferences options") is > 0 and var own)
            scored.Add((own + ("settings".StartsWith(q) ? 400 : 50), new() { Opens = true, Key = Options, Learn = Options, Title = "Winnow settings", Glyph = Glyphs.Gear, Verb = "Open", Run = () => { Go(Options); return false; } }));
        // Windows' own pages come after anything that can be done without leaving.
        bool app = apps.Any(a => a.Name == Options); // then "Settings home" is that same thing twice
        foreach (var (name, uri, words) in Search.Settings)
        {
            int s = name is Sound or Screen || app && uri == "" ? 0 : Words(name, words);
            if (s > 0) scored.Add((Math.Max(1, s - 520), Setting(name, uri)));
        }
        foreach (var (w, s) in windows.Where(w => !shown.Contains(w.Handle)).Select(w => (w, s: Math.Max(Search.Score(w.Title, q), Search.Score(w.App, q)))).Where(x => x.s > 0).OrderByDescending(x => x.s).Take(4))
                scored.Add((s + 20, WindowItem(w)));
        scored.AddRange(TabRows(q));
        scored.AddRange(DailyPages(q));
        foreach (var (it, words) in Catches())
            if (Words(it.Title, words) is > 0 and var ct) scored.Add((ct + (it.Title.StartsWith(q, StringComparison.OrdinalIgnoreCase) ? 900 : 320), it)); // ahead of its own shortcut's setting, and of folders called that
        if (q.Length > 2 && Words("Reopen", "closed undo quit bring back last") is > 0 and var ro) scored.AddRange(ClosedRows().Select((it, n) => (ro + 120 - n, it)));
        if (q.Length > 2 && Words("Eject", "unplug usb drive safely remove disk stick") is > 0 and var ej) { FindDrives(); scored.AddRange(drives.Select(d => (ej + 100, DriveItem(d)))); }
        scored.AddRange(Shortcuts(text));
        if (q.Length > 2 && Words("Check for updates", "update updating upgrade newer version winnow install restart") is > 0 and var up)
        {
            var it = UpdateItem();
            (it.Gap, it.By) = (false, "Winnow");
            scored.Add((up + 60, it));
        }
        if (q.Length > 4 && Words(WhatsNew, "changelog changes version versions updated release notes news update whats") is > 0 and var nw) scored.Add((nw + 40, NewsPage()));
        if (q.Length > 2 && Words(ReportPage, "bug issue feedback broken error contact support log") is > 0 and var rp) scored.Add((rp + 40, Page(ReportPage, Glyphs.Info, "")));
        if (q.Length > 2 && (cfg.KeepMisses || q.Length > 5) && Words(MissedPage, "misses missed unknown list winnow") is > 0 and var ms && Misses.All().Count is > 0 and var many) scored.Add((ms + 60, Page(MissedPage, Glyphs.File, many.ToString())));
        if (q.Length > 2 && Words(SystemPage, "stats performance hardware monitor cpu gpu ram memory temperature temps fans processor graphics usage specs info information pc") is > 0 and var sy) scored.Add((sy + 80 + ours, SystemRow()));
        if (Words(AllCommands, "help how what can guide tips actions features list tour welcome learn") is > 0 and var tp) scored.Add((tp + 60 + ours, Page(AllCommands, Glyphs.Bulb, "What Winnow can do")));
        if (q.Length > 2 && Words(RulesPage, "rules automations automatic triggers whenever") is > 0 and var ru) scored.Add((ru + 60, Page(RulesPage, Glyphs.Bolt, cfg.Rules.Count > 0 ? cfg.Rules.Count.ToString() : "")));
        if (q.Length > 2 && Words(OverlayPage, "fps counter frame rate monitor monitoring hud osd rivatuner afterburner stats in games gaming") is > 0 and var ov) scored.Add((ov + 60 + ours, OverlayRow()));
        if (q.Length > 2 && Words(ExtensionsPage, "extras optional add") is > 0 and var ex) scored.Add((ex + 40, ExtensionsRow()));
        if (q.Length > 2 && (Feeds.Read(q) == null || !q.Contains(' ')) && Words(Headlines, "headlines stories latest today rss feeds articles") is > 0 and var hl) scored.Add((hl + 80 + ours, NewsRow()));
        if (q.Length > 2 && Words(Sources, "rss feed feeds headlines add site choose") is > 0 and var so2) scored.Add((so2 + 20, Page(Sources, Glyphs.Rows, "")));
        if (q.Length > 5 && Search.Score(AddFeed, q) is > 0 and var af) scored.Add((af, new() { Key = AddFeed, Title = AddFeed, Glyph = Glyphs.Plus, Right = "Any site or blog with a feed", Verb = "Add", Run = () => { Go(AddFeed); return false; } }));
        if (Words(Chat, "chat local model private offline assistant question llm") is > 0 and var ch) scored.Add((ch + 60 + ours, ChatRow()));
        if (q.Length > 2 && Words(BrainPage, "model download local llm qwen phi private offline chat") is > 0 and var br) scored.Add((br + 30, BrainRow()));
        if (q.Length > 2 && Words(BackupPage, "backup settings export import another new pc computer setup reinstall sync") is > 0 and var bk) scored.Add((bk + 60 + ours, Page(BackupPage, Glyphs.Disk, "Your setup in one file")));
        if (q.Length > 2 && Words("Take the tour", "welcome opening intro") is > 0 and var tr) scored.Add((tr + 50, TourRow()));
        if (q.Length > 2 && Words(CommandTable, "hotkeys keyboard keys shortcut extension extensions apps integrations plugins connect works with") is > 0 and var kp) scored.Add((kp + 70 + ours, Page(CommandTable, Glyphs.Keys, "Short names and keys")));
        if (Words(Links, "own custom shortcuts links quicklinks keywords websites site searches sites scripts aliases") is > 0 and var lk) scored.Add((lk + 40 + ours, Page(Links, Glyphs.Link, "")));
        if (q.Length > 2 && Words(AddLink, "new create make custom shortcut script alias link site") is > 0 and var ad) scored.Add((ad + 20, AddRow()));
        if (Uses("scenes")) foreach (var s in cfg.Scenes)
            if (Search.Score(s.Name, q) is > 0 and var fit) scored.Add((fit + 260, SceneItem(s)));
        if (Uses("scenes") && Words(Scenes, "setup mode routine window layouts") is > 0 and var sc) scored.Add((sc + 60 + ours, Page(Scenes, Glyphs.Layers, cfg.Scenes.Count > 0 ? cfg.Scenes.Count.ToString() : "")));
        if (q.Length > 2 && Uses("scenes") && Words(SaveScene, "new save scene how things are now create") is > 0 and var ns) scored.Add((ns + 30, NewSceneItem()));
        if (Words(AllApps, "programs installed list browse") is > 0 and var ap) scored.Add((ap + 60 + ours, AllPage()));
        if (Words(Switcher, "switch windows alt tab") is > 0 and var sw) scored.Add((sw + 60 + ours + (q == "windows" ? 600 : 0), Page(Switcher, Glyphs.Windows, "")));
        if (cfg.KeepClips && Words(Clipboards, "clipboard copy copied paste") is > 0 and var cl) scored.Add((cl + 60 + ours, Page(Clipboards, Glyphs.Clip, "")));
        // An app's icon in the tray is something else than the app, so it gets a row of its own right after it.
        if (cfg.AsTaskbar && q.Length > 2)
        {
            var kept = TrayPinned();
            foreach (var i in kept.Concat(TrayRest()).Where(i => Search.Score(TrayWords(i).name, q) >= 500).Take(2))
            {
                var it = TrayItem(i, kept.IndexOf(i));
                (it.By, it.Right) = ("Tray icon", it.Pinned ? "By the clock" : "Behind the arrow");
                (it.TogglePin, it.Pinned) = (null, false); // that's in its menu
                scored.Add((Math.Min(200, Search.Score(it.Title, q)), it)); // after what it's usually about
            }
        }
        if (q.Length > 2 && Words(Snips, "text shortcuts expander expansion abbreviation replace typing shortcuts") is > 0 and var sn) scored.Add((sn + 60, Page(Snips, Glyphs.Caret, cfg.Snips.Count > 0 ? cfg.Snips.Count.ToString() : "")));
        if (q.Length > 4 && Search.Score(AddSnip, q) is > 0 and var as1) scored.Add((as1 + 60 + ours, new() { Key = AddSnip, Learn = AddSnip, Title = AddSnip, Glyph = Glyphs.Plus, Verb = "Add", Run = () => { oldSnip = newSnip = ""; Go(AddSnip); this.up[AddSnip] = Home; return false; } }));
        if (q.Length > 1) foreach (var s in cfg.Snips.Select(s => (s, n: Math.Max(Search.Score(s.Word, q), q.Length > 3 ? Search.Score(s.Text.Length > 200 ? s.Text[..200] : s.Text, q) - 200 : 0))).Where(x => x.n > 0).OrderByDescending(x => x.n).Take(3))
            scored.Add((s.n, new() { Key = "snip:" + s.s.Word, Title = Clips.Line(s.s.Text), By = "", Right = s.s.Word, Glyph = Glyphs.Caret, Verb = "Paste", Run = () => { PasteSnip(s.s); return false; }, More = [("Copy", () => { if (Copy(Typist.Fill(s.s.Text, DateTime.Now).Replace("{cursor}", "", StringComparison.OrdinalIgnoreCase).Replace("{clipboard}", Copied(), StringComparison.OrdinalIgnoreCase))) Say("Copied"); })] }));
        if (cfg.AsTaskbar && Tray.Icons.Count > 0 && Words("Tray", "hidden icons menu bar system notification") is > 0 and var ty) scored.Add((ty + 60 + ours, TrayPage()));
        foreach (var c in Commands())
        {
            int s = Search.Score(c.Title, q);
            if (c.Title == ShowTaskbar) s = Math.Max(s, Words(c.Title, "tray hidden icons notifications"));
            if (s > 0) scored.Add((s, c));
        }

        // Every command by its name, unless a row for it is there already. One you've hidden only comes up in the list of commands.
        foreach (var c in Catalog.All)
        {
            var there = scored.Where(x => x.item.Title == c.Title && (x.item.Key == c.Page || x.item.Key == c.Does)).ToList();
            if (WayOf(c)?.Hidden == true) { scored.RemoveAll(there.Contains); continue; }
            if (there.Count > 0) { foreach (var x in there) Belongs(x.item); continue; }
            if (res.Any(r => r.CanOf == c) || under.Any(u => u.item.CanOf == c)) continue;
            if (ExtensionOf(c) is { } needs && needs.Id is not ("claude" or "rtss") && !Has(needs)) continue;
            if (Search.Score(c.Title, q) is > 0 and var cs) scored.Add((cs + 60 + (Uses(c.Extra) ? ours : -400), CanItem(c)));
        }

        // Then by what people call it otherwise: "remind" is a timer. Only when its name isn't what's typed already.
        if (q.Length > 2 && !seeking && said.Count + daily.Count + res.Count == 0 && !scored.Any(x => x.item.CanOf != null && Search.Score(x.item.Title, q) >= 700))
            foreach (var c in Catalog.Find(asked, 2).Where(c => Shows(c) && !under.Any(u => u.item.CanOf == c) && scored.All(x => x.item.Title != c.Title && (x.item.Right == "" || x.item.Right != c.Group)))) scored.Add((380, CanItem(c)));

        // "spotify" is about the app, not about whether music shows.
        if (!scored.Any(x => x.score >= 300)) sets.AddRange(aside);

        // A pick made at least twice for exactly this goes first.
        if (cfg.Usual(q) is { } usual && !(usual == Sound && sounds.Count > 0)) // that page was only the way to them
            for (int i = 0; i < scored.Count; i++) if (scored[i].item.Learn == usual) scored[i] = (scored[i].score + 3000, scored[i].item);

        if (scored.Count == 0 && sets.Count == 0 && res.Count == 0 && Search.Strict)
        {
            Search.Strict = false;
            try { return Match(text); } finally { Search.Strict = true; }
        }

        // "open my downloads folder" is about "downloads".
        if (scored.Count == 0 && sets.Count == 0 && res.Count == 0 && !seeking && Wishes.Sought(asked) is { } sought)
        {
            seeking = true;
            List<Item> inner;
            try { inner = Results(sought); } finally { seeking = false; }
            inner.RemoveAll(IsFallback);
            if (inner.Count > 0)
            {
                var others = FallbackRows(asked, false);
                return [.. inner.Take(MaxRows - Math.Max(1, others.Count)), .. others];
            }
        }

        // Nothing at all? Then it's probably a typo.
        if (scored.Count == 0 && sets.Count == 0 && res.Count == 0 && !seeking)
        {
            void Maybe(string name, int more, Func<Item> make) { if (Search.Near(name, q) is > 0 and var s) scored.Add((s + more, make())); }
            foreach (var a in apps) Maybe(a.Name, 20, () => AppItem(a));
            foreach (var p in Pages()) { p.Gap = false; Maybe(p.Title, 10, () => p); }
            if (cfg.KeepClips) Maybe(Clipboards, 10, () => Page(Clipboards, Glyphs.Clip, ""));
            foreach (var c in Commands()) Maybe(c.Title, 5, () => c);
            foreach (var (it, _) in Preferences()) { (it.Heading, it.Gap, it.Pref) = (null, false, true); Maybe(it.Title, 8, () => it); }
            foreach (var (name, uri, _) in Search.Settings) if (name is not (Sound or Screen)) Maybe(name, 0, () => Setting(name, uri));
            scored = scored.OrderByDescending(x => x.score).Take(4).ToList();
        }

        // Files take a moment longer. Until then, keep the ones already found that still fit.
        var found = filesFor == q ? files : filesFor != "" && q.StartsWith(filesFor) ? files.Where(f => f.Name.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList() : [];
        var best = scored.OrderByDescending(x => x.score).Select(x => x.item).ToList();
        best = best.Where((b, n) => b.Key == "" || best.FindIndex(o => o.Key == b.Key && o.Title == b.Title) == n).ToList(); // a page can be found as a page and as a setting
        // Whatever moved the app up, like picking it often, its commands stay right below it.
        foreach (var (it, a) in under)
        {
            if (!best.Remove(it)) continue;
            int last1 = best.FindLastIndex(b => b.AppId == a.Id && b.CanOf == null || b.AppOf?.Invoke()?.Id == a.Id);
            while (last1 + 1 < best.Count && last1 >= 0 && under.Any(u => u.app == a && u.item == best[last1 + 1])) last1++;
            best.Insert(last1 + 1, it);
        }
        // What Winnow can do itself always comes before Windows' settings with the same name, also when you pick those more often.
        string? theirs = apps.FirstOrDefault(a => a.Name == Options)?.Id;
        bool Theirs(Item b) => b.Right == "Windows settings" || theirs != null && (b.AppId == theirs || b.Learn == theirs);
        bool Mine(Item b) => (b.By == "Winnow" || b.Opens || b.Key.StartsWith("c:")) && !Theirs(b) && Search.Score(b.Title, q) > 0;
        int theirsAt = best.FindIndex(Theirs);
        if (theirsAt >= 0 && best.Skip(theirsAt).Where(Mine).OrderBy(b => b.Switch != null).ToList() is { Count: > 0 } first) // a switch last: Enter would flip it
        {
            best.RemoveAll(first.Contains);
            best.InsertRange(theirsAt, first);
        }
        // Settings go under what can be done: Winnow's first, then Windows'. They only lead when that's plainly what was typed.
        var usually = cfg.Usual(q);
        bool Settled(Item b) => b.AppId == null && Theirs(b) && (usually == null || b.Learn != usually);
        var windowsOwn = best.Where(Settled).ToList();
        best.RemoveAll(Settled);
        var settings = sets.Where(x => scored.All(o => o.item.Title != x.item.Title)).OrderByDescending(x => x.score).Select(x => x.item).ToList();
        int bestFit = best.Count == 0 ? 0 : best.Max(b => b.Learn != null && b.Learn == usually ? 1000 : Search.Score(b.Title, q));
        int near1 = settings.Concat(windowsOwn).Select(b => Search.Score(b.Title, q)).DefaultIfEmpty(0).Max();
        if (best.Any(b => b.CanOf != null)) bestFit = Math.Max(bestFit, 900);
        bool settingsLead = settings.Any(b => Search.Score(b.Title, q) == 1000) && bestFit < 1000 || near1 == 1000 && bestFit <= 900 && !best.Any(b => Search.Score(b.Title, q) > 700) || near1 >= 500 && bestFit < 450;
        var after = settings.Concat(windowsOwn).Take(settingsLead ? settings.Count > 0 ? 4 : 3 : best.Count + res.Count == 0 ? 5 : 2).ToList();
        if (settingsLead) { best.InsertRange(0, after); after.Clear(); }
        // "settings" is about Winnow's own first, also while a window of Windows' settings is open.
        if (best.FirstOrDefault(b => b.Key == Options && b.Learn == Options) is { } home && best.FindIndex(b => Theirs(b) || b.Key.StartsWith("s:")) is >= 0 and var theirRow && theirRow < best.IndexOf(home)) { best.Remove(home); best.Insert(theirRow, home); }
        foreach (var b in best.Concat(after)) if (b.Right == Options && Theirs(b)) b.Right = "Windows settings";
        found = found.Where(f => best.All(b => b.Key != f.Path)).ToList();
        if (!seeking && res.Count + best.Count + after.Count + found.Count == 0) missed = asked.Trim();
        if (!seeking && res.Count + best.Count + after.Count + found.Count == 0 && q switch { "favorites" or "favourites" or "favorite" => "Press Ctrl+P on anything to pin it", "reopen" => "Nothing to reopen yet", "eject" => "There's no drive to unplug", "cancel" or "stop" => "Nothing to cancel", _ => null } is { } none) { best.Add(new() { Key = "none", Title = none, Glyph = q == "eject" ? Glyphs.Drive : Glyphs.Again, Verb = "" }); missed = ""; }
        // What it can do that sounds like this. One, quietly at the end, or a few when there's nothing else.
        var could = seeking || q.Length < 3 || said.Count + daily.Count + res.Count > 0 ? [] : Catalog.Find(asked, 3).Where(c => (best.Count + found.Count == 0 && WayOf(c)?.Hidden != true || Shows(c)) && !under.Any(u => u.item.CanOf == c) && best.All(b => b.Title != c.Title && (b.Right == "" || b.Right != c.Group))).Take(best.Count + found.Count == 0 ? 3 : q.Length > 3 ? 1 : 0).Select(CanItem).ToList();
        // Nothing at all: then whatever Winnow can do that comes closest, with an example to change. Above the web only when it's clearly about that.
        var (near, sure) = (new List<Item>(), false);
        if (!seeking && missed != "" && could.Count == 0 && asked != taken)
        {
            var (some, fits) = Catalog.Closest(asked, 2);
            (near, sure) = (some.Select(CanItem).ToList(), fits);
            if (sure) { could = near; could[0].Heading = NearWords; }
        }
        else if (could.Count > 0) missed = "";
        var last = FallbackRows(asked, res.Count + best.Count + after.Count + found.Count + could.Count == 0);
        if (said.Count > 0 || daily.Count > 0 || res.Count > 0 && (res[0].Key is "timer" or "unit" or "calc" || res[0].Key.StartsWith("pc") || res[0].Key.StartsWith("wx") || res[0].Key.StartsWith("asknote") || res[0].Key is "ai:ask" or "ai:clip" or "ai:none")) last = last.Take(1).ToList(); // it was understood
        else if (best.Count + after.Count > 0 && !asked.EndsWith('?')) last = last.Take(1).ToList(); // three words can be a name as well
        int room = MaxRows - Math.Max(1, last.Count) - (res.Count == 0 && best.Count > 0 && best[0].SceneOf != null ? 1 : 0); // a scene on top is taller
        if (res.Count > 0 && res[0] is { Key: "calc" or "unit", Verb: "Copy" }) { res[0].Big = true; if (res[0].Key == "unit" && res[0].By.Length is > 0 and < 30 && res[0].Title.Length < 30) res[0].Sides = (res[0].By, res[0].Title); }
        if (res.Count > 0 && res[0].Big) room--;
        room -= could.Count;
        room -= after.Count;
        if (found.Count > 0 && res.Count + best.Count > 0) room--; // for the word above them
        // What was found by name has its place before suggestions, a second setting and a third file.
        int want = res.Count + Math.Min(best.Count, 3) + Math.Min(found.Count, 2);
        if (want > room && best.Count > 0 && could.Count > 0) { room += could.Count; could = []; }
        while (want > room && best.Count > 0 && after.Count > 1) { after.RemoveAt(after.Count - 1); room++; }
        res.AddRange(best.Take(Math.Min(room - res.Count, Math.Max(room - res.Count - Math.Min(3, found.Count), 3))));
        var shownFiles = found.Take(room - res.Count).Select(FileItem).ToList();
        foreach (var i in after) i.Gap = false;
        res.AddRange(after);
        res.AddRange(could);
        foreach (var i in shownFiles) i.Found = true;
        res.AddRange(shownFiles);
        if (res.Count > 0 && res[0].SceneOf != null) res[0].Chips = true;
        res.AddRange(last);
        if (!sure && near.Count > 0) { near[0].Heading = NearWords; res.AddRange(near); }
        if (missed != "" && missed.Length > 3 && missed == Query) res.Add(MakeRow(missed));
        return res;
    }

    // ---------- drawing the list ----------
    void Render(bool fromTop)
    {
        string keep = fromTop || selected >= rows.Count ? "" : rows[selected].Item.Key;
        if (fromTop) moved = false;
        awaitingConfirm = null;
        hint.Text = view switch { Home => expanded && !BarOnly ? "Search, or ? for all commands" : "Search", Rename => "New name", SaveScene => "Name it, like Game or Work", Inside => guest?.Prompt ?? "", AddLink => named != "" ? $"What should “{Short(named)}” do?" : "What should it do?", AllCommands => "Search commands", Options => "Search settings", NameClip => "A name to find it by", EditClip => "Change it", ShortName => naming is { } nm ? $"A few letters for {nm.title}, like {nm.title[..Math.Min(2, nm.title.Length)].ToLowerInvariant()}" : "A few letters", AboutPage => about?.Title ?? "", AddSnip => "Type or paste what it turns into", SnipWord => "Letters to type for it, like ;addr", CityPage => "Your city or ZIP code", Headlines => "Search the headlines", AddFeed => "Site address, like example.com", Chat => ChatHint, AddWord => "What to call it, like standup", AddApp => "Search for an app to add", Switcher => "Search open windows", Clipboards => "Search what you've copied", AllApps => "Search all apps", Emojis => "Search emoji and symbols", NotesPage => "Search, or type a new note", GoneNotes => "Search deleted notes", FolderPage => folderAt, AiPage => "Search AI commands", ChatsPage => "Search your chats", SaysPage => "What it should do", MePage => "Like: I'm a teacher. Give the answer first", ShotsPage => "Search the words in them", RecordsPage => "Search recordings", EditNote => "What it should say", _ => view };
        hint.Visibility = box.Text == "" ? Visibility.Visible : Visibility.Collapsed;
        ShowGuest();
        GrowBox();
        back.Visibility = view is not (Home or Inside) ? Visibility.Visible : Visibility.Collapsed;
        status.Text = notice != "" ? notice : TellsUpdate ? UpdateSays() : view == Home && Query == "" && LowBattery is { } low ? LowText(low) : "";
        if (view == Home) wasList = expanded;
        list.Children.Clear();
        rows.Clear();
        saying = "";
        ShowSide();
        NameColumns();
        CapList();
        if (fromTop && scrolled.IsEnabled) { scrolled.Stop(); if (ScrollBarOf() is { } b) Ease(b, OpacityProperty, 0, 0); }
        ShowBar();
        listArea.Visibility = footArea.Visibility = BarOnly ? Visibility.Collapsed : Visibility.Visible;
        mini.Children.Clear();
        pinIcons.Children.Clear();
        dock.Visibility = Visibility.Collapsed;
        art.Width = art.Height = BarOnly ? 28 : 24;
        if (BarOnly)
        {
            appButtons.Clear();
            FillBar();
            if (media != null && cfg.ShowMusic)
            {
                miniTitle.Text = media.Title;
                artSpot.Children.Add(Free(art));
                mini.Children.Add(Free(music));
                ShowKeys();
            }
            dock.Visibility = pinIcons.Children.Count + mini.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            ShowRail();
            Select(0);
            ShowGlow();
            Fit();
            if (peekOn != "") { stage.UpdateLayout(); ShowPeek(peekOn); }
            return;
        }
        HidePeek();
        ShowGlow();
        into = list;
        if (view == AllApps) list.Children.Add(into = new StackPanel { Margin = new Thickness(0, 0, Filter == "" ? 32 : 0, 0) }); // room for the letters
        cells = null;
        foreach (var item in Items()) AddRow(item);
        ShowRail();
        if (rows.Count == 0 && saying != "") { }
        else if (rows.Count == 0 && Writing) listArea.Visibility = Visibility.Collapsed;
        else if (rows.Count == 0)
        {
            var t = Text(apps.Count == 0 && view == Home ? "Finding your apps" : view == Home && Query == "" ? "Apps you pin show up here. Type to find one." : view == NotesPage ? "No notes yet. Type one and press Enter" : view == FolderPage ? inFolder == null ? "Looking" : folderSays != "" ? folderSays : Filter != "" ? "Nothing in here with that name" : "This folder is empty" : OfShots ? !shotsHere ? "Looking for them" : ShotsNone : view == Clipboards && Clips.All.Count == 0 ? "Text and pictures you copy will show up here." : view == Switcher ? Filter != "" ? $"No open window called “{Short(Filter)}”" : "No open windows. The ones you open show up here." : Filter != "" ? $"Nothing called “{Short(Filter)}”" : "Nothing here yet", 14, "Mut");
            t.Margin = new Thickness(10, 12, 10, 12);
            list.Children.Add(t);
        }
        int at = keep == "" ? -1 : rows.FindIndex(r => r.Item.Key == keep);
        if (at < 0 && view == Options && group == LookPage && Filter == "") at = Math.Max(0, Array.IndexOf(Themes, cfg.Theme));
        if (at < 0 && view is PickIcon or Rates) at = rows.FindIndex(r => r.Item.Tick);
        // Start on the first app, past the music and timers.
        if (view == Rates && trial != null && !moved) at = 0;
        Select(at >= 0 ? at : view == AboutPage && rows.Count > 1 ? 1 : view == Home && Query == "" ? FirstPick() : 0);
        Fit();
    }

    /// The first window or app, past the music, timers and pins.
    int FirstPick()
    {
        bool Timed(Row r) => r.Item.Key.StartsWith("t:");
        if (rows.FindIndex(r => !r.Item.IsMedia && !r.Item.Cell && r.Item.Confirm == null && r.Item.FilePath == null && !Timed(r)) is >= 0 and var i) return i;
        i = Math.Max(0, rows.FindIndex(r => !r.Item.IsMedia && r.Item.Confirm == null && !Timed(r)));
        if (i < rows.Count && Timed(rows[i])) rows[i].Item.Confirm = "Press again to cancel it"; // nobody chose it, so Enter alone shouldn't end it
        return i;
    }

    /// The letters beside the list of all apps. Each one jumps to where it starts.
    void ShowRail()
    {
        rail.Children.Clear();
        var leads = view == AllApps ? rows.Select((r, i) => (r.Item.Lead, i)).Where(x => x.Lead is { Length: > 0 }).ToList() : [];
        rail.Visibility = leads.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        if (leads.Count < 2) return;
        foreach (var (lead, i) in leads)
        {
            var t = Text(lead!, 11, "Mut");
            t.FontWeight = FontWeights.Medium;
            t.HorizontalAlignment = HorizontalAlignment.Center;
            var b = Flat(t, "Jump to " + lead, () => { scroll.ScrollToVerticalOffset(rows[i].Box.TranslatePoint(new Point(0, 0), list).Y - 8); Pick(i, true); }, 24, double.NaN);
            rail.Children.Add(b);
        }
    }

    void AddRow(Item item)
    {
        if (item.Cell) { AddCell(item); return; }
        cells = null;
        if (item.Says) { AddSays(item); return; }
        bool asksKeys = item.Right == PressKeys;
        var icon = item.IsMedia ? Free(art) : item.IconPath != null ? FileIcon(item) : new Grid { Width = 24, Children = { item.Picture != null ? item.Picture() : Draw(item.Glyph ?? Glyphs.File, 19, "Mut") } };
        if (item.Dot && Query != "" && icon is Grid on0)
        {
            var dot = new Border { Width = 7, Height = 3, CornerRadius = new CornerRadius(1.5), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, -5) };
            dot.SetResourceReference(Border.BackgroundProperty, "Mut");
            on0.Children.Add(dot);
        }
        ((FrameworkElement)icon).HorizontalAlignment = HorizontalAlignment.Left;
        var title = Text(asksKeys ? "Press the keys for " + Regex.Replace(item.Title, " shortcut$", "") : item.Title, 14, "Text");
        title.FontWeight = FontWeights.Medium;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        Ticker? song = null;
        if (item.IsMedia) song = new Ticker(() => { var t = Text("", 14, "Text"); t.FontWeight = FontWeights.Medium; return t; }) { Text = item.Title, VerticalAlignment = VerticalAlignment.Center };
        FrameworkElement name = song != null ? song : title;
        name.MaxWidth = item.IsMedia ? 300 : 460;
        if (item.Rich) Rich(title, item.Title);
        if (item.Wraps) (title.TextWrapping, title.MaxWidth, title.MaxHeight, title.LineHeight) = (TextWrapping.Wrap, 530, item.Long ? double.PositiveInfinity : 8 * 20, 20);
        if (item.Wraps && item.Right != "" && item.Picture != null) title.MaxWidth = 400; // what you can type is beside it

        name.Margin = new Thickness(12, 0, 0, 0);
        var by = Text(asksKeys ? "" : item.By, 14, "Mut");
        by.TextTrimming = TextTrimming.CharacterEllipsis;
        by.Margin = new Thickness(10, 0, 10, 0);
        string under = Detailed || view != Options || item.Cells != null ? "" : item.Note != "" ? item.Note : item.By;
        bool fills = (view == Options || Detailed) && !item.Wraps && !item.Big;
        if (fills) name.MaxWidth = double.PositiveInfinity;
        if (item.Big) (title.FontSize, title.MaxWidth, by.FontSize, by.Margin) = (26, 460, 13, new Thickness(0, 1, 10, 0));
        var right = Text(item.Right, 13, "Mut");
        right.MaxWidth = item.TogglePin != null || item.Key.StartsWith("can:") ? 330 : item.Key.StartsWith("tip:") || item.Key.StartsWith("like:") || item.Key == AddLink ? 260 : 200;
        right.TextTrimming = TextTrimming.CharacterEllipsis;
        DockPanel.SetDock(icon, Dock.Left);
        DockPanel.SetDock(name, Dock.Left);
        DockPanel.SetDock(right, Dock.Right);
        var line = new DockPanel();
        if (item.Check is { } ticked)
        {
            var tickBox = CheckBoxFor(ticked);
            DockPanel.SetDock(tickBox, Dock.Left);
            line.Children.Add(tickBox);
        }
        if (item.Fold is { } unfold)
        {
            var turn = Draw(unfold ? Glyphs.More : "M9 6l6 6-6 6", 13, "Mut");
            (turn.Margin, turn.VerticalAlignment) = (new Thickness(-3, 0, 9, 0), VerticalAlignment.Center);
            DockPanel.SetDock(turn, Dock.Left);
            line.Children.Add(turn);
        }
        if (item.Inset) ((FrameworkElement)icon).Margin = new Thickness(19, 0, 0, 0);
        line.Children.Add(icon);
        if (item.Sides is { } sides)
        {
            line.Children.Clear();
            line.Children.Add(BothSides(sides.a, sides.b, item.Right));
        }
        else if (item.Big)
        {
            var answer = new StackPanel { Margin = new Thickness(12, 0, 0, 2), Children = { name } };
            name.Margin = default;
            if (item.By != "") answer.Children.Add(by);
            DockPanel.SetDock(answer, Dock.Left);
            line.Children.Add(answer);
        }
        else if (!fills) line.Children.Add(name);
        if (item.Kind != "" && !asksKeys)
        {
            var kind = Text(item.Kind, 13, "Mut");
            kind.Margin = new Thickness(item.Right != "" || item.Battery != null || item.Tick ? 14 : 0, 0, 0, 0);
            DockPanel.SetDock(kind, Dock.Right);
            line.Children.Add(kind);
        }
        if (item.Battery is { } charge)
        {
            string tone = charge <= 15 ? "Low" : "Mut";
            var fill = new Border { Width = 46 * charge / 100.0, Height = 5, CornerRadius = new CornerRadius(2.5), HorizontalAlignment = HorizontalAlignment.Left };
            fill.SetResourceReference(Border.BackgroundProperty, tone);
            var track = new Border { Width = 46, Height = 5, CornerRadius = new CornerRadius(2.5), Child = fill, VerticalAlignment = VerticalAlignment.Center };
            track.SetResourceReference(Border.BackgroundProperty, "Track");
            var percent = Text(charge + "%", 13, tone);
            percent.Width = 42;
            percent.TextAlignment = TextAlignment.Right;
            var both = new StackPanel { Orientation = Orientation.Horizontal, Children = { track, percent } };
            DockPanel.SetDock(both, Dock.Right);
            line.Children.Add(both);
        }
        if (item.Tick)
        {
            var tickMark = Draw(Glyphs.Check, 17, "Text", 2.2);
            DockPanel.SetDock(tickMark, Dock.Right);
            if (item.Right != "") tickMark.Margin = new Thickness(9, 0, 0, 0);
            line.Children.Add(tickMark);
        }
        if (item.Switch is { } flipped && item.Options.Length < 2)
        {
            var sw = SwitchFor(flipped);
            DockPanel.SetDock(sw, Dock.Right);
            line.Children.Add(sw);
        }
        else if (item.Options.Length < 2)
        {
            if (item.Opens && item.Kind == "") // there's more behind this one
            {
                var on = Draw("M9 6l6 6-6 6", 13, "Mut");
                on.Margin = new Thickness(5, 0, -2, 0);
                on.VerticalAlignment = VerticalAlignment.Center;
                DockPanel.SetDock(on, Dock.Right);
                line.Children.Add(on);
            }
            if (item.Keys && item.Right != "")
            {
                var caps = Caps(item.Right);
                DockPanel.SetDock(caps, Dock.Right);
                line.Children.Add(caps);
            }
            else if (asksKeys)
            {
                var spots = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                for (int i = 0; i < 3; i++)
                {
                    var spot = new Rectangle { Width = 30, Height = 21, RadiusX = 5, RadiusY = 5, StrokeThickness = 1.3, StrokeDashArray = [2.6, 2.2], Margin = new Thickness(5, 0, 0, 0) };
                    spot.SetResourceReference(Shape.StrokeProperty, "Mut");
                    spots.Children.Add(spot);
                }
                DockPanel.SetDock(spots, Dock.Right);
                line.Children.Add(spots);
            }
            else if (item.Sides == null) line.Children.Add(right);
        }
        if (item.Full is { } used)
        {
            var part = new Border { Width = 110 * Math.Clamp(used, 0, 1), Height = 5, CornerRadius = new CornerRadius(2.5), HorizontalAlignment = HorizontalAlignment.Left };
            part.SetResourceReference(Border.BackgroundProperty, used > 0.93 ? "Low" : "Text");
            var track5 = new Border { Height = 5, CornerRadius = new CornerRadius(2.5), Opacity = 0.22 };
            track5.SetResourceReference(Border.BackgroundProperty, "Text");
            var bar = new Grid { Width = 110, Height = 5, VerticalAlignment = VerticalAlignment.Center, Children = { track5, part } };
            DockPanel.SetDock(bar, Dock.Right);
            line.Children.Add(bar);
        }
        if (item.Cells is { } columns) { var c = Columns(columns); DockPanel.SetDock(c, Dock.Right); line.Children.Add(c); }
        if (item.Sides != null) { }
        else if (fills)
        {
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name } };
            if (under != "") { by.Text = under; (by.FontSize, by.Margin) = (12.5, new Thickness(12, 1, 10, 0)); words.Children.Add(by); }
            line.Children.Add(words);
        }
        else if (!item.Big) line.Children.Add(by);
        else line.Children.Add(new Grid()); // takes what's left

        if (item.Wraps) line.Margin = new Thickness(0, 11, 0, 11);
        double tall = item.Big ? BigHeight : under != "" ? 52 : Config.RowHeight;
        var press = new Button { Style = Res("Row"), Height = item.Wraps ? double.NaN : tall, MinHeight = tall, HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = line };
        string spokenAs = string.Join(", ", new[] { item.Rich ? item.Title.Replace("**", "") : item.Title, item.By, item.Battery is { } left ? left + "% battery" : "", item.Level is { } at ? at + "%" : "", item.Right, item.Kind, item.Switch is { } sets ? sets ? "on" : "off" : "", item.Tick ? "selected" : "", item.Fold is { } f0 ? f0 ? "open" : "closed" : "", item.Check is { } ck ? ck ? "included" : "left out" : "", item.Chips ? string.Join(", ", item.SceneOf!.Parts().Select(p => p.text)) : "" }.Where(s => s != ""));
        AutomationProperties.SetName(press, spokenAs);
        var whole = new DockPanel();
        // The fill alone is faint by design, so a small bar at the edge makes the selected row plain to see.
        var mark = new Border { Width = 3, Height = 16, CornerRadius = new CornerRadius(1.5), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Hidden, IsHitTestVisible = false };
        mark.SetResourceReference(Border.BackgroundProperty, "Mark");
        var row = new Row { Item = item, Mark = mark, Spoken = spokenAs, Box = new Border { CornerRadius = new CornerRadius(8), Height = item.Wraps ? double.NaN : tall, MinHeight = tall, Margin = new Thickness(0, item.Gap ? 9 : 0, 0, 0), Child = new Grid { Children = { whole, mark } } }, Title = title, Song = song, By = by, Right = right };
        if (item.IsMedia)
        {
            Free(transport);
            DockPanel.SetDock(transport, Dock.Right);
            whole.Children.Add(transport);
        }
        if (item.Options.Length > 1 && item.Switch is { } both1) // a choice, and whether it's used
        {
            var flip = Flat(SwitchFor(both1), item.Title + (both1 ? ", on" : ", off"), () => { Pick(rows.IndexOf(row), true); Run(item); }, 46, 28);
            flip.Margin = new Thickness(0, 0, 3, 0);
            DockPanel.SetDock(flip, Dock.Right);
            whole.Children.Add(flip);
        }
        if (item.Options.Length > 1)
        {
            right.Margin = new Thickness(8, 0, 6, 0);
            var pick = Flat(new StackPanel { Orientation = Orientation.Horizontal, Children = { right, Draw(Glyphs.More, 13, "Mut") } }, $"Change {item.Title}, {item.Right}", () => { Pick(rows.IndexOf(row), true); OptionMenu(row); }, double.NaN, 28);
            row.Pick = pick;
            pick.Margin = new Thickness(0, 0, 4, 0);
            DockPanel.SetDock(pick, Dock.Right);
            whole.Children.Add(pick);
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
            row.Box.MouseWheel += (_, e) => { row.Slider.Value += e.Delta > 0 ? 2 : -2; e.Handled = true; };
        }
        if (item.TogglePin != null)
        {
            var pin = Flat(Draw(Glyphs.Pin, 15, item.Pinned ? "Text" : "Mut"), (item.Pinned ? "Unpin " : "Pin ") + item.Title, () => item.TogglePin(), 30, 28);
            pin.Margin = new Thickness(0, 0, 5, 0);
            pin.Opacity = item.Pinned ? 0.85 : 0;
            row.Pin = pin;
            DockPanel.SetDock(pin, Dock.Right);
            whole.Children.Add(pin);
        }
        whole.Children.Add(press);

        if (item.Chips)
        {
            var chips = Chips(item);
            var both = new StackPanel { Background = Brushes.Transparent };
            var grid = (Grid)row.Box.Child;
            grid.Children.Remove(whole);
            both.Children.Add(whole);
            both.Children.Add(chips);
            grid.Children.Insert(0, both);
            row.Box.Height = double.NaN;
            chips.Background = Brushes.Transparent;
            chips.MouseLeftButtonUp += (_, _) => Run(item);
        }
        if (item.Heading != null)
        {
            var head = Text(item.Heading, 12, "Mut");
            head.Margin = new Thickness(11, 11, 0, 5);
            if (item.HeadRun is { } change)
            {
                var gear = Flat(Draw(Glyphs.Gear, 13, "Mut"), "Choose what's here", change, 22, 20);
                (gear.Focusable, gear.Margin) = (false, new Thickness(3, 6, 0, 0));
                into.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { head, gear } });
            }
            else into.Children.Add(head);
        }
        Listen(row, press);
        if (view == Home && Query == "" && item.AppId != null)
            Reorder.Attach(row.Box, list, () => rows.Where(r => r.Item.AppId != null && !r.Item.Cell).Select(r => (FrameworkElement)r.Box).ToList(), true, () => cfg.Animate, DropPin, () => Render(false));
        if (item.Pinned && view is not (Clipboards or NotesPage))
        {
            List<FrameworkElement> Pins() => rows.Where(r => r.Item.Pinned).Select(r => (FrameworkElement)r.Box).ToList();
            Reorder.Attach(row.Box, list, Pins, true, () => cfg.Animate, MoveTrayPin, () => Render(false));
        }
        if (item.Sorted) Reorder.Attach(row.Box, list, () => rows.Where(r => r.Item.Sorted).Select(r => (FrameworkElement)r.Box).ToList(), true, () => cfg.Animate, MoveSorted, () => Render(false));
        rows.Add(row);
        into.Children.Add(row.Box);
    }

    const double BigHeight = 66;
    const string PressKeys = "Press the keys";

    /// A line to read. It isn't one of the rows, so the keys and the mouse go past it.
    void AddSays(Item item)
    {
        if (item.Heading != null)
        {
            var head = Text(item.Heading, 12, "Mut");
            head.Margin = new Thickness(11, 11, 0, 5);
            into.Children.Add(head);
        }
        var words = Text(item.Title + (item.By == "" ? "" : ". " + item.By), 13, item.Glyph != null ? "Text" : "Mut");
        (words.TextWrapping, words.LineHeight) = (TextWrapping.Wrap, 19);
        var line = new DockPanel { Margin = new Thickness(11, 9 + (item.Gap ? 6 : 0), 11, 9) };
        if (item.Glyph != null)
        {
            var icon = Draw(item.Glyph, 19, "Mut");
            icon.Margin = new Thickness(0, 0, 17, 0);
            DockPanel.SetDock(icon, Dock.Left);
            line.Children.Add(icon);
        }
        line.Children.Add(words);
        AutomationProperties.SetName(line, words.Text);
        into.Children.Add(line);
        saying += (saying == "" ? "" : ". ") + words.Text;
    }
    string saying = "", saidOn = ""; // the lines on this page, for a screen reader. It hears them once

    /// The mouse on a row: moving over it selects it, a click runs it, a right-click shows its menu.
    void Listen(Row row, Button press)
    {
        int index = rows.Count;
        // Only a real mouse movement selects: rows appearing under a still pointer shouldn't.
        Point? last = null;
        row.Box.MouseMove += (_, e) =>
        {
            var p = e.GetPosition(this);
            if (last is { } l && l != p && selected != index) Pick(index, true);
            last = p;
        };
        press.Click += (_, _) => { if (PickClick(index, row.Item)) { Pick(index, true); return; } Pick(index, true); Run(row.Item); };
        row.Box.MouseRightButtonUp += (_, e) => { Pick(index, true); ItemMenu(row.Box, row.Item); e.Handled = true; };
    }

    // ---------- pictures side by side ----------
    int Across => OfShots ? ShotsAcross : view == Options ? 3 : view == Inside ? 5 : 12;
    UniformGrid? cells; // the one being filled

    void AddCell(Item item)
    {
        if (item.Heading != null)
        {
            var head = Text(item.Heading, 12, "Mut");
            head.Margin = new Thickness(11, 11, 0, 5);
            into.Children.Add(head);
            cells = null;
        }
        if (cells == null) into.Children.Add(cells = new UniformGrid { Columns = Across });
        var face = item.Picture != null ? item.Picture() : FileIcon(item, 28);
        (face.HorizontalAlignment, face.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        var press = new Button { Style = Res("Row"), Height = OfShots ? 126 : view == Options ? 96 : view == Inside ? 72 : 46, HorizontalContentAlignment = HorizontalAlignment.Center, Content = face };
        AutomationProperties.SetName(press, item.Title);
        var row = new Row { Item = item, Mark = new Border(), Spoken = item.Title, Box = new Border { CornerRadius = new CornerRadius(8), Child = press }, Title = Text(item.Title, 14, "Text"), By = Text("", 14, "Mut"), Right = Text("", 13, "Mut") };
        Listen(row, press);
        if (OfShots && item.FilePath is { } file) Draggable(row.Box, file);
        if (view == Home && item.AppId != null)
            Reorder.Attach(row.Box, list, () => rows.Where(r => r.Item.Cell).Select(r => (FrameworkElement)r.Box).ToList() is var line && line.Count <= Across ? line : [], false, () => cfg.Animate, DropPin, () => Render(false));
        rows.Add(row);
        cells.Children.Add(row.Box);
    }

    /// Up or down. Among pictures that's a whole line, keeping the column.
    void Step(int by)
    {
        (int first, int last) Block(int i)
        {
            int a = i, z = i;
            while (a > 0 && rows[a].Item.Heading == null && rows[a - 1].Item.Cell) a--;
            while (z < rows.Count - 1 && rows[z + 1].Item.Cell && rows[z + 1].Item.Heading == null) z++;
            return (a, z);
        }
        int column = 0, to;
        if (rows[selected].Item.Cell)
        {
            var (a, z) = Block(selected);
            column = (selected - a) % Across;
            to = selected + by * Across;
            if (to >= a && to <= z) { Pick(to); return; }
            if (by > 0 && (selected - a) / Across < (z - a) / Across) { Pick(z); return; }
            to = by > 0 ? z + 1 : a - 1;
        }
        else to = selected + by;
        to = (to + rows.Count) % rows.Count;
        if (rows[to].Item.Cell)
        {
            var (a, z) = Block(to);
            to = Math.Min(z, (by > 0 ? a : a + (z - a) / Across * Across) + column);
        }
        Pick(to);
    }

    /// "Alt Shift 1" as three keys.
    StackPanel Caps(string keys)
    {
        var res = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var parts = new List<string>();
        while (System.Text.RegularExpressions.Regex.Match(keys, "^(Ctrl|Alt|Shift|Win) (.+)$") is { Success: true } m) { parts.Add(m.Groups[1].Value); keys = m.Groups[2].Value; }
        foreach (var k in parts.Append(keys))
        {
            var t = Text(k, 11.5, "Text");
            (t.Opacity, t.HorizontalAlignment) = (0.85, HorizontalAlignment.Center);
            t.Margin = new Thickness(7, 0, 7, 0);
            var edge = new Border { CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(1), Opacity = 0.3 }; // seen on any row, selected or not
            edge.SetResourceReference(Border.BorderBrushProperty, "Text");
            var cap = new Grid { MinWidth = 22, Height = 21, Margin = new Thickness(4, 0, 0, 0), Children = { edge, t } };
            res.Children.Add(cap);
        }
        return res;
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
        blank.SetResourceReference(Border.BackgroundProperty, "Tile");
        void Fill(BitmapSource s) { ShowIcon(img, s); blank.Visibility = Visibility.Collapsed; }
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
        m = Settled(m);
        bool cameOrWent = media == null != (m == null);
        media = m;
        if (m != null)
        {
            playIcon.Data = Geometry.Parse(m.Playing ? Glyphs.Pause : Glyphs.Play);
            if (shownArt == null || !ReferenceEquals(shownArt, m.Art)) ShowArt(m.Art);
            ShowGlow();
            ShowKeys();
        }
        if (cameOrWent) { Refresh(view == Home && Query == ""); return; }
        if (m != null) miniTitle.Text = m.Title;
        if (peekOn == MusicPeek) PeekMusic();
        var row = rows.FirstOrDefault(r => r.Item.IsMedia);
        if (row == null || m == null) return;
        if (row.Song != null) row.Song.Text = m.Title;
        row.By.Text = m.Artist;
        if (awaitingConfirm == null) ShowHints();
    }

    /// While something plays, the cover's colors wash down from the top, and at rest a line along the bottom shows how far in you are.
    Brush? floatOf;
    void ShowGlow()
    {
        bool sounds = media != null && cfg.ShowMusic, on = sounds && cover != null && cfg.CoverColors < 2;
        if (on)
        {
            var ground = ((SolidColorBrush)Application.Current.Resources["Bg"]).Color;
            var want = (shownArt, ground.R < 128);
            if (painted != want)
            {
                wash.Background = new ImageBrush(cover!.Paint(ground, want.Item2)) { Stretch = Stretch.Fill };
                painted = want;
            }
            wash.BeginAnimation(OpacityProperty, null);
            wash.Opacity = 1;
            // Menus and panels under the bar have its colors too, a bit quieter.
            if (floatOf != wash.Background) (floatOf, Application.Current.Resources["Float"]) = (wash.Background, new ImageBrush(((ImageBrush)wash.Background).ImageSource) { Stretch = Stretch.Fill, Viewbox = new Rect(0, 0.2, 1, 0.8) });
        }
        else if (floatOf != null || !ReferenceEquals(Application.Current.Resources["Float"], Application.Current.Resources["Bg"])) (floatOf, Application.Current.Resources["Float"]) = (null, Application.Current.Resources["Bg"]); // only when it changes: everything on show looks its colors up again
        if (on) { }
        else if (wash.Opacity == 1 && open && cfg.Animate) wash.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(140)));
        else if (!open || !cfg.Animate) { wash.BeginAnimation(OpacityProperty, null); wash.Opacity = 0; }
        // Gray text and lines get lost on color.
        Look.Quiet(Application.Current.Resources, ((SolidColorBrush)Application.Current.Resources["Bg"]).Color.R < 128, on);
        hint.SetResourceReference(TextBlock.ForegroundProperty, on ? "Text" : "Mut");
        hint.Opacity = on ? 0.86 : 1;
        foreach (var line in new[] { dock, listArea })
            if (on) line.BorderBrush = new SolidColorBrush(painted.dark ? Color.FromArgb(34, 255, 255, 255) : Color.FromArgb(28, 0, 0, 0));
            else line.SetResourceReference(Border.BorderBrushProperty, "Line");
        SetTone(((SolidColorBrush)Application.Current.Resources["Bg"]).Color.R < 128);
        var mark = on && cover!.Accent(painted.dark) is { } accent ? new SolidColorBrush(accent) : (SolidColorBrush)Application.Current.Resources["Text"];
        if ((Application.Current.Resources["Mark"] as SolidColorBrush)?.Color != mark.Color) Application.Current.Resources["Mark"] = mark;
        progress.SetResourceReference(Border.BackgroundProperty, on ? "Mark" : "Mut");
        if (!BarOnly || !sounds) { seek.Visibility = Visibility.Collapsed; if (pointed != Spot.None) { pointed = Spot.None; ShowPointed(); } }
        progress.Visibility = sounds && BarOnly ? Visibility.Visible : Visibility.Collapsed;
        ShowProgress();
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
    /// Confirm: shown after a first press; only a second one runs it.
    sealed record Entry(string Text, Action Run, bool Ticked = false, string? Confirm = null, bool Gap = false, string Key = "", string? Glyph = null)
    {
        public static implicit operator Entry((string text, bool ticked, Action run) t) => new(t.text, t.run, t.ticked);
    }

    static string? EntryGlyph(string text) => text switch
    {
        "Lock" => Glyphs.Lock, "Sleep" => Glyphs.Moon, "Restart" => Glyphs.Again, "Shut down" => Glyphs.Power, "Sign out" => Glyphs.Leave,
        "Open" or "Switch" or "Show" or "Start" or "Next" or "Try it" => Glyphs.Out, "Do it" or "Use" or "Check off" or "Not done" => Glyphs.Check, "Run" => Glyphs.Play, "Search" => Glyphs.Search, "Run without a window" or "Show its window" => Glyphs.Windows, MakeSnip => Glyphs.Caret, MakeCommand => Glyphs.Plus, "Open the file" => Glyphs.File, "Open the folder" => Glyphs.Folder, "Set a shortcut" or "Change its shortcut" => Glyphs.Bar, "Remove it" => Glyphs.Trash, "Always do this for it" => Glyphs.Pin, "Set" or "Cap" => Glyphs.Check, "Change what it's told" => Glyphs.Pencil, "Back to the original" => Glyphs.Again, SeeTold => Glyphs.Info, "Remind me" => Glyphs.Clock, "Add it to Todoist" => Glyphs.Plus, "Copy the link" => Glyphs.Copy, "Search the web for it" => Glyphs.Web, "Paste where you were" => Glyphs.Clip, "Save it as a note" => Glyphs.File, "Compare with Google" => Glyphs.Web,  "Start again" or "Update to how things are now" => Glyphs.Again, "Put it back" => Glyphs.Back, "Edit" => Glyphs.Pencil, NewWindow => Glyphs.Plus, ShowTaskbar => Glyphs.Windows, "Run as administrator" => Glyphs.Shield, "Pin" or "Unpin" => Glyphs.Pin,
        "Paste with Enter" => Glyphs.Clip, "Sum it up" => Glyphs.Spark, "Ask about it" => Glyphs.Chat, "Copy the chat" => Glyphs.Copy, "Show the answer first" => Glyphs.Chat, "Set a shortcut" or "Change the shortcut" => Glyphs.Keys, "Set a short name" or "Change the short name" => Glyphs.Letter, "Hide from search" => Glyphs.Cross, "Show in search" => Glyphs.Check, "About this command" => Glyphs.Info, "Stop putting this first" => Glyphs.Again,
        "Open the link" => Glyphs.Out, "Write to them" => Glyphs.Chat, "Copy the text in it" or "Copy the words" => Glyphs.Scan, "Put back" => Glyphs.Back, "Open in a new tab" => Glyphs.Out, "Delete for good" => Glyphs.Trash, "Edit, then paste" => Glyphs.Pencil, "Name it" or "Rename it" => Glyphs.Letter,
        "Move up" or "Move down" or "Move left" or "Move right" or "Move to the top" => Glyphs.Swap, "Show in folder" => Glyphs.Folder, "Copy path" or "Copy" => Glyphs.Copy, _ when text == "Forget" || text.StartsWith("Forget the last ") || text == "Forget all but the pinned" => Glyphs.Trash, "Paste" => Glyphs.Clip,
        "Close window" or "Hide from this list" or "Quit" => Glyphs.Cross, "Minimize" => Glyphs.Less, Renew => Glyphs.Again, ForceQuit => Glyphs.Stop, "Cut" => Glyphs.Cut, "Select all" => Glyphs.Scan, "Turn off" => Glyphs.Cross, "Run as a different user" => Glyphs.Shield, "Open with" => Glyphs.Out, "Copy the file" or "Copy the folder" or "Copy name" => Glyphs.Copy, TerminalHere => Glyphs.Code, "Hide from the clock" or "Keep by the clock" => Glyphs.Pin, "Show the app's own menu" => Glyphs.More, "Rename" => Glyphs.Letter, "Choose an icon" => Glyphs.Output, _ => text.StartsWith("Put back") || text.StartsWith("Back to ") ? Glyphs.Back : text.StartsWith("Never keep from ") ? Glyphs.Lock : text.StartsWith("Uninstall") || text is "Delete" or "Remove" or "Clear all" or "Clear all but the pinned" ? Glyphs.Trash : null
    };

    /// What can't be brought back: red, and together at the end of a menu.
    static bool Lost(string? picture) => picture is Glyphs.Trash or Glyphs.Stop;

    void PowerMenu(FrameworkElement at, PlacementMode where)
    {
        var by = Commands().ToDictionary(c => c.Title);
        Entry Of(string name, bool gap = false, string key = "") => new(name, () => { if (by[name].Run!()) Dismiss(false); }, Confirm: by[name].Confirm != null ? "Press again to " + name.ToLowerInvariant() : null, Gap: gap, Key: key);
        ShowMenu(at, [Of("Lock", key: "Win L"), Of("Sleep"), Of("Restart", true), Of("Shut down"), Of("Sign out")], where);
    }

    FrameworkElement? menuAt, closedByPress;
    long menuClosed = -1000;
    const double BarGap = 9, MenuTop = 8, MenuSide = 16; // the empty edge a menu has above and beside it, for its shadow

    void ShowMenu(FrameworkElement at, IEnumerable<Entry> entries, PlacementMode where, Action? after = null)
    {
        if (closedByPress == at) { closedByPress = null; return; }
        menuAt = at;
        var m = new ContextMenu { PlacementTarget = at, Placement = where, FontFamily = FontFamily, HorizontalOffset = -16, VerticalOffset = where == PlacementMode.Top ? 18 : -4 }; // its shadow needs a margin
        if (where == PlacementMode.Custom) // lined up with the right edge of what it belongs to
        {
            m.HorizontalOffset = 0;
            m.CustomPopupPlacementCallback = (size, target, _) => [new(new Point(target.Width - size.Width + 16 * size.Width / Math.Max(1, m.ActualWidth), target.Height), PopupPrimaryAxis.Horizontal)];
        }
        else if (where == PlacementMode.Bottom && BarOnly && at.IsDescendantOf(shell)) // under the bar, in the middle of its icon, like the panels there
        {
            (m.Placement, m.HorizontalOffset, m.VerticalOffset) = (PlacementMode.Custom, 0, 0);
            var spot = at.TransformToAncestor(stage).TransformBounds(new Rect(at.RenderSize));
            double bottom = shell.TranslatePoint(new Point(0, shell.ActualHeight), stage).Y;
            m.CustomPopupPlacementCallback = (size, _, _) =>
            {
                double s = VisualTreeHelper.GetDpi(this).DpiScaleX, wide = size.Width / s;
                double left = Math.Clamp(spot.X + spot.Width / 2 - wide / 2, -MenuSide, Math.Max(-MenuSide, stage.ActualWidth - wide + MenuSide)); // never past the bar's own edges
                return [new(new Point((left - spot.X) * s, (bottom + BarGap - MenuTop - spot.Y) * s), PopupPrimaryAxis.Horizontal)];
            };
        }
        Look.Plain(m.Resources);
        entries = entries.ToList();
        bool pictures = entries.Any(e => (e.Glyph ?? EntryGlyph(e.Text)) != null);
        foreach (var e in entries)
        {
            string? picture = e.Glyph ?? EntryGlyph(e.Text);
            var label = new TextBlock { Text = e.Text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 3, 0) }; // as much room after the words as before the icons, so the menu looks as centered as it is
            var icon = new Grid { Width = 16, Height = 16, Margin = new Thickness(0, 0, 11, 0) };
            bool gone = Lost(picture);
            if (gone) label.SetResourceReference(TextBlock.ForegroundProperty, "Bad"); // it can't be brought back
            if (picture is { } g) icon.Children.Add(Draw(g, 15, gone ? "Bad" : "Mut"));
            var key = Text(e.Key, 12, "Mut");
            key.Margin = new Thickness(e.Key == "" ? 0 : 18, 0, 0, 0);
            DockPanel.SetDock(icon, Dock.Left);
            DockPanel.SetDock(key, Dock.Right);
            var i = new MenuItem { Header = new DockPanel { Children = { icon, key, label } }, IsChecked = e.Ticked, StaysOpenOnClick = e.Confirm != null, Margin = new Thickness(0, e.Gap ? 7 : 0, 0, 0) };
            AutomationProperties.SetName(i, e.Text);
            DateTime? first = null;
            i.Click += (_, _) =>
            {
                if (e.Confirm != null && first == null) { first = DateTime.Now; label.Text = e.Confirm; Announce(e.Confirm); return; }
                if (first is { } f && DateTime.Now - f < TimeSpan.FromMilliseconds(350)) return; // a held key isn't a second press
                m.IsOpen = false;
                e.Run();
            };
            i.LostKeyboardFocus += (_, _) => { if (first != null) { first = null; label.Text = e.Text; } };
            if (!pictures) icon.Visibility = Visibility.Collapsed;
            m.Items.Add(i);
        }
        if (m.Items.Count == 0) return;
        if (m.Items.Count > 1) Finds(m, entries.Select(e => e.Text).ToList());
        m.Opened += (_, _) => (m.Items.OfType<MenuItem>().FirstOrDefault(i => i.IsChecked) ?? m.Items.OfType<MenuItem>().First(i => i.Focusable)).Focus();
        m.Closed += (_, _) =>
        {
            menuOpen = false;
            menuClosed = Environment.TickCount64;
            after?.Invoke();
            Dispatcher.BeginInvoke(() => { if (IsActive) box.Focus(); else if (!menuOpen) Dismiss(false); }, DispatcherPriority.Input);
        };
        menuOpen = true;
        m.IsOpen = true;
    }

    void BoxMenu()
    {
        bool some = box.SelectionLength > 0, paste = false;
        try { paste = Clipboard.ContainsText(); } catch (System.Runtime.InteropServices.COMException) { }
        var all = new List<Entry>();
        if (some) { all.Add(new("Cut", box.Cut, Key: "Ctrl X")); all.Add(new("Copy", box.Copy, Key: "Ctrl C")); }
        if (paste) all.Add(new("Paste", () => { box.Focus(); box.Paste(); }, Key: "Ctrl V"));
        if (box.Text != "" && box.SelectionLength < box.Text.Length) all.Add(new("Select all", box.SelectAll, Key: "Ctrl A"));
        ShowMenu(box, all, PlacementMode.MousePoint);
    }

    /// rest: only what the app's own menu in the bar doesn't have already.
    void ItemMenu(FrameworkElement at, Item item, bool rest = false)
    {
        void ShowMenu(FrameworkElement at, List<Entry> all, PlacementMode where)
        {
            if (rest) all.RemoveAll(e => e.Text is "Open" or "Switch" or "Quit" or "Pin" or "Unpin" or "Keep on top" || e.Text.StartsWith("Move "));
            if (!rest) MoreEntries(all, item);
            string typed = Query.ToLowerInvariant();
            if (item.Learn is { } pick && typed != "" && cfg.Usual(typed) == pick) all.Add(new("Stop putting this first", () => { cfg.Habits.Remove(typed); cfg.Save(); moved = false; Render(true); Say($"“{Short(typed)}” goes by the best match again"); }, Gap: true));
            if (all.Count == 0) { Say("Nothing more for this one"); return; }
            var lost = all.Skip(1).Where(e => Lost(e.Glyph ?? EntryGlyph(e.Text))).ToList();
            if (lost.Count > 0)
            {
                all.RemoveAll(lost.Contains);
                all.AddRange(lost.Select((e, n) => e with { Gap = n == 0 && all.Count > 1 }));
            }
            all[0] = all[0] with { Gap = false, Key = all[0].Text == item.Verb ? "Enter" : all[0].Key };
            if (Second(item) is { } also && all.FindIndex(x => x.Text == also.verb) is > 0 and var n) all[n] = all[n] with { Key = "Ctrl Enter" }; // the keys teach the faster way
            this.ShowMenu(at, all, where);
        }
                if (item.Options.Length > 1 && rows.FirstOrDefault(r => r.Item == item) is { } chosen) { OptionMenu(chosen); return; }
        if (OfShots && item.FilePath is { } chosenFile && picked.Contains(chosenFile)) { PickedMenu(at); return; }
        if (item.SceneOf is { } scene) { SceneMenu(at, item, scene); return; }
        if (item.More is { } extra)
        {
            var all = extra.Select(x => new Entry(x.text, x.run, Confirm: x.text == "Delete" ? "Press again to delete" : null)).Prepend(new Entry(item.Verb, () => Run(item))).ToList();
            // A window's menu has everything its app's own row would, since that row isn't shown while it's open.
            if (item.AppOf?.Invoke() is { } owner) AppEntries(all, owner.Id, owner.Name, owner.Path);
            ShowMenu(at, all, PlacementMode.Bottom);
            return;
        }
        if (outputs.FirstOrDefault(o => o.Id == item.OutputId) is { } dev)
        {
            ShowMenu(at,
            [
                ("Use", dev.Current, () => Run(item)),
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
        if (item.AppId == null && item.FilePath == null) { if (item.Run != null && item.Learn != null) ShowMenu(at, [(item.Verb, false, () => Run(item))], PlacementMode.Bottom); return; }
        var e = new List<Entry> { (item.Verb, false, () => Run(item)) };
        if (item.AppId is { } id && !IsThing(id))
        {
            if (item.Verb != "Open" && apps.FirstOrDefault(a => a.Id == id) is { } app) e.Add((NewWindow, false, () => Another(app)));
            AppEntries(e, id, item.Title, item.IconPath);
        }
        if (item.FilePath is { } f)
        {
            e.Add(("Show in folder", false, () => { Shell.Reveal(f); Dismiss(false); }));
            FileEntries(e, f);
        }
        ShowMenu(at, e, PlacementMode.Bottom);
    }

    /// What can be done with an app, open or not.
    void AppEntries(List<Entry> e, string id, string name, string? path)
    {
        bool game = id.StartsWith(Steam.Run);
        if (apps.FirstOrDefault(a => a.Id == id) is { } self && this.windows.Where(w => OpenWindows.Belongs(w, self)).ToList() is { Count: > 0 } mine) 
        {
            e.Add(("Quit", false, () => QuitApp(name, mine)));
            e.Add((Renew, false, () => RenewApp(self, mine)));
            e.Add(new(ForceQuit, () => EndApp(name, mine), Confirm: "Press again to force quit. Unsaved work is lost"));
            e.Add(("Minimize", false, () => { foreach (var w in mine) OpenWindows.Down(w.Handle); Dismiss(false); }));
        }
        string exe = path == null ? "" : game ? Steam.Folder(id) : Shell.Program(path, name);
        bool windows = exe.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\", StringComparison.OrdinalIgnoreCase) || name == "File Explorer"; // comes with it, and stays
        if (!game && path != null && name != "File Explorer") e.Add(("Run as administrator", false, () => { Count(id); if (Shell.Open(path, true)) Dismiss(false); else Say($"Couldn\'t open {name}. It may have been moved or removed"); }));
        if (!game && path != null && !path.Contains('!') && !windows) e.Add(("Run as a different user", false, () => { Count(id); if (Shell.OpenAs(path, "runasuser")) Dismiss(false); else Say("Windows can't do that for " + name); }));
        PinEntries(e, id, name);
        // A pin for the app and one for its icon in the tray are two things, so both can be found here.
        if (cfg.AsTaskbar && Tray.Icons.FirstOrDefault(i => TrayWords(i).name == name) is { } small)
        {
            bool there = TrayPinned().Contains(small);
            e.Add((there ? "Hide its icon by the clock" : "Keep its icon by the clock", false, () => { PinTray(small, there ? null : TrayPinned().Count); Say(there ? "It's behind the arrow now" : "It's by the clock now"); }));
        }
        if (path == null) return;
        if (exe != "") e.Add(new("Show in folder", () => { if (game) Shell.Open(exe); else Shell.Reveal(exe); Dismiss(false); }, Gap: true));
        if (windows) return;
        var remove = game ? null : Remover.Find(name, exe);
        if (game) e.Add(new("Uninstall", () => { Shell.Open("steam://uninstall/" + id[Steam.Run.Length..]); Leaving(id, name, "", false); Dismiss(false); })); // Steam asks for itself
        else if (remove != null) e.Add(new("Uninstall", () => { if (Remover.Run(remove)) { Leaving(id, name, exe, true); Dismiss(false); } else Say("Couldn't start the uninstaller"); }, Confirm: "Press again to uninstall", Gap: exe == ""));
        else e.Add(new("Uninstall in settings", () => { Shell.Open("ms-settings:appsfeatures"); Leaving(id, name, exe, false); Dismiss(false); }, Gap: exe == ""));
    }

    // ---------- updates ----------
    /// When you ask, only looks.
    async void CheckForUpdate()
    {
        if (updating) return;
        updateState = "Checking";
        Refresh(InSettings || Query != "");
        try
        {
            var found = await Updates.Check(cfg.TestVersions);
            if (updating) return;
            Found(found, found != null && await Updates.Have(found));
            updateState = update != null ? "" : $"{Updates.Current} is the newest";
            if (update != null && !ready) { nextLook = default; KeepUpToDate(true); } // gets it already, so there's no wait once you say yes
        }
        catch (Exception ex)
        {
            Log.Write("update check", ex);
            updateState = "Couldn't reach GitHub";
        }
        Refresh(InSettings || Query != "");
    }

    /// One that was found stays found. GitHub can still name the version before it for a while.
    void Found(Release? found, bool got) { if (found == null || update != null && found.Version < update.Version) return; (update, ready) = (found, got || ready && update?.Version == found.Version); }

    /// By itself: looks every four hours and downloads what it finds, but never during a full-screen game. Installing is always up to you.
    async void KeepUpToDate(bool asked = false)
    {
        if (cfg.AskForUpdates && !asked || updating || quiet || DateTime.Now < nextLook || WinKey.GameIsFullScreen()) return;
        quiet = true;
        nextLook = DateTime.Now.AddMinutes(30); // sooner than usual when it doesn't work
        try
        {
            var found = await Updates.Check(cfg.TestVersions);
            bool got = false;
            if (found == null) await Task.Run(Updates.CleanUp);
            else if (await Updates.Have(found)) got = true;
            else if (!await Task.Run(Updates.Metered))
                try { await Updates.Fetch(found); got = true; }
                catch (Exception ex) { Log.Write("update download", ex); }
            if (found == null || got) nextLook = DateTime.Now.AddHours(4);
            if (updating) return;
            var was = (update?.Version, ready);
            Found(found, got);
            if (was == (update?.Version, ready)) return;
            updateState = "";
            Refresh(InSettings || view == Home);
        }
        catch (Exception ex) { Log.Write("update check", ex); }
        finally { quiet = false; }
    }

    string UpdateSays() => update == null ? "" : updating ? $"Updating to {update.Version}. {updateState}" : $"Update {update.Version} is {(ready ? "ready" : "available")} in settings";

    /// Said once for each version, until Winnow closes. After that, there's only the sign in the bar.
    bool TellsUpdate
    {
        get
        {
            if (update == null || view != Home) return false;
            if (updating) return true;
            if (cfg.UpdateTold == update.Version.ToString()) return false;
            if (!BarOnly) told1 = true;
            return true;
        }
    }
    bool told1;

    /// The sign for it in the bar. How far it is, once it's on its way.
    void ShowUpdate()
    {
        barUpdate.Visibility = update != null ? Visibility.Visible : Visibility.Collapsed;
        if (update == null) return;
        string far = updating ? updateState.Split(' ')[^1] is { } p && p.EndsWith('%') ? p : "…" : "";
        if (barUpdate.Tag as string != far)
        {
            barUpdate.Tag = far;
            barUpdate.Content = far == "" ? Draw(Glyphs.Down, 16, "Text", 2.2) : Text(far, 13, "Text");
            barUpdate.Width = far == "" ? 32 : 46;
        }
        AutomationProperties.SetName(barUpdate, updating ? UpdateSays() : ready ? $"Restart Winnow to update to {update.Version}" : $"Update {update.Version} is available");
    }

    /// Closing Winnow doesn't stop it, and this says so.
    void StillUpdating()
    {
        if (updating) ProgressTab.Show("Updating Winnow", () => -1, () => "It opens again when it's done", () => !updating, Open);
    }

    async void InstallUpdate(Release r)
    {
        if (updating) return;
        updating = true;
        void Tell(string s)
        {
            updateState = s;
            if (rows.FirstOrDefault(x => x.Item.Key == "update") is { } row) row.Right.Text = s;
            if (notice == "" && view == Home) status.Text = UpdateSays();
            ShowUpdate();
        }
        Render(false);
        Tell(ready ? "Restarting" : "Downloading");
        try
        {
            IProgress<int> progress = new Progress<int>(p => { if (updating) Tell($"Downloading, {p}%"); });
            Updates.Progress = progress.Report;
            await Updates.Fetch(r);
            await Task.Run(() => Updates.Launch(r));
            Application.Current.Shutdown(); // the installer opens the new version when it's done
        }
        catch (Exception ex)
        {
            Log.Write("update", ex);
            updating = ready = false;
            updateState = "Didn't work. Try again";
            WantsTab.Tidy();
            if (!open) Notice.Ask("The update didn't work", _ => "Winnow is still the version it was", 15, () => { }, ("OK", null), ("Try again", () => InstallUpdate(r)));
            Refresh(InSettings || Query != "");
        }
        finally { Updates.Progress = null; }
    }

    void ApplyTheme()
    {
        bool d = cfg.Theme == "dark" || cfg.Theme == "windows" && Config.WindowsIsDark;
        Look.Apply(Application.Current.Resources, d);
        if (Math.Abs(zoom.ScaleX - cfg.Zoom()) > 0.001) { zoom.ScaleX = zoom.ScaleY = cfg.Zoom(); Width = W * cfg.Zoom(); } // the size of text in Windows changed
    }

    // ---------- small building blocks ----------
    static Style Res(string key) => (Style)Application.Current.FindResource(key);

    static TextBlock Text(string s, double size, string color)
    {
        var t = new TextBlock { Text = s, FontSize = size, VerticalAlignment = VerticalAlignment.Center };
        t.SetResourceReference(TextBlock.ForegroundProperty, color);
        return t;
    }

    internal static Path Draw(string d, double size, string color, double weight = 1.9, bool filled = false)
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
        var b = new Button { Style = Res("Flat"), Content = content, Width = w, Height = h };
        AutomationProperties.SetName(b, name);
        b.Click += (_, _) => click();
        return b;
    }
}
