using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace QmModern {
  #region 脚本库
  public class LibraryPage : IPage {
    MainWindow _win;
    StackPanel _listPanel;
    TextBox _search;
    TextBlock _summary;
    FrameworkElement _right, _body;
    List<ScriptItem> _items;
    List<Border> _rows = new List<Border>();
    Dictionary<string, Border> _rowByName = new Dictionary<string, Border>(StringComparer.OrdinalIgnoreCase);
    Dictionary<string, Button> _runByName = new Dictionary<string, Button>(StringComparer.OrdinalIgnoreCase);
    string _dir;

    public LibraryPage(MainWindow win) {
      _win = win;
      _dir = win.ScriptDir;
      // 搜索框
      Grid sb = new Grid(); sb.Width = 230; sb.VerticalAlignment = VerticalAlignment.Center;
      _search = new TextBox();
      _search.Style = (Style)Application.Current.FindResource("Input");
      _search.Padding = new Thickness(32, 7, 10, 7);
      _search.TextChanged += delegate { ApplyFilter(); };
      FrameworkElement ic = Ui.Icon("search", 13, Theme.Text3);
      ic.HorizontalAlignment = HorizontalAlignment.Left; ic.Margin = new Thickness(11, 0, 0, 0); ic.IsHitTestVisible = false;
      sb.Children.Add(_search); sb.Children.Add(ic);
      _right = sb;

      Grid root = new Grid();
      root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
      root.RowDefinitions.Add(new RowDefinition());

      Grid bar = new Grid(); bar.Margin = new Thickness(0, 0, 0, 12);
      bar.ColumnDefinitions.Add(new ColumnDefinition());
      bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
      bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
      bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
      _summary = Ui.Mono("", 11, Theme.Text3, false);
      _summary.VerticalAlignment = VerticalAlignment.Center;
      _summary.TextTrimming = TextTrimming.None;
      Button refresh = Ui.Small(Ui.SubtleBtn("重新扫描", delegate { Reload(); }), 12, new Thickness(12, 5, 12, 5));
      refresh.Margin = new Thickness(8, 0, 0, 0);
      Button create = Ui.Small(Ui.PrimaryBtn("＋ 新建脚本", delegate { NewScript(); }), 12, new Thickness(12, 5, 12, 5));
      Ui.Place(bar, _summary, 0, 0); Ui.Place(bar, refresh, 1, 0); Ui.Place(bar, create, 2, 0);

      _listPanel = new StackPanel();
      ScrollViewer sv = new ScrollViewer();
      sv.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
      sv.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
      sv.Content = _listPanel;
      sv.Padding = new Thickness(0, 0, 6, 0);

      Ui.Place(root, bar, 0, 0); Ui.Place(root, sv, 0, 1);
      _body = root;
      Reload();
    }

    public string Title { get { return "脚本库"; } }
    public string Subtitle { get { return "扫描「脚本库」目录中的 .Q 脚本：全部由内置 Q 语言解释器运行，点一下即可编辑、新建或删除。"; } }
    public FrameworkElement RightHeader { get { return _right; } }
    public FrameworkElement Body { get { return _body; } }
    public void OnShow() { }

    public void Reload() {
      _items = ScriptLib.Scan(_dir);
      _listPanel.Children.Clear();
      _rows.Clear();
      _rowByName.Clear();
      _runByName.Clear();
      foreach (ScriptItem it in _items) {
        Border row = BuildRow(it);
        _rows.Add(row);
        _listPanel.Children.Add(row);
        _rowByName[it.Name] = row;
      }
      UpdateSummary();
      ApplyFilter();
      SyncEngine();
    }

    void UpdateSummary() {
      if (_items == null) return;
      int builtin = 0, enabled = 0;
      foreach (ScriptItem x in _items) { if (x.Builtin) builtin++; if (x.Enabled) enabled++; }
      string q = _search.Text == null ? "" : _search.Text.Trim();
      _summary.Text = "共 " + _items.Count + " 个 Q 语言脚本" +
        (enabled > 0 ? " · " + enabled + " 个启用了启动热键" : "") + (q.Length > 0 ? " · 搜索「" + q + "」" : "");
    }

    Border BuildRow(ScriptItem it) {
      Border row = new Border();
      row.Background = Theme.Bg1; row.BorderBrush = Theme.Border1; row.BorderThickness = new Thickness(1);
      row.CornerRadius = new CornerRadius(12); row.Padding = new Thickness(16, 12, 14, 12);
      row.Margin = new Thickness(0, 0, 0, 8);
      row.Tag = it;
      row.Cursor = Cursors.Hand;

      Grid g = new Grid();
      g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
      g.ColumnDefinitions.Add(new ColumnDefinition());
      g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
      g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
      g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
      g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
      g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

      Border tile = Ui.Tile(it.Glyph, it.Accent, 38, 17);
      tile.VerticalAlignment = VerticalAlignment.Center;

      StackPanel tx = new StackPanel(); tx.Margin = new Thickness(14, 0, 12, 0); tx.VerticalAlignment = VerticalAlignment.Center;
      StackPanel nameRow = new StackPanel(); nameRow.Orientation = Orientation.Horizontal; nameRow.VerticalAlignment = VerticalAlignment.Center;
      TextBlock nm = Ui.Serif(it.Name, 15, Theme.Text1, true);
      nm.TextTrimming = TextTrimming.None;
      nameRow.Children.Add(nm);
      if (it.Enabled) {
        // 胶囊显示真实注册结果：成功为“启动 Fx”，被占用/重复/无效时显示未注册原因，不再一律显示成功
        string hkStatus = _win.ScriptHotkeyStatus(it.FilePath);
        bool hkOk = hkStatus == null || hkStatus.StartsWith("启动", StringComparison.Ordinal);
        string hkText = hkStatus ?? ("启动 " + QScriptDoc.VkToName(it.BeginHotkey));
        SolidColorBrush pillFg = hkOk ? Theme.Success : Theme.Warn;
        Brush pillBg = Theme.IsHighContrast ? Theme.Bg2 : Ui.Alpha(pillFg.Color, 0.16);
        Border eb = Ui.Pill(hkText, pillFg, pillBg);
        eb.Margin = new Thickness(8, 0, 0, 0);
        eb.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetName(eb, "启动热键状态：" + hkText);
        nameRow.Children.Add(eb);
      }
      TextBlock ds = Ui.Text(it.Desc, 11.5, Theme.Text2);
      ds.Margin = new Thickness(0, 3, 0, 0);
      tx.Children.Add(nameRow); tx.Children.Add(ds);

      Border hot = Ui.KeyCap(it.HotkeyText);
      hot.Margin = new Thickness(0, 0, 10, 0);
      Border badge;
      if (it.Builtin) badge = Ui.Pill("原生工具", Theme.Emphasis, Theme.Bg2);
      else badge = Ui.Pill("Q 语言", Theme.Text2, Theme.Bg2);
      badge.Margin = new Thickness(0, 0, 10, 0);

      Button edit = Ui.Small(Ui.SubtleBtn("编辑", delegate { _win.ShowEditor(it); }), 12, new Thickness(13, 6, 13, 6));
      edit.VerticalAlignment = VerticalAlignment.Center;
      edit.Margin = new Thickness(0, 0, 8, 0);
      AutomationProperties.SetName(edit, "编辑脚本 " + it.Name);

      Button run = Ui.Small(Ui.SubtleBtn("运行", null), 12.5, new Thickness(15, 6, 15, 6));
      run.Foreground = Theme.Emphasis; run.BorderBrush = Theme.Accent; run.FontWeight = FontWeights.SemiBold;
      run.VerticalAlignment = VerticalAlignment.Center;
      AutomationProperties.SetName(run, "运行脚本 " + it.Name);
      ScriptItem captured = it;
      run.Click += delegate { RunOrStop(captured); };

      Ui.Place(g, tile, 0, 0); Ui.Place(g, tx, 1, 0); Ui.Place(g, hot, 2, 0); Ui.Place(g, badge, 3, 0);
      Ui.Place(g, edit, 4, 0); Ui.Place(g, run, 5, 0);
      row.Child = g;
      _runByName[it.Name] = run;

      row.MouseEnter += delegate { if (!IsRunning(it.Name)) row.Background = Theme.Bg2; };
      row.MouseLeave += delegate { if (!IsRunning(it.Name)) row.Background = Theme.Bg1; };
      row.MouseLeftButtonDown += delegate { _win.ShowEditor(it); };
      // 键盘/无障碍：整行可聚焦、Enter/Space 打开编辑器、读屏可读名称、焦点有明显描边
      row.Focusable = true;
      KeyboardNavigation.SetIsTabStop(row, true);
      AutomationProperties.SetName(row, "编辑脚本 " + it.Name);
      row.KeyDown += delegate (object s, KeyEventArgs e) {
        if (e.Key == Key.Enter || e.Key == Key.Space) { _win.ShowEditor(it); e.Handled = true; }
      };
      row.GotKeyboardFocus += delegate { row.BorderBrush = Theme.Accent; row.BorderThickness = new Thickness(1.5); };
      row.LostKeyboardFocus += delegate { SyncEngine(); };
      // 行内按钮（编辑/运行）获得焦点时也让整行显示焦点描边
      row.AddHandler(Keyboard.GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(delegate { SyncEngine(); }), true);
      row.AddHandler(Keyboard.LostKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(delegate { SyncEngine(); }), true);
      return row;
    }

    bool IsRunning(string name) {
      return Engine.ActiveId == "qscript" && string.Equals(Engine.ActiveScriptName, name, StringComparison.OrdinalIgnoreCase);
    }

    void RunOrStop(ScriptItem it) {
      if (IsRunning(it.Name)) { Engine.StopAll(); return; }
      if (it.Builtin) _win.StartToolFromLibrary(it.ToolId);
      else _win.RunScriptFile(it.FilePath);
    }

    public void SyncEngine() {
      if (_rows == null) return;
      foreach (ScriptItem it in _items) {
        Border row; Button run;
        if (!_rowByName.TryGetValue(it.Name, out row) || !_runByName.TryGetValue(it.Name, out run)) continue;
        bool running = IsRunning(it.Name);
        bool focused = row.IsKeyboardFocusWithin;
        run.Content = running ? "■ 停止" : "运行";
        run.Background = running ? Theme.Accent : Theme.Bg2;
        run.Foreground = running ? Theme.AccentText : Theme.Emphasis;
        run.BorderBrush = Theme.Accent;
        row.Background = running ? (Theme.IsHighContrast ? Theme.Bg1 : Ui.Alpha(Theme.Accent.Color, 0.09)) : Theme.Bg1;
        row.BorderBrush = (running || focused) ? Theme.Accent : Theme.Border1;
        row.BorderThickness = new Thickness(focused ? 1.5 : 1);
      }
    }

    void NewScript() {
      try {
        Directory.CreateDirectory(_dir);
        string baseName = "新脚本";
        string name = baseName; int n = 1;
        while (File.Exists(Path.Combine(_dir, name + ".Q"))) { n++; name = baseName + n; }
        string path = Path.Combine(_dir, name + ".Q");
        QScriptDoc doc = new QScriptDoc();
        doc.FilePath = path;
        doc.Header.AddRange(new string[] {
          "[General]",
          "Description=新建的 Q 语言脚本",
          "SyntaxVersion=2",
          "BeginHotkey=121",
          "StopHotkey=123",
          "MacroID=" + Guid.NewGuid().ToString("N").Substring(0, 8).ToUpperInvariant(),
          "Author=",
          "Enable=0",
          "[Repeat]",
          "Type=0",
          "Number=1",
          "[SetupUI]",
          "Type=2",
          "QUI=",
          "[Relative]",
          "SetupCfg=",
          "[Comment]"
        });
        doc.CodeLines.AddRange(new string[] {
          "// 在这里编写 Q 语言脚本，例如：",
          "// MoveTo 200, 200",
          "// LeftClick 1",
          "// Delay 500",
          ""
        });
        doc.ApplyPropsToHeader();
        doc.Save();
        Reload();
        ScriptItem created = null;
        foreach (ScriptItem it in _items) if (string.Equals(it.FilePath, path, StringComparison.OrdinalIgnoreCase)) created = it;
        if (created == null) { created = new ScriptItem(); created.FilePath = path; created.Name = name; }
        _win.ShowEditor(created);
      } catch (Exception ex) {
        QDialogs.Message("新建脚本失败：" + ex.Message);
      }
    }

    void ApplyFilter() {
      if (_rows == null) return;
      string q = _search.Text == null ? "" : _search.Text.Trim();
      foreach (Border r in _rows) {
        ScriptItem it = (ScriptItem)r.Tag;
        bool show = q.Length == 0 || it.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 || it.Desc.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
        r.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
      }
      UpdateSummary();
    }
  }
  #endregion

  #region 设置
  public class SettingsPage : IPage {
    MainWindow _win;
    TextBlock _stats;
    TextBlock _updateStatus, _adminStatus;
    Button _updateBtn, _downloadBtn, _adminBtn;
    CheckBox _autoUpdateCheck;
    string _latestUrl = UpdateChecker.ReleasesUrl;
    Border _themeDark, _themeLight;
    ScrollViewer _body;

    public SettingsPage(MainWindow win) {
      _win = win;
      StackPanel stack = new StackPanel();
      stack.MaxWidth = 760; stack.HorizontalAlignment = HorizontalAlignment.Left;

      // 外观
      Border card1 = Card("外观主题", "深色 / 浅色一键切换，选择会被记住。");
      Grid tg = new Grid(); tg.ColumnDefinitions.Add(new ColumnDefinition()); tg.ColumnDefinitions.Add(new ColumnDefinition());
      _themeDark = ThemeOption("深色", "适合夜间与游戏场景", "moon", delegate { _win.SetTheme(true); });
      _themeLight = ThemeOption("浅色", "清爽明亮，白天更舒服", "sun", delegate { _win.SetTheme(false); });
      _themeDark.GotKeyboardFocus += delegate { SyncTheme(); };
      _themeDark.LostKeyboardFocus += delegate { SyncTheme(); };
      _themeLight.GotKeyboardFocus += delegate { SyncTheme(); };
      _themeLight.LostKeyboardFocus += delegate { SyncTheme(); };
      _themeDark.Margin = new Thickness(0, 0, 10, 0);
      Ui.Place(tg, _themeDark, 0, 0); Ui.Place(tg, _themeLight, 1, 0);
      Append(card1, tg);
      Button custom = Ui.Small(Ui.SubtleBtn("打开「界面定制」：主题色 / 底纹 / 品牌字样 / 侧栏宽度 →", delegate { _win.ShowPage("appearance", true); }), 12, new Thickness(12, 6, 12, 6));
      custom.HorizontalAlignment = HorizontalAlignment.Left;
      custom.Margin = new Thickness(0, 12, 0, 0);
      Append(card1, custom);
      stack.Children.Add(card1);

      // 快捷键
      Border card2 = Card("全局快捷键", "即使窗口最小化或切到别的程序也生效。");
      StackPanel hot = new StackPanel();
      hot.Children.Add(HotRow("F8", "启动 / 停止当前选中的原生工具"));
      hot.Children.Add(HotRow("F9", "立即停止全部运行中的工具与脚本"));
      TextBlock note = Ui.Text("每个脚本还可以在编辑页里单独设置「启动热键」与「停止热键」（F1–F12）：打开「启用启动热键」开关后，按键即可直接运行该脚本。", 12, Theme.Text3);
      note.TextWrapping = TextWrapping.Wrap; note.TextTrimming = TextTrimming.None; note.LineHeight = 19; note.Margin = new Thickness(0, 8, 0, 0);
      hot.Children.Add(note);
      Append(card2, hot);
      stack.Children.Add(card2);

      // 脚本引擎
      Border card3 = Card("脚本引擎", "Q 语言解释器已内置：脚本编辑、运行与脚本管理无需再启动旧版程序。");
      StackPanel eng = new StackPanel();
      _stats = Ui.Text("", 12.5, Theme.Text1);
      _stats.TextWrapping = TextWrapping.Wrap; _stats.TextTrimming = TextTrimming.None; _stats.LineHeight = 21;
      _stats.Margin = new Thickness(0, 0, 0, 12);
      StackPanel btns = new StackPanel(); btns.Orientation = Orientation.Horizontal;
      Button od = Ui.Small(Ui.PrimaryBtn("打开脚本目录", delegate { _win.OpenScriptFolder(); }), 13, new Thickness(14, 8, 14, 8));
      btns.Children.Add(od);
      TextBlock tip = Ui.Text("内置 Q 语言解释器支持 UserVar 参数、If/For/Do/While/Select Case/Sub、键鼠模拟、弹窗与输入框、剪贴板读写（GetClipboard / SetClipboard）、Replace() 字符串替换、WScript.Shell 等常用指令。", 12, Theme.Text3);
      tip.TextWrapping = TextWrapping.Wrap; tip.TextTrimming = TextTrimming.None; tip.LineHeight = 19; tip.Margin = new Thickness(0, 12, 0, 0);
      eng.Children.Add(_stats); eng.Children.Add(btns); eng.Children.Add(tip);
      Append(card3, eng);
      stack.Children.Add(card3);

      // 数据
      string dataDesc = _win.UsingUserScriptDir
        ? "主题与工具参数保存在 %APPDATA%\\TianGong\\config.ini；当前安装目录不可写（常见于全用户安装到 Program Files），用户脚本库位于 %LOCALAPPDATA%\\TianGong\\脚本库，首次启动已从内置脚本复制模板（不覆盖已有脚本）。"
        : "主题与工具参数保存在 %APPDATA%\\TianGong\\config.ini；脚本库位于程序目录下的「脚本库」文件夹。";
      Border card4 = Card("数据与目录", dataDesc);
      StackPanel data = new StackPanel(); data.Orientation = Orientation.Horizontal;
      data.Children.Add(Ui.SubtleBtn("打开程序目录", delegate { _win.OpenFolder(); }));
      Button od2 = Ui.Small(Ui.SubtleBtn("打开脚本目录", delegate { _win.OpenScriptFolder(); }), 13, new Thickness(14, 8, 14, 8));
      od2.Margin = new Thickness(10, 0, 0, 0);
      data.Children.Add(od2);
      Append(card4, data);
      stack.Children.Add(card4);

      // 运行权限
      Border card45 = Card("运行权限", "默认以普通权限（asInvoker）启动，不触发 UAC；需要操控以管理员身份运行的窗口（受 Windows UIPI 限制）时，可切换到管理员模式。");
      StackPanel perm = new StackPanel();
      _adminStatus = Ui.Text("", 12.5, Theme.Text1);
      _adminStatus.TextWrapping = TextWrapping.Wrap; _adminStatus.TextTrimming = TextTrimming.None; _adminStatus.LineHeight = 20;
      perm.Children.Add(_adminStatus);
      _adminBtn = Ui.Small(Ui.SubtleBtn("以管理员身份重新启动", delegate { OnAdminRestart(); }), 12.5, new Thickness(12, 6, 12, 6));
      _adminBtn.HorizontalAlignment = HorizontalAlignment.Left;
      _adminBtn.Margin = new Thickness(0, 10, 0, 0);
      perm.Children.Add(_adminBtn);
      Append(card45, perm);
      stack.Children.Add(card45);

      // 版本更新
      Border card46 = Card("版本更新", "当前版本 v" + UpdateChecker.CurrentVersion + " · 从 GitHub Releases 检查最新正式版，可打开发布页下载新版本或回退到历史版本。");
      StackPanel upd = new StackPanel();
      _updateStatus = Ui.Text("尚未检查更新。", 12.5, Theme.Text2);
      _updateStatus.TextWrapping = TextWrapping.Wrap; _updateStatus.TextTrimming = TextTrimming.None; _updateStatus.LineHeight = 20;
      upd.Children.Add(_updateStatus);
      StackPanel upBtns = new StackPanel(); upBtns.Orientation = Orientation.Horizontal; upBtns.Margin = new Thickness(0, 10, 0, 0);
      _updateBtn = Ui.Small(Ui.PrimaryBtn("检查更新", delegate { OnCheckUpdate(); }), 12.5, new Thickness(14, 7, 14, 7));
      upBtns.Children.Add(_updateBtn);
      _downloadBtn = Ui.Small(Ui.SubtleBtn("打开发布页", delegate { PlatformServices.OpenUrl(_latestUrl); }), 12.5, new Thickness(14, 7, 14, 7));
      _downloadBtn.Margin = new Thickness(10, 0, 0, 0);
      upBtns.Children.Add(_downloadBtn);
      upd.Children.Add(upBtns);
      _autoUpdateCheck = new CheckBox();
      _autoUpdateCheck.Content = "启动时自动检查更新（每 24 小时最多请求一次）";
      _autoUpdateCheck.IsChecked = Config.UpdateCheckOnStartup;
      _autoUpdateCheck.Foreground = Theme.Text2;
      _autoUpdateCheck.FontSize = 12;
      _autoUpdateCheck.Margin = new Thickness(0, 12, 0, 0);
      _autoUpdateCheck.Checked += delegate { Config.UpdateCheckOnStartup = true; Config.Save(); };
      _autoUpdateCheck.Unchecked += delegate { Config.UpdateCheckOnStartup = false; Config.Save(); };
      upd.Children.Add(_autoUpdateCheck);
      Append(card46, upd);
      stack.Children.Add(card46);

      // 关于
      Border card5 = Card("关于", "天工工作台 v" + UpdateChecker.CurrentVersion + " · 夜穹鎏金 —— 10 个原生工具（连点器、翻页、连发、防休眠、番茄钟、锁屏、宏录制器、屏幕取色器、鼠标防挂机、屏幕标尺）+ 内置 Q 语言解释器与脚本编辑器，支持界面配色 / 底纹 / 品牌字样 / 侧栏宽度的个性化定制。界面图标取自 GitHub 开源项目 Lucide（ISC License），标题采用 Noto Serif SC，正文采用微软雅黑 UI，数字采用 Cascadia Mono。项目代码以 MIT License 发布，第三方许可见仓库 THIRD-PARTY-NOTICES.txt。");
      Append(card5, new StackPanel());
      card5.Margin = new Thickness(0, 0, 0, 20);
      stack.Children.Add(card5);

      _body = new ScrollViewer();
      _body.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
      _body.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
      _body.Content = stack;
      _body.Padding = new Thickness(0, 0, 6, 0);
    }

    public string Title { get { return "设置"; } }
    public string Subtitle { get { return "外观、界面定制、快捷键、脚本引擎与数据目录。"; } }
    public FrameworkElement RightHeader { get { return null; } }
    public FrameworkElement Body { get { return _body; } }
    public void OnShow() { SyncTheme(); SyncStats(); SyncAdmin(); }

    void SyncAdmin() {
      if (_adminStatus == null) return;
      bool admin = PlatformServices.IsAdministrator();
      if (admin) {
        _adminStatus.Text = "当前权限：管理员模式。可操控管理员窗口，也可安装到受保护目录或使用 --all-users 部署。";
        _adminStatus.Foreground = Theme.Success;
        _adminBtn.Visibility = Visibility.Collapsed;
      } else {
        _adminStatus.Text = "当前权限：普通权限（推荐日常使用）。对管理员窗口发送键鼠输入或读取其界面时，Windows UIPI 会拦截，需切换到管理员模式。";
        _adminStatus.Foreground = Theme.Text2;
        _adminBtn.Visibility = Visibility.Visible;
      }
    }

    void OnAdminRestart() {
      if (PlatformServices.IsAdministrator()) return;
      // 统一走主窗口入口：先处理未保存的脚本与待落盘配置，再发起提权；失败时保留当前窗口并给出原因
      _win.RelaunchElevated();
    }

    void OnCheckUpdate() {
      if (_updateBtn == null || !_updateBtn.IsEnabled) return;
      _updateBtn.IsEnabled = false;
      _updateStatus.Text = "正在连接 GitHub 检查更新…";
      _updateStatus.Foreground = Theme.Text2;
      UpdateChecker.CheckAsync(delegate(UpdateInfo info) {
        try {
          _win.Dispatcher.BeginInvoke(new Action(delegate { ApplyUpdateInfo(info); _updateBtn.IsEnabled = true; }));
        } catch { }
      });
    }

    public void ApplyUpdateInfo(UpdateInfo info) {
      if (_updateStatus == null || info == null) return;
      if (!string.IsNullOrEmpty(info.HtmlUrl) && UpdateChecker.IsAllowedReleaseUrl(info.HtmlUrl)) _latestUrl = info.HtmlUrl;
      if (!string.IsNullOrEmpty(info.Error)) {
        _updateStatus.Text = info.Error;
        _updateStatus.Foreground = Theme.Warn;
        return;
      }
      if (info.IsNewer) {
        _updateStatus.Text = "发现新版本 " + info.Tag + "（当前 v" + info.CurrentVersion + "）。点击「打开发布页」下载新版安装包；如需回退，可在发布页选择历史版本安装包，升级/降级都会保留用户脚本。";
        _updateStatus.Foreground = Theme.Emphasis;
      } else {
        _updateStatus.Text = "当前已是最新正式版 v" + info.CurrentVersion + "（远端版本 " + (info.Tag.Length > 0 ? info.Tag : "—") + "）。";
        _updateStatus.Foreground = Theme.Success;
      }
    }

    public void SyncTheme() {
      if (_themeDark == null || _themeLight == null) return;
      _themeDark.BorderBrush = Theme.IsDark ? Theme.Accent : Theme.Border1;
      _themeLight.BorderBrush = !Theme.IsDark ? Theme.Accent : Theme.Border1;
      _themeDark.BorderThickness = new Thickness(Theme.IsDark ? 1.5 : 1);
      _themeLight.BorderThickness = new Thickness(!Theme.IsDark ? 1.5 : 1);
      _themeDark.Background = Theme.IsDark ? Theme.AccentSoft : Theme.Bg2;
      _themeLight.Background = !Theme.IsDark ? Theme.AccentSoft : Theme.Bg2;
      // 键盘焦点用更粗的强调描边，与“已选中”的细描边区分开
      if (_themeDark.IsKeyboardFocusWithin) { _themeDark.BorderBrush = Theme.Accent; _themeDark.BorderThickness = new Thickness(2.5); }
      if (_themeLight.IsKeyboardFocusWithin) { _themeLight.BorderBrush = Theme.Accent; _themeLight.BorderThickness = new Thickness(2.5); }
    }

    public void SyncStats() {
      if (_stats == null) return;
      int total = 0, enabled = 0;
      try {
        string dir = _win.ScriptDir;
        if (Directory.Exists(dir)) {
          foreach (string f in Directory.GetFiles(dir, "*.Q")) {
            total++;
            try { if (QScriptDoc.Load(f).Enabled) enabled++; } catch { }
          }
        }
      } catch { }
      _stats.Text = "· 内置 Q 语言解释器：就绪（" + QInterpreter.SupportedCommands.Length + " 类指令可用）\n" +
        "· 原生工具：" + Tools.All.Length + " 个（连点器 / 翻页 / 连发 / 防休眠 / 番茄钟 / 锁屏 / 宏录制 / 取色器 / 防挂机 / 标尺）\n" +
        "· 脚本库：" + total + " 个脚本" + (enabled > 0 ? "，其中 " + enabled + " 个已启用启动热键" : "") + (_win.UsingUserScriptDir ? "（当前用户脚本目录）" : "");
      _stats.Foreground = Theme.Text1;
    }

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
    static void Append(Border card, UIElement content) {
      StackPanel sp = (StackPanel)card.Child;
      sp.Children.Add(content);
    }
    static Border ThemeOption(string name, string desc, string glyph, RoutedEventHandler click) {
      Border b = new Border();
      b.CornerRadius = new CornerRadius(12); b.BorderThickness = new Thickness(1);
      b.Padding = new Thickness(15, 12, 15, 12); b.Cursor = Cursors.Hand;
      b.Background = Theme.Bg2; b.BorderBrush = Theme.Border1;
      // 选项卡片可 Tab 聚焦，Enter / 空格切换，并提供屏幕阅读器名称与说明
      b.Focusable = true;
      KeyboardNavigation.SetIsTabStop(b, true);
      AutomationProperties.SetName(b, name + "主题");
      AutomationProperties.SetHelpText(b, desc + "，按 Enter 或空格切换");
      StackPanel row = new StackPanel(); row.Orientation = Orientation.Horizontal;
      Border tile = Ui.Tile(glyph, Theme.Accent.Color, 34, 17);
      StackPanel tx = new StackPanel(); tx.Margin = new Thickness(11, 0, 0, 0); tx.VerticalAlignment = VerticalAlignment.Center;
      tx.Children.Add(Ui.Serif(name, 14.5, Theme.Text1, true));
      tx.Children.Add(Ui.Text(desc, 11, Theme.Text2));
      row.Children.Add(tile); row.Children.Add(tx);
      b.Child = row;
      b.MouseLeftButtonDown += delegate { click(b, null); };
      b.KeyDown += delegate(object s, KeyEventArgs e) {
        if (e.Key == Key.Enter || e.Key == Key.Space) { click(b, null); e.Handled = true; }
      };
      return b;
    }
    static FrameworkElement HotRow(string key, string text) {
      StackPanel sp = new StackPanel(); sp.Orientation = Orientation.Horizontal; sp.Margin = new Thickness(0, 0, 0, 8);
      Border cap = Ui.KeyCap(key); cap.MinWidth = 40;
      TextBlock t = Ui.Text(text, 12.5, Theme.Text1); t.Margin = new Thickness(10, 0, 0, 0); t.TextTrimming = TextTrimming.None;
      sp.Children.Add(cap); sp.Children.Add(t);
      return sp;
    }
  }
  #endregion
}