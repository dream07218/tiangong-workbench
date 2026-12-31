using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;

namespace QmModern {
  /// <summary>
  /// 夜穹鎏金主题：深空墨蓝 + 香槟金单色强调 + 青玉状态色，圆角卡片、柔和辉光、细金线。
  /// 图标来自 Lucide（ISC），标题使用 Noto Serif SC，正文使用微软雅黑 UI，数字使用 Cascadia Mono。
  /// 所有 Brush 字段只创建一次、切换主题时原地改色，保证已创建控件同步换肤。
  /// </summary>
  public static class Theme {
    public static bool IsDark = true;

    public static SolidColorBrush Bg0, SideBg, Bg1, Bg2, Bg3;
    public static SolidColorBrush Border1, Border2;
    public static SolidColorBrush Text1, Text2, Text3;
    public static SolidColorBrush Accent, AccentHover, AccentSoft, AccentText;
    public static SolidColorBrush Success, Danger, Warn;
    public static SolidColorBrush Hover, ScrollThumb, RowHover, KeyBg;
    public static SolidColorBrush TitleBg, TitleFg, TitleDim;

    public static Brush AccentGrad, LogoGrad, GlowBrush1, GlowBrush2, GridBrush;

    static SolidColorBrush _gridDot;

    // 十种宝石色：琥珀 / 青金石 / 翡翠 / 杏橙 / 珊瑚 / 长春花 / 紫晶 / 天青 / 雾蓝 / 古铜
    public static Color[] ToolAccent = new Color[] {
      Hex("#E8B15A"), Hex("#5B9BF5"), Hex("#45C79B"), Hex("#E99A62"), Hex("#E86A78"), Hex("#818CFF"),
      Hex("#B48CF2"), Hex("#4CC3D9"), Hex("#78B4E6"), Hex("#D1A86A")
    };

    static DrawingBrush _gridBrush;

    public static Color Hex(string hex) { return (Color)ColorConverter.ConvertFromString(hex); }

    /// <summary>宽松解析颜色文本：#RGB / #RRGGBB / 不带 # 均可，返回不透明 RGB。</summary>
    public static bool TryParseHex(string input, out Color color) {
      color = Colors.Black;
      if (string.IsNullOrEmpty(input)) return false;
      string s = input.Trim();
      if (s.StartsWith("#")) s = s.Substring(1);
      if (s.Length == 8) s = s.Substring(2); // 允许 #AARRGGBB，忽略 alpha
      if (s.Length == 3) s = new string(new char[] { s[0], s[0], s[1], s[1], s[2], s[2] });
      if (s.Length != 6) return false;
      int v;
      if (!int.TryParse(s, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out v)) return false;
      color = Color.FromRgb((byte)((v >> 16) & 0xFF), (byte)((v >> 8) & 0xFF), (byte)(v & 0xFF));
      return true;
    }

    public static string NormalizeHex(string input) {
      Color c;
      if (!TryParseHex(input, out c)) return null;
      return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");
    }

    public static Color Mix(Color a, Color b, double t) {
      if (t < 0) t = 0; if (t > 1) t = 1;
      return Color.FromRgb((byte)Math.Round(a.R + (b.R - a.R) * t), (byte)Math.Round(a.G + (b.G - a.G) * t), (byte)Math.Round(a.B + (b.B - a.B) * t));
    }

    /// <summary>按当前 Config.Pattern 重绘底纹（dots 星砂 / grid 经纬 / lines 流光 / none 无）。</summary>
    public static void RebuildPattern() {
      if (_gridBrush == null) return;
      string pattern = (Config.Pattern ?? "dots").Trim().ToLowerInvariant();
      DrawingGroup dg = new DrawingGroup();
      if (pattern == "dots") {
        GeometryGroup gg = new GeometryGroup();
        gg.Children.Add(new EllipseGeometry(new Point(6, 7), 1.25, 1.25));
        gg.Children.Add(new EllipseGeometry(new Point(22, 21), 0.75, 0.75));
        gg.Children.Add(new EllipseGeometry(new Point(25, 5), 0.55, 0.55));
        dg.Children.Add(new GeometryDrawing(_gridDot, null, gg));
      } else if (pattern == "grid") {
        GeometryGroup gg = new GeometryGroup();
        gg.Children.Add(new RectangleGeometry(new Rect(0, 0, 32, 0.7)));
        gg.Children.Add(new RectangleGeometry(new Rect(0, 0, 0.7, 32)));
        dg.Children.Add(new GeometryDrawing(_gridDot, null, gg));
      } else if (pattern == "lines") {
        GeometryGroup gg = new GeometryGroup();
        gg.Children.Add(new RectangleGeometry(new Rect(0, 0, 32, 0.8)));
        dg.Children.Add(new GeometryDrawing(_gridDot, null, gg));
      }
      _gridBrush.Drawing = dg;
    }

