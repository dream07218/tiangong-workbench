using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Microsoft.Win32;

namespace QmModern {

  public enum MouseButtonKind { Left = 0, Right = 1, Middle = 2 }

  /// <summary>对话框按钮返回值；数值与 WshShell.Popup 的返回码保持一致。</summary>
  public enum DialogResultCode { None = 0, Ok = 1, Cancel = 2, Abort = 3, Retry = 4, Ignore = 5, Yes = 6, No = 7 }

  public interface IScriptHost {
    bool StopRequested();
    void Delay(int ms);
    void KeyPress(int vk, int count);
    void KeyDown(int vk);
    void KeyUp(int vk);
    void SayString(string text);
    void MouseClick(MouseButtonKind button, int count);
    void MouseWheel(int delta);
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
    int RunCommand(string cmd, bool wait, int windowStyle);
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

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct SHELLEXECUTEINFO {
      public int cbSize;
      public uint fMask;
      public IntPtr hwnd;
      [MarshalAs(UnmanagedType.LPWStr)] public string lpVerb;
      [MarshalAs(UnmanagedType.LPWStr)] public string lpFile;
      [MarshalAs(UnmanagedType.LPWStr)] public string lpParameters;
      [MarshalAs(UnmanagedType.LPWStr)] public string lpDirectory;
      public int nShow;
      public IntPtr hInstApp;
      public IntPtr lpIDList;
      [MarshalAs(UnmanagedType.LPWStr)] public string lpClass;
      public IntPtr hkeyClass;
      public uint dwHotKey;
      public IntPtr hIconOrMonitor;
      public IntPtr hProcess;
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern bool ShellExecuteExW(ref SHELLEXECUTEINFO lpExecInfo);
    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern uint WaitForSingleObject(IntPtr hHandle, uint dwMilliseconds);
    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool GetExitCodeProcess(IntPtr hProcess, out uint lpExitCode);
    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool CloseHandle(IntPtr hObject);
  }

  /// <summary>真实按键/鼠标/对话框宿主。</summary>
  public class Win32ScriptHost : IScriptHost {
    Func<bool> stop;
    int savedX = -1, savedY = -1;
    readonly HashSet<int> _heldKeys = new HashSet<int>();
    static readonly object HeldKeysGate = new object();
    static readonly Dictionary<int, int> HeldKeyCounts = new Dictionary<int, int>();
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
        Native.TapKeyChecked(vk);
        if (count > 1) { Thread.Sleep(28); }
      }
    }

    static INPUT MakeKey(int vk, bool up) {
      INPUT a = new INPUT();
      a.type = 1;
      a.U.ki.wVk = (ushort)vk;
      a.U.ki.wScan = (ushort)Win.MapVirtualKey((uint)vk, 0);
      a.U.ki.dwFlags = (Native.IsExtendedKey(vk) ? 1u : 0u) | (up ? 2u : 0u);
      return a;
    }

    public void KeyDown(int vk) {
      INPUT[] a = new INPUT[] { MakeKey(vk, false) };
      int err;
      Native.EnsureAllOrRelease("按键按下", a, out err);
      lock (HeldKeysGate) {
        if (_heldKeys.Add(vk)) {
          int c;
          HeldKeyCounts.TryGetValue(vk, out c);
          HeldKeyCounts[vk] = c + 1;
        }
      }
    }
    public void KeyUp(int vk) {
      INPUT[] a = new INPUT[] { MakeKey(vk, true) };
      int err;
      Native.EnsureAllOrRelease("按键抬起", a, out err);
      lock (HeldKeysGate) {
        if (_heldKeys.Remove(vk)) {
          int c;
          if (HeldKeyCounts.TryGetValue(vk, out c)) {
            if (c <= 1) HeldKeyCounts.Remove(vk);
            else HeldKeyCounts[vk] = c - 1;
          }
        }
      }
    }

    static void SendKeyUp(int[] keys) {
      if (keys == null || keys.Length == 0) return;
      Array.Sort(keys);
      foreach (int vk in keys) {
        try { INPUT[] a = new INPUT[] { MakeKey(vk, true) }; Win.SendInput(1, a, Native.InputSize); } catch { }
      }
    }

