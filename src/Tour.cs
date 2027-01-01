using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Winnow;

/// The windows of the welcome: a page of its own, or a card that stays under Winnow while you try something.
sealed class TourWindow : Window
{
    readonly bool card;
    bool ending;
    public readonly StackPanel Body = new();
    Native.Rc under;

    public TourWindow(bool card, double width, double zoom)
    {
        this.card = card;
        Title = card ? "Winnow tour" : "Winnow welcome";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = !card;
        Topmost = true;
        Width = width * zoom + 60;
        SizeToContent = SizeToContent.Height;
        FontFamily = Look.Font;
        FocusVisualStyle = null;
        Focusable = !card;
        UseLayoutRounding = true;
        var face = new Border { CornerRadius = new CornerRadius(Look.Outside), BorderThickness = new Thickness(1), Padding = card ? new Thickness(20, 17, 16, 15) : new Thickness(32, 28, 28, 24), Child = Body };
        face.SetResourceReference(Border.BackgroundProperty, "Bg");
        face.SetResourceReference(Border.BorderBrushProperty, "Edge");
        var shadow = new Border { CornerRadius = new CornerRadius(Look.Outside), Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 26, ShadowDepth = 7, Direction = 270, Opacity = 0.38 } };
        shadow.SetResourceReference(Border.BackgroundProperty, "Bg");
        Content = new Grid { Margin = new Thickness(30), LayoutTransform = new ScaleTransform(zoom, zoom), Children = { shadow, face } };
        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            Native.SetWindowLongPtr(h, -20, Native.GetWindowLongPtr(h, -20) | (card ? 0x08000080 : 0x80)); // a card never takes the keyboard
            // Windows forgets that when Winnow is in front already, so refuse it here too. Winnow would think you went elsewhere, and close.
            if (card) HwndSource.FromHwnd(h).AddHook((IntPtr _, int message, IntPtr _, IntPtr _, ref bool handled) => { if (message != 0x21) return IntPtr.Zero; handled = true; return 3; });
        };
        if (card) { (Left, Top) = (-4000, -4000); SizeChanged += (_, _) => Under(under); }
        else
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ContentRendered += (_, _) => Front(this, () => !ending, 5);
        }
        Closing += (_, _) => ending = true;
    }

    /// Below what Winnow fills now, or above it when there's no room.
    public void Under(Native.Rc panel)
    {
        under = panel;
        if (!card || ending || panel.R <= panel.L || !IsLoaded) return;
        double s = VisualTreeHelper.GetDpi(this).DpiScaleX;
        int edge = (int)(30 * s), gap = (int)(14 * s), w = (int)(ActualWidth * s), h = (int)(ActualHeight * s);
        var mi = new Native.MonitorInfo { size = System.Runtime.InteropServices.Marshal.SizeOf<Native.MonitorInfo>() };
        Native.GetMonitorInfoW(Native.MonitorFromPoint(new() { X = (panel.L + panel.R) / 2, Y = panel.T }, 2), ref mi);
        int y = panel.B + gap - edge;
        if (y + h - edge > mi.work.B) y = panel.T - gap - h + edge >= mi.work.T - edge ? panel.T - gap - h + edge : mi.work.B - h + edge;
        Native.SetWindowPos(new WindowInteropHelper(this).Handle, -1, (panel.L + panel.R - w) / 2, y, 0, 0, 0x11);
    }

    /// Windows doesn't always let a new window have the keyboard the first time.
    public static void Front(Window w, Func<bool> still, int tries)
    {
        if (!still() || !w.IsVisible) return;
        var h = new WindowInteropHelper(w).Handle;
        if (Native.GetForegroundWindow() != h)
        {
            Native.Send(Native.Key(WinKey.Unassigned, false), Native.Key(WinKey.Unassigned, true));
            Native.Focus(h);
            w.Activate();
        }
        if (Keyboard.FocusedElement == null) Keyboard.Focus(w);
        if (tries > 0) Motion.Soon(() => Front(w, still, tries - 1), 60);
    }

    /// Text with [keys] in it.
    public static TextBlock Line(string s, double size, string color, bool strong = false)
    {
        var t = new TextBlock { FontSize = size, TextWrapping = TextWrapping.Wrap, FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal, LineHeight = Math.Round(size * 1.6) };
        t.SetResourceReference(TextBlock.ForegroundProperty, color);
        foreach (var (part, n) in s.Split('[', ']').Select((p, n) => (p, n)))
        {
            if (part == "") continue;
            if (n % 2 == 0) { t.Inlines.Add(part); continue; }
            var name = new TextBlock { Text = part, FontSize = Math.Max(12, size - 2), FontWeight = FontWeights.Medium, LineHeight = double.NaN };
            name.SetResourceReference(TextBlock.ForegroundProperty, "Text");
            var key = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 2, 8, 3), Margin = new Thickness(1, 0, 1, 0), Child = name };
            key.SetResourceReference(Border.BackgroundProperty, "Pick");
            t.Inlines.Add(new InlineUIContainer(key) { BaselineAlignment = BaselineAlignment.Center });
        }
        AutomationProperties.SetName(t, s.Replace("[", "").Replace("]", ""));
        return t;
    }

    /// Kind: 0 is the main one, 1 another, 2 hardly there.
    public static Button Press(string says, int kind, Action run)
    {
        var t = new TextBlock { Text = says, FontSize = 13, FontWeight = kind == 2 ? FontWeights.Normal : FontWeights.Medium, Margin = new Thickness(14, 0, 14, 0) };
        t.SetResourceReference(TextBlock.ForegroundProperty, kind == 0 ? "Bg" : kind == 1 ? "Text" : "Mut");
        var b = new Button { Style = (Style)Application.Current.Resources["Flat"], Height = 32, Content = t, Focusable = true, Margin = new Thickness(0, 0, 8, 0), IsDefault = kind == 0 };
        if (kind < 2) b.SetResourceReference(BackgroundProperty, kind == 0 ? "Text" : "Pick");
        AutomationProperties.SetName(b, says);
        b.Click += (_, _) => run();
        return b;
    }

    public static UIElement Dots(int at, int of)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        for (int i = 0; i < of; i++)
        {
            var d = new Border { Width = i == at ? 16 : 6, Height = 6, CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 0, 6, 0) };
            if (i == at) d.Background = Launcher.Orange; else d.SetResourceReference(Border.BackgroundProperty, "Track");
            row.Children.Add(d);
        }
        AutomationProperties.SetName(row, $"Step {at + 1} of {of}");
        return row;
    }
}
