using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Winnow;

/// Your screenshots side by side, found by what was on the screen, and your recordings on a page like it.
sealed partial class Launcher
{
    const string ShotsPage = "Screenshots", RecordsPage = "Recordings";
    bool OfShots => view is ShotsPage or RecordsPage;
    List<Shots.Pic> ShotsHere => shots.Where(p => p.Video == (view == RecordsPage)).ToList();
    string ShotsNone => view == RecordsPage ? ShotsHere.Count == 0 ? "Recordings you make show up here" : "No recording with that name" : ShotsHere.Count == 0 ? "Screenshots you take show up here" : "No picture with those words";

    /// From one of the two pages to the other, with what you're looking for and what you chose.
    void OtherShots()
    {
        var (to, text, root) = (view == ShotsPage ? RecordsPage : ShotsPage, box.Text, view == cameIn);
        goingBack = true; // what's before them stays the same
        Go(to);
        goingBack = false;
        if (root) cameIn = to;
        if (text == "") return;
        box.Text = text;
        box.CaretIndex = text.Length;
    }

    const int ShotsAcross = 3;
    List<Shots.Pic> shots = [];
    readonly Queue<Item> shotsLeft = []; // the ones further down, drawn when you get there
    readonly Dictionary<string, BitmapSource> shotSmall = []; // only while the page is open
    readonly SemaphoreSlim shotTurn = new(3);
    bool shotsHere;
    string[] ShotFolders => [cfg.PictureFolder, Shot.Usual(false), cfg.VideoFolder, Shot.Usual(true)];

    void LoadShots()
    {
        var folders = ShotFolders;
        InBackground(() => { var all = Shots.In(folders); if (all.Count > 0) Shots.Words(all[0]); return all; }, all =>
        {
            (shots, shotsHere) = (all, true);
            Refresh(OfShots);
            // Nothing is read before you've been here once.
            if (cfg.ReadShots == null) { cfg.ReadShots = true; cfg.Save(); }
            ReadShots();
        });
    }

    IEnumerable<Item> ShotRows()
    {
        shotsLeft.Clear();
        circles.Clear();
        onCircle = false;
        if (!shotsHere) return [];
        string q = Filter;
        if (q == "")
        {
            string part = "";
            foreach (var p in ShotsHere)
            {
                var i = ShotItem(p, "");
                string day = p.At.Date == DateTime.Today ? "Today" : p.At.Date == DateTime.Today.AddDays(-1) ? "Yesterday" : p.At.ToString(p.At.Year == DateTime.Today.Year ? "MMMM" : "MMMM yyyy");
                if (day != part) i.Heading = part = day;
                shotsLeft.Enqueue(i);
            }
            return NextShots(Math.Max(ShotsAcross * 6, shotsDown)).ToList();
        }
        var found = ShotsHere.Select(p => (p, line: Shots.Fits(q, p.Path, Shots.Words(p)))).Where(x => x.line != null).Take(60).Select(x => ShotItem(x.p, x.line!)).ToList();
        if (view == ShotsPage && Brainless is { } why) found.Add(why);
        return found;
    }

    /// What stands in the way of finding them by their words, if anything does.
    Item? Brainless
    {
        get
        {
            int left = shots.Count(Shots.Unread);
            Item Say(string title, string by = "") => new() { Key = "shot:why", Title = title, By = by, Glyph = Glyphs.Info, Verb = "", Gap = true };
            return cfg.ReadShots == false ? Say("Only names are searched", "Reading the words is off, in Settings under Capture") : noReader ? Say("Windows can't read text in your language yet") : left > 0 ? Say($"Still reading {left} {(left == 1 ? "picture" : "pictures")}") : null;
        }
    }

    IEnumerable<Item> NextShots(int n = ShotsAcross * 6) { for (int i = 0; i < n && shotsLeft.Count > 0; i++) yield return shotsLeft.Dequeue(); }
    void MoreShots() { foreach (var i in NextShots().ToList()) AddRow(i); shotsDown = rows.Count; }
    int shotsDown; // how many there were already, so that looking again doesn't take away the ones you'd scrolled to

    Item ShotItem(Shots.Pic p, string line)
    {
        var more = new List<(string, Action)>();
        if (!p.Video) more.Add(("Copy the words", () => ShotWords(p)));
        more.Add(("Open", () => { if (Shell.Open(p.Path)) Leave(false); else Say("Couldn't open it. It may have been moved, or no app opens that kind"); }));
        more.Add(("Show in folder", () => { Shell.Reveal(p.Path); Leave(false); }));
        more.Add(("Copy path", () => { if (Copy(p.Path)) Say("Path copied"); }));
        more.Add(("Select", () => FlipPick(p.Path)));
        more.Add(("Delete", () => Bin(p)));
        return new()
        {
            Key = "shot:" + p.Path, FilePath = p.Path, Cell = true, Picture = () => ShotFace(p), Verb = "Copy", More = [.. more],
            Title = line != "" ? $"“{Clips.Line(line)}”" : When(p.At),
            Run = () => { if (picked.Count > 0) CopyPicked(); else CopyShot(p); return false; }
        };
    }

    void Bin(Shots.Pic p)
    {
        if (!Cleaning.ToBin(p.Path)) { Say("Couldn't delete it"); return; }
        shots.Remove(p);
        moved = true;
        Render(false);
        Say("It's in the Recycle Bin");
    }

