using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Tap;

/// One line of text that scrolls slowly when it doesn't fit, and otherwise behaves like any other text.
sealed class Ticker : Panel
{
    const double Gap = 56, Speed = 30, Fade = 22; // Speed is in units per second
    static readonly TimeSpan rest = TimeSpan.FromSeconds(2);
    readonly TextBlock a, b; // the second copy follows the first, so the loop has no jump
    readonly TranslateTransform slide = new();
    double running;

    /// The monitor's refresh rate. Slow text doesn't need every frame of a fast monitor, but it has to be an even share
    /// of them (180 Hz: every third, 144 Hz: every second), or it judders.
    public static int Hz = 60;
    static int Pace => Hz < 30 ? 60 : Hz / Math.Max(1, (int)Math.Round(Hz / 60.0));

    /// Set from the app's own settings. Windows' "Animation effects" is often off on gaming PCs, and shouldn't quietly undo it.
    public static bool Scrolls = true;

    public Ticker(Func<TextBlock> make)
    {
        a = make();
        b = make();
        a.TextTrimming = b.TextTrimming = TextTrimming.None;
        a.RenderTransform = b.RenderTransform = slide;
        ClipToBounds = true;
        Children.Add(a);
        Children.Add(b);
        IsVisibleChanged += (_, _) => { running = 0; InvalidateArrange(); }; // start from the beginning each time it's shown
    }

    public string Text
    {
        get => a.Text;
        set { if (a.Text == value) return; a.Text = b.Text = value; running = 0; InvalidateMeasure(); InvalidateArrange(); }
    }

    /// Which of the theme's colors to use.
    public string Paint { set { a.SetResourceReference(TextBlock.ForegroundProperty, value); b.SetResourceReference(TextBlock.ForegroundProperty, value); } }

    protected override Size MeasureOverride(Size room)
    {
        var all = new Size(double.PositiveInfinity, room.Height);
        a.Measure(all);
        b.Measure(all);
        return new(Math.Min(a.DesiredSize.Width, room.Width), a.DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size size)
    {
        double w = a.DesiredSize.Width, h = a.DesiredSize.Height, y = (size.Height - h) / 2;
        bool scrolls = w > size.Width + 0.5 && size.Width > 0;
        bool moves = scrolls && IsVisible && Scrolls;
        a.TextTrimming = scrolls && !moves ? TextTrimming.CharacterEllipsis : TextTrimming.None;
        a.Arrange(new(0, y, scrolls && !moves ? size.Width : w, h));
        b.Arrange(new(w + Gap, y, w, h));
        b.Opacity = moves ? 1 : 0;
        OpacityMask = moves ? new LinearGradientBrush([new(Colors.Black, 0), new(Colors.Black, 1 - Math.Min(0.5, Fade / size.Width)), new(Colors.Transparent, 1)]) { MappingMode = BrushMappingMode.Absolute, StartPoint = new(0, 0), EndPoint = new(size.Width, 0) } : null;
        if (!moves) { running = 0; slide.BeginAnimation(TranslateTransform.XProperty, null); }
        else if (running != w)
        {
            running = w;
            var time = TimeSpan.FromSeconds((w + Gap) / Speed);
            var loop = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever, Duration = rest + time };
            Timeline.SetDesiredFrameRate(loop, Pace);
            loop.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(rest)));
            loop.KeyFrames.Add(new LinearDoubleKeyFrame(-(w + Gap), KeyTime.FromTimeSpan(rest + time)));
            slide.BeginAnimation(TranslateTransform.XProperty, loop);
        }
        return size;
    }
}