    /// <summary>脚本结束/停止时只释放本宿主通过 KeyDown 按下但尚未 KeyUp 的键，避免误释放新脚本按住的键。</summary>
    public void ReleaseHeldKeys() {
      List<int> release = new List<int>();
      lock (HeldKeysGate) {
        if (_heldKeys.Count == 0) return;
        foreach (int vk in _heldKeys) {
          int c;
          if (HeldKeyCounts.TryGetValue(vk, out c)) {
            if (c <= 1) { HeldKeyCounts.Remove(vk); release.Add(vk); }
            else HeldKeyCounts[vk] = c - 1;
          }
        }
        _heldKeys.Clear();
      }
      SendKeyUp(release.ToArray());
    }

    /// <summary>窗口关闭兜底：跨宿主释放所有仍按住的键，避免脚本线程未及时退出时遗留按键。</summary>
    public static void ForceReleaseAllHeldKeys() {
      int[] keys;
      lock (HeldKeysGate) {
        if (HeldKeyCounts.Count == 0) return;
        keys = new int[HeldKeyCounts.Count];
        HeldKeyCounts.Keys.CopyTo(keys, 0);
        HeldKeyCounts.Clear();
      }
      SendKeyUp(keys);
    }

    public void MouseWheel(int delta) {
      if (StopRequested()) throw new QStopException();
      Native.SendWheel(delta);
    }

    public void SayString(string text) {
      if (string.IsNullOrEmpty(text)) return;
      for (int i = 0; i < text.Length; i++) {
        if (StopRequested()) throw new QStopException();
        INPUT[] a = new INPUT[2];
        a[0].type = 1; a[0].U.ki.wScan = text[i]; a[0].U.ki.dwFlags = 4; // KEYEVENTF_UNICODE
        a[1] = a[0]; a[1].U.ki.dwFlags = 4 | 2;
        int err;
        Native.EnsureAllOrRelease("文本输入", a, out err);
        Thread.Sleep(2);
      }
    }

