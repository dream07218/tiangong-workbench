using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;

namespace QmModern {

  /// <summary>现代风格的轻量下拉框（ComboBox 模板 + 选项样式）。</summary>
  public static class ComboUi {
    const string BoxTemplate = @"
<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ComboBox'>
  <Grid>
    <ToggleButton Focusable='False' ClickMode='Press' IsChecked='{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}'>
      <ToggleButton.Template>
        <ControlTemplate TargetType='ToggleButton'>
          <Border x:Name='bd' Background='{DynamicResource Bg2}' BorderBrush='{DynamicResource Border1}' BorderThickness='1' CornerRadius='8' Padding='10,6'>
            <Grid>
              <ContentPresenter Content='{TemplateBinding Content}' HorizontalAlignment='Left' VerticalAlignment='Center' Margin='0,0,18,0'/>
              <Path Data='M6,9 L12,15 L18,9' Stroke='{DynamicResource Text3}' StrokeThickness='1.8' StrokeStartLineCap='Round' StrokeEndLineCap='Round' Width='9' Height='9' Stretch='Uniform' HorizontalAlignment='Right' VerticalAlignment='Center' Margin='0,0,10,0'/>
            </Grid>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='bd' Property='BorderBrush' Value='{DynamicResource Border2}'/></Trigger>
            <Trigger Property='IsChecked' Value='True'><Setter TargetName='bd' Property='BorderBrush' Value='{DynamicResource Accent}'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </ToggleButton.Template>
    </ToggleButton>
    <ContentPresenter Content='{TemplateBinding SelectionBoxItem}' ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}' IsHitTestVisible='False' Margin='11,7,28,7' VerticalAlignment='Center'/>
    <Border x:Name='focusRing' BorderBrush='Transparent' BorderThickness='1.5' CornerRadius='8' Margin='-0.5' IsHitTestVisible='False'/>
    <Popup x:Name='PART_Popup' IsOpen='{TemplateBinding IsDropDownOpen}' AllowsTransparency='True' Placement='Bottom' VerticalOffset='4' Focusable='False' PopupAnimation='Slide'>
      <Border Background='{DynamicResource Bg1}' BorderBrush='{DynamicResource Border2}' BorderThickness='1' CornerRadius='10' Padding='4' MinWidth='{Binding ActualWidth, RelativeSource={RelativeSource TemplatedParent}}' MaxHeight='280'>
        <ScrollViewer VerticalScrollBarVisibility='Auto'>
          <ItemsPresenter/>
        </ScrollViewer>
      </Border>
    </Popup>
  </Grid>
  <ControlTemplate.Triggers>
    <Trigger Property='IsKeyboardFocusWithin' Value='True'>
      <Setter TargetName='focusRing' Property='BorderBrush' Value='{DynamicResource Accent}'/>
    </Trigger>
  </ControlTemplate.Triggers>
</ControlTemplate>";

    const string ItemStyle = @"
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ComboBoxItem'>
  <Setter Property='Foreground' Value='{DynamicResource Text1}'/>
  <Setter Property='FontSize' Value='12.5'/>
  <Setter Property='Cursor' Value='Hand'/>
  <Setter Property='Template'>
    <Setter.Value>
      <ControlTemplate TargetType='ComboBoxItem'>
        <Border x:Name='bd' Background='Transparent' BorderBrush='Transparent' BorderThickness='1' CornerRadius='6' Padding='9,6'>
          <ContentPresenter/>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='bd' Property='Background' Value='{DynamicResource Hover}'/></Trigger>
          <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='bd' Property='BorderBrush' Value='{DynamicResource Accent}'/></Trigger>
          <Trigger Property='IsSelected' Value='True'>
            <Setter TargetName='bd' Property='Background' Value='{DynamicResource AccentSoft}'/>
            <Setter Property='Foreground' Value='{DynamicResource Emphasis}'/>
            <Setter Property='FontWeight' Value='SemiBold'/>
          </Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>";

    static ControlTemplate _tpl;
    static Style _itemStyle;

