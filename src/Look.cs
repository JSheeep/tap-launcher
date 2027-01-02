using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Winnow;

static class Look
{
    static readonly string[] Names = ["Bg", "Line", "Text", "Mut", "Sel", "Track", "Edge", "Pick", "Low", "Bad", "Tile"];
    // Quiet text and the selected row are see-through, so they also work on top of a cover's colors.
    static readonly string[] Light = ["#FCFCFC", "#EBEBEC", "#1B1B1C", "#AA1B1B1C", "#0C000004", "#CFCFD2", "#C2C2C7", "#16000004", "#A34F0C", "#B3362B", "#EBEBEC"];
    static readonly string[] Dark = ["#1B1B1C", "#2C2C2E", "#EDEDEE", "#9CEDEDF2", "#11FFFFFF", "#48484B", "#48484D", "#1BF8F8FF", "#F0A35C", "#F08A80", "#2C2C2E"];

    /// Corners: what stands by itself, and what's in it.
    public const double Outside = 14, Within = 8;

    /// Geist ships in the fonts folder next to the app. Without it, Windows' own font is used.
    public static readonly FontFamily Font = new(new global::System.Uri(global::System.AppContext.BaseDirectory), "./fonts/#Geist, Segoe UI Variable Text, Segoe UI, Tahoma");
    public static readonly FontFamily System = new("Segoe UI Variable Text, Segoe UI, Tahoma");

    /// Quiet text is a bit less quiet on top of a cover's colors, or it can't be read there.
    public static void Quiet(ResourceDictionary r, bool dark, bool color)
    {
        if (SystemParameters.HighContrast) return;
        var c = (Color)ColorConverter.ConvertFromString((dark ? Dark : Light)[3]);
        if (color) c.A = (byte)(dark ? 0xAA : 0xCC);
        if ((r["Mut"] as SolidColorBrush)?.Color == c) return;
        var b = new SolidColorBrush(c);
        b.Freeze();
        r["Mut"] = b;
    }

    /// With a contrast theme in Windows, every color comes from that.
    static string[] Contrast()
    {
        Color bg = SystemColors.WindowColor, text = SystemColors.WindowTextColor, pick = SystemColors.HighlightColor;
        static byte Mid(byte a, byte b) => (byte)(a + (b - a) / 4);
        var soft = Color.FromRgb(Mid(bg.R, pick.R), Mid(bg.G, pick.G), Mid(bg.B, pick.B)); // text stays plain to read on it
        string b = bg.ToString(), t = text.ToString(), s = soft.ToString();
        return [b, t, t, t, s, SystemColors.GrayTextColor.ToString(), t, s, t, t, s];
    }

    /// The selected row has the theme's own colors for that, text included.
    public static void Picked(FrameworkElement row, bool on)
    {
        bool has = row.Resources.Contains("Text");
        if (on && SystemParameters.HighContrast && !has)
        {
            foreach (string n in new[] { "Text", "Mut", "Mark", "Low", "Bad", "Edge" }) row.Resources[n] = SystemColors.HighlightTextBrush;
            row.Resources["Bg"] = row.Resources["Tile"] = row.Resources["Pick"] = SystemColors.HighlightBrush;
        }
        else if (has && !(on && SystemParameters.HighContrast)) row.Resources.Clear();
    }

    /// A menu takes its colors from what it belongs to, and a selected row has its own.
    public static void Plain(ResourceDictionary r)
    {
        if (SystemParameters.HighContrast) foreach (string n in Names.Append("Float")) r[n] = Application.Current.Resources[n];
    }

