using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using Path = System.IO.Path;

namespace QmModern {
  public class MainWindow : Window {
    public string ScriptDir { get { return Path.Combine(BaseDir, "脚本库"); } }
    public static string BaseDir {
      get { return Path.GetDirectoryName(Process.GetCurrentProcess().MainModule.FileName); }
    }

    public Grid Root;
    Grid _bodyHost;
    TextBlock _title, _sub, _kicker, _engineState, _engineSub;
    ContentControl _rightHost;
    ToolsPage _tools; LibraryPage _library; SettingsPage _settings; EditorPage _editor; AppearancePage _appearance;
    RadioButton _navTools, _navLibrary, _navAppearance, _navSettings;
    ColumnDefinition _sideCol;
    TextBlock _brandName, _brandMeta;
    Rectangle _brandSep;
    Ellipse _engineDot;
    bool _navSync;
    string _page = "";
    DispatcherTimer _poll;
    HudWindow _hud;
    IntPtr _hwnd;
    bool _hkF8 = true, _hkF9 = true;
    string _lastHotkeyWarning = "";
    Button _themeBtn, _maxBtn;
    public string SelectedTool = "clicker";

    // 脚本热键
    Dictionary<int, string> _scriptHotkeyPaths = new Dictionary<int, string>();
    Dictionary<string, int> _scriptHotkeyIds = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    int _nextScriptHk = 100;
    int _stopHotkeyVk = 0; // 当前注册的脚本停止热键（id = 3）
    const int HkIdScriptStop = 3;

    public MainWindow() {
      Config.Load();
      Engine.RecorderDir = ScriptDir;
      if (Tools.Get(Config.Selected) == null || Config.Selected == "lock" || Config.Selected == "picker" || Config.Selected == "recorder" || Config.Selected == "ruler") Config.Selected = "clicker";
      SelectedTool = Config.Selected;
      Theme.Apply(Config.ThemeName != "light");

      Title = DisplayBrandName() + " · 自动化工作台";
      Width = 1240; Height = 790; MinWidth = 1100; MinHeight = 690;
      WindowStartupLocation = WindowStartupLocation.CenterScreen;
      WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.CanResize;
      Background = Theme.Bg0;
      UseLayoutRounding = true; SnapsToDevicePixels = true;
      FontFamily = new FontFamily(Ui.UiFont);
      FontSize = 13;
      TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);

      WindowChrome chrome = new WindowChrome();
      chrome.CaptionHeight = 0; chrome.ResizeBorderThickness = new Thickness(6);
      chrome.GlassFrameThickness = new Thickness(0); chrome.CornerRadius = new CornerRadius(0);
      chrome.UseAeroCaptionButtons = false;
      WindowChrome.SetWindowChrome(this, chrome);

      BuildUi();
      Engine.Changed = delegate { SyncEngine(); };
      Engine.ScriptDone = delegate (string name, string result, bool ok) {
        if (_library != null) _library.SyncEngine();
        if (_editor != null) _editor.SyncEngine();
      };

      Loaded += OnLoaded;
      StateChanged += OnStateChanged;
      Closed += delegate {
        try {
          if (_hwnd != IntPtr.Zero) {
            Native.UnregisterHotKey(_hwnd, 1); Native.UnregisterHotKey(_hwnd, 2);
            foreach (int id in _scriptHotkeyPaths.Keys) Native.UnregisterHotKey(_hwnd, id);
            if (_stopHotkeyVk != 0) Native.UnregisterHotKey(_hwnd, HkIdScriptStop);
          }
        } catch { }
        Engine.StopAll();
      };
    }

