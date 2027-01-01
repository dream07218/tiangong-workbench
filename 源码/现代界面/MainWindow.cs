using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Win32;
using Path = System.IO.Path;

namespace QmModern {
  public class MainWindow : Window {
    public string ScriptDir { get; private set; }
    public string BuiltinScriptDir { get { return Path.Combine(BaseDir, "脚本库"); } }
    public bool UsingUserScriptDir {
      get { return !string.Equals(ScriptDir, BuiltinScriptDir, StringComparison.OrdinalIgnoreCase); }
    }
    public static string BaseDir {
      get { return Path.GetDirectoryName(Process.GetCurrentProcess().MainModule.FileName); }
    }

    public Grid Root;
    Grid _bodyHost;
    TextBlock _title, _sub, _kicker, _engineState, _engineSub;
    ContentControl _rightHost;
    ToolsPage _tools; LibraryPage _library; SettingsPage _settings; EditorPage _editor; AppearancePage _appearance;
    RadioButton _navTools, _navLibrary, _navAppearance, _navSettings;
    ColumnDefinition _sideCol;
    TextBlock _brandName, _brandMeta;
    Rectangle _brandSep;
    Ellipse _engineDot;
    bool _navSync;
    string _page = "";
    DispatcherTimer _poll;
    HudWindow _hud;
    IntPtr _hwnd;
    bool _hkF8 = true, _hkF9 = true;
    string _lastHotkeyWarning = "";
    Button _themeBtn, _maxBtn;
    public string SelectedTool = "clicker";

    // 脚本热键
    Dictionary<int, string> _scriptHotkeyPaths = new Dictionary<int, string>();
    Dictionary<string, int> _scriptHotkeyIds = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    Dictionary<int, int> _scriptHotkeyVks = new Dictionary<int, int>(); // id -> 已注册的功能键 VK
    Dictionary<string, string> _scriptHotkeyStatus = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); // 脚本路径 -> 热键注册状态
    int _nextScriptHk = 100;
    int _stopHotkeyVk = 0; // 当前注册的脚本停止热键（id = 3）
    const int HkIdScriptStop = 3;
    string _lastStopHotkeyWarning = "";
    bool _recorderHotkeysSuspended = false;
    bool _skipClosePrompt = false;
    bool _forceClose = false;
    bool _closeWaitStarted = false;
    bool _configFailNotified = false;

    public MainWindow() {
      Config.Load();
      Config.SaveFailed = OnConfigSaveFailed;
      InitScriptDirectory();
      Engine.RecorderDir = ScriptDir;
      if (Tools.Get(Config.Selected) == null || Config.Selected == "lock" || Config.Selected == "picker" || Config.Selected == "recorder" || Config.Selected == "ruler") Config.Selected = "clicker";
      SelectedTool = Config.Selected;
      Theme.Apply(Config.ThemeName != "light");

      Title = DisplayBrandName() + " · 自动化工作台";
      Rect wa = SystemParameters.WorkArea;
      MinWidth = 920; MinHeight = 540;
      Width = Math.Max(MinWidth, Math.Min(1240, wa.Width - 24));
      Height = Math.Max(MinHeight, Math.Min(790, wa.Height - 24));
      WindowStartupLocation = WindowStartupLocation.CenterScreen;
      WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.CanResize;
      Background = Theme.Bg0;
      UseLayoutRounding = true; SnapsToDevicePixels = true;
      FontFamily = new FontFamily(Ui.UiFont);
      FontSize = 13;
      TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);

      WindowChrome chrome = new WindowChrome();
      chrome.CaptionHeight = 0; chrome.ResizeBorderThickness = new Thickness(6);
      chrome.GlassFrameThickness = new Thickness(0); chrome.CornerRadius = new CornerRadius(0);
      chrome.UseAeroCaptionButtons = false;
      WindowChrome.SetWindowChrome(this, chrome);

      BuildUi();
      Engine.Changed = delegate { SyncEngine(); };
      Engine.ScriptDone = delegate (string name, string result, bool ok) {
        if (_library != null) _library.SyncEngine();
        if (_editor != null) _editor.SyncEngine();
        if (!ok) {
          ShowNotice("脚本运行出错", "脚本「" + name + "」运行失败：\r\n" + result + "\r\n\r\n详细信息已写入日志。", Theme.Danger.Color, 9);
        }
      };

