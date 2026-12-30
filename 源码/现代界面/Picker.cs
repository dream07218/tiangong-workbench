using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace QmModern {
  public class PickResult {
    public bool Copied;
    public bool ColorMode;
    public int X, Y, Rgb;
    public string Text = "";
    public string Kind = "";
    public string Message = "";
  }

  /// <summary>剪贴板读写：统一在 UI 线程上操作，带重试（剪贴板偶发被其他程序占用）。</summary>
  public static class ClipboardUtil {
    static T OnUi<T>(Func<T> fn) {
      Application app = Application.Current;
      if (app != null && !app.Dispatcher.CheckAccess()) return (T)app.Dispatcher.Invoke(fn);
      return fn();
    }

    public static void SetText(string text) {
      try {
        OnUi<object>(delegate {
          for (int i = 0; i < 6; i++) {
            try { Clipboard.SetText(text ?? ""); return null; }
            catch (COMException) { Thread.Sleep(25); }
          }
          return null;
        });
      } catch { }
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
    Canvas _canvas;
    Line _vLine, _hLine;
    Border _hint, _panel, _swatch;
    TextBlock _coord, _hex, _rgb;
    DispatcherTimer _timer;
    int _px, _py, _rgbVal;

    static Color Accent { get { return (Color)ColorConverter.ConvertFromString("#E7B75C"); } }

    public ScreenPickerWindow(Func<bool> stop) {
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

      _canvas = new Canvas();
      _canvas.Background = new SolidColorBrush(Color.FromArgb(0x3A, 0, 0, 0));
      _canvas.ClipToBounds = true;
      Content = _canvas;

      _vLine = new Line(); _vLine.Stroke = new SolidColorBrush(Accent); _vLine.StrokeThickness = 1; _vLine.IsHitTestVisible = false;
      _hLine = new Line(); _hLine.Stroke = new SolidColorBrush(Accent); _hLine.StrokeThickness = 1; _hLine.IsHitTestVisible = false;
      _canvas.Children.Add(_vLine); _canvas.Children.Add(_hLine);

      // 顶部说明条
      _hint = new Border();
      _hint.CornerRadius = new CornerRadius(14);
      _hint.Background = new SolidColorBrush(Color.FromArgb(0xF2, 0x0B, 0x12, 0x20));
      _hint.BorderBrush = new SolidColorBrush(Accent); _hint.BorderThickness = new Thickness(1);
      _hint.Padding = new Thickness(18, 10, 18, 10);
      _hint.IsHitTestVisible = false;
      StackPanel hs = new StackPanel(); hs.Orientation = Orientation.Horizontal;
      TextBlock h1 = new TextBlock(); h1.Text = "屏幕取色器"; h1.FontFamily = new FontFamily(Ui.DisplayFont); h1.FontSize = 15; h1.FontWeight = FontWeights.Bold; h1.Foreground = new SolidColorBrush(Color.FromRgb(0xF5, 0xF0, 0xE6)); h1.VerticalAlignment = VerticalAlignment.Center;
      TextBlock h2 = new TextBlock(); h2.Text = "　左键复制坐标 x, y　·　右键复制颜色 #RRGGBB　·　Esc 取消"; h2.FontSize = 12; h2.Foreground = new SolidColorBrush(Color.FromRgb(0xB8, 0xC3, 0xD4)); h2.VerticalAlignment = VerticalAlignment.Center;
      hs.Children.Add(h1); hs.Children.Add(h2);
      _hint.Child = hs;
      _canvas.Children.Add(_hint);

      // 跟随鼠标的信息卡
      _panel = new Border();
      _panel.Width = 236;
      _panel.CornerRadius = new CornerRadius(14);
      _panel.Background = new SolidColorBrush(Color.FromArgb(0xF5, 0x0C, 0x14, 0x22));
      _panel.BorderBrush = new SolidColorBrush(Accent); _panel.BorderThickness = new Thickness(1);
      _panel.Padding = new Thickness(10, 8, 10, 8);
      _panel.IsHitTestVisible = false;
      Grid pg = new Grid();
      pg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
      pg.ColumnDefinitions.Add(new ColumnDefinition());
      _swatch = new Border(); _swatch.Width = 34; _swatch.Height = 34; _swatch.CornerRadius = new CornerRadius(7); _swatch.BorderBrush = new SolidColorBrush(Color.FromRgb(0xF5, 0xF0, 0xE6)); _swatch.BorderThickness = new Thickness(1); _swatch.VerticalAlignment = VerticalAlignment.Center;
      StackPanel pt = new StackPanel(); pt.Margin = new Thickness(10, 0, 0, 0); pt.VerticalAlignment = VerticalAlignment.Center;
      _coord = new TextBlock(); _coord.FontFamily = new FontFamily(Ui.NumFont); _coord.FontSize = 12.5; _coord.Foreground = new SolidColorBrush(Color.FromRgb(0xF5, 0xF0, 0xE6));
      _hex = new TextBlock(); _hex.FontFamily = new FontFamily(Ui.NumFont); _hex.FontSize = 16; _hex.FontWeight = FontWeights.Bold; _hex.Foreground = new SolidColorBrush(Accent); _hex.Margin = new Thickness(0, 2, 0, 1);
      _rgb = new TextBlock(); _rgb.FontSize = 10.5; _rgb.Foreground = new SolidColorBrush(Color.FromRgb(0x8C, 0x9A, 0xB2));
      pt.Children.Add(_coord); pt.Children.Add(_hex); pt.Children.Add(_rgb);
      Ui.Place(pg, _swatch, 0, 0); Ui.Place(pg, pt, 1, 0);
      _panel.Child = pg;
      _canvas.Children.Add(_panel);

      Loaded += delegate {
        try {
          if (Application.Current != null && Application.Current.MainWindow != null && Application.Current.MainWindow.IsVisible && !ReferenceEquals(Application.Current.MainWindow, this)) Owner = Application.Current.MainWindow;
        } catch { }
        LayoutHint();
        int x, y;
        if (PickerNative.GetCursor(out x, out y)) { _px = x; _py = y; }
        UpdateAt(_px, _py, ActualWidth / 2, ActualHeight / 2);
        Activate();
        Focus();
      };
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

    void Update(Point dip) {
      int x, y;
      if (!PickerNative.GetCursor(out x, out y) || x == 0 && y == 0) {
        x = (int)Math.Round(Left + dip.X);
        y = (int)Math.Round(Top + dip.Y);
      }
      UpdateAt(x, y, dip.X, dip.Y);
    }

    void UpdateAt(int x, int y, double dipX, double dipY) {
      _px = x; _py = y;
      _rgbVal = PickerNative.GetColor(x, y);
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
      ClipboardUtil.SetText(Result.Text);
      Close();
    }

    void CopyColor() {
      int r = (_rgbVal >> 16) & 255, g = (_rgbVal >> 8) & 255, b = _rgbVal & 255;
      Result.Copied = true; Result.ColorMode = true; Result.X = _px; Result.Y = _py; Result.Rgb = _rgbVal;
      Result.Text = "#" + _rgbVal.ToString("X6"); Result.Kind = "颜色";
      Result.Message = "颜色 " + Result.Text + "（RGB " + r + ", " + g + ", " + b + "），坐标 " + _px + ", " + _py;
      ClipboardUtil.SetText(Result.Text);
      Close();
    }

    void Cancel() {
      Result.Copied = false;
      Close();
    }
  }

  public static class ScreenPicker {
    public static PickResult Pick(Func<bool> stop) {
      ScreenPickerWindow w = new ScreenPickerWindow(stop);
      w.ShowDialog();
      return w.Result;
    }
  }
}