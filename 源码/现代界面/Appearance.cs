using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace QmModern {
  /// <summary>界面定制：可视化编辑主题色、底纹、品牌字样与侧栏宽度，实时预览并持久化。</summary>
  public class AppearancePage : IPage {
    class AccentPreset {
      public string Name, Hex, ColorHex;
      public AccentPreset(string name, string hex, string colorHex) { Name = name; Hex = hex; ColorHex = colorHex; }
    }

    static readonly AccentPreset[] Presets = new AccentPreset[] {
      new AccentPreset("流金 · 默认", "", "#E7B75C"),
      new AccentPreset("石青", "#4F8EF7", "#4F8EF7"),
      new AccentPreset("松绿", "#2CB58A", "#2CB58A"),
      new AccentPreset("天青", "#3AA6C9", "#3AA6C9"),
      new AccentPreset("紫棠", "#A277E8", "#A277E8"),
      new AccentPreset("朱砂", "#E2586B", "#E2586B"),
      new AccentPreset("琥珀", "#E39A3B", "#E39A3B"),
      new AccentPreset("霜银", "#A7B0BF", "#A7B0BF")
    };
    const string DefaultHexDark = "#E7B75C";
    const string DefaultHexLight = "#82531A"; // WCAG 对比度调整后的默认浅色强调色（白字/浅底文本均 ≥4.5:1）

    MainWindow _win;
    Grid _root;
    TextBox _hexBox, _brandBox, _metaBox;
    TextBlock _hexMsg, _sideVal, _previewMeta;
    Slider _sideSlider;
    RadioButton[] _themeChips = new RadioButton[2];
    RadioButton[] _patternChips = new RadioButton[4];
    readonly List<Border> _presetBorders = new List<Border>();
    Border _previewHost;
    FrameworkElement _previewRoot;
    string _previewVisualKey = "";
    TextBlock _pvBrandText, _pvMetaText;
    Rectangle _pvMetaSep;
    ColumnDefinition _pvSideCol;
    Button _resetBtn;
    bool _sync;

    public AppearancePage(MainWindow win) {
      _win = win;
      _sync = true;

      _root = new Grid();
      _root.ColumnDefinitions.Add(new ColumnDefinition());
      _root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(352) });

      StackPanel left = new StackPanel();
      left.Margin = new Thickness(0, 0, 22, 0);

      // ── 1. 配色方案 ─────────────────────────────────────────────
      Border card1 = Card("配色方案", "选择深色或浅色底，再挑一个强调色；也可以输入色号或从屏幕直接取色。");
      StackPanel c1 = (StackPanel)card1.Child;

      TextBlock lTheme = SectionLabel("明暗模式");
      c1.Children.Add(lTheme);
      StackPanel themeRow = new StackPanel(); themeRow.Orientation = Orientation.Horizontal; themeRow.Margin = new Thickness(0, 0, 0, 12);
      string[] themeNames = new string[] { "深色模式", "浅色模式" };
      for (int i = 0; i < 2; i++) {
        int idx = i;
        RadioButton rb = MakeChip(themeNames[i], "s_theme", Config.ThemeName != "light" ? i == 0 : i == 1, delegate {
          if (_sync) return;
          _win.SetTheme(idx == 0);
        });
        if (i == 1) rb.Margin = new Thickness(6, 0, 0, 0);
        _themeChips[i] = rb;
        themeRow.Children.Add(rb);
      }
      c1.Children.Add(themeRow);

      c1.Children.Add(SectionLabel("强调色预设"));
      WrapPanel presetWrap = new WrapPanel();
      presetWrap.Margin = new Thickness(0, 0, 0, 8);
      foreach (AccentPreset p in Presets) {
        AccentPreset captured = p;
        Border b = BuildPreset(p);
        b.MouseLeftButtonDown += delegate { if (_sync) return; _win.SetAccent(captured.Hex); };
        // 键盘/无障碍：预设色卡可 Tab 聚焦，Enter/Space 应用，读屏可读名称
        b.Focusable = true;
        KeyboardNavigation.SetIsTabStop(b, true);
        AutomationProperties.SetName(b, "强调色预设：" + p.Name);
        b.KeyDown += delegate (object s, KeyEventArgs e) {
          if (e.Key == Key.Enter || e.Key == Key.Space) { if (!_sync) _win.SetAccent(captured.Hex); e.Handled = true; }
        };
        b.GotKeyboardFocus += delegate { b.BorderBrush = Theme.Emphasis; b.BorderThickness = new Thickness(2); };
        b.LostKeyboardFocus += delegate { SyncFromState(); };
        _presetBorders.Add(b);
        presetWrap.Children.Add(b);
      }
      c1.Children.Add(presetWrap);

      c1.Children.Add(SectionLabel("自定义色号 / 屏幕取色"));
      StackPanel customRow = new StackPanel(); customRow.Orientation = Orientation.Horizontal; customRow.VerticalAlignment = VerticalAlignment.Center;
      _hexBox = new TextBox();
      _hexBox.Style = (Style)Application.Current.FindResource("Input");
      _hexBox.Width = 112; _hexBox.FontFamily = new FontFamily(Ui.NumFont); _hexBox.FontSize = 12.5;
      _hexBox.Padding = new Thickness(10, 6, 10, 6);
      _hexBox.Text = string.IsNullOrEmpty(Config.AccentHex) ? (Theme.IsDark ? DefaultHexDark : DefaultHexLight) : Config.AccentHex;
      _hexBox.KeyDown += delegate (object s, KeyEventArgs e) { if (e.Key == Key.Enter) { ApplyHex(); e.Handled = true; } };
      _hexBox.ToolTip = "留空或输入自动流金默认色（" + DefaultHexDark + " / " + DefaultHexLight + "）即随深浅主题自动适配";
      Button apply = Ui.Small(Ui.PrimaryBtn("应用色号", delegate { ApplyHex(); }), 12, new Thickness(12, 6, 12, 6));
      apply.Margin = new Thickness(8, 0, 0, 0);
      Button pick = Ui.Small(Ui.SubtleBtn("屏幕取色", delegate { PickFromScreen(); }), 12, new Thickness(12, 6, 12, 6));
      pick.Margin = new Thickness(8, 0, 0, 0);
      customRow.Children.Add(_hexBox); customRow.Children.Add(apply); customRow.Children.Add(pick);
      c1.Children.Add(customRow);

      _hexMsg = Ui.Text("留空或选「流金 · 默认」即恢复默认鎏金强调色（随深浅色自动适配）。", 11.5, Theme.Text3);
      _hexMsg.TextWrapping = TextWrapping.Wrap; _hexMsg.TextTrimming = TextTrimming.None; _hexMsg.LineHeight = 17;
      _hexMsg.Margin = new Thickness(0, 8, 0, 0);
      c1.Children.Add(_hexMsg);

      // ── 2. 底纹与布局 ───────────────────────────────────────────
      Border card2 = Card("底纹与布局", "背景底纹与侧栏宽度都可以改，改完立刻反映到界面和右侧预览。");
      StackPanel c2 = (StackPanel)card2.Child;
      c2.Children.Add(SectionLabel("背景底纹"));
      StackPanel patRow = new StackPanel(); patRow.Orientation = Orientation.Horizontal; patRow.Margin = new Thickness(0, 0, 0, 12);
      string[] patNames = new string[] { "星砂", "经纬", "流光", "无底纹" };
      string[] patVals = new string[] { "dots", "grid", "lines", "none" };
      string curPat = Config.Pattern ?? "dots";
      for (int i = 0; i < 4; i++) {
        int idx = i;
        RadioButton rb = MakeChip(patNames[i], "s_pattern", curPat == patVals[i], delegate {
          if (_sync) return;
          _win.SetPattern(patVals[idx]);
        });
        if (i > 0) rb.Margin = new Thickness(6, 0, 0, 0);
        _patternChips[i] = rb;
        patRow.Children.Add(rb);
      }
      c2.Children.Add(patRow);

      c2.Children.Add(SectionLabel("侧栏宽度"));
      Grid sh = new Grid(); sh.Margin = new Thickness(0, 0, 0, 2);
      sh.ColumnDefinitions.Add(new ColumnDefinition());
      sh.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
      TextBlock slb = Ui.Text("导航栏宽度", 11.5, Theme.Text2); slb.TextTrimming = TextTrimming.None;
      _sideVal = Ui.Mono(Config.SideWidth + " px", 11.5, Theme.Emphasis, true); _sideVal.TextTrimming = TextTrimming.None;
      Ui.Place(sh, slb, 0, 0); Ui.Place(sh, _sideVal, 1, 0);
      c2.Children.Add(sh);
      _sideSlider = new Slider();
      _sideSlider.Style = (Style)Application.Current.FindResource("SliderModern");
      _sideSlider.Minimum = 176; _sideSlider.Maximum = 280; _sideSlider.Value = Math.Max(176, Math.Min(280, Config.SideWidth));
      ParamUi.ConfigureSnap(_sideSlider, 4); _sideSlider.LargeChange = 8;
      _sideSlider.ValueChanged += delegate {
        if (_sync) return;
        int w = (int)Math.Round(_sideSlider.Value);
        _sideVal.Text = w + " px";
        _win.SetSideWidth(w);
      };
      c2.Children.Add(_sideSlider);

      // ── 3. 品牌字样 ─────────────────────────────────────────────
      Border card3 = Card("品牌字样", "标题栏上的名称与副标可以换成自己的；修改即时生效，最多 12 / 40 个字符。");
      StackPanel c3 = (StackPanel)card3.Child;
      c3.Children.Add(SectionLabel("标志名称（标题栏左侧）"));
      _brandBox = new TextBox();
      _brandBox.Style = (Style)Application.Current.FindResource("Input");
      _brandBox.MaxLength = 12; _brandBox.Text = Config.BrandName;
      _brandBox.TextChanged += delegate { if (_sync) return; _win.SetBrand(_brandBox.Text, _metaBox.Text); };
      c3.Children.Add(_brandBox);
      TextBlock lbMeta = SectionLabel("副标 / 标语（名称右侧）");
      lbMeta.Margin = new Thickness(0, 10, 0, 6);
      c3.Children.Add(lbMeta);
      _metaBox = new TextBox();
      _metaBox.Style = (Style)Application.Current.FindResource("Input");
      _metaBox.MaxLength = 40; _metaBox.Text = Config.BrandMeta;
      _metaBox.TextChanged += delegate { if (_sync) return; _win.SetBrand(_brandBox.Text, _metaBox.Text); };
      c3.Children.Add(_metaBox);
      TextBlock brandTip = Ui.Text("名称留空会自动回退为「天工」；副标可留空，只显示名称。", 11.5, Theme.Text3);
      brandTip.TextWrapping = TextWrapping.Wrap; brandTip.TextTrimming = TextTrimming.None; brandTip.LineHeight = 17; brandTip.Margin = new Thickness(0, 8, 0, 0);
      c3.Children.Add(brandTip);

      left.Children.Add(card1); left.Children.Add(card3); left.Children.Add(card2);
      ScrollViewer sv = new ScrollViewer();
      sv.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
      sv.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
      sv.Padding = new Thickness(0, 0, 6, 0);
      sv.Content = left;
      Ui.Place(_root, sv, 0, 0);

      // ── 右侧实时预览 ────────────────────────────────────────────
      StackPanel right = new StackPanel();
      TextBlock pvTitle = Ui.Text("实时预览", 11.5, Theme.Text2, false, true);
      pvTitle.Margin = new Thickness(0, 0, 0, 8);
      _previewMeta = Ui.Text("", 11.5, Theme.Text2);
      _previewMeta.Margin = new Thickness(0, 0, 0, 10);
      _previewMeta.TextWrapping = TextWrapping.Wrap; _previewMeta.TextTrimming = TextTrimming.None; _previewMeta.LineHeight = 17;
      _previewHost = new Border();
      _previewHost.Background = Theme.Bg1; _previewHost.BorderBrush = Theme.Border1; _previewHost.BorderThickness = new Thickness(1);
      _previewHost.CornerRadius = new CornerRadius(14);
      _previewHost.Padding = new Thickness(12, 12, 12, 12);
      TextBlock pvTip = Ui.Text("所见即所得：标题栏、导航选中态、强调色按钮、底纹、侧栏宽度和品牌字样会一起变化。\n\n改动会自动写入 %APPDATA%\\TianGong\\config.ini，重启程序后保留；工具栏参数不受影响。", 11.5, Theme.Text3);
      pvTip.TextWrapping = TextWrapping.Wrap; pvTip.TextTrimming = TextTrimming.None; pvTip.LineHeight = 18; pvTip.Margin = new Thickness(0, 12, 0, 0);
      right.Children.Add(pvTitle); right.Children.Add(_previewMeta); right.Children.Add(_previewHost); right.Children.Add(pvTip);
      Ui.Place(_root, right, 1, 0);

      _resetBtn = Ui.Small(Ui.SubtleBtn("恢复默认外观", delegate { _win.ResetAppearance(); }), 12, new Thickness(13, 6, 13, 6));
      _resetBtn.VerticalAlignment = VerticalAlignment.Center;
      _right = _resetBtn;

      _sync = false;
      RefreshPreview();
      SyncFromState();
    }

    FrameworkElement _right;
    public string Title { get { return "界面定制"; } }
    public string Subtitle { get { return "不改代码，直接编辑配色、底纹、品牌字样与侧栏宽度：所见即所得，改完立即生效并记住。"; } }
    public FrameworkElement RightHeader { get { return _right; } }
    public FrameworkElement Body { get { return _root; } }
    public void OnShow() { SyncFromState(); }

    static Border Card(string title, string sub) {
      Border b = new Border();
      b.Background = Theme.Bg1; b.BorderBrush = Theme.Border1; b.BorderThickness = new Thickness(1);
      b.CornerRadius = new CornerRadius(14); b.Padding = new Thickness(20, 17, 20, 18);
      b.Margin = new Thickness(0, 0, 0, 12);
      StackPanel sp = new StackPanel();
      TextBlock t = Ui.Serif(title, 15.5, Theme.Text1, true);
      TextBlock s = Ui.Text(sub, 11.5, Theme.Text2);
      s.TextWrapping = TextWrapping.Wrap; s.TextTrimming = TextTrimming.None; s.LineHeight = 18; s.Margin = new Thickness(0, 4, 0, 14);
      sp.Children.Add(t); sp.Children.Add(s);
      b.Child = sp;
      return b;
    }

    static TextBlock SectionLabel(string text) {
      TextBlock t = Ui.Mono(text, 10, Theme.Text3, true);
      t.Margin = new Thickness(0, 0, 0, 6);
      t.TextTrimming = TextTrimming.None;
      return t;
    }

    static RadioButton MakeChip(string text, string group, bool isChecked, Action onChecked) {
      RadioButton rb = new RadioButton();
      rb.Style = (Style)Application.Current.FindResource("Chip");
      rb.Content = text;
      rb.GroupName = group;
      rb.IsChecked = isChecked;
      rb.Checked += delegate { if (onChecked != null) onChecked(); };
      return rb;
    }

    static Border BuildPreset(AccentPreset p) {
      Color c = Theme.Hex(p.ColorHex);
      Border b = new Border();
      b.Width = 132; b.Height = 40;
      b.CornerRadius = new CornerRadius(10); b.BorderThickness = new Thickness(1);
      b.Background = Theme.Bg2; b.BorderBrush = Theme.Border1; b.Padding = new Thickness(8, 6, 8, 6);
      b.Margin = new Thickness(0, 0, 8, 8); b.Cursor = Cursors.Hand;
      b.Tag = p.Hex;
      StackPanel row = new StackPanel(); row.Orientation = Orientation.Horizontal; row.VerticalAlignment = VerticalAlignment.Center;
      Border sw = new Border();
      sw.Width = 25; sw.Height = 25; sw.CornerRadius = new CornerRadius(7);
      sw.Background = new SolidColorBrush(c); sw.BorderBrush = Theme.Border2; sw.BorderThickness = new Thickness(1);
      sw.VerticalAlignment = VerticalAlignment.Center;
      StackPanel tx = new StackPanel(); tx.Margin = new Thickness(9, 0, 0, 0); tx.VerticalAlignment = VerticalAlignment.Center;
      TextBlock nm = Ui.Text(p.Name, 11.5, Theme.Text1, false, true); nm.TextTrimming = TextTrimming.None;
      TextBlock hx = Ui.Mono(p.Hex.Length == 0 ? "AUTO" : p.Hex, 9, Theme.Text3, false); hx.TextTrimming = TextTrimming.None; hx.Margin = new Thickness(0, 1, 0, 0);
      tx.Children.Add(nm); tx.Children.Add(hx);
      row.Children.Add(sw); row.Children.Add(tx);
      b.Child = row;
      return b;
    }

    internal static bool IsAutoDefaultHex(string normalizedHex) {
      if (string.IsNullOrEmpty(normalizedHex)) return true;
      return string.Equals(normalizedHex, DefaultHexDark, StringComparison.OrdinalIgnoreCase)
        || string.Equals(normalizedHex, DefaultHexLight, StringComparison.OrdinalIgnoreCase);
    }

    void ApplyHex() {
      string raw = (_hexBox.Text ?? "").Trim();
      if (raw.Length == 0) {
        _win.SetAccent("");
        _hexMsg.Foreground = Theme.Text3;
        _hexMsg.Text = "已恢复自动流金（随深浅色自动适配）。";
        return;
      }
      string norm = Theme.NormalizeHex(raw);
      if (norm == null) {
        _hexMsg.Text = "格式不对：请输入 #RRGGBB 或 #RGB，例如 #3D7EFF。";
        _hexMsg.Foreground = Theme.Danger;
        return;
      }
      if (IsAutoDefaultHex(norm)) {
        // 输入框预填的就是自动默认色：再次点「应用色号」不能把自动流金钉死成固定色，应保持自动适配
        _win.SetAccent("");
        _hexBox.Text = Theme.IsDark ? DefaultHexDark : DefaultHexLight;
        _hexMsg.Foreground = Theme.Text3;
        _hexMsg.Text = "该色号是自动流金默认色，已保持「自动流金」（深色 " + DefaultHexDark + " / 浅色 " + DefaultHexLight + " 随主题自动切换）。";
        return;
      }
      _hexMsg.Foreground = Theme.Text3;
      _win.SetAccent(norm);
      double cr = Theme.ContrastRatio(Theme.Hex(norm), Theme.Bg1.Color);
      _hexMsg.Text = cr < 4.5
        ? "已应用自定义强调色 " + norm + "；该色在当前背景上对比度偏低，强调文字与按钮文字已自动校正到 ≥4.5:1。"
        : "已应用自定义强调色 " + norm + "（对比度 " + cr.ToString("0.0") + ":1）。";
    }

    void PickFromScreen() {
      PickResult res = ScreenPicker.Pick(delegate { return false; });
      if (res == null || !res.Copied) { _hexMsg.Foreground = Theme.Text3; _hexMsg.Text = "已取消取色。"; return; }
      if (!res.ColorMode) {
        _hexMsg.Foreground = Theme.Warn;
        _hexMsg.Text = "刚才复制的是坐标；屏幕取色时请按鼠标右键复制颜色。";
        return;
      }
      string norm = Theme.NormalizeHex(res.Text);
      if (norm == null) { _hexMsg.Foreground = Theme.Danger; _hexMsg.Text = "取到的颜色无法识别：" + res.Text; return; }
      bool clipOk = res.ClipboardOk;
      bool auto = IsAutoDefaultHex(norm);
      if (auto) {
        _win.SetAccent("");
        _hexMsg.Foreground = clipOk ? Theme.Text3 : Theme.Warn;
        _hexMsg.Text = "取到自动流金默认色并已应用（坐标 " + res.X + ", " + res.Y + "）" + (clipOk ? "。" : "；但复制色号到剪贴板失败，可能被其他程序占用。");
      } else {
        _win.SetAccent(norm);
        _hexMsg.Foreground = clipOk ? Theme.Text3 : Theme.Warn;
        _hexMsg.Text = "已从屏幕取色并应用：" + norm + "（坐标 " + res.X + ", " + res.Y + "）" + (clipOk ? "。" : "；但复制色号到剪贴板失败，可能被其他程序占用。");
      }
    }

    public void SyncFromState() {
      if (_root == null) return;
      _sync = true;
      bool dark = Theme.IsDark;
      _themeChips[0].IsChecked = dark;
      _themeChips[1].IsChecked = !dark;
      string pat = Config.Pattern ?? "dots";
      string[] vals = new string[] { "dots", "grid", "lines", "none" };
      for (int i = 0; i < _patternChips.Length; i++) _patternChips[i].IsChecked = pat == vals[i];
      _sideSlider.Value = Math.Max(176, Math.Min(280, Config.SideWidth));
      _sideVal.Text = Config.SideWidth + " px";
      if (!_brandBox.IsKeyboardFocused) _brandBox.Text = Config.BrandName;
      if (!_metaBox.IsKeyboardFocused) _metaBox.Text = Config.BrandMeta;
      if (!_hexBox.IsKeyboardFocused) _hexBox.Text = string.IsNullOrEmpty(Config.AccentHex) ? (Theme.IsDark ? DefaultHexDark : DefaultHexLight) : Config.AccentHex;
      if (_hexMsg != null) { _hexMsg.Foreground = Theme.Text3; _hexMsg.Text = "留空或选「流金 · 默认」即恢复默认鎏金强调色（随深浅色自动适配）。"; }
      for (int i = 0; i < _presetBorders.Count; i++) {
        Border b = _presetBorders[i];
        bool sel = string.Equals((string)b.Tag, Config.AccentHex ?? "", StringComparison.OrdinalIgnoreCase);
        bool focus = b.IsKeyboardFocused;
        b.BorderBrush = focus ? Theme.Accent : (sel ? Theme.Accent : Theme.Border1);
        b.BorderThickness = new Thickness(sel || focus ? 2 : 1);
        b.Background = sel ? Theme.AccentSoft : Theme.Bg2;
      }
      _sync = false;
      RefreshPreview();
    }

    string PreviewVisualKey() {
      return (Theme.IsDark ? "d" : "l") + "|" + (Theme.IsHighContrast ? "hc" : "n") + "|"
        + (Config.AccentHex ?? "") + "|" + (Config.Pattern ?? "dots");
    }

    void ApplyPreviewState() {
      if (_previewRoot == null) return;
      string brand = Config.BrandName ?? ""; if (brand.Trim().Length == 0) brand = "天工";
      string meta = Config.BrandMeta ?? "";
      if (_pvBrandText != null) _pvBrandText.Text = brand;
      if (_pvMetaText != null) { _pvMetaText.Text = meta; _pvMetaText.Visibility = meta.Length > 0 ? Visibility.Visible : Visibility.Collapsed; }
      if (_pvMetaSep != null) _pvMetaSep.Visibility = meta.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
      if (_pvSideCol != null) _pvSideCol.Width = new GridLength((int)Math.Round(Math.Max(176, Math.Min(280, Config.SideWidth)) * 0.36));
    }

    public void RefreshPreview() {
      if (_previewHost == null) return;
      string accentInfo = string.IsNullOrEmpty(Config.AccentHex) ? "默认流金" : "自定义 " + Config.AccentHex;
      string patName = Config.Pattern == "grid" ? "经纬" : Config.Pattern == "lines" ? "流光" : Config.Pattern == "none" ? "无底纹" : "星砂";
      _previewMeta.Text = (Theme.IsDark ? "深色" : "浅色") + " · " + accentInfo + " · 底纹 " + patName + " · 侧栏 " + Config.SideWidth + " px";
      // 只有主题/强调色/底纹/高对比度变化才重建控件树；品牌输入与侧栏拖动只做原位更新，保留已有图标牌弱引用
      string key = PreviewVisualKey();
      if (_previewRoot == null || !string.Equals(_previewVisualKey, key, StringComparison.Ordinal)) {
        _previewRoot = BuildPreview();
        _previewVisualKey = key;
        _previewHost.Child = _previewRoot;
      } else {
        ApplyPreviewState();
      }
    }

    FrameworkElement BuildPreview() {
      string brand = Config.BrandName ?? ""; if (brand.Trim().Length == 0) brand = "天工";
      string meta = Config.BrandMeta ?? "";

      Border frame = new Border();
      frame.Background = Theme.Bg0; frame.BorderBrush = Theme.Border2; frame.BorderThickness = new Thickness(1);
      frame.CornerRadius = new CornerRadius(10);
      frame.Height = 224; frame.ClipToBounds = true;
      Grid root = new Grid();
      root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(30) });
      root.RowDefinitions.Add(new RowDefinition());

      // 底纹层
      Rectangle dots = new Rectangle();
      dots.Fill = Theme.GridBrush; dots.IsHitTestVisible = false;
      Ui.PlaceSpan(root, dots, 0, 1, 0, 2);

      // 迷你标题栏
      Border bar = new Border();
      bar.Background = Theme.TitleBg; bar.BorderBrush = Theme.AccentGrad; bar.BorderThickness = new Thickness(0, 0, 0, 2);
      bar.Padding = new Thickness(7, 0, 6, 0);
      StackPanel bs = new StackPanel(); bs.Orientation = Orientation.Horizontal; bs.VerticalAlignment = VerticalAlignment.Center;
      FrameworkElement logo = Ui.Logo(16); logo.VerticalAlignment = VerticalAlignment.Center;
      TextBlock bn = Ui.Serif(brand, 10.5, Theme.TitleFg, true); bn.Margin = new Thickness(6, 0, 0, 0); bn.VerticalAlignment = VerticalAlignment.Center; bn.TextTrimming = TextTrimming.None;
      _pvBrandText = bn;
      bs.Children.Add(logo); bs.Children.Add(bn);
      if (meta.Length > 0) {
        Rectangle sep = new Rectangle(); sep.Width = 1; sep.Height = 9; sep.Fill = Theme.TitleDim; sep.Opacity = 0.6; sep.Margin = new Thickness(7, 0, 7, 0); sep.VerticalAlignment = VerticalAlignment.Center;
        TextBlock mt = Ui.Mono(meta, 6.8, Theme.TitleDim, false); mt.VerticalAlignment = VerticalAlignment.Center; mt.TextTrimming = TextTrimming.None;
        _pvMetaSep = sep; _pvMetaText = mt;
        bs.Children.Add(sep); bs.Children.Add(mt);
      } else {
        // 空副标时仍保留占位控件，之后输入品牌副标可原位显示而无需重建整个预览
        Rectangle sep = new Rectangle(); sep.Width = 1; sep.Height = 9; sep.Fill = Theme.TitleDim; sep.Opacity = 0.6; sep.Margin = new Thickness(7, 0, 7, 0); sep.VerticalAlignment = VerticalAlignment.Center; sep.Visibility = Visibility.Collapsed;
        TextBlock mt = Ui.Mono("", 6.8, Theme.TitleDim, false); mt.VerticalAlignment = VerticalAlignment.Center; mt.TextTrimming = TextTrimming.None; mt.Visibility = Visibility.Collapsed;
        _pvMetaSep = sep; _pvMetaText = mt;
        bs.Children.Add(sep); bs.Children.Add(mt);
      }
      bar.Child = bs;
      Ui.Place(root, bar, 0, 0);

      // 迷你主体：侧栏 + 主区
      Grid body = new Grid();
      int sw = (int)Math.Round(Math.Max(176, Math.Min(280, Config.SideWidth)) * 0.36);
      _pvSideCol = new ColumnDefinition { Width = new GridLength(sw) };
      body.ColumnDefinitions.Add(_pvSideCol);
      body.ColumnDefinitions.Add(new ColumnDefinition());

      Border side = new Border();
      side.Background = Theme.SideBg; side.BorderBrush = Theme.Border1; side.BorderThickness = new Thickness(0, 0, 1, 0);
      side.Padding = new Thickness(5, 8, 4, 6);
      StackPanel nav = new StackPanel();
      TextBlock wl = Ui.Text("导航", 6.5, Theme.Text3, true, true); wl.Margin = new Thickness(4, 0, 0, 5); wl.TextTrimming = TextTrimming.None;
      nav.Children.Add(wl);
      string[] navNames = new string[] { "工具中心", "脚本库", "界面定制", "设置" };
      for (int i = 0; i < navNames.Length; i++) {
        Border nb = new Border();
        nb.Height = 21; nb.Margin = new Thickness(0, 0, 0, 2); nb.Padding = new Thickness(6, 0, 2, 0); nb.CornerRadius = new CornerRadius(4);
        if (i == 0) {
          nb.Background = Theme.AccentSoft;
          nb.BorderBrush = Theme.Accent; nb.BorderThickness = new Thickness(2, 0, 0, 0);
        } else nb.BorderThickness = new Thickness(2, 0, 0, 0);
        StackPanel row = new StackPanel(); row.Orientation = Orientation.Horizontal; row.VerticalAlignment = VerticalAlignment.Center;
        TextBlock nm = Ui.Text(navNames[i], 8, i == 0 ? Theme.Text1 : Theme.Text2, i == 0, false); nm.VerticalAlignment = VerticalAlignment.Center; nm.TextTrimming = TextTrimming.None;
        row.Children.Add(nm);
        nb.Child = row;
        nav.Children.Add(nb);
      }
      // 底部引擎小铭牌
      Border plate = new Border();
      plate.Background = Theme.Bg1; plate.BorderBrush = Theme.Border1; plate.BorderThickness = new Thickness(1);
      plate.CornerRadius = new CornerRadius(6);
      plate.Margin = new Thickness(0, 12, 0, 0); plate.Padding = new Thickness(5, 4, 4, 4);
      StackPanel pl = new StackPanel();
      TextBlock pe = Ui.Mono("Q-INTERP", 5.5, Theme.Text3, true); pe.TextTrimming = TextTrimming.None;
      TextBlock pv = Ui.Text("就绪", 6.8, Theme.Success, false, true); pv.TextTrimming = TextTrimming.None; pv.Margin = new Thickness(0, 1, 0, 0);
      pl.Children.Add(pe); pl.Children.Add(pv);
      plate.Child = pl;
      nav.Children.Add(plate);
      side.Child = nav;
      Ui.Place(body, side, 0, 0);

      StackPanel main = new StackPanel();
      main.Margin = new Thickness(10, 9, 8, 6);
      TextBlock kicker = Ui.Mono("NATIVE TOOLS  ·  原生工具", 6.8, Theme.Emphasis, true); kicker.TextTrimming = TextTrimming.None;
      TextBlock title = Ui.Serif("工具中心", 19, Theme.Text1, true); title.Margin = new Thickness(0, 2, 0, 0); title.TextTrimming = TextTrimming.None;
      TextBlock sub = Ui.Text(Tools.All.Length + " 个原生工具 · 点一下开关即用", 7.8, Theme.Text2); sub.Margin = new Thickness(0, 2, 0, 7); sub.TextTrimming = TextTrimming.None;
      main.Children.Add(kicker); main.Children.Add(title); main.Children.Add(sub);

      StackPanel btns = new StackPanel(); btns.Orientation = Orientation.Horizontal; btns.Margin = new Thickness(0, 0, 0, 8);
      Button primary = Ui.PrimaryBtn("开始连点", null); primary.FontSize = 8.5; primary.Padding = new Thickness(8, 3, 8, 3); primary.FontFamily = new FontFamily(Ui.UiFont);
      Button subtle = Ui.SubtleBtn("脚本库", null); subtle.FontSize = 8.5; subtle.Padding = new Thickness(8, 3, 8, 3); subtle.Margin = new Thickness(5, 0, 0, 0); subtle.FontFamily = new FontFamily(Ui.UiFont);
      // 预览按钮只是静态演示：不参与 Tab 顺序、不可聚焦、不拦截点击
      primary.Focusable = false; primary.IsTabStop = false; primary.IsHitTestVisible = false;
      subtle.Focusable = false; subtle.IsTabStop = false; subtle.IsHitTestVisible = false;
      btns.Children.Add(primary); btns.Children.Add(subtle);
      main.Children.Add(btns);

      // 参数滑杆样例
      Grid sr = new Grid(); sr.Margin = new Thickness(0, 0, 0, 2);
      sr.ColumnDefinitions.Add(new ColumnDefinition()); sr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
      TextBlock plb = Ui.Text("点击间隔", 7.2, Theme.Text2); plb.TextTrimming = TextTrimming.None;
      TextBlock pvb = Ui.Mono("50 ms", 7.2, Theme.Emphasis, true); pvb.TextTrimming = TextTrimming.None;
      Ui.Place(sr, plb, 0, 0); Ui.Place(sr, pvb, 1, 0);
      main.Children.Add(sr);
      Grid track = new Grid(); track.Height = 8; track.Margin = new Thickness(0, 1, 0, 0);
      Border tr = new Border(); tr.Height = 3; tr.Background = Theme.Bg3; tr.VerticalAlignment = VerticalAlignment.Center; track.Children.Add(tr);
      Grid fillWrap = new Grid(); fillWrap.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(45, GridUnitType.Star) });
      fillWrap.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(55, GridUnitType.Star) });
      Border fill = new Border(); fill.Height = 3; fill.Background = Theme.Accent; fill.VerticalAlignment = VerticalAlignment.Center;
      Ui.Place(fillWrap, fill, 0, 0);
      Border thumb = new Border(); thumb.Width = 6; thumb.Height = 11; thumb.Background = Theme.Accent; thumb.BorderBrush = Theme.Bg0; thumb.BorderThickness = new Thickness(1);
      thumb.HorizontalAlignment = HorizontalAlignment.Left; thumb.VerticalAlignment = VerticalAlignment.Center;
      Ui.Place(fillWrap, thumb, 1, 0);
      track.Children.Add(fillWrap);
      main.Children.Add(track);

      // 工具色样：展示多油墨图标牌
      StackPanel tiles = new StackPanel(); tiles.Orientation = Orientation.Horizontal; tiles.Margin = new Thickness(0, 8, 0, 0);
      for (int i = 0; i < 6 && i < Tools.All.Length; i++) {
        Border t = Ui.Tile(Tools.All[i].Glyph, Tools.All[i].Accent, 24, 11);
        if (i > 0) t.Margin = new Thickness(5, 0, 0, 0);
        tiles.Children.Add(t);
      }
      main.Children.Add(tiles);

      Ui.Place(body, main, 1, 0);
      Ui.Place(root, body, 0, 1);
      frame.Child = root;
      return frame;
    }
  }
}