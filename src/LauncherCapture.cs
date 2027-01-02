using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Winnow;

/// Catching what's on the screen, and a few small things for the bar.
sealed partial class Launcher
{
    // ---------- shortcuts that work anywhere ----------
    [DllImport("user32")] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
    [DllImport("user32")] static extern bool UnregisterHotKey(IntPtr h, int id);

    const string PictureKeys = "Screenshot shortcut", TextKeys = "Select text shortcut", VideoKeys = "Record screen shortcut", SelectKeys = "Use selected text shortcut";
    static readonly string[] keyRows = [PictureKeys, TextKeys, VideoKeys, SelectKeys, ClipKeys, OverlayKeys];
    readonly HashSet<int> keysTaken = []; // another app was first
    string binding = ""; // the shortcut that's waiting for its keys

    int KeysFor(int i) => i switch { 0 => cfg.PictureKeys, 1 => cfg.TextKeys, 2 => cfg.VideoKeys, 4 => cfg.ClipKeys, 5 => cfg.OverlayKey, _ => cfg.SelectKeys };
    void SetKeys(int i, int k) { if (i == 0) cfg.PictureKeys = k; else if (i == 1) cfg.TextKeys = k; else if (i == 2) cfg.VideoKeys = k; else if (i == 4) cfg.ClipKeys = k; else if (i == 5) cfg.OverlayKey = k; else cfg.SelectKeys = k; }

    /// Alt+Shift+1 to 4: the same numbers as on the capture screen, and one more. Only once, and never over one you chose.
    void GiveKeys()
    {
        if (cfg.KeysGiven) return;
        for (int i = 0; i < 4; i++)
        {
            int k = 5 << 16 | 0x31 + i;
            if (KeysFor(i) == 0 && !Enumerable.Range(0, keyRows.Length).Any(n => KeysFor(n) == k)) SetKeys(i, k);
        }
        cfg.KeysGiven = true;
        cfg.Save();
    }

    /// False when another app already has one of them.
    bool ListenForKeys()
    {
        bool all = true;
        keysTaken.Clear();
        for (int i = 0; i < keyRows.Length; i++)
        {
            UnregisterHotKey(hwnd, i + 1);
            if (KeysFor(i) is not 0 and var k && !RegisterHotKey(hwnd, i + 1, (uint)(k >> 16) | 0x4000, (uint)(k & 0xFFFF))) { all = false; keysTaken.Add(k); Log.Write($"shortcut {KeyName(k)} is taken"); }
        }
        for (int i = 0; i < 60; i++) UnregisterHotKey(hwnd, OwnKeys + i);
        ownKeys = cfg.Shortcuts.Where(s => s.Keys != 0).Concat(cfg.Ways.Where(w => w.Value.Keys != 0).Select(w => new Shortcut { Word = "can:" + w.Key, Name = w.Key, Link = "can:", Keys = w.Value.Keys })).Take(60).ToList();
        for (int i = 0; i < ownKeys.Count; i++)
            if (ownKeys[i].Keys is var k && !RegisterHotKey(hwnd, OwnKeys + i, (uint)(k >> 16) | 0x4000, (uint)(k & 0xFFFF))) { all = false; keysTaken.Add(k); Log.Write($"shortcut {KeyName(k)} is taken"); }
        return all;
    }

    const int OwnKeys = 100;
    List<Shortcut> ownKeys = [];

    /// Starts waiting for the keys of one of your own commands.
    void BindOwn(Shortcut s)
    {
        binding = "own:" + s.Word;
        StopKeys();
        moved = true;
        Render(false);
        Say(""); Announce($"Press the keys for {s.Name}. Backspace for none, Escape to cancel");
    }

    void StopKeys()
    {
        for (int n = 1; n <= keyRows.Length; n++) UnregisterHotKey(hwnd, n); // so one that's in use can be pressed too
        for (int n = 0; n < 60; n++) UnregisterHotKey(hwnd, OwnKeys + n);
    }

