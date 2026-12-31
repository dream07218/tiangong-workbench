using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace QmModern {
  public class RulerResult {
    public bool Copied;
    public bool ClipboardOk;
    public int W, H;
    public string Text = "";

    public static RulerResult Create(int sx, int sy, int cx, int cy) {
      int w = Math.Abs(cx - sx), h = Math.Abs(cy - sy);
      RulerResult r = new RulerResult();
      r.W = w; r.H = h; r.Text = w + " × " + h;
      r.Copied = w > 0 && h > 0;
      return r;
    }
  }

  /// <summary>全屏屏幕标尺：按住左键拖拽框选，实时显示像素尺寸；右键复制，Esc 取消。</summary>
  public class RulerWindow : Window {
    public RulerResult Result = new RulerResult();
    readonly Func<bool> _stop;
    Canvas _canvas;
    Line _vLine, _hLine;
    Rectangle _rect;
    Border _hint, _panel;
    TextBlock _size, _pos, _sub;
    DispatcherTimer _timer;
    bool _dragging, _has;
    Point _startDip;
    int _sx, _sy, _cx, _cy, _w, _h;

    public RulerWindow(Func<bool> stop) {
      _stop = stop;
      WindowStyle = WindowStyle.None;
      ResizeMode = ResizeMode.NoResize;
      ShowInTaskbar = false;
      AllowsTransparency = true;
      Background = Brushes.Transparent;
      Topmost = true;
      WindowStartupLocation = WindowStartupLocation.Manual;
      Left = SystemParameters.VirtualScreenLeft;
      Top = SystemParameters.VirtualScreenTop;
      Width = SystemParameters.VirtualScreenWidth;
      Height = SystemParameters.VirtualScreenHeight;
      Cursor = Cursors.Cross;
      FontFamily = new FontFamily(Ui.UiFont);

      SolidColorBrush accentBrush = Theme.Emphasis; // 动态主题刷（高对比度下为系统前景色）
      Color lineAccent = Theme.IsHighContrast ? Theme.Text1.Color : Theme.Accent.Color;

      _canvas = new Canvas();
      _canvas.Background = new SolidColorBrush(Color.FromArgb(0x18, 0, 0, 0));
      _canvas.ClipToBounds = true;
      Content = _canvas;

      _rect = new Rectangle();
      _rect.Stroke = accentBrush;
      _rect.StrokeThickness = 1.5;
      _rect.Fill = new SolidColorBrush(Color.FromArgb(0x26, lineAccent.R, lineAccent.G, lineAccent.B));
      _rect.IsHitTestVisible = false;
      _rect.Visibility = Visibility.Collapsed;
      _canvas.Children.Add(_rect);

      _vLine = new Line(); _vLine.Stroke = accentBrush; _vLine.StrokeThickness = 1; _vLine.IsHitTestVisible = false;
      _hLine = new Line(); _hLine.Stroke = accentBrush; _hLine.StrokeThickness = 1; _hLine.IsHitTestVisible = false;
      _canvas.Children.Add(_vLine); _canvas.Children.Add(_hLine);

      // 顶部说明条
      _hint = new Border();
      _hint.CornerRadius = new CornerRadius(14);
      _hint.Background = Theme.Bg1;
      _hint.BorderBrush = Theme.Emphasis; _hint.BorderThickness = new Thickness(1);
      _hint.Padding = new Thickness(18, 10, 18, 10);
      _hint.IsHitTestVisible = false;
      StackPanel hs = new StackPanel(); hs.Orientation = Orientation.Horizontal;
      TextBlock h1 = new TextBlock();
      h1.Text = "屏幕标尺"; h1.FontFamily = new FontFamily(Ui.DisplayFont); h1.FontSize = 15; h1.FontWeight = FontWeights.Bold;
      h1.Foreground = Theme.Text1; h1.VerticalAlignment = VerticalAlignment.Center;
      TextBlock h2 = new TextBlock();
      h2.Text = "　按住左键拖拽框选　·　右键复制尺寸　·　Esc 取消"; h2.FontSize = 12;
      h2.Foreground = Theme.Text2; h2.VerticalAlignment = VerticalAlignment.Center;
      hs.Children.Add(h1); hs.Children.Add(h2);
      _hint.Child = hs;
      _canvas.Children.Add(_hint);

      // 跟随鼠标的信息卡
      _panel = new Border();
      _panel.Width = 224;
      _panel.CornerRadius = new CornerRadius(14);
      _panel.Background = Theme.Bg1;
      _panel.BorderBrush = Theme.Emphasis; _panel.BorderThickness = new Thickness(1);
      _panel.Padding = new Thickness(11, 8, 11, 9);
      _panel.IsHitTestVisible = false;
      StackPanel ps = new StackPanel();
      _sub = new TextBlock();
      _sub.Text = "MEASURE / 像素尺寸"; _sub.FontFamily = new FontFamily(Ui.NumFont); _sub.FontSize = 9.5;
      _sub.Foreground = Theme.Text3;
      _size = new TextBlock();
      _size.Text = "0 × 0 px"; _size.FontFamily = new FontFamily(Ui.NumFont); _size.FontSize = 19; _size.FontWeight = FontWeights.Bold;
      _size.Foreground = Theme.Emphasis; _size.Margin = new Thickness(0, 3, 0, 2);
      _pos = new TextBlock();
      _pos.Text = "按住左键拖拽开始测量"; _pos.FontSize = 10.5; _pos.TextWrapping = TextWrapping.Wrap;
      _pos.Foreground = Theme.Text2;
      ps.Children.Add(_sub); ps.Children.Add(_size); ps.Children.Add(_pos);
      _panel.Child = ps;
      _canvas.Children.Add(_panel);

      Loaded += delegate {
        try {
          if (Application.Current != null && Application.Current.MainWindow != null && Application.Current.MainWindow.IsVisible && !ReferenceEquals(Application.Current.MainWindow, this)) Owner = Application.Current.MainWindow;
        } catch { }
        ScreenOverlayNative.ForceFullVirtualDeferred(this);
        LayoutHint();
        int x = 0, y = 0;
        Point startDip = new Point(CanvasW / 2, CanvasH / 2);
        if (PickerNative.GetCursor(out x, out y)) {
          _cx = x; _cy = y;
          if (!_has && !_dragging) { _sx = x; _sy = y; }
          try { startDip = _canvas.PointFromScreen(new Point(x, y)); } catch { }
        }
        UpdateCross(_w > 0 || _h > 0 ? new Point(CanvasW - 60, CanvasH - 60) : startDip);
        UpdateInfo();
        Activate();
        Focus();
      };
      ScreenOverlayNative.AttachFullVirtual(this);
      SizeChanged += delegate { LayoutHint(); };
      MouseMove += delegate (object s, MouseEventArgs e) { HandleMove(e.GetPosition(_canvas)); };
      MouseLeftButtonDown += delegate (object s, MouseButtonEventArgs e) {
        Point p = e.GetPosition(_canvas);
        int x, y;
        if (!TryResolveCursor(p, out x, out y)) {
          _szMsg("无法读取鼠标物理坐标，请移动鼠标后重试");
          e.Handled = true;
          return;
        }
        _startDip = p; _sx = x; _sy = y; _cx = x; _cy = y; _w = 0; _h = 0;
        _dragging = true; _has = false;
        _rect.Visibility = Visibility.Collapsed;
        _size.Text = "0 × 0 px";
        _pos.Text = "按住左键拖拽开始测量";
        CaptureMouse();
        UpdateCross(p);
        UpdateInfo();
        e.Handled = true;
      };
      MouseLeftButtonUp += delegate (object s, MouseButtonEventArgs e) {
        if (!_dragging) return;
        _dragging = false;
        try { ReleaseMouseCapture(); } catch { }
        _has = _w > 0 && _h > 0;
        UpdateInfo();
        e.Handled = true;
      };
      LostMouseCapture += delegate {
        if (!_dragging) return;
        // 拖拽中丢失鼠标捕获（切窗/被抢焦点/远程桌面断开）时复位，避免标尺卡在拖拽态
        _dragging = false;
        _has = _w > 0 && _h > 0;
        UpdateInfo();
        _szMsg(_has ? "鼠标捕获已丢失，已结束本次拖拽；可重新框选或右键复制当前尺寸" : "鼠标捕获已丢失，请重新拖拽框选");
      };
      MouseRightButtonDown += delegate (object s, MouseButtonEventArgs e) {
        e.Handled = true;
        if (_has && _w > 0 && _h > 0) {
          RulerResult r = RulerResult.Create(_sx, _sy, _cx, _cy);
          r.ClipboardOk = ClipboardUtil.SetText(r.Text);
          Result = r;
          Close();
        } else {
          _szMsg("请先按住左键拖拽框选区域");
        }
      };
      PreviewKeyDown += delegate (object s, KeyEventArgs e) {
        if (e.Key == Key.Escape) { Cancel(); e.Handled = true; }
      };

      _timer = new DispatcherTimer();
      _timer.Interval = TimeSpan.FromMilliseconds(80);
      _timer.Tick += delegate {
        if (_stop != null && _stop()) Cancel();
      };
      _timer.Start();
      Closed += delegate { _timer.Stop(); };
    }

    double CanvasW { get { if (ActualWidth > 0) return ActualWidth; return double.IsNaN(_canvas.Width) ? 1240 : _canvas.Width; } }
    double CanvasH { get { if (ActualHeight > 0) return ActualHeight; return double.IsNaN(_canvas.Height) ? 790 : _canvas.Height; } }

    void _szMsg(string m) { _pos.Text = m; }

    void LayoutHint() {
      if (_canvas == null || _hint == null) return;
      _hint.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
      double w = _hint.DesiredSize.Width;
      Canvas.SetLeft(_hint, Math.Max(0, (CanvasW - w) / 2));
      Canvas.SetTop(_hint, 22);
    }

    bool TryResolveCursor(Point dip, out int x, out int y) {
      if (PickerNative.GetCursor(out x, out y)) return true;
      try {
        Point sp = _canvas.PointToScreen(dip);
        x = (int)Math.Round(sp.X); y = (int)Math.Round(sp.Y);
        return true;
      } catch { x = 0; y = 0; return false; }
    }

    void HandleMove(Point dip) {
      int x, y;
      if (!TryResolveCursor(dip, out x, out y)) {
        // 两种取坐标方式都失败：保留上次物理坐标，不把 WPF DIP 混入像素计算
        _pos.Text = "无法读取鼠标位置，已保留上次坐标";
        return;
      }
      _cx = x; _cy = y;
      if (_dragging) {
        _w = Math.Abs(_cx - _sx); _h = Math.Abs(_cy - _sy);
        DrawRect(dip);
      }
      UpdateCross(dip);
      UpdateInfo();
    }

    void DrawRect(Point dipNow) {
      if (_w <= 0 && _h <= 0) { _rect.Visibility = Visibility.Collapsed; return; }
      double left = Math.Min(_startDip.X, dipNow.X), top = Math.Min(_startDip.Y, dipNow.Y);
      double w = Math.Abs(dipNow.X - _startDip.X), h = Math.Abs(dipNow.Y - _startDip.Y);
      Canvas.SetLeft(_rect, left); Canvas.SetTop(_rect, top);
      _rect.Width = w; _rect.Height = h;
      _rect.Visibility = Visibility.Visible;
    }

    void UpdateCross(Point dip) {
      double w = CanvasW, h = CanvasH;
      _vLine.X1 = dip.X; _vLine.X2 = dip.X; _vLine.Y1 = 0; _vLine.Y2 = h;
      _hLine.Y1 = dip.Y; _hLine.Y2 = dip.Y; _hLine.X1 = 0; _hLine.X2 = w;
      double pw = _panel.Width, ph = 96;
      double px = dip.X + 20, py = dip.Y + 20;
      if (px + pw > w - 8) px = dip.X - pw - 16;
      if (py + ph > h - 8) py = dip.Y - ph - 16;
      if (px < 0) px = 0;
      if (py < 0) py = 0;
      Canvas.SetLeft(_panel, px); Canvas.SetTop(_panel, py);
    }

    void UpdateInfo() {
      if (_w > 0 || _h > 0) {
        _size.Text = _w + " × " + _h + " px";
        _pos.Text = "(" + _sx + ", " + _sy + ") → (" + _cx + ", " + _cy + ")" + (_has ? "\r\n右键复制该尺寸" : "");
      } else if (!_dragging && !_has) {
        _size.Text = "0 × 0 px";
        if (_pos.Text != "请先按住左键拖拽框选区域") _pos.Text = "按住左键拖拽开始测量";
      }
    }

    /// <summary>离屏截图用：设置一个已完成的测量示例。</summary>
    public void SetMeasurementForShot(int sx, int sy, int cx, int cy, double canvasW, double canvasH) {
      _canvas.Width = canvasW; _canvas.Height = canvasH;
      _sx = sx; _sy = sy; _cx = cx; _cy = cy;
      _w = Math.Abs(cx - sx); _h = Math.Abs(cy - sy);
      _has = true; _dragging = false;
      _startDip = new Point(260, 170);
      Point end = new Point(_startDip.X + _w, _startDip.Y + _h);
      DrawRect(end);
      LayoutHint();
      UpdateCross(end);
      UpdateInfo();
    }

    void Cancel() {
      Result = new RulerResult();
      Close();
    }
  }

  public static class ScreenRuler {
    public static RulerResult Measure(Func<bool> stop) {
      RulerWindow w = new RulerWindow(stop);
      w.ShowDialog();
      return w.Result;
    }
  }
}