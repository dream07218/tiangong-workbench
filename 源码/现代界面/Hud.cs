using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace QmModern {
  /// <summary>顶部悬浮状态条：有工具在运行时出现。</summary>
  public class HudWindow : Window {
    Ellipse _dot; TextBlock _txt; Border _pill; DispatcherTimer _tm; string _curId;

    public HudWindow() {
      WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
      Topmost = true; ShowInTaskbar = false; ShowActivated = false; ResizeMode = ResizeMode.NoResize;
      SizeToContent = SizeToContent.WidthAndHeight; Focusable = false;

      _dot = new Ellipse(); _dot.Width = 8; _dot.Height = 8; _dot.VerticalAlignment = VerticalAlignment.Center;
      _txt = new TextBlock(); _txt.FontSize = 12; _txt.Foreground = Theme.Text1; _txt.FontWeight = FontWeights.SemiBold;
      _txt.VerticalAlignment = VerticalAlignment.Center; _txt.Margin = new Thickness(10, 0, 16, 0);
      _txt.FontFamily = new FontFamily(Ui.NumFont);

      Button stop = new Button();
      stop.Content = "停止 F9";
      stop.Style = (Style)Application.Current.FindResource("Btn");
      stop.FontSize = 11; stop.Padding = new Thickness(10, 4, 10, 5);
      stop.Background = Brushes.Transparent;
      stop.Foreground = Theme.Text1; stop.BorderBrush = Theme.Border2;
      stop.Click += delegate { Engine.StopAll(); };

      StackPanel row = new StackPanel(); row.Orientation = Orientation.Horizontal;
      row.Children.Add(_dot); row.Children.Add(_txt); row.Children.Add(stop);

      _pill = new Border();
      _pill.CornerRadius = new CornerRadius(16);
      _pill.Background = Theme.Bg1; _pill.BorderBrush = Theme.Accent; _pill.BorderThickness = new Thickness(1);
      _pill.Padding = new Thickness(15, 7, 7, 7);
      _pill.Child = row;
      Content = _pill;

      Loaded += delegate { Reposition(); _tm.Start(); UpdateState(); };
      SizeChanged += delegate { Reposition(); };

      _tm = new DispatcherTimer();
      _tm.Interval = TimeSpan.FromMilliseconds(150);
      _tm.Tick += delegate { UpdateState(); };
    }

    void Reposition() {
      Rect wa = SystemParameters.WorkArea;
      Left = wa.Left + (wa.Width - ActualWidth) / 2.0;
      Top = wa.Top + 14;
    }

    Color HudAccent(string id) {
      // 高对比度模式：使用系统前景色描边/圆点，不显示装饰性彩色
      return Theme.IsHighContrast ? Theme.Emphasis.Color : Tools.AccentOf(id);
    }

    /// <summary>离屏截图用：仅排版内容，不显示窗口。</summary>
    public FrameworkElement ComposeForShot() {
      string id = Engine.ActiveId;
      if (id != null) {
        _txt.Text = "天工 / " + Engine.ShortText;
        Color ac = HudAccent(id);
        _dot.Fill = new SolidColorBrush(ac);
        _pill.BorderBrush = new SolidColorBrush(ac);
      }
      return _pill;
    }

    void UpdateState() {
      string id = Engine.ActiveId;
      if (id == null) {
        if (IsVisible) Hide();
        _curId = null;
        return;
      }
      if (!IsVisible) { Show(); Reposition(); }
      _curId = id;
      _txt.Text = "天工 / " + Engine.ShortText;
      Color ac = HudAccent(id);
      _dot.Fill = new SolidColorBrush(ac);
      _pill.BorderBrush = new SolidColorBrush(ac);
      // 宽度变化时保持居中
      if (ActualWidth > 0) {
        Rect wa = SystemParameters.WorkArea;
        double want = wa.Left + (wa.Width - ActualWidth) / 2.0;
        if (Math.Abs(Left - want) > 0.5) Left = want;
      }
    }
  }

  /// <summary>番茄钟到点提醒卡片（顶部置顶、自动关闭）。</summary>
  public class NoticeWindow : Window {
    DispatcherTimer _tm; int _left; TextBlock _cd;
    public NoticeWindow(string title, string msg, Color accent, int seconds) {
      WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
      Topmost = true; ShowInTaskbar = false; ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.Height;
      Width = 470; WindowStartupLocation = WindowStartupLocation.CenterScreen;

      Border card = new Border();
      card.CornerRadius = new CornerRadius(16);
      card.Background = Theme.Bg1;
      card.BorderBrush = Theme.IsHighContrast ? Theme.Emphasis : new SolidColorBrush(accent);
      card.BorderThickness = new Thickness(1);
      card.Padding = new Thickness(26, 22, 26, 18);

      StackPanel sp = new StackPanel();
      StackPanel head = new StackPanel(); head.Orientation = Orientation.Horizontal;
      Border tile = Ui.Tile("timer", accent, 40, 19);
      TextBlock t = Ui.Serif(title, 20, Theme.Text1, true);
      t.Margin = new Thickness(14, 0, 0, 0); t.VerticalAlignment = VerticalAlignment.Center; t.TextTrimming = TextTrimming.None;
      head.Children.Add(tile); head.Children.Add(t);
      TextBlock m = Ui.Text(msg, 13, Theme.Text2);
      m.TextWrapping = TextWrapping.Wrap; m.TextTrimming = TextTrimming.None; m.LineHeight = 22; m.Margin = new Thickness(0, 16, 0, 18);

      Grid foot = new Grid();
      foot.ColumnDefinitions.Add(new ColumnDefinition()); foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
      _cd = Ui.Mono("", 11.5, Theme.Text3, false);
      _cd.VerticalAlignment = VerticalAlignment.Center;
      Button ok = new Button();
      ok.Content = "知道了";
      ok.Style = (Style)Application.Current.FindResource("Btn");
      Color btnBg = Theme.IsHighContrast ? Theme.Accent.Color : accent;
      Color btnFg = Theme.IsHighContrast ? Theme.AccentText.Color : Theme.ChooseAccentText(accent);
      ok.Background = new SolidColorBrush(btnBg); ok.Foreground = new SolidColorBrush(btnFg); ok.BorderBrush = new SolidColorBrush(btnBg);
      ok.Padding = new Thickness(22, 8, 22, 9);
      ok.Click += delegate { Close(); };
      Ui.Place(foot, _cd, 0, 0); Ui.Place(foot, ok, 1, 0);

      sp.Children.Add(head); sp.Children.Add(m); sp.Children.Add(foot);
      card.Child = sp;
      Content = card;
      MouseLeftButtonDown += delegate { try { DragMove(); } catch { } };

      _left = Math.Max(1, seconds);
      UpdateCd();
      _tm = new DispatcherTimer(); _tm.Interval = TimeSpan.FromSeconds(1);
      _tm.Tick += delegate { _left--; if (_left <= 0) Close(); else UpdateCd(); };
      _tm.Start();
      Loaded += delegate { System.Media.SystemSounds.Asterisk.Play(); };
      Closed += delegate { _tm.Stop(); };
    }
    void UpdateCd() { _cd.Text = _left + " 秒后自动关闭"; }
  }
}