    #region 界面构建
    void BuildUi() {
      Root = new Grid();
      Root.Background = Theme.Bg0;
      Root.ClipToBounds = true;
      Root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(46) });
      Root.RowDefinitions.Add(new RowDefinition());

      // 夜穹背景：左上冷青辉光 + 右下流金辉光 + 星砂底纹
      Grid bgLayer = new Grid();
      bgLayer.IsHitTestVisible = false;
      bgLayer.ClipToBounds = true;
      Ellipse glow1 = new Ellipse();
      glow1.Width = 760; glow1.Height = 760; glow1.Fill = Theme.GlowBrush1;
      glow1.HorizontalAlignment = HorizontalAlignment.Right; glow1.VerticalAlignment = VerticalAlignment.Top;
      glow1.Margin = new Thickness(0, -340, -200, 0);
      Ellipse glow2 = new Ellipse();
      glow2.Width = 680; glow2.Height = 680; glow2.Fill = Theme.GlowBrush2;
      glow2.HorizontalAlignment = HorizontalAlignment.Left; glow2.VerticalAlignment = VerticalAlignment.Bottom;
      glow2.Margin = new Thickness(-260, 0, 0, -380);
      Rectangle bgDots = new Rectangle();
      bgDots.Fill = Theme.GridBrush;
      bgLayer.Children.Add(glow1); bgLayer.Children.Add(glow2); bgLayer.Children.Add(bgDots);
      Ui.PlaceSpan(Root, bgLayer, 0, 2, 1, 1);

      // 主体网格：侧栏 + 内容
      Grid main = new Grid();
      _sideCol = new ColumnDefinition { Width = new GridLength(Math.Max(176, Math.Min(280, Config.SideWidth))) };
      main.ColumnDefinitions.Add(_sideCol);
      main.ColumnDefinitions.Add(new ColumnDefinition());

      // 侧栏
      Border side = new Border();
      side.Background = Theme.SideBg;
      side.BorderBrush = Theme.Border1;
      side.BorderThickness = new Thickness(0, 0, 1, 0);
      Grid sideGrid = new Grid();
      sideGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
      sideGrid.RowDefinitions.Add(new RowDefinition());
      sideGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
      sideGrid.Margin = new Thickness(14, 22, 14, 16);

      StackPanel navWrap = new StackPanel();
      StackPanel wlRow = new StackPanel(); wlRow.Orientation = Orientation.Horizontal; wlRow.VerticalAlignment = VerticalAlignment.Center;
      wlRow.Margin = new Thickness(11, 0, 0, 12);
      Rectangle wlDot = new Rectangle(); wlDot.Width = 5; wlDot.Height = 5; wlDot.Fill = Theme.Accent; wlDot.LayoutTransform = new RotateTransform(45); wlDot.Margin = new Thickness(1, 0, 8, 0); wlDot.VerticalAlignment = VerticalAlignment.Center;
      TextBlock wl = Ui.Text("工作台导航", 10.5, Theme.Text3, false, true);
      wl.TextTrimming = TextTrimming.None;
      wlRow.Children.Add(wlDot); wlRow.Children.Add(wl);
      navWrap.Children.Add(wlRow);
      _navTools = Nav("tools", "compass", "工具中心");
      _navLibrary = Nav("library", "library", "脚本库");
      _navAppearance = Nav("appearance", "palette", "界面定制");
      _navSettings = Nav("settings", "settings-2", "设置");
      navWrap.Children.Add(_navTools); navWrap.Children.Add(_navLibrary); navWrap.Children.Add(_navAppearance); navWrap.Children.Add(_navSettings);
      Ui.Place(sideGrid, navWrap, 0, 0);

      // 底部：引擎铭牌
      Border engCard = new Border();
      engCard.Background = Theme.Bg1; engCard.BorderBrush = Theme.Border1; engCard.BorderThickness = new Thickness(1);
      engCard.CornerRadius = new CornerRadius(14); engCard.Padding = new Thickness(13, 12, 13, 12);
      StackPanel ec = new StackPanel();
      StackPanel etagRow = new StackPanel(); etagRow.Orientation = Orientation.Horizontal; etagRow.VerticalAlignment = VerticalAlignment.Center;
      etagRow.Margin = new Thickness(0, 0, 0, 8);
      FrameworkElement etagIco = Ui.Icon("cpu", 12, Theme.Accent); etagIco.Margin = new Thickness(0, 0, 6, 0);
      TextBlock etag = Ui.Mono("Q-INTERP", 9.5, Theme.Text3, true); etag.TextTrimming = TextTrimming.None;
      etagRow.Children.Add(etagIco); etagRow.Children.Add(etag);
      StackPanel erow = new StackPanel(); erow.Orientation = Orientation.Horizontal;
      _engineDot = Ui.Dot(Theme.Success, 7);
      TextBlock et = Ui.Text("天工 Q 引擎", 12.5, Theme.Text1, false, true); et.Margin = new Thickness(7, 0, 0, 0); et.TextTrimming = TextTrimming.None;
      _engineState = Ui.Text("就绪", 11, Theme.Success, false, true); _engineState.TextTrimming = TextTrimming.None; _engineState.Margin = new Thickness(8, 0, 0, 0);
      erow.Children.Add(_engineDot); erow.Children.Add(et); erow.Children.Add(_engineState);
      _engineSub = Ui.Text("", 10.5, Theme.Text3);
      _engineSub.TextWrapping = TextWrapping.Wrap; _engineSub.TextTrimming = TextTrimming.None; _engineSub.LineHeight = 16; _engineSub.Margin = new Thickness(0, 8, 0, 10);
      Button eb = Ui.Small(Ui.SubtleBtn("进入脚本库  →", delegate { ShowPage("library", true); }), 11, new Thickness(8, 6, 8, 6));
      eb.HorizontalAlignment = HorizontalAlignment.Stretch;
      ec.Children.Add(etagRow); ec.Children.Add(erow); ec.Children.Add(_engineSub); ec.Children.Add(eb);
      engCard.Child = ec;
      Ui.Place(sideGrid, engCard, 0, 2);
      side.Child = sideGrid;
      Ui.Place(main, side, 0, 1);

      // 右侧主区
      Grid area = new Grid();
      area.Margin = new Thickness(30, 20, 28, 18);
      area.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
      area.RowDefinitions.Add(new RowDefinition());

      Border headerWrap = new Border();
      headerWrap.BorderBrush = Theme.Border1;
      headerWrap.BorderThickness = new Thickness(0, 0, 0, 1);
      headerWrap.Padding = new Thickness(0, 0, 0, 14);
      headerWrap.Margin = new Thickness(0, 0, 0, 16);
      Grid header = new Grid();
      header.ColumnDefinitions.Add(new ColumnDefinition());
      header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
      StackPanel hLeft = new StackPanel();
      _kicker = Ui.Mono("", 10.5, Theme.Accent, true);
      _kicker.Margin = new Thickness(0, 0, 0, 7);
      _kicker.TextTrimming = TextTrimming.None;
      _title = Ui.Serif("", 32, Theme.Text1, true);
      _title.TextTrimming = TextTrimming.None;
      _sub = Ui.Text("", 12.5, Theme.Text2);
      _sub.Margin = new Thickness(0, 8, 0, 0); _sub.TextTrimming = TextTrimming.None;
      hLeft.Children.Add(_kicker); hLeft.Children.Add(_title); hLeft.Children.Add(_sub);
      _rightHost = new ContentControl();
      _rightHost.VerticalAlignment = VerticalAlignment.Bottom;
      _rightHost.HorizontalAlignment = HorizontalAlignment.Right;
      _rightHost.Focusable = false;
      Ui.Place(header, hLeft, 0, 0); Ui.Place(header, _rightHost, 1, 0);
      headerWrap.Child = header;
      Ui.Place(area, headerWrap, 0, 0);

      _bodyHost = new Grid();
      Ui.Place(area, _bodyHost, 0, 1);
      Ui.Place(main, area, 1, 1);

      Ui.PlaceSpan(Root, main, 0, 2, 1, 1);

      // 标题栏：深空墨蓝条 + 底部鎏金渐变压线
      Border barWrap = new Border();
      barWrap.Background = Theme.TitleBg;
      barWrap.BorderBrush = Theme.AccentGrad;
      barWrap.BorderThickness = new Thickness(0, 0, 0, 2);
      Grid bar = new Grid();
      bar.Margin = new Thickness(14, 0, 8, 0);
      bar.ColumnDefinitions.Add(new ColumnDefinition());
      bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
      bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
      bar.Background = Brushes.Transparent;
      bar.MouseLeftButtonDown += delegate (object s, MouseButtonEventArgs e) {
        if (e.ClickCount == 2) ToggleMax();
        else if (e.ButtonState == MouseButtonState.Pressed) { try { DragMove(); } catch { } }
      };
      StackPanel brand = new StackPanel(); brand.Orientation = Orientation.Horizontal; brand.VerticalAlignment = VerticalAlignment.Center;
      brand.IsHitTestVisible = false;
      FrameworkElement logo = Ui.Logo(24); logo.VerticalAlignment = VerticalAlignment.Center;
      _brandName = Ui.Serif(DisplayBrandName(), 16.5, Theme.TitleFg, true); _brandName.Margin = new Thickness(10, 0, 0, 0); _brandName.VerticalAlignment = VerticalAlignment.Center; _brandName.TextTrimming = TextTrimming.None;
      _brandSep = new Rectangle(); _brandSep.Width = 1; _brandSep.Height = 14; _brandSep.Fill = Theme.TitleDim; _brandSep.Opacity = 0.55; _brandSep.Margin = new Thickness(12, 0, 12, 0); _brandSep.VerticalAlignment = VerticalAlignment.Center;
      _brandMeta = Ui.Mono(Config.BrandMeta ?? "", 9.5, Theme.TitleDim, false); _brandMeta.VerticalAlignment = VerticalAlignment.Center; _brandMeta.TextTrimming = TextTrimming.None;
      Border bstamp = new Border(); bstamp.Background = Theme.AccentSoft; bstamp.BorderBrush = Theme.Accent; bstamp.BorderThickness = new Thickness(1); bstamp.CornerRadius = new CornerRadius(4); bstamp.Padding = new Thickness(7, 1, 7, 2); bstamp.Margin = new Thickness(12, 0, 0, 0); bstamp.VerticalAlignment = VerticalAlignment.Center;
      TextBlock stampText = Ui.Mono("PRO", 8.5, Theme.Accent, true); stampText.TextTrimming = TextTrimming.None;
      bstamp.Child = stampText;
      brand.Children.Add(logo); brand.Children.Add(_brandName); brand.Children.Add(_brandSep); brand.Children.Add(_brandMeta); brand.Children.Add(bstamp);
      Ui.Place(bar, brand, 0, 0);

      _themeBtn = new Button();
      _themeBtn.Style = (Style)Application.Current.FindResource("Btn");
      _themeBtn.Background = Theme.Bg2;
      _themeBtn.Foreground = Theme.TitleFg;
      _themeBtn.BorderBrush = Theme.Border2;
      _themeBtn.FontSize = 11; _themeBtn.FontWeight = FontWeights.Normal; _themeBtn.Padding = new Thickness(12, 5, 12, 5);
      _themeBtn.Margin = new Thickness(0, 0, 10, 0); _themeBtn.VerticalAlignment = VerticalAlignment.Center;
      _themeBtn.Click += delegate { SetTheme(!Theme.IsDark); };
      UpdateThemeButton();
      Ui.Place(bar, _themeBtn, 1, 0);

      StackPanel wb = new StackPanel(); wb.Orientation = Orientation.Horizontal; wb.VerticalAlignment = VerticalAlignment.Center;
      Button min = WinButton("minus", "WinBtn", delegate { WindowState = WindowState.Minimized; });
      ToolTipService.SetToolTip(min, "最小化");
      _maxBtn = WinButton("square", "WinBtn", delegate { ToggleMax(); });
      ToolTipService.SetToolTip(_maxBtn, "最大化 / 还原");
      Button cls = WinButton("x", "WinBtnClose", delegate { Close(); });
      ToolTipService.SetToolTip(cls, "关闭");
      wb.Children.Add(min); wb.Children.Add(_maxBtn); wb.Children.Add(cls);
      Ui.Place(bar, wb, 2, 0);
      barWrap.Child = bar;
      Ui.PlaceSpan(Root, barWrap, 0, 2, 0, 1);

      Content = Root;

      // 页面
      _tools = new ToolsPage(this);
      _library = new LibraryPage(this);
      _appearance = new AppearancePage(this);
      _settings = new SettingsPage(this);
      _editor = new EditorPage(this);
      _tools.SetSelected(SelectedTool);
      ApplyBrand();
      RefreshEngineCard();
    }

    Button WinButton(string icon, string style, RoutedEventHandler click) {
      Button b = new Button();
      b.Content = Ui.Icon(icon, 13, Theme.TitleFg);
      b.Style = (Style)Application.Current.FindResource(style);
      b.Click += click;
      return b;
    }

    RadioButton Nav(string key, string icon, string text) {
      RadioButton rb = new RadioButton();
      rb.Style = (Style)Application.Current.FindResource("NavItem");
      rb.GroupName = "mainnav";
      StackPanel sp = new StackPanel(); sp.Orientation = Orientation.Horizontal;
      FrameworkElement ico = Ui.Icon(icon, 17, Brushes.White);
      System.Windows.Shapes.Path ip = Ui.IconPath(ico);
      TextBlock lb = Ui.Text(text, 13.5, Brushes.White, false, true);
      lb.Margin = new Thickness(13, 0, 0, 0); lb.TextTrimming = TextTrimming.None;
      Binding fg = new Binding("Foreground");
      fg.RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(RadioButton), 1);
      if (ip != null) ip.SetBinding(Shape.StrokeProperty, fg);
      lb.SetBinding(TextBlock.ForegroundProperty, fg);
      sp.Children.Add(ico); sp.Children.Add(lb);
      rb.Content = sp;
      rb.Checked += delegate { if (!_navSync) ShowPage(key, true); };
      return rb;
    }

    void UpdateThemeButton() {
      _themeBtn.Content = Theme.IsDark ? "浅色模式" : "深色模式";
    }

    public void ShowPage(string key, bool animate) {
      if (_page == "editor" && key != "editor") {
        if (!_editor.TryLeave()) {
          _navSync = true; _navLibrary.IsChecked = true; _navSync = false;
          return;
        }
      }
      if (_page == key && key != "library") return;
      _page = key;
      IPage pg = key == "tools" ? (IPage)_tools : key == "library" ? (IPage)_library
        : key == "appearance" ? (IPage)_appearance
        : key == "editor" ? (IPage)_editor : (IPage)_settings;
      RefreshEngineCard();
      if (key == "library") _library.Reload();
      _kicker.Text = key == "tools" ? "NATIVE TOOLS  ·  原生工具"
        : key == "library" ? "SCRIPT LIBRARY  ·  Q 脚本库"
        : key == "appearance" ? "APPEARANCE  ·  界面定制"
        : key == "editor" ? "SCRIPT EDITOR  ·  脚本编辑"
        : "PREFERENCES  ·  设置";
      _title.Text = pg.Title; _sub.Text = pg.Subtitle;
      _rightHost.Content = pg.RightHeader;
      _rightHost.Visibility = pg.RightHeader == null ? Visibility.Collapsed : Visibility.Visible;
      if (key == "editor") { _title.Text = _editor.Title; _sub.Text = _editor.Subtitle; }
      FrameworkElement body = pg.Body;
      if (!ReferenceEquals(body.Parent, _bodyHost) || _bodyHost.Children.Count == 0) {
        _bodyHost.Children.Clear();
        _bodyHost.Children.Add(body);
      }
      _navSync = true;
      if (key == "tools") _navTools.IsChecked = true;
      else if (key == "library" || key == "editor") _navLibrary.IsChecked = true;
      else if (key == "appearance") _navAppearance.IsChecked = true;
      else _navSettings.IsChecked = true;
      _navSync = false;
      pg.OnShow();
      if (animate) {
        body.Opacity = 0;
        TranslateTransform tt = new TranslateTransform(0, 8);
        body.RenderTransform = tt;
        body.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(170)));
        CubicEase ease = new CubicEase(); ease.EasingMode = EasingMode.EaseOut;
        tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(170)) { EasingFunction = ease });
      } else {
        body.BeginAnimation(OpacityProperty, null);
        body.Opacity = 1;
        body.RenderTransform = null;
      }
    }
    #endregion

    #region 编辑器导航
    public void ShowEditor(ScriptItem item) {
      _editor.Load(item);
      _page = "";
      ShowPage("editor", true);
      _title.Text = _editor.Title;
      _sub.Text = _editor.Subtitle;
    }
    public void EditorBack() {
      if (!_editor.TryLeave()) return;
      ShowPage("library", false);
    }
    public void OnScriptSaved(string path, string name) {
      RefreshEngineCard();
      RegisterScriptHotkeys();
      // 标题/副标题同步（保存后 UserVar 数量可能变化）
      if (_page == "editor") { _title.Text = _editor.Title; _sub.Text = _editor.Subtitle; }
    }
    public void OnScriptDeleted() {
      RefreshEngineCard();
      RegisterScriptHotkeys();
      _page = "";
      ShowPage("library", false);
    }
    #endregion

    #region 引擎 / 主题 / 脚本热键
    public void StartTool(string id) {
      if (id == "lock" || id == "picker" || id == "recorder" || id == "ruler") { if (Engine.ActiveId != id) Engine.Start(id); return; }
      SelectedTool = id;
      Config.Selected = id; Config.Save();
      _tools.SetSelected(id);
      Engine.Start(id);
    }
    public void SelectTool(string id) {
      if (id == SelectedTool) return;
      if (id == "lock" || id == "picker" || id == "recorder" || id == "ruler") return;
      SelectedTool = id; Config.Selected = id; Config.Save();
      _tools.SetSelected(id);
    }
    public void StopAllTools() { Engine.StopAll(); }
    public void ToggleSelected() {
      string id = SelectedTool;
      if (id == null || id == "lock") return;
      if (Engine.ActiveId == id) Engine.StopAll();
      else StartTool(id);
    }
    public void StartToolFromLibrary(string toolId) {
      ShowPage("tools", true);
      StartTool(toolId);
    }

    /// <summary>检测脚本中可能影响系统的指令；返回风险说明，无风险返回 null。注释行不参与判断。</summary>
    public static string DescribeScriptRisks(string code) {
      bool runApp = false, shellObj = false;
      if (!string.IsNullOrEmpty(code)) {
        foreach (string raw in code.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n')) {
          string line = raw.Trim();
          if (line.Length == 0 || line.StartsWith("'")) continue;
          if (line.StartsWith("REM ", StringComparison.OrdinalIgnoreCase) || line.Equals("REM", StringComparison.OrdinalIgnoreCase)) continue;
          bool inStr = false;
          for (int i = 0; i < line.Length; i++) {
            char ch = line[i];
            if (ch == '"') { if (inStr && i + 1 < line.Length && line[i + 1] == '"') { i++; continue; } inStr = !inStr; }
            else if (ch == '\'' && !inStr) { line = line.Substring(0, i).Trim(); break; }
          }
          if (line.Length == 0) continue;
          if (!runApp && System.Text.RegularExpressions.Regex.IsMatch(line, @"\bRunApp\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) runApp = true;
          if (!shellObj && System.Text.RegularExpressions.Regex.IsMatch(line, @"\bCreateObject\b|\bWScript\.Shell\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) shellObj = true;
        }
      }
      if (!runApp && !shellObj) return null;
      string risks = "";
      if (runApp) risks += "· RunApp：启动外部程序\n";
      if (shellObj) risks += "· CreateObject / WScript.Shell：可执行系统命令或修改注册表\n";
      return risks.TrimEnd('\n');
    }

    /// <summary>用内置 Q 解释器运行脚本文件（脚本库「运行」按钮 / 启用启动热键触发）。</summary>
    public void RunScriptFile(string path) {
      try {
        if (!File.Exists(path)) { RefreshEngineCard(); return; }
        QScriptDoc doc = QScriptDoc.Load(path);
        string name = Path.GetFileNameWithoutExtension(path);
        string code = string.Join("\n", doc.CodeLines.ToArray());
        string risks = DescribeScriptRisks(code);
        if (risks != null) {
          if (!QDialogs.Ask("运行脚本前确认", "脚本「" + name + "」包含可能影响系统的指令：\n\n" + risks + "\n\n只有在你信任脚本来源并理解其内容时才继续运行。", "仍要运行", "取消")) return;
        }
        string stopKey = QScriptDoc.VkToName(doc.StopHotkey);
        Engine.StartScript(name, code, doc.RepeatType, doc.RepeatNumber, ScriptDir, stopKey);
      } catch (Exception ex) {
        Program.Log("RunScriptFile fail: " + ex.Message);
        QDialogs.Message("无法运行脚本：" + ex.Message);
      }
    }

    void RefreshEngineCard() {
      if (_engineSub == null) return;
      int count = 0;
      try { if (Directory.Exists(ScriptDir)) count = Directory.GetFiles(ScriptDir, "*.Q").Length; } catch { }
      bool busy = Engine.ActiveKind == "script";
      _engineState.Text = busy ? "运行中" : "就绪";
      _engineState.Foreground = busy ? Theme.Accent : Theme.Success;
      _engineDot.Fill = busy ? Theme.Accent : Theme.Success;
      _engineSub.Text = "Q 语言解释器 · 工具 " + Tools.All.Length + " 个\r\n脚本库 " + count + " 个脚本";
    }

    void SyncEngine() {
      if (_tools != null) _tools.SyncAll();
      if (_library != null) _library.SyncEngine();
      if (_editor != null) _editor.SyncEngine();
      if (_settings != null && _page == "settings") _settings.SyncStats();
      RefreshEngineCard();
      SyncScriptStopHotkey();
      HandlePendingRecorder();
    }

    void HandlePendingRecorder() {
      string empty = Engine.PendingRecorderEmpty;
      if (empty != null) {
        Engine.PendingRecorderEmpty = null;
        string msg = empty == "1" ? "没有录制到任何操作（鼠标点击或键盘按键）。" : empty;
        ShowNotice("录制结束", msg, Theme.ToolAccent[6], 4);
      }
      string path = Engine.PendingRecorderPath;
      if (!string.IsNullOrEmpty(path)) {
        Engine.PendingRecorderPath = null;
        int steps = Engine.PendingRecorderSteps;
        try {
          if (_library != null) _library.Reload();
          ShowNotice("录制完成", "已生成脚本：" + Path.GetFileName(path) + "\r\n共记录 " + steps + " 个动作，已打开编辑器。", Theme.Accent.Color, 4);
          ScriptItem it = new ScriptItem();
          it.FilePath = path; it.Name = Path.GetFileNameWithoutExtension(path);
          ShowEditor(it);
        } catch (Exception ex) { Program.Log("HandlePendingRecorder err: " + ex.Message); }
      }
    }

    public void ShowNotice(string title, string msg, Color accent, int secs) {
      try {
        if (!IsLoaded) return;
        NoticeWindow n = new NoticeWindow(title, msg, accent, secs);
        n.Owner = this;
        n.Show();
      } catch (Exception ex) { Program.Log("ShowNotice err: " + ex.Message); }
    }

    void SyncScriptStopHotkey() {
      if (_hwnd == IntPtr.Zero) return;
      int want = 0;
      if (Engine.ActiveKind == "script") {
        // Engine.ActiveScriptStopKey 是键名，如 F12
        int vk = QScriptDoc.NameToVk(Engine.ActiveScriptStopKey ?? "");
        if (vk != 0 && vk != 0x77 && vk != 0x78 && vk != _stopHotkeyVk) want = vk;
        else if (vk == _stopHotkeyVk) return;
      }
      if (_stopHotkeyVk != 0) {
        try { Native.UnregisterHotKey(_hwnd, HkIdScriptStop); } catch { }
        _stopHotkeyVk = 0;
      }
      if (want != 0) {
        if (Native.RegisterHotKey(_hwnd, HkIdScriptStop, 0x4000, (uint)want)) _stopHotkeyVk = want;
      }
    }

    /// <summary>扫描脚本库中「启用启动热键」的脚本并注册全局热键（id 100+）。</summary>
    public void RegisterScriptHotkeys() {
      if (_hwnd == IntPtr.Zero) return;
      foreach (int id in _scriptHotkeyPaths.Keys) { try { Native.UnregisterHotKey(_hwnd, id); } catch { } }
      _scriptHotkeyPaths.Clear();
      _scriptHotkeyIds.Clear();
      _nextScriptHk = 100;
      List<string> failures = new List<string>();
      try {
        if (!Directory.Exists(ScriptDir)) return;
        foreach (string f in Directory.GetFiles(ScriptDir, "*.Q")) {
          QScriptDoc doc;
          try { doc = QScriptDoc.Load(f); } catch { continue; }
          if (!doc.Enabled) continue;
          int vk = doc.BeginHotkey;
          if (vk < 112 || vk > 123) continue;      // 仅 F1–F12 可注册为全局启动键
          if (vk == 0x77 || vk == 0x78) { failures.Add("F" + (vk - 111) + " 与全局 F8/F9 冲突，脚本「" + Path.GetFileNameWithoutExtension(f) + "」未注册。"); continue; }
          int id = _nextScriptHk++;
          if (Native.RegisterHotKey(_hwnd, id, 0x4000, (uint)vk)) {
            _scriptHotkeyPaths[id] = f;
            _scriptHotkeyIds[f] = id;
            Program.Log("ScriptHotkey F" + (vk - 111) + " -> " + Path.GetFileName(f));
          } else {
            failures.Add("F" + (vk - 111) + " 注册失败（与其他脚本或系统热键冲突）：「" + Path.GetFileNameWithoutExtension(f) + "」。");
          }
        }
      } catch { }
      if (failures.Count > 0) {
        string warning = string.Join("\n", failures.ToArray());
        if (warning != _lastHotkeyWarning) {
          _lastHotkeyWarning = warning;
          ShowNotice("热键冲突", warning, Theme.Warn.Color, 7);
        }
      } else {
        _lastHotkeyWarning = "";
      }
    }

    public void SetTheme(bool dark) { Config.ThemeName = dark ? "dark" : "light"; ApplyAppearance(true); }

    /// <summary>应用外观状态：主题、强调色、底纹、品牌、侧栏宽度同步到全部页面；save=true 时写入 config.ini。</summary>
    public void ApplyAppearance(bool save) {
      Theme.Apply(Config.ThemeName != "light");
      if (_themeBtn != null) _themeBtn.Content = Theme.IsDark ? "浅色模式" : "深色模式";
      ApplyDwm();
      ApplyBrand();
      if (_sideCol != null) _sideCol.Width = new GridLength(Math.Max(176, Math.Min(280, Config.SideWidth)));
      if (_tools != null) _tools.SyncAll();
      if (_library != null) _library.SyncEngine();
      if (_editor != null) _editor.SyncEngine();
      if (_settings != null) _settings.SyncTheme();
      if (_appearance != null) _appearance.SyncFromState();
      if (save) Config.Save();
    }

    public void SetAccent(string hex) {
      string norm = string.IsNullOrEmpty(hex) ? "" : Theme.NormalizeHex(hex);
      if (norm == null) return;
      Config.AccentHex = norm;
      ApplyAppearance(true);
    }

    public void SetPattern(string pattern) {
      if (pattern != "dots" && pattern != "grid" && pattern != "lines" && pattern != "none") return;
      Config.Pattern = pattern;
      ApplyAppearance(true);
    }

    public void SetSideWidth(int width) {
      int w = Math.Max(176, Math.Min(280, width));
      Config.SideWidth = w;
      if (_sideCol != null) _sideCol.Width = new GridLength(w);
      if (_appearance != null) _appearance.SyncFromState();
      Config.Save();
    }

    public void SetBrand(string name, string meta) {
      Config.BrandName = Config.CleanText(name, 12);
      Config.BrandMeta = Config.CleanText(meta, 40);
      ApplyBrand();
      if (_appearance != null) _appearance.RefreshPreview();
      Config.Save();
    }

    public void ResetAppearance() {
      Config.ResetAppearance();
      ApplyAppearance(true);
    }

    string DisplayBrandName() {
      string bn = Config.CleanText(Config.BrandName, 12);
      return bn.Length == 0 ? "天工" : bn;
    }

    void ApplyBrand() {
      if (_brandName == null) return;
      string bn = DisplayBrandName();
      string meta = Config.CleanText(Config.BrandMeta, 40);
      _brandName.Text = bn;
      _brandMeta.Text = meta;
      bool hasMeta = meta.Length > 0;
      _brandSep.Visibility = hasMeta ? Visibility.Visible : Visibility.Collapsed;
      _brandMeta.Visibility = hasMeta ? Visibility.Visible : Visibility.Collapsed;
      Title = bn + " · 自动化工作台";
    }
    public void OpenFolder() { try { Process.Start("explorer.exe", "\"" + BaseDir + "\""); } catch { } }
    public void OpenScriptFolder() {
      try {
        Directory.CreateDirectory(ScriptDir);
        Process.Start("explorer.exe", "\"" + ScriptDir + "\"");
      } catch { }
    }
    #endregion

    #region 窗口 & 热键
    protected override void OnSourceInitialized(EventArgs e) {
      base.OnSourceInitialized(e);
      _hwnd = new WindowInteropHelper(this).Handle;
      HwndSource src = HwndSource.FromHwnd(_hwnd);
      if (src != null) src.AddHook(WndProc);
      ApplyDwm();
      _hkF8 = Native.RegisterHotKey(_hwnd, 1, 0x4000, 0x77);
      _hkF9 = Native.RegisterHotKey(_hwnd, 2, 0x4000, 0x78);
    }
    void ApplyDwm() {
      if (_hwnd == IntPtr.Zero) return;
      try {
        int pref = 2; Native.DwmSetWindowAttribute(_hwnd, 33, ref pref, 4);
        int dark = Theme.IsDark ? 1 : 0; Native.DwmSetWindowAttribute(_hwnd, 20, ref dark, 4);
      } catch { }
    }
    IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) {
      if (msg == 0x0312) {
        int id = wParam.ToInt32();
        if (id == 1) { if (Engine.ActiveId != "recorder" && Engine.ActiveId != "picker" && Engine.ActiveId != "ruler") ToggleSelected(); }
        else if (id == 2) StopAllTools();
        else if (id == HkIdScriptStop) Engine.StopAll();
        else if (id >= 100) {
          string path;
          if (_scriptHotkeyPaths.TryGetValue(id, out path)) RunScriptFile(path);
        }
        handled = true;
      }
      return IntPtr.Zero;
    }
    void ToggleMax() {
      WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }
    void OnStateChanged(object sender, EventArgs e) {
      if (WindowState == WindowState.Maximized) {
        Root.Margin = new Thickness(7);
        _maxBtn.Content = Ui.Icon("copy", 13, Theme.TitleFg);
      } else {
        Root.Margin = new Thickness(0);
        _maxBtn.Content = Ui.Icon("square", 12, Theme.TitleFg);
      }
    }
    void OnLoaded(object sender, RoutedEventArgs e) {
      Program.Log("TianGongWorkbench loaded hkF8=" + _hkF8 + " hkF9=" + _hkF9 + " size=" + ActualWidth + "x" + ActualHeight + " at " + Left + "," + Top);
      ShowPage("tools", false);
      if (!string.IsNullOrEmpty(Config.LoadWarning)) ShowNotice("配置提示", Config.LoadWarning, Theme.Warn.Color, 6);
      if (!_hkF8 || !_hkF9) ShowNotice("热键被占用", "F8（启动/停止工具）或 F9（全部停止）已被其他程序占用，可先在占用程序里释放热键后重启工作台。", Theme.Warn.Color, 7);
      _hud = new HudWindow();
      _hud.Owner = this;
      _hud.Show();
      Engine.Notice = delegate (string t, string msg, Color accent, int secs) {
        Dispatcher.BeginInvoke(new Action(delegate {
          NoticeWindow n = new NoticeWindow(t, msg, accent, secs);
          n.Owner = this; n.Show();
        }));
      };
      RegisterScriptHotkeys();
      RefreshEngineCard();
      _poll = new DispatcherTimer();
      _poll.Interval = TimeSpan.FromMilliseconds(200);
      _poll.Tick += delegate {
        _tools.SyncAll();
        if (Engine.ActiveId == "qscript") _editor.SyncEngine();
      };
      _poll.Start();
      // 启动时后台检查一次新版本（可关闭，且 24 小时内最多请求一次，失败静默不阻塞使用）
      if (Config.UpdateCheckOnStartup && UpdateChecker.ShouldAutoCheck()) {
        UpdateChecker.CheckAsync(delegate(UpdateInfo info) {
          UpdateChecker.MarkAutoCheck();
          if (info == null || !string.IsNullOrEmpty(info.Error) || !info.IsNewer) return;
          try {
            Dispatcher.BeginInvoke(new Action(delegate {
              if (_settings != null) _settings.ApplyUpdateInfo(info);
              ShowNotice("发现新版本 " + info.Tag, "当前 v" + info.CurrentVersion + "，可在「设置 → 版本更新」中打开发布页下载。", Theme.Accent.Color, 8);
            }));
          } catch { }
        });
      }
    }

    /// <summary>离屏截图模式：切主题 / 切页面并同步状态（不写配置）。</summary>
    public void PrepareShot(string page, bool dark) {
      Theme.Apply(dark);
      _themeBtn.Content = dark ? "浅色模式" : "深色模式";
      ApplyBrand();
      if (_sideCol != null) _sideCol.Width = new GridLength(Math.Max(176, Math.Min(280, Config.SideWidth)));
      if (page == "editor") {
        _page = "";
        ShowPage("editor", false);
        _title.Text = _editor.Title; _sub.Text = _editor.Subtitle;
      } else if (_page != page) {
        ShowPage(page, false);
      }
      RefreshEngineCard();
      _tools.SyncAll();
      _library.SyncEngine();
      _settings.SyncTheme();
      if (_appearance != null) _appearance.SyncFromState();
    }

    /// <summary>离屏截图用：打开某个脚本的编辑页。</summary>
    public void PrepareEditorShot(string scriptPath) {
      ScriptItem it = new ScriptItem();
      it.FilePath = scriptPath; it.Name = Path.GetFileNameWithoutExtension(scriptPath);
      _editor.Load(it);
    }
    #endregion
  }
}