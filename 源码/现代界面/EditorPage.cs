using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows;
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
    <Popup x:Name='PART_Popup' IsOpen='{TemplateBinding IsDropDownOpen}' AllowsTransparency='True' Placement='Bottom' VerticalOffset='4' Focusable='False' PopupAnimation='Slide'>
      <Border Background='{DynamicResource Bg1}' BorderBrush='{DynamicResource Border2}' BorderThickness='1' CornerRadius='10' Padding='4' MinWidth='{Binding ActualWidth, RelativeSource={RelativeSource TemplatedParent}}' MaxHeight='280'>
        <ScrollViewer VerticalScrollBarVisibility='Auto'>
          <ItemsPresenter/>
        </ScrollViewer>
      </Border>
    </Popup>
  </Grid>
</ControlTemplate>";

    const string ItemStyle = @"
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ComboBoxItem'>
  <Setter Property='Foreground' Value='{DynamicResource Text1}'/>
  <Setter Property='FontSize' Value='12.5'/>
  <Setter Property='Cursor' Value='Hand'/>
  <Setter Property='Template'>
    <Setter.Value>
      <ControlTemplate TargetType='ComboBoxItem'>
        <Border x:Name='bd' Background='Transparent' CornerRadius='6' Padding='9,6'>
          <ContentPresenter/>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='bd' Property='Background' Value='{DynamicResource Hover}'/></Trigger>
          <Trigger Property='IsSelected' Value='True'>
            <Setter TargetName='bd' Property='Background' Value='{DynamicResource AccentSoft}'/>
            <Setter Property='Foreground' Value='{DynamicResource Accent}'/>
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
    TextBlock _dirtyText, _statusText, _varCountText, _codeHint;
    Button _runBtn;
    ScrollViewer _leftScroll, _gutterSv;
    Grid _repeatRow;
    int _gutterLines = -1;
    string _lastResultSig = "";

    static readonly string[] HotItems = BuildHotItems();
    static string[] BuildHotItems() {
      List<string> l = new List<string>(); l.Add("无");
      for (int i = 1; i <= 12; i++) l.Add("F" + i);
      return l.ToArray();
    }
    static int VkToIndex(int vk) { return (vk >= 112 && vk <= 123) ? vk - 111 : 0; }
    static int IndexToVk(int idx) { return (idx >= 1 && idx <= 12) ? 111 + idx : 0; }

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
      Button save = Ui.Small(Ui.SubtleBtn("保存", delegate { Save(); }), 12.5, new Thickness(16, 6, 16, 6));
      save.Margin = new Thickness(8, 0, 0, 0); save.VerticalAlignment = VerticalAlignment.Center;
      save.ToolTip = "Ctrl + S";
      _runBtn = Ui.Small(Ui.PrimaryBtn("运行", delegate { ToggleRun(); }), 12.5, new Thickness(18, 6, 18, 6));
      _runBtn.Margin = new Thickness(8, 0, 0, 0); _runBtn.VerticalAlignment = VerticalAlignment.Center;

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
      _descBox.TextChanged += delegate { MarkDirty(); };
      info.Children.Add(_descBox);

      Grid hk = new Grid();
      hk.ColumnDefinitions.Add(new ColumnDefinition()); hk.ColumnDefinitions.Add(new ColumnDefinition());
      StackPanel c1 = new StackPanel(); c1.Margin = new Thickness(0, 0, 6, 0);
      c1.Children.Add(FieldLabel("启动热键"));
      _beginCombo = ComboUi.Make(HotItems, 0, delegate (int i) { MarkDirty(); });
      c1.Children.Add(_beginCombo);
      StackPanel c2 = new StackPanel(); c2.Margin = new Thickness(6, 0, 0, 0);
      c2.Children.Add(FieldLabel("停止热键"));
      _stopCombo = ComboUi.Make(HotItems, 0, delegate (int i) { MarkDirty(); });
      c2.Children.Add(_stopCombo);
      Ui.Place(hk, c1, 0, 0); Ui.Place(hk, c2, 1, 0);
      info.Children.Add(hk);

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
      _enableSw.Click += delegate { MarkDirty(); };
      Ui.Place(enRow, enTx, 0, 0); Ui.Place(enRow, _enableSw, 1, 0);
      info.Children.Add(enRow);

      Grid lp = new Grid();
      lp.ColumnDefinitions.Add(new ColumnDefinition()); lp.ColumnDefinitions.Add(new ColumnDefinition());
      StackPanel lp1 = new StackPanel(); lp1.Margin = new Thickness(0, 0, 6, 0);
      lp1.Children.Add(FieldLabel("重复方式"));
      _loopCombo = ComboUi.Make(new string[] { "按次数执行", "一直循环" }, 0, delegate (int i) { UpdateLoopUi(); MarkDirty(); });
      lp1.Children.Add(_loopCombo);
      StackPanel lp2 = new StackPanel(); lp2.Margin = new Thickness(6, 0, 0, 0);
      TextBlock rl = FieldLabel("重复次数");
      _repeatBox = new TextBox();
      _repeatBox.Style = (Style)Application.Current.FindResource("Input");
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
      Border p1 = Ui.Pill("CODE / Q", Theme.Accent, Theme.AccentSoft);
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
      _path = item.FilePath; _name = item.Name;
      _doc = QScriptDoc.Load(_path);
      while (_doc.CodeLines.Count > 0 && _doc.CodeLines[_doc.CodeLines.Count - 1].Trim().Length == 0) _doc.CodeLines.RemoveAt(_doc.CodeLines.Count - 1);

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
      _dirty = false; UpdateDirtyUi();
      _lastResultSig = "";
      SetStatus("就绪 · 停止热键 " + StopKeyName(), Theme.Text2);
      UpdateRunButton();
      _code.CaretIndex = 0;
      _leftScroll.ScrollToTop();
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
        _doc.ReparseVars();
        BuildVars();
        SetStatus("已保存 " + DateTime.Now.ToString("HH:mm:ss") + " · " + StopKeyName(), Theme.Success);
        if (_win != null) _win.OnScriptSaved(_path, _name);
        return true;
      } catch (Exception ex) {
        SetStatus("保存失败：" + ex.Message, Theme.Danger);
        return false;
      }
    }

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
      _varCountText.Text = "共 " + _doc.Vars.Count + " 个参数，修改后会同步写回代码里的 UserVar 行。";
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
          tb.Text = v.NumText;
          tb.TextChanged += delegate {
            string t = tb.Text.Trim();
            ApplyVarEdit(v, delegate { v.NumText = t; });
          };
          block.Children.Add(tb);
        } else if (v.Kind == "string") {
          TextBox tb = new TextBox();
          tb.Style = (Style)Application.Current.FindResource("Input");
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
          block.Children.Add(cb);
        }
        _varsPanel.Children.Add(block);
      }
    }

    void ApplyVarEdit(QUserVar v, Action mutate) {
      if (_loading || _doc == null) return;
      _doc.CodeLines = UiCodeLines();
      int idx = _doc.FindVarLine(v.Name);
      if (idx < 0) return;
      v.CodeLineIndex = idx;
      mutate();
      _doc.WriteVarLine(v);
      _loading = true;
      _code.Text = string.Join("\r\n", _doc.CodeLines.ToArray());
      _loading = false;
      UpdateGutter();
      MarkDirty();
    }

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
      ApplyFromUi();
      _doc.ReparseVars();
      string code = string.Join("\n", _doc.CodeLines.ToArray());
      _lastResultSig = "";
      if (_win != null) {
        if (!_win.StartScriptChecked(_name, code, _doc.RepeatType, _doc.RepeatNumber, _win.ScriptDir, StopKeyName())) {
          SetStatus("已取消运行（风险指令确认未通过）", Theme.Text2);
          UpdateRunButton();
          return;
        }
      } else {
        Engine.StartScript(_name, code, _doc.RepeatType, _doc.RepeatNumber, "", StopKeyName());
      }
      SetStatus("正在运行…", Theme.Accent);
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
      bool ok = QDialogs.Ask("删除脚本", "将「" + _name + "」移入 脚本库\\_回收站（可随时恢复）？", "删除", "取消");
      if (!ok) return;
      try {
        string rec = Path.Combine(Path.GetDirectoryName(_path), "_回收站");
        Directory.CreateDirectory(rec);
        string target = Path.Combine(rec, _name + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".Q");
        File.Move(_path, target);
        _dirty = false;
        _win.OnScriptDeleted();
      } catch (Exception ex) {
        QDialogs.Message("删除失败：" + ex.Message);
      }
    }
    #endregion
  }
}