using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

public enum AppTheme
{
    Light = 0,
    Dark = 1,
    Gamer = 2
}

public class ThemePalette
{
    public AppTheme Kind { get; set; }
    public Brush WindowBg { get; set; }
    public Brush TitleBarBg { get; set; }
    public Brush SidebarBg { get; set; }
    public Brush ContentBg { get; set; }
    public Brush CardBg { get; set; }
    public Brush CardHoverBg { get; set; }
    public Brush SubSurfaceBg { get; set; }
    public Brush GuideBg { get; set; }
    public Brush GuideBorder { get; set; }
    public Brush Border { get; set; }
    public Brush Divider { get; set; }
    public Brush TextPrimary { get; set; }
    public Brush TextSecondary { get; set; }
    public Brush TextMuted { get; set; }
    public Brush Accent { get; set; }
    public Brush Violet { get; set; }
    public Brush PrimaryGrad { get; set; }
    public Brush CpuGaugeGrad { get; set; }
    public Brush RamGaugeGrad { get; set; }
    public Brush GpuGaugeGrad { get; set; }
    public Brush NetGaugeGrad { get; set; }
    public Brush TrackBg { get; set; }
    public Brush NavActiveBg { get; set; }
    public Brush NavActiveText { get; set; }
    public Brush NavActiveIcon { get; set; }
    public Brush NavIdleIcon { get; set; }
    public Brush StatusPillBg { get; set; }
    public Brush StatusPillBorder { get; set; }
    public Brush StatusPillFg { get; set; }
    public Brush ButtonBg { get; set; }
    public Brush ButtonBorder { get; set; }
    public Brush ToggleOffBg { get; set; }
    public Brush ToggleOnBg { get; set; }
    public Color AccentColor { get; set; }
    public Color GlowColor { get; set; }
    public Color SparkGridColor { get; set; }

    public static SolidColorBrush B(string hex)
    {
        var br = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        br.Freeze();
        return br;
    }

    public static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    public static LinearGradientBrush Grad(string c1, string c2, double angle = 0)
    {
        var g = new LinearGradientBrush(C(c1), C(c2), angle);
        g.Freeze();
        return g;
    }

    private static readonly System.Collections.Generic.Dictionary<AppTheme, ThemePalette> _paletteCache =
        new System.Collections.Generic.Dictionary<AppTheme, ThemePalette>();
    private Style _cachedScrollBarStyle;

    public static ThemePalette Create(AppTheme kind)
    {
        if (_paletteCache.TryGetValue(kind, out var cached)) return cached;
        var built = CreateUncached(kind);
        _paletteCache[kind] = built;
        return built;
    }

