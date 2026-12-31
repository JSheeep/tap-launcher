using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Winnow;

/// The first start, the tips, and the shortcut for text you've selected.
sealed partial class Launcher
{
    // ---------- the welcome ----------
    internal static Brush Orange => orange;
    TourWindow? page, card;
    int step;       // 0 when there's no tour, then: 1 type something, 2 see everything, 3 close it and open it again
    int stepOpens;  // someone who just wants to use it shouldn't have to look at it forever
    bool closedOnce;
    string sawText = "";
    readonly DispatcherTimer nextStep = new();

    void BuildTour() => nextStep.Tick += (_, _) => { nextStep.Stop(); if (step is 1 or 2 && open) StepTo(step + 1); else if (step == 3 && open && BarOnly) { Dismiss(false); } };

    TourWindow Page(double width)
    {
        page?.Close();
        var w = page = new TourWindow(false, width, cfg.Zoom());
        w.Closed += (_, _) => { if (page == w) page = null; };
        w.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; w.Close(); } };
        return w;
    }

    Opening? opening;

    void Hello()
    {
        if (opening != null) { opening.Activate(); return; }
        if (page != null) { page.Activate(); return; }
        if (open) { Dismiss(false); Motion.Soon(Hello, 260); return; } // so it isn't in the picture this starts with
        var w = opening = new Opening(cfg.Zoom(), cfg.Animate, "One box for your apps, files and settings. Try three things and you know it. It takes a minute.", ("Show me", StartTour), ("I'll find my way", Alone));
        w.Closed += (_, _) => { opening = null; if (!w.Chose) Welcomed(); };
        w.Show();
        void Alone() { Welcomed(); Open(); Say("Type tips to see what it can do"); }
    }

    void Welcomed() { if (cfg.Welcomed == true) return; cfg.Welcomed = true; cfg.Save(); }

    void StartTour()
    {
        Welcomed(); // once is enough, also if it's never finished
        (stepOpens, closedOnce, step) = (0, false, 1);
        if (open) { view = Home; expanded = false; box.Text = ""; Render(true); ShowCard(); } else Open();
    }

    void StepTo(int to)
    {
        (step, stepOpens) = (to, 0);
        if (to == 3) { box.Text = ""; view = Home; expanded = false; Render(true); }
        ShowCard();
    }

    void EndTour() { step = 0; nextStep.Stop(); card?.Close(); card = null; }

    void ShowCard()
    {
        var old = card;
        card = null;
        if (step > 0 && open)
        {
            card = new TourWindow(true, W, cfg.Zoom());
            new System.Windows.Interop.WindowInteropHelper(card).Owner = hwnd; // always above Winnow, and so above what's dimmed behind it
            var (title, more) = step switch
            {
                1 => ("Type a few letters of any app", "Winnow finds apps, files, open windows and settings. [Enter] opens the one that's selected."),
                2 => (box.Text != "" ? "Press [Esc] to clear it, then [Down]" : "Now press [Down]", "That shows everything you have open and pinned, with sound and settings along the bottom."),
                _ => ("Press [Win] to close it, and again to open it", "That's all there is to it. The regular Start menu is still there, with Ctrl+Esc.")
            };
            card.Body.Children.Add(TourWindow.Line(title, 17, "Text", true));
            var says = TourWindow.Line(more, 14, "Mut");
            says.Margin = new Thickness(0, 4, 0, 12);
            card.Body.Children.Add(says);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Children = { TourWindow.Press("Skip the tour", 2, () => { EndTour(); Say("Type tips to see what it can do"); }), TourWindow.Press("Next", 0, () => { if (step < 3) StepTo(step + 1); else { Dismiss(false); Yours(); } }) } };
            foreach (Button b in buttons.Children) b.Focusable = false; // or a press gives the card the keyboard, and Winnow closes before it counts
            DockPanel.SetDock(buttons, Dock.Right);
            card.Body.Children.Add(new DockPanel { Children = { buttons, TourWindow.Dots(step - 1, 3) } });
            card.Show();
            card.Under(backdrop.Panel);
        }
        old?.Close();
    }

    /// Whenever something changed in Winnow: is this what the tour was waiting for?
    void TourSees()
    {
        if (step is not (1 or 2) || !open) return;
        bool did = step == 1 ? Query.Length > 1 && rows.Count > 0 : view == Home && !BarOnly && Query == "";
        if (did && nextStep.IsEnabled && sawText == Query) return;
        sawText = Query;
        nextStep.Stop();
        if (did) { nextStep.Interval = TimeSpan.FromMilliseconds(step == 1 ? 1500 : 2200); nextStep.Start(); } // time to look at it
    }

    void TourOpened()
    {
        if (step == 0) return;
        if (++stepOpens > 5) { EndTour(); return; }
        ShowCard();
        if (step == 3 && closedOnce) { nextStep.Stop(); nextStep.Interval = TimeSpan.FromMilliseconds(700); nextStep.Start(); }
    }

    void TourClosed(bool found)
    {
        if (step == 0) return;
        nextStep.Stop();
        card?.Close();
        card = null;
        if (step == 1 && found) (step, stepOpens) = (2, 0); // opened something, so that's done
        else if (step == 3 && closedOnce) Yours();
        else if (step == 3) closedOnce = true;
    }

    void Yours()
    {
        EndTour();
        var w = Page(620);
        Fill();
        w.Show();

        void Fill()
        {
            w.Body.Children.Clear();
            w.Body.Children.Add(TourWindow.Line("Make it yours", 22, "Text", true));
            var says = TourWindow.Line("All of this is in Settings too, so there's no wrong answer.", 14, "Mut");
            says.Margin = new Thickness(0, 2, 0, 12);
            w.Body.Children.Add(says);
            Flips("Start with Windows", "So the Windows key always opens it", Glyphs.Power, Config.StartsWithWindows, v => Config.StartsWithWindows = v);
            Flips("Replace the taskbar", "Your open apps move into the bar, and the taskbar goes away", Glyphs.Bar, cfg.AsTaskbar, SetTaskbar);
            Flips("Show music", "What's playing, with its cover and colors", Glyphs.Note, cfg.ShowMusic, v => cfg.ShowMusic = v);
            Flips("Show notifications", "Messages slide up on one line, instead of Windows' popups", Glyphs.Bell, cfg.News > 0, v => { cfg.News = v ? 1 : 0; cfg.OwnPopups = v; FollowToasts(true); });
            if (cfg.PictureKeys != 0) Row("Capture the screen", "A screenshot, its text or a video", Glyphs.Camera, Keys(cfg.PictureKeys));
            if (cfg.SelectKeys != 0) Row("Use text you've selected", "Ask Claude about it, look it up, convert it", Glyphs.Caret, Keys(cfg.SelectKeys));
            var tip = TourWindow.Line("Type [tips] in Winnow to see more", 13, "Mut");
            tip.VerticalAlignment = VerticalAlignment.Center;
            var done = TourWindow.Press("Done", 0, w.Close);
            done.Margin = default;
            DockPanel.SetDock(done, Dock.Right);
            w.Body.Children.Add(new DockPanel { Margin = new Thickness(0, 16, 0, 0), Children = { done, tip } });
        }
        static UIElement Keys(int k) => TourWindow.Line($"[{KeyName(k)}]", 14, "Mut");
        Button Row(string name, string more, string glyph, UIElement right)
        {
            var icon = Draw(glyph, 19, "Mut");
            icon.Margin = new Thickness(4, 0, 16, 0);
            icon.VerticalAlignment = VerticalAlignment.Center;
            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Text(name, 14, "Text"), Text(more, 13, "Mut") } };
            ((TextBlock)texts.Children[0]).FontWeight = FontWeights.Medium;
            ((TextBlock)texts.Children[1]).Margin = new Thickness(0, 3, 0, 0);
            DockPanel.SetDock(icon, Dock.Left);
            DockPanel.SetDock(right, Dock.Right);
            ((FrameworkElement)right).VerticalAlignment = VerticalAlignment.Center;
            var b = new Button { Style = Res("Row"), Height = 56, HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = new DockPanel { Children = { icon, right, texts } }, Margin = new Thickness(-10, 0, -6, 0) };
            AutomationProperties.SetName(b, name);
            w.Body.Children.Add(b);
            return b;
        }
        void Flips(string name, string more, string glyph, bool on, Action<bool> set)
        {
            var b = Row(name, more, glyph, SwitchFor(on));
            b.Focusable = true;
            b.Cursor = Cursors.Hand;
            AutomationProperties.SetName(b, name + (on ? ", on" : ", off"));
            b.Click += (_, _) => { set(!on); cfg.Save(); ApplyLayout(); Fill(); };
        }
    }

    void SetTaskbar(bool on)
    {
        cfg.AsTaskbar = on;
        if (on) { cfg.TaskbarHid = Taskbar.Tucked; cfg.Save(); Taskbar.Remove(); } else { Taskbar.Return(cfg.TaskbarHid); Tray.Stop(); Keeper.Stop(); }
    }

    // ---------- tips ----------
    const string Tips = "Tips";

    Item TourRow(bool gap = false) => new() { Key = "tip:tour", Title = "Take the tour", Glyph = Glyphs.Play, Gap = gap, Verb = "Start", Run = () => { Hello(); return false; } };

    IEnumerable<Item> TipRows()
    {
        Item Type(string what, string glyph, string typed, string? shown = null) => new() { Key = "tip:" + what, Keys = shown != null && cfg.PictureKeys != 0 && shown == KeyName(cfg.PictureKeys), Title = what, Glyph = glyph, Right = shown ?? typed, Verb = "Try it", Run = () => { view = Home; box.Text = typed; box.CaretIndex = typed.Length; return false; } };
        Item Know(string what, string glyph, string how) => new() { Key = "tip:" + what, Title = what, Glyph = glyph, Right = how, Verb = "", Keys = how == KeyName(cfg.SelectKeys) };
        string Or(string typed, int keys) => keys == 0 ? typed : KeyName(keys);
        var first = Type("Ask Claude something", Glyphs.Chat, "claude ", "claude, then your question");
        first.Heading = "When you want to";
        yield return first;
        yield return Type("Take a screenshot, select text or record", Glyphs.Camera, "screenshot", Or("screenshot", cfg.PictureKeys));
        if (cfg.SelectKeys != 0) yield return Know("Use text you've selected", Glyphs.Caret, KeyName(cfg.SelectKeys));
        yield return Type("Set a timer", Glyphs.Clock, "10m tea");
        yield return Type("Do two things at once, or for a while", Glyphs.Layers, "dark mode and volume 20", "dark mode and volume 20");
        yield return Type("Find a file by when you had it", Glyphs.File, "files i downloaded today", "files i downloaded today");
        yield return Type("Take back what you just did", Glyphs.Again, "undo");
        yield return Page(RulesPage, Glyphs.Spark, "Volume 20 while a game is open");
        yield return Type("Shut down later", Glyphs.Power, "shut down in 30m");
        yield return Type("Work something out", Glyphs.Calc, "15% of 240");
        yield return Type("See the weather", Weather.Glyph(2), "weather");
        yield return Type("Put in an emoji or a symbol", Glyphs.Smile, "emoji ", "emoji, then what it shows");
        yield return Type("Say it in Spanish, or in English", Glyphs.Swap, "translate ", "translate, then the words");
        yield return Type("Switch between speakers and headset", Glyphs.Speaker, "speakers");
        yield return Type("See messages without Windows' popups", Glyphs.Bell, "show notifications");
        yield return Type("Jot something down", Glyphs.File, "note ", "note, then what to remember");
        yield return Type("Turn a few letters into text, in any app", Glyphs.Caret, "when i type ", "when i type ;addr write …");
        yield return Type("Free up some space", Glyphs.Trash, "clean up");
        yield return Type("Bring back what you closed", Glyphs.Again, "reopen");
        yield return Type("Set up for a game in one go", Glyphs.Layers, "scene");
        yield return Type("Put a window in a corner or a third", Glyphs.Tiles, "put chrome in the top right", "put chrome in the top right");
        yield return Type("Save where your windows are", Glyphs.Tiles, "save this layout as work", "save this layout as work");
        yield return Know("Put two windows side by side", Glyphs.Screen, "Ctrl+click both in the bar");
        yield return Know("Mute one noisy app", Glyphs.Speaker, "Right-click it in the bar");
        yield return Know("Drop a file in another app", Glyphs.File, "Drag it, press Win, hold it there");
        yield return TourRow(true);
        yield return Page(ReportPage, Glyphs.Info, "");
        yield return new() { Key = "tip:guide", Title = "Read the whole guide", Glyph = Glyphs.Web, Right = "On GitHub", Run = () => Shell.Open("https://github.com/JSheeep/winnow/blob/main/docs/guide.md") };
    }

    // ---------- text you've selected, from anywhere ----------
    [DllImport("user32")] static extern uint GetClipboardSequenceNumber();
    static readonly HashSet<string> consoles = new(StringComparer.OrdinalIgnoreCase) { "WindowsTerminal", "cmd", "powershell", "pwsh", "conhost", "OpenConsole", "putty", "mintty", "wezterm-gui", "alacritty", "ConEmu64", "ConEmu", "Hyper", "Tabby" };
    bool grabbing;
    long ownClip; // until then, what's copied was only passing through

    void UseSelected()
    {
        if (open) { Dismiss(true); Motion.Soon(UseSelected, 200); return; } // what's selected is in the window behind this
        if (grabbing || page != null || opening != null || CaptureView.Showing) return;
        grabbing = true;
        var from = Native.GetForegroundWindow();
        var part = Others.Focused(from);
        Native.GetWindowThreadProcessId(from, out uint pid);
        bool console = consoles.Contains(System.IO.Path.GetFileNameWithoutExtension(Native.ProcessPath(pid))); // Ctrl+C stops things there
        string? had = null;
        if (!console) try { if (Clipboard.ContainsText()) had = Clipboard.GetText(); } catch (COMException) { }
        uint was = GetClipboardSequenceNumber();
        ownClip = Environment.TickCount64 + 2500;
        InBackground(() =>
        {
            if (console) return (Others.Selected(part), false);
            static bool Held() => new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C }.Any(k => (Native.GetAsyncKeyState(k) & 0x8000) != 0);
            for (int i = 0; Held() && i < 60; i++) Thread.Sleep(20); // the shortcut's own keys would turn it into something else
            if (Held() || Native.GetForegroundWindow() != from) return ("", false);
            Native.Send(Native.Key(0x11, false), Native.Key(0x43, false), Native.Key(0x43, true), Native.Key(0x11, true));
            for (int i = 0; i < 40; i++) { Thread.Sleep(15); if (GetClipboardSequenceNumber() != was) { Thread.Sleep(30); return ("", true); } }
            return ("", false);
        }, x =>
        {
            grabbing = false;
            var (t, copied) = x;
            if (copied)
            {
                for (int i = 0; i < 6; i++) try { t = Clipboard.ContainsText() ? Clipboard.GetText() : ""; break; } catch (COMException) { Thread.Sleep(30); }
                ownClip = Environment.TickCount64 + 1500;
                if (had != null) Copy(had); // back to what you had copied
            }
            string whole = t;
            t = string.Join(" ", t.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            if (t.Length > 2000) t = t[..2000];
            Open();
            if (t == "") { Say("Nothing was selected"); return; }
            Take(t, whole);
            box.Text = t;
            box.SelectAll();
        });
    }
}
