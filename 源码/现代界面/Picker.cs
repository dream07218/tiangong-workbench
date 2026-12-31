using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using DrawingBitmap = System.Drawing.Bitmap;
using DrawingColor = System.Drawing.Color;
using DrawingGraphics = System.Drawing.Graphics;
using DrawingRectangle = System.Drawing.Rectangle;
using DrawingSize = System.Drawing.Size;

namespace QmModern {
  /// <summary>全屏覆盖层窗口的实体像素定位：用 Win32 SetWindowPos 按虚拟屏幕物理像素铺满所有显示器，
  /// 避免 SystemParameters.VirtualScreen*（DIP）与 GetCursorPos（物理像素）在混合 DPI 多屏下混算。</summary>
  public static class ScreenOverlayNative {
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int nIndex);
    public const int WM_DPICHANGED = 0x02E0;
    public const int WM_DISPLAYCHANGE = 0x007E;

    public static bool GetVirtualRect(out int x, out int y, out int cx, out int cy) {
      x = y = cx = cy = 0;
      try {
        x = GetSystemMetrics(76); y = GetSystemMetrics(77);
        cx = GetSystemMetrics(78); cy = GetSystemMetrics(79);
      } catch { return false; }
      return cx > 0 && cy > 0;
    }

    public static void ForceFullVirtual(Window w) {
      if (w == null) return;
      try {
        IntPtr h = new WindowInteropHelper(w).Handle;
        if (h == IntPtr.Zero) return;
        int x, y, cx, cy;
        if (!GetVirtualRect(out x, out y, out cx, out cy)) return;
        SetWindowPos(h, new IntPtr(-1), x, y, cx, cy, 0x0040 | 0x0010); // SWP_SHOWWINDOW | SWP_NOACTIVATE
      } catch { }
    }

    /// <summary>窗口初始化时挂钩 DPI/显示变更，并立即与空闲时按物理虚拟屏幕重设边界。</summary>
    public static void AttachFullVirtual(Window w) {
      if (w == null) return;
      try {
        w.SourceInitialized += delegate {
          try {
            HwndSource src = HwndSource.FromHwnd(new WindowInteropHelper(w).Handle);
            if (src != null) {
              src.AddHook(delegate (IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) {
                if (msg == WM_DPICHANGED || msg == WM_DISPLAYCHANGE) {
                  w.Dispatcher.BeginInvoke(new Action(delegate { if (w.IsLoaded) { ForceFullVirtual(w); w.UpdateLayout(); } }), DispatcherPriority.Loaded);
                }
                return IntPtr.Zero;
              });
            }
          } catch { }
        };
      } catch { }
    }