    private static ThemePalette CreateUncached(AppTheme kind)
    {
        if (kind == AppTheme.Light)
        {
            var contentBg = new LinearGradientBrush(C("#F8FAFD"), C("#F3F6FB"), 135);
            contentBg.Freeze();
            return new ThemePalette
            {
                Kind = AppTheme.Light,
                WindowBg = B("#F5F7FB"),
                TitleBarBg = B("#FFFFFF"),
                SidebarBg = B("#FFFFFF"),
                ContentBg = contentBg,
                CardBg = B("#FFFFFF"),
                CardHoverBg = B("#F8FAFC"),
                SubSurfaceBg = B("#F1F5F9"),
                GuideBg = B("#F6F8FB"),
                GuideBorder = B("#E2E8F0"),
                Border = B("#E2E8F0"),
                Divider = B("#E8EDF4"),
                TextPrimary = B("#121728"),
                TextSecondary = B("#334155"),
                TextMuted = B("#64748B"),
                Accent = B("#E11D48"),
                Violet = B("#7C3AED"),
                PrimaryGrad = Grad("#F43F5E", "#7C3AED", 0),
                CpuGaugeGrad = Grad("#F43F5E", "#E11D48", 0),
                RamGaugeGrad = Grad("#8B5CF6", "#6D28D9", 0),
                GpuGaugeGrad = Grad("#F43F5E", "#BE123C", 0),
                NetGaugeGrad = Grad("#475569", "#7C3AED", 0),
                TrackBg = B("#E5E9F0"),
                NavActiveBg = B("#FDF0F4"),
                NavActiveText = B("#D6204A"),
                NavActiveIcon = B("#E11D48"),
                NavIdleIcon = B("#475569"),
                StatusPillBg = B("#DCFCE7"),
                StatusPillBorder = B("#BBF7D0"),
                StatusPillFg = B("#15803D"),
                ButtonBg = B("#F8FAFC"),
                ButtonBorder = B("#CBD5E1"),
                ToggleOffBg = B("#CBD5E1"),
                ToggleOnBg = B("#E11D48"),
                AccentColor = C("#E11D48"),
                GlowColor = C("#9333EA"),
                SparkGridColor = C("#14000000")
            };
        }

        if (kind == AppTheme.Gamer)
        {
            var contentBg = new RadialGradientBrush
            {
                GradientOrigin = new Point(0.65, 0.15),
                Center = new Point(0.65, 0.15),
                RadiusX = 0.85,
                RadiusY = 0.85,
                GradientStops = new GradientStopCollection
                {
                    new GradientStop(C("#260C14"), 0.0),
                    new GradientStop(C("#14070B"), 0.55),
                    new GradientStop(C("#0E0508"), 1.0)
                }
            };
            contentBg.Freeze();
            return new ThemePalette
            {
                Kind = AppTheme.Gamer,
                WindowBg = B("#0F0609"),
                TitleBarBg = B("#17090D"),
                SidebarBg = B("#14080B"),
                ContentBg = contentBg,
                CardBg = B("#200D13"),
                CardHoverBg = B("#2B1119"),
                SubSurfaceBg = B("#2B121A"),
                GuideBg = B("#33141D"),
                GuideBorder = B("#592231"),
                Border = B("#471C28"),
                Divider = B("#36151E"),
                TextPrimary = B("#FFF5F7"),
                TextSecondary = B("#F1D2D8"),
                TextMuted = B("#C59AA3"),
                Accent = B("#FF2A4B"),
                Violet = B("#D91636"),
                PrimaryGrad = Grad("#FF3355", "#C8102E", 0),
                CpuGaugeGrad = Grad("#FF3B5C", "#E11D48", 0),
                RamGaugeGrad = Grad("#FF3B5C", "#BE123C", 0),
                GpuGaugeGrad = Grad("#FF3B5C", "#E11D48", 0),
                NetGaugeGrad = Grad("#FF4D6A", "#C8102E", 0),
                TrackBg = B("#3C1822"),
                NavActiveBg = B("#3B121C"),
                NavActiveText = B("#FFFFFF"),
                NavActiveIcon = B("#FF3355"),
                NavIdleIcon = B("#A87E88"),
                StatusPillBg = B("#38111A"),
                StatusPillBorder = B("#B91C3C"),
                StatusPillFg = B("#FF7A90"),
                ButtonBg = B("#2C1119"),
                ButtonBorder = B("#5B2433"),
                ToggleOffBg = B("#481F2A"),
                ToggleOnBg = B("#FF2A4B"),
                AccentColor = C("#FF2A4B"),
                GlowColor = C("#FF1E42"),
                SparkGridColor = C("#28FF4060")
            };
        }

        // Dark Theme (Escuro.webp)
        var darkBg = new RadialGradientBrush
        {
            GradientOrigin = new Point(0.3, 0.1),
            Center = new Point(0.3, 0.1),
            RadiusX = 0.9,
            RadiusY = 0.9,
            GradientStops = new GradientStopCollection
            {
                new GradientStop(C("#161D2F"), 0.0),
                new GradientStop(C("#101522"), 0.55),
                new GradientStop(C("#0D111B"), 1.0)
            }
        };
        darkBg.Freeze();
        return new ThemePalette
        {
            Kind = AppTheme.Dark,
            WindowBg = B("#0E121D"),
            TitleBarBg = B("#141926"),
            SidebarBg = B("#161C2A"),
            ContentBg = darkBg,
            CardBg = B("#1B2233"),
            CardHoverBg = B("#222B40"),
            SubSurfaceBg = B("#21293C"),
            GuideBg = B("#233046"),
            GuideBorder = B("#354563"),
            Border = B("#2E384F"),
            Divider = B("#262F44"),
            TextPrimary = B("#F8FAFF"),
            TextSecondary = B("#D5DDF0"),
            TextMuted = B("#94A3BD"),
            Accent = B("#F43F5E"),
            Violet = B("#8B5CF6"),
            PrimaryGrad = Grad("#FF4365", "#8B5CF6", 0),
            CpuGaugeGrad = Grad("#F43F5E", "#A855F7", 0),
            RamGaugeGrad = Grad("#8B5CF6", "#6366F1", 0),
            GpuGaugeGrad = Grad("#EC4899", "#8B5CF6", 0),
            NetGaugeGrad = Grad("#6366F1", "#38BDF8", 0),
            TrackBg = B("#2C354C"),
            NavActiveBg = B("#252E42"),
            NavActiveText = B("#FFFFFF"),
            NavActiveIcon = B("#F43F5E"),
            NavIdleIcon = B("#8896B0"),
            StatusPillBg = B("#113229"),
            StatusPillBorder = B("#1E5B48"),
            StatusPillFg = B("#4ADE80"),
            ButtonBg = B("#242D42"),
            ButtonBorder = B("#3B4763"),
            ToggleOffBg = B("#37435D"),
            ToggleOnBg = B("#F43F5E"),
            AccentColor = C("#F43F5E"),
            GlowColor = C("#8B5CF6"),
            SparkGridColor = C("#2294A3B8")
        };
    }