    /// Its shortcut was pressed, maybe in the middle of a game. What it does happens without opening anything, when that's possible.
    void PressOwn(Shortcut s)
    {
        if (s.Link == "can:" && (s.Name.StartsWith(OfApp) || IsThing(s.Name))) { PressThing(s.Name); return; }
        if (s.Link == "can:") { if (Catalog.All.FirstOrDefault(c => c.Title == s.Name) is { } can) PressCan(can); return; }
        if (open) { Run(ShortcutItem(s)); return; }
        InBackground(() => (all: OpenWindows.All(), sounds: Audio.Outputs()), n =>
        {
            (windows, outputs) = (n.all, n.sounds);
            before = Native.GetForegroundWindow();
            bool say = Own.Kind(s.Link) == "say", asks = s.Link.Contains("%s");
            if (say && !asks && s.Pick == "" && Means(s.Link[Own.Say.Length..]) is { Run: { } run, Confirm: null, Opens: false } it)
            {
                if (run() && !Regex.IsMatch(it.Key, "^cap:not")) { if (!it.Key.StartsWith("obs:") && !NoteInGame(it.Key.StartsWith("cap:") ? Regex.Replace(it.Title, "^Cap .* at (.+) fps$", "Capped at $1") : Deeds(it))) CaughtTab.Show(Deeds(it), null, null); }
                return;
            }
            if (!say && !asks) { RunOwn(s, ""); return; }
            Open();
            Run(ShortcutItem(s));
        });
    }

    internal static string KeyName(int k)
    {
        if (k == 0) return "Not set";
        int mods = k >> 16;
        var key = KeyInterop.KeyFromVirtualKey(k & 0xFFFF);
        string name = key switch
        {
            Key.Snapshot => "Print Screen", >= Key.D0 and <= Key.D9 => (key - Key.D0).ToString(), >= Key.NumPad0 and <= Key.NumPad9 => "Num " + (key - Key.NumPad0), Key.Oem3 => "`", Key.OemMinus => "-", Key.OemPlus => "=",
            Key.OemComma => ",", Key.OemPeriod => ".", Key.OemQuestion => "/", Key.Oem1 => ";", Key.OemQuotes => "'", Key.OemOpenBrackets => "[", Key.Oem6 => "]", Key.Oem5 => "\\", Key.Return => "Enter", Key.Prior => "Page Up", Key.Next => "Page Down", _ => key.ToString()
        };
        return ((mods & 2) != 0 ? "Ctrl " : "") + ((mods & 1) != 0 ? "Alt " : "") + ((mods & 4) != 0 ? "Shift " : "") + ((mods & 8) != 0 ? "Win " : "") + name;
    }

    Item KeyRow(int i, string glyph) => new()
    {
        Key = keyRows[i], Title = keyRows[i], Glyph = glyph, Right = binding == keyRows[i] ? PressKeys : KeysFor(i) == 0 ? "Add" : KeyName(KeysFor(i)) + (keysTaken.Contains(KeysFor(i)) ? ", taken by another app" : ""), Verb = "Change", Keys = binding != keyRows[i] && KeysFor(i) != 0 && !keysTaken.Contains(KeysFor(i)),
        Run = () =>
        {
            binding = keyRows[i];
            StopKeys();
            moved = true;
            Render(false);
            Say(""); Announce("Press the keys. Backspace for none, Escape to cancel");
            return false;
        }
    };