    static SolidColorBrush Brush() {
      return new SolidColorBrush(Colors.Transparent); // 不冻结，切换主题时原地改色
    }

    static LinearGradientBrush MakeGradient() {
      LinearGradientBrush g = new LinearGradientBrush();
      g.StartPoint = new Point(0, 0); g.EndPoint = new Point(1, 0.9);
      g.GradientStops.Add(new GradientStop(Colors.Transparent, 0));
      g.GradientStops.Add(new GradientStop(Colors.Transparent, 0.5));
      g.GradientStops.Add(new GradientStop(Colors.Transparent, 1));
      return g;
    }

    static RadialGradientBrush MakeGlow() {
      RadialGradientBrush g = new RadialGradientBrush();
      g.GradientStops.Add(new GradientStop(Colors.Transparent, 0));
      g.GradientStops.Add(new GradientStop(Colors.Transparent, 0.55));
      g.GradientStops.Add(new GradientStop(Colors.Transparent, 1));
      return g;
    }

    public static void Init() {
      Bg0 = Brush(); SideBg = Brush(); Bg1 = Brush(); Bg2 = Brush(); Bg3 = Brush();
      Border1 = Brush(); Border2 = Brush();
      Text1 = Brush(); Text2 = Brush(); Text3 = Brush();
      Accent = Brush(); AccentHover = Brush(); AccentSoft = Brush(); AccentText = Brush();
      Success = Brush(); Danger = Brush(); Warn = Brush();
      Hover = Brush(); ScrollThumb = Brush(); RowHover = Brush(); KeyBg = Brush();
      TitleBg = Brush(); TitleFg = Brush(); TitleDim = Brush();

      AccentGrad = MakeGradient();
      LogoGrad = MakeGradient();
      GlowBrush1 = MakeGlow();
      GlowBrush2 = MakeGlow();

      // 星砂 / 经纬 / 流光底纹（32px 网格，原地重绘以保持已创建控件同步）
      _gridDot = new SolidColorBrush(Color.FromArgb(0x22, 0xE7, 0xB7, 0x5C));
      _gridBrush = new DrawingBrush();
      _gridBrush.TileMode = TileMode.Tile;
      _gridBrush.Stretch = Stretch.Fill;
      _gridBrush.ViewboxUnits = BrushMappingMode.Absolute;
      _gridBrush.Viewbox = new Rect(0, 0, 32, 32);
      _gridBrush.ViewportUnits = BrushMappingMode.Absolute;
      _gridBrush.Viewport = new Rect(0, 0, 32, 32);
      GridBrush = _gridBrush;
      RebuildPattern();

      string xaml = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>

  <!-- 通用按钮：8px 圆角 + 细边 -->
  <Style x:Key='Btn' TargetType='Button'>
    <Setter Property='Foreground' Value='{DynamicResource Text1}'/>
    <Setter Property='Background' Value='{DynamicResource Bg2}'/>
    <Setter Property='BorderBrush' Value='{DynamicResource Border1}'/>
    <Setter Property='BorderThickness' Value='1'/>
    <Setter Property='FontFamily' Value='Microsoft YaHei UI, Segoe UI, Noto Sans SC'/>
    <Setter Property='FontWeight' Value='SemiBold'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='SnapsToDevicePixels' Value='True'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='Button'>
        <Border x:Name='bd' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='8' Padding='{TemplateBinding Padding}'>
          <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' RecognizesAccessKey='False'/>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='bd' Property='Opacity' Value='0.90'/></Trigger>
          <Trigger Property='IsPressed' Value='True'><Setter TargetName='bd' Property='Opacity' Value='0.72'/></Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter TargetName='bd' Property='Opacity' Value='0.32'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>

  <!-- 标题栏窗口按钮 -->
  <Style x:Key='WinBtn' TargetType='Button'>
    <Setter Property='Width' Value='40'/>
    <Setter Property='Height' Value='40'/>
    <Setter Property='Foreground' Value='{DynamicResource TitleFg}'/>
    <Setter Property='Background' Value='Transparent'/>
    <Setter Property='BorderThickness' Value='0'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='Button'>
        <Border x:Name='bd' Background='{TemplateBinding Background}' CornerRadius='6' Margin='2,0'>
          <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='bd' Property='Background' Value='{DynamicResource Hover}'/></Trigger>
          <Trigger Property='IsPressed' Value='True'><Setter TargetName='bd' Property='Background' Value='{DynamicResource AccentSoft}'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>

  <Style x:Key='WinBtnClose' TargetType='Button' BasedOn='{StaticResource WinBtn}'>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='Button'>
        <Border x:Name='bd' Background='{TemplateBinding Background}' CornerRadius='6' Margin='2,0'>
          <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='bd' Property='Background' Value='#C84552'/></Trigger>
          <Trigger Property='IsPressed' Value='True'><Setter TargetName='bd' Property='Background' Value='#A63541'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>

  <!-- 侧栏导航：圆角项 + 左侧金色指示条 -->
  <Style x:Key='NavItem' TargetType='RadioButton'>
    <Setter Property='Foreground' Value='{DynamicResource Text2}'/>
    <Setter Property='Background' Value='Transparent'/>
    <Setter Property='Height' Value='46'/>
    <Setter Property='Margin' Value='0,0,0,4'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='RadioButton'>
        <Border x:Name='bd' Background='{TemplateBinding Background}' BorderBrush='Transparent' BorderThickness='1' CornerRadius='10'>
          <Grid>
            <Border x:Name='ind' Width='3' Height='18' CornerRadius='1.5' Background='Transparent' HorizontalAlignment='Left' VerticalAlignment='Center' Margin='5,0,0,0'/>
            <ContentPresenter Margin='15,0,10,0' VerticalAlignment='Center'/>
          </Grid>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='bd' Property='Background' Value='{DynamicResource Hover}'/></Trigger>
          <Trigger Property='IsChecked' Value='True'>
            <Setter TargetName='bd' Property='Background' Value='{DynamicResource AccentSoft}'/>
            <Setter TargetName='ind' Property='Background' Value='{DynamicResource Accent}'/>
            <Setter Property='Foreground' Value='{DynamicResource Text1}'/>
          </Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>

  <!-- 胶囊拨动开关 -->
  <Style x:Key='Switch' TargetType='ToggleButton'>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='ToggleButton'>
        <Grid Width='44' Height='24' Background='Transparent'>
          <Border x:Name='trk' CornerRadius='12' Background='{DynamicResource Bg3}' BorderBrush='{DynamicResource Border2}' BorderThickness='1'/>
          <Border x:Name='knb' Width='16' Height='16' CornerRadius='8' Background='{DynamicResource Text3}' HorizontalAlignment='Left' VerticalAlignment='Center' Margin='4,0,0,0'/>
        </Grid>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='trk' Property='BorderBrush' Value='{DynamicResource Accent}'/></Trigger>
          <Trigger Property='IsChecked' Value='True'>
            <Setter TargetName='trk' Property='Background' Value='{DynamicResource Accent}'/>
            <Setter TargetName='trk' Property='BorderBrush' Value='{DynamicResource Accent}'/>
            <Setter TargetName='knb' Property='Background' Value='{DynamicResource AccentText}'/>
            <Setter TargetName='knb' Property='HorizontalAlignment' Value='Right'/>
            <Setter TargetName='knb' Property='Margin' Value='0,0,4,0'/>
          </Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.4'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>

  <!-- 圆角选项片 -->
  <Style x:Key='Chip' TargetType='RadioButton'>
    <Setter Property='Foreground' Value='{DynamicResource Text2}'/>
    <Setter Property='FontSize' Value='12'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='RadioButton'>
        <Border x:Name='bd' CornerRadius='8' Background='{DynamicResource Bg2}' BorderBrush='{DynamicResource Border1}' BorderThickness='1' Padding='12,5' Margin='0,0,7,6'>
          <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'>
            <Setter TargetName='bd' Property='Background' Value='{DynamicResource Bg3}'/>
            <Setter TargetName='bd' Property='BorderBrush' Value='{DynamicResource Border2}'/>
          </Trigger>
          <Trigger Property='IsChecked' Value='True'>
            <Setter TargetName='bd' Property='Background' Value='{DynamicResource Accent}'/>
            <Setter TargetName='bd' Property='BorderBrush' Value='{DynamicResource Accent}'/>
            <Setter Property='Foreground' Value='{DynamicResource AccentText}'/>
            <Setter Property='FontWeight' Value='SemiBold'/>
          </Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.4'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>

  <!-- 滑块：4px 轨道 + 圆形金色指针 -->
  <Style x:Key='SliderModern' TargetType='Slider'>
    <Setter Property='Height' Value='24'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='Slider'>
        <Grid Background='Transparent' Margin='0,5,0,0'>
          <Border Height='4' CornerRadius='2' Background='{DynamicResource Bg3}' VerticalAlignment='Center'/>
          <Track x:Name='PART_Track'>
            <Track.DecreaseRepeatButton>
              <RepeatButton Command='Slider.DecreaseLarge' Focusable='False'>
                <RepeatButton.Template>
                  <ControlTemplate TargetType='RepeatButton'>
                    <Border Height='4' CornerRadius='2' Background='{DynamicResource Accent}' VerticalAlignment='Center'/>
                  </ControlTemplate>
                </RepeatButton.Template>
              </RepeatButton>
            </Track.DecreaseRepeatButton>
            <Track.IncreaseRepeatButton>
              <RepeatButton Command='Slider.IncreaseLarge' Focusable='False'>
                <RepeatButton.Template>
                  <ControlTemplate TargetType='RepeatButton'>
                    <Border Height='4' Background='Transparent' VerticalAlignment='Center'/>
                  </ControlTemplate>
                </RepeatButton.Template>
              </RepeatButton>
            </Track.IncreaseRepeatButton>
            <Track.Thumb>
              <Thumb Width='14' Height='14'>
                <Thumb.Template>
                  <ControlTemplate TargetType='Thumb'>
                    <Border Background='{DynamicResource Accent}' BorderBrush='{DynamicResource Bg0}' BorderThickness='2' CornerRadius='7'/>
                  </ControlTemplate>
                </Thumb.Template>
              </Thumb>
            </Track.Thumb>
          </Track>
        </Grid>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>

  <!-- 输入框 -->
  <Style x:Key='Input' TargetType='TextBox'>
    <Setter Property='Foreground' Value='{DynamicResource Text1}'/>
    <Setter Property='Background' Value='{DynamicResource Bg2}'/>
    <Setter Property='BorderBrush' Value='{DynamicResource Border1}'/>
    <Setter Property='BorderThickness' Value='1'/>
    <Setter Property='CaretBrush' Value='{DynamicResource Text1}'/>
    <Setter Property='SelectionBrush' Value='{DynamicResource Accent}'/>
    <Setter Property='FontSize' Value='12.5'/>
    <Setter Property='Padding' Value='10,7'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='TextBox'>
        <Border x:Name='bd' CornerRadius='8' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}'>
          <ScrollViewer x:Name='PART_ContentHost' Margin='{TemplateBinding Padding}' VerticalAlignment='Center'/>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='bd' Property='BorderBrush' Value='{DynamicResource Border2}'/></Trigger>
          <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='bd' Property='BorderBrush' Value='{DynamicResource Accent}'/></Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>

