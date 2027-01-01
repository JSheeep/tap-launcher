using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Winnow;

/// Around what's being recorded: a thin line, and how long it's been, with a button to stop. Neither is in the video.
sealed class RecordingTab : Window
{
    [DllImport("user32")] static extern bool SetWindowDisplayAffinity(IntPtr h, uint how);
    readonly TextBlock time = new() { FontSize = 13, Text = "0:00", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 12, 0), MinWidth = 30 };
    readonly DispatcherTimer beat = new() { Interval = TimeSpan.FromMilliseconds(250) };
    readonly Window? edge;

    public RecordingTab(Native.Rc r, Func<TimeSpan> length, Action stop)
    {
        var mi = new Native.MonitorInfo { size = Marshal.SizeOf<Native.MonitorInfo>() };
        Native.GetMonitorInfoW(Native.MonitorFromPoint(new() { X = (r.L + r.R) / 2, Y = (r.T + r.B) / 2 }, 2), ref mi);
        Title = "Winnow recording";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = ShowActivated = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        FontFamily = Look.Font;
        SetResourceReference(BackgroundProperty, "Bg");
        time.SetResourceReference(TextBlock.ForegroundProperty, "Text");
        var says = new TextBlock { Text = "Stop", FontSize = 13, FontWeight = FontWeights.Medium, Margin = new Thickness(12, 0, 12, 0) };
        says.SetResourceReference(TextBlock.ForegroundProperty, "Text");
        var end = new Button { Style = (Style)Application.Current.Resources["Flat"], Height = 28, Content = says };
        end.SetResourceReference(BackgroundProperty, "Pick");
        AutomationProperties.SetName(end, "Stop recording");
        end.Click += (_, _) => stop();
        Content = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(13, 6, 6, 6), Children = { new Ellipse { Width = 9, Height = 9, Fill = new SolidColorBrush(Color.FromRgb(0xE5, 0x48, 0x4D)), VerticalAlignment = VerticalAlignment.Center }, time, end } };
        SourceInitialized += (_, _) => Dress(this);
        ContentRendered += (_, _) =>
        {
            // Under it, or above it, or else inside at the bottom.
            double s = VisualTreeHelper.GetDpi(this).DpiScaleX;
            int w = (int)(ActualWidth * s), h = (int)(ActualHeight * s), gap = (int)(10 * s);
            int y = r.B + gap + h <= mi.monitor.B ? r.B + gap : r.T - gap - h >= mi.monitor.T ? r.T - gap - h : r.B - gap * 2 - h;
            Native.SetWindowPos(new WindowInteropHelper(this).Handle, -1, Math.Clamp((r.L + r.R - w) / 2, mi.monitor.L, Math.Max(mi.monitor.L, mi.monitor.R - w)), y, 0, 0, 0x11);
        };
        (Left, Top) = (mi.monitor.L + 40, mi.monitor.T + 40);
        beat.Tick += (_, _) => { var t = length(); time.Text = t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss"); };
        beat.Start();
        if (r.L > mi.monitor.L || r.T > mi.monitor.T || r.R < mi.monitor.R || r.B < mi.monitor.B)
        {
            edge = new Window { Title = "Winnow recording edge", WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, AllowsTransparency = true, Background = Brushes.Transparent, ShowInTaskbar = false, ShowActivated = false, Topmost = true, IsHitTestVisible = false, Width = 10, Height = 10, Left = Left, Top = Top,
                Content = new Border { BorderBrush = new SolidColorBrush(Color.FromRgb(0xE5, 0x48, 0x4D)), BorderThickness = new Thickness(2) } };
            edge.SourceInitialized += (_, _) =>
            {
                var h = new WindowInteropHelper(edge).Handle;
                HwndSource.FromHwnd(h)!.AddHook((IntPtr _, int msg, IntPtr _, IntPtr _, ref bool handled) => { if (msg == 0x2E0) handled = true; return 0; });
                Dress(edge);
                Native.SetWindowLongPtr(h, -20, Native.GetWindowLongPtr(h, -20) | 0x20); // clicks go through it
            };
            edge.ContentRendered += (_, _) =>
            {
                int t = (int)Math.Ceiling(2 * VisualTreeHelper.GetDpi(edge).DpiScaleX);
                Native.SetWindowPos(new WindowInteropHelper(edge).Handle, -1, r.L - t, r.T - t, r.R - r.L + 2 * t, r.B - r.T + 2 * t, 0x10);
            };
        }
        Closed += (_, _) => { beat.Stop(); edge?.Close(); };
    }

    public void Go() { edge?.Show(); Show(); }

    static void Dress(Window w)
    {
        var h = new WindowInteropHelper(w).Handle;
        Native.SetWindowLongPtr(h, -20, Native.GetWindowLongPtr(h, -20) | 0x08000080);
        SetWindowDisplayAffinity(h, 0x11); // not in pictures of the screen
        int round = 2;
        Native.DwmSetWindowAttribute(h, 33, ref round, 4);
    }
}