    void CopyShot(Shots.Pic p)
    {
        if (p.Video)
        {
            if (CopyData(FilesData([p.Path]))) Leave(true);
            return;
        }
        InBackground<byte[]?>(() =>
        {
            try { return Path.GetExtension(p.Path).Equals(".png", StringComparison.OrdinalIgnoreCase) ? File.ReadAllBytes(p.Path) : Shot.Png(Shots.Open(p.Path)); }
            catch (Exception ex) { Log.Write("copying a screenshot", ex); return null; }
        }, png => { if (png == null) Say("That picture can't be read"); else if (CopyData(PictureData(png))) Leave(true); });
    }

    void ShotWords(Shots.Pic p)
    {
        void Done(List<string>? lines)
        {
            string says = lines == null ? "Windows can't read text in your language yet" : lines.Count == 0 ? "No text found in it" : Copy(string.Join(Environment.NewLine, lines)) ? "Copied " + Count(WordCount(string.Join(" ", lines)), "word") : "The clipboard is busy. Try again";
            if (open) Say(says); else CaughtTab.Show(says, null, null);
        }
        if (Shots.Words(p) is { } known) { Done(known); return; }
        Say("Reading it");
        InBackground<BitmapSource?>(() => { try { return Shots.Open(p.Path); } catch (Exception ex) { Log.Write("reading a screenshot", ex); return null; } }, b => { if (b == null) Say("That picture can't be read"); else ReadWords(b, Done); });
    }

    FrameworkElement ShotFace(Shots.Pic p)
    {
        var img = new Image { Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        var all = new Grid { Children = { img } };
        if (p.Video)
        {
            var mark = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Child = Draw(Glyphs.Film, 13, "Text"), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(6) };
            mark.SetResourceReference(Border.BackgroundProperty, "Bg");
            all.Children.Add(mark);
        }
        Markable(all, p.Path);
        var face = new Border { Width = 200, Height = 112, CornerRadius = new CornerRadius(6), Child = all };
        face.SetResourceReference(Border.BackgroundProperty, "Line");
        void Fill(BitmapSource? b) { if (b == null) return; shotSmall[p.Path] = b; img.Source = b; }
        if (shotSmall.TryGetValue(p.Path, out var ready)) { img.Source = ready; return face; }
        int wide = (int)(200 * VisualTreeHelper.GetDpi(this).DpiScaleX * cfg.Zoom() * 1.3);
        if (p.Video || p.Away) InBackground(() => Shell.Thumb(p.Path, 256), Fill);
        else Task.Run(async () =>
        {
            await shotTurn.WaitAsync();
            try { var b = Shots.Open(p.Path, wide); _ = Dispatcher.BeginInvoke(() => Fill(b)); }
            catch (Exception ex) { Log.Write("screenshot " + Path.GetFileName(p.Path) + " " + ex.GetType().Name); }
            finally { shotTurn.Release(); }
        });
        return face;
    }

    /// Takes it along, like from a folder.
    void Draggable(FrameworkElement from, string file)
    {
        Point? press = null;
        from.PreviewMouseLeftButtonDown += (_, e) => press = e.GetPosition(from);
        from.PreviewMouseLeftButtonUp += (_, _) => press = null;
        from.PreviewMouseMove += (_, e) =>
        {
            if (press is not { } p || e.LeftButton != MouseButtonState.Pressed || (e.GetPosition(from) - p).Length < 6) return;
            press = null;
            e.Handled = true;
            if (picked.Contains(file)) DragFile(from, [.. picked.Where(File.Exists)]); else if (File.Exists(file)) DragFile(from, file);
        };
    }

    // ---------- reading them, when nothing else is going on ----------
    bool readingShots, noReader;
    volatile bool watchingShots;

    void ReadShots()
    {
        if (cfg.ReadShots != true || readingShots || noReader || Config.Closed) return;
        readingShots = true;
        var folders = ShotFolders;
        new Thread(() =>
        {
            int done = 0, failed = 0;
            try
            {
                foreach (var p in Shots.In(folders).Where(Shots.Unread))
                {
                    // While you're looking at the page it goes on. Otherwise one at a time, and not while the PC is at work.
                    if (!watchingShots) { if (WinKey.GameIsFullScreen() || Stats.Cpu(1200) > 40) break; }
                    if (cfg.ReadShots != true) break;
                    List<string>? lines = null;
                    try { var (bits, w, h) = Shots.Bits(Shots.Open(p.Path)); lines = SystemLink.ReadNow(bits, w, h); }
                    catch (Exception ex) { Log.Write("reading " + Path.GetFileName(p.Path), ex); failed--; } // that's the picture's fault
                    Shots.Keep(p, lines);
                    if (lines != null) done++;
                    else if (++failed >= 3 && done == 0) { noReader = true; break; }
                    if (done % 20 == 19) Shots.Save();
                    if (watchingShots && done % 4 == 0) Dispatcher.BeginInvoke(() => Refresh(open && view == ShotsPage && Filter != ""));
                }
                if (done > 0) Shots.Save();
            }
            catch (Exception ex) { Log.Write("reading screenshots", ex); }
            Dispatcher.BeginInvoke(() => { readingShots = false; if (done > 0 && open && view == ShotsPage && Filter != "") Refresh(true); else if (done > 3 && !open) GiveBack(); });
        }) { IsBackground = true, Priority = ThreadPriority.BelowNormal }.Start();
    }
}