  <!-- 滚动条：8px 细圆条 -->
  <Style TargetType='ScrollBar'>
    <Setter Property='Width' Value='8'/>
    <Setter Property='Background' Value='Transparent'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='ScrollBar'>
        <Grid Background='Transparent'>
          <Track x:Name='PART_Track' IsDirectionReversed='True'>
            <Track.DecreaseRepeatButton>
              <RepeatButton Command='ScrollBar.PageUpCommand' Focusable='False'>
                <RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template>
              </RepeatButton>
            </Track.DecreaseRepeatButton>
            <Track.IncreaseRepeatButton>
              <RepeatButton Command='ScrollBar.PageDownCommand' Focusable='False'>
                <RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template>
              </RepeatButton>
            </Track.IncreaseRepeatButton>
            <Track.Thumb>
              <Thumb>
                <Thumb.Template>
                  <ControlTemplate TargetType='Thumb'>
                    <Border x:Name='thb' Background='{DynamicResource ScrollThumb}' CornerRadius='3' Margin='1,0'/>
                  </ControlTemplate>
                </Thumb.Template>
              </Thumb>
            </Track.Thumb>
          </Track>
        </Grid>
        <ControlTemplate.Triggers>
          <Trigger Property='Orientation' Value='Horizontal'>
            <Setter Property='Height' Value='8'/>
            <Setter Property='Width' Value='Auto'/>
            <Setter TargetName='PART_Track' Property='IsDirectionReversed' Value='False'/>
          </Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>

