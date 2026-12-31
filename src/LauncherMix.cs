using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Winnow;

/// How loud each app is, in a small panel under the bar. Only there when you ask for it.
sealed partial class Launcher
{
    const string MixPeek = "mix:";
    bool mixTouched; // it goes away when you leave it, but not before you got there
    bool mixing;
    readonly Dictionary<string, int> mixTo = new(StringComparer.OrdinalIgnoreCase);

    void BuildMix()
    {
        music.MouseRightButtonUp += (_, e) => { if (!BarOnly) return; e.Handled = true; if (peekOn == MixPeek) HidePeek(); else OpenMix(artSpot, IsPlaying); };
        PreviewMouseDown += (_, e) => { if (peekOn == MixPeek && !peek.IsMouseOver && !(e.ChangedButton == System.Windows.Input.MouseButton.Right && music.IsMouseOver)) HidePeek(); };
    }

    /// The program the song comes from. Windows gives its file name, or the name of a Store app.
    bool IsPlaying(AppVolume a) => media is { } m && System.IO.Path.GetFileNameWithoutExtension(a.Path) is { Length: > 2 } exe && m.Source.Contains(exe, StringComparison.OrdinalIgnoreCase);

    /// Shows what makes sound right now or is muted, and always the one you asked about, first.
    void OpenMix(FrameworkElement at, Func<AppVolume, bool> own) => InBackground(() => (Audio.AppVolumes(), Audio.Get()), found =>
    {
        var (all, main) = found;
        if (!open || !BarOnly || menuOpen) return;
        var shown = all.Where(a => own(a) || (a.Active || a.Muted) && !cfg.HiddenVolumes.ContainsKey(a.Path)).OrderByDescending(own).Take(6).ToList();
        if (shown.Count == 0 && main == null) { Say("Nothing is making sound"); return; }
        HidePeek();
        mixTouched = false;
        PeekWith(MixPeek, at.IsLoaded ? at : pinIcons, (main is { } m ? [MainRow(m.level, m.mute)] : Array.Empty<UIElement>()).Concat(shown.Select(MixRow)));
        Announce("Volume of " + string.Join(", ", shown.Select(a => a.Name).Prepend("everything")));
    });

    UIElement MainRow(int level, bool mute) => MixLine(new Grid { Width = 18, Children = { Draw(Glyphs.Speaker, 17, "Text") } }, "Everything", level, mute, () => { }, Audio.Set); // setting it unmutes it

    UIElement MixRow(AppVolume a) => MixLine(FileIcon(new Item { Key = a.Path, Title = a.Name, IconPath = a.Path }, 18), a.Name, a.Level, a.Muted, () =>
    {
        mutedApps.Remove(a.Path);
        InBackground(() => { Audio.MuteApp([a.Path], false); return true; }, _ => Refresh(open && BarOnly)); // the speaker on its icon goes too
    }, v => SetMix(a.Path, v));

    UIElement MixLine(FrameworkElement icon, string called, int level, bool muted, Action unmute, Action<int> set)
    {
        icon.Margin = new Thickness(9, 0, 9, 0);
        var name = Text(called, 13, "Text");
        (name.Width, name.TextTrimming, name.VerticalAlignment) = (84, TextTrimming.CharacterEllipsis, VerticalAlignment.Center);
        var number = Text(muted ? "Muted" : level.ToString(), 12, "Mut");
        (number.Width, number.TextAlignment, number.VerticalAlignment, number.Margin) = (38, TextAlignment.Right, VerticalAlignment.Center, new Thickness(0, 0, 8, 0));
        var slider = new Slider { Maximum = 100, LargeChange = 5, SmallChange = 1, Value = level, Style = Res("Vol"), Margin = new Thickness(4, 0, 0, 0) };
        AutomationProperties.SetName(slider, called + " volume");
        slider.ValueChanged += (_, e) =>
        {
            int v = (int)Math.Round(e.NewValue);
            number.Text = v.ToString();
            if (muted) // moving it means you want to hear it
            {
                muted = false;
                unmute();
            }
            set(v);
        };
        DockPanel.SetDock(icon, Dock.Left);
        DockPanel.SetDock(name, Dock.Left);
        DockPanel.SetDock(number, Dock.Right);
        var row = new DockPanel { Height = 34, Background = Brushes.Transparent, Children = { icon, name, number, slider } };
        row.MouseWheel += (_, e) => { slider.Value += e.Delta > 0 ? 2 : -2; e.Handled = true; };
        return row;
    }

    /// One change at a time, away from the drawing. While one is on its way only the latest value is kept, so dragging stays smooth.
    void SetMix(string path, int level)
    {
        mixTo[path] = level;
        if (mixing) return;
        mixing = true;
        var now = mixTo.ToList();
        mixTo.Clear();
        InBackground(() => { foreach (var (p, l) in now) Audio.SetApp(p, l); return true; }, _ =>
        {
            mixing = false;
            if (mixTo.Count > 0) { var next = mixTo.First(); SetMix(next.Key, next.Value); }
        });
    }
}
