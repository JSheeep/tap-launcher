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

/// A small note at the bottom of the screen with what was just caught. Click it to open that.
sealed class CaughtTab : Window
{
    static CaughtTab? now;

    public static void Show(string says, BitmapSource? picture, Action? open)
    {
        now?.Close();
        now = new CaughtTab(says, picture, open);
        now.Show();
    }

    CaughtTab(string says, BitmapSource? picture, Action? open)
    {
        Title = "Winnow caught";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = ShowActivated = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        FontFamily = Look.Font;
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        if (picture != null)
        {
            double by = Math.Min(72.0 / picture.PixelWidth, 44.0 / picture.PixelHeight);
            var small = new Image { Source = picture, Width = Math.Max(12, picture.PixelWidth * by), Height = Math.Max(8, picture.PixelHeight * by), Margin = new Thickness(0, 0, 12, 0) };
            RenderOptions.SetBitmapScalingMode(small, BitmapScalingMode.HighQuality);
            row.Children.Add(small);
        }
        var text = new TextBlock { Text = says, FontSize = 14, FontWeight = FontWeights.Medium, VerticalAlignment = VerticalAlignment.Center };
        text.SetResourceReference(TextBlock.ForegroundProperty, "Text");
        row.Children.Add(text);
        var box = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Padding = new Thickness(12, 10, 16, 10), MinHeight = 44, HorizontalAlignment = HorizontalAlignment.Center, Child = row };
        box.SetResourceReference(Border.BackgroundProperty, "Bg");
        box.SetResourceReference(Border.BorderBrushProperty, "Edge");
        Content = box;
        AutomationProperties.SetName(this, says);
        SourceInitialized += (_, _) => { var h = new WindowInteropHelper(this).Handle; Native.SetWindowLongPtr(h, -20, Native.GetWindowLongPtr(h, -20) | 0x08000080); };
        SizeChanged += (_, _) => { var a = SystemParameters.WorkArea; Left = a.Left + (a.Width - ActualWidth) / 2; Top = a.Bottom - ActualHeight - 24 - Notice.Tall; };
        if (open != null) { box.Cursor = System.Windows.Input.Cursors.Hand; box.MouseLeftButtonUp += (_, _) => { Close(); open(); }; }
        var end = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        end.Tick += (_, _) => { if (!IsMouseOver) Close(); };
        end.Start();
        Closed += (_, _) => { end.Stop(); if (now == this) now = null; };
    }
}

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