      Closing += delegate (object s, CancelEventArgs e) {
        if (!_forceClose && !_skipClosePrompt && _editor != null && _page == "editor" && !_editor.TryLeave()) { e.Cancel = true; return; }
        // 关闭窗口前先停止正在运行的 Q 脚本/录制并等待其释放按住的按键；等待放在后台线程，避免阻塞 UI 线程
        string active = Engine.ActiveId;
        if (!_forceClose && (active == "recorder" || active == "qscript")) {
          if (_closeWaitStarted) { e.Cancel = true; return; }
          _closeWaitStarted = true;
          e.Cancel = true;
          bool stopRecorder = active == "recorder";
          Action<bool> done = delegate (bool exited) {
            try {
              Dispatcher.BeginInvoke(new Action(delegate {
                _forceClose = true;
                Config.FlushPendingSave();
                Close();
              }));
            } catch { }
          };
          try {
            if (stopRecorder) Engine.StopRecorderAndWaitAsync(3000, done);
            else Engine.StopScriptAndWaitAsync(1500, done);
          } catch {
            _closeWaitStarted = false;
            _forceClose = true;
            Config.FlushPendingSave();
          }
          return;
        }
        Config.FlushPendingSave();
      };
      Loaded += OnLoaded;
      StateChanged += OnStateChanged;
      try { SystemParameters.StaticPropertyChanged += OnSystemParametersChanged; } catch { }
      Closed += delegate {
        try { SystemParameters.StaticPropertyChanged -= OnSystemParametersChanged; } catch { }
        try {
          if (_hwnd != IntPtr.Zero) {
            Native.UnregisterHotKey(_hwnd, 1); Native.UnregisterHotKey(_hwnd, 2);
            foreach (int id in _scriptHotkeyPaths.Keys) Native.UnregisterHotKey(_hwnd, id);
            if (_stopHotkeyVk != 0) Native.UnregisterHotKey(_hwnd, HkIdScriptStop);
          }
        } catch { }
        Engine.StopAll();
        try { Win32ScriptHost.ForceReleaseAllHeldKeys(); } catch { }
        Config.SaveFailed = null;
      };
    }

    bool _hcSyncPending = false;
    /// <summary>Windows 高对比度在运行期间切换时即时重刷主题、页面与图标牌，不需要重启。</summary>
    void OnSystemParametersChanged(object sender, PropertyChangedEventArgs e) {
      if (_hcSyncPending) return;
      bool hc = false;
      try { hc = SystemParameters.HighContrast; } catch { }
      if (hc == Theme.IsHighContrast) return;
      _hcSyncPending = true;
      Dispatcher.BeginInvoke(new Action(delegate {
        _hcSyncPending = false;
        bool now = false;
        try { now = SystemParameters.HighContrast; } catch { }
        if (now == Theme.IsHighContrast) return;
        ApplyAppearance(false);
        if (_library != null) _library.Reload();
        if (_settings != null) _settings.SyncStats();
        ShowNotice("外观已同步", now ? "已切换到 Windows 高对比度配色。" : "已退出 Windows 高对比度配色，恢复当前主题。", Theme.Emphasis.Color, 4);
      }), DispatcherPriority.Normal);
    }

    void OnConfigSaveFailed(string msg) {
      if (_configFailNotified || _skipClosePrompt) return;
      _configFailNotified = true;
      try {
        Dispatcher.BeginInvoke(new Action(delegate {
          ShowNotice("设置保存失败", "无法写入配置文件：" + msg + "\r\n本次运行的修改暂存在内存中，请检查磁盘空间与目录权限。", Theme.Danger.Color, 7);
        }));
      } catch { }
    }

    #region 界面构建
    /// <summary>全用户安装（Program Files 或 HKLM 登记且安装位置匹配）时脚本库不可写：回退到当前用户可写的 LocalAppData 目录并播种内置脚本。</summary>
    void InitScriptDirectory() {
      string builtin = BuiltinScriptDir;
      if (!IsAllUsersInstalledAt(BaseDir) && CanWriteScriptDir(builtin)) {
        ScriptDir = builtin;
        return;
      }
      string userDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TianGong", "脚本库");
      try {
        Directory.CreateDirectory(userDir);
        SeedScripts(builtin, userDir);
      } catch (Exception ex) {
        Program.Log("InitScriptDirectory seed warn: " + ex.Message);
      }
      ScriptDir = userDir;
    }

    /// <summary>判断程序是否属于全用户安装：管理员写 Program Files 时也不能把用户脚本写进共享目录，避免跨账户泄露或写入失败。</summary>
    static bool IsAllUsersInstalledAt(string baseDir) {
      try {
        string cur = Path.GetFullPath(baseDir).TrimEnd('\\');
        using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\TianGongWorkbench", false)) {
          if (k != null) {
            string scope = k.GetValue("TianGongScope") as string;
            string loc = k.GetValue("InstallLocation") as string;
            if (string.Equals(scope, "all", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(loc)) {
              try {
                if (string.Equals(Path.GetFullPath(loc).TrimEnd('\\'), cur, StringComparison.OrdinalIgnoreCase)) return true;
              } catch { }
            }
          }
        }
        string[] roots = new string[] {
          Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
          Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
        };
        foreach (string root in roots) {
          if (string.IsNullOrEmpty(root)) continue;
          string r = Path.GetFullPath(root).TrimEnd('\\');
          if (string.Equals(cur, r, StringComparison.OrdinalIgnoreCase) || cur.StartsWith(r + "\\", StringComparison.OrdinalIgnoreCase)) return true;
        }
      } catch { }
      return false;
    }

    static bool CanWriteScriptDir(string dir) {
      string probe = null;
      try {
        Directory.CreateDirectory(dir);
        probe = Path.Combine(dir, ".tg_write_probe_" + Guid.NewGuid().ToString("N"));
        using (FileStream fs = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { fs.WriteByte(0); }
        File.Delete(probe);
        return true;
      } catch {
        try { if (probe != null && File.Exists(probe)) File.Delete(probe); } catch { }
        return false;
      }
    }

    const string DeletedBuiltinsFile = ".deleted-builtins";
    const string SeedMapFile = ".tg-seeded.tsv";
    const string LegacyHashesFile = ".tg-legacy-hashes.tsv";

    static string Sha256Hex(string path) {
      using (SHA256 sha = SHA256.Create())
      using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)) {
        byte[] h = sha.ComputeHash(fs);
        StringBuilder sb = new StringBuilder(h.Length * 2);
        for (int i = 0; i < h.Length; i++) sb.Append(h[i].ToString("x2"));
        return sb.ToString();
      }
    }

    static Dictionary<string, string> ReadSeedMap(string dst) {
      Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
      try {
        string p = Path.Combine(dst, SeedMapFile);
        if (!File.Exists(p)) return map;
        foreach (string raw in File.ReadAllLines(p, Encoding.UTF8)) {
          string line = raw ?? "";
          int tab = line.IndexOf('\t');
          if (tab <= 0 || tab >= line.Length - 1) continue;
          string rel = line.Substring(0, tab).Replace('\\', '/').TrimStart('/');
          string hash = line.Substring(tab + 1).Trim().ToLowerInvariant();
          if (rel.Length > 0 && hash.Length == 64) map[rel] = hash;
        }
      } catch { }
      return map;
    }

    static Dictionary<string, HashSet<string>> ReadLegacyHashes(string src) {
      Dictionary<string, HashSet<string>> map = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
      try {
        string p = Path.Combine(src, LegacyHashesFile);
        if (!File.Exists(p)) return map;
        foreach (string raw in File.ReadAllLines(p, Encoding.UTF8)) {
          string line = raw ?? "";
          int tab = line.IndexOf('\t');
          if (tab <= 0 || tab >= line.Length - 1) continue;
          string rel = line.Substring(0, tab).Replace('\\', '/').Trim().TrimStart('/');
          string hash = line.Substring(tab + 1).Trim().ToLowerInvariant();
          if (rel.Length == 0 || hash.Length != 64) continue;
          bool validRel = true;
          foreach (string part in rel.Split('/')) {
            if (part.Length == 0 || part == "." || part == ".." || part.IndexOf(':') >= 0) { validRel = false; break; }
          }
          if (!validRel) continue;
          HashSet<string> set;
          if (!map.TryGetValue(rel, out set)) { set = new HashSet<string>(StringComparer.OrdinalIgnoreCase); map[rel] = set; }
          set.Add(hash);
        }
      } catch { }
      return map;
    }

    static void SaveSeedMap(string dst, Dictionary<string, string> map) {
      try {
        Directory.CreateDirectory(dst);
        List<string> keys = new List<string>(map.Keys);
        keys.Sort(StringComparer.OrdinalIgnoreCase);
        StringBuilder sb = new StringBuilder();
        foreach (string k in keys) sb.Append(k).Append('\t').Append(map[k]).Append('\n');
        string p = Path.Combine(dst, SeedMapFile);
        string tmp = p + ".tmp";
        File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
        if (File.Exists(p)) File.Replace(tmp, p, null); else File.Move(tmp, p);
      } catch (Exception ex) { Program.Log("SeedScripts map save warn: " + ex.Message); }
    }

    static HashSet<string> ReadDeletedBuiltins(string dst) {
      HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
      try {
        string tomb = Path.Combine(dst, DeletedBuiltinsFile);
        if (!File.Exists(tomb)) return set;
        foreach (string raw in File.ReadAllLines(tomb, Encoding.UTF8)) {
          string s = (raw ?? "").Trim().Replace('\\', '/').TrimStart('/');
          if (s.Length == 0 || s.StartsWith("#")) continue;
          set.Add(s);
        }
      } catch { }
      return set;
    }

    /// <summary>用户删除内置脚本后写入墓碑，全用户/回退脚本库下次启动时不再自动复活该脚本；用户自行新增的文件不受影响。relPath 为相对脚本库根目录的路径（支持子目录）。</summary>
    public void RecordDeletedScript(string relPath) {
      if (string.IsNullOrEmpty(relPath) || !UsingUserScriptDir) return;
      try {
        string rel = relPath.Replace('\\', '/').TrimStart('/');
        if (rel.Length == 0 || rel.IndexOf(':') >= 0) return;
        foreach (string part in rel.Split('/')) {
          if (part.Length == 0 || part == "." || part == "..") return; // 按路径段校验，避免误伤含 ".." 的合法文件名
        }
        string full = Path.Combine(BuiltinScriptDir, rel.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(full)) return; // 只记录删除的确实是内置脚本
        string dst = ScriptDir;
        HashSet<string> deleted = ReadDeletedBuiltins(dst);
        if (!deleted.Add(rel)) return;
        Directory.CreateDirectory(dst);
        List<string> lines = new List<string>(deleted);
        lines.Sort(StringComparer.OrdinalIgnoreCase);
        File.WriteAllLines(Path.Combine(dst, DeletedBuiltinsFile), lines.ToArray(), new UTF8Encoding(false));
      } catch (Exception ex) { Program.Log("RecordDeletedScript warn: " + ex.Message); }
    }

    static void SeedScripts(string src, string dst) {
      Dictionary<string, string> map = ReadSeedMap(dst);
      SeedScriptsCore(src, dst, "", ReadDeletedBuiltins(dst), map, ReadLegacyHashes(src));
      SaveSeedMap(dst, map);
    }

    // 播种文件原子写入：先写同目录唯一临时文件并 Flush(true)，再原子替换目标，避免断电留下半截脚本被误判为用户文件。
    internal static void CopySeedFileAtomic(string src, string dst)
    {
      string dir = Path.GetDirectoryName(dst);
      if (string.IsNullOrEmpty(dir)) dir = ".";
      Directory.CreateDirectory(dir);
      string tmp = Path.Combine(dir, ".tg-seed-" + Guid.NewGuid().ToString("N") + ".tmp");
      try
      {
        using (FileStream input = new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.Read))
        using (FileStream output = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
          input.CopyTo(output, 81920);
          output.Flush(true);
        }
        if (Directory.Exists(dst)) throw new IOException("目标路径是目录：" + dst);
        if (File.Exists(dst))
        {
          try { File.SetAttributes(dst, FileAttributes.Normal); } catch { }
          File.Replace(tmp, dst, null);
        }
        else
        {
          File.Move(tmp, dst);
        }
      }
      catch
      {
        try { if (File.Exists(tmp)) { File.SetAttributes(tmp, FileAttributes.Normal); File.Delete(tmp); } } catch { }
        throw;
      }
    }

    /// <summary>
    /// 全用户/回退脚本库播种内置脚本：
    /// 目标不存在→复制并记录 SHA256；目标与模板一致→刷新记录；
    /// 目标仍是上次播种的原样内容（记录哈希等于当前目标哈希）而模板已更新→覆盖更新；
    /// 首次从无 .tg-seeded.tsv 的旧版升级时，若目标哈希命中安装器放入的 .tg-legacy-hashes.tsv 中任意一个历史模板哈希
    /// （同一脚本可累积多个历史版本哈希），也视为“旧版官方副本”自动更新并纳入跟踪；其余情况（用户改过或来源不明）→保留用户文件并移除记录。
    /// </summary>
    static void SeedScriptsCore(string src, string dst, string relBase, HashSet<string> deleted, Dictionary<string, string> seedMap, Dictionary<string, HashSet<string>> legacyHashes) {
      if (!Directory.Exists(src)) return;
      Directory.CreateDirectory(dst);
      foreach (string file in Directory.GetFiles(src)) {
        string name = Path.GetFileName(file);
        if (name.StartsWith(".", StringComparison.Ordinal)) continue; // 播种表/墓碑/旧版模板哈希等元数据不进入用户脚本库
        string rel = relBase.Length > 0 ? relBase + "/" + name : name;
        if (deleted != null && deleted.Contains(rel)) { seedMap.Remove(rel); continue; } // 用户已删除的内置脚本，不再复制复活
        string target = Path.Combine(dst, name);
        try {
          string srcHash = Sha256Hex(file);
          if (File.Exists(target)) {
            string dstHash = Sha256Hex(target);
            if (string.Equals(srcHash, dstHash, StringComparison.OrdinalIgnoreCase)) { seedMap[rel] = srcHash; continue; }
            string seededHash;
            bool seeded = seedMap.TryGetValue(rel, out seededHash) && string.Equals(seededHash, dstHash, StringComparison.OrdinalIgnoreCase);
            HashSet<string> legacySet;
            bool legacySeeded = !seeded && legacyHashes != null && legacyHashes.TryGetValue(rel, out legacySet)
              && legacySet != null && legacySet.Contains(dstHash);
            if (seeded || legacySeeded) {
              CopySeedFileAtomic(file, target);
              seedMap[rel] = srcHash;
              Program.Log((legacySeeded ? "SeedScripts 认领旧版内置脚本并更新: " : "SeedScripts 更新内置脚本: ") + rel);
            } else {
              seedMap.Remove(rel); // 用户修改过的脚本保留，并取消播种跟踪
            }
          } else {
            CopySeedFileAtomic(file, target);
            seedMap[rel] = srcHash;
          }
        } catch (Exception ex) { Program.Log("SeedScripts skip " + name + ": " + ex.Message); }
      }
      foreach (string sub in Directory.GetDirectories(src)) {
        string name = Path.GetFileName(sub);
        if (name.Equals("_回收站", StringComparison.OrdinalIgnoreCase)) continue;
        string relDir = relBase.Length > 0 ? relBase + "/" + name : name;
        try { SeedScriptsCore(sub, Path.Combine(dst, name), relDir, deleted, seedMap, legacyHashes); } catch (Exception ex) { Program.Log("SeedScripts sub warn: " + ex.Message); }
      }
    }

    void BuildUi() {
      Root = new Grid();
      Root.Background = Theme.Bg0;
      Root.ClipToBounds = true;
      Root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(46) });
      Root.RowDefinitions.Add(new RowDefinition());

      // 夜穹背景：左上冷青辉光 + 右下流金辉光 + 星砂底纹
      Grid bgLayer = new Grid();
      bgLayer.IsHitTestVisible = false;
      bgLayer.ClipToBounds = true;
      Ellipse glow1 = new Ellipse();
      glow1.Width = 760; glow1.Height = 760; glow1.Fill = Theme.GlowBrush1;
      glow1.HorizontalAlignment = HorizontalAlignment.Right; glow1.VerticalAlignment = VerticalAlignment.Top;
      glow1.Margin = new Thickness(0, -340, -200, 0);
      Ellipse glow2 = new Ellipse();
      glow2.Width = 680; glow2.Height = 680; glow2.Fill = Theme.GlowBrush2;
      glow2.HorizontalAlignment = HorizontalAlignment.Left; glow2.VerticalAlignment = VerticalAlignment.Bottom;
      glow2.Margin = new Thickness(-260, 0, 0, -380);
      Rectangle bgDots = new Rectangle();
      bgDots.Fill = Theme.GridBrush;
      bgLayer.Children.Add(glow1); bgLayer.Children.Add(glow2); bgLayer.Children.Add(bgDots);
      Ui.PlaceSpan(Root, bgLayer, 0, 2, 1, 1);

      // 主体网格：侧栏 + 内容
      Grid main = new Grid();
      _sideCol = new ColumnDefinition { Width = new GridLength(Math.Max(176, Math.Min(280, Config.SideWidth))) };
      main.ColumnDefinitions.Add(_sideCol);
      main.ColumnDefinitions.Add(new ColumnDefinition());

      // 侧栏
      Border side = new Border();
      side.Background = Theme.SideBg;
      side.BorderBrush = Theme.Border1;
      side.BorderThickness = new Thickness(0, 0, 1, 0);
      Grid sideGrid = new Grid();
      sideGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
      sideGrid.RowDefinitions.Add(new RowDefinition());
      sideGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
      sideGrid.Margin = new Thickness(14, 22, 14, 16);

      StackPanel navWrap = new StackPanel();
      StackPanel wlRow = new StackPanel(); wlRow.Orientation = Orientation.Horizontal; wlRow.VerticalAlignment = VerticalAlignment.Center;
      wlRow.Margin = new Thickness(11, 0, 0, 12);
      Rectangle wlDot = new Rectangle(); wlDot.Width = 5; wlDot.Height = 5; wlDot.Fill = Theme.Accent; wlDot.LayoutTransform = new RotateTransform(45); wlDot.Margin = new Thickness(1, 0, 8, 0); wlDot.VerticalAlignment = VerticalAlignment.Center;
      TextBlock wl = Ui.Text("工作台导航", 10.5, Theme.Text3, false, true);
      wl.TextTrimming = TextTrimming.None;
      wlRow.Children.Add(wlDot); wlRow.Children.Add(wl);
      navWrap.Children.Add(wlRow);
      _navTools = Nav("tools", "compass", "工具中心");
      _navLibrary = Nav("library", "library", "脚本库");
      _navAppearance = Nav("appearance", "palette", "界面定制");
      _navSettings = Nav("settings", "settings-2", "设置");
      navWrap.Children.Add(_navTools); navWrap.Children.Add(_navLibrary); navWrap.Children.Add(_navAppearance); navWrap.Children.Add(_navSettings);
      Ui.Place(sideGrid, navWrap, 0, 0);

      // 底部：引擎铭牌
      Border engCard = new Border();
      engCard.Background = Theme.Bg1; engCard.BorderBrush = Theme.Border1; engCard.BorderThickness = new Thickness(1);
      engCard.CornerRadius = new CornerRadius(14); engCard.Padding = new Thickness(13, 12, 13, 12);
      StackPanel ec = new StackPanel();
      StackPanel etagRow = new StackPanel(); etagRow.Orientation = Orientation.Horizontal; etagRow.VerticalAlignment = VerticalAlignment.Center;
      etagRow.Margin = new Thickness(0, 0, 0, 8);
      FrameworkElement etagIco = Ui.Icon("cpu", 12, Theme.Emphasis); etagIco.Margin = new Thickness(0, 0, 6, 0);
      TextBlock etag = Ui.Mono("Q-INTERP", 9.5, Theme.Text3, true); etag.TextTrimming = TextTrimming.None;
      etagRow.Children.Add(etagIco); etagRow.Children.Add(etag);
      StackPanel erow = new StackPanel(); erow.Orientation = Orientation.Horizontal;
      _engineDot = Ui.Dot(Theme.Success, 7);
      TextBlock et = Ui.Text("天工 Q 引擎", 12.5, Theme.Text1, false, true); et.Margin = new Thickness(7, 0, 0, 0); et.TextTrimming = TextTrimming.None;
      _engineState = Ui.Text("就绪", 11, Theme.Success, false, true); _engineState.TextTrimming = TextTrimming.None; _engineState.Margin = new Thickness(8, 0, 0, 0);
      erow.Children.Add(_engineDot); erow.Children.Add(et); erow.Children.Add(_engineState);
      _engineSub = Ui.Text("", 10.5, Theme.Text3);
      _engineSub.TextWrapping = TextWrapping.Wrap; _engineSub.TextTrimming = TextTrimming.None; _engineSub.LineHeight = 16; _engineSub.Margin = new Thickness(0, 8, 0, 10);
      Button eb = Ui.Small(Ui.SubtleBtn("进入脚本库  →", delegate { ShowPage("library", true); }), 11, new Thickness(8, 6, 8, 6));
      eb.HorizontalAlignment = HorizontalAlignment.Stretch;
      ec.Children.Add(etagRow); ec.Children.Add(erow); ec.Children.Add(_engineSub); ec.Children.Add(eb);
      engCard.Child = ec;
      Ui.Place(sideGrid, engCard, 0, 2);
      side.Child = sideGrid;
      Ui.Place(main, side, 0, 1);

      // 右侧主区
      Grid area = new Grid();
      area.Margin = new Thickness(30, 20, 28, 18);
      area.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
      area.RowDefinitions.Add(new RowDefinition());

      Border headerWrap = new Border();
      headerWrap.BorderBrush = Theme.Border1;
      headerWrap.BorderThickness = new Thickness(0, 0, 0, 1);
      headerWrap.Padding = new Thickness(0, 0, 0, 14);
      headerWrap.Margin = new Thickness(0, 0, 0, 16);
      Grid header = new Grid();
      header.ColumnDefinitions.Add(new ColumnDefinition());
      header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
      StackPanel hLeft = new StackPanel();
      _kicker = Ui.Mono("", 10.5, Theme.Emphasis, true);
      _kicker.Margin = new Thickness(0, 0, 0, 7);
      _kicker.TextTrimming = TextTrimming.None;
      _title = Ui.Serif("", 32, Theme.Text1, true);
      _title.TextTrimming = TextTrimming.None;
      _sub = Ui.Text("", 12.5, Theme.Text2);
      _sub.Margin = new Thickness(0, 8, 0, 0); _sub.TextTrimming = TextTrimming.None;
      hLeft.Children.Add(_kicker); hLeft.Children.Add(_title); hLeft.Children.Add(_sub);
      _rightHost = new ContentControl();
      _rightHost.VerticalAlignment = VerticalAlignment.Bottom;
      _rightHost.HorizontalAlignment = HorizontalAlignment.Right;
      _rightHost.Focusable = false;
      Ui.Place(header, hLeft, 0, 0); Ui.Place(header, _rightHost, 1, 0);
      headerWrap.Child = header;
      Ui.Place(area, headerWrap, 0, 0);

      _bodyHost = new Grid();
      Ui.Place(area, _bodyHost, 0, 1);
      Ui.Place(main, area, 1, 1);

      Ui.PlaceSpan(Root, main, 0, 2, 1, 1);

      // 标题栏：深空墨蓝条 + 底部鎏金渐变压线
      Border barWrap = new Border();
      barWrap.Background = Theme.TitleBg;
      barWrap.BorderBrush = Theme.AccentGrad;
      barWrap.BorderThickness = new Thickness(0, 0, 0, 2);
      Grid bar = new Grid();
      bar.Margin = new Thickness(14, 0, 8, 0);
      bar.ColumnDefinitions.Add(new ColumnDefinition());
      bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
      bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
      bar.Background = Brushes.Transparent;
      bar.MouseLeftButtonDown += delegate (object s, MouseButtonEventArgs e) {
        if (e.ClickCount == 2) ToggleMax();
        else if (e.ButtonState == MouseButtonState.Pressed) { try { DragMove(); } catch { } }
      };
      StackPanel brand = new StackPanel(); brand.Orientation = Orientation.Horizontal; brand.VerticalAlignment = VerticalAlignment.Center;
      brand.IsHitTestVisible = false;
      FrameworkElement logo = Ui.Logo(24); logo.VerticalAlignment = VerticalAlignment.Center;
      _brandName = Ui.Serif(DisplayBrandName(), 16.5, Theme.TitleFg, true); _brandName.Margin = new Thickness(10, 0, 0, 0); _brandName.VerticalAlignment = VerticalAlignment.Center; _brandName.TextTrimming = TextTrimming.None;
      _brandSep = new Rectangle(); _brandSep.Width = 1; _brandSep.Height = 14; _brandSep.Fill = Theme.TitleDim; _brandSep.Opacity = 0.55; _brandSep.Margin = new Thickness(12, 0, 12, 0); _brandSep.VerticalAlignment = VerticalAlignment.Center;
      _brandMeta = Ui.Mono(Config.BrandMeta ?? "", 9.5, Theme.TitleDim, false); _brandMeta.VerticalAlignment = VerticalAlignment.Center; _brandMeta.TextTrimming = TextTrimming.None;
      Border bstamp = new Border(); bstamp.Background = Theme.AccentSoft; bstamp.BorderBrush = Theme.Accent; bstamp.BorderThickness = new Thickness(1); bstamp.CornerRadius = new CornerRadius(4); bstamp.Padding = new Thickness(7, 1, 7, 2); bstamp.Margin = new Thickness(12, 0, 0, 0); bstamp.VerticalAlignment = VerticalAlignment.Center;
      TextBlock stampText = Ui.Mono("PRO", 8.5, Theme.Emphasis, true); stampText.TextTrimming = TextTrimming.None;
      bstamp.Child = stampText;
      brand.Children.Add(logo); brand.Children.Add(_brandName); brand.Children.Add(_brandSep); brand.Children.Add(_brandMeta); brand.Children.Add(bstamp);
      Ui.Place(bar, brand, 0, 0);

      _themeBtn = new Button();
      _themeBtn.Style = (Style)Application.Current.FindResource("Btn");
      _themeBtn.Background = Theme.Bg2;
      _themeBtn.Foreground = Theme.TitleFg;
      _themeBtn.BorderBrush = Theme.Border2;
      _themeBtn.FontSize = 11; _themeBtn.FontWeight = FontWeights.Normal; _themeBtn.Padding = new Thickness(12, 5, 12, 5);
      _themeBtn.Margin = new Thickness(0, 0, 10, 0); _themeBtn.VerticalAlignment = VerticalAlignment.Center;
      _themeBtn.Click += delegate { SetTheme(!Theme.IsDark); };
      UpdateThemeButton();
      Ui.Place(bar, _themeBtn, 1, 0);

      StackPanel wb = new StackPanel(); wb.Orientation = Orientation.Horizontal; wb.VerticalAlignment = VerticalAlignment.Center;
      Button min = WinButton("minus", "WinBtn", delegate { WindowState = WindowState.Minimized; });
      ToolTipService.SetToolTip(min, "最小化");
      _maxBtn = WinButton("square", "WinBtn", delegate { ToggleMax(); });
      ToolTipService.SetToolTip(_maxBtn, "最大化 / 还原");
      Button cls = WinButton("x", "WinBtnClose", delegate { Close(); });
      ToolTipService.SetToolTip(cls, "关闭");
      wb.Children.Add(min); wb.Children.Add(_maxBtn); wb.Children.Add(cls);
      Ui.Place(bar, wb, 2, 0);
      barWrap.Child = bar;
      Ui.PlaceSpan(Root, barWrap, 0, 2, 0, 1);

      Content = Root;

      // 页面
      _tools = new ToolsPage(this);
      _library = new LibraryPage(this);
      _appearance = new AppearancePage(this);
      _settings = new SettingsPage(this);
      _editor = new EditorPage(this);
      _tools.SetSelected(SelectedTool);
      ApplyBrand();
      RefreshEngineCard();
    }

    Button WinButton(string icon, string style, RoutedEventHandler click) {
      Button b = new Button();
      b.Content = Ui.Icon(icon, 13, Theme.TitleFg);
      b.Style = (Style)Application.Current.FindResource(style);
      b.Click += click;
      return b;
    }

    RadioButton Nav(string key, string icon, string text) {
      RadioButton rb = new RadioButton();
      rb.Style = (Style)Application.Current.FindResource("NavItem");
      rb.GroupName = "mainnav";
      StackPanel sp = new StackPanel(); sp.Orientation = Orientation.Horizontal;
      FrameworkElement ico = Ui.Icon(icon, 17, Brushes.White);
      System.Windows.Shapes.Path ip = Ui.IconPath(ico);
      TextBlock lb = Ui.Text(text, 13.5, Brushes.White, false, true);
      lb.Margin = new Thickness(13, 0, 0, 0); lb.TextTrimming = TextTrimming.None;
      Binding fg = new Binding("Foreground");
      fg.RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(RadioButton), 1);
      if (ip != null) ip.SetBinding(Shape.StrokeProperty, fg);
      lb.SetBinding(TextBlock.ForegroundProperty, fg);
      sp.Children.Add(ico); sp.Children.Add(lb);
      rb.Content = sp;
      rb.Checked += delegate { if (!_navSync) ShowPage(key, true); };
      return rb;
    }

    void UpdateThemeButton() {
      _themeBtn.Content = Theme.IsDark ? "浅色模式" : "深色模式";
    }

    public void ShowPage(string key, bool animate) {
      if (_page == "editor" && key != "editor") {
        if (!_editor.TryLeave()) {
          _navSync = true; _navLibrary.IsChecked = true; _navSync = false;
          return;
        }
      }
      if (_page == key && key != "library") return;
      _page = key;
      IPage pg = key == "tools" ? (IPage)_tools : key == "library" ? (IPage)_library
        : key == "appearance" ? (IPage)_appearance
        : key == "editor" ? (IPage)_editor : (IPage)_settings;
      RefreshEngineCard();
      if (key == "library") _library.Reload();
      _kicker.Text = key == "tools" ? "NATIVE TOOLS  ·  原生工具"
        : key == "library" ? "SCRIPT LIBRARY  ·  Q 脚本库"
        : key == "appearance" ? "APPEARANCE  ·  界面定制"
        : key == "editor" ? "SCRIPT EDITOR  ·  脚本编辑"
        : "PREFERENCES  ·  设置";
      _title.Text = pg.Title; _sub.Text = pg.Subtitle;
      _rightHost.Content = pg.RightHeader;
      _rightHost.Visibility = pg.RightHeader == null ? Visibility.Collapsed : Visibility.Visible;
      if (key == "editor") { _title.Text = _editor.Title; _sub.Text = _editor.Subtitle; }
      FrameworkElement body = pg.Body;
      if (!ReferenceEquals(body.Parent, _bodyHost) || _bodyHost.Children.Count == 0) {
        _bodyHost.Children.Clear();
        _bodyHost.Children.Add(body);
      }
      _navSync = true;
      if (key == "tools") _navTools.IsChecked = true;
      else if (key == "library" || key == "editor") _navLibrary.IsChecked = true;
      else if (key == "appearance") _navAppearance.IsChecked = true;
      else _navSettings.IsChecked = true;
      _navSync = false;
      pg.OnShow();
      if (animate) {
        body.Opacity = 0;
        TranslateTransform tt = new TranslateTransform(0, 8);
        body.RenderTransform = tt;
        body.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(170)));
        CubicEase ease = new CubicEase(); ease.EasingMode = EasingMode.EaseOut;
        tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(170)) { EasingFunction = ease });
      } else {
        body.BeginAnimation(OpacityProperty, null);
        body.Opacity = 1;
        body.RenderTransform = null;
      }
    }
    #endregion

    #region 编辑器导航
    public void ShowEditor(ScriptItem item) {
      try {
        _editor.Load(item);
      } catch (Exception ex) {
        Program.Log("ShowEditor load fail: " + ex.Message);
        QDialogs.Message("无法打开脚本：" + ex.Message);
        if (_library != null) _library.Reload();
        return;
      }
      _page = "";
      ShowPage("editor", true);
      _title.Text = _editor.Title;
      _sub.Text = _editor.Subtitle;
    }
    public void EditorBack() {
      if (!_editor.TryLeave()) return;
      ShowPage("library", false);
    }
    public void OnScriptSaved(string path, string name) {
      ScriptLib.InvalidateCache();
      RefreshEngineCard();
      RegisterScriptHotkeys();
      // 标题/副标题同步（保存后 UserVar 数量可能变化）
      if (_page == "editor") { _title.Text = _editor.Title; _sub.Text = _editor.Subtitle; }
    }
    public void OnScriptDeleted() {
      ScriptLib.InvalidateCache();
      RefreshEngineCard();
      RegisterScriptHotkeys();
      _page = "";
      ShowPage("library", false);
    }
    #endregion

    #region 引擎 / 主题 / 脚本热键
    public void StartTool(string id) {
      if (id == "recorder") SuspendScriptHotkeysForRecorder();
      if (id == "lock" || id == "picker" || id == "recorder" || id == "ruler") { if (Engine.ActiveId != id) Engine.Start(id); return; }
      SelectedTool = id;
      Config.Selected = id; Config.Save();
      _tools.SetSelected(id);
      Engine.Start(id);
    }

    /// <summary>录制期间注销所有脚本启动热键与脚本停止热键，避免按 F2 等键启动脚本干扰录制（F8/F9 保持可用）。</summary>
    void SuspendScriptHotkeysForRecorder() {
      if (_hwnd != IntPtr.Zero) {
        foreach (int id in _scriptHotkeyPaths.Keys) { try { Native.UnregisterHotKey(_hwnd, id); } catch { } }
        if (_stopHotkeyVk != 0) {
          try { Native.UnregisterHotKey(_hwnd, HkIdScriptStop); } catch { }
          _stopHotkeyVk = 0;
        }
      }
      _scriptHotkeyPaths.Clear();
      _scriptHotkeyIds.Clear();
      _scriptHotkeyVks.Clear();
      _nextScriptHk = 100;
      _recorderHotkeysSuspended = true;
      // 脚本库胶囊同步显示“录制中暂停”，录制结束后 RegisterScriptHotkeys + Reload 会刷新为真实注册结果
      foreach (string key in new List<string>(_scriptHotkeyStatus.Keys)) _scriptHotkeyStatus[key] = "未注册：录制中暂停";
      if (_library != null) _library.Reload();
    }
    public void SelectTool(string id) {
      if (id == SelectedTool) return;
      if (id == "lock" || id == "picker" || id == "recorder" || id == "ruler") return;
      SelectedTool = id; Config.Selected = id; Config.Save();
      _tools.SetSelected(id);
    }
    public void StopAllTools() { Engine.StopAll(); }
    /// <summary>F8 在 Q 脚本运行期间只用于停止脚本，绝不切换启动上次选中的原生工具。</summary>
    internal static bool F8ShouldOnlyStopScript(string activeId) { return activeId == "qscript"; }

    public void ToggleSelected() {
      string id = SelectedTool;
      if (F8ShouldOnlyStopScript(Engine.ActiveId)) { Engine.StopAll(); return; }
      if (id == null || id == "lock") return;
      if (Engine.ActiveId == id) Engine.StopAll();
      else StartTool(id);
    }
    public void StartToolFromLibrary(string toolId) {
      ShowPage("tools", true);
      StartTool(toolId);
    }

    static string StripQuotedLiterals(string text) {
      StringBuilder sb = new StringBuilder(text.Length);
      bool inStr = false;
      for (int i = 0; i < text.Length; i++) {
        char ch = text[i];
        if (inStr) {
          if (ch == '"') {
            if (i + 1 < text.Length && text[i + 1] == '"') { i++; continue; }
            inStr = false;
          }
          sb.Append(' ');
        } else if (ch == '"') {
          inStr = true; sb.Append(' ');
        } else sb.Append(ch);
      }
      return sb.ToString();
    }

    /// <summary>用 Q 词法拆分语句后去掉字符串字面量与注释；Q 中 REM 是标签语句而非行注释，只跳过该条语句本身。</summary>
    static string StripStringsAndComments(string code) {
      if (string.IsNullOrEmpty(code)) return "";
      List<StmtLine> lines = QLexer.SplitStatements(new List<string>(code.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n')));
      StringBuilder sb = new StringBuilder();
      foreach (StmtLine sl in lines) {
        string t = StripQuotedLiterals(sl.Text ?? "").Trim();
        if (t.Length == 0) continue;
        if (t.Length >= 3 && t.StartsWith("REM", StringComparison.OrdinalIgnoreCase) && (t.Length == 3 || char.IsWhiteSpace(t[3]))) continue;
        sb.AppendLine(t);
      }
      return sb.ToString();
    }

    /// <summary>检测脚本中可能影响系统的指令；返回风险说明，无风险返回 null。字符串内文字与注释不参与判断。</summary>
    public static string DescribeScriptRisks(string code) {
      if (string.IsNullOrEmpty(code)) return null;
      string stripped = StripStringsAndComments(code);
      if (stripped.Length == 0) return null;
      bool runApp = Regex.IsMatch(stripped, @"\bRunApp\b", RegexOptions.IgnoreCase);
      bool shellObj = Regex.IsMatch(stripped, @"\bCreateObject\b|\bWScript\.Shell\b", RegexOptions.IgnoreCase);
      bool fileObj = Regex.IsMatch(stripped, @"\bPlugin\s*\.\s*File\b|\bFile(Read|Write|Append|Delete|MakeDir)\b", RegexOptions.IgnoreCase);
      bool winObj = Regex.IsMatch(stripped, @"\bPlugin\s*\.\s*Window\b", RegexOptions.IgnoreCase);
      if (!runApp && !shellObj && !fileObj && !winObj) return null;
      string risks = "";
      if (runApp) risks += "· RunApp：启动外部程序\n";
      if (shellObj) risks += "· CreateObject / WScript.Shell：可执行系统命令或修改注册表\n";
      if (fileObj) risks += "· Plugin.File / File*：可读写、创建或删除本地文件\n";
      if (winObj) risks += "· Plugin.Window：可查找、移动、激活或关闭其他窗口\n";
      return risks.TrimEnd('\n');
    }

    /// <summary>统一的脚本启动入口：风险指令确认 → Engine.StartScript。返回 false 表示用户在确认框里取消。</summary>
    public bool StartScriptChecked(string name, string code, int repeatType, int repeatNumber, string scriptDir, string stopKeyName, IDictionary<string, object> initialVars = null) {
      string risks = DescribeScriptRisks(code);
      if (risks != null) {
        if (!QDialogs.Ask("运行脚本前确认", "脚本「" + name + "」包含可能影响系统的指令：\n\n" + risks + "\n\n只有在你信任脚本来源并理解其内容时才继续运行。", "仍要运行", "取消")) return false;
      }
      Engine.StartScript(name, code, repeatType, repeatNumber, scriptDir, stopKeyName, initialVars);
      return true;
    }

    /// <summary>用内置 Q 解释器运行脚本文件（脚本库「运行」按钮 / 启用启动热键触发）。</summary>
    public void RunScriptFile(string path) {
      try {
        if (!File.Exists(path)) { RefreshEngineCard(); return; }
        QScriptDoc doc = QScriptDoc.Load(path);
        QUserVar badNum = doc.FirstInvalidNumericVar();
        if (badNum != null) throw new InvalidOperationException("参数「" + badNum.DescOrName + "」的默认值「" + badNum.NumText + "」不是有效数字，请先在脚本编辑器中修正。");
        string name = ScriptLib.DisplayName(ScriptDir, path);
        string code = string.Join("\n", doc.CodeLines.ToArray());
        string stopKey = QScriptDoc.VkToName(doc.StopHotkey);
        string runDir = Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(runDir)) runDir = ScriptDir;
        StartScriptChecked(name, code, doc.RepeatType, doc.RepeatNumber, runDir, stopKey, QInterpreter.VarsFromDoc(doc));
      } catch (Exception ex) {
        Program.Log("RunScriptFile fail: " + ex.Message);
        QDialogs.Message("无法运行脚本：" + ex.Message);
      }
    }

    void RefreshEngineCard() {
      if (_engineSub == null) return;
      int count = 0;
      try { count = ScriptLib.ScriptFiles(ScriptDir).Count; } catch { }
      bool busy = Engine.ActiveKind == "script";
      _engineState.Text = busy ? "运行中" : "就绪";
      _engineState.Foreground = busy ? Theme.Emphasis : Theme.Success;
      _engineDot.Fill = busy ? Theme.Accent : Theme.Success;
      _engineSub.Text = "Q 语言解释器 · 工具 " + Tools.All.Length + " 个\r\n脚本库 " + count + " 个脚本";
    }

    void SyncEngine() {
      if (_tools != null) _tools.SyncAll();
      if (_library != null) _library.SyncEngine();
      if (_editor != null) _editor.SyncEngine();
      if (_settings != null && _page == "settings") _settings.SyncStats();
      RefreshEngineCard();
      if (_recorderHotkeysSuspended && Engine.ActiveId != "recorder") {
        _recorderHotkeysSuspended = false;
        RegisterScriptHotkeys();
        if (_library != null) _library.Reload(); // 恢复脚本热键后刷新真实注册状态胶囊
      }
      SyncScriptStopHotkey();
      HandlePendingRecorder();
    }

    void HandlePendingRecorder() {
      Engine.RecorderOutcome[] outcomes = Engine.TakeRecorderOutcomes();
      if (outcomes == null || outcomes.Length == 0) return;
      foreach (Engine.RecorderOutcome o in outcomes) {
        if (o == null) continue;
        if (string.IsNullOrEmpty(o.Path)) {
          string msg = o.Message == "1" ? "没有录制到任何操作（鼠标左/右键或键盘按键）。" : (string.IsNullOrEmpty(o.Message) ? "录制未生成脚本。" : o.Message);
          ShowNotice("录制结束", msg, Theme.ToolAccent[6], 4);
          continue;
        }
        try {
          if (_library != null) _library.Reload();
          // 已开始录制新宏时不要抢焦点打开编辑器，只刷新脚本库并提示
          if (Engine.ActiveId == "recorder") {
            ShowNotice("录制完成", "已生成脚本：" + Path.GetFileName(o.Path) + "\r\n共记录 " + o.Steps + " 个动作。当前正在录制新宏，未自动打开编辑器，可到脚本库中手动打开。", Theme.ToolAccent[6], 6);
            continue;
          }
          // 当前编辑器有未保存修改时先询问，取消则不要覆盖正在编辑的内容
          if (_editor != null && _page == "editor" && _editor.IsDirty) {
            if (!_editor.TryLeave()) {
              ShowNotice("录制完成", "已生成脚本：" + Path.GetFileName(o.Path) + "\r\n共记录 " + o.Steps + " 个动作。当前编辑器有未保存修改，未自动打开，请到脚本库中手动打开。", Theme.ToolAccent[6], 6);
              continue;
            }
          }
          ShowNotice("录制完成", "已生成脚本：" + Path.GetFileName(o.Path) + "\r\n共记录 " + o.Steps + " 个动作，已打开编辑器。", Theme.Accent.Color, 4);
          ScriptItem it = new ScriptItem();
          it.FilePath = o.Path; it.Name = Path.GetFileNameWithoutExtension(o.Path);
          ShowEditor(it);
        } catch (Exception ex) { Program.Log("HandlePendingRecorder err: " + ex.Message); }
      }
    }

    public void ShowNotice(string title, string msg, Color accent, int secs) {
      try {
        if (!IsLoaded) return;
        NoticeWindow n = new NoticeWindow(title, msg, accent, secs);
        n.Owner = this;
        n.Show();
      } catch (Exception ex) { Program.Log("ShowNotice err: " + ex.Message); }
    }

    /// <summary>可注册为脚本热键的功能键：F1–F12，排除全局工具保留的 F8（启动/停止工具）与 F9（全部停止）。</summary>
    public static bool IsValidScriptFunctionKey(int vk) {
      return vk >= 112 && vk <= 123 && vk != 0x77 && vk != 0x78;
    }

    void SyncScriptStopHotkey() {
      if (_hwnd == IntPtr.Zero) return;
      int want = 0;
      string warn = "";
      if (Engine.ActiveKind == "script") {
        // Engine.ActiveScriptStopKey 是键名，如 F12
        string keyName = Engine.ActiveScriptStopKey ?? "";
        int vk = QScriptDoc.NameToVk(keyName);
        if (vk != 0) {
          if (!IsValidScriptFunctionKey(vk)) {
            warn = "脚本停止热键「" + keyName + "」不可用：只支持 F1–F12，且 F8 / F9 保留给全局工具；已回退为 F9 全部停止。";
          } else if (_scriptHotkeyVks.ContainsValue(vk)) {
            warn = "脚本停止热键 F" + (vk - 111) + " 与已启用的脚本启动热键冲突，已回退为 F9 全部停止。";
          } else {
            want = vk;
          }
        }
      }
      if (warn.Length > 0) {
        if (warn != _lastStopHotkeyWarning) {
          _lastStopHotkeyWarning = warn;
          ShowNotice("脚本停止热键未生效", warn + "\r\n可在脚本编辑器左侧修改停止热键。", Theme.Warn.Color, 6);
        }
      } else {
        _lastStopHotkeyWarning = "";
      }
      if (want == _stopHotkeyVk) return;
      if (_stopHotkeyVk != 0) {
        try { Native.UnregisterHotKey(_hwnd, HkIdScriptStop); } catch { }
        _stopHotkeyVk = 0;
      }
      if (want != 0) {
        if (Native.RegisterHotKey(_hwnd, HkIdScriptStop, 0x4000, (uint)want)) {
          _stopHotkeyVk = want;
        } else {
          string fail = "F" + (want - 111) + " 注册失败（可能被其他程序占用），已回退为 F9 全部停止。";
          if (fail != _lastStopHotkeyWarning) {
            _lastStopHotkeyWarning = fail;
            ShowNotice("脚本停止热键未生效", fail, Theme.Warn.Color, 6);
          }
        }
      }
    }

    static string HotkeyStatusKey(string path) {
      try { return Path.GetFullPath(path); } catch { return path ?? ""; }
    }

    /// <summary>脚本库胶囊显示用：返回脚本启动热键的真实注册状态（"启动 F10" 或 "未注册：…"）；尚未注册扫描时返回 null。</summary>
    public string ScriptHotkeyStatus(string path) {
      if (string.IsNullOrEmpty(path)) return null;
      string st;
      return _scriptHotkeyStatus.TryGetValue(HotkeyStatusKey(path), out st) ? st : null;
    }

    /// <summary>编辑器中选择启动热键时即时校验：与全局保留键或其他已启用脚本冲突时返回说明，否则返回空字符串。</summary>
    public string ScriptHotkeyConflict(string path, int vk) {
      if (vk == 0) return "";
      if (!IsValidScriptFunctionKey(vk)) {
        return (vk == 0x77 || vk == 0x78) ? "F" + (vk - 111) + " 已被全局快捷键占用（F8 启动/停止工具、F9 全部停止）" : "启动热键只能是 F1–F12";
      }
      try {
        if (Directory.Exists(ScriptDir)) {
          string selfKey = string.IsNullOrEmpty(path) ? "" : HotkeyStatusKey(path);
          foreach (string f in ScriptLib.ScriptFiles(ScriptDir)) {
            if (selfKey.Length > 0 && string.Equals(HotkeyStatusKey(f), selfKey, StringComparison.OrdinalIgnoreCase)) continue;
            QScriptDoc other;
            try { other = ScriptLib.LoadCached(f); } catch { continue; }
            if (other.Enabled && other.BeginHotkey == vk) return "F" + (vk - 111) + " 已被脚本「" + ScriptLib.DisplayName(ScriptDir, f) + "」使用";
          }
        }
      } catch { }
      return "";
    }

    /// <summary>扫描脚本库中「启用启动热键」的脚本并注册全局热键（id 100+）。</summary>
    public void RegisterScriptHotkeys() {
      if (_hwnd == IntPtr.Zero) return;
      if (_recorderHotkeysSuspended || Engine.ActiveId == "recorder") return;
      foreach (int id in _scriptHotkeyPaths.Keys) { try { Native.UnregisterHotKey(_hwnd, id); } catch { } }
      _scriptHotkeyPaths.Clear();
      _scriptHotkeyIds.Clear();
      _scriptHotkeyVks.Clear();
      _scriptHotkeyStatus.Clear();
      _nextScriptHk = 100;
      List<string> failures = new List<string>();
      try {
        if (!Directory.Exists(ScriptDir)) return;
        foreach (string f in ScriptLib.ScriptFiles(ScriptDir)) {
          QScriptDoc doc;
          try { doc = ScriptLib.LoadCached(f); } catch { continue; }
          if (!doc.Enabled) continue;
          string sname = ScriptLib.DisplayName(ScriptDir, f);
          string key = HotkeyStatusKey(f);
          int vk = doc.BeginHotkey;
          if (vk == 0) {
            _scriptHotkeyStatus[key] = "未注册：未设置启动键";
            failures.Add("脚本「" + sname + "」已启用启动热键，但未设置具体功能键（只能是 F1–F12，且 F8/F9 已保留），未注册。");
            continue;
          }
          if (vk < 112 || vk > 123) {
            _scriptHotkeyStatus[key] = "未注册：热键无效";
            failures.Add("脚本「" + sname + "」的启动热键无效（只能是 F1–F12），未注册。");
            continue;
          }
          if (vk == 0x77 || vk == 0x78) {
            _scriptHotkeyStatus[key] = "未注册：F" + (vk - 111) + " 被全局占用";
            failures.Add("F" + (vk - 111) + " 与全局 F8/F9 冲突，脚本「" + sname + "」未注册。");
            continue;
          }
          if (_scriptHotkeyVks.ContainsValue(vk)) {
            _scriptHotkeyStatus[key] = "未注册：F" + (vk - 111) + " 重复";
            failures.Add("F" + (vk - 111) + " 与已启用的其他脚本启动热键重复，脚本「" + sname + "」未注册。");
            continue;
          }
          int id = _nextScriptHk;
          if (Native.RegisterHotKey(_hwnd, id, 0x4000, (uint)vk)) {
            _nextScriptHk++;
            _scriptHotkeyPaths[id] = f;
            _scriptHotkeyIds[f] = id;
            _scriptHotkeyVks[id] = vk;
            _scriptHotkeyStatus[key] = "启动 F" + (vk - 111);
            Program.Log("ScriptHotkey F" + (vk - 111) + " -> " + Path.GetFileName(f));
          } else {
            _scriptHotkeyStatus[key] = "未注册：F" + (vk - 111) + " 被占用";
            failures.Add("F" + (vk - 111) + " 注册失败（与系统或其他程序热键冲突）：「" + sname + "」。");
          }
        }
      } catch { }
      if (failures.Count > 0) {
        string warning = string.Join("\n", failures.ToArray());
        if (warning != _lastHotkeyWarning) {
          _lastHotkeyWarning = warning;
          ShowNotice("热键冲突", warning, Theme.Warn.Color, 7);
        }
      } else {
        _lastHotkeyWarning = "";
      }
      if (_library != null) _library.SyncEngine();
    }

    /// <summary>保存脚本前校验热键配置：F8/F9 保留、启用必须有启动键、启动/停止不能相同、不能与其他已启用脚本重复。</summary>
    public bool ValidateScriptHotkeys(string path, QScriptDoc doc, out string message) {
      message = "";
      if (doc == null) return true;
      if (doc.BeginHotkey != 0 && !IsValidScriptFunctionKey(doc.BeginHotkey)) {
        message = (doc.BeginHotkey == 0x77 || doc.BeginHotkey == 0x78)
          ? "启动热键 F" + (doc.BeginHotkey - 111) + " 已被全局快捷键占用（F8 启动/停止工具、F9 全部停止），请另选。"
          : "启动热键只能是 F1–F12。";
        return false;
      }
      if (doc.StopHotkey != 0 && !IsValidScriptFunctionKey(doc.StopHotkey)) {
        message = (doc.StopHotkey == 0x77 || doc.StopHotkey == 0x78)
          ? "停止热键 F" + (doc.StopHotkey - 111) + " 已被全局快捷键占用（F8 启动/停止工具、F9 全部停止），请另选。"
          : "停止热键只能是 F1–F12。";
        return false;
      }
      if (doc.Enabled && doc.BeginHotkey == 0) {
        message = "已打开「启用启动热键」，但启动热键设为「无」。请选择一个 F1–F12 功能键（F8/F9 除外），或关闭启用开关。";
        return false;
      }
      if (doc.BeginHotkey != 0 && doc.StopHotkey != 0 && doc.BeginHotkey == doc.StopHotkey) {
        message = "启动热键和停止热键不能是同一个键（F" + (doc.BeginHotkey - 111) + "）。";
        return false;
      }
      if (doc.Enabled && doc.BeginHotkey != 0) {
        try {
          if (Directory.Exists(ScriptDir)) {
            foreach (string f in ScriptLib.ScriptFiles(ScriptDir)) {
              if (!string.IsNullOrEmpty(path) && string.Equals(Path.GetFullPath(f), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase)) continue;
              QScriptDoc other;
              try { other = ScriptLib.LoadCached(f); } catch { continue; }
              if (other.Enabled && other.BeginHotkey == doc.BeginHotkey) {
                message = "启动热键 F" + (doc.BeginHotkey - 111) + " 已被脚本「" + ScriptLib.DisplayName(ScriptDir, f) + "」使用，请换一个功能键。";
                return false;
              }
            }
          }
        } catch (Exception ex) { Program.Log("ValidateScriptHotkeys scan warn: " + ex.Message); }
      }
      return true;
    }

    public void SetTheme(bool dark) { Config.ThemeName = dark ? "dark" : "light"; ApplyAppearance(true); }

    /// <summary>应用外观状态：主题、强调色、底纹、品牌、侧栏宽度同步到全部页面；save=true 时写入 config.ini。</summary>
    public void ApplyAppearance(bool save) {
      Theme.Apply(Config.ThemeName != "light");
      if (_themeBtn != null) _themeBtn.Content = Theme.IsDark ? "浅色模式" : "深色模式";
      ApplyDwm();
      ApplyBrand();
      if (_sideCol != null) _sideCol.Width = new GridLength(Math.Max(176, Math.Min(280, Config.SideWidth)));
      if (_tools != null) _tools.SyncAll();
      if (_library != null) _library.SyncEngine();
      if (_editor != null) _editor.SyncEngine();
      if (_settings != null) _settings.SyncTheme();
      if (_appearance != null) _appearance.SyncFromState();
      if (save) Config.Save();
    }

    public void SetAccent(string hex) {
      string norm = string.IsNullOrEmpty(hex) ? "" : Theme.NormalizeHex(hex);
      if (norm == null) return;
      Config.AccentHex = norm;
      ApplyAppearance(true);
    }

    public void SetPattern(string pattern) {
      if (pattern != "dots" && pattern != "grid" && pattern != "lines" && pattern != "none") return;
      Config.Pattern = pattern;
      ApplyAppearance(true);
    }

    public void SetSideWidth(int width) {
      int w = Math.Max(176, Math.Min(280, width));
      Config.SideWidth = w;
      if (_sideCol != null) _sideCol.Width = new GridLength(w);
      if (_appearance != null) _appearance.SyncFromState();
      Config.SaveDebounced(); // 拖动滑块/输入时高频触发，防抖写入
    }

    public void SetBrand(string name, string meta) {
      Config.BrandName = Config.CleanText(name, 12);
      Config.BrandMeta = Config.CleanText(meta, 40);
      ApplyBrand();
      if (_appearance != null) _appearance.RefreshPreview();
      Config.SaveDebounced(); // 逐字符输入时防抖写入
    }

    /// <summary>设置页「以管理员身份重启」：先确认未保存修改，再提权重启；取消或提权失败都保留当前窗口，不丢失正在编辑的内容。</summary>
    public bool RelaunchElevated() {
      if (PlatformServices.IsAdministrator()) return true;
      if (_editor != null && _page == "editor" && !_editor.TryLeave()) return false;
      Config.FlushPendingSave();
      bool launched = false;
      try { launched = PlatformServices.TryRelaunchElevated(); } catch (Exception ex) { Program.Log("RelaunchElevated fail: " + ex.Message); }
      if (!launched) {
        QDialogs.Message("无法以管理员身份重启：系统未能启动管理员实例（可能取消了用户账户控制提示，或当前环境不允许提权）。当前窗口与未保存内容已保留。");
        return false;
      }
      _skipClosePrompt = true;
      Close();
      return true;
    }

    public void ResetAppearance() {
      Config.ResetAppearance();
      ApplyAppearance(true);
    }

    string DisplayBrandName() {
      string bn = Config.CleanText(Config.BrandName, 12);
      return bn.Length == 0 ? "天工" : bn;
    }

    void ApplyBrand() {
      if (_brandName == null) return;
      string bn = DisplayBrandName();
      string meta = Config.CleanText(Config.BrandMeta, 40);
      _brandName.Text = bn;
      _brandMeta.Text = meta;
      bool hasMeta = meta.Length > 0;
      _brandSep.Visibility = hasMeta ? Visibility.Visible : Visibility.Collapsed;
      _brandMeta.Visibility = hasMeta ? Visibility.Visible : Visibility.Collapsed;
      Title = bn + " · 自动化工作台";
    }
    public void OpenFolder() { try { Process.Start("explorer.exe", "\"" + BaseDir + "\""); } catch { } }
    public void OpenScriptFolder() {
      try {
        Directory.CreateDirectory(ScriptDir);
        Process.Start("explorer.exe", "\"" + ScriptDir + "\"");
      } catch { }
    }
    #endregion

    #region 窗口 & 热键
    protected override void OnSourceInitialized(EventArgs e) {
      base.OnSourceInitialized(e);
      _hwnd = new WindowInteropHelper(this).Handle;
      HwndSource src = HwndSource.FromHwnd(_hwnd);
      if (src != null) src.AddHook(WndProc);
      ApplyDwm();
      _hkF8 = Native.RegisterHotKey(_hwnd, 1, 0x4000, 0x77);
      _hkF9 = Native.RegisterHotKey(_hwnd, 2, 0x4000, 0x78);
    }
    void ApplyDwm() {
      if (_hwnd == IntPtr.Zero) return;
      try {
        int pref = 2; Native.DwmSetWindowAttribute(_hwnd, 33, ref pref, 4);
        int dark = Theme.IsDark ? 1 : 0; Native.DwmSetWindowAttribute(_hwnd, 20, ref dark, 4);
      } catch { }
    }
    IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) {
      if (msg == 0x0312) {
        int id = wParam.ToInt32();
        if (id == 1) { if (Engine.ActiveId != "recorder" && Engine.ActiveId != "picker" && Engine.ActiveId != "ruler") ToggleSelected(); }
        else if (id == 2) StopAllTools();
        else if (id == HkIdScriptStop) Engine.StopAll();
        else if (id >= 100) {
          string path;
          if (_scriptHotkeyPaths.TryGetValue(id, out path)) RunScriptFile(path);
        }
        handled = true;
      }
      return IntPtr.Zero;
    }
    void ToggleMax() {
      WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }
    void OnStateChanged(object sender, EventArgs e) {
      if (WindowState == WindowState.Maximized) {
        Root.Margin = new Thickness(7);
        _maxBtn.Content = Ui.Icon("copy", 13, Theme.TitleFg);
      } else {
        Root.Margin = new Thickness(0);
        _maxBtn.Content = Ui.Icon("square", 12, Theme.TitleFg);
      }
    }
    void OnLoaded(object sender, RoutedEventArgs e) {
      Program.Log("TianGongWorkbench loaded hkF8=" + _hkF8 + " hkF9=" + _hkF9 + " size=" + ActualWidth + "x" + ActualHeight + " at " + Left + "," + Top);
      ShowPage("tools", false);
      if (!string.IsNullOrEmpty(Config.LoadWarning)) ShowNotice("配置提示", Config.LoadWarning, Theme.Warn.Color, 6);
      if (!_hkF8 || !_hkF9) ShowNotice("热键被占用", "F8（启动/停止工具）或 F9（全部停止）已被其他程序占用，可先在占用程序里释放热键后重启工作台。", Theme.Warn.Color, 7);
      _hud = new HudWindow();
      _hud.Owner = this;
      _hud.Show();
      Engine.Notice = delegate (string t, string msg, Color accent, int secs) {
        Dispatcher.BeginInvoke(new Action(delegate {
          NoticeWindow n = new NoticeWindow(t, msg, accent, secs);
          n.Owner = this; n.Show();
        }));
      };
      RegisterScriptHotkeys();
      RefreshEngineCard();
      _poll = new DispatcherTimer();
      _poll.Interval = TimeSpan.FromMilliseconds(200);
      _poll.Tick += delegate {
        _tools.SyncAll();
        if (Engine.ActiveId == "qscript") _editor.SyncEngine();
        HandlePendingRecorder(); // 兜底消费后台录制线程发布的结果，避免 Raise 与停止竞态时丢失
        if (Config.LastSaveOk && _configFailNotified) _configFailNotified = false;
      };
      _poll.Start();
      // 启动时后台检查一次新版本（可关闭，且 24 小时内最多请求一次，失败不写节流时间，避免断网一次后一天都不再检查）
      if (Config.UpdateCheckOnStartup && UpdateChecker.ShouldAutoCheck()) {
        UpdateChecker.CheckAsync(delegate(UpdateInfo info) {
          if (info != null && string.IsNullOrEmpty(info.Error)) UpdateChecker.MarkAutoCheck();
          if (info == null || !string.IsNullOrEmpty(info.Error) || !info.IsNewer) return;
          try {
            Dispatcher.BeginInvoke(new Action(delegate {
              if (_settings != null) _settings.ApplyUpdateInfo(info);
              ShowNotice("发现新版本 " + info.Tag, "当前 v" + info.CurrentVersion + "，可在「设置 → 版本更新」中打开发布页下载。", Theme.Accent.Color, 8);
            }));
          } catch { }
        });
      }
    }

    /// <summary>第二个实例被唤醒时，把已在运行的主窗口还原并带到最前。</summary>
    public void ActivateExistingInstance() {
      try {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        if (!IsVisible) Show();
        Activate();
        bool oldTop = Topmost;
        Topmost = true; Topmost = oldTop;
        Focus();
      } catch { }
    }

    /// <summary>离屏截图模式：切主题 / 切页面并同步状态（不写配置）。</summary>
    public void PrepareShot(string page, bool dark) {
      Theme.Apply(dark);
      _themeBtn.Content = dark ? "浅色模式" : "深色模式";
      ApplyBrand();
      if (_sideCol != null) _sideCol.Width = new GridLength(Math.Max(176, Math.Min(280, Config.SideWidth)));
      if (page == "editor") {
        _page = "";
        ShowPage("editor", false);
        _title.Text = _editor.Title; _sub.Text = _editor.Subtitle;
      } else if (_page != page) {
        ShowPage(page, false);
      }
      RefreshEngineCard();
      _tools.SyncAll();
      _library.SyncEngine();
      _settings.SyncTheme();
      if (_appearance != null) _appearance.SyncFromState();
    }

    /// <summary>离屏截图用：打开某个脚本的编辑页。</summary>
    public void PrepareEditorShot(string scriptPath) {
      ScriptItem it = new ScriptItem();
      it.FilePath = scriptPath; it.Name = Path.GetFileNameWithoutExtension(scriptPath);
      _editor.Load(it);
    }
    #endregion
  }
}