    public void MouseClick(MouseButtonKind button, int count) {
      for (int i = 0; i < count; i++) {
        if (StopRequested()) throw new QStopException();
        Native.TapMouseChecked(button);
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
      return WaitForKeyPress(StopRequested, delegate (int vk) { return (Win.GetAsyncKeyState(vk) & 0x8000) != 0; }, delegate (int ms) { Thread.Sleep(ms); });
    }

    /// <summary>先等待所有非鼠标按键松开（最多 1.5 秒，避免把启动脚本的热键本身当成按键），再等待一次新的按下。</summary>
    public static int WaitForKeyPress(Func<bool> stopRequested, Func<int, bool> isKeyDown, Action<int> sleep) {
      if (isKeyDown == null || sleep == null) throw new ArgumentNullException();
      for (int waited = 0; waited < 1500; waited += 10) {
        if (stopRequested != null && stopRequested()) throw new QStopException();
        bool any = false;
        for (int vk = 1; vk < 255; vk++) {
          if (vk <= 6) continue; // 鼠标按键不算
          if (isKeyDown(vk)) { any = true; break; }
        }
        if (!any) break;
        sleep(10);
      }
      while (true) {
        if (stopRequested != null && stopRequested()) throw new QStopException();
        for (int vk = 1; vk < 255; vk++) {
          if (vk <= 6) continue;
          if (isKeyDown(vk)) {
            sleep(20);
            return vk;
          }
        }
        sleep(10);
      }
    }

    public void ShowMessage(string text) { QDialogs.Message(text, StopRequested); }
    public string InputBox(string prompt, string title, string def) { return QDialogs.Input(title, prompt, def, StopRequested); }
    public int Popup(string text, int seconds, string title, int type) { return QDialogs.Popup(title, text, seconds, type, StopRequested); }

    public int RunCommand(string cmd, bool wait, int windowStyle) {
      if (string.IsNullOrWhiteSpace(cmd)) throw new InvalidOperationException("启动程序失败：命令为空。");
      string file, args;
      SplitCommandLine(cmd.Trim(), ScriptDirectory, out file, out args);
      if (file.Length == 0) throw new InvalidOperationException("启动程序失败：命令为空。");
      if (wait) return RunCommandAndWait(file, args, windowStyle, ScriptDirectory);
      ProcessStartInfo psi = new ProcessStartInfo();
      psi.FileName = file;
      psi.Arguments = args;
      psi.UseShellExecute = true;
      psi.WindowStyle = MapWindowStyle(windowStyle);
      try { psi.WorkingDirectory = ScriptDirectory ?? ""; } catch { }
      try {
        using (Process p = Process.Start(psi)) {
          if (p == null) return 0;
          return 0;
        }
      } catch (Exception ex) {
        Program.Log("Q RunCommand fail: " + ex.Message);
        throw new InvalidOperationException("启动程序失败：" + ex.Message);
      }
    }

    // wait=True 统一走 ShellExecuteEx + SEE_MASK_NOCLOSEPROCESS：既能通过 PATH/文件关联/快捷方式/UAC 启动，
    // 又能拿到真实进程句柄等待退出并读取退出码；仅当目标由已运行的单实例程序（如浏览器 URL）接管时没有新进程句柄
    int RunCommandAndWait(string file, string args, int windowStyle, string workDir) {
      int show;
      switch (windowStyle) {
        case 0: show = 0; break;   // SW_HIDE
        case 2: case 6: show = 2; break; // SW_SHOWMINIMIZED
        case 3: show = 3; break;   // SW_SHOWMAXIMIZED
        default: show = 1; break;  // SW_SHOWNORMAL
      }
      Win.SHELLEXECUTEINFO sei = new Win.SHELLEXECUTEINFO();
      sei.cbSize = Marshal.SizeOf(typeof(Win.SHELLEXECUTEINFO));
      sei.fMask = 0x00000040u /* SEE_MASK_NOCLOSEPROCESS */ | 0x00000100u /* SEE_MASK_NOASYNC */ | 0x00000400u /* SEE_MASK_FLAG_NO_UI */;
      sei.lpVerb = "open";
      sei.lpFile = file;
      sei.lpParameters = string.IsNullOrEmpty(args) ? null : args;
      sei.lpDirectory = string.IsNullOrEmpty(workDir) ? null : workDir;
      sei.nShow = show;
      try {
        // ShellExecuteEx 可能加载 Shell 扩展（COM），必须在 STA 线程调用；脚本工作线程是 MTA，这里用短命 STA 线程只负责发起并取回进程句柄
        int shellErr = 0;
        IntPtr launched = IntPtr.Zero;
        object gate = new object();
        bool abandoned = false;
        Thread sta = new Thread(delegate () {
          try {
            Win.SHELLEXECUTEINFO info = sei;
            if (Win.ShellExecuteExW(ref info)) {
              IntPtr hp = info.hProcess;
              lock (gate) {
                if (abandoned) { if (hp != IntPtr.Zero) Win.CloseHandle(hp); }
                else launched = hp;
              }
            } else shellErr = Marshal.GetLastWin32Error();
          } catch { shellErr = -1; }
        });
        sta.IsBackground = true;
        sta.SetApartmentState(ApartmentState.STA);
        sta.Start();
        // 分片等待并响应停止键；不设硬超时，避免用户正在处理 UAC 提示时被误报为启动失败。
        // 若 ShellExecuteEx 长时间不返回（例如 UAC 等待或 Shell 扩展卡住），超过 15 秒只记录日志并继续等待，脚本可随时用停止键放弃。
        Stopwatch shellSw = Stopwatch.StartNew();
        bool loggedSlow = false;
        while (!sta.Join(100)) {
          if (StopRequested()) {
            IntPtr late = IntPtr.Zero;
            lock (gate) { abandoned = true; late = launched; launched = IntPtr.Zero; }
            if (late != IntPtr.Zero) Win.CloseHandle(late);
            Program.Log("Q RunCommand wait: 用户停止，已放弃等待 Shell 启动请求: " + file);
            throw new QStopException();
          }
          if (!loggedSlow && shellSw.ElapsedMilliseconds >= 15000) {
            loggedSlow = true;
            Program.Log("Q RunCommand wait: Shell 启动请求等待超过 15 秒（可能正在等待 UAC 或 Shell 扩展），继续等待: " + file);
          }
        }
        if (shellErr != 0) throw new Win32Exception(shellErr);
        if (launched == IntPtr.Zero) {
          Program.Log("Q RunCommand wait: ShellExecuteEx 未返回进程句柄（目标由已有进程/URL 关联接管），无法等待: " + file);
          return 0;
        }
        try {
          while (true) {
            uint w = Win.WaitForSingleObject(launched, 100);
            if (w == 0) break;
            if (w == 0xFFFFFFFFu) {
              int err = Marshal.GetLastWin32Error();
              throw new Win32Exception(err);
            }
            if (StopRequested()) throw new QStopException();
          }
          uint code;
          if (!Win.GetExitCodeProcess(launched, out code)) throw new Win32Exception(Marshal.GetLastWin32Error());
          return unchecked((int)code);
        } finally {
          if (launched != IntPtr.Zero) Win.CloseHandle(launched);
        }
      } catch (QStopException) { throw; }
      catch (InvalidOperationException) { throw; }
      catch (Exception ex) {
        Program.Log("Q RunCommand wait fail: " + ex.Message);
        throw new InvalidOperationException("启动程序失败：" + ex.Message);
      }
    }

    public static ProcessWindowStyle MapWindowStyle(int style) {
      switch (style) {
        case 0: return ProcessWindowStyle.Hidden;
        case 2: case 6: return ProcessWindowStyle.Minimized;
        case 3: return ProcessWindowStyle.Maximized;
        default: return ProcessWindowStyle.Normal;
      }
    }

    public static void SplitCommandLine(string text, out string file, out string args) {
      SplitCommandLine(text, null, out file, out args);
    }

    /// <summary>解析命令；指定 baseDir（脚本所在目录）时，把相对路径且在该目录下存在的可执行文件解析为绝对路径。</summary>
    public static void SplitCommandLine(string text, string baseDir, out string file, out string args) {
      file = ""; args = "";
      if (text.Length == 0) return;
      if (text[0] == '"') {
        int end = text.IndexOf('"', 1);
        if (end < 0) throw new ArgumentException("启动程序失败：命令路径的引号未闭合（" + text + "）。");
        if (end == 1) throw new ArgumentException("启动程序失败：命令路径为空（\"\"）。");
        file = text.Substring(1, end - 1);
        args = text.Substring(end + 1).TrimStart();
      } else {
        if (text.IndexOf(' ') < 0 && text.IndexOf('\t') < 0) { file = text; }
        else
        {
          bool fullExists = false;
          try { fullExists = File.Exists(text); } catch { }
          if (fullExists) { file = text; }
          else
          {
            int sp = text.IndexOfAny(new char[] { ' ', '\t' });
            file = text.Substring(0, sp);
            args = text.Substring(sp + 1).TrimStart();
          }
        }
      }
      ResolveRelativeFile(baseDir, ref file);
    }

    static void ResolveRelativeFile(string baseDir, ref string file) {
      if (string.IsNullOrEmpty(file) || string.IsNullOrEmpty(baseDir)) return;
      try {
        if (Path.IsPathRooted(file)) return;
        string candidate = Path.GetFullPath(Path.Combine(baseDir, file));
        if (File.Exists(candidate)) file = candidate;
      } catch { }
    }

    public string RegRead(string path) {
      try {
        if (string.IsNullOrEmpty(path)) return "";
        int slash = path.LastIndexOf('\\');
        if (slash <= 0) return "";
        string keyPath = path.Substring(0, slash);
        string valName = path.Substring(slash + 1);
        string sub;
        using (RegistryKey baseKey = OpenRegBase(keyPath, out sub)) {
          if (baseKey == null) return "";
          using (RegistryKey rk = baseKey.OpenSubKey(sub, false)) {
            if (rk == null) return "";
            object v = rk.GetValue(valName);
            return v == null ? "" : v.ToString();
          }
        }
      } catch (Exception ex) { Program.Log("Q RegRead fail: " + ex.Message); return ""; }
    }

    public void RegWrite(string path, string value) {
      try {
        if (string.IsNullOrEmpty(path)) throw new ArgumentException("注册表路径为空");
        int slash = path.LastIndexOf('\\');
        if (slash <= 0) throw new ArgumentException("注册表路径缺少键名: " + path);
        string keyPath = path.Substring(0, slash);
        string valName = path.Substring(slash + 1);
        string sub;
        using (RegistryKey baseKey = OpenRegBase(keyPath, out sub)) {
          if (baseKey == null) throw new InvalidOperationException("不支持的注册表根键: " + keyPath);
          using (RegistryKey rk = baseKey.CreateSubKey(sub)) {
            if (rk == null) throw new InvalidOperationException("无法创建或打开注册表键: " + keyPath);
            rk.SetValue(valName, value ?? "");
          }
        }
      } catch (Exception ex) {
        Program.Log("Q RegWrite fail: " + ex.Message);
        throw new InvalidOperationException("写入注册表失败：" + ex.Message);
      }
    }

    static RegistryKey OpenRegBase(string keyPath, out string sub) {
      sub = "";
      if (string.IsNullOrEmpty(keyPath)) return null;
      RegistryHive hive;
      if (StartsRegRoot(keyPath, "HKLM", "HKEY_LOCAL_MACHINE")) hive = RegistryHive.LocalMachine;
      else if (StartsRegRoot(keyPath, "HKCR", "HKEY_CLASSES_ROOT")) hive = RegistryHive.ClassesRoot;
      else if (StartsRegRoot(keyPath, "HKCU", "HKEY_CURRENT_USER")) hive = RegistryHive.CurrentUser;
      else return null;
      int slash = keyPath.IndexOf('\\');
      sub = slash >= 0 ? keyPath.Substring(slash + 1) : "";
      return RegistryKey.OpenBaseKey(hive, RegistryView.Default);
    }

    static bool StartsRegRoot(string path, string shortName, string longName) {
      return path.Equals(shortName, StringComparison.OrdinalIgnoreCase)
        || path.Equals(longName, StringComparison.OrdinalIgnoreCase)
        || path.StartsWith(shortName + "\\", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith(longName + "\\", StringComparison.OrdinalIgnoreCase);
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
    public void SetClipboard(string text) {
      if (!ClipboardUtil.SetText(text)) throw new InvalidOperationException("设置剪贴板失败：剪贴板被其他程序占用或当前不可用。");
    }
  }

  /// <summary>自测用宿主：不碰真实键鼠，只记录动作。</summary>
  public class MockScriptHost : IScriptHost {
    public List<string> Acts = new List<string>();
    public int VirtualMs = 0;
    public Queue<string> InputAnswers = new Queue<string>();
    public int PopupResult = 6;
    public int WaitKeyVk = 13;
    public string MockDir = @"C:\mock\QMScript";
    public int RunExitCode = 0;
    public bool LastRunWait = false;
    public int LastRunStyle = 1;
    int sx = 100, sy = 100;
    public int StopAfterChecks = -1;
    int _stopChecks;

    public bool StopRequested() {
      if (StopAfterChecks >= 0) return _stopChecks++ >= StopAfterChecks;
      return false;
    }
    public void Delay(int ms) { Acts.Add("Delay:" + ms); VirtualMs += ms; }
    public void KeyPress(int vk, int count) { Acts.Add("KeyPress:" + vk + "x" + count); }
    public void KeyDown(int vk) { Acts.Add("KeyDown:" + vk); }
    public void KeyUp(int vk) { Acts.Add("KeyUp:" + vk); }
    public void SayString(string text) { Acts.Add("Say:" + text); }
    public void MouseClick(MouseButtonKind button, int count) {
      string k = button == MouseButtonKind.Right ? "RightClick:" : (button == MouseButtonKind.Middle ? "MiddleClick:" : "LeftClick:");
      Acts.Add(k + count);
    }
    public void MouseWheel(int delta) { Acts.Add("Wheel:" + delta); }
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
    public int RunCommand(string cmd, bool wait, int windowStyle) {
      Acts.Add("Run:" + cmd);
      LastRunWait = wait; LastRunStyle = windowStyle;
      return wait ? RunExitCode : 0;
    }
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

  public class DialogButtonSpec {
    public string Text;
    public DialogResultCode Code;
    public bool Primary;
    public DialogButtonSpec(string text, DialogResultCode code, bool primary) {
      Text = text; Code = code; Primary = primary;
    }
  }

  /// <summary>现代风格的阻塞对话框（MessageBox / InputBox / WshShell.Popup / 确认框）。</summary>
  public class DialogWindow : Window {
    public string InputText = "";
    public DialogResultCode Choice = DialogResultCode.None;
    public bool TimedOut = false;
    TextBox _box;
    DialogResultCode _primaryChoice;
    Button _defaultBtn;
    DispatcherTimer _timer;

    /// <summary>对话框主按钮（回车/点击主按钮）的返回值：是/否确认类为 Yes，其余为 Ok。</summary>
    public static DialogResultCode PrimaryChoiceFor(bool askYesNo) {
      return askYesNo ? DialogResultCode.Yes : DialogResultCode.Ok;
    }

    public DialogWindow(string title, string message, bool withInput, string defaultInput, DialogButtonSpec[] buttons, int timeoutSeconds) {
      WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
      ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; SizeToContent = SizeToContent.Height;
      Width = 470; WindowStartupLocation = WindowStartupLocation.CenterOwner;
      FontFamily = new FontFamily(Ui.UiFont); FontSize = 13;

      Border card = new Border();
      card.CornerRadius = new CornerRadius(16);
      card.Background = Theme.Bg1;
      card.BorderBrush = Theme.Accent;
      card.BorderThickness = new Thickness(1);
      card.Padding = new Thickness(24, 22, 24, 20);

      StackPanel sp = new StackPanel();
      StackPanel head = new StackPanel(); head.Orientation = Orientation.Horizontal;
      Border tile = Ui.Tile("circle-check", Theme.Accent.Color, 36, 17);
      TextBlock t = Ui.Serif(title, 18, Theme.Text1, true);
      t.Margin = new Thickness(12, 0, 0, 0); t.VerticalAlignment = VerticalAlignment.Center; t.TextTrimming = TextTrimming.None;
      head.Children.Add(tile); head.Children.Add(t);
      sp.Children.Add(head);

      ScrollViewer msgScroll = new ScrollViewer();
      msgScroll.MaxHeight = 300; msgScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; msgScroll.Margin = new Thickness(0, 14, 0, 0);
      TextBlock m = new TextBlock();
      m.Text = message ?? ""; m.FontSize = 13.5; m.Foreground = Theme.Text2;
      m.TextWrapping = TextWrapping.Wrap; m.LineHeight = 22;
      msgScroll.Content = m;
      if (!string.IsNullOrEmpty(message)) sp.Children.Add(msgScroll);

      if (withInput) {
        _box = new TextBox();
        _box.Text = defaultInput ?? "";
        _box.FontSize = 14; _box.Foreground = Theme.Text1; _box.CaretBrush = Theme.Text1;
        _box.SelectionBrush = Theme.Accent;
        _box.Background = Theme.Bg2;
        _box.BorderBrush = Theme.Border2; _box.BorderThickness = new Thickness(1);
        _box.Padding = new Thickness(10, 8, 10, 8);
        _box.Margin = new Thickness(0, 14, 0, 0);
        _box.GotKeyboardFocus += delegate { _box.BorderBrush = Theme.Accent; };
        _box.LostKeyboardFocus += delegate { _box.BorderBrush = Theme.Border2; };
        sp.Children.Add(_box);
        _box.Loaded += delegate { _box.Focus(); _box.SelectAll(); };
      }

      StackPanel btns = new StackPanel(); btns.Orientation = Orientation.Horizontal; btns.HorizontalAlignment = HorizontalAlignment.Right;
      btns.Margin = new Thickness(0, 20, 0, 0);
      _primaryChoice = PrimaryChoiceFor(false);
      if (buttons != null) {
        for (int i = 0; i < buttons.Length; i++) {
          DialogButtonSpec spec = buttons[i];
          if (spec == null) continue;
          DialogButtonSpec captured = spec;
          Button b = MakeBtn(spec.Text, spec.Primary, delegate { ClickButton(captured.Code); });
          if (i < buttons.Length - 1) b.Margin = new Thickness(0, 0, 10, 0);
          if (spec.Primary) { _primaryChoice = spec.Code; _defaultBtn = b; }
          else if (_defaultBtn == null) _defaultBtn = b;
          btns.Children.Add(b);
        }
      }
      sp.Children.Add(btns);
      card.Child = sp;
      Content = card;

      MouseLeftButtonDown += delegate { try { DragMove(); } catch { } };
      PreviewKeyDown += delegate (object s, KeyEventArgs e) {
        if (e.Key == Key.Escape) {
          // 有取消按取消；否则有「否」按否处理（弹窗返回 No，确认框返回 false）；否则视为关闭
          DialogResultCode esc = DialogResultCode.None;
          if (buttons != null) {
            for (int i = 0; i < buttons.Length; i++) {
              if (buttons[i] != null && buttons[i].Code == DialogResultCode.Cancel) { esc = DialogResultCode.Cancel; break; }
            }
            if (esc == DialogResultCode.None) {
              for (int i = 0; i < buttons.Length; i++) {
                if (buttons[i] != null && buttons[i].Code == DialogResultCode.No) { esc = DialogResultCode.No; break; }
              }
            }
          }
          Choice = esc;
          if (_box != null) InputText = _box.Text;
          Close(); e.Handled = true;
        } else if (e.Key == Key.Enter) {
          // 焦点在按钮上时交给按钮自身处理 Enter（可能激活的不是主按钮），不要全局强制确认
          if (Keyboard.FocusedElement is Button) return;
          Confirm(); e.Handled = true;
        }
      };
      Loaded += delegate {
        if (withInput && _box != null) { _box.Focus(); _box.SelectAll(); }
        else if (_defaultBtn != null) { _defaultBtn.Focus(); }
      };
      if (timeoutSeconds > 0) {
        _timer = new DispatcherTimer();
        _timer.Interval = TimeSpan.FromSeconds(timeoutSeconds);
        _timer.Tick += delegate {
          if (_timer != null) _timer.Stop();
          TimedOut = true;
          Choice = DialogResultCode.None;
          Close();
        };
        Loaded += delegate { _timer.Start(); };
      }
      Closed += delegate { if (_timer != null) _timer.Stop(); };
    }

    void ClickButton(DialogResultCode code) {
      Choice = code;
      if (_box != null) InputText = _box.Text;
      Close();
    }

    void Confirm() {
      if (_box != null) { Choice = DialogResultCode.Ok; InputText = _box.Text; }
      else { Choice = _primaryChoice; }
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
    static readonly List<DialogWindow> ScriptDialogs = new List<DialogWindow>();

    static T OnUi<T>(Func<T> fn, Func<bool> cancel = null) {
      Application app = Application.Current;
      if (app == null) return default(T);
      if (cancel != null && cancel()) return default(T);
      try {
        if (app.Dispatcher.CheckAccess()) return fn();
        return (T)app.Dispatcher.Invoke((Delegate)fn);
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

    static void ShowTracked(DialogWindow d, Func<bool> cancel) {
      bool tracked = cancel != null;
      if (tracked) { lock (ScriptDialogs) ScriptDialogs.Add(d); }
      try {
        Prep(d);
        d.ShowDialog();
      } finally {
        if (tracked) { lock (ScriptDialogs) ScriptDialogs.Remove(d); }
      }
    }

    /// <summary>脚本停止时关闭由脚本线程弹出的模态框，避免停止后仍卡在对话框上。</summary>
    public static void CloseScriptDialogs() {
      Application app = Application.Current;
      if (app == null) return;
      Action close = delegate {
        List<DialogWindow> copy;
        lock (ScriptDialogs) copy = new List<DialogWindow>(ScriptDialogs);
        foreach (DialogWindow d in copy) {
          try { d.Choice = DialogResultCode.None; d.Close(); } catch { }
        }
      };
      try {
        if (app.Dispatcher.CheckAccess()) close();
        else app.Dispatcher.BeginInvoke(close);
      } catch { }
    }

    public static void Message(string text, Func<bool> cancel = null) {
      OnUi<object>(delegate {
        if (cancel != null && cancel()) return null;
        DialogWindow d = new DialogWindow("天工 · 提示", text ?? "", false, null,
          new DialogButtonSpec[] { new DialogButtonSpec("确定", DialogResultCode.Ok, true) }, 0);
        ShowTracked(d, cancel);
        return null;
      }, cancel);
    }

    public static string Input(string title, string prompt, string def, Func<bool> cancel = null) {
      return OnUi<string>(delegate {
        if (cancel != null && cancel()) return "";
        DialogWindow d = new DialogWindow(string.IsNullOrEmpty(title) ? "请输入" : title, prompt ?? "", true, def,
          new DialogButtonSpec[] { new DialogButtonSpec("确定", DialogResultCode.Ok, true) }, 0);
        ShowTracked(d, cancel);
        return d.Choice == DialogResultCode.Ok ? d.InputText : "";
      }, cancel);
    }

    public static bool MapAsk(DialogResultCode choice) {
      return choice == DialogResultCode.Yes;
    }

    /// <summary>三选一：返回 1=主按钮 / 2=次按钮 / 0=取消或关闭。</summary>
    public static int MapAsk3(DialogResultCode choice) {
      if (choice == DialogResultCode.Yes) return 1;
      if (choice == DialogResultCode.No) return 2;
      return 0;
    }

    public static int MapPopupResult(DialogResultCode choice, bool timedOut) {
      if (timedOut) return -1;
      int v = (int)choice;
      return (v >= 1 && v <= 7) ? v : 0;
    }

    /// <summary>WshShell.Popup：按 type 低 4 位生成按钮组，seconds &gt; 0 时超时自动关闭并返回 -1。</summary>
    public static int Popup(string title, string text, int seconds, int type, Func<bool> cancel = null) {
      return OnUi<int>(delegate {
        if (cancel != null && cancel()) return 0;
        int group = type & 0x0F;
        List<DialogButtonSpec> btns = new List<DialogButtonSpec>();
        switch (group) {
          case 1: // OK / Cancel
            btns.Add(new DialogButtonSpec("取消", DialogResultCode.Cancel, false));
            btns.Add(new DialogButtonSpec("确定", DialogResultCode.Ok, true));
            break;
          case 2: // Abort / Retry / Ignore
            btns.Add(new DialogButtonSpec("中止", DialogResultCode.Abort, false));
            btns.Add(new DialogButtonSpec("重试", DialogResultCode.Retry, true));
            btns.Add(new DialogButtonSpec("忽略", DialogResultCode.Ignore, false));
            break;
          case 3: // Yes / No / Cancel
            btns.Add(new DialogButtonSpec("否", DialogResultCode.No, false));
            btns.Add(new DialogButtonSpec("取消", DialogResultCode.Cancel, false));
            btns.Add(new DialogButtonSpec("是", DialogResultCode.Yes, true));
            break;
          case 4: // Yes / No
            btns.Add(new DialogButtonSpec("否", DialogResultCode.No, false));
            btns.Add(new DialogButtonSpec("是", DialogResultCode.Yes, true));
            break;
          case 5: // Retry / Cancel
            btns.Add(new DialogButtonSpec("取消", DialogResultCode.Cancel, false));
            btns.Add(new DialogButtonSpec("重试", DialogResultCode.Retry, true));
            break;
          default: // OK
            btns.Add(new DialogButtonSpec("确定", DialogResultCode.Ok, true));
            break;
        }
        DialogWindow d = new DialogWindow(string.IsNullOrEmpty(title) ? "天工" : title, text ?? "", false, null, btns.ToArray(), Math.Max(0, seconds));
        ShowTracked(d, cancel);
        return MapPopupResult(d.Choice, d.TimedOut);
      }, cancel);
    }

    public static bool Ask(string title, string text, string yesText, string noText) {
      return OnUi<bool>(delegate {
        DialogWindow d = new DialogWindow(title, text ?? "", false, null,
          new DialogButtonSpec[] {
            new DialogButtonSpec(noText ?? "否", DialogResultCode.No, false),
            new DialogButtonSpec(yesText ?? "是", DialogResultCode.Yes, true)
          }, 0);
        Prep(d);
        d.ShowDialog();
        return MapAsk(d.Choice);
      });
    }

    /// <summary>三选一：返回 1=确定(主按钮) / 2=次按钮 / 0=取消或关闭。</summary>
    public static int Ask3(string title, string text, string yesText, string noText, string cancelText) {
      return OnUi<int>(delegate {
        DialogWindow d = new DialogWindow(title, text ?? "", false, null,
          new DialogButtonSpec[] {
            new DialogButtonSpec(noText ?? "否", DialogResultCode.No, false),
            new DialogButtonSpec(cancelText ?? "取消", DialogResultCode.Cancel, false),
            new DialogButtonSpec(yesText ?? "确定", DialogResultCode.Yes, true)
          }, 0);
        Prep(d);
        d.ShowDialog();
        return MapAsk3(d.Choice);
      });
    }
  }
}
