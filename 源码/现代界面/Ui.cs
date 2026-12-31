using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace QmModern {
  public static class Ui {
    public const string IconFont = "Segoe Fluent Icons, Segoe MDL2 Assets";
    public const string UiFont = "Microsoft YaHei UI, Segoe UI, Noto Sans SC";
    public const string NumFont = "Cascadia Mono, Consolas, Microsoft YaHei UI";
    public const string DisplayFont = "Noto Serif SC, Source Han Serif SC, STZhongsong, Microsoft YaHei UI";

    static readonly Dictionary<string, string> Legacy = new Dictionary<string, string> {
      { "\uE90F", "compass" }, { "\uE8F1", "library" }, { "\uE790", "palette" }, { "\uE713", "settings-2" },
      { "\uE708", "moon" }, { "\uE706", "sun" }, { "\uE916", "timer" }, { "\uE8B8", "circle-check" },
      { "\uE721", "search" }, { "\uE943", "file-text" }, { "\uE7C9", "mouse-pointer-click" },
      { "\uE736", "book-open-text" }, { "\uE8EE", "repeat-2" }, { "\uE72E", "lock-keyhole" },
      { "\uE7C8", "circle-dot" }, { "\uE962", "mouse" }, { "\uE7A8", "ruler" },
      { "\uE921", "minus" }, { "\uE922", "square" }, { "\uE923", "copy" }, { "\uE8BB", "x" },
      { "\uE70D", "chevron-down" }, { "\uE70E", "chevron-up" }, { "\uE76B", "chevron-right" }, { "\uE76C", "chevron-left" }
    };

    public static string ResolveIcon(string glyph) {
      if (string.IsNullOrEmpty(glyph)) return "star";
      if (LucideIcons.Paths.ContainsKey(glyph)) return glyph;
      string key;
      if (Legacy.TryGetValue(glyph, out key)) return key;
      if (glyph.Length == 1) return "star";
      return glyph;
    }

    public static SolidColorBrush Alpha(Color c, double a) {
      SolidColorBrush b = new SolidColorBrush(Color.FromArgb((byte)Math.Round(255 * a), c.R, c.G, c.B));
      b.Freeze();
      return b;
    }

    public static TextBlock Text(string s, double size, Brush fg) {
      return Text(s, size, fg, false, false);
    }
    public static TextBlock Text(string s, double size, Brush fg, bool bold) {
      return Text(s, size, fg, bold, false);
    }
    public static TextBlock Text(string s, double size, Brush fg, bool bold, bool semi) {
      TextBlock t = new TextBlock();
      t.Text = s; t.FontSize = size; t.Foreground = fg;
      if (bold) t.FontWeight = FontWeights.Bold; else if (semi) t.FontWeight = FontWeights.SemiBold;
      t.TextTrimming = TextTrimming.CharacterEllipsis;
      return t;
    }

    /// <summary>思源宋体大标题（Noto Serif SC）。</summary>
    public static TextBlock Serif(string s, double size, Brush fg, bool bold) {
      TextBlock t = Text(s, size, fg, bold, false);
      t.FontFamily = new FontFamily(DisplayFont);
      return t;
    }

    /// <summary>等宽数字与英文索引（Cascadia Mono）。</summary>
    public static TextBlock Mono(string s, double size, Brush fg, bool bold) {
      TextBlock t = Text(s, size, fg, bold, !bold);
      t.FontFamily = new FontFamily(NumFont);
      return t;
    }

    /// <summary>渲染 Lucide 矢量图标（24×24 线性描边）。找不到图标名时退回字体图标。</summary>
    public static FrameworkElement Icon(string glyph, double size, Brush fg) {
      string key = ResolveIcon(glyph);
      if (LucideIcons.Paths.ContainsKey(key)) {
        Path p;
        Viewbox v = VectorIcon(LucideIcons.Build(key), size, fg, out p);
        return v;
      }
      TextBlock t = new TextBlock();
      t.Text = glyph; t.FontSize = size; t.Foreground = fg;
      t.FontFamily = new FontFamily(IconFont);
      t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center;
      t.Margin = new Thickness(0, 0, 0, 0.5);
      return t;
    }

    static Viewbox VectorIcon(Geometry geo, double size, Brush fg, out Path path) {
      path = new Path();
      path.Data = geo;
      path.Stroke = fg; path.Fill = Brushes.Transparent;
      path.StrokeThickness = 1.8;
      path.StrokeStartLineCap = PenLineCap.Round; path.StrokeEndLineCap = PenLineCap.Round;
      path.StrokeLineJoin = PenLineJoin.Round;
      Canvas c = new Canvas();
      c.Width = 24; c.Height = 24;
      c.Children.Add(path);
      Viewbox v = new Viewbox();
      v.Width = size; v.Height = size;
      v.Stretch = Stretch.Uniform;
      v.HorizontalAlignment = HorizontalAlignment.Center;
      v.VerticalAlignment = VerticalAlignment.Center;
      v.Child = c;
      v.Tag = path;
      return v;
    }

    /// <summary>取图标内部的 Path，用于把描边颜色绑定到外部控件（如导航选中态）。</summary>
    public static Path IconPath(FrameworkElement icon) {
      if (icon == null) return null;
      return icon.Tag as Path;
    }

    /// <summary>宝石色图标牌：柔和渐变底 + 同色系描边；高对比度模式下退化为系统色图标牌。</summary>
    public static Border Tile(string glyph, Color accent, double size, double glyphSize) {
      Border b = new Border();
      StyleTile(b, glyph, accent, size, glyphSize);
      // 登记前先清理已被 GC 回收的旧图标牌引用；不再用固定 512 上限把新控件拒之门外
      PruneDeadVisuals();
      TileVisuals.Add(new TileVisual { Target = new WeakReference(b), Glyph = glyph, Accent = accent, Size = size, GlyphSize = glyphSize });
      return b;
    }

    static void StyleTile(Border b, string glyph, Color accent, double size, double glyphSize) {
      b.Width = size; b.Height = size; b.CornerRadius = new CornerRadius(Math.Max(7, Math.Min(12, size * 0.27)));
      b.BorderThickness = new Thickness(1);
      if (Theme.IsHighContrast) {
        b.Background = Theme.Bg2; b.BorderBrush = Theme.Border2;
        b.Child = Icon(glyph, glyphSize, Theme.Text1);
        return;
      }
      LinearGradientBrush bg = new LinearGradientBrush {
        StartPoint = new Point(0, 0), EndPoint = new Point(1, 1),
        GradientStops = new GradientStopCollection {
          new GradientStop(Color.FromArgb(0x46, accent.R, accent.G, accent.B), 0),
          new GradientStop(Color.FromArgb(0x10, accent.R, accent.G, accent.B), 1)
        }
      };
      b.Background = bg;
      b.BorderBrush = new SolidColorBrush(Color.FromArgb(0x6E, accent.R, accent.G, accent.B));
      Color ink = Theme.IsDark ? Theme.Mix(accent, Colors.White, 0.30) : Theme.Mix(accent, Colors.Black, 0.15);
      b.Child = Icon(glyph, glyphSize, new SolidColorBrush(ink));
    }

    /// <summary>天工徽记：鎏金渐变印章 + 圆规（Lucide drafting-compass）；高对比度模式改用系统色。</summary>
    public static FrameworkElement Logo(double size) {
      Border b = new Border();
      StyleLogo(b, size);
      PruneDeadVisuals();
      LogoVisuals.Add(new LogoVisual { Target = new WeakReference(b), Size = size });
      return b;
    }

    static void StyleLogo(Border b, double size) {
      b.Width = size; b.Height = size; b.CornerRadius = new CornerRadius(Math.Max(5, size * 0.27));
      b.BorderThickness = new Thickness(1);
      if (Theme.IsHighContrast) {
        b.Background = Theme.Bg2; b.BorderBrush = Theme.Border2;
        b.Child = Icon("drafting-compass", size * 0.64, Theme.Text1);
        return;
      }
      b.Background = Theme.LogoGrad;
      b.BorderBrush = Ui.Alpha(Colors.White, 0.22);
      b.Child = Icon("drafting-compass", size * 0.64, Theme.AccentText);
    }

    class TileVisual { public WeakReference Target; public string Glyph; public Color Accent; public double Size, GlyphSize; }
    class LogoVisual { public WeakReference Target; public double Size; }
    static readonly List<TileVisual> TileVisuals = new List<TileVisual>();
    static readonly List<LogoVisual> LogoVisuals = new List<LogoVisual>();

    static void PruneDeadVisuals() {
      for (int i = TileVisuals.Count - 1; i >= 0; i--) {
        Border b = TileVisuals[i].Target != null ? TileVisuals[i].Target.Target as Border : null;
        if (b == null) TileVisuals.RemoveAt(i);
      }
      for (int i = LogoVisuals.Count - 1; i >= 0; i--) {
        Border b = LogoVisuals[i].Target != null ? LogoVisuals[i].Target.Target as Border : null;
        if (b == null) LogoVisuals.RemoveAt(i);
      }
    }

    internal static int TileVisualCountForTest { get { PruneDeadVisuals(); return TileVisuals.Count; } }
    internal static int LogoVisualCountForTest { get { PruneDeadVisuals(); return LogoVisuals.Count; } }

    /// <summary>主题/高对比度切换后重新绘制已创建的图标牌与徽记（不重建控件树，不丢失编辑状态）。</summary>
    public static void RefreshDynamicVisuals() {
      PruneDeadVisuals();
      for (int i = TileVisuals.Count - 1; i >= 0; i--) {
        TileVisual tv = TileVisuals[i];
        Border b = tv.Target != null ? tv.Target.Target as Border : null;
        if (b == null) { TileVisuals.RemoveAt(i); continue; }
        try { StyleTile(b, tv.Glyph, tv.Accent, tv.Size, tv.GlyphSize); } catch { }
      }
      for (int i = LogoVisuals.Count - 1; i >= 0; i--) {
        LogoVisual lv = LogoVisuals[i];
        Border b = lv.Target != null ? lv.Target.Target as Border : null;
        if (b == null) { LogoVisuals.RemoveAt(i); continue; }
        try { StyleLogo(b, lv.Size); } catch { }
      }
    }

    public static Button PrimaryBtn(string text, RoutedEventHandler click) {
      Button b = new Button();
      b.Content = text;
      b.Style = (Style)Application.Current.FindResource("Btn");
      b.Background = Theme.AccentGrad;
      b.Foreground = Theme.AccentText;
      b.BorderBrush = Theme.Accent;
      b.FontWeight = FontWeights.SemiBold;
      if (click != null) b.Click += click;
      return b;
    }

    public static Button SubtleBtn(string text, RoutedEventHandler click) {
      Button b = new Button();
      b.Content = text;
      b.Style = (Style)Application.Current.FindResource("Btn");
      b.Background = Theme.Bg2;
      b.BorderBrush = Theme.Border1;
      b.Foreground = Theme.Text1;
      b.FontWeight = FontWeights.Normal;
      if (click != null) b.Click += click;
      return b;
    }

    public static Button Small(Button b, double fontSize, Thickness pad) {
      b.FontSize = fontSize; b.Padding = pad;
      return b;
    }

    public static Border KeyCap(string text) {
      Border b = new Border();
      b.Background = Theme.KeyBg; b.BorderBrush = Theme.Border2; b.BorderThickness = new Thickness(1);
      b.CornerRadius = new CornerRadius(6); b.Padding = new Thickness(8, 1, 8, 2);
      b.VerticalAlignment = VerticalAlignment.Center;
      TextBlock t = Mono(text, 10.5, Theme.Text1, true);
      t.TextTrimming = TextTrimming.None;
      b.Child = t;
      return b;
    }

    public static Border Pill(string text, Brush fg, Brush bg) {
      Border b = new Border();
      b.Background = bg; b.CornerRadius = new CornerRadius(99); b.Padding = new Thickness(9, 2, 9, 3);
      b.VerticalAlignment = VerticalAlignment.Center; b.HorizontalAlignment = HorizontalAlignment.Left;
      TextBlock t = Mono(text, 10, fg, true);
      t.TextTrimming = TextTrimming.None;
      b.Child = t;
      return b;
    }

    public static Ellipse Dot(Brush fill, double size) {
      Ellipse e = new Ellipse();
      e.Width = size; e.Height = size; e.Fill = fill; e.VerticalAlignment = VerticalAlignment.Center;
      return e;
    }

    public static StackPanel Row(double gap, params UIElement[] items) {
      StackPanel sp = new StackPanel();
      sp.Orientation = Orientation.Horizontal; sp.VerticalAlignment = VerticalAlignment.Center;
      for (int i = 0; i < items.Length; i++) {
        FrameworkElement fe = items[i] as FrameworkElement;
        if (fe != null && i > 0) fe.Margin = new Thickness(gap, fe.Margin.Top, 0, fe.Margin.Bottom);
        sp.Children.Add(items[i]);
      }
      return sp;
    }

    public static StackPanel Col(double gap, params UIElement[] items) {
      StackPanel sp = new StackPanel();
      sp.Orientation = Orientation.Vertical;
      for (int i = 0; i < items.Length; i++) {
        FrameworkElement fe = items[i] as FrameworkElement;
        if (fe != null && i > 0) fe.Margin = new Thickness(fe.Margin.Left, gap, fe.Margin.Right, fe.Margin.Bottom);
        sp.Children.Add(items[i]);
      }
      return sp;
    }

    public static TextBlock SectionTitle(string s) {
      TextBlock t = Mono(s, 10.5, Theme.Text3, true);
      t.Margin = new Thickness(0, 0, 0, 8);
      return t;
    }

    public static void Place(Grid g, UIElement el, int col, int row) {
      Grid.SetColumn(el, col); Grid.SetRow(el, row); g.Children.Add(el);
    }
    public static void PlaceSpan(Grid g, UIElement el, int col, int colSpan, int row, int rowSpan) {
      Grid.SetColumn(el, col); Grid.SetColumnSpan(el, colSpan); Grid.SetRow(el, row); Grid.SetRowSpan(el, rowSpan); g.Children.Add(el);
    }
  }
}