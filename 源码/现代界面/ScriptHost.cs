using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Microsoft.Win32;

namespace QmModern {

  public interface IScriptHost {
    bool StopRequested();
    void Delay(int ms);
    void KeyPress(int vk, int count);
    void KeyDown(int vk);
    void KeyUp(int vk);
    void SayString(string text);
    void MouseClick(bool right, int count);
    void MouseMoveTo(int x, int y);
    void MouseMoveRel(int dx, int dy);
    void SaveMousePos();
    void RestoreMousePos();
    void GetCursorPos(out int x, out int y);
    void GetScreenRes(out int w, out int h);
    int WaitKey();
    void ShowMessage(string text);
    string InputBox(string prompt, string title, string def);
    int Popup(string text, int seconds, string title, int type);
    void RunCommand(string cmd);
    string RegRead(string path);
    void RegWrite(string path, string value);
    string GetPluginDir(int which);
    void Trace(string text);
    int GetPixel(int x, int y); // 返回 0xRRGGBB
    string GetClipboard();
    void SetClipboard(string text);
  }

  static class Win {
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int X, int Y);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] public static extern int GetSystemMetrics(int n);
    [DllImport("user32.dll", SetLastError = true)] public static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);
    [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint uCode, uint uMapType);
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vKey);
    [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
    [DllImport("gdi32.dll")] public static extern uint GetPixel(IntPtr hdc, int nXPos, int nYPos);
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X; public int Y; }
  }

  /// <summary>真实按键/鼠标/对话框宿主。</summary>
  public class Win32ScriptHost : IScriptHost {
    Func<bool> stop;
    int savedX = -1, savedY = -1;
    public string ScriptDirectory = "";

    public Win32ScriptHost(Func<bool> stopRequested) { stop = stopRequested; }

    public bool StopRequested() { return stop != null && stop(); }

    public void Delay(int ms) {
      Stopwatch sw = Stopwatch.StartNew();
      while (sw.ElapsedMilliseconds < ms) {
        if (StopRequested()) throw new QStopException();
        int remain = ms - (int)sw.ElapsedMilliseconds;
        Thread.Sleep(remain > 8 ? 8 : Math.Max(1, remain));
      }
    }

    public void KeyPress(int vk, int count) {
      for (int i = 0; i < count; i++) {
        if (StopRequested()) throw new QStopException();
        Native.TapKey(vk);
        if (count > 1) { Thread.Sleep(28); }
      }
    }

    INPUT MakeKey(int vk, bool up) {
      INPUT a = new INPUT();
      a.type = 1;
      a.U.ki.wVk = (ushort)vk;
      a.U.ki.wScan = (ushort)Win.MapVirtualKey((uint)vk, 0);
      a.U.ki.dwFlags = (Native.IsExtendedKey(vk) ? 1u : 0u) | (up ? 2u : 0u);
      return a;
    }

    public void KeyDown(int vk) { INPUT[] a = new INPUT[] { MakeKey(vk, false) }; Win.SendInput(1, a, Native.InputSize); }
    public void KeyUp(int vk) { INPUT[] a = new INPUT[] { MakeKey(vk, true) }; Win.SendInput(1, a, Native.InputSize); }

    public void SayString(string text) {
      if (string.IsNullOrEmpty(text)) return;
      for (int i = 0; i < text.Length; i++) {
        if (StopRequested()) throw new QStopException();
        INPUT[] a = new INPUT[2];
        a[0].type = 1; a[0].U.ki.wScan = text[i]; a[0].U.ki.dwFlags = 4; // KEYEVENTF_UNICODE
        a[1] = a[0]; a[1].U.ki.dwFlags = 4 | 2;
        Win.SendInput(2, a, Native.InputSize);
        Thread.Sleep(2);
      }
    }

    public void MouseClick(bool right, int count) {
      for (int i = 0; i < count; i++) {
        if (StopRequested()) throw new QStopException();
        Native.TapMouse(right);
        if (count > 1) Thread.Sleep(28);
      }
    }

    public void MouseMoveTo(int x, int y) { Win.SetCursorPos(x, y); }

    public void MouseMoveRel(int dx, int dy) {
      Win.POINT p; Win.GetCursorPos(out p);
      Win.SetCursorPos(p.X + dx, p.Y + dy);
    }

    public void SaveMousePos() { Win.POINT p; Win.GetCursorPos(out p); savedX = p.X; savedY = p.Y; }

    public void RestoreMousePos() { if (savedX >= 0) Win.SetCursorPos(savedX, savedY); }

    public void GetCursorPos(out int x, out int y) { Win.POINT p; Win.GetCursorPos(out p); x = p.X; y = p.Y; }

    public void GetScreenRes(out int w, out int h) {
      w = Win.GetSystemMetrics(0); h = Win.GetSystemMetrics(1);
    }

    public int WaitKey() {
      // 先等所有键松开，避免误触发
      Thread.Sleep(30);
      while (true) {
        if (StopRequested()) throw new QStopException();
        for (int vk = 1; vk < 255; vk++) {
          if (vk >= 1 && vk <= 6) continue; // 鼠标按键不算
          short st = Win.GetAsyncKeyState(vk);
          if ((st & 0x8000) != 0) {
            Thread.Sleep(20);
            return vk;
          }
        }
        Thread.Sleep(10);
      }
    }

    public void ShowMessage(string text) { QDialogs.Message(text); }
    public string InputBox(string prompt, string title, string def) { return QDialogs.Input(title, prompt, def); }
    public int Popup(string text, int seconds, string title, int type) { return QDialogs.Popup(title, text, type); }

    public void RunCommand(string cmd) {
      try {
        ProcessStartInfo psi = new ProcessStartInfo();
        psi.FileName = "cmd.exe";
        psi.Arguments = "/c start \"\" " + cmd;
        psi.WindowStyle = ProcessWindowStyle.Hidden;
        psi.CreateNoWindow = true;
        psi.UseShellExecute = false;
        Process.Start(psi);
      } catch (Exception ex) { Program.Log("Q RunCommand fail: " + ex.Message); }
    }

    public string RegRead(string path) {
      try {
        int slash = path.LastIndexOf('\\');
        if (slash <= 0) return "";
        string keyPath = path.Substring(0, slash);
        string valName = path.Substring(slash + 1);
        using (RegistryKey rk = OpenRegKey(keyPath)) {
          if (rk == null) return "";
          object v = rk.GetValue(valName);
          return v == null ? "" : v.ToString();
        }
      } catch { return ""; }
    }

    public void RegWrite(string path, string value) {
      try {
        int slash = path.LastIndexOf('\\');
        if (slash <= 0) return;
        string keyPath = path.Substring(0, slash);
        string valName = path.Substring(slash + 1);
        using (RegistryKey rk = OpenRegKey(keyPath)) {
          if (rk != null) rk.SetValue(valName, value);
        }
      } catch { }
    }

    static RegistryKey OpenRegKey(string keyPath) {
      string[] roots = new string[] { "HKEY_LOCAL_MACHINE", "HKLM", "HKEY_CURRENT_USER", "HKCU", "HKEY_CLASSES_ROOT", "HKCR" };
      RegistryHive hive = RegistryHive.CurrentUser; string sub = keyPath;
      if (keyPath.StartsWith("HKLM", StringComparison.OrdinalIgnoreCase) || keyPath.StartsWith("HKEY_LOCAL_MACHINE", StringComparison.OrdinalIgnoreCase)) {
        hive = RegistryHive.LocalMachine; sub = keyPath.Substring(keyPath.IndexOf('\\') + 1);
      } else if (keyPath.StartsWith("HKCR", StringComparison.OrdinalIgnoreCase) || keyPath.StartsWith("HKEY_CLASSES_ROOT", StringComparison.OrdinalIgnoreCase)) {
        hive = RegistryHive.ClassesRoot; sub = keyPath.Substring(keyPath.IndexOf('\\') + 1);
      } else if (keyPath.StartsWith("HKCU", StringComparison.OrdinalIgnoreCase) || keyPath.StartsWith("HKEY_CURRENT_USER", StringComparison.OrdinalIgnoreCase)) {
        hive = RegistryHive.CurrentUser; sub = keyPath.Substring(keyPath.IndexOf('\\') + 1);
      }
      RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Default);
      return baseKey.OpenSubKey(sub, true);
    }

    public string GetPluginDir(int which) {
      if (which == 0) return ScriptDirectory;
      return Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
    }

    public void Trace(string text) { Program.Log("Q Trace: <" + (text == null ? 0 : text.Length) + " chars>"); }

    public int GetPixel(int x, int y) {
      IntPtr dc = Win.GetDC(IntPtr.Zero);
      if (dc == IntPtr.Zero) return 0;
      try {
        uint c = Win.GetPixel(dc, x, y); // COLORREF 0x00BBGGRR
        if (c == 0xFFFFFFFF) return 0;
        int r = (int)(c & 0xFF), g = (int)((c >> 8) & 0xFF), b = (int)((c >> 16) & 0xFF);
        return (r << 16) | (g << 8) | b;
      } finally { Win.ReleaseDC(IntPtr.Zero, dc); }
    }

    public string GetClipboard() { return ClipboardUtil.GetText(); }
    public void SetClipboard(string text) { ClipboardUtil.SetText(text); }
  }

  /// <summary>自测用宿主：不碰真实键鼠，只记录动作。</summary>
  public class MockScriptHost : IScriptHost {
    public List<string> Acts = new List<string>();
    public int VirtualMs = 0;
    public Queue<string> InputAnswers = new Queue<string>();
    public int PopupResult = 6;
    public int WaitKeyVk = 13;
    public string MockDir = @"C:\mock\QMScript";
    int sx = 100, sy = 100;

    public bool StopRequested() { return false; }
    public void Delay(int ms) { Acts.Add("Delay:" + ms); VirtualMs += ms; }
    public void KeyPress(int vk, int count) { Acts.Add("KeyPress:" + vk + "x" + count); }
    public void KeyDown(int vk) { Acts.Add("KeyDown:" + vk); }
    public void KeyUp(int vk) { Acts.Add("KeyUp:" + vk); }
    public void SayString(string text) { Acts.Add("Say:" + text); }
    public void MouseClick(bool right, int count) { Acts.Add((right ? "RightClick:" : "LeftClick:") + count); }
    public void MouseMoveTo(int x, int y) { sx = x; sy = y; Acts.Add("MoveTo:" + x + "," + y); }
    public void MouseMoveRel(int dx, int dy) { sx += dx; sy += dy; Acts.Add("MoveR:" + dx + "," + dy); }
    public void SaveMousePos() { Acts.Add("SaveMousePos"); }
    public void RestoreMousePos() { Acts.Add("RestoreMousePos"); }
    public void GetCursorPos(out int x, out int y) { x = sx; y = sy; }
    public void GetScreenRes(out int w, out int h) { w = 1920; h = 1080; }
    public int WaitKey() { Acts.Add("WaitKey"); return WaitKeyVk; }
    public void ShowMessage(string text) { Acts.Add("MessageBox:" + text); }
    public string InputBox(string prompt, string title, string def) {
      Acts.Add("InputBox:" + prompt);
      if (InputAnswers.Count > 0) return InputAnswers.Dequeue();
      return "";
    }
    public int Popup(string text, int seconds, string title, int type) { Acts.Add("Popup:" + text); return PopupResult; }
    public void RunCommand(string cmd) { Acts.Add("Run:" + cmd); }
    public string RegRead(string path) { Acts.Add("RegRead:" + path); return ""; }
    public void RegWrite(string path, string value) { Acts.Add("RegWrite:" + path + "=" + value); }
    public string GetPluginDir(int which) { return MockDir; }
    public void Trace(string text) { Acts.Add("Trace:" + text); }
    public int PixelValue = 0;
    public int GetPixel(int x, int y) { return PixelValue; }
    public string ClipboardText = "";
    public string GetClipboard() { return ClipboardText; }
    public void SetClipboard(string text) { ClipboardText = text ?? ""; Acts.Add("SetClipboard:" + ClipboardText); }
  }

  /// <summary>现代风格的阻塞对话框（MessageBox / InputBox / WshShell.Popup）。</summary>
  public class DialogWindow : Window {
    public string InputText = "";
    public int Choice = 0; // 1=确定 2=是 3=否
    TextBox _box;

    public DialogWindow(string title, string message, bool askYesNo, bool withInput, string defaultInput, string yesText, string noText, string cancelText) {
      WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
      ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; SizeToContent = SizeToContent.Height;
      Width = 470; WindowStartupLocation = WindowStartupLocation.CenterOwner;
      FontFamily = new FontFamily(Ui.UiFont); FontSize = 13;

      Border card = new Border();
      card.CornerRadius = new CornerRadius(16);
      card.Background = new SolidColorBrush(Color.FromRgb(0x0C, 0x14, 0x22));
      card.BorderBrush = Theme.Accent;
      card.BorderThickness = new Thickness(1);
      card.Padding = new Thickness(24, 22, 24, 20);

      StackPanel sp = new StackPanel();
      StackPanel head = new StackPanel(); head.Orientation = Orientation.Horizontal;
      Border tile = Ui.Tile("circle-check", Theme.Accent.Color, 36, 17);
      TextBlock t = Ui.Serif(title, 18, new SolidColorBrush(Color.FromRgb(0xF5, 0xF0, 0xE6)), true);
      t.Margin = new Thickness(12, 0, 0, 0); t.VerticalAlignment = VerticalAlignment.Center; t.TextTrimming = TextTrimming.None;
      head.Children.Add(tile); head.Children.Add(t);
      sp.Children.Add(head);

      ScrollViewer msgScroll = new ScrollViewer();
      msgScroll.MaxHeight = 300; msgScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; msgScroll.Margin = new Thickness(0, 14, 0, 0);
      TextBlock m = new TextBlock();
      m.Text = message; m.FontSize = 13.5; m.Foreground = new SolidColorBrush(Color.FromRgb(0xB8, 0xC3, 0xD4));
      m.TextWrapping = TextWrapping.Wrap; m.LineHeight = 22;
      msgScroll.Content = m;
      if (message.Length > 0) sp.Children.Add(msgScroll);

      if (withInput) {
        _box = new TextBox();
        _box.Text = defaultInput ?? "";
        _box.FontSize = 14; _box.Foreground = Theme.Text1; _box.CaretBrush = Theme.Text1;
        _box.SelectionBrush = Theme.Accent;
        _box.Background = Theme.Bg2;
        _box.BorderBrush = Theme.Border2; _box.BorderThickness = new Thickness(1);
        _box.Padding = new Thickness(10, 8, 10, 8);
        _box.Margin = new Thickness(0, 14, 0, 0);
        sp.Children.Add(_box);
        _box.Loaded += delegate { _box.Focus(); _box.SelectAll(); };
      }

      StackPanel btns = new StackPanel(); btns.Orientation = Orientation.Horizontal; btns.HorizontalAlignment = HorizontalAlignment.Right;
      btns.Margin = new Thickness(0, 20, 0, 0);
      if (askYesNo) {
        Button no = MakeBtn(noText ?? "否", false, delegate { Choice = 3; Close(); });
        no.Margin = new Thickness(0, 0, 10, 0);
        btns.Children.Add(no);
        if (cancelText != null) {
          Button cancel = MakeBtn(cancelText, false, delegate { Choice = 4; Close(); });
          cancel.Margin = new Thickness(0, 0, 10, 0);
          btns.Children.Add(cancel);
        }
        Button yes = MakeBtn(yesText ?? "是", true, delegate { Confirm(); });
        btns.Children.Add(yes);
      } else {
        Button ok = MakeBtn(yesText ?? "确定", true, delegate { Confirm(); });
        ok.MinWidth = 88;
        btns.Children.Add(ok);
      }
      sp.Children.Add(btns);
      card.Child = sp;
      Content = card;

      MouseLeftButtonDown += delegate { try { DragMove(); } catch { } };
      PreviewKeyDown += delegate (object s, KeyEventArgs e) {
        if (e.Key == Key.Escape) { Close(); e.Handled = true; }
        else if (e.Key == Key.Enter) { Confirm(); e.Handled = true; }
      };
      Loaded += delegate {
        if (withInput && _box != null) { _box.Focus(); _box.SelectAll(); }
      };
    }

    void Confirm() {
      if (_box != null) { Choice = 1; InputText = _box.Text; }
      else if (Choice == 0) Choice = 1;
      Close();
    }

    Button MakeBtn(string text, bool primary, RoutedEventHandler click) {
      Button b = new Button();
      b.Content = text;
      b.Style = (Style)Application.Current.FindResource("Btn");
      if (primary) {
        b.Background = Theme.AccentGrad;
        b.Foreground = Theme.AccentText;
        b.BorderBrush = Theme.Accent;
      } else {
        b.Background = Theme.Bg2;
        b.Foreground = Theme.Text1;
        b.BorderBrush = Theme.Border1;
      }
      b.Padding = new Thickness(20, 8, 20, 8);
      b.Click += click;
      return b;
    }
  }

  /// <summary>供脚本线程调用：在 UI 线程弹出模态对话框并阻塞等待结果。</summary>
  public static class QDialogs {
    static T OnUi<T>(Func<T> fn) {
      Application app = Application.Current;
      if (app == null) return default(T);
      try {
        if (app.Dispatcher.CheckAccess()) return fn();
        return (T)app.Dispatcher.Invoke(fn);
      } catch (Exception ex) {
        Program.Log("QDialogs err: " + ex.Message);
        return default(T);
      }
    }

    static void Prep(DialogWindow d) {
      Window owner = Application.Current != null ? Application.Current.MainWindow : null;
      if (owner != null && owner.IsVisible && !ReferenceEquals(owner, d)) { d.Owner = owner; d.WindowStartupLocation = WindowStartupLocation.CenterOwner; }
      else d.WindowStartupLocation = WindowStartupLocation.CenterScreen;
    }

    public static void Message(string text) {
      OnUi<object>(delegate {
        DialogWindow d = new DialogWindow("天工 · 提示", text ?? "", false, false, null, "确定", null, null);
        Prep(d);
        d.ShowDialog();
        return null;
      });
    }

    public static string Input(string title, string prompt, string def) {
      return OnUi<string>(delegate {
        DialogWindow d = new DialogWindow(string.IsNullOrEmpty(title) ? "请输入" : title, prompt ?? "", false, true, def, "确定", null, null);
        Prep(d);
        d.ShowDialog();
        return d.Choice == 1 ? d.InputText : "";
      });
    }

    /// <summary>vbYesNo(4) 时返回 6=是 / 7=否；其余返回 1。</summary>
    public static int Popup(string title, string text, int type) {
      return OnUi<int>(delegate {
        bool yesNo = (type & 4) != 0;
        DialogWindow d = new DialogWindow(string.IsNullOrEmpty(title) ? "天工" : title, text ?? "", yesNo, false, null, "是", "否", null);
        Prep(d);
        d.ShowDialog();
        if (yesNo) return d.Choice == 2 ? 6 : 7;
        return 1;
      });
    }

    public static bool Ask(string title, string text, string yesText, string noText) {
      return OnUi<bool>(delegate {
        DialogWindow d = new DialogWindow(title, text ?? "", true, false, null, yesText, noText, null);
        Prep(d);
        d.ShowDialog();
        return d.Choice == 2;
      });
    }

    /// <summary>三选一：返回 1=确定(主按钮) / 2=次按钮 / 0=取消或关闭。</summary>
    public static int Ask3(string title, string text, string yesText, string noText, string cancelText) {
      return OnUi<int>(delegate {
        DialogWindow d = new DialogWindow(title, text ?? "", true, false, null, yesText, noText, cancelText);
        Prep(d);
        d.ShowDialog();
        if (d.Choice == 2) return 1;
        if (d.Choice == 3) return 2;
        return 0;
      });
    }
  }
}