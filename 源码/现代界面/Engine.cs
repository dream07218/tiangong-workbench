using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace QmModern {
  #region Win32
  [StructLayout(LayoutKind.Sequential)]
  struct MOUSEINPUT { public int dx; public int dy; public uint mouseData; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }
  [StructLayout(LayoutKind.Sequential)]
  struct KEYBDINPUT { public ushort wVk; public ushort wScan; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }
  [StructLayout(LayoutKind.Explicit)]
  struct INPUTUNION { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
  [StructLayout(LayoutKind.Sequential)]
  struct INPUT { public uint type; public INPUTUNION U; }
  [StructLayout(LayoutKind.Sequential)]
  struct MSLLHOOKSTRUCT { public int ptX; public int ptY; public uint mouseData; public uint flags; public uint time; public IntPtr dwExtraInfo; }
  [StructLayout(LayoutKind.Sequential)]
  struct W32MSG { public IntPtr hwnd; public uint message; public UIntPtr wParam; public IntPtr lParam; public uint time; public int ptX; public int ptY; }

  static class Native {
    public delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", SetLastError = true)]
    public static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);
    [DllImport("user32.dll")]
    public static extern short GetAsyncKeyState(int vKey);
    [DllImport("user32.dll")]
    public static extern bool SetCursorPos(int X, int Y);
    [DllImport("user32.dll")]
    public static extern uint MapVirtualKey(uint uCode, uint uMapType);
    [DllImport("user32.dll")]
    public static extern bool LockWorkStation();
    [DllImport("kernel32.dll")]
    public static extern uint SetThreadExecutionState(uint esFlags);
    [DllImport("winmm.dll")] public static extern uint timeBeginPeriod(uint uMilliseconds);
    [DllImport("winmm.dll")] public static extern uint timeEndPeriod(uint uMilliseconds);
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);
    [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr hhk);
    [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string lpModuleName);
    [DllImport("user32.dll")] public static extern bool PostThreadMessage(uint idThread, uint Msg, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetMessage(out W32MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);
    [DllImport("user32.dll")] public static extern bool TranslateMessage(ref W32MSG lpMsg);
    [DllImport("user32.dll")] public static extern IntPtr DispatchMessage(ref W32MSG lpMsg);

    public static readonly int InputSize = Marshal.SizeOf(typeof(INPUT));

    public static bool IsExtendedKey(int vk) {
      switch (vk) {
        // 方向键、编辑键、小键盘除号/NumLock、右 Ctrl/Alt、Win 键、菜单键、PrintScreen 等需要 KEYEVENTF_EXTENDEDKEY
        case 0x21: case 0x22: case 0x23: case 0x24: case 0x25: case 0x26: case 0x27: case 0x28:
        case 0x2C: case 0x2D: case 0x2E:
        case 0x5B: case 0x5C: case 0x5D:
        case 0x6F: case 0x90: case 0xA3: case 0xA5: return true;
      }
      return false;
    }

    /// <summary>发送整组输入并返回实际注入的事件数量；调用方必须判断是否全部注入成功（0&lt;n&lt;len 为部分成功）。</summary>
    public static uint SendAll(INPUT[] a, out int errorCode) {
      uint n = SendInput((uint)a.Length, a, InputSize);
      errorCode = Marshal.GetLastWin32Error();
      return n;
    }

    /// <summary>部分注入后补发未注入的尾部事件（按键/鼠标的 down+up 序列中即补发抬起），返回补发数量；sender 可注入用于自测。</summary>
    public static int ReleaseRemaining(INPUT[] a, uint inserted, Action<INPUT> sender) {
      if (a == null || sender == null) return 0;
      if (inserted == 0 || inserted >= (uint)a.Length) return 0;
      int sent = 0;
      for (uint i = inserted; i < (uint)a.Length; i++) {
        try { sender(a[i]); sent++; } catch { }
      }
      return sent;
    }

    static void SendOneBestEffort(INPUT ev) {
      try { INPUT[] one = new INPUT[] { ev }; int e; SendAll(one, out e); } catch { }
    }

    /// <summary>发送整组输入；任一事件未注入时先补发剩余抬起事件避免卡键，再抛出带实际注入数量的错误。</summary>
    public static void EnsureAllOrRelease(string action, INPUT[] a, out int errorCode) {
      uint n = SendAll(a, out errorCode);
      if (n == (uint)a.Length) return;
      if (n > 0) ReleaseRemaining(a, n, SendOneBestEffort);
      throw new InvalidOperationException("发送" + action + "失败：仅注入 " + n + "/" + a.Length
        + " 个输入事件，可能被系统或更高完整性级别窗口拦截（Win32 错误码 " + errorCode + "）");
    }

    public static void ThrowInputError(string action, int errorCode) {
      throw new InvalidOperationException("发送" + action + "失败：可能被系统或更高完整性级别窗口拦截（Win32 错误码 " + errorCode + "）");
    }

    /// <summary>发送一次完整按键（按下+抬起）；工具循环用，不抛异常，但部分注入时补发抬起避免卡键。</summary>
    public static void TapKey(int vk) {
      INPUT[] a = new INPUT[2];
      a[0].type = 1;
      a[0].U.ki.wVk = (ushort)vk;
      a[0].U.ki.wScan = (ushort)MapVirtualKey((uint)vk, 0);
      a[0].U.ki.dwFlags = IsExtendedKey(vk) ? 1u : 0u;
      a[1] = a[0];
      a[1].U.ki.dwFlags |= 2u;
      int err;
      uint n = SendAll(a, out err);
      if (n > 0 && n < 2) ReleaseRemaining(a, n, SendOneBestEffort);
    }

    public static void TapKeyChecked(int vk) {
      INPUT[] a = new INPUT[2];
      a[0].type = 1;
      a[0].U.ki.wVk = (ushort)vk;
      a[0].U.ki.wScan = (ushort)MapVirtualKey((uint)vk, 0);
      a[0].U.ki.dwFlags = IsExtendedKey(vk) ? 1u : 0u;
      a[1] = a[0];
      a[1].U.ki.dwFlags |= 2u;
      int err;
      EnsureAllOrRelease("按键", a, out err);
    }

    public static void TapMouse(MouseButtonKind button) {
      uint down, up;
      switch (button) {
        case MouseButtonKind.Right: down = 0x0008u; up = 0x0010u; break;
        case MouseButtonKind.Middle: down = 0x0020u; up = 0x0040u; break;
        default: down = 0x0002u; up = 0x0004u; break;
      }
      INPUT[] a = new INPUT[2];
      a[0].type = 0; a[0].U.mi.dwFlags = down;
      a[1].type = 0; a[1].U.mi.dwFlags = up;
      int err;
      uint n = SendAll(a, out err);
      if (n > 0 && n < 2) ReleaseRemaining(a, n, SendOneBestEffort);
    }

    public static void TapMouseChecked(MouseButtonKind button) {
      uint down, up;
      switch (button) {
        case MouseButtonKind.Right: down = 0x0008u; up = 0x0010u; break;
        case MouseButtonKind.Middle: down = 0x0020u; up = 0x0040u; break;
        default: down = 0x0002u; up = 0x0004u; break;
      }
      INPUT[] a = new INPUT[2];
      a[0].type = 0; a[0].U.mi.dwFlags = down;
      a[1].type = 0; a[1].U.mi.dwFlags = up;
      int err;
      EnsureAllOrRelease("鼠标点击", a, out err);
    }

    /// <summary>发送鼠标滚轮事件（delta 正数向上滚，负数向下滚；Windows 每格 120）。</summary>
    public static void SendWheel(int delta) {
      if (delta == 0) return;
      INPUT[] a = new INPUT[1];
      a[0].type = 0;
      a[0].U.mi.dwFlags = 0x0800u; // MOUSEEVENTF_WHEEL
      a[0].U.mi.mouseData = unchecked((uint)delta);
      int err;
      EnsureAllOrRelease("鼠标滚轮", a, out err);
    }
  }
  #endregion

  public static class Config {
    public static string ThemeName = "dark";
    public static string AccentHex = "";                // 空 = 默认流金（随深浅色适配）
    public static string Pattern = "dots";              // dots / grid / lines / none
    public static string BrandName = "天工";
    public static string BrandMeta = "TIANGONG · AUTOMATION SUITE";
    public static int UiVersion = 4;
    public static int SideWidth = 198;
    public static int ClickerBtn = 0;   // 0 左 1 右
    public static int ClickerMs = 50;
    public static int PagerKey = 34;    // VK_NEXT PageDown
    public static int PagerSec = 5;
    public static int RepeatKey = 70;   // 'F'
    public static int RepeatMs = 50;
    public static int PomoWork = 45;
    public static int PomoBreak = 5;
    public static int JiggleSec = 60;
    public static string Selected = "clicker";
    public static bool UpdateCheckOnStartup = true;
    public static string LoadWarning = "";

    // 测试 / 离屏截图用：可重定向配置文件并禁止读写真实配置
    public static string OverridePath = null;
    public static bool SuppressLoad = false;
    public static bool SuppressSave = false;
    public static bool LastSaveOk = true;
    public static string LastSaveError = "";
    public static Action<string> SaveFailed;

    static DispatcherTimer _saveDebounce;
    static bool _savePending;

    /// <summary>防抖保存：品牌输入、侧栏宽度与工具滑块拖动等高频修改后 350ms 再落盘；应用关闭前调用 FlushPendingSave() 立即写入。</summary>
    public static void SaveDebounced() {
      if (SuppressSave) return;
      if (Application.Current == null) { Save(); return; }
      _savePending = true;
      if (_saveDebounce == null) {
        _saveDebounce = new DispatcherTimer(DispatcherPriority.Background);
        _saveDebounce.Interval = TimeSpan.FromMilliseconds(350);
        _saveDebounce.Tick += delegate { _saveDebounce.Stop(); FlushPendingSave(); };
      }
      _saveDebounce.Stop();
      _saveDebounce.Start();
    }

    public static void FlushPendingSave() {
      if (!_savePending) return;
      if (_saveDebounce != null) _saveDebounce.Stop();
      _savePending = false;
      Save();
    }

    public static void CancelPendingSave() {
      if (_saveDebounce != null) _saveDebounce.Stop();
      _savePending = false;
    }

    static string PathCfg {
      get {
        if (!string.IsNullOrEmpty(OverridePath)) return OverridePath;
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TianGong", "config.ini");
      }
    }

    static string LegacyPathCfg {
      get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "QMacroStudio", "config.ini"); }
    }

    public static string CleanText(string v, int max) {
      if (v == null) return "";
      v = v.Replace("\r", " ").Replace("\n", " ").Replace("\t", " ");
      while (v.IndexOf("  ", StringComparison.Ordinal) >= 0) v = v.Replace("  ", " ");
      v = v.Trim();
      if (v.Length > max) v = v.Substring(0, max).Trim();
      return v;
    }

    public static void ResetAppearance() {
      ThemeName = "dark"; AccentHex = ""; Pattern = "dots";
      BrandName = "天工"; BrandMeta = "TIANGONG · AUTOMATION SUITE"; SideWidth = 198;
    }

    public static void ResetAllForShot() {
      ResetAppearance();
      ClickerBtn = 0; ClickerMs = 50; PagerKey = 34; PagerSec = 5; RepeatKey = 70; RepeatMs = 50;
      PomoWork = 45; PomoBreak = 5; JiggleSec = 60; Selected = "clicker";
      UpdateCheckOnStartup = true;
    }

    static bool ParseConfigFile(string file) {
      UiVersion = 0;
      int recognized = 0;
      foreach (string line in File.ReadAllLines(file)) {
        int i = line.IndexOf('=');
        if (i <= 0) continue;
        string k = line.Substring(0, i).Trim(); string v = line.Substring(i + 1).Trim();
        int n; bool ok = int.TryParse(v, out n);
        switch (k) {
          case "ui_version": if (ok) { UiVersion = n; recognized++; } break;
          case "theme": ThemeName = v == "light" ? "light" : "dark"; recognized++; break;
          case "accent": AccentHex = v.Length == 0 ? "" : (Theme.NormalizeHex(v) ?? AccentHex); recognized++; break;
          case "pattern": if (v == "dots" || v == "grid" || v == "lines" || v == "none") Pattern = v; recognized++; break;
          case "brand": { string bn = CleanText(v, 12); if (bn.Length > 0) BrandName = bn; recognized++; break; }
          case "brand_meta": BrandMeta = CleanText(v, 40); recognized++; break;
          case "side_width": if (ok) SideWidth = Math.Max(176, Math.Min(280, n)); recognized++; break;
          case "clicker_btn": if (ok) ClickerBtn = Math.Max(0, Math.Min(1, n)); recognized++; break;
          case "clicker_ms": if (ok) ClickerMs = Math.Max(5, Math.Min(60000, n)); recognized++; break;
          case "pager_key": if (ok && n > 0 && n < 255) PagerKey = n; recognized++; break;
          case "pager_sec": if (ok) PagerSec = Math.Max(1, Math.Min(3600, n)); recognized++; break;
          case "repeat_key": if (ok && n > 0 && n < 255) RepeatKey = n; recognized++; break;
          case "repeat_ms": if (ok) RepeatMs = Math.Max(5, Math.Min(60000, n)); recognized++; break;
          case "pomo_work": if (ok) PomoWork = Math.Max(1, Math.Min(180, n)); recognized++; break;
          case "pomo_break": if (ok) PomoBreak = Math.Max(1, Math.Min(120, n)); recognized++; break;
          case "jiggle_sec": if (ok) JiggleSec = Math.Max(10, Math.Min(300, n)); recognized++; break;
          case "selected": if (!string.IsNullOrEmpty(v) && Tools.Get(v) != null) Selected = v; recognized++; break;
          case "update_check_on_startup": if (v == "0" || v == "1") UpdateCheckOnStartup = v == "1"; recognized++; break;
        }
      }
      return recognized > 0;
    }

    public static void Load() {
      if (SuppressLoad) return;
      LoadWarning = "";
      try {
        bool migratedFile = false;
        string file = PathCfg;
        if (!File.Exists(file)) {
          if (File.Exists(LegacyPathCfg)) { file = LegacyPathCfg; migratedFile = true; }
          else return;
        }
        bool recoveredFromBak = false;
        string loadError = null;
        try {
          if (!ParseConfigFile(file)) { loadError = "配置为空或没有可识别字段"; ResetAllForShot(); }
        }
        catch (Exception ex) { loadError = ex.Message; ResetAllForShot(); }
        if (loadError != null) {
          string bak = file + ".bak";
          if (File.Exists(bak)) {
            try { if (ParseConfigFile(bak)) recoveredFromBak = true; else ResetAllForShot(); }
            catch { ResetAllForShot(); }
          }
          LoadWarning = recoveredFromBak ? "配置文件损坏，已从备份恢复设置。" : "配置文件读取失败，已使用默认设置。";
        }
        // 旧版默认品牌与年份字样迁移到「天工」；用户自定义的品牌 / 主题 / 色号 / 工具参数原样保留
        bool migratedUi = false;
        if (UiVersion < 4) {
          if (BrandName == "按键精灵") BrandName = "天工";
          if (BrandMeta.IndexOf("QMACRO", StringComparison.OrdinalIgnoreCase) >= 0 || BrandMeta.IndexOf("2014", StringComparison.Ordinal) >= 0) BrandMeta = "TIANGONG · AUTOMATION SUITE";
          UiVersion = 4;
          migratedUi = true;
        }
        if (migratedUi || migratedFile || loadError != null) {
          // 从完好 .bak 恢复后写回主文件时不能把损坏的主文件轮换进 .bak，否则会摧毁唯一的好备份
          // （保留现有 .bak，仅原子替换主文件）；若没有可用备份，则把新写好的有效配置同步成 .bak。
          SaveCore(loadError != null && recoveredFromBak);
          if (loadError != null && !recoveredFromBak) {
            try { File.Copy(PathCfg, PathCfg + ".bak", true); } catch { }
          }
        }
      } catch { LoadWarning = "配置文件读写异常，已使用默认设置。"; }
    }

    public static bool Save() { return SaveCore(false); }

    static bool SaveCore(bool keepExistingBackup) {
      if (SuppressSave) { _savePending = false; return true; }
      if (_saveDebounce != null) _saveDebounce.Stop();
      _savePending = false;
      bool wasOk = LastSaveOk;
      try {
        string cfg = PathCfg;
        Directory.CreateDirectory(Path.GetDirectoryName(cfg));
        string bn = CleanText(BrandName, 12); if (bn.Length == 0) bn = "天工";
        string bm = CleanText(BrandMeta, 40);
        string[] lines = new string[] {
          "ui_version=4", "theme=" + ThemeName, "accent=" + (AccentHex ?? ""), "pattern=" + (Pattern ?? "dots"),
          "brand=" + bn, "brand_meta=" + bm, "side_width=" + SideWidth,
          "clicker_btn=" + ClickerBtn, "clicker_ms=" + ClickerMs,
          "pager_key=" + PagerKey, "pager_sec=" + PagerSec, "repeat_key=" + RepeatKey, "repeat_ms=" + RepeatMs,
          "pomo_work=" + PomoWork, "pomo_break=" + PomoBreak, "jiggle_sec=" + JiggleSec, "selected=" + Selected,
          "update_check_on_startup=" + (UpdateCheckOnStartup ? "1" : "0")
        };
        // 原子写入：先写临时文件，再替换目标并保留 .bak，避免断电/崩溃截断配置
        string tmp = cfg + ".tmp";
        File.WriteAllLines(tmp, lines, new UTF8Encoding(false));
        if (File.Exists(cfg)) {
          try {
            if (keepExistingBackup) File.Replace(tmp, cfg, null, true);
            else File.Replace(tmp, cfg, cfg + ".bak", true);
          }
          catch {
            File.Copy(tmp, cfg, true);
            try { File.Delete(tmp); } catch { }
          }
        } else {
          File.Move(tmp, cfg);
        }
        LastSaveOk = true; LastSaveError = "";
        return true;
      } catch (Exception ex) {
        LastSaveOk = false; LastSaveError = ex.Message;
        Program.Log("Config.Save fail: " + ex.Message);
        if (wasOk) {
          try { Action<string> h = SaveFailed; if (h != null) h(ex.Message); } catch { }
        }
        return false;
      }
    }
  }

  /// <summary>原生工具引擎：同一时刻只运行一个工具；F9 停止。</summary>
  public static class Engine {
    public static volatile string ActiveId = null;
    public static volatile string Phase = "";      // countdown / running / work / break
    public static volatile string RunDesc = "";
    public static volatile string ActiveKind = "tool"; // tool / script
    public static volatile string ActiveScriptName = "";
    public static volatile string ActiveScriptStopKey = "";
    public static volatile string LastScriptName = "";
    public static volatile string LastScriptResult = "";
    public static volatile bool LastScriptOk = true;
    public static bool LockRunning { get { return ActiveId == "lock"; } }
    public static Action<string, string, bool> ScriptDone; // name, result, ok（UI 线程）
    // 宏录制完成结果队列（线程安全：停止录制/关闭窗口时即使停止流程未 Raise，UI 轮询也会消费；不丢失）
    public class RecorderOutcome {
      public string Path;
      public string Message; // "1" 表示没有录制到操作；其他为保存失败说明
      public int Steps;
    }
    static readonly object _recOutcomeLock = new object();
    static readonly Queue<RecorderOutcome> _recOutcomes = new Queue<RecorderOutcome>();
    public static string RecorderDir = "";

    public static void PublishRecorderOutcome(RecorderOutcome outcome) {
      if (outcome == null) return;
      lock (_recOutcomeLock) _recOutcomes.Enqueue(outcome);
      Raise(); // 无条件通知 UI（StopAll 已先推进代次，不再受 Work.finally 代次判断影响）
    }

    public static RecorderOutcome[] TakeRecorderOutcomes() {
      lock (_recOutcomeLock) {
        if (_recOutcomes.Count == 0) return new RecorderOutcome[0];
        RecorderOutcome[] arr = _recOutcomes.ToArray();
        _recOutcomes.Clear();
        return arr;
      }
    }

    static int _gen = 0;
    static int _scriptSeq = 0;                      // 最近一次启动的脚本序号：旧脚本结束后不得覆盖新脚本的状态
    static volatile bool _stop = false;
    static Thread _thread;
    static long _deadline;                          // DateTime.UtcNow.Ticks

    public static Action Changed;                   // UI 线程上触发
    public static Action<string, string, Color, int> Notice; // title, msg, accent, autoCloseSec

    static void Raise() {
      try {
        var d = Application.Current.Dispatcher;
        if (d == null) return;
        if (d.CheckAccess()) { if (Changed != null) Changed(); }
        else d.BeginInvoke(new Action(delegate { if (Changed != null) Changed(); }));
      } catch { }
    }

    public static int RemainSec {
      get {
        double s = (Interlocked.Read(ref _deadline) - DateTime.UtcNow.Ticks) / 1e7;
        if (s < 0) s = 0;
        return (int)Math.Ceiling(s);
      }
    }

    public static string StatusText(string id) {
      if (ActiveId != id) return "空闲";
      if (id == "qscript") return "运行中";
      string ph = Phase;
      if (ph == "countdown") return "即将开始 · " + RemainSec + " 秒";
      if (id == "pomodoro") {
        int r = RemainSec;
        string t = (r / 60).ToString("00") + ":" + (r % 60).ToString("00");
        return (ph == "break" ? "休息中 · " : "专注中 · ") + t;
      }
      if (id == "lock") return ph == "running" ? "正在锁屏…" : "即将锁屏 · " + RemainSec + " 秒";
      return "运行中 · " + RunDesc;
    }

    public static string ShortText {
      get {
        string id = ActiveId; if (id == null) return "";
        if (ActiveKind == "script") return "脚本 · " + ActiveScriptName + " · 运行中";
        return Tools.Name(id) + " · " + StatusText(id);
      }
    }

    /// <summary>用内置 Q 语言解释器运行脚本（后台线程）。initialVars 传入文档 UserVar 当前值，避免用代码里的默认值覆盖用户参数。</summary>
    public static void StartScript(string name, string code, int repeatType, int repeatNumber, string scriptDir, string stopKeyName, IDictionary<string, object> initialVars = null) {
      StopAll();
      // 先推进脚本序号，旧脚本线程即使刚好结束也不能覆盖本次启动的状态
      int seq = Interlocked.Increment(ref _scriptSeq);
      int g = Interlocked.Increment(ref _gen);
      _stop = false;
      ActiveKind = "script"; ActiveScriptName = name; ActiveScriptStopKey = stopKeyName ?? "";
      ActiveId = "qscript"; Phase = "running"; RunDesc = "";
      LastScriptName = name; LastScriptResult = ""; LastScriptOk = true;
      Thread t = new Thread(delegate () {
        Native.timeBeginPeriod(1);
        Win32ScriptHost host = null;
        string result = "执行完成"; bool ok = true;
        try {
          host = new Win32ScriptHost(delegate { return Stop(g); });
          host.ScriptDirectory = scriptDir ?? "";
          QInterpreter it = initialVars != null ? new QInterpreter(code, host, initialVars) : new QInterpreter(code, host);
          it.RepeatType = repeatType; it.RepeatNumber = repeatNumber;
          it.TraceSink = delegate (string tx) { Program.Log("Q Trace: <" + (tx == null ? 0 : tx.Length) + " chars>"); };
          it.Run();
        } catch (QStopException) { result = "已手动停止"; }
        catch (QEndScriptException) { result = "脚本执行结束"; }
        catch (QError qe) { result = "第 " + qe.Line + " 行：" + qe.Message; ok = false; }
        catch (Exception ex) { result = "内部错误：" + ex.Message; ok = false; }
        finally {
          // 脚本异常/手动停止时释放 KeyDown 后尚未 KeyUp 的按键，避免系统按键卡住
          if (host != null) { try { host.ReleaseHeldKeys(); } catch { } }
          Native.timeEndPeriod(1);
        }
        if (Volatile.Read(ref _gen) == g) {
          ActiveKind = "tool"; ActiveScriptName = ""; ActiveScriptStopKey = "";
          ActiveId = null; Phase = ""; RunDesc = "";
        }
        // 仅当它仍是最新一次脚本运行时才发布结果：可能已被 StopAll 停止（_gen 已推进，结果仍需显示），
        // 但若已经启动了新脚本（_scriptSeq 已推进）则不能覆盖新脚本的状态。
        if (Volatile.Read(ref _scriptSeq) == seq) {
          LastScriptResult = result; LastScriptOk = ok; LastScriptName = name;
          Raise();
          try {
            var d = Application.Current != null ? Application.Current.Dispatcher : null;
            if (d != null) d.BeginInvoke(new Action(delegate { if (ScriptDone != null) ScriptDone(name, result, ok); }));
          } catch { }
        }
      }, 4 * 1024 * 1024);
      t.IsBackground = true; t.Name = "qscript";
      _thread = t;
      t.Start();
      Raise();
      Program.Log("Engine.StartScript " + name);
    }

    public static void SetDeadlineForShot(double seconds) { Interlocked.Exchange(ref _deadline, DateTime.UtcNow.AddSeconds(seconds).Ticks); }

    public static void Start(string id) {
      StopAll();
      int g = Interlocked.Increment(ref _gen);
      _stop = false;
      // 先算好运行描述（在主线程读配置）
      string desc;
      switch (id) {
        case "clicker": desc = (Config.ClickerBtn == 0 ? "左键" : "右键") + " · 每 " + Config.ClickerMs + " ms"; break;
        case "pager": desc = Tools.VkName(Config.PagerKey) + " · 每 " + Config.PagerSec + " 秒"; break;
        case "repeat": desc = Tools.VkName(Config.RepeatKey) + " · 每 " + Config.RepeatMs + " ms（按住生效）"; break;
        case "nosleep": desc = "屏幕保持常亮"; break;
        case "recorder": desc = "录制中 · 按 F9 结束并生成脚本"; break;
        case "picker": desc = "取色中 · 左键坐标 / 右键颜色 / Esc 取消"; break;
        case "jiggle": desc = "每 " + Config.JiggleSec + " 秒轻挪鼠标 1 像素"; break;
        case "ruler": desc = "标尺中 · 拖拽框选 / 右键复制 / Esc 取消"; break;
        default: desc = ""; break;
      }
      RunDesc = desc;
      ActiveId = id;
      Phase = (id == "clicker" || id == "pager" || id == "lock") ? "countdown" : (id == "pomodoro" ? "work" : "running");
      if (id == "clicker" || id == "pager" || id == "lock") Interlocked.Exchange(ref _deadline, DateTime.UtcNow.AddMilliseconds(2500).Ticks);
      if (id == "pomodoro") Interlocked.Exchange(ref _deadline, DateTime.UtcNow.AddMinutes(Config.PomoWork).Ticks);
      Thread t = new Thread(delegate () { Work(id, g); });
      t.IsBackground = true;
      t.Name = "tool-" + id;
      _thread = t;
      t.Start();
      Raise();
      Program.Log("Engine.Start " + id);
    }

    /// <summary>当前代次是否应立即停止：显式停止，或已启动新一代工具（旧线程即使遇到 _stop 复位也不能复活）。</summary>
    public static bool Stop(int g) {
      return _stop || Volatile.Read(ref _gen) != g;
    }

    static bool IsUiThread() {
      try { return Application.Current != null && Application.Current.Dispatcher.CheckAccess(); }
      catch { return false; }
    }

    public static void StopAll() {
      string was = ActiveId;
      if (was != null) Program.Log("Engine.StopAll (was " + was + ")");
      // 先推进代次：所有旧线程立即失效，随后即使 _stop 被下一代复位也不会继续跑
      Interlocked.Increment(ref _gen);
      _stop = true;
      Thread t = _thread;
      _thread = null;
      // 关闭脚本线程可能正卡着的模态对话框（MessageBox/InputBox/Popup）
      try { QDialogs.CloseScriptDialogs(); } catch { }
      // 取色器 / 标尺在 UI 线程上弹模态覆盖层，后台线程正等 UI 消息循环；UI 线程上停止时不能 Join（会卡界面甚至死锁）
      if (t != null && t != Thread.CurrentThread && !IsUiThread()) {
        try { t.Join(120); } catch { }
      }
      bool had = ActiveId != null;
      ActiveKind = "tool"; ActiveScriptName = ""; ActiveScriptStopKey = "";
      ActiveId = null; Phase = ""; RunDesc = "";
      if (had) Raise();
    }

    /// <summary>关闭窗口时使用：停止录制宏并有界等待录制线程完成落盘（最多 timeoutMs），避免丢失最后一段录制。</summary>
    public static void StopAndWaitForRecorder(int timeoutMs) {
      if (ActiveId != "recorder") return;
      Thread t = _thread;
      StopAll();
      if (t != null && t != Thread.CurrentThread) {
        try { t.Join(Math.Max(1, timeoutMs)); } catch { }
      }
    }

    /// <summary>关闭窗口时使用：停止 Q 脚本并等待脚本线程退出释放按住的按键；超时后由 Closed 兜底强制释放。</summary>
    public static void StopAndWaitForScript(int timeoutMs) {
      if (ActiveId != "qscript") return;
      Thread t = _thread;
      StopAll();
      try { Win32ScriptHost.ForceReleaseAllHeldKeys(); } catch { }
      if (t != null && t != Thread.CurrentThread) {
        try { t.Join(Math.Max(1, timeoutMs)); } catch { }
      }
      try { Win32ScriptHost.ForceReleaseAllHeldKeys(); } catch { }
    }

    /// <summary>异步版本：在后台等待线程退出，避免关闭窗口时阻塞 UI 线程；completed 在线程退出/超时后调用（可能在后台线程）。</summary>
    public static void StopScriptAndWaitAsync(int timeoutMs, Action<bool> completed) {
      if (ActiveId != "qscript") { if (completed != null) completed(true); return; }
      Thread t = _thread;
      StopAll();
      Thread w = new Thread(delegate () {
        bool exited = false;
        try {
          if (t == null || t == Thread.CurrentThread) exited = true;
          else exited = t.Join(Math.Max(1, timeoutMs));
        } catch { }
        try { Win32ScriptHost.ForceReleaseAllHeldKeys(); } catch { }
        if (completed != null) { try { completed(exited); } catch { } }
      });
      w.IsBackground = true;
      w.Name = "tg-close-script";
      w.Start();
    }

    public static void StopRecorderAndWaitAsync(int timeoutMs, Action<bool> completed) {
      if (ActiveId != "recorder") { if (completed != null) completed(true); return; }
      Thread t = _thread;
      StopAll();
      Thread w = new Thread(delegate () {
        bool exited = false;
        try {
          if (t == null || t == Thread.CurrentThread) exited = true;
          else exited = t.Join(Math.Max(1, timeoutMs));
        } catch { }
        if (completed != null) { try { completed(exited); } catch { } }
      });
      w.IsBackground = true;
      w.Name = "tg-close-recorder";
      w.Start();
    }

    static void Work(string id, int g) {
      Native.timeBeginPeriod(1);
      try {
        switch (id) {
          case "clicker": ClickerLoop(g); break;
          case "pager": PagerLoop(g); break;
          case "lock": LockLoop(g); break;
          case "repeat": RepeatLoop(g); break;
          case "nosleep": NoSleepLoop(g); break;
          case "pomodoro": PomodoroLoop(g); break;
          case "recorder": RecorderLoop(g); break;
          case "picker": PickerLoop(g); break;
          case "jiggle": JiggleLoop(g); break;
          case "ruler": RulerLoop(g); break;
        }
      } finally {
        Native.timeEndPeriod(1);
        if (Volatile.Read(ref _gen) == g) {
          ActiveId = null; Phase = ""; RunDesc = "";
          Raise();
        }
      }
    }

    static bool Countdown(int g) {
      long dl = Interlocked.Read(ref _deadline);
      while (!Stop(g) && DateTime.UtcNow.Ticks < dl) Thread.Sleep(15);
      if (Stop(g)) return false;
      Phase = "running";
      Raise();
      return true;
    }

    static void ClickerLoop(int g) {
      if (!Countdown(g)) return;
      MouseButtonKind button = Config.ClickerBtn == 1 ? MouseButtonKind.Right : MouseButtonKind.Left;
      int interval = Math.Max(5, Config.ClickerMs);
      Stopwatch sw = Stopwatch.StartNew();
      double next = 0;
      while (!Stop(g)) {
        Native.TapMouse(button);
        next += interval;
        double wait = next - sw.Elapsed.TotalMilliseconds;
        if (wait < 0) { next = sw.Elapsed.TotalMilliseconds; wait = 0; }
        while (!Stop(g) && wait > 0) {
          int sl = wait > 4 ? 4 : (int)Math.Ceiling(wait);
          Thread.Sleep(sl);
          wait = next - sw.Elapsed.TotalMilliseconds;
        }
      }
    }

    static void PagerLoop(int g) {
      if (!Countdown(g)) return;
      int vk = Config.PagerKey;
      int interval = Math.Max(1, Config.PagerSec) * 1000;
      Stopwatch sw = Stopwatch.StartNew();
      double next = 0;
      while (!Stop(g)) {
        Native.TapKey(vk);
        next += interval;
        double wait = next - sw.Elapsed.TotalMilliseconds;
        if (wait < 0) { next = sw.Elapsed.TotalMilliseconds; wait = 0; }
        while (!Stop(g) && wait > 0) {
          int sl = wait > 50 ? 50 : (int)Math.Ceiling(wait);
          Thread.Sleep(sl);
          wait = next - sw.Elapsed.TotalMilliseconds;
        }
      }
    }

    static void LockLoop(int g) {
      if (!Countdown(g)) return;
      Native.LockWorkStation();
    }

    static void RepeatLoop(int g) {
      int vk = Config.RepeatKey;
      int interval = Math.Max(10, Config.RepeatMs);
      Stopwatch sw = Stopwatch.StartNew();
      double last = -100000;
      while (!Stop(g)) {
        bool down = (Native.GetAsyncKeyState(vk) & 0x8000) != 0;
        if (down && sw.Elapsed.TotalMilliseconds - last >= interval) {
          Native.TapKey(vk);
          last = sw.Elapsed.TotalMilliseconds;
        }
        Thread.Sleep(5);
      }
    }

    static void NoSleepLoop(int g) {
      while (!Stop(g)) {
        Native.SetThreadExecutionState(0x80000000u | 0x00000001u | 0x00000002u);
        for (int i = 0; i < 60 && !Stop(g); i++) Thread.Sleep(500);
      }
      Native.SetThreadExecutionState(0x80000000u);
    }

    static void PomodoroLoop(int g) {
      int workMin = Math.Max(1, Config.PomoWork);
      int breakMin = Math.Max(1, Config.PomoBreak);
      bool isWork = true;
      Phase = "work";
      Interlocked.Exchange(ref _deadline, DateTime.UtcNow.AddMinutes(workMin).Ticks);
      Raise();
      while (!Stop(g)) {
        if (DateTime.UtcNow.Ticks >= Interlocked.Read(ref _deadline)) {
          Action<string, string, Color, int> n = Notice;
          if (isWork) {
            isWork = false;
            Phase = "break";
            Interlocked.Exchange(ref _deadline, DateTime.UtcNow.AddMinutes(breakMin).Ticks);
            if (n != null) n("该休息一下了", "你已连续专注 " + workMin + " 分钟。\r\n起身活动、远眺 " + breakMin + " 分钟吧。", Hex("#E86A78"), 20);
          } else {
            isWork = true;
            Phase = "work";
            Interlocked.Exchange(ref _deadline, DateTime.UtcNow.AddMinutes(workMin).Ticks);
            if (n != null) n("休息结束", "休息 " + breakMin + " 分钟完毕，继续专注下一轮。", Hex("#45C79B"), 10);
          }
          Raise();
        }
        Thread.Sleep(120);
      }
    }

    static void JiggleLoop(int g) {
      int interval = Math.Max(10, Config.JiggleSec) * 1000;
      Stopwatch sw = Stopwatch.StartNew();
      double next = interval;
      while (!Stop(g)) {
        double wait = next - sw.Elapsed.TotalMilliseconds;
        if (wait > 0) {
          Thread.Sleep(wait > 100 ? 100 : (int)Math.Ceiling(wait));
          continue;
        }
        // 用户正在按鼠标键时不挪动，避免干扰拖拽 / 选择
        bool down = (Native.GetAsyncKeyState(1) & 0x8000) != 0 || (Native.GetAsyncKeyState(2) & 0x8000) != 0;
        if (!down) {
          int x, y; CursorPos(out x, out y);
          if (Native.SetCursorPos(x + 1, y)) {
            Thread.Sleep(60);
            int nx, ny; CursorPos(out nx, out ny);
            if (nx == x + 1 && ny == y) Native.SetCursorPos(x, y);
          }
        }
        next += interval;
        if (next < sw.Elapsed.TotalMilliseconds) next = sw.Elapsed.TotalMilliseconds + interval;
      }
    }

    static void RulerLoop(int g) {
      RulerResult res = null;
      try {
        Application app = Application.Current;
        if (app != null) {
          Func<RulerResult> fn = delegate { return ScreenRuler.Measure(delegate { return Stop(g); }); };
          object o = app.Dispatcher.Invoke((Delegate)fn);
          res = o as RulerResult;
        }
      } catch (Exception ex) { Program.Log("RulerLoop err: " + ex.Message); }
      if (res != null && res.Copied) {
        Action<string, string, Color, int> n = Notice;
        if (n != null) {
          if (res.ClipboardOk)
            n("已复制尺寸", res.Text + " px\r\n已复制到剪贴板，可直接粘贴。", Theme.Accent.Color, 3);
          else
            n("测量完成 · 复制失败", res.Text + " px\r\n复制到剪贴板失败（剪贴板可能被其他程序占用），请重新测量后再右键复制。", Theme.Warn.Color, 3);
        }
      }
    }

    static void PickerLoop(int g) {
      PickResult res = null;
      try {
        Application app = Application.Current;
        if (app != null) {
          Func<PickResult> fn = delegate { return ScreenPicker.Pick(delegate { return Stop(g); }); };
          object o = app.Dispatcher.Invoke((Delegate)fn);
          res = o as PickResult;
        }
      } catch (Exception ex) { Program.Log("PickerLoop err: " + ex.Message); }
      if (res != null && res.Copied) {
        Action<string, string, Color, int> n = Notice;
        if (n != null) {
          if (res.ClipboardOk)
            n("已复制" + res.Kind, res.Message + "\r\n已复制到剪贴板，可直接粘贴。", Theme.Accent.Color, 3);
          else
            n("已选取" + res.Kind + " · 复制失败", res.Message + "\r\n复制到剪贴板失败（剪贴板可能被其他程序占用），请重新选取后再复制。", Theme.Warn.Color, 3);
        }
      }
    }

    static void RecorderLoop(int g) {
      MacroSession sess = new MacroSession();
      bool[] prev = new bool[256];
      for (int vk = 7; vk < 255; vk++) prev[vk] = (Native.GetAsyncKeyState(vk) & 0x8000) != 0;
      bool prevL = (Native.GetAsyncKeyState(1) & 0x8000) != 0;
      bool prevR = (Native.GetAsyncKeyState(2) & 0x8000) != 0;
      bool prevM = (Native.GetAsyncKeyState(4) & 0x8000) != 0;
      ConcurrentQueue<int> wheelEvents = new ConcurrentQueue<int>();
      WheelRecorder wheelRec = WheelRecorder.TryStart(wheelEvents);
      try {
        while (!Stop(g)) {
          for (int vk = 7; vk < 255; vk++) {
            if (vk >= 160 && vk <= 165) continue;                  // 左右修饰键统一由 16/17/18 记录，避免重复
            bool down = (Native.GetAsyncKeyState(vk) & 0x8000) != 0;
            if (down == prev[vk]) continue;
            prev[vk] = down;
            if (vk == 0x77 || vk == 0x78 || vk == 0x7B) continue;   // 忽略 F8 / F9 / F12 控制键
            if (down) sess.KeyDown(vk); else sess.KeyUp(vk);
          }
          bool l = (Native.GetAsyncKeyState(1) & 0x8000) != 0;
          if (l != prevL) {
            prevL = l;
            if (l) { int x, y; CursorPos(out x, out y); sess.LeftClick(x, y); }
          }
          bool r = (Native.GetAsyncKeyState(2) & 0x8000) != 0;
          if (r != prevR) {
            prevR = r;
            if (r) { int x, y; CursorPos(out x, out y); sess.RightClick(x, y); }
          }
          bool m = (Native.GetAsyncKeyState(4) & 0x8000) != 0;
          if (m != prevM) {
            prevM = m;
            if (m) { int x, y; CursorPos(out x, out y); sess.MiddleClick(x, y); }
          }
          int delta;
          while (wheelEvents.TryDequeue(out delta)) sess.Wheel(delta);
          Thread.Sleep(4);
        }
      } finally {
        if (wheelRec != null) { try { wheelRec.Dispose(); } catch { } }
        int lateDelta;
        while (wheelEvents.TryDequeue(out lateDelta)) sess.Wheel(lateDelta);
        RecorderOutcome outcome = new RecorderOutcome();
        try {
          sess.ReleaseHeldModifiers(); // 停止时仍按住的 Ctrl/Shift/Alt 等补 KeyUp，防止回放卡修饰键
          if (sess.ActionCount == 0) {
            outcome.Message = "1";
          } else {
            // 后台线程不触碰 WPF Application.Current/MainWindow；回退目录固定为程序所在目录下的「脚本库」
            string dir = !string.IsNullOrEmpty(RecorderDir) ? RecorderDir : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "脚本库");
            outcome.Steps = sess.ActionCount;
            outcome.Path = MacroSession.SaveScript(dir, sess);
          }
        } catch (Exception ex) {
          Program.Log("Recorder save err: " + ex.Message);
          outcome.Message = "保存失败：" + ex.Message;
          outcome.Path = null;
        }
        PublishRecorderOutcome(outcome);
      }
    }

    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X; public int Y; }
    static void CursorPos(out int x, out int y) {
      POINT p; GetCursorPos(out p); x = p.X; y = p.Y;
    }

    static Color Hex(string h) { return (Color)ColorConverter.ConvertFromString(h); }
  }

  /// <summary>低级鼠标钩子线程：捕获垂直滚轮 WM_MOUSEWHEEL，把带符号 delta 入队供录制线程写入脚本。</summary>
  sealed class WheelRecorder : IDisposable {
    readonly ConcurrentQueue<int> _queue;
    Thread _thread;
    uint _tid;
    IntPtr _hook;
    Native.LowLevelMouseProc _proc;
    readonly ManualResetEventSlim _ready = new ManualResetEventSlim(false);

    WheelRecorder(ConcurrentQueue<int> queue) { _queue = queue; }

    public static WheelRecorder TryStart(ConcurrentQueue<int> queue) {
      try {
        WheelRecorder wr = new WheelRecorder(queue);
        Thread t = new Thread(wr.Loop);
        t.IsBackground = true;
        t.Name = "tg-wheel-hook";
        wr._thread = t;
        t.Start();
        if (!wr._ready.Wait(800)) { wr.Dispose(); return null; }
        if (wr._hook == IntPtr.Zero) { wr.Dispose(); return null; }
        return wr;
      } catch { return null; }
    }

    void Loop() {
      try {
        _tid = Native.GetCurrentThreadId();
        _proc = HookProc;
        _hook = Native.SetWindowsHookEx(14 /* WH_MOUSE_LL */, _proc, Native.GetModuleHandle(null), 0);
        _ready.Set();
        if (_hook == IntPtr.Zero) return;
        W32MSG msg;
        while (Native.GetMessage(out msg, IntPtr.Zero, 0, 0) > 0) {
          Native.TranslateMessage(ref msg);
          Native.DispatchMessage(ref msg);
        }
      } catch { try { _ready.Set(); } catch { } }
      finally {
        if (_hook != IntPtr.Zero) { try { Native.UnhookWindowsHookEx(_hook); } catch { } _hook = IntPtr.Zero; }
      }
    }

    IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam) {
      try {
        if (nCode >= 0 && wParam.ToInt32() == 0x020A) {
          MSLLHOOKSTRUCT hs = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(MSLLHOOKSTRUCT));
          int delta = (short)((hs.mouseData >> 16) & 0xFFFF);
          if (delta != 0) _queue.Enqueue(delta);
        }
      } catch { }
      return Native.CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    public void Dispose() {
      try { uint tid = _tid; if (tid != 0) Native.PostThreadMessage(tid, 0x0012 /* WM_QUIT */, IntPtr.Zero, IntPtr.Zero); } catch { }
      try { if (_thread != null && _thread.IsAlive && _thread != Thread.CurrentThread) _thread.Join(1000); } catch { }
      try { if (_hook != IntPtr.Zero) { Native.UnhookWindowsHookEx(_hook); _hook = IntPtr.Zero; } } catch { }
      try { _ready.Dispose(); } catch { }
    }
  }
  /// <summary>内置工具元数据与按键名称表。</summary>
  public static class Tools {
    public class Def { public string Id, Name, Desc, Glyph; public Color Accent; }
    public static readonly Def[] All = new Def[] {
      new Def { Id="clicker",  Name="连点器 Pro",     Desc="左键 / 右键疯狂连点，间隔精确到毫秒", Glyph="mouse-pointer-click", Accent=Theme.ToolAccent[0] },
      new Def { Id="pager",    Name="自动翻页阅读器", Desc="定时替按翻页键，看文档、小说不用手",   Glyph="book-open-text", Accent=Theme.ToolAccent[1] },
      new Def { Id="repeat",   Name="键盘连发器",     Desc="按住某个键即自动连发，无需狂敲",       Glyph="repeat-2", Accent=Theme.ToolAccent[2] },
      new Def { Id="nosleep",  Name="防休眠助手",     Desc="保持屏幕常亮，下载、挂机不再锁屏",     Glyph="sun-medium", Accent=Theme.ToolAccent[3] },
      new Def { Id="pomodoro", Name="番茄钟休息提醒", Desc="专注计时 + 到点弹窗提醒，劳逸结合",     Glyph="timer", Accent=Theme.ToolAccent[4] },
      new Def { Id="lock",     Name="一键锁屏",       Desc="3 秒倒计时后立即锁屏，离开随手按",     Glyph="lock-keyhole", Accent=Theme.ToolAccent[5] },
      new Def { Id="recorder", Name="宏录制器",       Desc="录制鼠标点击与键盘按键，自动生成可编辑 Q 脚本", Glyph="circle-dot", Accent=Theme.ToolAccent[6] },
      new Def { Id="picker",   Name="屏幕取色器",     Desc="全屏取色与坐标拾取，左键坐标 / 右键色值", Glyph="pipette", Accent=Theme.ToolAccent[7] },
      new Def { Id="jiggle",   Name="鼠标防挂机",     Desc="每隔几十秒轻挪鼠标 1 像素，挂机、开会不掉线", Glyph="mouse", Accent=Theme.ToolAccent[8] },
      new Def { Id="ruler",    Name="屏幕标尺",       Desc="拖拽框选屏幕区域，测像素尺寸并复制结果", Glyph="ruler", Accent=Theme.ToolAccent[9] }
    };

    public static Def Get(string id) {
      foreach (Def d in All) if (d.Id == id) return d;
      return null;
    }
    public static string Name(string id) { Def d = Get(id); return d == null ? id : d.Name; }
    public static Color AccentOf(string id) { Def d = Get(id); return d == null ? Theme.ToolAccent[0] : d.Accent; }

    public static string VkName(int vk) {
      switch (vk) {
        case 0x22: return "PageDown";
        case 0x21: return "PageUp";
        case 0x28: return "↓";
        case 0x26: return "↑";
        case 0x20: return "空格";
        case 0x0D: return "回车";
      }
      if (vk >= 0x30 && vk <= 0x5A) return ((char)vk).ToString();
      return "VK" + vk;
    }
  }
}