  <!-- 提示气泡 -->
  <Style TargetType='ToolTip'>
    <Setter Property='Background' Value='#0C1422'/>
    <Setter Property='Foreground' Value='#F5F0E6'/>
    <Setter Property='BorderBrush' Value='#E7B75C'/>
    <Setter Property='BorderThickness' Value='1'/>
    <Setter Property='FontFamily' Value='Microsoft YaHei UI'/>
    <Setter Property='FontSize' Value='11.5'/>
    <Setter Property='HasDropShadow' Value='False'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='ToolTip'>
        <Border Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='8' Padding='10,6'>
          <ContentPresenter/>
        </Border>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>
</ResourceDictionary>";
      ResourceDictionary rd = (ResourceDictionary)XamlReader.Parse(xaml);
      Application.Current.Resources = rd;
      Apply(true);
    }

    public static void Apply(bool dark) {
      IsDark = dark;
      bool highContrast = false;
      try { highContrast = SystemParameters.HighContrast; } catch { }
      // 强调色：默认流金随深浅色适配；界面定制里选了自定义色则原样使用，并按亮度自动选深/浅文字
      Color accentColor = dark ? Hex("#E7B75C") : Hex("#B07A2C");
      Color accentHoverColor = dark ? Hex("#F7CE7E") : Hex("#94641E");
      Color accentTextColor = dark ? Hex("#18120A") : Hex("#FFFBF2");
      Color custom;
      if (!string.IsNullOrEmpty(Config.AccentHex) && TryParseHex(Config.AccentHex, out custom)) {
        accentColor = Color.FromRgb(custom.R, custom.G, custom.B);
        accentHoverColor = dark ? Mix(accentColor, Colors.White, 0.22) : Mix(accentColor, Colors.Black, 0.18);
        double lum = (0.299 * accentColor.R + 0.587 * accentColor.G + 0.114 * accentColor.B) / 255.0;
        accentTextColor = lum > 0.60 ? Hex("#17130E") : Hex("#FFFBF5");
      }
      if (highContrast) {
        // 系统高对比度模式：放弃装饰性配色，改用系统窗口/高亮颜色，并关闭辉光与底纹
        Color hcBg = SystemColors.WindowColor, hcFg = SystemColors.WindowTextColor;
        Color hcCtrl = SystemColors.ControlColor, hcCtrlFg = SystemColors.ControlTextColor;
        Color hcHi = SystemColors.HighlightColor, hcHiFg = SystemColors.HighlightTextColor;
        Color hcGray = SystemColors.GrayTextColor;
        accentColor = hcHi; accentHoverColor = hcHi; accentTextColor = hcHiFg;
        Bg0.Color = hcBg; SideBg.Color = hcCtrl;
        Bg1.Color = hcBg; Bg2.Color = hcCtrl; Bg3.Color = hcCtrl;
        Border1.Color = hcFg; Border2.Color = hcFg;
        Text1.Color = hcFg; Text2.Color = hcFg; Text3.Color = hcGray;
        AccentSoft.Color = hcBg;
        Success.Color = hcFg; Danger.Color = hcFg; Warn.Color = hcFg;
        Hover.Color = hcHi; ScrollThumb.Color = hcFg; RowHover.Color = hcHi; KeyBg.Color = hcBg;
        TitleBg.Color = hcCtrl; TitleFg.Color = hcCtrlFg; TitleDim.Color = hcCtrlFg;
        _gridDot.Color = Colors.Transparent;
      } else if (dark) {
        Bg0.Color = Hex("#080D16"); SideBg.Color = Hex("#0B121E");
        Bg1.Color = Hex("#101927"); Bg2.Color = Hex("#162235"); Bg3.Color = Hex("#1E2E47");
        Border1.Color = Hex("#1E2C42"); Border2.Color = Hex("#304866");
        Text1.Color = Hex("#F5F0E6"); Text2.Color = Hex("#A8B4C6"); Text3.Color = Hex("#70809A");
        AccentSoft.Color = Color.FromArgb(0x28, accentColor.R, accentColor.G, accentColor.B);
        Success.Color = Hex("#4ED6A3"); Danger.Color = Hex("#F06A73"); Warn.Color = Hex("#F0AE55");
        Hover.Color = Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF);
        ScrollThumb.Color = Color.FromArgb(0x55, 0xA8, 0xB4, 0xC6);
        RowHover.Color = Color.FromArgb(0x0C, 0xFF, 0xFF, 0xFF);
        KeyBg.Color = Hex("#18263C");
        TitleBg.Color = Hex("#050A12"); TitleFg.Color = Hex("#F5F0E6"); TitleDim.Color = Hex("#8C9AB2");
        _gridDot.Color = Color.FromArgb(0x1F, 0xE7, 0xB7, 0x5C);
      } else {
        Bg0.Color = Hex("#F1EFE8"); SideBg.Color = Hex("#E8E5DC");
        Bg1.Color = Hex("#FBFAF5"); Bg2.Color = Hex("#F1EEE4"); Bg3.Color = Hex("#E2DDD0");
        Border1.Color = Hex("#DAD4C6"); Border2.Color = Hex("#BEB6A4");
        Text1.Color = Hex("#131B27"); Text2.Color = Hex("#485465"); Text3.Color = Hex("#7A8595");
        AccentSoft.Color = Color.FromArgb(0x26, accentColor.R, accentColor.G, accentColor.B);
        Success.Color = Hex("#1D8A66"); Danger.Color = Hex("#C33E4A"); Warn.Color = Hex("#A66A18");
        Hover.Color = Color.FromArgb(0x10, 0x13, 0x1B, 0x27);
        ScrollThumb.Color = Color.FromArgb(0x48, 0x13, 0x1B, 0x27);
        RowHover.Color = Color.FromArgb(0x0A, 0x13, 0x1B, 0x27);
        KeyBg.Color = Hex("#E8E3D7");
        TitleBg.Color = Hex("#F8F5EE"); TitleFg.Color = Hex("#131B27"); TitleDim.Color = Hex("#6C7687");
        _gridDot.Color = Color.FromArgb(0x20, 0x9B, 0x74, 0x34);
      }
      Accent.Color = accentColor; AccentHover.Color = accentHoverColor; AccentText.Color = accentTextColor;
      UpdateGradient((LinearGradientBrush)AccentGrad, accentColor, dark);
      UpdateGradient((LinearGradientBrush)LogoGrad, accentColor, dark);
      if (highContrast) {
        foreach (GradientStop gs in ((LinearGradientBrush)AccentGrad).GradientStops) gs.Color = accentColor;
        foreach (GradientStop gs in ((LinearGradientBrush)LogoGrad).GradientStops) gs.Color = accentColor;
      }
      UpdateGlow((RadialGradientBrush)GlowBrush1, highContrast ? Hex("#000000") : (dark ? Hex("#1E7D96") : Hex("#5FA5BA")),
        highContrast ? (byte)0 : (dark ? (byte)0x3A : (byte)0x28));
      UpdateGlow((RadialGradientBrush)GlowBrush2, highContrast ? Hex("#000000") : (dark ? Hex("#C8913C") : Hex("#D9B36C")),
        highContrast ? (byte)0 : (dark ? (byte)0x24 : (byte)0x2C));
      RebuildPattern();