    public static ComboBox Make(string[] items, int selected, Action<int> onChange) {
      if (_tpl == null) {
        _tpl = (ControlTemplate)XamlReader.Parse(BoxTemplate);
        _itemStyle = (Style)XamlReader.Parse(ItemStyle);
      }
      ComboBox cb = new ComboBox();
      cb.Template = _tpl;
      cb.ItemContainerStyle = _itemStyle;
      cb.Foreground = Theme.Text1;
      cb.FontSize = 12.5;
      cb.Focusable = true;
      cb.MaxDropDownHeight = 280;
      cb.ItemsSource = items;
      cb.SelectedIndex = selected;
      AutomationProperties.SetName(cb, "选项");
      AutomationProperties.SetHelpText(cb, "按 Alt+向下方向键展开，方向键选择，Enter 确认");
      if (onChange != null) cb.SelectionChanged += delegate (object s, SelectionChangedEventArgs e) { onChange(cb.SelectedIndex); };
      return cb;
    }
  }

  public class EditorPage : IPage {
    MainWindow _win;
    QScriptDoc _doc;
    string _path = "", _name = "";
    bool _dirty, _loading;
    Grid _root;
    TextBox _descBox, _code, _gutter, _repeatBox;
    ComboBox _beginCombo, _stopCombo, _loopCombo;
    ToggleButton _enableSw;
    StackPanel _varsPanel;
    TextBlock _dirtyText, _statusText, _varCountText, _codeHint, _hotkeyHint;
    Button _runBtn;
    ScrollViewer _leftScroll, _gutterSv;
    Grid _repeatRow;
    int _gutterLines = -1;
    string _lastResultSig = "";
    string _hotkeyLoadNotice = "";

    // 启动热键下拉排除被全局快捷键占用的 F8（启停当前工具）与 F9（全部停止），只保留 F1–F7、F10–F12
    static readonly int[] HotVks = new int[] { 0, 112, 113, 114, 115, 116, 117, 118, 121, 122, 123 };
    static readonly string[] HotItems = BuildHotItems();
    static string[] BuildHotItems() {
      List<string> l = new List<string>();
      foreach (int vk in HotVks) l.Add(vk == 0 ? "无" : "F" + (vk - 111));
      return l.ToArray();
    }
    internal static bool IsAllowedHotkeyVk(int vk) { return Array.IndexOf(HotVks, vk) >= 0; }
    static int VkToIndex(int vk) { int i = Array.IndexOf(HotVks, vk); return i >= 0 ? i : 0; }
    static int IndexToVk(int idx) { return idx >= 0 && idx < HotVks.Length ? HotVks[idx] : 0; }

    public EditorPage(MainWindow win) {
      _win = win;
      _root = new Grid();
      _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
      _root.RowDefinitions.Add(new RowDefinition());
      _root.PreviewKeyDown += delegate (object s, KeyEventArgs e) {
        if (e.Key == Key.S && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control) {
          Save();
          e.Handled = true;
        }
      };
      BuildUi();
    }

    #region IPage
    public string Title { get { return _name.Length > 0 ? _name : "编辑脚本"; } }
    public string Subtitle {
      get {
        int n = _doc == null ? 0 : _doc.Vars.Count;
        return _path + (n > 0 ? " · " + n + " 个 UserVar 参数" : "") + " · Q 语言";
      }
    }
    public FrameworkElement RightHeader { get { return null; } }
    public bool IsDirty { get { return _dirty; } }
    public FrameworkElement Body { get { return _root; } }
    public void OnShow() { }
    #endregion

    #region 界面构建
    static Border Card(string title, out StackPanel body) {
      Border b = new Border();
      b.Background = Theme.Bg1; b.BorderBrush = Theme.Border1; b.BorderThickness = new Thickness(1);
      b.CornerRadius = new CornerRadius(14); b.Padding = new Thickness(17, 15, 17, 15);
      b.Margin = new Thickness(0, 0, 0, 12);
      StackPanel sp = new StackPanel();
      TextBlock t = Ui.Serif(title, 14.5, Theme.Text1, true);
      t.Margin = new Thickness(0, 0, 0, 10);
      t.TextTrimming = TextTrimming.None;
      sp.Children.Add(t);
      b.Child = sp;
      body = sp;
      return b;
    }

    static TextBlock FieldLabel(string s) {
      TextBlock t = Ui.Text(s, 11.5, Theme.Text2);
      t.Margin = new Thickness(0, 0, 0, 4);
      t.TextTrimming = TextTrimming.None;
      return t;
    }

    void BuildUi() {
      // ---- 顶部工具条 ----
      Grid bar = new Grid();
      bar.Margin = new Thickness(0, 0, 0, 12);
      bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
      bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
      bar.ColumnDefinitions.Add(new ColumnDefinition());
      bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
      bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
      bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

      Button back = Ui.Small(Ui.SubtleBtn("← 脚本库", delegate { _win.EditorBack(); }), 12.5, new Thickness(12, 6, 12, 6));
      back.VerticalAlignment = VerticalAlignment.Center;
      AutomationProperties.SetName(back, "返回脚本库");
      _dirtyText = Ui.Text("", 12, Theme.Text3);
      _dirtyText.Margin = new Thickness(12, 0, 0, 0);
      _dirtyText.VerticalAlignment = VerticalAlignment.Center;
      _dirtyText.TextTrimming = TextTrimming.None;

      _statusText = Ui.Text("", 12, Theme.Text2);
      _statusText.VerticalAlignment = VerticalAlignment.Center;
      _statusText.HorizontalAlignment = HorizontalAlignment.Right;
      _statusText.Margin = new Thickness(12, 0, 14, 0);
      _statusText.TextTrimming = TextTrimming.CharacterEllipsis;

      Button del = Ui.Small(Ui.SubtleBtn("删除", delegate { DeleteScript(); }), 12.5, new Thickness(14, 6, 14, 6));
      del.Margin = new Thickness(8, 0, 0, 0); del.VerticalAlignment = VerticalAlignment.Center;
      AutomationProperties.SetName(del, "删除脚本");
      Button save = Ui.Small(Ui.SubtleBtn("保存", delegate { Save(); }), 12.5, new Thickness(16, 6, 16, 6));
      save.Margin = new Thickness(8, 0, 0, 0); save.VerticalAlignment = VerticalAlignment.Center;
      save.ToolTip = "Ctrl + S";
      AutomationProperties.SetName(save, "保存脚本");
      _runBtn = Ui.Small(Ui.PrimaryBtn("运行", delegate { ToggleRun(); }), 12.5, new Thickness(18, 6, 18, 6));
      _runBtn.Margin = new Thickness(8, 0, 0, 0); _runBtn.VerticalAlignment = VerticalAlignment.Center;
      AutomationProperties.SetName(_runBtn, "运行脚本");

      Ui.Place(bar, back, 0, 0); Ui.Place(bar, _dirtyText, 1, 0);
      Ui.PlaceSpan(bar, _statusText, 2, 1, 0, 1);
      Ui.Place(bar, del, 3, 0); Ui.Place(bar, save, 4, 0); Ui.Place(bar, _runBtn, 5, 0);
      Ui.Place(_root, bar, 0, 0);

      // ---- 主体 ----
      Grid main = new Grid();
      main.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) });
      main.ColumnDefinitions.Add(new ColumnDefinition());
      Ui.Place(_root, main, 0, 1);

      // 左栏
      StackPanel left = new StackPanel();
      left.Margin = new Thickness(0, 0, 0, 12);

      // 基本信息
      StackPanel info;
      Border cardInfo = Card("基本信息", out info);
      info.Children.Add(FieldLabel("描述"));
      _descBox = new TextBox();
      _descBox.Style = (Style)Application.Current.FindResource("Input");
      _descBox.Margin = new Thickness(0, 0, 0, 10);
      AutomationProperties.SetName(_descBox, "脚本描述");
      _descBox.TextChanged += delegate { MarkDirty(); };
      info.Children.Add(_descBox);

      Grid hk = new Grid();
      hk.ColumnDefinitions.Add(new ColumnDefinition()); hk.ColumnDefinitions.Add(new ColumnDefinition());
      StackPanel c1 = new StackPanel(); c1.Margin = new Thickness(0, 0, 6, 0);
      c1.Children.Add(FieldLabel("启动热键"));
      _beginCombo = ComboUi.Make(HotItems, 0, delegate (int i) { if (!_loading) _hotkeyLoadNotice = ""; MarkDirty(); UpdateHotkeyHint(); });
      AutomationProperties.SetName(_beginCombo, "启动热键");
      c1.Children.Add(_beginCombo);
      StackPanel c2 = new StackPanel(); c2.Margin = new Thickness(6, 0, 0, 0);
      c2.Children.Add(FieldLabel("停止热键"));
      _stopCombo = ComboUi.Make(HotItems, 0, delegate (int i) { MarkDirty(); });
      AutomationProperties.SetName(_stopCombo, "停止热键");
      c2.Children.Add(_stopCombo);
      Ui.Place(hk, c1, 0, 0); Ui.Place(hk, c2, 1, 0);
      info.Children.Add(hk);
      _hotkeyHint = Ui.Text("F8（启停当前工具）与 F9（全部停止）为全局快捷键，不在脚本热键列表中。", 11, Theme.Text3);
      _hotkeyHint.TextWrapping = TextWrapping.Wrap; _hotkeyHint.TextTrimming = TextTrimming.None; _hotkeyHint.LineHeight = 16;
      _hotkeyHint.Margin = new Thickness(0, 6, 0, 0);
      AutomationProperties.SetName(_hotkeyHint, "启动热键提示");
      info.Children.Add(_hotkeyHint);

      Grid enRow = new Grid();
      enRow.Margin = new Thickness(0, 12, 0, 10);
      enRow.ColumnDefinitions.Add(new ColumnDefinition()); enRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
      StackPanel enTx = new StackPanel(); enTx.VerticalAlignment = VerticalAlignment.Center;
      TextBlock enLb = Ui.Text("启用启动热键", 12.5, Theme.Text1); enLb.TextTrimming = TextTrimming.None;
      TextBlock enSub = Ui.Text("全局生效，按下即运行本脚本", 11, Theme.Text3); enSub.TextTrimming = TextTrimming.None; enSub.Margin = new Thickness(0, 2, 0, 0);
      enTx.Children.Add(enLb); enTx.Children.Add(enSub);
      _enableSw = new ToggleButton();
      _enableSw.Style = (Style)Application.Current.FindResource("Switch");
      _enableSw.VerticalAlignment = VerticalAlignment.Center;
      AutomationProperties.SetName(_enableSw, "启用启动热键");
      AutomationProperties.SetHelpText(_enableSw, "全局生效，按下启动热键即运行本脚本");
      _enableSw.Click += delegate { if (!_loading && _enableSw.IsChecked != true) _hotkeyLoadNotice = ""; MarkDirty(); UpdateHotkeyHint(); };
      Ui.Place(enRow, enTx, 0, 0); Ui.Place(enRow, _enableSw, 1, 0);
      info.Children.Add(enRow);

      Grid lp = new Grid();
      lp.ColumnDefinitions.Add(new ColumnDefinition()); lp.ColumnDefinitions.Add(new ColumnDefinition());
      StackPanel lp1 = new StackPanel(); lp1.Margin = new Thickness(0, 0, 6, 0);
      lp1.Children.Add(FieldLabel("重复方式"));
      _loopCombo = ComboUi.Make(new string[] { "按次数执行", "一直循环" }, 0, delegate (int i) { UpdateLoopUi(); MarkDirty(); });
      AutomationProperties.SetName(_loopCombo, "重复方式");
      lp1.Children.Add(_loopCombo);
      StackPanel lp2 = new StackPanel(); lp2.Margin = new Thickness(6, 0, 0, 0);
      TextBlock rl = FieldLabel("重复次数");
      _repeatBox = new TextBox();
      _repeatBox.Style = (Style)Application.Current.FindResource("Input");
      AutomationProperties.SetName(_repeatBox, "重复次数");
      _repeatBox.TextChanged += delegate { MarkDirty(); };
      lp2.Children.Add(rl); lp2.Children.Add(_repeatBox);
      _repeatRow = new Grid(); _repeatRow.Children.Add(lp2);
      Ui.Place(lp, lp1, 0, 0); Ui.Place(lp, _repeatRow, 1, 0);
      info.Children.Add(lp);
      left.Children.Add(cardInfo);

      // 参数
      StackPanel vars;
      Border cardVars = Card("脚本参数 UserVar", out vars);
      _varCountText = Ui.Text("", 11.5, Theme.Text3);
      _varCountText.TextWrapping = TextWrapping.Wrap; _varCountText.TextTrimming = TextTrimming.None;
      _varCountText.Margin = new Thickness(0, -4, 0, 10);
      vars.Children.Add(_varCountText);
      _varsPanel = new StackPanel();
      vars.Children.Add(_varsPanel);
      left.Children.Add(cardVars);

      // 说明
      StackPanel tips;
      Border cardTips = Card("Q 语言小贴士", out tips);
      string tip = "· UserVar 参数会出现在上方，修改即写回代码里的 UserVar 行\n" +
                   "· 支持 If / For / Do…Loop / While / Select Case / Sub\n" +
                   "· 内置指令：Delay、KeyPress/KeyDown/KeyUp、SayString、\n" +
                   "  LeftClick/RightClick、MoveTo/MoveR、MessageBox、InputBox、\n" +
                   "  WaitKey、RunApp、CreateObject(\"WScript.Shell\") 等\n" +
                   "· 点击「运行」用内置 Q 解释器试跑；Ctrl+S 保存";
      TextBlock tp = Ui.Text(tip, 11.5, Theme.Text3);
      tp.TextWrapping = TextWrapping.Wrap; tp.TextTrimming = TextTrimming.None; tp.LineHeight = 19;
      tips.Children.Add(tp);
      left.Children.Add(cardTips);

      _leftScroll = new ScrollViewer();
      _leftScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
      _leftScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
      _leftScroll.Content = left;
      _leftScroll.Padding = new Thickness(0, 0, 8, 0);
      Ui.Place(main, _leftScroll, 0, 0);

      // 右栏：代码编辑器
      Border codeCard = new Border();
      codeCard.Background = Theme.Bg1; codeCard.BorderBrush = Theme.Border1; codeCard.BorderThickness = new Thickness(1);
      codeCard.CornerRadius = new CornerRadius(14);
      Grid cg = new Grid();
      cg.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
      cg.RowDefinitions.Add(new RowDefinition());
      cg.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

      Grid chead = new Grid();
      chead.Margin = new Thickness(16, 12, 14, 8);
      chead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
      chead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
      chead.ColumnDefinitions.Add(new ColumnDefinition());
      Border p1 = Ui.Pill("CODE / Q", Theme.Emphasis, Theme.AccentSoft);
      TextBlock seg = Ui.Mono("[Script]", 11, Theme.Text3, false);
      seg.Margin = new Thickness(10, 0, 0, 0); seg.VerticalAlignment = VerticalAlignment.Center; seg.TextTrimming = TextTrimming.None;
      _codeHint = Ui.Mono("Ctrl+S 保存 · Tab 缩进", 10.5, Theme.Text3, false);
      _codeHint.HorizontalAlignment = HorizontalAlignment.Right; _codeHint.VerticalAlignment = VerticalAlignment.Center;
      Ui.Place(chead, p1, 0, 0); Ui.Place(chead, seg, 1, 0); Ui.Place(chead, _codeHint, 2, 0);
      Ui.Place(cg, chead, 0, 0);

      Grid codeGrid = new Grid();
      codeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
      codeGrid.ColumnDefinitions.Add(new ColumnDefinition());

      _gutter = new TextBox();
      _gutter.IsReadOnly = true; _gutter.IsTabStop = false; _gutter.Focusable = false;
      _gutter.FontFamily = new FontFamily(Ui.NumFont); _gutter.FontSize = 13;
      _gutter.Background = Theme.Bg2; _gutter.BorderThickness = new Thickness(0);
      _gutter.Foreground = Theme.Text3; _gutter.TextAlignment = TextAlignment.Right;
      _gutter.Padding = new Thickness(8, 10, 10, 12); _gutter.Width = 50;
      _gutter.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
      _gutter.HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden;
      _gutter.AcceptsReturn = true; _gutter.IsHitTestVisible = false;
      _gutter.Margin = new Thickness(0);
      Ui.Place(codeGrid, _gutter, 0, 0);

      _code = new TextBox();
      _code.AcceptsReturn = true; _code.AcceptsTab = true;
      AutomationProperties.SetName(_code, "Q 语言脚本代码");
      _code.FontFamily = new FontFamily(Ui.NumFont); _code.FontSize = 13;
      _code.Background = Brushes.Transparent; _code.BorderThickness = new Thickness(0);
      _code.Foreground = Theme.Text1; _code.CaretBrush = Theme.Text1;
      _code.SelectionBrush = Theme.Accent; _code.SelectionOpacity = 0.4;
      _code.Padding = new Thickness(6, 10, 10, 12);
      _code.TextWrapping = TextWrapping.NoWrap;
      _code.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
      _code.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
      _code.SpellCheck.IsEnabled = false;
      _code.TextChanged += delegate { if (_loading) return; UpdateGutter(); MarkDirty(); };
      _code.PreviewKeyDown += delegate (object s, KeyEventArgs e) {
        if (e.Key == Key.Tab) {
          _code.SelectedText = "    ";
          e.Handled = true;
        }
      };
      _code.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(delegate (object s, ScrollChangedEventArgs e) {
        if (_gutterSv != null) _gutterSv.ScrollToVerticalOffset(e.VerticalOffset);
      }));
      _code.Loaded += delegate {
        _gutterSv = FindChild<ScrollViewer>(_gutter);
      };
      Ui.Place(codeGrid, _code, 1, 0);
      Ui.Place(cg, codeGrid, 0, 1);

      Border cfoot = new Border();
      cfoot.BorderBrush = Theme.Border1; cfoot.BorderThickness = new Thickness(0, 1, 0, 0);
      cfoot.Padding = new Thickness(16, 7, 14, 8);
      TextBlock fhint = Ui.Text("行号随代码实时更新 · 支持中文变量名与注释（// 或 '）", 10.5, Theme.Text3);
      fhint.TextTrimming = TextTrimming.None;
      cfoot.Child = fhint;
      Ui.Place(cg, cfoot, 0, 2);
      codeCard.Child = cg;
      Ui.Place(main, codeCard, 1, 0);
    }

    static T FindChild<T>(DependencyObject root) where T : DependencyObject {
      if (root == null) return null;
      int n = VisualTreeHelper.GetChildrenCount(root);
      for (int i = 0; i < n; i++) {
        DependencyObject c = VisualTreeHelper.GetChild(root, i);
        if (c is T) return (T)c;
        T r = FindChild<T>(c);
        if (r != null) return r;
      }
      return null;
    }
    #endregion

    #region 加载 / 保存
    public void Load(ScriptItem item) {
      // 先完整解析再替换当前文档：解析失败时保持原 _path/_doc 不变，避免覆盖错文件
      QScriptDoc doc = QScriptDoc.Load(item.FilePath);
      while (doc.CodeLines.Count > 0 && doc.CodeLines[doc.CodeLines.Count - 1].Trim().Length == 0) doc.CodeLines.RemoveAt(doc.CodeLines.Count - 1);
      _path = item.FilePath; _name = item.Name; _doc = doc;

      // F8/F9 已被全局快捷键占用：旧脚本若仍配置为 F8/F9，下拉框无法显示，统一置为「无」并保留提示要求重选
      _hotkeyLoadNotice = "";
      bool badBegin = _doc.BeginHotkey != 0 && !IsAllowedHotkeyVk(_doc.BeginHotkey);
      bool badStop = _doc.StopHotkey != 0 && !IsAllowedHotkeyVk(_doc.StopHotkey);
      if (badBegin || badStop) {
        List<string> bad = new List<string>();
        if (badBegin) bad.Add("启动热键 " + QScriptDoc.VkToName(_doc.BeginHotkey));
        if (badStop) bad.Add("停止热键 " + QScriptDoc.VkToName(_doc.StopHotkey));
        _hotkeyLoadNotice = "原" + string.Join("、", bad.ToArray()) + " 已被全局快捷键占用（F8 启停当前工具、F9 全部停止），已置为「无」，请重新选择。";
      }

      _loading = true;
      _descBox.Text = _doc.Description;
      _beginCombo.SelectedIndex = VkToIndex(_doc.BeginHotkey);
      _stopCombo.SelectedIndex = VkToIndex(_doc.StopHotkey);
      _enableSw.IsChecked = _doc.Enabled;
      _loopCombo.SelectedIndex = _doc.RepeatType == 1 ? 1 : 0;
      _repeatBox.Text = Math.Max(1, _doc.RepeatNumber).ToString();
      _code.Text = string.Join("\r\n", _doc.CodeLines.ToArray());
      _loading = false;
      _gutterLines = -1;
      UpdateGutter();
      UpdateLoopUi();
      BuildVars();
      UpdateHotkeyHint();
      _dirty = _hotkeyLoadNotice.Length > 0; UpdateDirtyUi();
      _lastResultSig = "";
      SetStatus("就绪 · 停止热键 " + StopKeyName(), Theme.Text2);
      UpdateRunButton();
      _code.CaretIndex = 0;
      _leftScroll.ScrollToTop();
    }

    void UpdateHotkeyHint() {
      if (_hotkeyHint == null) return;
      if (_hotkeyLoadNotice.Length > 0) {
        _hotkeyHint.Text = _hotkeyLoadNotice;
        _hotkeyHint.Foreground = Theme.Warn;
        return;
      }
      bool enabled = _enableSw != null && _enableSw.IsChecked == true;
      int vk = _beginCombo == null ? 0 : IndexToVk(_beginCombo.SelectedIndex);
      if (!enabled) {
        _hotkeyHint.Text = "F8（启停当前工具）与 F9（全部停止）为全局快捷键，不在脚本热键列表中。启用启动热键并选择功能键后，将在此即时校验是否冲突。";
        _hotkeyHint.Foreground = Theme.Text3;
        return;
      }
      if (vk == 0) {
        _hotkeyHint.Text = "已启用启动热键，但尚未选择功能键；请选择 F1–F7 或 F10–F12，否则保存/注册时会被拒绝。";
        _hotkeyHint.Foreground = Theme.Warn;
        return;
      }
      string conflict = _win == null ? "" : _win.ScriptHotkeyConflict(_path, vk);
      if (!string.IsNullOrEmpty(conflict)) {
        _hotkeyHint.Text = "启动热键冲突：" + conflict + "。请换一个功能键，或先关闭冲突脚本的启动热键。";
        _hotkeyHint.Foreground = Theme.Warn;
      } else {
        _hotkeyHint.Text = "启动热键 " + QScriptDoc.VkToName(vk) + " 可用（F8/F9 为全局保留键，已从列表排除）。";
        _hotkeyHint.Foreground = Theme.Success;
      }
    }

    string StopKeyName() {
      int vk = _doc == null ? 0 : _doc.StopHotkey;
      if (vk == 0 || !MainWindow.IsValidScriptFunctionKey(vk)) return "F9（全部停止）";
      return QScriptDoc.VkToName(vk);
    }

    List<string> UiCodeLines() {
      string t = _code.Text.Replace("\r\n", "\n").Replace('\r', '\n');
      string[] arr = t.Split('\n');
      List<string> list = new List<string>(arr);
      while (list.Count > 0 && list[list.Count - 1].Length == 0) list.RemoveAt(list.Count - 1);
      return list;
    }

    void ApplyFromUi() {
      if (_doc == null) return;
      _doc.Description = _descBox.Text.Replace("\r", " ").Replace("\n", " ").Trim();
      _doc.BeginHotkey = IndexToVk(_beginCombo.SelectedIndex);
      _doc.StopHotkey = IndexToVk(_stopCombo.SelectedIndex);
      _doc.Enabled = _enableSw.IsChecked == true;
      _doc.RepeatType = _loopCombo.SelectedIndex == 1 ? 1 : 0;
      int rn; if (!int.TryParse(_repeatBox.Text.Trim(), out rn) || rn < 1) rn = 1;
      _doc.RepeatNumber = rn;
      _doc.CodeLines = UiCodeLines();
    }

    public bool Save() {
      if (_doc == null) return false;
      if (!ValidateVarInputs()) return false;
      ApplyFromUi();
      string hotkeyErr;
      if (_win != null && !_win.ValidateScriptHotkeys(_path, _doc, out hotkeyErr)) {
        SetStatus("热键设置有误：" + hotkeyErr, Theme.Danger);
        QDialogs.Message("热键设置有误：" + hotkeyErr);
        return false;
      }
      try {
        _doc.ApplyPropsToHeader();
        _doc.Save();
        _dirty = false; UpdateDirtyUi();
        // 重建参数面板前记录左栏滚动位置与正在编辑的参数框光标/选区，重建后按变量身份恢复，避免重名参数串焦点
        double leftOffset = _leftScroll == null ? 0 : _leftScroll.VerticalOffset;
        QUserVar focusVar = null; int fSelStart = 0, fSelLen = 0; bool focusWasText = false;
        FrameworkElement fe = Keyboard.FocusedElement as FrameworkElement;
        if (fe != null && _varsPanel != null && IsDescendantOf(fe, _varsPanel)) {
          DependencyObject tagged = fe;
          while (tagged != null && !ReferenceEquals(tagged, _varsPanel)) {
            FrameworkElement tfe = tagged as FrameworkElement;
            if (tfe != null && tfe.Tag is QUserVar) { focusVar = (QUserVar)tfe.Tag; break; }
            tagged = VisualTreeHelper.GetParent(tagged) ?? LogicalTreeHelper.GetParent(tagged);
          }
          TextBox ftb = fe as TextBox;
          if (ftb != null) { focusWasText = true; fSelStart = ftb.SelectionStart; fSelLen = ftb.SelectionLength; }
        }
        _doc.ReparseVars();
        BuildVars();
        if (_leftScroll != null) _leftScroll.ScrollToVerticalOffset(leftOffset);
        if (focusVar != null && _doc.Vars.Count > 0) {
          QUserVar newVar = null;
          for (int i = 0; i < _doc.Vars.Count; i++) {
            QUserVar x = _doc.Vars[i];
            if (x.CodeLineIndex == focusVar.CodeLineIndex && string.Equals(x.Name, focusVar.Name, StringComparison.OrdinalIgnoreCase)) { newVar = x; break; }
          }
          if (newVar == null) {
            for (int i = 0; i < _doc.Vars.Count; i++) {
              QUserVar x = _doc.Vars[i];
              if (x.SourceOrdinal == focusVar.SourceOrdinal && string.Equals(x.Name, focusVar.Name, StringComparison.OrdinalIgnoreCase)) { newVar = x; break; }
            }
          }
          FrameworkElement target = FindVarControl(newVar);
          if (target != null) {
            _root.Dispatcher.BeginInvoke(new Action(delegate {
              try {
                target.Focus();
                TextBox ttb = focusWasText ? target as TextBox : null;
                if (ttb != null) {
                  int ss = Math.Min(fSelStart, ttb.Text.Length);
                  int sl = Math.Min(fSelLen, ttb.Text.Length - ss);
                  ttb.Select(ss, sl);
                }
              } catch { }
            }), DispatcherPriority.Input);
          }
        }
        SetStatus("已保存 " + DateTime.Now.ToString("HH:mm:ss") + " · " + StopKeyName(), Theme.Success);
        if (_win != null) _win.OnScriptSaved(_path, _name);
        return true;
      } catch (Exception ex) {
        SetStatus("保存失败：" + ex.Message, Theme.Danger);
        return false;
      }
    }

    /// <summary>保存/运行前统一校验左侧参数面板：有非法数字时定位到第一个错误框并拒绝继续，不能静默丢弃或保存。</summary>
    bool ValidateVarInputs() {
      if (_varsPanel == null) return true;
      foreach (UIElement child in _varsPanel.Children) {
        StackPanel block = child as StackPanel;
        if (block == null) continue;
        foreach (UIElement c in block.Children) {
          TextBox tb = c as TextBox;
          if (tb == null) continue;
          QUserVar v = tb.Tag as QUserVar;
          if (v == null || v.Kind != "int") continue;
          string t = tb.Text.Trim();
          if (QScriptDoc.IsValidNumberText(t)) {
            if (tb.Text != t) tb.Text = t;
            continue;
          }
          tb.BorderBrush = Theme.Danger;
          tb.ToolTip = "请输入有效数字，例如 100、-5、0.5、1e3";
          v.NumInvalid = true;
          string msg = "参数「" + v.DescOrName + "」的输入「" + tb.Text + "」不是有效数字。\n请输入例如 100、-5、0.5、1e3，修正后再继续。";
          SetStatus("参数有误：" + v.DescOrName + " 不是有效数字", Theme.Danger);
          QDialogs.Message("参数有误：" + msg);
          try { tb.Focus(); tb.SelectAll(); } catch { }
          return false;
        }
      }
      return true;
    }

    static bool IsDescendantOf(DependencyObject node, DependencyObject ancestor) {
      while (node != null) {
        if (ReferenceEquals(node, ancestor)) return true;
        node = VisualTreeHelper.GetParent(node) ?? LogicalTreeHelper.GetParent(node);
      }
      return false;
    }

    FrameworkElement FindVarControl(string varName) {
      return FindVarControlIn(_varsPanel, varName);
    }

    FrameworkElement FindVarControl(QUserVar v) {
      return FindVarControlIn(_varsPanel, v);
    }

    /// <summary>按 QUserVar 对象身份在变量面板中查找控件（重名参数各有独立控件，不会串焦点）。</summary>
    internal static FrameworkElement FindVarControlIn(StackPanel varsPanel, QUserVar v) {
      if (varsPanel == null || v == null) return null;
      foreach (UIElement child in varsPanel.Children) {
        StackPanel block = child as StackPanel;
        if (block == null) continue;
        foreach (UIElement c in block.Children) {
          FrameworkElement fe = c as FrameworkElement;
          if (fe != null && ReferenceEquals(fe.Tag, v)) return fe;
        }
      }
      return null;
    }

    /// <summary>在变量面板中按 Tag 查找参数控件（TextBox 与 DropList 的 ComboBox 均带 Tag），用于保存后恢复焦点。</summary>
    internal static FrameworkElement FindVarControlIn(StackPanel varsPanel, string varName) {
      if (varsPanel == null || string.IsNullOrEmpty(varName)) return null;
      foreach (UIElement child in varsPanel.Children) {
        StackPanel block = child as StackPanel;
        if (block == null) continue;
        foreach (UIElement c in block.Children) {
          FrameworkElement fe = c as FrameworkElement;
          if (fe != null && string.Equals(fe.Tag as string, varName, StringComparison.Ordinal)) return fe;
        }
      }
      return null;
    }

    /// <summary>UserVar 数值输入校验：与解释器一致的 Invariant 浮点语法，拒绝空格分隔、字母、NaN/Infinity。</summary>
    static bool IsValidNumberText(string s) { return QScriptDoc.IsValidNumberText(s); }

    public bool TryLeave() {
      if (!_dirty) return true;
      int c = QDialogs.Ask3("未保存的修改", "「" + _name + "」有尚未保存的修改。", "保存并返回", "不保存", "取消");
      if (c == 1) return Save();
      if (c == 2) { _dirty = false; return true; }
      return false;
    }
    #endregion

    #region 状态 / 参数 / 运行
    void MarkDirty() {
      if (_loading || _doc == null) return;
      _dirty = true;
      UpdateDirtyUi();
    }

    void UpdateDirtyUi() {
      _dirtyText.Text = _dirty ? "● 未保存" : "已保存";
      _dirtyText.Foreground = _dirty ? Theme.Warn : Theme.Text3;
    }

    void UpdateLoopUi() {
      bool byCount = _loopCombo.SelectedIndex != 1;
      if (_repeatRow != null) _repeatRow.Visibility = byCount ? Visibility.Visible : Visibility.Collapsed;
    }

    void UpdateGutter() {
      string t = _code.Text;
      int lines = 1;
      for (int i = 0; i < t.Length; i++) if (t[i] == '\n') lines++;
      if (lines == _gutterLines) return;
      _gutterLines = lines;
      StringBuilder sb = new StringBuilder();
      for (int i = 1; i <= lines; i++) { if (i > 1) sb.Append('\n'); sb.Append(i); }
      _gutter.Text = sb.ToString();
      int digits = lines.ToString().Length;
      _gutter.Width = Math.Max(44, 18 + digits * 8);
    }

    void SetStatus(string text, Brush brush) {
      _statusText.Text = text;
      _statusText.Foreground = brush;
      _statusText.ToolTip = text;
    }

    void BuildVars() {
      _varsPanel.Children.Clear();
      if (_doc.Vars.Count == 0) {
        _varCountText.Text = "此脚本没有 UserVar 参数。在代码里写一行 UserVar 名称=默认值 \"说明\" 即可出现在这里。";
        return;
      }
      // 重名参数提示：仍然允许按行独立编辑（不强行合并），但明确告知运行期取最后一条定义
      Dictionary<string, int> nameCount = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
      List<string> dupNames = new List<string>();
      foreach (QUserVar v in _doc.Vars) {
        int cnt; nameCount.TryGetValue(v.Name, out cnt); nameCount[v.Name] = cnt + 1;
        if (cnt + 1 == 2) dupNames.Add(v.Name);
      }
      string dupText = "";
      for (int i = 0; i < dupNames.Count; i++) { if (i > 0) dupText += "、"; dupText += dupNames[i]; }
      if (dupNames.Count > 0) {
        TextBlock warn = Ui.Text("⚠ 检测到重名参数：" + dupText + "。重名参数按各自定义行独立编辑；运行时以后出现的定义为准，建议改成不同名称。", 11.5, Theme.Warn);
        warn.TextWrapping = TextWrapping.Wrap;
        warn.Margin = new Thickness(0, 0, 0, 9);
        _varsPanel.Children.Add(warn);
        _varCountText.Text = "共 " + _doc.Vars.Count + " 个参数（含 " + dupNames.Count + " 个重名名称），修改后会同步写回对应 UserVar 行。";
      } else {
        _varCountText.Text = "共 " + _doc.Vars.Count + " 个参数，修改后会同步写回代码里的 UserVar 行。";
      }
      foreach (QUserVar v in _doc.Vars) {
        StackPanel block = new StackPanel();
        block.Margin = new Thickness(0, 0, 0, 11);
        TextBlock lb = Ui.Text(v.DescOrName, 12, Theme.Text2);
        lb.TextTrimming = TextTrimming.None;
        lb.ToolTip = "变量名：" + v.Name;
        lb.Margin = new Thickness(0, 0, 0, 4);
        block.Children.Add(lb);
        if (v.Kind == "int") {
          TextBox tb = new TextBox();
          tb.Style = (Style)Application.Current.FindResource("Input");
          tb.Tag = v;
          AutomationProperties.SetName(tb, "参数：" + v.DescOrName);
          tb.Text = v.NumText;
          if (!QScriptDoc.IsValidNumberText(v.NumText.Trim())) {
            tb.BorderBrush = Theme.Danger;
            tb.ToolTip = "当前默认值不是有效数字，请修正后再保存或运行（例如 100、-5、0.5、1e3）";
          }
          tb.TextChanged += delegate {
            string t = tb.Text.Trim();
            if (!QScriptDoc.IsValidNumberText(t)) {
              // 非法数字不写入 UserVar 行，标红提示；保存/运行前统一校验并定位拒绝，不静默回退或丢弃
              tb.BorderBrush = Theme.Danger;
              tb.ToolTip = "请输入有效数字，例如 100、-5、0.5、1e3";
              v.NumInvalid = true;
              return;
            }
            tb.ClearValue(Control.BorderBrushProperty);
            tb.ToolTip = null;
            v.NumInvalid = false;
            if (t == v.NumText) return;
            ApplyVarEdit(v, delegate { v.NumText = t; v.NumInvalid = false; });
          };
          block.Children.Add(tb);
        } else if (v.Kind == "string") {
          TextBox tb = new TextBox();
          tb.Style = (Style)Application.Current.FindResource("Input");
          tb.Tag = v;
          AutomationProperties.SetName(tb, "参数：" + v.DescOrName);
          tb.Text = v.StrValue;
          tb.TextChanged += delegate {
            string t = tb.Text;
            ApplyVarEdit(v, delegate { v.StrValue = t; });
          };
          block.Children.Add(tb);
        } else {
          int sel = v.OptionValues.IndexOf(v.SelectedValue);
          if (sel < 0) sel = 0;
          ComboBox cb = ComboUi.Make(v.OptionLabels.ToArray(), sel, delegate (int i) {
            if (_loading || i < 0 || i >= v.OptionValues.Count) return;
            int val = v.OptionValues[i];
            ApplyVarEdit(v, delegate { v.SelectedValue = val; });
          });
          cb.Tag = v;
          AutomationProperties.SetName(cb, "参数：" + v.DescOrName);
          block.Children.Add(cb);
        }
        _varsPanel.Children.Add(block);
      }
    }

    void ApplyVarEdit(QUserVar v, Action mutate) {
      if (_loading || _doc == null) return;
      _doc.CodeLines = UiCodeLines();
      int idx = _doc.FindVarLine(v);
      if (idx < 0) return;
      v.CodeLineIndex = idx;
      mutate();
      _doc.WriteVarLine(v);
      // 只替换目标行而不是整段重写 _code.Text：保留代码编辑器的撤销历史，也不会把光标/滚动位置冲回顶部
      ReplaceCodeLine(idx, _doc.CodeLines[idx]);
      MarkDirty();
    }

    static int MapPositionAfterLineReplace(int pos, int lineStart, int lineEnd, int newEnd, bool preferAfter) {
      if (pos < lineStart) return pos;
      if (pos > lineEnd) return pos + (newEnd - lineEnd);
      return preferAfter ? newEnd : lineStart;
    }

    /// <summary>在 _code 中按行号替换单行文本（保持其余文本、换行与滚动位置），并按长度差校正选区/光标。</summary>
    bool ReplaceCodeLine(int lineIndex, string newLine) {
      if (_code == null || lineIndex < 0 || newLine == null) return false;
      string text = _code.Text;
      int start = 0;
      for (int i = 0; i < lineIndex; i++) {
        int nl = text.IndexOf('\n', start);
        if (nl < 0) return false;
        start = nl + 1;
      }
      int nlEnd = text.IndexOf('\n', start);
      int lineEnd = nlEnd < 0 ? text.Length : (nlEnd > start && text[nlEnd - 1] == '\r' ? nlEnd - 1 : nlEnd);
      int oldLen = lineEnd - start;
      if (oldLen == newLine.Length && string.CompareOrdinal(text, start, newLine, 0, oldLen) == 0) return true;
      int caret = _code.CaretIndex, selStart = _code.SelectionStart, selLen = _code.SelectionLength;
      int selEnd = selStart + selLen;
      int firstLine = -1;
      try { firstLine = _code.GetFirstVisibleLineIndex(); } catch { }
      int newEnd = start + newLine.Length;
      int newCaret = MapPositionAfterLineReplace(caret, start, lineEnd, newEnd, false);
      int newSelStart = MapPositionAfterLineReplace(selStart, start, lineEnd, newEnd, false);
      int newSelEnd = MapPositionAfterLineReplace(selEnd, start, lineEnd, newEnd, true);
      if (newSelEnd < newSelStart) newSelEnd = newSelStart;
      _loading = true;
      try {
        _code.Select(start, oldLen);
        _code.SelectedText = newLine;
      } finally { _loading = false; }
      try {
        int len = _code.Text.Length;
        if (newSelLenSafe(newSelStart, newSelEnd) > 0) {
          int ss = Math.Max(0, Math.Min(newSelStart, len));
          _code.Select(ss, Math.Min(newSelEnd, len) - ss);
        } else {
          _code.Select(Math.Max(0, Math.Min(newCaret, len)), 0);
        }
        if (firstLine >= 0) _code.ScrollToLine(Math.Max(0, Math.Min(firstLine, Math.Max(0, _code.LineCount - 1))));
      } catch { }
      UpdateGutter();
      return true;
    }

    static int newSelLenSafe(int a, int b) { return b > a ? b - a : 0; }

    bool IsRunningThis() {
      return Engine.ActiveId == "qscript" && Engine.ActiveScriptName == _name;
    }

    void UpdateRunButton() {
      if (_runBtn == null) return;
      _runBtn.Content = IsRunningThis() ? "停止" : "运行";
    }

    public void ToggleRun() {
      if (_doc == null) return;
      if (IsRunningThis()) { Engine.StopAll(); SetStatus("正在停止…", Theme.Text2); return; }
      if (!ValidateVarInputs()) return;
      ApplyFromUi();
      _doc.ReparseVars();
      string code = string.Join("\n", _doc.CodeLines.ToArray());
      // 把左侧 UserVar 面板里当前编辑的值带入解释器；否则脚本读到的是未更新的代码默认值
      Dictionary<string, object> vars = QInterpreter.VarsFromDoc(_doc);
      _lastResultSig = "";
      if (_win != null) {
        string runDir = Path.GetDirectoryName(_path);
        if (string.IsNullOrEmpty(runDir)) runDir = _win.ScriptDir;
        if (!_win.StartScriptChecked(_name, code, _doc.RepeatType, _doc.RepeatNumber, runDir, StopKeyName(), vars)) {
          SetStatus("已取消运行（风险指令确认未通过）", Theme.Text2);
          UpdateRunButton();
          return;
        }
      } else {
        Engine.StartScript(_name, code, _doc.RepeatType, _doc.RepeatNumber, "", StopKeyName(), vars);
      }
      SetStatus("正在运行…", Theme.Emphasis);
      UpdateRunButton();
    }

    public void SyncEngine() {
      UpdateRunButton();
      string res = Engine.LastScriptResult;
      if (res == null || res.Length == 0) return;
      if (Engine.ActiveId == "qscript") return;
      if (!string.IsNullOrEmpty(Engine.LastScriptName) && Engine.LastScriptName != _name) return;
      string sig = Engine.LastScriptName + "|" + res;
      if (sig == _lastResultSig) return;
      _lastResultSig = sig;
      SetStatus((Engine.LastScriptOk ? "✓ " : "✕ ") + res, Engine.LastScriptOk ? Theme.Success : Theme.Danger);
    }

    void DeleteScript() {
      if (_doc == null) return;
      if (IsRunningThis()) Engine.StopAll();
      bool ok = QDialogs.Ask("删除脚本", "将「" + _name + "」移入同级 _回收站 文件夹（可随时恢复）？", "删除", "取消");
      if (!ok) return;
      try {
        string rec = Path.Combine(Path.GetDirectoryName(_path), "_回收站");
        Directory.CreateDirectory(rec);
        string recName = Path.GetFileNameWithoutExtension(_path);
        string target = Path.Combine(rec, recName + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".Q");
        File.Move(_path, target);
        // 记录内置脚本墓碑（相对脚本库路径，支持子目录）：全用户安装首次启动不再把用户删掉的内置模板重新复制回来
        if (_win != null) {
          string rel = _path;
          try {
            string root = _win.ScriptDir.TrimEnd('\\') + "\\";
            if (_path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) rel = _path.Substring(root.Length);
          } catch { }
          _win.RecordDeletedScript(rel);
        }
        _dirty = false;
        _win.OnScriptDeleted();
      } catch (Exception ex) {
        QDialogs.Message("删除失败：" + ex.Message);
      }
    }
    #endregion
  }
}