    /// Takes the next keys for the shortcut that's being set.
    bool Bind(KeyEventArgs e)
    {
        if (binding == "") return false;
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.ImeProcessed or Key.DeadCharProcessed or Key.None) return true;
        var mine = binding.StartsWith("own:") ? cfg.Shortcuts.FirstOrDefault(s => s.Word == binding[4..]) : null;
        string can = binding.StartsWith("can:") ? binding[4..] : "";
        int i = Array.IndexOf(keyRows, binding), was = can != "" ? cfg.Ways.GetValueOrDefault(can)?.Keys ?? 0 : mine?.Keys ?? KeysFor(i), now = was;
        void Set(int k) { if (can != "") { OwnWay(can).Keys = k; KeepWays(); } else if (mine != null) mine.Keys = k; else SetKeys(i, k); }
        var mods = Keyboard.Modifiers;
        if (key is Key.Back or Key.Delete && mods == ModifierKeys.None) now = 0;
        else if (key != Key.Escape)
        {
            if ((mods & ~ModifierKeys.Shift) == 0 && key is not (Key.Snapshot or Key.Pause or >= Key.F1 and <= Key.F24)) { Say("Add Ctrl or Alt, or it would get in the way of typing"); return true; }
            now = (int)mods << 16 | KeyInterop.VirtualKeyFromKey(key);
            // Pressed a second time, it moves here.
            if (Holder(now, i, mine, can) is { } other)
            {
                if (now != wantedKeys) { wantedKeys = now; Say($"{other.name} has that. Press again to use it here"); return true; }
                other.letGo();
            }
        }
        wantedKeys = 0;
        Set(now);
        binding = "";
        ListenForKeys();
        bool ok = now == 0 || !keysTaken.Contains(now);
        if (!ok && now != was) { Set(was); ListenForKeys(); }
        cfg.Save();
        moved = true;
        Render(false);
        Say(!ok && now != was ? KeyName(now) + " is already taken by another app" : now == 0 ? "No shortcut" : now != was ? KeyName(now) + " is set" : "");
        return true;
    }

    int wantedKeys; // keys that something else here has

    (string name, Action letGo)? Holder(int keys, int i, Shortcut? mine, string can)
    {
        for (int n = 0; n < keyRows.Length; n++) if (n != i && KeysFor(n) == keys) { int at = n; return (Regex.Replace(keyRows[n], " shortcut$", ""), () => SetKeys(at, 0)); }
        if (cfg.Shortcuts.FirstOrDefault(s => s != mine && s.Keys == keys) is { } own) return (own.Name, () => own.Keys = 0);
        foreach (var (key, way) in cfg.Ways) if (key != can && way.Keys == keys) return (NameOfWay(key), () => way.Keys = 0);
        return null;
    }

    void LeaveBinding() { if (binding == "") return; binding = ""; wantedKeys = 0; ListenForKeys(); }

    // ---------- catching the screen ----------
    Recorder? recorder;
    RecordingTab? recording;

    IEnumerable<(Item item, string words)> Catches()
    {
        Item C(string name, string glyph, int keys, Action run) => new() { Key = "c:" + name, Learn = "c:" + name, Title = name, Glyph = glyph, Right = keys == 0 ? "" : KeyName(keys), Verb = "Start", Keys = true, Run = () => { Motion.Soon(run, 220); return true; } }; // once Winnow itself is out of the picture
        yield return (C("Screenshot", Glyphs.Camera, cfg.PictureKeys, () => Catch(Winnow.Catch.Picture)), "capture screen shot snip window area picture print");
        yield return (C("Select text", Glyphs.Scan, cfg.TextKeys, () => Catch(Winnow.Catch.Text)), "ocr read image capture words copy");
        yield return (C("Pick color", Glyphs.Half, 0, () => Catch(Winnow.Catch.Color)), "color picker eyedropper dropper hex code screen pixel colour");
        if (recorder == null) yield return (C("Record screen", Glyphs.Film, cfg.VideoKeys, () => Catch(Winnow.Catch.Video)), "video recording capture clip mp4");
        else yield return (new() { Key = "c:stop", Title = "Stop recording", Glyph = Glyphs.Film, Verb = "Stop", Run = () => { recorder?.Stop(); return true; } }, "video end finish screen");
    }

    void Catch(Catch what)
    {
        if (what == Winnow.Catch.Video && recorder != null) { recorder.Stop(); return; } // the same keys again
        if (CaptureView.Showing) { CaptureView.Open(what, Caught); return; }
        CaptureView.Open(what, Caught);
    }

    void Caught(Catch what, Native.Rc r, BitmapSource picture)
    {
        if (what == Winnow.Catch.Picture) KeepPicture(picture);
        else if (what == Winnow.Catch.Text) KeepText(picture);
        else if (what == Winnow.Catch.Color) KeepColor(picture);
        else Record(r);
    }

    void KeepPicture(BitmapSource picture)
    {
        InBackground(() =>
        {
            var png = Shot.Png(picture);
            var (path, elsewhere) = ("", false);
            foreach (string to in cfg.PictureFolder == "" ? [""] : new[] { cfg.PictureFolder, "" }) // the second time in the usual place
                try { (path, elsewhere) = Shot.Name(false, to); File.WriteAllBytes(path, png); elsewhere |= to != cfg.PictureFolder; break; }
                catch (Exception ex) { Log.Write("saving a screenshot", ex); path = ""; }
            return (png, path, elsewhere);
        }, x =>
        {
            var d = new DataObject();
            d.SetImage(picture);
            d.SetData("PNG", new MemoryStream(x.png), false); // some apps prefer this one
            bool copied = false;
            for (int i = 0; i < 6 && !copied; i++) try { Clipboard.SetDataObject(d, true); copied = true; } catch (COMException) { Thread.Sleep(40); }
            if (x.path != "") { NewFile(x.path, "Screenshot"); Motion.Soon(ReadShots, 5000); }
            CaughtTab.Show(copied && x.path != "" ? x.elsewhere ? "Copied, and saved in Pictures: your folder can't be reached" : "Copied and saved" : copied ? "Copied, but it couldn't be saved" : x.path != "" ? "Saved, but it couldn't be copied" : "That didn't work", picture, x.path != "" ? () => Shell.Open(x.path) : null);
        });
    }

    void KeepColor(BitmapSource pixel)
    {
        var b = new byte[4];
        new FormatConvertedBitmap(pixel, PixelFormats.Bgr32, null, 0).CopyPixels(b, 4, 0);
        string code = $"#{b[2]:X2}{b[1]:X2}{b[0]:X2}";
        var swatch = BitmapSource.Create(44, 44, 96, 96, PixelFormats.Bgr32, null, Enumerable.Range(0, 44 * 44).SelectMany(_ => b).ToArray(), 44 * 4);
        swatch.Freeze();
        CaughtTab.Show(Copy(code) ? $"{code} is copied" : code, swatch, null);
    }

    void KeepText(BitmapSource picture) => ReadWords(picture, lines =>
    {
        if (lines == null) { CaughtTab.Show("Windows can't read text in your language yet", null, () => Shell.Open("ms-settings:regionlanguage")); return; }
        if (lines.Count == 0) { CaughtTab.Show("No text found there", null, null); return; }
        bool copied = Copy(string.Join(Environment.NewLine, lines));
        string t = string.Join(" ", lines);
        if (t.Length > 2000) t = t[..2000];
        if (!open) Open();
        Take(t);
        takenLines = copied ? lines.Count : 0;
        box.Text = t;
        box.SelectAll();
    });

    /// The lines of text in a picture, or nothing when Windows can't read this language.
    void ReadWords(BitmapSource picture, Action<List<string>?> done)
    {
        var (bits, w, h) = Shots.Bits(picture);
        link.ReadText(bits, w, h, lines => Dispatcher.BeginInvoke(() => done(lines)));
    }

    void Record(Native.Rc r)
    {
        string path;
        bool elsewhere;
        try { (path, elsewhere) = Shot.Name(true, cfg.VideoFolder); }
        catch (Exception ex) { Log.Write("recording folder", ex); CaughtTab.Show("Couldn't make a file for it", null, null); return; }
        Recorder? mine = null;
        mine = recorder = new Recorder(r, cfg.RecordSound, path, ok => Dispatcher.BeginInvoke(() =>
        {
            recording?.Close();
            (recorder, recording) = (null, null);
            path = mine!.Path;
            if (ok) NewFile(path, "Recording");
            CaughtTab.Show(ok ? elsewhere ? "Saved in Videos: your folder can't be reached" : "Recording saved" : "That couldn't be recorded", null, ok ? () => Shell.Open(path) : null);
        }));
        recording = new RecordingTab(r, () => mine.Length, mine.Stop);
        recording.Go();
    }

    /// Winnow is quitting: finish the video first.
    public void FinishRecording() => recorder?.Wait();

    // ---------- where they go ----------
    Item FolderRow(bool video)
    {
        string chosen = video ? cfg.VideoFolder : cfg.PictureFolder, dir = chosen != "" ? chosen : Shot.Usual(video), home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + "\\";
        void Set(string to) { if (video) cfg.VideoFolder = to; else cfg.PictureFolder = to; cfg.Save(); }
        List<(string, Action)> more = [("Open the folder", () => { try { Directory.CreateDirectory(dir); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Say("That folder can't be reached"); return; } if (Shell.Open(dir)) Dismiss(false); })];
        if (chosen != "") more.Add(($"Back to {(video ? "Videos" : "Pictures")}", () => { Set(""); Render(false); }));
        return new()
        {
            Key = video ? "folder:video" : "folder:picture", Title = video ? "Save recordings in" : "Save screenshots in", Opens = true, Glyph = Glyphs.Folder, Verb = "Change", More = [.. more],
            Right = dir.StartsWith(home, StringComparison.OrdinalIgnoreCase) ? dir[home.Length..] : dir,
            Run = () =>
            {
                var d = new Microsoft.Win32.OpenFolderDialog { Title = video ? "Where recordings go" : "Where screenshots go", InitialDirectory = Directory.Exists(dir) ? dir : "" };
                if (Ask(() => d.ShowDialog(this) == true ? d.FolderName : null) == null) return false;
                try
                {
                    string test = System.IO.Path.Combine(d.FolderName, $"winnow {Guid.NewGuid():N}.tmp");
                    using (File.Create(test, 1, FileOptions.DeleteOnClose)) { }
                    Set(d.FolderName.Equals(Shot.Usual(video), StringComparison.OrdinalIgnoreCase) ? "" : d.FolderName);
                    Say("New ones go there");
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Say("Winnow isn't allowed to save there"); }
                Render(false);
                return false;
            }
        };
    }

    // ---------- what just came in ----------
    string freshPath = "";
    bool freshSeen; // it's there the next time you open Winnow, and not after that
    FileSystemWatcher? downloads;
    readonly DispatcherTimer freshGone = new() { Interval = TimeSpan.FromMinutes(1) };
    Button barFresh = null!;
    Grid freshIcon = null!;
    TextBlock freshName = null!;

    static readonly Guid downloadsFolder = new("374DE290-123F-4565-9164-39C4925E467B");
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHGetKnownFolderPath(in Guid id, uint flags, IntPtr token, out IntPtr path);

    void BuildFresh()
    {
        freshName = Text("", 13, "Text");
        freshName.MaxWidth = 170;
        freshName.TextTrimming = TextTrimming.CharacterEllipsis;
        freshName.Margin = new Thickness(0, 0, 8, 0);
        freshIcon = new Grid { Margin = new Thickness(6, 0, 6, 0) };
        barFresh = Flat(new StackPanel { Orientation = Orientation.Horizontal, Children = { freshIcon, freshName } }, "New file", () => { if (Shell.Open(freshPath)) Dismiss(false); else Say("Couldn't open it. It may have been moved, or no app opens that kind"); }, double.NaN, 34);
        freshName.Visibility = Visibility.Collapsed; // only its picture, until you point at it
        barFresh.MouseEnter += (_, _) => freshName.Visibility = Visibility.Visible;
        barFresh.MouseLeave += (_, _) => freshName.Visibility = Visibility.Collapsed;
        barFresh.Margin = new Thickness(6, 0, 4, 0);
        barFresh.Visibility = Visibility.Collapsed;
        Point? press = null;
        barFresh.PreviewMouseLeftButtonDown += (_, e) => press = e.GetPosition(barFresh);
        barFresh.PreviewMouseLeftButtonUp += (_, _) => press = null;
        barFresh.PreviewMouseMove += (_, e) =>
        {
            if (press is not { } p || e.LeftButton != MouseButtonState.Pressed || (e.GetPosition(barFresh) - p).Length < 6) return;
            press = null;
            e.Handled = true;
            DragOut();
        };
        barFresh.MouseRightButtonUp += (_, e) =>
        {
            e.Handled = true;
            string f = freshPath;
            ShowMenu(barFresh, [("Open", false, () => { if (Shell.Open(f)) Dismiss(false); }), ("Show in folder", false, () => { Shell.Reveal(f); Dismiss(false); }), new("Hide from the bar", () => { freshPath = ""; ShowBar(); }, Glyph: Glyphs.Cross)], PlacementModeOf());
        };
        freshGone.Tick += (_, _) => { freshGone.Stop(); freshPath = ""; if (open && BarOnly) ShowBar(); };
    }

    static System.Windows.Controls.Primitives.PlacementMode PlacementModeOf() => System.Windows.Controls.Primitives.PlacementMode.Bottom;

    void DragOut()
    {
        string f = freshPath;
        if (!File.Exists(f)) { freshPath = ""; ShowBar(); return; }
        if (DragFile(barFresh, f) && freshPath == f) freshPath = ""; // it got where it was going
    }

    bool DragFile(FrameworkElement from, params string[] f)
    {
        from.ReleaseMouseCapture();
        carrying = true; // it's not over while this is in your hand
        // Once it leaves the bar, Winnow gets out of the way. Over an icon in the bar, that app comes forward, like with any other file.
        QueryContinueDragEventHandler go = (_, e) =>
        {
            if (e.EscapePressed) return;
            if (open && Native.GetCursorPos(out var p) && !Covers(new() { L = p.X - 12, T = p.Y - 12, R = p.X + 12, B = p.Y + 12 })) Dispatcher.BeginInvoke(() => { if (open) Dismiss(false); });
        };
        from.QueryContinueDrag += go;
        try { return DragDrop.DoDragDrop(from, new DataObject(DataFormats.FileDrop, f), DragDropEffects.Copy | DragDropEffects.Link) != DragDropEffects.None; }
        catch (Exception ex) { Log.Write("dragging out", ex); return false; }
        finally { from.QueryContinueDrag -= go; carrying = false; }
    }

    void WatchDownloads()
    {
        downloads?.Dispose();
        downloads = null;
        if (!cfg.ShowNew) return;
        try
        {
            if (SHGetKnownFolderPath(downloadsFolder, 0, 0, out var p) != 0) return;
            string dir = Marshal.PtrToStringUni(p) ?? "";
            Marshal.FreeCoTaskMem(p);
            if (!Directory.Exists(dir)) return;
            downloads = new FileSystemWatcher(dir) { NotifyFilter = NotifyFilters.FileName };
            // Browsers write under another name first, so a finished download shows up as a renamed file.
            downloads.Created += (_, e) => Settled(e.FullPath, 0);
            downloads.Renamed += (_, e) => Settled(e.FullPath, 0);
            downloads.Error += (_, _) => { };
            downloads.EnableRaisingEvents = true;
        }
        catch (Exception ex) { Log.Write("downloads", ex); }
    }

    static readonly HashSet<string> unfinished = new(StringComparer.OrdinalIgnoreCase) { ".crdownload", ".part", ".partial", ".tmp", ".download", ".opdownload", ".ini", ".aria2", ".!ut", ".!qb" };

    /// Waits until nothing is writing to it anymore.
    void Settled(string path, int tries)
    {
        if (unfinished.Contains(System.IO.Path.GetExtension(path)) || System.IO.Path.GetFileName(path).StartsWith('.')) return;
        System.Threading.Tasks.Task.Delay(tries == 0 ? 400 : 1000).ContinueWith(_ =>
        {
            try
            {
                if (!File.Exists(path)) return;
                using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read)) { }
                if (new FileInfo(path).Length == 0 && tries < 20) { Settled(path, tries + 1); return; }
                Dispatcher.BeginInvoke(() => NewFile(path));
            }
            catch (IOException) { if (tries < 600) Settled(path, tries + 1); }
            catch (UnauthorizedAccessException) { }
        });
    }

    void NewFile(string path, string? called = null)
    {
        if (!cfg.ShowNew) return;
        freshPath = path;
        freshSeen = false;
        freshGone.Stop();
        freshGone.Start();
        freshIcon.Children.Clear();
        freshIcon.Children.Add(FileIcon(new Item { Title = System.IO.Path.GetFileName(path), IconPath = path }, 22));
        freshName.Text = called ?? System.IO.Path.GetFileName(path);
        AutomationProperties.SetName(barFresh, "New file, " + freshName.Text);
        if (open && BarOnly && !carrying) ShowBar();
    }

    // ---------- who's making noise ----------
    HashSet<string> mutedApps = [];
    readonly Dictionary<string, long> loudAt = new(StringComparer.OrdinalIgnoreCase);
    bool hearing;

    void Hear()
    {
        if (hearing || !open || !BarOnly) return;
        hearing = true;
        InBackground(Audio.Heard, h =>
        {
            hearing = false;
            string before = Heard();
            long now = Environment.TickCount64;
            foreach (var p in h.loud) loudAt[p] = now;
            foreach (var p in loudAt.Where(l => now - l.Value > 4000).Select(l => l.Key).ToList()) loudAt.Remove(p); // speech has pauses
            mutedApps = h.muted;
            if (Heard() != before) Refresh(open && BarOnly);
        });
        string Heard() => string.Join('|', loudAt.Keys.Order().Concat(mutedApps.Order().Select(m => "-" + m)));
    }

    static List<string> Paths(List<OpenWindow> mine) => mine.Select(w => w.Path).Where(p => p != "").Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// A small speaker on the icon of what's muted, or you'd wonder why it's quiet. Press it to undo that.
    FrameworkElement? MutedBadge(string name, List<OpenWindow> mine)
    {
        if (!Paths(mine).Any(mutedApps.Contains)) return null;
        var face = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9), Child = Draw(Glyphs.Muted, 11, "Mut", 2.4) };
        face.SetResourceReference(Border.BackgroundProperty, "Track");
        var b = new Border { Background = Brushes.Transparent, Padding = new Thickness(4, 0, 0, 4), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, -6, 0), Child = face, Cursor = Cursors.Hand };
        AutomationProperties.SetName(b, "Unmute " + name);
        return b;
    }

    /// Pressing the speaker isn't pressing the icon.
    void NoiseClick(Button icon, FrameworkElement badge, string name, List<OpenWindow> mine)
    {
        icon.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (!badge.IsMouseOver) return;
            e.Handled = true;
            Hush(name, mine);
        };
    }

    /// In the menu of an app that's playing something, or that's muted.
    Entry? NoiseEntry(string name, List<OpenWindow> mine)
    {
        bool muted = Paths(mine).Any(mutedApps.Contains);
        return muted || Paths(mine).Any(loudAt.ContainsKey) ? new(muted ? "Unmute" : "Mute", () => Hush(name, mine), Glyph: muted ? Glyphs.Speaker : Glyphs.Muted) : null;
    }

    void Hush(string name, List<OpenWindow> mine)
    {
        var paths = Paths(mine);
        bool on = !paths.Any(mutedApps.Contains);
        foreach (var p in paths) if (on) mutedApps.Add(p); else { mutedApps.Remove(p); loudAt[p] = Environment.TickCount64; }
        InBackground(() => { Audio.MuteApp(paths, on); return true; }, _ => { });
        Say(name + (on ? " is muted" : " can be heard again"));
        Motion.Soon(() => { if (open && BarOnly) Refresh(true); }, 60);
    }

    // ---------- on top ----------
    static bool OnTop(IntPtr h) => ((long)Native.GetWindowLongPtr(h, -20) & 8) != 0;

    void KeepOnTop(List<OpenWindow> mine)
    {
        var w = mine.OrderByDescending(w => OnTop(w.Handle)).ThenByDescending(w => OpenWindows.LastInFront(w.Handle)).First();
        bool on = !OnTop(w.Handle);
        if (!Native.SetWindowPos(w.Handle, on ? -1 : -2, 0, 0, 0, 0, 0x13)) { Say("Windows doesn't allow that for this app"); return; }
        int line = on ? 0x004A74E8 : unchecked((int)0xFFFFFFFF); // a thin orange edge, on Windows 11
        Native.DwmSetWindowAttribute(w.Handle, 34, ref line, 4);
        if (on) OpenWindows.Focus(w.Handle);
        Dismiss(false);
    }

    // ---------- what you closed ----------
    readonly DispatcherTimer lookSoon = new() { Interval = TimeSpan.FromMilliseconds(500) };

    void WatchClosing()
    {
        void Look() => InBackground(() => { Lately.Look(); return true; }, _ => { });
        lookSoon.Tick += (_, _) => { lookSoon.Stop(); Look(); };
        Wants.Moved += () => { if (!lookSoon.IsEnabled) lookSoon.Start(); };
        Look();
    }

    bool Reopen(Gone g)
    {
        Lately.Forget(g);
        var app = g.Folder ? null : apps.FirstOrDefault(a => OpenWindows.Belongs(new(0, g.Name, g.Name, g.Path), a));
        if (Shell.Open(app?.Path ?? g.Path)) return true;
        Say($"Couldn\'t open {g.Name}. It may have been moved or removed");
        return false;
    }

    IEnumerable<Item> ClosedRows() => Lately.Latest().Take(5).Select(g => new Item
    {
        Key = "gone:" + g.Path, Title = "Reopen " + g.Name, Right = Clips.Ago(g.At), IconPath = g.Path, Verb = "Reopen", Run = () => Reopen(g)
    });

    // ---------- unplugging ----------
    List<Drive> drives = [];
    bool drivesAsked, ejecting;

    void FindDrives()
    {
        if (drivesAsked) return;
        drivesAsked = true;
        InBackground(Drives.All, d => { drives = d; Refresh(open && view == Home && Query != ""); });
    }

    static string Size(long b) => b >= 1L << 40 ? $"{b / (double)(1L << 40):0.#} TB" : $"{Math.Max(1, b >> 30)} GB";

    Item DriveItem(Drive d) => new() { Key = "eject:" + d.Letter, Title = "Eject " + d.Name, By = d.Letter, Right = Size(d.Free) + " free", Glyph = Glyphs.Drive, Verb = "Eject", Run = () => { Eject(d); return false; } };

    void Eject(Drive d)
    {
        if (ejecting) return;
        ejecting = true;
        Say("Ejecting " + d.Name);
        InBackground(() =>
        {
            bool ok = Drives.Eject(d);
            if (ok) return (ok, who: "");
            // Windows won't say what's in the way, so look for the likeliest ones.
            bool On(string path) => path.StartsWith(d.Letter, StringComparison.OrdinalIgnoreCase);
            var folder = Lately.Folders().Values.FirstOrDefault(On);
            var app = OpenWindows.All().FirstOrDefault(w => On(w.Path));
            return (ok, who: app != null ? app.App != "" ? app.App : app.Title : folder != null ? "a File Explorer window" : "");
        }, x =>
        {
            ejecting = false;
            if (x.ok) { drives.RemoveAll(o => o.Letter == d.Letter); if (open && Query != "") box.Text = ""; }
            string says = x.ok ? d.Name + " is safe to unplug" : x.who != "" ? $"{d.Name} is still open in {x.who}" : $"Something is still using {d.Name}";
            if (open) Say(says); else CaughtTab.Show(says, null, null);
        });
    }
}