    public static void Apply(ResourceDictionary r, bool dark)
    {
        var p = SystemParameters.HighContrast ? Contrast() : dark ? Dark : Light;
        for (int i = 0; i < Names.Length; i++)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(p[i]));
            b.Freeze();
            r[Names[i]] = b;
        }
        r[SystemParameters.MenuPopupAnimationKey] = global::System.Windows.Controls.Primitives.PopupAnimation.None; // Windows fades menus, and for a moment what's under them shows through
    }

    public const string Xaml = """
<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
  <Style x:Key="Flat" TargetType="ButtonBase">
    <Setter Property="Foreground" Value="{DynamicResource Text}"/>
    <Setter Property="Background" Value="Transparent"/>
    <Setter Property="Focusable" Value="False"/>
    <Setter Property="Template"><Setter.Value>
      <ControlTemplate TargetType="ButtonBase">
        <Grid>
          <Border Background="{TemplateBinding Background}" CornerRadius="8"/>
          <Border x:Name="Over" Background="{DynamicResource Text}" CornerRadius="8" Opacity="0"/>
          <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
        </Grid>
        <ControlTemplate.Triggers>
          <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Over" Property="Opacity" Value="0.08"/></Trigger>
          <Trigger Property="IsPressed" Value="True"><Setter TargetName="Over" Property="Opacity" Value="0.16"/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>
  <Style x:Key="Row" TargetType="ButtonBase">
    <Setter Property="Foreground" Value="{DynamicResource Text}"/>
    <Setter Property="Focusable" Value="False"/>
    <Setter Property="Template"><Setter.Value>
      <ControlTemplate TargetType="ButtonBase"><Border Background="Transparent" Padding="10,0"><ContentPresenter VerticalAlignment="Center"/></Border></ControlTemplate>
    </Setter.Value></Setter>
  </Style>
  <Style x:Key="Vol" TargetType="Slider">
    <Setter Property="Focusable" Value="False"/>
    <Setter Property="IsMoveToPointEnabled" Value="True"/>
    <Setter Property="Template"><Setter.Value>
      <ControlTemplate TargetType="Slider">
        <Grid Background="Transparent">
          <Border Height="4" CornerRadius="2" Background="{DynamicResource Text}" Opacity="0.2" Margin="6,0"/>
          <Track x:Name="PART_Track">
            <Track.DecreaseRepeatButton><RepeatButton Command="Slider.DecreaseLarge" Focusable="False"><RepeatButton.Template><ControlTemplate TargetType="RepeatButton"><Grid Background="Transparent"><Border Height="4" CornerRadius="2" Background="{DynamicResource Text}" Margin="6,0,-4,0"/></Grid></ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton>
            <Track.IncreaseRepeatButton><RepeatButton Command="Slider.IncreaseLarge" Focusable="False"><RepeatButton.Template><ControlTemplate TargetType="RepeatButton"><Grid Background="Transparent"/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton>
            <Track.Thumb><Thumb Width="12" Focusable="False"><Thumb.Template><ControlTemplate TargetType="Thumb"><Grid Background="Transparent"><Ellipse Width="12" Height="12" Fill="{DynamicResource Text}"/></Grid></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
          </Track>
        </Grid>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>
  <Style x:Key="Bar" TargetType="ScrollBar">
    <Setter Property="Focusable" Value="False"/>
    <Setter Property="Template"><Setter.Value>
      <ControlTemplate TargetType="ScrollBar">
        <Grid Background="Transparent">
          <Track x:Name="PART_Track" IsDirectionReversed="True">
            <Track.Thumb><Thumb MinHeight="24"><Thumb.Template><ControlTemplate TargetType="Thumb"><Grid Background="Transparent"><Border Width="3" CornerRadius="1.5" Background="{DynamicResource Mut}" Opacity="0.7" Margin="0,4"/></Grid></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
          </Track>
        </Grid>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>
  <Style x:Key="Scroll" TargetType="ScrollViewer">
    <Setter Property="Focusable" Value="False"/>
    <Setter Property="Template"><Setter.Value>
      <ControlTemplate TargetType="ScrollViewer">
        <Grid>
          <ScrollContentPresenter/>
          <ScrollBar x:Name="PART_VerticalScrollBar" Opacity="0" Style="{StaticResource Bar}" HorizontalAlignment="Right" Width="8" MinWidth="8" Value="{TemplateBinding VerticalOffset}" Maximum="{TemplateBinding ScrollableHeight}" ViewportSize="{TemplateBinding ViewportHeight}" Visibility="{TemplateBinding ComputedVerticalScrollBarVisibility}"/>
        </Grid>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>
  <Style TargetType="ContextMenu">
    <Setter Property="Foreground" Value="{DynamicResource Text}"/>
        <Setter Property="FontSize" Value="13"/>
    <Setter Property="Template"><Setter.Value>
      <ControlTemplate TargetType="ContextMenu">
        <Grid Margin="16,8,16,22">
          <Border CornerRadius="14" Background="{DynamicResource Bg}"><Border.Effect><DropShadowEffect BlurRadius="18" ShadowDepth="5" Direction="270" Opacity="0.34"/></Border.Effect></Border>
          <Border CornerRadius="14" Background="{DynamicResource Float}" BorderBrush="{DynamicResource Edge}" BorderThickness="1" Padding="5"><StackPanel IsItemsHost="True" KeyboardNavigation.DirectionalNavigation="Cycle"/></Border>
        </Grid>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>
  <Style TargetType="MenuItem">
    <Setter Property="Foreground" Value="{DynamicResource Text}"/>
    <Setter Property="Template"><Setter.Value>
      <ControlTemplate TargetType="MenuItem">
        <Border x:Name="B" Background="Transparent" CornerRadius="8" Padding="10,0" Height="34" MinWidth="96">
          <DockPanel VerticalAlignment="Center">
            <TextBlock x:Name="Tick" DockPanel.Dock="Right" Text="&#x2713;" Foreground="{DynamicResource Text}" Margin="16,0,0,0" Visibility="Collapsed"/>
            <ContentPresenter ContentSource="Header"/>
          </DockPanel>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property="IsHighlighted" Value="True"><Setter TargetName="B" Property="Background" Value="{DynamicResource Sel}"/></Trigger>
          <Trigger Property="IsChecked" Value="True"><Setter TargetName="Tick" Property="Visibility" Value="Visible"/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>
</ResourceDictionary>
""";
}