      ResourceDictionary r = Application.Current.Resources;
      SolidColorBrush[] all = new SolidColorBrush[] { Bg0, SideBg, Bg1, Bg2, Bg3, Border1, Border2, Text1, Text2, Text3,
        Accent, AccentHover, AccentSoft, AccentText, Success, Danger, Warn, Hover, ScrollThumb, RowHover, KeyBg, TitleBg, TitleFg, TitleDim };
      string[] names = new string[] { "Bg0", "SideBg", "Bg1", "Bg2", "Bg3", "Border1", "Border2", "Text1", "Text2", "Text3",
        "Accent", "AccentHover", "AccentSoft", "AccentText", "Success", "Danger", "Warn", "Hover", "ScrollThumb", "RowHover", "KeyBg", "TitleBg", "TitleFg", "TitleDim" };
      for (int i = 0; i < all.Length; i++) r[names[i]] = new SolidColorBrush(all[i].Color);
    }

    static void UpdateGradient(LinearGradientBrush g, Color accent, bool dark) {
      g.GradientStops[0].Color = Mix(accent, Colors.White, dark ? 0.30 : 0.16);
      g.GradientStops[1].Color = accent;
      g.GradientStops[2].Color = Mix(accent, Colors.Black, dark ? 0.12 : 0.22);
    }

    static void UpdateGlow(RadialGradientBrush g, Color c, byte a) {
      g.GradientStops[0].Color = Color.FromArgb(a, c.R, c.G, c.B);
      g.GradientStops[1].Color = Color.FromArgb((byte)(a * 0.45), c.R, c.G, c.B);
      g.GradientStops[2].Color = Color.FromArgb(0, c.R, c.G, c.B);
    }
  }
}