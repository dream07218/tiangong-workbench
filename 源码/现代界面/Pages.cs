using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace QmModern {
  public interface IPage {
    string Title { get; }
    string Subtitle { get; }
    FrameworkElement RightHeader { get; }
    FrameworkElement Body { get; }
    void OnShow();
  }

  #region 参数控件
  public static class ParamUi {
    /// <summary>滑块按步进吸附：方向键微调、拖拽、点击轨道都落在整数步进上，避免任意小数被取整后与配置不一致。</summary>
    public static void ConfigureSnap(Slider s, double step) {
      if (s == null) return;
      s.SmallChange = step; s.LargeChange = step; s.TickFrequency = step; s.IsSnapToTickEnabled = true;
    }

    public static StackPanel SliderRow(string label, double min, double max, double val, double step, Func<double, string> fmt, Action<double> onChange) {
      StackPanel sp = new StackPanel();
      sp.Margin = new Thickness(0, 0, 0, 8);
      Grid head = new Grid();
      head.ColumnDefinitions.Add(new ColumnDefinition());
      head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
      TextBlock lb = Ui.Text(label, 11.5, Theme.Text2);
      lb.TextTrimming = TextTrimming.None;
      TextBlock vb = Ui.Mono(fmt(val), 11.5, Theme.Emphasis, true);
      vb.TextTrimming = TextTrimming.None;
      Ui.Place(head, lb, 0, 0); Ui.Place(head, vb, 1, 0);
      Slider s = new Slider();
      s.Style = (Style)Application.Current.FindResource("SliderModern");
      s.Minimum = min; s.Maximum = max; s.Value = val;
      ConfigureSnap(s, step);
      AutomationProperties.SetName(s, label);
      AutomationProperties.SetHelpText(s, label + " 滑块，可用左右方向键微调");
      s.ValueChanged += delegate {
        vb.Text = fmt(s.Value);
        if (onChange != null) onChange(s.Value);
      };
      sp.Children.Add(head);
      sp.Children.Add(s);
      return sp;
    }

    public static StackPanel ChipsRow(string label, string[] opts, int selected, string group, Action<int> onSelect) {
      StackPanel sp = new StackPanel();
      sp.Margin = new Thickness(0, 0, 0, 6);
      TextBlock lb = Ui.Text(label, 11.5, Theme.Text2);
      lb.Margin = new Thickness(0, 0, 0, 6);
      lb.TextTrimming = TextTrimming.None;
      sp.Children.Add(lb);
      WrapPanel wp = new WrapPanel();
      for (int i = 0; i < opts.Length; i++) {
        int idx = i;
        RadioButton rb = new RadioButton();
        rb.Style = (Style)Application.Current.FindResource("Chip");
        rb.Content = opts[i];
        rb.GroupName = group;
        rb.IsChecked = (i == selected);
        AutomationProperties.SetName(rb, label + "：" + opts[i]);
        rb.Checked += delegate { if (onSelect != null) onSelect(idx); };
        wp.Children.Add(rb);
      }
      sp.Children.Add(wp);
      return sp;
    }
  }
  #endregion

  #region 工具卡片
  public class ToolCard : Border {
    public string ToolId;
    MainWindow _win;
    Tools.Def _def;
    ToggleButton _sw;
    Button _actionBtn;
    TextBlock _status;
    Ellipse _dot;
    StackPanel _params;
    bool _sync;
    bool _hover;

    public ToolCard(MainWindow win, Tools.Def def) {
      _win = win; _def = def; ToolId = def.Id;
      CornerRadius = new CornerRadius(14);
      BorderThickness = new Thickness(1);
      Background = Theme.Bg1;
      BorderBrush = Theme.Border1;
      Padding = new Thickness(18, 16, 18, 14);

      Grid g = new Grid();
      g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
      g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
      g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
      g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
      g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
      g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

      // 第 0 行：编号 + 图标 + 开关
      Grid top = new Grid();
      top.ColumnDefinitions.Add(new ColumnDefinition());
      top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
      int toolIdx = 1;
      for (int i = 0; i < Tools.All.Length; i++) if (Tools.All[i].Id == def.Id) toolIdx = i + 1;
      StackPanel tl = new StackPanel(); tl.Orientation = Orientation.Horizontal;
      Border tile = Ui.Tile(def.Glyph, def.Accent, 42, 20);
      StackPanel tmeta = new StackPanel(); tmeta.VerticalAlignment = VerticalAlignment.Center; tmeta.Margin = new Thickness(11, 0, 0, 0);
      TextBlock tno = Ui.Mono("NO." + toolIdx.ToString("00"), 10, Theme.Emphasis, true); tno.TextTrimming = TextTrimming.None;
      TextBlock tcode = Ui.Mono(def.Id.ToUpperInvariant(), 9.5, Theme.Text3, false); tcode.Margin = new Thickness(0, 2, 0, 0); tcode.TextTrimming = TextTrimming.None;
      tmeta.Children.Add(tno); tmeta.Children.Add(tcode);
      tl.Children.Add(tile); tl.Children.Add(tmeta);
      Ui.Place(top, tl, 0, 0);

      if (def.Id == "lock" || def.Id == "picker" || def.Id == "recorder" || def.Id == "ruler") {
        string actLabel = def.Id == "lock" ? "立即锁屏" : def.Id == "picker" ? "开始拾取" : def.Id == "ruler" ? "开始测量" : "开始录制";
        _actionBtn = Ui.Small(Ui.PrimaryBtn(actLabel, delegate { _win.StartTool(ToolId); }), 12.5, new Thickness(13, 5, 13, 5));
        _actionBtn.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetName(_actionBtn, def.Name + "：" + actLabel);
        Ui.Place(top, _actionBtn, 1, 0);
      } else {
        _sw = new ToggleButton();
        _sw.Style = (Style)Application.Current.FindResource("Switch");
        _sw.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetName(_sw, def.Name + " 开关");
        AutomationProperties.SetHelpText(_sw, "切换 " + def.Name + " 运行状态");
        _sw.Click += delegate {
          if (_sync) return;
          if (_sw.IsChecked == true) _win.StartTool(ToolId);
          else _win.StopAllTools();
        };
        Ui.Place(top, _sw, 1, 0);
        // 常规工具卡片本身也可 Tab 聚焦，Enter/Space 选中（不直接启动），方便纯键盘操作
        Focusable = true;
        KeyboardNavigation.SetIsTabStop(this, true);
        AutomationProperties.SetName(this, "选择工具：" + def.Name);
        KeyDown += delegate (object s, KeyEventArgs e) {
          if (ReferenceEquals(e.OriginalSource, this) && (e.Key == Key.Enter || e.Key == Key.Space)) { _win.SelectTool(ToolId); e.Handled = true; }
        };
        GotKeyboardFocus += delegate { Sync(); };
        LostKeyboardFocus += delegate { Sync(); };
      }

      // 第 1 行：标题
      TextBlock title = Ui.Serif(def.Name, 18, Theme.Text1, true);
      title.Margin = new Thickness(0, 13, 0, 0);
      title.TextTrimming = TextTrimming.None;

      // 第 2 行：描述
      TextBlock desc = Ui.Text(def.Desc, 12, Theme.Text2);
      desc.TextWrapping = TextWrapping.Wrap;
      desc.TextTrimming = TextTrimming.None;
      desc.LineHeight = 19;
      desc.Margin = new Thickness(0, 5, 0, 0);
      desc.Height = 38;

      // 第 3 行：参数
      _params = new StackPanel();
      _params.Margin = new Thickness(0, 10, 0, 0);
      BuildParams();

      // 第 5 行：状态（顶部细线分隔）
      StackPanel st = new StackPanel();
      st.Orientation = Orientation.Horizontal;
      _dot = Ui.Dot(Ui.Alpha(Theme.Text2.Color, 0.5), 7);
      _status = Ui.Text("空闲", 11.5, Theme.Text2);
      _status.Margin = new Thickness(7, 0, 0, 0);
      _status.TextTrimming = TextTrimming.None;
      st.Children.Add(_dot); st.Children.Add(_status);
      Border stWrap = new Border();
      stWrap.BorderBrush = Theme.Border1;
      stWrap.BorderThickness = new Thickness(0, 1, 0, 0);
      stWrap.Padding = new Thickness(0, 8, 0, 0);
      stWrap.Margin = new Thickness(0, 8, 0, 0);
      stWrap.Child = st;

      Ui.Place(g, top, 0, 0);
      Ui.Place(g, title, 0, 1);
      Ui.Place(g, desc, 0, 2);
      Ui.Place(g, _params, 0, 3);
      Ui.Place(g, stWrap, 0, 5);
      Child = g;

      MouseEnter += delegate { _hover = true; Sync(); };
      MouseLeave += delegate { _hover = false; Sync(); };
      MouseDown += delegate { _win.SelectTool(ToolId); };
    }

    void BuildParams() {
      switch (ToolId) {
        case "clicker": {
          int[] btnVals = new int[] { 0, 1 };
          _params.Children.Add(ParamUi.ChipsRow("鼠标按键", new string[] { "左键", "右键" }, Config.ClickerBtn, "g_clicker_btn", delegate (int i) {
            Config.ClickerBtn = btnVals[i]; Config.Save();
          }));
          _params.Children.Add(ParamUi.SliderRow("点击间隔", 10, 500, Config.ClickerMs, 5, delegate (double v) {
            int ms = (int)v; return ms + " ms · " + (1000 / Math.Max(1, ms)) + " 次/秒";
          }, delegate (double v) { Config.ClickerMs = (int)v; Config.SaveDebounced(); }));
          break;
        }
        case "pager": {
          int[] keys = new int[] { 0x22, 0x21, 0x28, 0x20 };
          int sel = 0; for (int i = 0; i < keys.Length; i++) if (keys[i] == Config.PagerKey) sel = i;
          _params.Children.Add(ParamUi.ChipsRow("翻页按键", new string[] { "PageDown", "PageUp", "↓", "空格" }, sel, "g_pager_key", delegate (int i) {
            Config.PagerKey = keys[i]; Config.Save();
          }));
          _params.Children.Add(ParamUi.SliderRow("翻页间隔", 1, 30, Config.PagerSec, 1, delegate (double v) {
            return "每 " + (int)v + " 秒翻一页";
          }, delegate (double v) { Config.PagerSec = (int)v; Config.SaveDebounced(); }));
          break;
        }
        case "repeat": {
          int[] keys = new int[] { 70, 69, 81, 82, 67, 32 };
          string[] names = new string[] { "F", "E", "Q", "R", "C", "空格" };
          int sel = 0; for (int i = 0; i < keys.Length; i++) if (keys[i] == Config.RepeatKey) sel = i;
          _params.Children.Add(ParamUi.ChipsRow("目标按键", names, sel, "g_repeat_key", delegate (int i) {
            Config.RepeatKey = keys[i]; Config.Save();
          }));
          _params.Children.Add(ParamUi.SliderRow("连发间隔", 10, 200, Config.RepeatMs, 5, delegate (double v) {
            return "每 " + (int)v + " ms";
          }, delegate (double v) { Config.RepeatMs = (int)v; Config.SaveDebounced(); }));
          break;
        }
        case "nosleep": {
          TextBlock t = Ui.Text("无需设置。启动后屏幕保持常亮，按 F9 或关掉开关即恢复系统电源计划。", 12, Theme.Text2);
          t.TextWrapping = TextWrapping.Wrap; t.TextTrimming = TextTrimming.None; t.LineHeight = 18;
          _params.Children.Add(t);
          break;
        }
        case "pomodoro": {
          _params.Children.Add(ParamUi.SliderRow("专注时长", 5, 120, Config.PomoWork, 5, delegate (double v) {
            return (int)v + " 分钟";
          }, delegate (double v) { Config.PomoWork = (int)v; Config.SaveDebounced(); }));
          _params.Children.Add(ParamUi.SliderRow("休息时长", 1, 30, Config.PomoBreak, 1, delegate (double v) {
            return (int)v + " 分钟";
          }, delegate (double v) { Config.PomoBreak = (int)v; Config.SaveDebounced(); }));
          break;
        }
        case "lock": {
          TextBlock t = Ui.Text("点击「立即锁屏」后有 3 秒倒计时，期间可按 F9 取消；锁定后需输入密码重新登录。", 12, Theme.Text2);
          t.TextWrapping = TextWrapping.Wrap; t.TextTrimming = TextTrimming.None; t.LineHeight = 18;
          _params.Children.Add(t);
          break;
        }
        case "recorder": {
          TextBlock t = Ui.Text("点击「开始录制」后记录鼠标左/右键点击与键盘按键（不记录中键、滚轮与鼠标移动）；按 F9 结束并自动生成脚本、打开编辑器。F8 / F9 / F12 不会录进去。", 12, Theme.Text2);
          t.TextWrapping = TextWrapping.Wrap; t.TextTrimming = TextTrimming.None; t.LineHeight = 18;
          _params.Children.Add(t);
          break;
        }
        case "picker": {
          TextBlock t = Ui.Text("点击「开始拾取」进入全屏取色：左键复制坐标「x, y」，右键复制颜色「#RRGGBB」，Esc 取消。", 12, Theme.Text2);
          t.TextWrapping = TextWrapping.Wrap; t.TextTrimming = TextTrimming.None; t.LineHeight = 18;
          _params.Children.Add(t);
          break;
        }
        case "jiggle": {
          _params.Children.Add(ParamUi.SliderRow("挪动间隔", 10, 300, Config.JiggleSec, 5, delegate (double v) {
            return "每 " + (int)v + " 秒轻挪一次";
          }, delegate (double v) { Config.JiggleSec = (int)v; Config.SaveDebounced(); }));
          TextBlock tj = Ui.Text("只移动 1 像素再复位，不点击、不输入；检测到正在按鼠标键时会自动跳过。", 11.5, Theme.Text3);
          tj.TextWrapping = TextWrapping.Wrap; tj.TextTrimming = TextTrimming.None; tj.LineHeight = 17;
          _params.Children.Add(tj);
          break;
        }
        case "ruler": {
          TextBlock t = Ui.Text("点击「开始测量」进入全屏标尺：按住左键拖拽框选区域，实时显示宽 × 高像素；右键复制尺寸，Esc 取消。", 12, Theme.Text2);
          t.TextWrapping = TextWrapping.Wrap; t.TextTrimming = TextTrimming.None; t.LineHeight = 18;
          _params.Children.Add(t);
          break;
        }
      }
    }

    public void Sync() {
      bool active = Engine.ActiveId == ToolId;
      _sync = true;
      if (_sw != null) _sw.IsChecked = active;
      _sync = false;
      if (_params != null) _params.IsEnabled = !active;
      if (_actionBtn != null) {
        _actionBtn.IsEnabled = !active;
        if (ToolId == "lock") _actionBtn.Content = active ? "请稍候…" : "立即锁屏";
        else if (ToolId == "picker") _actionBtn.Content = active ? "拾取中…" : "开始拾取";
        else if (ToolId == "ruler") _actionBtn.Content = active ? "测量中…" : "开始测量";
        else _actionBtn.Content = active ? "录制中 · F9 停止" : "开始录制";
      }
      _status.Text = Engine.StatusText(ToolId);
      Color dotColor = active ? (Theme.IsHighContrast ? Theme.Emphasis.Color : _def.Accent) : Theme.Text2.Color;
      _dot.Fill = active ? new SolidColorBrush(dotColor) : Ui.Alpha(Theme.Text2.Color, 0.45);
      _status.Foreground = active ? Theme.Text1 : Theme.Text2;
      _status.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;

      bool sel = _win.SelectedTool == ToolId;
      Effect = null;
      if (active) {
        Background = Theme.IsHighContrast ? Theme.Bg1 : Ui.Alpha(Theme.Accent.Color, 0.10);
        BorderBrush = Theme.Accent;
        BorderThickness = new Thickness(1.5);
        if (!Theme.IsHighContrast) Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 2, Direction = 270, Opacity = 0.32, Color = Colors.Black };
      } else if (sel) {
        Background = Theme.Bg1;
        BorderBrush = Theme.Accent;
        BorderThickness = new Thickness(1);
        if (!Theme.IsHighContrast) Effect = new DropShadowEffect { BlurRadius = 20, ShadowDepth = 2, Direction = 270, Opacity = 0.24, Color = Colors.Black };
      } else if (IsKeyboardFocusWithin) {
        Background = Theme.Bg1;
        BorderBrush = Theme.Accent;
        BorderThickness = new Thickness(1.5);
      } else if (_hover) {
        Background = Theme.Bg1;
        BorderBrush = Theme.Border2;
        BorderThickness = new Thickness(1);
      } else {
        Background = Theme.Bg1;
        BorderBrush = Theme.Border1;
        BorderThickness = new Thickness(1);
      }
    }
  }

  public class ToolsPage : IPage {
    public ToolCard[] Cards;
    TextBlock _selName;
    ScrollViewer _body;

    public ToolsPage(MainWindow win) {
      StackPanel hint = new StackPanel();
      hint.Orientation = Orientation.Horizontal; hint.VerticalAlignment = VerticalAlignment.Center;
      hint.Children.Add(Ui.KeyCap("F8"));
      TextBlock a = Ui.Text("启动 / 停止", 12, Theme.Text2); a.Margin = new Thickness(6, 0, 6, 0); a.TextTrimming = TextTrimming.None;
      _selName = Ui.Text("", 12.5, Theme.Emphasis, false, true); _selName.TextTrimming = TextTrimming.None;
      TextBlock b = Ui.Text("　·　", 12, Theme.Text3); b.TextTrimming = TextTrimming.None;
      hint.Children.Add(a); hint.Children.Add(_selName); hint.Children.Add(b);
      hint.Children.Add(Ui.KeyCap("F9"));
      TextBlock c = Ui.Text("停止全部", 12, Theme.Text2); c.Margin = new Thickness(6, 0, 0, 0); c.TextTrimming = TextTrimming.None;
      hint.Children.Add(c);
      _right = hint;

      Grid g = new Grid();
      for (int i = 0; i < 3; i++) g.ColumnDefinitions.Add(new ColumnDefinition());
      int rows = (Tools.All.Length + 2) / 3;
      for (int r = 0; r < rows; r++) g.RowDefinitions.Add(new RowDefinition { MinHeight = 250 });

      Cards = new ToolCard[Tools.All.Length];
      for (int i = 0; i < Tools.All.Length; i++) {
        int col = i % 3, row = i / 3;
        ToolCard card = new ToolCard(win, Tools.All[i]);
        card.Margin = new Thickness(0, 0, col < 2 ? 14 : 0, row < rows - 1 ? 14 : 0);
        Cards[i] = card;
        Ui.Place(g, card, col, row);
      }
      _body = new ScrollViewer();
      _body.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
      _body.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
      _body.Content = g;
      _body.Padding = new Thickness(0, 0, 4, 0);
    }

    FrameworkElement _right;
    public string Title { get { return "工具中心"; } }
    public string Subtitle { get { return Tools.All.Length + " 个原生工具，点一下开关即用；F8 启停当前工具，F9 全部停止。"; } }
    public FrameworkElement RightHeader { get { return _right; } }
    public FrameworkElement Body { get { return _body; } }
    public void OnShow() { }
    public void SyncAll() { foreach (ToolCard c in Cards) c.Sync(); }
    public void SetSelected(string id) {
      Tools.Def d = Tools.Get(id);
      _selName.Text = d == null ? "—" : d.Name;
      SyncAll();
    }
  }
  #endregion

}