    /// <summary>
    /// Modern slim Fluent 2 ScrollBar Style matching the active app theme (Claro / Escuro / Gamer),
    /// eliminating WPF's default light-gray Windows Aero scrollbar.
    /// </summary>
    public Style BuildScrollBarStyle()
    {
        if (_cachedScrollBarStyle != null) return _cachedScrollBarStyle;
        string trackBgHex = Kind == AppTheme.Light ? "#00FFFFFF" : "#00FFFFFF";
        string thumbIdleHex = Kind == AppTheme.Light ? "#CBD5E1" : Kind == AppTheme.Gamer ? "#6B2435" : "#354463";
        string thumbHoverHex = Kind == AppTheme.Light ? "#94A3B8" : Kind == AppTheme.Gamer ? "#FF2A4B" : "#F43F5E";
        string thumbDragHex = Kind == AppTheme.Light ? "#E11D48" : Kind == AppTheme.Gamer ? "#FF4D6A" : "#8B5CF6";

        string xaml = $@"
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
       TargetType='{{x:Type ScrollBar}}'>
  <Setter Property='OverridesDefaultStyle' Value='True'/>
  <Setter Property='Background' Value='{trackBgHex}'/>
  <Style.Triggers>
    <Trigger Property='Orientation' Value='Vertical'>
      <Setter Property='Width' Value='10'/>
      <Setter Property='MinWidth' Value='10'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='{{x:Type ScrollBar}}'>
            <Border Background='Transparent' Padding='2,4,2,4'>
              <Track x:Name='PART_Track' IsDirectionReversed='True'>
                <Track.DecreaseRepeatButton>
                  <RepeatButton Command='ScrollBar.PageUpCommand' Opacity='0' Focusable='False'/>
                </Track.DecreaseRepeatButton>
                <Track.IncreaseRepeatButton>
                  <RepeatButton Command='ScrollBar.PageDownCommand' Opacity='0' Focusable='False'/>
                </Track.IncreaseRepeatButton>
                <Track.Thumb>
                  <Thumb>
                    <Thumb.Template>
                      <ControlTemplate TargetType='{{x:Type Thumb}}'>
                        <Border x:Name='ThumbPill' Background='{thumbIdleHex}' CornerRadius='3.5' MinHeight='32'/>
                        <ControlTemplate.Triggers>
                          <Trigger Property='IsMouseOver' Value='True'>
                            <Setter TargetName='ThumbPill' Property='Background' Value='{thumbHoverHex}'/>
                          </Trigger>
                          <Trigger Property='IsDragging' Value='True'>
                            <Setter TargetName='ThumbPill' Property='Background' Value='{thumbDragHex}'/>
                          </Trigger>
                        </ControlTemplate.Triggers>
                      </ControlTemplate>
                    </Thumb.Template>
                  </Thumb>
                </Track.Thumb>
              </Track>
            </Border>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Trigger>
    <Trigger Property='Orientation' Value='Horizontal'>
      <Setter Property='Height' Value='10'/>
      <Setter Property='MinHeight' Value='10'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='{{x:Type ScrollBar}}'>
            <Border Background='Transparent' Padding='4,2,4,2'>
              <Track x:Name='PART_Track' IsDirectionReversed='False'>
                <Track.DecreaseRepeatButton>
                  <RepeatButton Command='ScrollBar.PageLeftCommand' Opacity='0' Focusable='False'/>
                </Track.DecreaseRepeatButton>
                <Track.IncreaseRepeatButton>
                  <RepeatButton Command='ScrollBar.PageRightCommand' Opacity='0' Focusable='False'/>
                </Track.IncreaseRepeatButton>
                <Track.Thumb>
                  <Thumb>
                    <Thumb.Template>
                      <ControlTemplate TargetType='{{x:Type Thumb}}'>
                        <Border x:Name='HThumbPill' Background='{thumbIdleHex}' CornerRadius='3.5' MinWidth='32'/>
                        <ControlTemplate.Triggers>
                          <Trigger Property='IsMouseOver' Value='True'>
                            <Setter TargetName='HThumbPill' Property='Background' Value='{thumbHoverHex}'/>
                          </Trigger>
                          <Trigger Property='IsDragging' Value='True'>
                            <Setter TargetName='HThumbPill' Property='Background' Value='{thumbDragHex}'/>
                          </Trigger>
                        </ControlTemplate.Triggers>
                      </ControlTemplate>
                    </Thumb.Template>
                  </Thumb>
                </Track.Thumb>
              </Track>
            </Border>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Trigger>
  </Style.Triggers>
</Style>";

        _cachedScrollBarStyle = (Style)System.Windows.Markup.XamlReader.Parse(xaml);
        return _cachedScrollBarStyle;
    }
}