    public static void ForceFullVirtualDeferred(Window w) {
      ForceFullVirtual(w);
      try { w.UpdateLayout(); } catch { }
      w.Dispatcher.BeginInvoke(new Action(delegate { if (w.IsLoaded) { ForceFullVirtual(w); w.UpdateLayout(); } }), DispatcherPriority.Loaded);
    }
  }

  public class PickResult {
    public bool Copied;
    public bool ClipboardOk;
    public bool ColorMode;
    public int X, Y, Rgb;
    public string Text = "";
    public string Kind = "";
    public string Message = "";
  }

  /// <summary>在显示全屏遮罩之前截取的虚拟桌面快照：按物理像素取样，避免半透明遮罩和十字线把颜色压暗。</summary>
  public sealed class ScreenSnapshot : IDisposable {
    readonly DrawingBitmap _bmp;
    public int X { get; private set; }
    public int Y { get; private set; }
    public int Width { get { return _bmp != null ? _bmp.Width : 0; } }
    public int Height { get { return _bmp != null ? _bmp.Height : 0; } }

    ScreenSnapshot(DrawingBitmap bmp, int x, int y) { _bmp = bmp; X = x; Y = y; }

    public static ScreenSnapshot TryCaptureVirtual() {
      int vx, vy, vcx, vcy;
      if (!ScreenOverlayNative.GetVirtualRect(out vx, out vy, out vcx, out vcy)) return null;
      try {
        DrawingBitmap bmp = new DrawingBitmap(vcx, vcy, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try {
          using (DrawingGraphics g = DrawingGraphics.FromImage(bmp)) {
            g.CopyFromScreen(vx, vy, 0, 0, new DrawingSize(vcx, vcy), System.Drawing.CopyPixelOperation.SourceCopy);
          }
          return new ScreenSnapshot(bmp, vx, vy);
        } catch { bmp.Dispose(); return null; }
      } catch { return null; }
    }

    public int SampleColor(int x, int y) {
      if (_bmp == null) return -1;
      return SampleBitmap(_bmp, X, Y, x, y);
    }

    public static int SampleBitmap(DrawingBitmap bmp, int originX, int originY, int x, int y) {
      if (bmp == null) return -1;
      int px = x - originX, py = y - originY;
      if (px < 0 || py < 0 || px >= bmp.Width || py >= bmp.Height) return -1;
      DrawingColor c = bmp.GetPixel(px, py);
      return (c.R << 16) | (c.G << 8) | c.B;
    }

    public void Dispose() { try { if (_bmp != null) _bmp.Dispose(); } catch { } }
  }

  /// <summary>剪贴板读写：统一在 UI 线程上操作，带重试（剪贴板偶发被其他程序占用）。</summary>
  public static class ClipboardUtil {
    static T OnUi<T>(Func<T> fn) {
      Application app = Application.Current;
      if (app != null && !app.Dispatcher.CheckAccess()) return (T)app.Dispatcher.Invoke(fn);
      return fn();
    }

    /// <summary>写入剪贴板；返回 false 表示重试后仍被占用或不可用，调用方必须如实提示，不能假装已复制。</summary>
    public static bool SetText(string text) {
      try {
        return OnUi<bool>(delegate {
          for (int i = 0; i < 6; i++) {
            try { Clipboard.SetText(text ?? ""); return true; }
            catch (COMException) { Thread.Sleep(25); }
          }
          return false;
        });
      } catch { return false; }
    }

    public static string GetText() {
      try {
        return OnUi<string>(delegate {
          for (int i = 0; i < 6; i++) {
            try { return Clipboard.ContainsText() ? Clipboard.GetText() : ""; }
            catch (COMException) { Thread.Sleep(25); }
          }
          return "";
        });
      } catch { return ""; }
    }
  }

  static class PickerNative {
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X; public int Y; }
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
    [DllImport("gdi32.dll")] public static extern uint GetPixel(IntPtr hdc, int x, int y);

    /// <summary>取屏幕物理像素的 0xRRGGBB。</summary>
    public static int GetColor(int x, int y) {
      IntPtr dc = GetDC(IntPtr.Zero);
      if (dc == IntPtr.Zero) return 0;
      try {
        uint c = GetPixel(dc, x, y);
        if (c == 0xFFFFFFFF) return 0;
        int r = (int)(c & 0xFF), g = (int)((c >> 8) & 0xFF), b = (int)((c >> 16) & 0xFF);
        return (r << 16) | (g << 8) | b;
      } finally { ReleaseDC(IntPtr.Zero, dc); }
    }

    public static bool GetCursor(out int x, out int y) {
      POINT p;
      if (GetCursorPos(out p)) { x = p.X; y = p.Y; return true; }
      x = 0; y = 0; return false;
    }
  }

  public class ScreenPickerWindow : Window {
    public PickResult Result = new PickResult();
    readonly Func<bool> _stop;
    readonly ScreenSnapshot _snapshot;
    Canvas _canvas;
    Line _vLine, _hLine;
    Border _hint, _panel, _swatch;
    TextBlock _coord, _hex, _rgb;
    DispatcherTimer _timer;
    int _px, _py, _rgbVal;

    static Color AccentColor { get { return Theme.Emphasis.Color; } }

    /// <summary>顶部提示条文案；全屏快照不可用时明确警告遮罩仍会轻微压暗取色结果。</summary>
    public static string HintText(bool snapshotOk) {
      if (!snapshotOk) return "　快照不可用，遮罩下取色可能偏暗　·　左键复制坐标 x, y　·　右键复制颜色 #RRGGBB　·　Esc 取消";
      return "　左键复制坐标 x, y　·　右键复制颜色 #RRGGBB　·　Esc 取消";
    }

    public ScreenPickerWindow(Func<bool> stop) : this(stop, null) { }

    public ScreenPickerWindow(Func<bool> stop, ScreenSnapshot snapshot) {
      _stop = stop;
      _snapshot = snapshot;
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

      bool snapshotOk = _snapshot != null;
      _canvas = new Canvas();
      // 快照不可用时降低遮罩不透明度，减轻回退屏幕取样被遮罩压暗的程度，并在顶部明确提示
      _canvas.Background = new SolidColorBrush(Color.FromArgb(snapshotOk ? (byte)0x3A : (byte)0x18, 0, 0, 0));
      _canvas.ClipToBounds = true;
      Content = _canvas;

      _vLine = new Line(); _vLine.Stroke = Theme.Emphasis; _vLine.StrokeThickness = 1; _vLine.IsHitTestVisible = false;
      _hLine = new Line(); _hLine.Stroke = Theme.Emphasis; _hLine.StrokeThickness = 1; _hLine.IsHitTestVisible = false;
      _canvas.Children.Add(_vLine); _canvas.Children.Add(_hLine);

      // 顶部说明条
      _hint = new Border();
      _hint.CornerRadius = new CornerRadius(14);
      _hint.Background = Theme.Bg1;
      _hint.BorderBrush = Theme.Emphasis; _hint.BorderThickness = new Thickness(1);
      _hint.Padding = new Thickness(18, 10, 18, 10);
      _hint.IsHitTestVisible = false;
      StackPanel hs = new StackPanel(); hs.Orientation = Orientation.Horizontal;
      TextBlock h1 = new TextBlock(); h1.Text = "屏幕取色器"; h1.FontFamily = new FontFamily(Ui.DisplayFont); h1.FontSize = 15; h1.FontWeight = FontWeights.Bold; h1.Foreground = Theme.Text1; h1.VerticalAlignment = VerticalAlignment.Center;
      TextBlock h2 = new TextBlock(); h2.Text = HintText(snapshotOk); h2.FontSize = 12; h2.Foreground = snapshotOk ? Theme.Text2 : Theme.Warn; h2.VerticalAlignment = VerticalAlignment.Center;
      if (!snapshotOk) h2.FontWeight = FontWeights.SemiBold;
      if (!snapshotOk) _hint.BorderBrush = Theme.Warn;
      hs.Children.Add(h1); hs.Children.Add(h2);
      _hint.Child = hs;
      _canvas.Children.Add(_hint);

      // 跟随鼠标的信息卡
      _panel = new Border();
      _panel.Width = 236;
      _panel.CornerRadius = new CornerRadius(14);
      _panel.Background = Theme.Bg1;
      _panel.BorderBrush = Theme.Emphasis; _panel.BorderThickness = new Thickness(1);
      _panel.Padding = new Thickness(10, 8, 10, 8);
      _panel.IsHitTestVisible = false;
      Grid pg = new Grid();
      pg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
      pg.ColumnDefinitions.Add(new ColumnDefinition());
      _swatch = new Border(); _swatch.Width = 34; _swatch.Height = 34; _swatch.CornerRadius = new CornerRadius(7); _swatch.BorderBrush = Theme.Border2; _swatch.BorderThickness = new Thickness(1); _swatch.VerticalAlignment = VerticalAlignment.Center;
      StackPanel pt = new StackPanel(); pt.Margin = new Thickness(10, 0, 0, 0); pt.VerticalAlignment = VerticalAlignment.Center;
      _coord = new TextBlock(); _coord.FontFamily = new FontFamily(Ui.NumFont); _coord.FontSize = 12.5; _coord.Foreground = Theme.Text1;
      _hex = new TextBlock(); _hex.FontFamily = new FontFamily(Ui.NumFont); _hex.FontSize = 16; _hex.FontWeight = FontWeights.Bold; _hex.Foreground = Theme.Emphasis; _hex.Margin = new Thickness(0, 2, 0, 1);
      _rgb = new TextBlock(); _rgb.FontSize = 10.5; _rgb.Foreground = Theme.Text3;
      pt.Children.Add(_coord); pt.Children.Add(_hex); pt.Children.Add(_rgb);
      Ui.Place(pg, _swatch, 0, 0); Ui.Place(pg, pt, 1, 0);
      _panel.Child = pg;
      _canvas.Children.Add(_panel);

      Loaded += delegate {
        try {
          if (Application.Current != null && Application.Current.MainWindow != null && Application.Current.MainWindow.IsVisible && !ReferenceEquals(Application.Current.MainWindow, this)) Owner = Application.Current.MainWindow;
        } catch { }
        ScreenOverlayNative.ForceFullVirtualDeferred(this);
        LayoutHint();
        int x, y;
        if (PickerNative.GetCursor(out x, out y)) {
          _px = x; _py = y;
          Point sp = new Point(x, y);
          try { Point dip = _canvas.PointFromScreen(sp); UpdateAt(x, y, dip.X, dip.Y); }
          catch { UpdateAt(x, y, ActualWidth / 2, ActualHeight / 2); }
        } else {
          UpdateAt(_px, _py, ActualWidth / 2, ActualHeight / 2);
        }
        Activate();
        Focus();
      };
      ScreenOverlayNative.AttachFullVirtual(this);
      SizeChanged += delegate { LayoutHint(); };
      MouseMove += delegate (object s, MouseEventArgs e) { Update(e.GetPosition(_canvas)); };
      MouseLeftButtonDown += delegate { CopyCoord(); };
      MouseRightButtonDown += delegate { CopyColor(); };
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

    void LayoutHint() {
      if (_canvas == null || _hint == null) return;
      _hint.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
      double w = _hint.DesiredSize.Width;
      Canvas.SetLeft(_hint, Math.Max(0, (ActualWidth - w) / 2));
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

    void Update(Point dip) {
      int x, y;
      if (!TryResolveCursor(dip, out x, out y)) {
        // 两种取坐标方式都失败时保留上次采样与物理坐标，绝不把 WPF DIP 当成物理像素混算
        _coord.Text = "X " + _px + "   Y " + _py + " · 光标读取失败";
        return;
      }
      UpdateAt(x, y, dip.X, dip.Y);
    }

    void UpdateAt(int x, int y, double dipX, double dipY) {
      _px = x; _py = y;
      int sampled = _snapshot != null ? _snapshot.SampleColor(x, y) : -1;
      _rgbVal = sampled >= 0 ? sampled : PickerNative.GetColor(x, y);
      int r = (_rgbVal >> 16) & 255, g = (_rgbVal >> 8) & 255, b = _rgbVal & 255;

      _vLine.X1 = dipX; _vLine.X2 = dipX; _vLine.Y1 = 0; _vLine.Y2 = ActualHeight > 0 ? ActualHeight : 1080;
      _hLine.Y1 = dipY; _hLine.Y2 = dipY; _hLine.X1 = 0; _hLine.X2 = ActualWidth > 0 ? ActualWidth : 1920;

      _coord.Text = "X " + x + "   Y " + y;
      _hex.Text = "#" + _rgbVal.ToString("X6");
      _rgb.Text = "RGB " + r + ", " + g + ", " + b;
      _swatch.Background = new SolidColorBrush(Color.FromRgb((byte)r, (byte)g, (byte)b));

      double pw = _panel.Width, ph = 72;
      double px = dipX + 20, py = dipY + 20;
      if (px + pw > ActualWidth - 8) px = dipX - pw - 16;
      if (py + ph > ActualHeight - 8) py = dipY - ph - 16;
      if (px < 0) px = 0;
      if (py < 0) py = 0;
      Canvas.SetLeft(_panel, px); Canvas.SetTop(_panel, py);
    }

    void CopyCoord() {
      Result.Copied = true; Result.ColorMode = false; Result.X = _px; Result.Y = _py; Result.Rgb = _rgbVal;
      Result.Text = _px + ", " + _py; Result.Kind = "坐标";
      Result.Message = "坐标 " + Result.Text;
      Result.ClipboardOk = ClipboardUtil.SetText(Result.Text);
      Close();
    }

    void CopyColor() {
      int r = (_rgbVal >> 16) & 255, g = (_rgbVal >> 8) & 255, b = _rgbVal & 255;
      Result.Copied = true; Result.ColorMode = true; Result.X = _px; Result.Y = _py; Result.Rgb = _rgbVal;
      Result.Text = "#" + _rgbVal.ToString("X6"); Result.Kind = "颜色";
      Result.Message = "颜色 " + Result.Text + "（RGB " + r + ", " + g + ", " + b + "），坐标 " + _px + ", " + _py;
      Result.ClipboardOk = ClipboardUtil.SetText(Result.Text);
      Close();
    }

    void Cancel() {
      Result.Copied = false;
      Close();
    }
  }

  public static class ScreenPicker {
    public static PickResult Pick(Func<bool> stop) {
      // 必须在显示半透明全屏遮罩与十字线之前截取桌面快照，取样来自真实桌面像素
      ScreenSnapshot snap = ScreenSnapshot.TryCaptureVirtual();
      try {
        ScreenPickerWindow w = new ScreenPickerWindow(stop, snap);
        w.ShowDialog();
        return w.Result;
      } finally { if (snap != null) snap.Dispose(); }
    }
  }
}