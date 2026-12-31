using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Winnow;

/// One line of text that slides slowly to its end and back when it doesn't fit, and otherwise behaves like any other text.
sealed class Ticker : Panel
{
    const double Speed = 30, Fade = 22; // Speed is in units per second
    static readonly TimeSpan rest = TimeSpan.FromSeconds(2);
    readonly TextBlock text;
    readonly TranslateTransform slide = new();
    double running;

    /// The monitor's refresh rate. Slow text doesn't need every frame of a fast monitor, but it has to be an even share
    /// of them (180 Hz: every third, 144 Hz: every second), or it judders.
    public static int Hz = 60;
    static int Pace => Hz < 30 ? 60 : Hz / Math.Max(1, (int)Math.Round(Hz / 60.0));

    /// Set from the app's own settings. Windows' "Animation effects" is often off on gaming PCs, and shouldn't quietly undo it.
    public static bool Scrolls = true;
    /// Sets off a second sooner the first time, for places you only look at briefly.
    public bool Eager { get; init; }

    public Ticker(Func<TextBlock> make)
    {
        text = make();
        text.TextTrimming = TextTrimming.None;
        text.RenderTransform = slide;
        ClipToBounds = true;
        Children.Add(text);
        IsVisibleChanged += (_, _) => { running = 0; InvalidateArrange(); }; // start from the beginning each time it's shown
    }

    public string Text
    {
        get => text.Text;
        set { if (text.Text == value) return; text.Text = value; running = 0; InvalidateMeasure(); InvalidateArrange(); }
    }

    /// Which of the theme's colors to use.
    public string Paint { set => text.SetResourceReference(TextBlock.ForegroundProperty, value); }

    protected override Size MeasureOverride(Size room)
    {
        text.Measure(new Size(double.PositiveInfinity, room.Height));
        return new(Math.Min(text.DesiredSize.Width, room.Width), text.DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size size)
    {
        double w = text.DesiredSize.Width, h = text.DesiredSize.Height, y = (size.Height - h) / 2, extra = w - size.Width;
        bool scrolls = extra > 0.5 && size.Width > 0, moves = scrolls && IsVisible && Scrolls;
        text.TextTrimming = scrolls && !moves ? TextTrimming.CharacterEllipsis : TextTrimming.None;
        text.Arrange(new(0, y, scrolls && !moves ? size.Width : w, h));
        if (!moves) { running = 0; slide.BeginAnimation(TranslateTransform.XProperty, null); OpacityMask = null; }
        else if (Math.Abs(running - extra) > 0.5)
        {
            running = extra;
            Start(size.Width, extra);
        }
        return size;
    }

    void Start(double width, double extra)
    {
        TimeSpan go = TimeSpan.FromSeconds(Math.Max(1, extra / Speed)), end = rest + go, back = end + rest, home = back + go;
        TimeSpan soft = TimeSpan.FromSeconds(0.35);
        var way = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever, Duration = home };
        var ease = new KeySpline(0.12, 0, 0.88, 1); // eases off at both ends, so turning around isn't abrupt
        way.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, TimeSpan.Zero)); // or it would rest by creeping back from wherever the text was when this began
        way.KeyFrames.Add(new LinearDoubleKeyFrame(0, rest));
        way.KeyFrames.Add(new SplineDoubleKeyFrame(-extra, end, ease));
        way.KeyFrames.Add(new LinearDoubleKeyFrame(-extra, back));
        way.KeyFrames.Add(new SplineDoubleKeyFrame(0, home, ease));

        // Each edge fades only while there's more text past it.
        ColorAnimationUsingKeyFrames Edge(Color atStart, Color away, Color atEnd, bool left)
        {
            var c = new ColorAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever, Duration = home };
            void At(Color to, TimeSpan when) => c.KeyFrames.Add(new LinearColorKeyFrame(to, when));
            At(atStart, TimeSpan.Zero);
            At(atStart, rest);
            if (left) { At(away, rest + soft); At(away, home - soft); At(atStart, home); }
            else { At(away, end - soft); At(atEnd, end); At(atEnd, back); At(away, back + soft); At(away, home); }
            return c;
        }
        double f = Math.Min(0.4, Fade / width);
        GradientStop a = new(Colors.Black, 0), b = new(Colors.Transparent, 1);
        OpacityMask = new LinearGradientBrush([a, new(Colors.Black, f), new(Colors.Black, 1 - f), b]) { MappingMode = BrushMappingMode.Absolute, StartPoint = new(0, 0), EndPoint = new(width, 0) };
        var first = Edge(Colors.Black, Colors.Transparent, Colors.Transparent, true);
        var last = Edge(Colors.Transparent, Colors.Transparent, Colors.Black, false);
        foreach (var t in new Timeline[] { way, first, last })
        {
            Timeline.SetDesiredFrameRate(t, Pace);
            if (Eager) t.BeginTime = TimeSpan.FromSeconds(-1);
        }
        slide.BeginAnimation(TranslateTransform.XProperty, way);
        a.BeginAnimation(GradientStop.ColorProperty, first);
        b.BeginAnimation(GradientStop.ColorProperty, last);
    }
}
