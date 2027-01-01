using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace QmModern {
  /// <summary>内置自测：不触碰真实键鼠，用 Mock 宿主验证解释器 / 文件模型 / 引擎生命周期。</summary>
  public static class SelfTest {
    static StringBuilder _r;
    static int _pass, _fail;
    static string _dir;

    static void Check(string name, bool ok, string detail) {
      if (ok) _pass++; else _fail++;
      string line = (ok ? "PASS" : "FAIL") + " | " + name + (string.IsNullOrEmpty(detail) ? "" : " | " + detail);
      _r.AppendLine(line);
      try { if (_outPath != null) File.AppendAllText(_outPath, line + "\r\n", new UTF8Encoding(false)); } catch { }
    }
    static string _outPath;

    static string RunMock(string file, MockScriptHost host, int maxSteps, int maxRounds) {
      try {
        QScriptDoc doc = QScriptDoc.Load(file);
        QInterpreter it = new QInterpreter(doc, host);
        it.MaxSteps = maxSteps;
        it.MaxRounds = maxRounds;
        it.Run();
        return "OK";
      } catch (QTestLimitException) { return "LIMIT"; }
      catch (QStopException) { return "STOP"; }
      catch (QEndScriptException) { return "OK"; }
      catch (QError e) { return "ERR:" + e.Line + ":" + e.Message; }
      catch (Exception ex) { return "EX:" + ex.Message; }
    }

    static string RunCode(string code, MockScriptHost host, int maxSteps, int maxRounds) {
      try {
        QInterpreter it = new QInterpreter(code, host);
        it.MaxSteps = maxSteps;
        it.MaxRounds = maxRounds;
        it.Run();
        return "OK";
      } catch (QTestLimitException) { return "LIMIT"; }
      catch (QStopException) { return "STOP"; }
      catch (QEndScriptException) { return "OK"; }
      catch (QError e) { return "ERR:" + e.Line + ":" + e.Message; }
      catch (Exception ex) { return "EX:" + ex.Message; }
    }

    static bool BytesEqual(byte[] a, byte[] b) {
      if (a == null || b == null || a.Length != b.Length) return false;
      for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
      return true;
    }

    static string JoinActs(MockScriptHost h, int max) {
      int n = Math.Min(max, h.Acts.Count);
      StringBuilder sb = new StringBuilder();
      for (int i = 0; i < n; i++) { if (i > 0) sb.Append(" ; "); sb.Append(h.Acts[i]); }
      return sb.ToString();
    }

    static bool HasAct(MockScriptHost h, string prefix) {
      foreach (string a in h.Acts) if (a.StartsWith(prefix, StringComparison.Ordinal)) return true;
      return false;
    }

    static int CountAct(MockScriptHost h, string prefix) {
      int n = 0;
      foreach (string a in h.Acts) if (a.StartsWith(prefix, StringComparison.Ordinal)) n++;
      return n;
    }

    public static int Run(string outPath, string scriptDir) {
      _r = new StringBuilder();
      _pass = 0; _fail = 0;
      _dir = scriptDir;
      _outPath = outPath;
      try { File.WriteAllText(outPath, "自测开始 " + DateTime.Now.ToString("HH:mm:ss") + "\r\n", new UTF8Encoding(false)); } catch { }
      _r.AppendLine("天工工作台 · 夜穹鎏金 v" + UpdateChecker.CurrentVersion + " 自测报告 " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
      _r.AppendLine("脚本目录: " + _dir);
      _r.AppendLine(new string('-', 60));

      // 1. 编译全部脚本
      try {
        List<string> all = new List<string>();
        if (Directory.Exists(_dir)) {
          all.AddRange(Directory.GetFiles(_dir, "*.Q"));
          foreach (string sub in new string[] { "网页", "自动备份" }) {
            string sd = Path.Combine(_dir, sub);
            if (Directory.Exists(sd)) all.AddRange(Directory.GetFiles(sd, "*.Q"));
          }
        }
        int okCount = 0; List<string> bad = new List<string>();
        foreach (string f in all) {
          try {
            File.AppendAllText(_outPath, "  编译 " + Path.GetFileName(f) + "\r\n", new UTF8Encoding(false));
            QScriptDoc doc = QScriptDoc.Load(f);
            new QInterpreter(doc, new MockScriptHost());
            okCount++;
          } catch (Exception ex) { bad.Add(Path.GetFileName(f) + ": " + ex.Message); }
        }
        Check("编译全部 .Q 脚本 (" + all.Count + " 个)", all.Count >= 15 && bad.Count == 0, bad.Count == 0 ? okCount + " 个通过" : string.Join(" / ", bad.ToArray()));
      } catch (Exception ex) { Check("编译全部 .Q 脚本", false, ex.Message); }

      // 2. 逐脚本执行
      {
        MockScriptHost h = new MockScriptHost();
        string st = RunMock(Path.Combine(_dir, "鼠标左键连点器.Q"), h, 0, 1);
        Check("执行 鼠标左键连点器", st == "OK" && JoinActs(h, 5) == "LeftClick:1 ; Delay:20", st + " :: " + JoinActs(h, 5));
      }
      {
        MockScriptHost h = new MockScriptHost();
        string st = RunMock(Path.Combine(_dir, "我的脚本1.Q"), h, 200, 1);
        string exp = "MoveTo:1155,302 ; LeftClick:1 ; Delay:42000 ; MoveTo:1239,305 ; LeftClick:1 ; Delay:500 ; MoveTo:1155,302";
        Check("执行 我的脚本1（循环+冒号语句）", st == "LIMIT" && JoinActs(h, 7) == exp, st + " :: " + JoinActs(h, 7));
      }
      {
        MockScriptHost h = new MockScriptHost();
        string st = RunMock(Path.Combine(_dir, "连点器Pro.Q"), h, 400, 1);
        Check("执行 连点器Pro（UserVar DropList+If）", st == "LIMIT" && JoinActs(h, 4) == "LeftClick:1 ; Delay:50 ; LeftClick:1 ; Delay:50", st + " :: " + JoinActs(h, 4));
      }
      {
        MockScriptHost h = new MockScriptHost();
        string st = RunMock(Path.Combine(_dir, "自动翻页阅读器.Q"), h, 400, 1);
        Check("执行 自动翻页阅读器（ElseIf）", st == "LIMIT" && JoinActs(h, 2) == "KeyPress:34x1 ; Delay:5000", st + " :: " + JoinActs(h, 2));
      }
      {
        MockScriptHost h = new MockScriptHost();
        string st = RunMock(Path.Combine(_dir, "键盘连发器.Q"), h, 400, 1);
        Check("执行 键盘连发器", st == "LIMIT" && JoinActs(h, 2) == "KeyPress:32x1 ; Delay:100", st + " :: " + JoinActs(h, 2));
      }
      {
        MockScriptHost h = new MockScriptHost();
        string st = RunMock(Path.Combine(_dir, "防休眠助手.Q"), h, 400, 1);
        Check("执行 防休眠助手（KeyPress 135）", st == "LIMIT" && JoinActs(h, 2) == "KeyPress:135x1 ; Delay:60000", st + " :: " + JoinActs(h, 2));
      }
      {
        MockScriptHost h = new MockScriptHost();
        string st = RunMock(Path.Combine(_dir, "番茄钟休息提醒.Q"), h, 4000, 1);
        bool hasMsg = false;
        foreach (string a in h.Acts) if (a.StartsWith("MessageBox:已经过去 45 分钟啦")) hasMsg = true;
        Check("执行 番茄钟（For N + Message）", st == "LIMIT" && hasMsg && CountAct(h, "Delay:60000") >= 45,
          st + " :: Delay60000=" + CountAct(h, "Delay:60000") + " :: " + JoinActs(h, 6));
      }
      {
        MockScriptHost h = new MockScriptHost();
        string st = RunMock(Path.Combine(_dir, "自动喊话.Q"), h, 600, 1);
        string exp = "Delay:500 ; Say:这是自动喊的第1句话 ; KeyPress:13x1 ; Delay:3000 ; Say:这是自动喊的第2句话";
        Check("执行 自动喊话（SetSimMode+SayString）", st == "LIMIT" && JoinActs(h, 5) == exp, st + " :: " + JoinActs(h, 5));
      }
      {
        MockScriptHost h = new MockScriptHost();
        string st = RunMock(Path.Combine(_dir, "一键锁屏.Q"), h, 0, 1);
        Check("执行 一键锁屏（WScript.Shell.Run）", st == "OK" && JoinActs(h, 2) == "Run:rundll32.exe user32.dll,LockWorkStation", st + " :: " + JoinActs(h, 3));
      }
      {
        MockScriptHost h = new MockScriptHost();
        h.InputAnswers.Enqueue("25:00");
        h.InputAnswers.Enqueue("12:99");
        h.InputAnswers.Enqueue(DateTime.Now.ToString("H:mm"));
        string st = RunMock(Path.Combine(_dir, "自动定时关机.Q"), h, 800, 1);
        bool err1 = false, err2 = false, run = HasAct(h, "Run:shutdown /f /s /t 0");
        foreach (string a in h.Acts) {
          if (a.Contains("小时格式输入错误")) err1 = true;
          if (a.Contains("分钟格式输入错误")) err2 = true;
        }
        Check("执行 自动定时关机（Popup/InputBox/RegRead/时间函数）",
          (st == "LIMIT" || st == "OK") && err1 && err2 && HasAct(h, "Popup:") && CountAct(h, "InputBox:") >= 3 && run,
          st + " :: " + JoinActs(h, 30));
      }
      {
        MockScriptHost h = new MockScriptHost();
        string st = RunMock(Path.Combine(_dir, "自动备份", "自动备份功能说明.Q"), h, 0, 1);
        Check("执行 自动备份功能说明（Sub/Call/Plugin.Sys.GetDir）",
          st == "OK" && CountAct(h, "MessageBox:") == 3 && HasAct(h, "Run:" + h.MockDir + "\\QMScript\\自动备份"),
          st + " :: " + JoinActs(h, 6));
      }
      {
        MockScriptHost h = new MockScriptHost();
        h.WaitKeyVk = 89;
        string st = RunMock(Path.Combine(_dir, "工作台自我介绍.Q"), h, 8000, 1);
        bool ok = (st == "LIMIT" || st == "OK") && HasAct(h, "Run:notepad") && HasAct(h, "Say:") && HasAct(h, "KeyDown:18") &&
          HasAct(h, "KeyUp:18") && CountAct(h, "WaitKey") >= 2 && HasAct(h, "MoveTo:") && h.Acts.Count > 150;
        Check("执行 工作台自我介绍（Sub/Call/WaitKey/画圆）", ok,
          st + " :: acts=" + h.Acts.Count + " :: head=" + JoinActs(h, 8));
      }
      {
        MockScriptHost h = new MockScriptHost();
        string st = RunMock(Path.Combine(_dir, "脚本界面演示.Q"), h, 100, 1);
        Check("执行 脚本界面演示（MessageBox 后 EndScript）", st == "OK" && h.Acts.Count == 1 && h.Acts[0].StartsWith("MessageBox:"),
          st + " :: " + JoinActs(h, 3));
      }
      {
        string web = Path.Combine(_dir, "网页", "WQM-一键百度搜索.Q");
        if (File.Exists(web)) {
          MockScriptHost h = new MockScriptHost();
          string st = RunMock(web, h, 100, 1);
          Check("网页宏脚本给出清晰的不支持提示", st.StartsWith("ERR:") && st.Contains("未移植"), st);
        } else Check("网页宏脚本给出清晰的不支持提示", false, "文件不存在: " + web);
      }

      // 2b. 第八轮新增：工具清单、屏幕标尺、配色解析、两个新脚本
      {
        bool toolsOk = Tools.All.Length == 10 && Tools.Get("jiggle") != null && Tools.Get("ruler") != null &&
          Tools.Name("jiggle") == "鼠标防挂机" && Tools.Name("ruler") == "屏幕标尺";
        Check("原生工具清单（10 个，含鼠标防挂机 / 屏幕标尺）", toolsOk, "count=" + Tools.All.Length + " last=" + Tools.Name("ruler"));
      }
      {
        RulerResult r1 = RulerResult.Create(120, 80, 760, 560);
        RulerResult r0 = RulerResult.Create(10, 10, 10, 40);
        RulerResult r2 = RulerResult.Create(760, 560, 120, 80);
        bool ok = r1.Copied && r1.W == 640 && r1.H == 480 && r1.Text == "640 × 480" && !r0.Copied && r2.Text == "640 × 480" && r2.Copied;
        Check("屏幕标尺尺寸计算（反向拖拽 / 零宽不计）", ok, "r1=" + r1.Text + " copied=" + r1.Copied + " r0=" + r0.Copied + " r2=" + r2.Text);
      }
      {
        System.Windows.Media.Color c1;
        bool ok1 = Theme.TryParseHex(" #3d7eff ", out c1) && c1.R == 0x3D && c1.G == 0x7E && c1.B == 0xFF;
        bool ok2 = Theme.NormalizeHex("#abc") == "#AABBCC" && Theme.NormalizeHex("B8862E") == "#B8862E";
        bool ok3 = !Theme.TryParseHex("#12", out c1) && Theme.NormalizeHex("zzzzzz") == null && Theme.NormalizeHex(null) == null;
        Check("界面定制：颜色解析与规范化", ok1 && ok2 && ok3, "ok1=" + ok1 + " ok2=" + ok2 + " ok3=" + ok3);
      }
      {
        MockScriptHost h = new MockScriptHost();
        string st = RunMock(Path.Combine(_dir, "系统文件夹快开.Q"), h, 0, 1);
        Check("执行 系统文件夹快开（WScript.Shell.Run）", st == "OK" && h.Acts.Count == 1 && h.Acts[0] == "Run:explorer.exe shell:Downloads",
          st + " :: " + JoinActs(h, 3));
      }
      {
        MockScriptHost h = new MockScriptHost();
        h.ClipboardText = "  Hello   Q   World \r\n";
        string st = RunMock(Path.Combine(_dir, "剪贴板文本整理.Q"), h, 0, 1);
        bool ok = st == "OK" && h.ClipboardText == "Hello Q World" && h.Acts.Count == 2 &&
          h.Acts[0] == "SetClipboard:Hello Q World" && h.Acts[1].StartsWith("MessageBox:已整理并写回剪贴板");
        Check("执行 剪贴板文本整理（合并空白 / Replace）", ok, st + " :: cb=[" + h.ClipboardText + "] :: " + JoinActs(h, 3));
      }
      {
        MockScriptHost h = new MockScriptHost();
        h.ClipboardText = " \r\n\t ";
        string st = RunMock(Path.Combine(_dir, "剪贴板文本整理.Q"), h, 0, 1);
        bool ok = st == "OK" && h.ClipboardText == " \r\n\t " && h.Acts.Count == 1 && h.Acts[0].StartsWith("MessageBox:剪贴板里没有可整理的文本");
        Check("执行 剪贴板文本整理（空白剪贴板给出提示）", ok, st + " :: " + JoinActs(h, 2));
      }
      {
        string oldOverride = Config.OverridePath; bool oldSL = Config.SuppressLoad, oldSS = Config.SuppressSave;
        string cfgTmp = Path.Combine(Path.GetTempPath(), "qm_selftest_config.ini");
        try {
          try { File.Delete(cfgTmp); } catch { }
          Config.OverridePath = cfgTmp; Config.SuppressLoad = false; Config.SuppressSave = false;
          Config.ResetAppearance(); Config.JiggleSec = 75; Config.Selected = "jiggle";
          Config.ThemeName = "light"; Config.AccentHex = "#3D7EFF"; Config.Pattern = "grid";
          Config.BrandName = "测试工坊"; Config.BrandMeta = "TEST / 2026"; Config.SideWidth = 236;
          Config.Save();
          Config.ResetAllForShot();
          Config.Load();
          bool ok = Config.ThemeName == "light" && Config.AccentHex == "#3D7EFF" && Config.Pattern == "grid" &&
            Config.BrandName == "测试工坊" && Config.BrandMeta == "TEST / 2026" && Config.SideWidth == 236 &&
            Config.JiggleSec == 75 && Config.Selected == "jiggle";
          Check("Config 外观定制 / 防挂机 / 选中工具持久化", ok,
            "theme=" + Config.ThemeName + " accent=" + Config.AccentHex + " pattern=" + Config.Pattern + " brand=" + Config.BrandName + " meta=" + Config.BrandMeta + " side=" + Config.SideWidth + " jiggle=" + Config.JiggleSec + " sel=" + Config.Selected);
          try { File.Delete(cfgTmp); } catch { }
        } catch (Exception ex) { Check("Config 外观定制 / 防挂机 / 选中工具持久化", false, ex.Message); }
        finally {
          Config.OverridePath = oldOverride; Config.SuppressLoad = oldSL; Config.SuppressSave = oldSS;
          Config.ResetAllForShot();
        }
      }
      // 2c. 第九轮：新品牌默认值、旧配置迁移、图标与字体
      {
        string oldOverride = Config.OverridePath; bool oldSL = Config.SuppressLoad, oldSS = Config.SuppressSave;
        string cfgTmp = Path.Combine(Path.GetTempPath(), "qm_selftest_migrate.ini");
        try {
          Config.OverridePath = cfgTmp; Config.SuppressLoad = false; Config.SuppressSave = false;
          File.WriteAllLines(cfgTmp, new string[] {
            "theme=dark", "accent=", "pattern=dots", "brand=按键精灵", "brand_meta=QMACRO / 2014—2026",
            "side_width=210", "clicker_ms=88", "selected=clicker"
          });
          Config.ResetAllForShot();
          Config.Load();
          string[] saved = File.ReadAllLines(cfgTmp);
          bool savedHasV4 = false;
          foreach (string ln in saved) if (ln == "ui_version=4") savedHasV4 = true;
          bool ok = Config.BrandName == "天工" && Config.BrandMeta == "TIANGONG · AUTOMATION SUITE" &&
            Config.UiVersion == 4 && Config.SideWidth == 210 && Config.ClickerMs == 88 && savedHasV4;
          Check("Config 旧品牌/2014 迁移到天工并写回 v4", ok,
            "brand=" + Config.BrandName + " meta=" + Config.BrandMeta + " side=" + Config.SideWidth + " ms=" + Config.ClickerMs + " savedV4=" + savedHasV4);
          try { File.Delete(cfgTmp); } catch { }
        } catch (Exception ex) { Check("Config 旧品牌/2014 迁移到天工并写回 v4", false, ex.Message); }
        finally {
          Config.OverridePath = oldOverride; Config.SuppressLoad = oldSL; Config.SuppressSave = oldSS;
          Config.ResetAllForShot();
        }
      }
      {
        int badIcons = 0; int n = 0;
        foreach (string file in Directory.GetFiles(_dir, "*.Q")) n++;
        string[] glyphs = new string[] { "compass", "library", "palette", "settings-2", "cpu", "drafting-compass", "file-text", "search", "moon", "sun", "minus", "square", "copy", "x" };
        foreach (string g in glyphs) { if (!LucideIcons.Paths.ContainsKey(g)) badIcons++; }
        bool fontsOk = Ui.DisplayFont.IndexOf("Noto Serif SC", StringComparison.Ordinal) >= 0 &&
          Ui.UiFont.IndexOf("Microsoft YaHei UI", StringComparison.Ordinal) >= 0 &&
          Ui.NumFont.IndexOf("Cascadia Mono", StringComparison.Ordinal) >= 0 &&
          Ui.DisplayFont.IndexOf("SimSun", StringComparison.Ordinal) < 0;
        bool ok = badIcons == 0 && LucideIcons.Paths.Count >= 55 && fontsOk;
        int parseBad = 0;
        foreach (string k in LucideIcons.Paths.Keys) {
          try { System.Windows.Media.Geometry g = LucideIcons.Build(k); if (g == null) parseBad++; }
          catch { parseBad++; }
        }
        bool allParse = parseBad == 0;
        ok = ok && allParse;
        Check("Lucide 矢量图标与思源宋体/雅黑/Cascadia 字体体系", ok,
          "icons=" + LucideIcons.Paths.Count + " missing=" + badIcons + " parseBad=" + parseBad + " fonts=" + fontsOk + " scripts=" + n);
      }

      // 3. QScriptDoc 读写往返
      try {
        string tmp = Path.Combine(Path.GetTempPath(), "qm_selftest_doc.Q");
        File.Copy(Path.Combine(_dir, "连点器Pro.Q"), tmp, true);
        QScriptDoc d = QScriptDoc.Load(tmp);
        string oldMacro = d.GetValue("General", "MacroID");
        d.Description = "自测改名";
        d.BeginHotkey = 113; d.StopHotkey = 122; d.Enabled = true; d.RepeatType = 1; d.RepeatNumber = 3;
        d.Vars[0].SelectedValue = 1;
        d.WriteVarLine(d.Vars[0]);
        d.ApplyPropsToHeader();
        d.Save();
        QScriptDoc d2 = QScriptDoc.Load(tmp);
        bool ok = d2.Description == "自测改名" && d2.BeginHotkey == 113 && d2.StopHotkey == 122 && d2.Enabled && d2.RepeatType == 1 && d2.RepeatNumber == 3 &&
          d2.GetValue("General", "MacroID") == oldMacro && d2.GetValue("General", "SyntaxVersion") == "2" &&
          d2.Vars.Count == 2 && d2.Vars[0].SelectedValue == 1 && d2.Vars[1].NumText == "50" &&
          d2.CodeLines.Count == d.CodeLines.Count;
        Check("QScriptDoc 属性/UserVar 写回并重载", ok, "desc=" + d2.Description + " begin=" + d2.BeginHotkey + " stop=" + d2.StopHotkey + " en=" + d2.Enabled + " rt=" + d2.RepeatType + " rn=" + d2.RepeatNumber + " vars=" + d2.Vars.Count + " sel=" + (d2.Vars.Count > 0 ? d2.Vars[0].SelectedValue : -1) + " num1=" + (d2.Vars.Count > 1 ? d2.Vars[1].NumText : "?") + " lines=" + d2.CodeLines.Count + "/" + d.CodeLines.Count + " mid=" + d2.GetValue("General", "MacroID") + " sv=" + d2.GetValue("General", "SyntaxVersion"));
        // 字符串转义
        string s2 = QScriptDoc.Quote("说\"你好\"");
        Check("QScriptDoc 字符串引号转义", s2 == "\"说\"\"你好\"\"\"", s2);
        try { File.Delete(tmp); } catch { }
      } catch (Exception ex) { Check("QScriptDoc 属性/UserVar 写回并重载", false, ex.ToString()); }

      // 4. 新脚本模板 + 引擎生命周期
      try {
        string tmp = Path.Combine(Path.GetTempPath(), "qm_selftest_run.Q");
        QScriptDoc doc = new QScriptDoc();
        doc.FilePath = tmp;
        doc.Header.AddRange(new string[] { "[General]", "Description=生命周期测试", "SyntaxVersion=2", "BeginHotkey=112", "StopHotkey=123", "MacroID=TEST0001", "Enable=0", "[Repeat]", "Type=0", "Number=1", "[Comment]" });
        doc.CodeLines.AddRange(new string[] { "Rem a", "Delay 60000", "Goto a" });
        doc.Description = "生命周期测试";
        doc.ApplyPropsToHeader(); doc.Save();
        QScriptDoc ld = QScriptDoc.Load(tmp);
        Check("新建脚本模板可保存/加载", ld.Description == "生命周期测试" && ld.CodeLines.Count == 3, "desc=" + ld.Description + " count=" + ld.CodeLines.Count + " header=" + ld.Header.Count);

        Engine.StartScript("__selftest_stop__", "Rem a\nDelay 60000\nGoto a", 0, 1, _dir, "F12");
        Thread.Sleep(300);
        bool running = Engine.ActiveId == "qscript" && Engine.ActiveKind == "script";
        Engine.StopAll();
        bool stopped = Engine.ActiveId == null && Engine.LastScriptResult == "已手动停止";
        Check("引擎：启动脚本并 F9/停止（延时中可中断）", running && stopped, "running=" + running + " result=" + Engine.LastScriptResult);

        Engine.StartScript("__selftest_end__", "TracePrint 1\nEndScript\nLeftClick 1", 0, 1, _dir, "");
        string res1 = WaitDone(1500);
        Check("引擎：EndScript 正常结束且不执行后续语句", res1 == "脚本执行结束" && Engine.LastScriptOk, res1);

        Engine.StartScript("__selftest_err__", "LeftClick 1\nNoSuchCmd 123", 0, 1, _dir, "");
        string res2 = WaitDone(1500);
        Check("引擎：未知命令报错带行号", res2.Contains("第 2 行") && !Engine.LastScriptOk, res2);

        Engine.StartScript("__selftest_loop__", "Delay 30", 0, 2, _dir, "");
        string res3 = WaitDone(1500);
        Check("引擎：RepeatNumber=2 执行两遍", res3 == "执行完成", res3);

        try { File.Delete(tmp); } catch { }
      } catch (Exception ex) { Check("引擎生命周期", false, ex.ToString()); }

      // 5. 热键映射
      {
        bool ok = QScriptDoc.NameToVk("F12") == 123 && QScriptDoc.NameToVk("F1") == 112 && QScriptDoc.NameToVk("无") == 0 &&
          QScriptDoc.VkToName(121) == "F10" && QScriptDoc.VkToName(0) == "无" && QScriptDoc.NameToVk("A") == 65 && QScriptDoc.NameToVk("回车") == 13;
        Check("热键名称 <-> 虚拟键映射", ok, "");
      }

      // 6. 脚本文本编码自动识别（仓库 UTF-8 与运行时 GBK 均可直接读取）
      try {
        string template = "[General]\r\nDescription=编码测试\r\nSyntaxVersion=2\r\nBeginHotkey=112\r\nStopHotkey=123\r\nMacroID=ENC00001\r\nEnable=0\r\n[Repeat]\r\nType=0\r\nNumber=1\r\n[Comment]\r\n[Script]\r\nTracePrint 1\r\n";
        string tu = Path.Combine(Path.GetTempPath(), "qm_selftest_utf8.Q");
        string tg = Path.Combine(Path.GetTempPath(), "qm_selftest_gbk.Q");
        File.WriteAllText(tu, template, new UTF8Encoding(false));
        File.WriteAllText(tg, template, QScriptDoc.Gbk);
        QScriptDoc du = QScriptDoc.Load(tu);
        QScriptDoc dg = QScriptDoc.Load(tg);
        Check("QScriptDoc 自动识别 UTF-8 / GBK 脚本", du.Description == "编码测试" && dg.Description == "编码测试" && du.CodeLines.Count == 1 && du.CodeLines[0] == "TracePrint 1", "utf8=" + du.Description + " gbk=" + dg.Description);
        try { File.Delete(tu); } catch { }
        try { File.Delete(tg); } catch { }
      } catch (Exception ex) { Check("QScriptDoc 自动识别 UTF-8 / GBK 脚本", false, ex.ToString()); }

      // 7. 版本更新解析与比较（离线测试，不访问网络）
      try {
        string validUrl = "https://github.com/dream07218/tiangong-workbench/releases/tag/v9.9.9";
        string json = "{\"tag_name\":\"v9.9.9\",\"html_url\":\"" + validUrl + "\",\"body\":\"notes\"}";
        UpdateInfo newer = UpdateChecker.ParseRelease(json, "4.1.0");
        UpdateInfo same = UpdateChecker.ParseRelease(json, "9.9.9");
        UpdateInfo bad = UpdateChecker.ParseRelease("not json", "4.1.0");
        string evilJson = "{\"tag_name\":\"v9.9.9\",\"html_url\":\"https://evil.example/release\",\"body\":\"notes\"}";
        UpdateInfo evil = UpdateChecker.ParseRelease(evilJson, "4.1.0");
        Check("更新检查：解析 Release、版本比较与链接白名单",
          newer.Error.Length == 0 && newer.IsNewer && newer.Tag == "v9.9.9" && newer.HtmlUrl == validUrl && !same.IsNewer && bad.Error.Length > 0
          && evil.HtmlUrl == UpdateChecker.ReleasesUrl && !UpdateChecker.IsAllowedReleaseUrl("javascript:alert(1)"),
          "newer=" + newer.IsNewer + " same=" + same.IsNewer + " evilUrl=" + evil.HtmlUrl);
      } catch (Exception ex) { Check("更新检查：解析 Release 并比较版本号", false, ex.ToString()); }
      // 7b. 配置容错：非法值钳制、损坏回退 .bak、原子保存生成备份
      try {
        string oldOverride = Config.OverridePath; bool oldSL = Config.SuppressLoad, oldSS = Config.SuppressSave;
        string cfgTmp = Path.Combine(Path.GetTempPath(), "qm_selftest_cfg_atomic_" + Guid.NewGuid().ToString("N") + ".ini");
        try {
          Config.OverridePath = cfgTmp; Config.SuppressLoad = false; Config.SuppressSave = false;
          Config.ResetAllForShot(); Config.Save(); Config.Save();
          bool bakOk = File.Exists(cfgTmp + ".bak");
          File.WriteAllLines(cfgTmp, new string[] {
            "ui_version=4", "theme=dark", "side_width=9999", "clicker_btn=9", "clicker_ms=-5",
            "pager_sec=0", "repeat_ms=999999", "pomo_work=9999", "pomo_break=0", "jiggle_sec=1",
            "selected=not_a_tool", "update_check_on_startup=0"
          });
          Config.ResetAllForShot(); Config.Load();
          bool clampOk = Config.SideWidth == 280 && Config.ClickerBtn == 1 && Config.ClickerMs == 5 && Config.PagerSec == 1
            && Config.RepeatMs == 60000 && Config.PomoWork == 180 && Config.PomoBreak == 1 && Config.JiggleSec == 10
            && Config.Selected == "clicker" && !Config.UpdateCheckOnStartup;
          // 将钳制后的合法配置写盘两次，使 .bak 也持有合法的 ClickerMs=5
          Config.Save(); Config.Save();
          // 破坏主配置，保留正常 .bak，验证能回退恢复并给出提示
          Config.ResetAllForShot(); Config.ClickerMs = 123; Config.Save();
          File.WriteAllBytes(cfgTmp, new byte[] { 0x00, 0x01, 0xFF });
          Config.ResetAllForShot(); Config.Load();
          bool recoverOk = Config.LoadWarning.Length > 0 && Config.ClickerMs == 5;
          Check("配置：钳制非法值 / 原子保存备份 / 损坏回退", bakOk && clampOk && recoverOk,
            "bak=" + bakOk + " clamp=" + clampOk + " recover=" + recoverOk + " warn=" + Config.LoadWarning);
        } finally {
          try { File.Delete(cfgTmp); File.Delete(cfgTmp + ".bak"); File.Delete(cfgTmp + ".tmp"); } catch { }
          Config.OverridePath = oldOverride; Config.SuppressLoad = oldSL; Config.SuppressSave = oldSS;
          Config.LoadWarning = ""; Config.ResetAllForShot();
        }
      } catch (Exception ex) { Check("配置：钳制非法值 / 原子保存备份 / 损坏回退", false, ex.ToString()); }
      // 7c. 空脚本无限循环也必须能被 F9/StopAll 停止，不能空转占满 CPU
      try {
        Engine.StartScript("__selftest_empty_loop__", "", 1, 1, _dir, "");
        Thread.Sleep(120);
        Engine.StopAll();
        bool stopped = Engine.ActiveId == null && Engine.LastScriptResult == "已手动停止";
        Check("引擎：空脚本无限循环可被手动停止", stopped, "active=" + Engine.ActiveId + " result=" + Engine.LastScriptResult);
      } catch (Exception ex) { Check("引擎：空脚本无限循环可被手动停止", false, ex.ToString()); }
      // 7d. 高风险脚本必须在运行前给出风险说明（注释中的指令不算）
      try {
        bool safeOk = MainWindow.DescribeScriptRisks("TracePrint \"hello\"\n' RunApp \"cmd\"\nRem CreateObject") == null;
        string r1 = MainWindow.DescribeScriptRisks("RunApp \"notepad.exe\"");
        string r2 = MainWindow.DescribeScriptRisks("Set sh = CreateObject(\"WScript.Shell\")");
        bool riskOk = r1 != null && r1.Contains("RunApp") && r2 != null && r2.Contains("注册表");
        Check("脚本风险提示：RunApp/CreateObject 运行前确认，注释不误报", safeOk && riskOk, "safe=" + safeOk + " r1=" + (r1 ?? "null") + " r2=" + (r2 ?? "null"));
      } catch (Exception ex) { Check("脚本风险提示：RunApp/CreateObject 运行前确认，注释不误报", false, ex.ToString()); }

      // 8. 对话框返回码映射（Ask/Ask3/Popup）
      try {
        bool askOk = QDialogs.MapAsk(DialogResultCode.Yes) && !QDialogs.MapAsk(DialogResultCode.No) && !QDialogs.MapAsk(DialogResultCode.None)
          && DialogWindow.PrimaryChoiceFor(true) == DialogResultCode.Yes && DialogWindow.PrimaryChoiceFor(false) == DialogResultCode.Ok;
        bool ask3Ok = QDialogs.MapAsk3(DialogResultCode.Yes) == 1 && QDialogs.MapAsk3(DialogResultCode.No) == 2
          && QDialogs.MapAsk3(DialogResultCode.Cancel) == 0 && QDialogs.MapAsk3(DialogResultCode.None) == 0;
        bool popupOk = QDialogs.MapPopupResult(DialogResultCode.Ok, false) == 1 && QDialogs.MapPopupResult(DialogResultCode.Cancel, false) == 2
          && QDialogs.MapPopupResult(DialogResultCode.Abort, false) == 3 && QDialogs.MapPopupResult(DialogResultCode.Retry, false) == 4
          && QDialogs.MapPopupResult(DialogResultCode.Ignore, false) == 5 && QDialogs.MapPopupResult(DialogResultCode.Yes, false) == 6
          && QDialogs.MapPopupResult(DialogResultCode.No, false) == 7 && QDialogs.MapPopupResult(DialogResultCode.None, true) == -1
          && QDialogs.MapPopupResult(DialogResultCode.None, false) == 0;
        Check("对话框返回码：Ask/Ask3/Popup 与超时 -1", askOk && ask3Ok && popupOk, "ask=" + askOk + " ask3=" + ask3Ok + " popup=" + popupOk);
      } catch (Exception ex) { Check("对话框返回码：Ask/Ask3/Popup 与超时 -1", false, ex.ToString()); }

      // 9. 中键点击 / 鼠标三键分派
      try {
        MockScriptHost h = new MockScriptHost();
        string st = RunCode("LeftClick 2\nRightClick 1\nMiddleClick 3", h, 0, 1);
        string acts = JoinActs(h, 5);
        Check("LeftClick/RightClick/MiddleClick 分派到左/右/中键", st == "OK" && acts == "LeftClick:2 ; RightClick:1 ; MiddleClick:3", st + " :: " + acts);
      } catch (Exception ex) { Check("LeftClick/RightClick/MiddleClick 分派到左/右/中键", false, ex.ToString()); }

      // 10. GBK 编码边缘：B0 A1(啊) 恰为合法 UTF-8；emoji 保存被阻止且原文件不变；DropList 引号内 } | 解析
      try {
        string tmpG = Path.Combine(Path.GetTempPath(), "qm_selftest_gbk_aword_" + Guid.NewGuid().ToString("N") + ".Q");
        string gbkTemplate = "[General]\r\nDescription=啊\r\nSyntaxVersion=2\r\nBeginHotkey=112\r\nStopHotkey=123\r\nMacroID=ENC00002\r\nEnable=0\r\n[Repeat]\r\nType=0\r\nNumber=1\r\n[Comment]\r\n[Script]\r\nTracePrint 1\r\n";
        File.WriteAllText(tmpG, gbkTemplate, QScriptDoc.Gbk);
        QScriptDoc dG = QScriptDoc.Load(tmpG);
        Check("GBK 文本恰为合法 UTF-8 时仍按 GBK 正确解码（啊 = B0 A1）", dG.Description == "啊", "desc=" + dG.Description);
        try { File.Delete(tmpG); } catch { }

        string tmpE = Path.Combine(Path.GetTempPath(), "qm_selftest_gbk_emoji_" + Guid.NewGuid().ToString("N") + ".Q");
        QScriptDoc dE = new QScriptDoc();
        dE.FilePath = tmpE;
        dE.Header.AddRange(new string[] { "[General]", "Description=编码测试", "SyntaxVersion=2", "BeginHotkey=112", "StopHotkey=123", "MacroID=ENC00003", "Enable=0", "[Repeat]", "Type=0", "Number=1", "[Comment]" });
        dE.CodeLines.AddRange(new string[] { "TracePrint 1" });
        dE.Description = "编码测试";
        dE.ApplyPropsToHeader(); dE.Save();
        byte[] before = File.ReadAllBytes(tmpE);
        dE.Description = "带表情😀的说明";
        dE.ApplyPropsToHeader();
        bool blocked = false; string errMsg = "";
        try { dE.Save(); } catch (InvalidOperationException ex) { blocked = true; errMsg = ex.Message; }
        QScriptDoc dE2 = QScriptDoc.Load(tmpE);
        bool unchanged = blocked && dE2.Description == "编码测试" && BytesEqual(before, File.ReadAllBytes(tmpE)) && errMsg.Contains("GBK");
        Check("保存含 emoji 的脚本被阻止且不损坏原文件", unchanged, errMsg);
        try { File.Delete(tmpE); File.Delete(tmpE + ".bak"); File.Delete(tmpE + ".tmp"); } catch { }

        QScriptDoc dl = new QScriptDoc();
        dl.CodeLines.Add("UserVar mode=DropList{\"a}b\":1|\"c|d\" : 2|\"含\"\"引号\":3}=2 说明");
        dl.ReparseVars();
        bool dropOk = dl.Vars.Count == 1 && dl.Vars[0].Kind == "droplist" && dl.Vars[0].OptionLabels.Count == 3
          && dl.Vars[0].OptionLabels[0] == "a}b" && dl.Vars[0].OptionLabels[1] == "c|d" && dl.Vars[0].OptionLabels[2] == "含\"引号"
          && dl.Vars[0].OptionValues[0] == 1 && dl.Vars[0].OptionValues[1] == 2 && dl.Vars[0].OptionValues[2] == 3
          && dl.Vars[0].SelectedValue == 2 && dl.Vars[0].Desc == "说明";
        Check("DropList 标签含 } / | / 转义引号可正确解析", dropOk,
          dl.Vars.Count == 1 ? ("n=" + dl.Vars[0].OptionLabels.Count + " labels=" + string.Join(",", dl.Vars[0].OptionLabels.ToArray())) : "vars=" + dl.Vars.Count);
      } catch (Exception ex) { Check("GBK/emoji/DropList 编码解析", false, ex.ToString()); }

      // 11. 热键配置：越界值读取后被钳制、F1–F12 合法性（排除 F8/F9）
      try {
        string tmpH = Path.Combine(Path.GetTempPath(), "qm_selftest_hotkey_" + Guid.NewGuid().ToString("N") + ".Q");
        string badHot = "[General]\r\nDescription=热键测试\r\nSyntaxVersion=2\r\nBeginHotkey=65\r\nStopHotkey=124\r\nMacroID=HK000001\r\nEnable=1\r\n[Repeat]\r\nType=0\r\nNumber=1\r\n[Comment]\r\n[Script]\r\nTracePrint 1\r\n";
        File.WriteAllText(tmpH, badHot, new UTF8Encoding(false));
        QScriptDoc dh = QScriptDoc.Load(tmpH);
        bool ok = dh.BeginHotkey == 0 && dh.StopHotkey == 0
          && MainWindow.IsValidScriptFunctionKey(112) && !MainWindow.IsValidScriptFunctionKey(120)
          && !MainWindow.IsValidScriptFunctionKey(119) && !MainWindow.IsValidScriptFunctionKey(124) && MainWindow.IsValidScriptFunctionKey(123);
        Check("热键读取：非功能键/F8/F9 越界值钳制为 0", ok, "begin=" + dh.BeginHotkey + " stop=" + dh.StopHotkey);
        try { File.Delete(tmpH); } catch { }
      } catch (Exception ex) { Check("热键读取：非功能键/F8/F9 越界值钳制为 0", false, ex.ToString()); }

      // 12. 解释器递归保护 + WshShell.Run(wait/style/退出码) + 启动命令解析
      try {
        MockScriptHost h1 = new MockScriptHost();
        string st1 = RunCode("Sub A()\n    Call A()\nEnd Sub\nCall A()", h1, 0, 1);
        MockScriptHost h2 = new MockScriptHost();
        string st2 = RunCode("Sub B()\n    B\nEnd Sub\nB", h2, 0, 1);
        bool recOk = st1.StartsWith("ERR:") && st1.Contains("递归") && st2.StartsWith("ERR:") && st2.Contains("递归");
        Check("解释器：无限递归返回带行号错误而不栈溢出", recOk, "call=" + st1 + " / cmd=" + st2);

        MockScriptHost h3 = new MockScriptHost();
        h3.RunExitCode = 7;
        string st3 = RunCode("Set sh = CreateObject(\"WScript.Shell\")\nr = sh.Run(\"notepad.exe\", 2, True)\nTracePrint r", h3, 0, 1);
        bool runOk = st3 == "OK" && HasAct(h3, "Run:notepad.exe") && h3.LastRunWait && h3.LastRunStyle == 2 && HasAct(h3, "Trace:7");
        MockScriptHost h4 = new MockScriptHost();
        string st4 = RunCode("Set sh = CreateObject(\"WScript.Shell\")\nr = sh.Run(\"notepad.exe\")", h4, 0, 1);
        bool runDefaultOk = st4 == "OK" && !h4.LastRunWait && h4.LastRunStyle == 1;
        Check("WScript.Shell.Run：windowStyle / wait / 退出码传递", runOk && runDefaultOk,
          st3 + " wait=" + h3.LastRunWait + " style=" + h3.LastRunStyle + " / " + st4 + " wait=" + h4.LastRunWait + " style=" + h4.LastRunStyle);

        string f1, a1, f2, a2, f3, a3;
        Win32ScriptHost.SplitCommandLine("\"C:\\Program Files\\App\\a.exe\" --flag \"x y\"", out f1, out a1);
        Win32ScriptHost.SplitCommandLine("notepad.exe C:\\a b.txt", out f2, out a2);
        Win32ScriptHost.SplitCommandLine("\"C:\\Program Files\\My App\\x.exe\"", out f3, out a3);
        bool parseOk = f1 == "C:\\Program Files\\App\\a.exe" && a1 == "--flag \"x y\"" && f2 == "notepad.exe" && a2 == "C:\\a b.txt"
          && f3 == "C:\\Program Files\\My App\\x.exe" && a3 == ""
          && Win32ScriptHost.MapWindowStyle(0) == System.Diagnostics.ProcessWindowStyle.Hidden
          && Win32ScriptHost.MapWindowStyle(2) == System.Diagnostics.ProcessWindowStyle.Minimized
          && Win32ScriptHost.MapWindowStyle(3) == System.Diagnostics.ProcessWindowStyle.Maximized
          && Win32ScriptHost.MapWindowStyle(1) == System.Diagnostics.ProcessWindowStyle.Normal;
        Check("Win32 RunCommand：带引号路径/空格参数/窗口样式解析", parseOk, "f1=" + f1 + " a1=" + a1 + " f2=" + f2 + " a2=" + a2);
      } catch (Exception ex) { Check("解释器递归保护 / RunCommand 测试", false, ex.ToString()); }

      // 13. 更新检查节流：未来时间戳/过期/近期
      try {
        DateTime nowUtc = new DateTime(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc);
        bool ok = UpdateChecker.IsAutoCheckDue(0, nowUtc)
          && UpdateChecker.IsAutoCheckDue(nowUtc.AddHours(2).Ticks, nowUtc)
          && UpdateChecker.IsAutoCheckDue(nowUtc.AddHours(-25).Ticks, nowUtc)
          && !UpdateChecker.IsAutoCheckDue(nowUtc.AddHours(-1).Ticks, nowUtc)
          && !UpdateChecker.IsAutoCheckDue(nowUtc.AddMinutes(-10).Ticks, nowUtc);
        Check("更新检查节流：失败不写时间戳，未来时间戳视为无效", ok, "");
      } catch (Exception ex) { Check("更新检查节流：失败不写时间戳，未来时间戳视为无效", false, ex.ToString()); }

      // 14. 风险扫描字符串字面量抑制误报
      try {
        string fake = "MsgBox \"RunApp is demo\"\n' RunApp x\nRem CreateObject(\"WScript.Shell\")\nTracePrint \"WScript.Shell\"";
        bool noFalse = MainWindow.DescribeScriptRisks(fake) == null;
        bool realRun = MainWindow.DescribeScriptRisks("MsgBox \"ok\"\nRunApp \"notepad.exe\"") != null;
        bool realShell = MainWindow.DescribeScriptRisks("x = CreateObject(\"WScript.Shell\")") != null;
        Check("风险提示：字符串字面量中的 RunApp/CreateObject 不误报", noFalse && realRun && realShell,
          "noFalse=" + noFalse + " realRun=" + realRun + " realShell=" + realShell);
      } catch (Exception ex) { Check("风险提示：字符串字面量中的 RunApp/CreateObject 不误报", false, ex.ToString()); }

      // 15. 注册表读写（只读系统 ProductName + HKCU 自测键写读清理）
      try {
        Win32ScriptHost wh = new Win32ScriptHost(delegate { return false; });
        string product = wh.RegRead(@"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProductName");
        string sub = @"Software\TianGongWorkbenchSelfTest_" + Guid.NewGuid().ToString("N");
        string full = @"HKCU\" + sub + @"\Probe";
        bool writeRead = false; string readBack = "";
        try {
          wh.RegWrite(full, "hello-天工");
          readBack = wh.RegRead(full);
          writeRead = readBack == "hello-天工";
        } finally {
          try { Registry.CurrentUser.DeleteSubKeyTree(sub, false); } catch { }
        }
        bool afterClean = wh.RegRead(full) == "";
        bool unknownRoot = wh.RegRead(@"BOGUS\X\Y") == "";
        Check("注册表：HKLM 只读读取、HKCU 建键写入读回并清理", product.Length > 0 && writeRead && afterClean && unknownRoot,
          "product=" + product + " readBack=" + readBack + " afterClean=" + afterClean);
      } catch (Exception ex) { Check("注册表：HKLM 只读读取、HKCU 建键写入读回并清理", false, ex.ToString()); }

      // 16. 第七轮专家复审回归：UserVar 传参 / RunApp 等待 / While 不误吞 Exit / FIX INT / Sub 作用域 / 风险词法 / 对比度 / Config.Save
      try {
        // 16.1 UserVar 当前值经 initialVars 传入解释器（编辑页运行路径），默认值路径仍可用
        QScriptDoc uvd = new QScriptDoc();
        uvd.CodeLines.Add("UserVar count=5 次数");
        uvd.CodeLines.Add("TracePrint count");
        uvd.ReparseVars();
        uvd.Vars[0].NumText = "42";
        MockScriptHost uv1 = new MockScriptHost();
        string uvst1 = "";
        try {
          QInterpreter it = new QInterpreter(string.Join("\n", uvd.CodeLines.ToArray()), uv1, QInterpreter.VarsFromDoc(uvd));
          it.MaxSteps = 50; it.MaxRounds = 1; it.Run(); uvst1 = "OK";
        } catch (Exception ex) { uvst1 = "EX:" + ex.Message; }
        MockScriptHost uv2 = new MockScriptHost();
        string uvst2 = RunCode("UserVar count=5 次数\nTracePrint count", uv2, 50, 1);
        Check("解释器：initialVars 覆盖 UserVar 默认值（编辑页运行传参）",
          uvst1 == "OK" && HasAct(uv1, "Trace:42") && uvst2 == "OK" && HasAct(uv2, "Trace:5"),
          uvst1 + " :: " + JoinActs(uv1, 2) + " / " + uvst2 + " :: " + JoinActs(uv2, 2));

        // 16.2 RunApp 函数形式：等待退出并返回退出码、窗口样式传递
        MockScriptHost ra = new MockScriptHost();
        ra.RunExitCode = 9;
        string rast = RunCode("r = RunApp(\"notepad.exe\", True, 2)\nTracePrint r", ra, 50, 1);
        bool raOk = rast == "OK" && HasAct(ra, "Run:notepad.exe") && ra.LastRunWait && ra.LastRunStyle == 2 && HasAct(ra, "Trace:9");
        Check("解释器：RunApp 等待并返回退出码（wait/style）", raOk,
          rast + " wait=" + ra.LastRunWait + " style=" + ra.LastRunStyle + " :: " + JoinActs(ra, 3));

        // 16.3 While 只响应 Exit While，不吞掉外层 For 的 Exit For；Exit While 正常跳出
        MockScriptHost wh = new MockScriptHost();
        string whst = RunCode("c = 0\nFor i = 1 To 5\n  c = c + 1\n  While True\n    Exit For\n  Wend\nNext\nTracePrint c", wh, 200, 1);
        MockScriptHost ww = new MockScriptHost();
        string wwst = RunCode("c = 0\nWhile c < 9\n  c = c + 1\n  If c = 3 Then\n    Exit While\n  End If\nWend\nTracePrint c", ww, 200, 1);
        bool whileOk = whst == "OK" && HasAct(wh, "Trace:1") && wwst == "OK" && HasAct(ww, "Trace:3");
        Check("解释器：While 不误吞外层 Exit For，Exit While 正常跳出", whileOk,
          whst + " :: " + JoinActs(wh, 2) + " / " + wwst + " :: " + JoinActs(ww, 2));

        // 16.4 INT 向下取整 / FIX 向零截断（负数语义）
        MockScriptHost fx = new MockScriptHost();
        string fxst = RunCode("TracePrint FIX(-1.2)\nTracePrint INT(-1.2)\nTracePrint FIX(1.8)\nTracePrint INT(1.8)", fx, 50, 1);
        bool fxOk = fxst == "OK" && JoinActs(fx, 4) == "Trace:-1 ; Trace:-2 ; Trace:1 ; Trace:1";
        Check("解释器：FIX 向零截断、INT 向下取整（负数差异）", fxOk, fxst + " :: " + JoinActs(fx, 4));

        // 16.5 Sub/Function 作用域：实参与 Dim 局部不污染全局、未声明变量读写全局、递归逐层恢复、Exit Sub 正常收尾
        MockScriptHost sc = new MockScriptHost();
        string scopeCode =
          "g = 1\nx = 10\nz = 3\nCall S(5)\nAddG\nTracePrint g\nTracePrint x\nTracePrint z\n" +
          "Call Early\nTracePrint g\n" +
          "acc = 1\nCall Mul(4)\nTracePrint acc\n" +
          "TracePrint Fact(5)\n" +
          "Sub S(a)\n  Dim x, y, z\n  g = g + a\n  x = 99\n  y = 7\n  z = 8\n  TracePrint x\nEnd Sub\n" +
          "Sub AddG()\n  g = g + 10\nEnd Sub\n" +
          "Sub Early()\n  g = g + 100\n  Exit Sub\n  g = 999\nEnd Sub\n" +
          "Sub Mul(n)\n  If n > 1 Then\n    acc = acc * n\n    Call Mul(n - 1)\n    If n = 4 Then\n      acc = acc * 1\n    End If\n    TracePrint n\n  End If\nEnd Sub\n" +
          "Function Fact(k)\n  If k <= 1 Then\n    Fact = 1\n  Else\n    Fact = k * Fact(k - 1)\n  End If\nEnd Function";
        string scst = RunCode(scopeCode, sc, 500, 1);
        // 预期：Sub 内 x=99；S 后全局 g=16；全局 x=10；全局 z=3；AddG+Early 后 g=116；递归逐层 Trace 2,3,4；acc=24；Fact(5)=120
        string expSc = "Trace:99 ; Trace:16 ; Trace:10 ; Trace:3 ; Trace:116 ; Trace:2 ; Trace:3 ; Trace:4 ; Trace:24 ; Trace:120";
        bool scOk = scst == "OK" && JoinActs(sc, 12) == expSc;
        Check("解释器：Sub/Function 局部作用域、全局变量、递归与 Exit Sub", scOk, scst + " :: " + JoinActs(sc, 12));

        // 16.6 风险扫描词法：注释/字符串不误报，标签 REM 后同行的冒号语句仍检出风险
        bool c1 = MainWindow.DescribeScriptRisks("// RunApp \"notepad.exe\"") == null;
        bool c2 = MainWindow.DescribeScriptRisks("Rem L : RunApp \"notepad.exe\"") != null;
        bool c3 = MainWindow.DescribeScriptRisks("x = \"RunApp CreateObject WScript.Shell\"\n' RunApp x") == null;
        bool c4 = MainWindow.DescribeScriptRisks("Rem CreateObject(\"WScript.Shell\")") == null;
        bool c5 = MainWindow.DescribeScriptRisks("Rem L : x = CreateObject(\"WScript.Shell\")") != null;
        Check("风险提示词法：注释/字符串/标签行不误报，同行冒号语句仍检出", c1 && c2 && c3 && c4 && c5,
          "c1=" + c1 + " c2=" + c2 + " c3=" + c3 + " c4=" + c4 + " c5=" + c5);

        // 16.7 WCAG 对比度：默认浅/深色关键文字 ≥ 4.5，强调文字自动校正 ≥ 4.6，按钮文字自动选黑白
        Color lightBg = Color.FromRgb(0xFB, 0xFA, 0xF5), darkBg = Color.FromRgb(0x10, 0x19, 0x27);
        double rLightAccent = Theme.ContrastRatio(Color.FromRgb(0x82, 0x53, 0x1A), lightBg);
        double rLightText2 = Theme.ContrastRatio(Color.FromRgb(0x48, 0x54, 0x65), lightBg);
        double rLightText3 = Theme.ContrastRatio(Color.FromRgb(0x55, 0x61, 0x72), lightBg);
        double rLightSucc = Theme.ContrastRatio(Color.FromRgb(0x0F, 0x6E, 0x4E), lightBg);
        double rLightDanger = Theme.ContrastRatio(Color.FromRgb(0xAC, 0x2E, 0x3C), lightBg);
        double rLightWarn = Theme.ContrastRatio(Color.FromRgb(0x7E, 0x4F, 0x10), lightBg);
        double rDarkAccent = Theme.ContrastRatio(Color.FromRgb(0xE7, 0xB7, 0x5C), darkBg);
        double rDarkText3 = Theme.ContrastRatio(Color.FromRgb(0x8C, 0x9B, 0xB3), darkBg);
        double rEmphLight = Theme.ContrastRatio(Theme.AccessibleForeground(Color.FromRgb(0xE7, 0xB7, 0x5C), lightBg, false), lightBg);
        double rEmphDark = Theme.ContrastRatio(Theme.AccessibleForeground(Color.FromRgb(0x1F, 0x4F, 0x9A), darkBg, true), darkBg);
        Color chooseY = Theme.ChooseAccentText(Colors.Yellow), chooseN = Theme.ChooseAccentText(Color.FromRgb(0x10, 0x19, 0x27));
        bool chooseOk = Theme.ContrastRatio(chooseY, Colors.Yellow) >= 4.5 && Theme.ContrastRatio(chooseN, Color.FromRgb(0x10, 0x19, 0x27)) >= 4.5;
        bool contrastOk = rLightAccent >= 4.5 && rLightText2 >= 4.5 && rLightText3 >= 4.5 && rLightSucc >= 4.5 && rLightDanger >= 4.5 && rLightWarn >= 4.5
          && rDarkAccent >= 4.5 && rDarkText3 >= 4.5 && rEmphLight >= 4.6 && rEmphDark >= 4.6 && chooseOk;
        Check("主题：默认浅/深色文字对比度与 Emphasis 自动校正（WCAG AA）", contrastOk,
          string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "light accent={0:F2} t2={1:F2} t3={2:F2} succ={3:F2} danger={4:F2} warn={5:F2} / dark accent={6:F2} t3={7:F2} / emph L={8:F2} D={9:F2} choose={10}",
            rLightAccent, rLightText2, rLightText3, rLightSucc, rLightDanger, rLightWarn, rDarkAccent, rDarkText3, rEmphLight, rEmphDark, chooseOk));
      } catch (Exception ex) { Check("第七轮复审解释器/风险/对比度回归", false, ex.ToString()); }

      // 17. Config.Save 失败：返回 false、记录 LastSaveError、只通知一次；恢复可写后成功清零
      try {
        string origOverride = Config.OverridePath; bool origSuppress = Config.SuppressSave;
        bool origSaveOk = Config.LastSaveOk; string origSaveErr = Config.LastSaveError; Action<string> origHandler = Config.SaveFailed;
        string cfgDir = Path.Combine(Path.GetTempPath(), "tg_cfg_selftest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(cfgDir);
        try {
          string good = Path.Combine(cfgDir, "config.ini");
          Config.OverridePath = good; Config.SuppressSave = false; Config.LastSaveOk = true; Config.LastSaveError = "";
          int notices = 0; string noticeMsg = "";
          Config.SaveFailed = delegate(string m) { notices++; noticeMsg = m ?? ""; };
          bool firstOk = Config.Save();
          Config.OverridePath = cfgDir; // 目标是已存在目录，写临时文件后替换失败
          bool secondOk = Config.Save();
          bool thirdOk = Config.Save();
          bool failedOnce = !secondOk && !thirdOk && notices == 1 && noticeMsg.Length > 0 && !Config.LastSaveOk && Config.LastSaveError.Length > 0;
          Config.OverridePath = good;
          bool recovered = Config.Save() && Config.LastSaveOk && Config.LastSaveError.Length == 0;
          Check("Config.Save：失败返回 false/记录错误并只通知一次，恢复后清零", firstOk && failedOnce && recovered,
            "first=" + firstOk + " failedOnce=" + failedOnce + " notices=" + notices + " recovered=" + recovered + " err=" + noticeMsg);
        } finally {
          Config.OverridePath = origOverride; Config.SuppressSave = origSuppress;
          Config.LastSaveOk = origSaveOk; Config.LastSaveError = origSaveErr; Config.SaveFailed = origHandler;
          try { Directory.Delete(cfgDir, true); } catch { }
        }
      } catch (Exception ex) { Check("Config.Save 失败通知与恢复测试", false, ex.ToString()); }

      // 18. 第八轮专家复审 12 项回归
      // 18.1 单行 If：冒号归属 Then 子句、Else、嵌套、Call/Set/Goto/EndScript、条件分支内 Dim 仍为局部
      try {
        MockScriptHost ih = new MockScriptHost();
        string inlineCode =
          "a = 0\nb = 0\n" +
          "If False Then a = 1 : b = 2\n" +
          "TracePrint a * 10 + b\n" +
          "If True Then a = 3 : b = 4\n" +
          "TracePrint a * 10 + b\n" +
          "If False Then a = 5 Else a = 6\n" +
          "TracePrint a\n" +
          "If False Then a = 7 Else a = 8 : b = 9\n" +
          "TracePrint a * 10 + b\n" +
          "If True Then If False Then a = 1 Else a = 2\n" +
          "TracePrint a\n" +
          "g = 0\n" +
          "If True Then Call Bump()\n" +
          "TracePrint g\n" +
          "If True Then Set a = 11\n" +
          "TracePrint a\n" +
          "If True Then GoTo Hit\n" +
          "a = 99\n" +
          "REM Hit\n" +
          "TracePrint a\n" +
          "If True Then If False Then a = 101 Else a = 102 Else a = 103\n" +
          "TracePrint a\n" +
          "If False Then If True Then a = 201 Else a = 202 Else a = 203\n" +
          "TracePrint a\n" +
          "If False Then If True Then a = 301 Else a = 302\n" +
          "TracePrint a\n" +
          "If False Then GoTo Hit\n" +
          "If True Then EndScript\n" +
          "TracePrint 999\n" +
          "Sub Bump()\n  g = g + 1\nEnd Sub";
        string ist = RunCode(inlineCode, ih, 500, 1);
        string iexp = "Trace:0 ; Trace:34 ; Trace:6 ; Trace:89 ; Trace:2 ; Trace:1 ; Trace:11 ; Trace:11 ; Trace:102 ; Trace:203 ; Trace:203";
        bool iok = ist == "OK" && JoinActs(ih, 20) == iexp;
        Check("单行 If：冒号归属/Else/嵌套（含外层 Else）/Call/Set/Goto/EndScript 解析与执行", iok, ist + " :: " + JoinActs(ih, 20));

        MockScriptHost dh = new MockScriptHost();
        string dimCode = "x = 10\nCall S(False)\nTracePrint x\nCall S(True)\nTracePrint x\nSub S(flag)\n  If flag Then Dim x\n  x = 5\nEnd Sub";
        string dst = RunCode(dimCode, dh, 200, 1);
        bool dok = dst == "OK" && JoinActs(dh, 2) == "Trace:10 ; Trace:10";
        Check("解释器：未执行分支里的 Dim 也预声明为局部变量，不污染全局", dok, dst + " :: " + JoinActs(dh, 2));
      } catch (Exception ex) { Check("单行 If / 条件 Dim 局部变量", false, ex.ToString()); }

      // 18.2 UserVar 数字输入校验
      try {
        MethodInfo numMi = typeof(EditorPage).GetMethod("IsValidNumberText", BindingFlags.NonPublic | BindingFlags.Static);
        Func<string, bool> validNum = delegate(string s) { return numMi != null && (bool)numMi.Invoke(null, new object[] { s }); };
        bool numOk = numMi != null && validNum("100") && validNum("-5") && validNum("0.5") && validNum("1e3") && validNum("+2.5e-2")
          && !validNum("5 6") && !validNum("abc") && !validNum("") && !validNum("1,000") && !validNum("NaN") && !validNum("Infinity") && !validNum("1e");
        Check("UserVar 数字校验：接受有效数值，拒绝空格分隔/字母/NaN/Infinity", numOk,
          "100=" + validNum("100") + " 5space6=" + validNum("5 6") + " nan=" + validNum("NaN"));
      } catch (Exception ex) { Check("UserVar 数字校验", false, ex.ToString()); }

      // 18.3 录制延迟累积：过短间隔不推进基准时间
      try {
        Type msType = typeof(MacroSession);
        FieldInfo lastField = msType.GetField("_lastMs", BindingFlags.NonPublic | BindingFlags.Instance);
        MethodInfo pushMi = msType.GetMethod("PushDelay", BindingFlags.NonPublic | BindingFlags.Instance);
        MacroSession s1 = new MacroSession();
        lastField.SetValue(s1, 0.0);
        pushMi.Invoke(s1, new object[] { 100.0 }); // 首动作前 <500ms 仅重置基准
        bool firstReset = s1.Lines.Count == 0 && Math.Abs((double)lastField.GetValue(s1) - 100.0) < 0.001;
        s1.Lines.Add("KeyPress 65,1"); // 与 KeyDown 一致：PushDelay 后立即写入首个动作
        pushMi.Invoke(s1, new object[] { 220.0 }); // 120ms 写入 Delay
        MacroSession s2 = new MacroSession();
        s2.Lines.Add("KeyPress 66,1"); // 模拟已有首个动作
        lastField.SetValue(s2, 1000.0);
        pushMi.Invoke(s2, new object[] { 1010.0 }); // 10ms 跳过，不推进
        pushMi.Invoke(s2, new object[] { 1035.0 }); // 累计 35ms
        pushMi.Invoke(s2, new object[] { 1045.0 }); // 10ms 跳过，不推进
        pushMi.Invoke(s2, new object[] { 1060.0 }); // 累计 25ms
        string s2Lines = string.Join(" / ", s2.Lines.ToArray());
        bool recOk = lastField != null && pushMi != null && firstReset && s1.Lines.Count == 2 && s1.Lines[1] == "Delay 120"
          && s2.Lines.Count == 3 && s2.Lines[1] == "Delay 35" && s2.Lines[2] == "Delay 25";
        Check("宏录制：快速动作不推进延迟基准，累计间隔保留不压缩", recOk,
          "firstReset=" + firstReset + " s1=" + string.Join(" / ", s1.Lines.ToArray()) + " s2=" + s2Lines);
      } catch (Exception ex) { Check("宏录制延迟基准", false, ex.ToString()); }

      // 18.4 脚本库递归扫描（含子目录，跳过 _回收站）
      try {
        string lroot = Path.Combine(Path.GetTempPath(), "tg_scriptlib_" + Guid.NewGuid().ToString("N"));
        string[] ldirs = new string[] {
          lroot, Path.Combine(lroot, "子目录"), Path.Combine(lroot, "子目录", "深层"),
          Path.Combine(lroot, "子目录", "_回收站"), Path.Combine(lroot, "_回收站")
        };
        foreach (string d in ldirs) Directory.CreateDirectory(d);
        string header = "[General]\r\nDescription=递归扫描测试\r\nSyntaxVersion=2\r\n[Repeat]\r\nType=0\r\nNumber=1\r\n[Comment]\r\n[Script]\r\nTracePrint 1\r\n";
        string fAlpha = Path.Combine(lroot, "alpha.Q");
        string fBeta = Path.Combine(lroot, "子目录", "beta.Q");
        string fGamma = Path.Combine(lroot, "子目录", "深层", "gamma.Q");
        string[] lfiles = new string[] {
          fAlpha, fBeta, fGamma,
          Path.Combine(lroot, "子目录", "_回收站", "skip1.Q"),
          Path.Combine(lroot, "_回收站", "skip2.Q")
        };
        foreach (string f in lfiles) File.WriteAllText(f, header, new UTF8Encoding(false));
        List<ScriptItem> got = ScriptLib.Scan(lroot);
        List<string> gnames = new List<string>();
        foreach (ScriptItem it in got) gnames.Add(it.Name);
        gnames.Sort(StringComparer.OrdinalIgnoreCase);
        bool libOk = got.Count == 3 && gnames.Count == 3
          && gnames[0] == "alpha" && gnames[1] == "子目录\\beta" && gnames[2] == "子目录\\深层\\gamma"
          && ScriptLib.ScriptFiles(lroot).Count == 3
          && ScriptLib.DisplayName(lroot, fBeta) == "子目录\\beta";
        Check("脚本库：递归扫描子目录并跳过 _回收站，显示名保持唯一", libOk,
          "count=" + got.Count + " names=" + string.Join(" | ", gnames.ToArray()));
        try { Directory.Delete(lroot, true); } catch { }
      } catch (Exception ex) { Check("脚本库递归扫描", false, ex.ToString()); }

      // 18.5 RunCommand(wait)：ShellExecuteEx STA 等待真实退出码、可停止、失败报错
      try {
        string cmdExe = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        Win32ScriptHost rwh = new Win32ScriptHost(delegate { return false; });
        int rcode = rwh.RunCommand("\"" + cmdExe + "\" /c \"exit /b 7\"", true, 0);
        Stopwatch sw = Stopwatch.StartNew();
        Win32ScriptHost swh = new Win32ScriptHost(delegate { return sw.ElapsedMilliseconds >= 180; });
        bool stopCaught = false;
        try { swh.RunCommand("\"" + cmdExe + "\" /c \"ping -n 3 127.0.0.1 >nul\"", true, 0); }
        catch (QStopException) { stopCaught = true; }
        double stopElapsed = sw.Elapsed.TotalMilliseconds;
        bool failCaught = false; string failMsg = "";
        try { rwh.RunCommand("\"" + Path.Combine(Path.GetTempPath(), "tg_missing_" + Guid.NewGuid().ToString("N") + ".exe") + "\"", true, 0); }
        catch (InvalidOperationException ex) { failMsg = ex.Message; failCaught = ex.Message.Contains("启动程序失败"); }
        Check("RunCommand(wait)：等待并读取真实退出码 / 可停止 / 不存在文件报错",
          rcode == 7 && stopCaught && stopElapsed < 3000 && failCaught,
          "rc=" + rcode + " stop=" + stopCaught + " ms=" + ((int)stopElapsed).ToString() + " fail=" + failMsg);
      } catch (Exception ex) { Check("RunCommand(wait) 等待退出码", false, ex.ToString()); }

      // 18.6 滑块步进吸附
      try {
        Slider sl = new Slider();
        ParamUi.ConfigureSnap(sl, 5);
        bool snapOk = sl.IsSnapToTickEnabled && Math.Abs(sl.SmallChange - 5) < 0.0001 && Math.Abs(sl.LargeChange - 5) < 0.0001 && Math.Abs(sl.TickFrequency - 5) < 0.0001;
        Check("滑块步进吸附：SmallChange/LargeChange/TickFrequency 同步并启用 IsSnapToTickEnabled", snapOk,
          "snap=" + sl.IsSnapToTickEnabled + " step=" + sl.TickFrequency);
      } catch (Exception ex) { Check("滑块步进吸附", false, ex.ToString()); }

      // 18.7 高对比度热切换：动态图标牌/徽记重绘并可恢复
      try {
        bool origHc = Theme.IsHighContrast;
        Theme.IsHighContrast = false;
        Border t = Ui.Tile("play", Color.FromRgb(231, 183, 92), 32, 16);
        Border lg = (Border)Ui.Logo(28);
        bool preOk = t.Background is LinearGradientBrush && ReferenceEquals(lg.Background, Theme.LogoGrad);
        Theme.IsHighContrast = true;
        Ui.RefreshDynamicVisuals();
        bool hcOk = ReferenceEquals(t.Background, Theme.Bg2) && ReferenceEquals(lg.Background, Theme.Bg2);
        Theme.IsHighContrast = false;
        Ui.RefreshDynamicVisuals();
        bool backOk = t.Background is LinearGradientBrush && ReferenceEquals(lg.Background, Theme.LogoGrad);
        Theme.IsHighContrast = origHc;
        Ui.RefreshDynamicVisuals();
        Check("高对比度热切换：Ui.RefreshDynamicVisuals 重绘图标牌/徽记并支持恢复", preOk && hcOk && backOk,
          "pre=" + preOk + " hc=" + hcOk + " back=" + backOk);
      } catch (Exception ex) { Check("高对比度热切换重绘", false, ex.ToString()); }

      // 18.8 多屏混合 DPI：虚拟屏幕物理像素矩形可用且覆盖主屏原点
      try {
        int vx, vy, vcx, vcy;
        bool vok = ScreenOverlayNative.GetVirtualRect(out vx, out vy, out vcx, out vcy);
        bool boundsOk = vok && vcx > 0 && vcy > 0 && vx <= 0 && vy <= 0 && vx + vcx > 0 && vy + vcy > 0;
        Check("多屏混合 DPI：按物理像素读取虚拟屏幕矩形（覆盖主屏原点）", boundsOk,
          "x=" + vx + " y=" + vy + " w=" + vcx + " h=" + vcy);
      } catch (Exception ex) { Check("多屏混合 DPI 虚拟屏幕矩形", false, ex.ToString()); }

      // 18.9 编辑器变量面板焦点查找：DropList ComboBox 同样按 Tag 命中
      try {
        StackPanel vp = new StackPanel();
        StackPanel blk = new StackPanel();
        ComboBox cb = new ComboBox();
        cb.Tag = "mode";
        blk.Children.Add(cb);
        vp.Children.Add(blk);
        FrameworkElement found = EditorPage.FindVarControlIn(vp, "mode");
        TextBox tbm = new TextBox(); tbm.Tag = "count";
        blk.Children.Add(tbm);
        FrameworkElement found2 = EditorPage.FindVarControlIn(vp, "count");
        bool fcOk = ReferenceEquals(found, cb) && ReferenceEquals(found2, tbm) && EditorPage.FindVarControlIn(vp, "none") == null;
        Check("变量面板焦点恢复：TextBox 与 DropList ComboBox 均可按 Tag 找回", fcOk,
          "combo=" + (found != null) + " text=" + (found2 != null));
      } catch (Exception ex) { Check("变量面板焦点恢复查找", false, ex.ToString()); }

      // 18.10 取色快照按物理坐标从遮罩前快照取样，颜色不被半透明遮罩压暗
      try
      {
        using (System.Drawing.Bitmap bmp = new System.Drawing.Bitmap(4, 4, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
        {
          bmp.SetPixel(2, 3, System.Drawing.Color.FromArgb(0x32, 0xE6, 0x00));
          int sampled = ScreenSnapshot.SampleBitmap(bmp, 100, 200, 102, 203);
          int outside = ScreenSnapshot.SampleBitmap(bmp, 100, 200, 99, 203);
          bool colorOk = sampled == 0x32E600 && outside == -1;
          Check("取色器快照：按虚拟屏物理坐标取样，底层 0x32E600 不被遮罩压成 0x26B200", colorOk,
            "sampled=0x" + sampled.ToString("X6") + " outside=" + outside);
        }
      } catch (Exception ex) { Check("取色器快照取样", false, ex.ToString()); }

      // 18.11 WaitKey 必须先等启动热键松开，再捕获下一次新按键
      try
      {
        int tick = 0;
        int got = Win32ScriptHost.WaitForKeyPress(
          delegate { return false; },
          delegate (int vk) { if (vk == 120) return tick < 3; if (vk == 122) return tick >= 6; return false; },
          delegate (int ms) { tick++; });
        int stopTick = 0;
        bool stopCaught = false;
        try
        {
          Win32ScriptHost.WaitForKeyPress(
            delegate { return stopTick > 2; },
            delegate (int vk) { return false; },
            delegate (int ms) { stopTick++; });
        }
        catch (QStopException) { stopCaught = true; }
        Check("WaitKey：忽略脚本启动热键自身，等待松开后再返回新按键且响应停止", got == 122 && stopCaught,
          "got=" + got + " stop=" + stopCaught);
      } catch (Exception ex) { Check("WaitKey 松键过滤", false, ex.ToString()); }

      // 18.12 命令行未闭合引号必须明确报错而不是误拆参数
      try
      {
        bool unclosed = false; string umsg = "";
        try { string uf, ua; Win32ScriptHost.SplitCommandLine("\"C:\\foo bar.exe -x", out uf, out ua); }
        catch (ArgumentException ex) { unclosed = true; umsg = ex.Message; }
        string f1, a1; Win32ScriptHost.SplitCommandLine("\"C:\\Program Files\\demo.exe\" --x 1", out f1, out a1);
        bool validOk = f1 == "C:\\Program Files\\demo.exe" && a1 == "--x 1";
        Check("SplitCommandLine：未闭合引号明确报错，正常引号路径仍正确拆分", unclosed && validOk,
          "unclosed=" + unclosed + " valid=" + validOk + " msg=" + umsg);
      } catch (Exception ex) { Check("SplitCommandLine 引号校验", false, ex.ToString()); }

      // 18.13 F8 在 Q 脚本运行期间只停止脚本
      try
      {
        bool ok = MainWindow.F8ShouldOnlyStopScript("qscript") && !MainWindow.F8ShouldOnlyStopScript("clicker");
        Check("F8 热键：Q 脚本运行时仅停止脚本，不启动上次选中的原生工具", ok, "qscript=" + MainWindow.F8ShouldOnlyStopScript("qscript"));
      } catch (Exception ex) { Check("F8 脚本停止逻辑", false, ex.ToString()); }

      // 18.14 配置损坏从 .bak 恢复时不得把坏主文件覆盖进好备份
      try
      {
        string oldOverride = Config.OverridePath; bool oldSL = Config.SuppressLoad, oldSS = Config.SuppressSave;
        string cfg = Path.Combine(_dir, "cfg_recover.ini");
        string bak = cfg + ".bak";
        try
        {
          try { File.Delete(cfg); } catch { }
          try { File.Delete(bak); } catch { }
          Config.OverridePath = cfg; Config.SuppressLoad = false; Config.SuppressSave = false;
          Config.BrandName = "备份中的品牌"; Config.ThemeName = "light"; Config.UiVersion = 4;
          Config.Save();
          File.Copy(cfg, bak, true);
          File.WriteAllText(cfg, "THIS IS CORRUPT CONFIG !!!", new UTF8Encoding(false));
          Config.Load();
          string bakText = File.Exists(bak) ? File.ReadAllText(bak, Encoding.UTF8) : "";
          bool loadedOk = Config.BrandName == "备份中的品牌" && Config.LoadWarning.IndexOf("备份", StringComparison.Ordinal) >= 0;
          bool preserved = bakText.IndexOf("备份中的品牌", StringComparison.Ordinal) >= 0 && bakText.IndexOf("CORRUPT", StringComparison.Ordinal) < 0;
          Check("配置恢复：损坏主文件 + 完好 .bak → 恢复设置并保留好备份不被坏文件覆盖", loadedOk && preserved,
            "loaded=" + loadedOk + " brand=" + Config.BrandName + " preserved=" + preserved);
        }
        finally
        {
          Config.OverridePath = oldOverride; Config.SuppressLoad = oldSL; Config.SuppressSave = oldSS;
          try { File.Delete(cfg); } catch { }
          try { File.Delete(bak); } catch { }
        }
      } catch (Exception ex) { Check("配置备份恢复保护", false, ex.ToString()); }

      // 18.15 重名 UserVar 各自按行独立写回；非法数字默认值被识别
      try
      {
        QScriptDoc d = new QScriptDoc();
        d.CodeLines.Add("UserVar size=1 \"第一行\"");
        d.CodeLines.Add("UserVar size=2 \"第二行\"");
        d.ReparseVars();
        bool ids = d.Vars.Count == 2 && d.Vars[0].SourceOrdinal == 0 && d.Vars[1].SourceOrdinal == 1
          && d.FindVarLine(d.Vars[0]) == 0 && d.FindVarLine(d.Vars[1]) == 1;
        d.Vars[1].NumText = "99";
        d.WriteVarLine(d.Vars[1]);
        bool secondOnly = d.CodeLines[0].IndexOf("size=1", StringComparison.Ordinal) >= 0
          && d.CodeLines[1].IndexOf("size=99", StringComparison.Ordinal) >= 0;
        d.Vars[0].NumText = "7";
        d.WriteVarLine(d.Vars[0]);
        bool firstOnly = d.CodeLines[0].IndexOf("size=7", StringComparison.Ordinal) >= 0
          && d.CodeLines[1].IndexOf("size=99", StringComparison.Ordinal) >= 0;
        QScriptDoc dInv = new QScriptDoc();
        dInv.CodeLines.Add("UserVar count=abc \"坏默认值\"");
        dInv.ReparseVars();
        bool invOk = dInv.Vars.Count == 1 && dInv.Vars[0].NumInvalid && dInv.FirstInvalidNumericVar() != null && !QScriptDoc.IsValidNumberText("abc");
        Check("UserVar 重名：按各自定义行写回不串行，非法数字默认值被标记拦截",
          ids && secondOnly && firstOnly && invOk,
          "ids=" + ids + " second=" + secondOnly + " first=" + firstOnly + " inv=" + invOk);
      } catch (Exception ex) { Check("UserVar 重名与非法默认值", false, ex.ToString()); }

      // 18.16 参数面板重名控件按对象身份定位
      try
      {
        StackPanel vp = new StackPanel();
        QUserVar v1 = new QUserVar { Name = "x" }; QUserVar v2 = new QUserVar { Name = "x" };
        StackPanel b1 = new StackPanel(); TextBox t1 = new TextBox(); t1.Tag = v1; b1.Children.Add(t1); vp.Children.Add(b1);
        StackPanel b2 = new StackPanel(); TextBox t2 = new TextBox(); t2.Tag = v2; b2.Children.Add(t2); vp.Children.Add(b2);
        bool ok = ReferenceEquals(EditorPage.FindVarControlIn(vp, v1), t1) && ReferenceEquals(EditorPage.FindVarControlIn(vp, v2), t2);
        Check("变量面板：重名 UserVar 控件按对象身份查找，焦点恢复不串控件", ok, "v1=" + ReferenceEquals(EditorPage.FindVarControlIn(vp, v1), t1) + " v2=" + ReferenceEquals(EditorPage.FindVarControlIn(vp, v2), t2));
      } catch (Exception ex) { Check("变量面板重名控件定位", false, ex.ToString()); }

      // 18.17 脚本库扫描跳过重解析点并对循环目录去重
      try
      {
        string root = "C:\\fake\\lib";
        HashSet<string> visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<string> files = new List<string>();
        Dictionary<string, string[]> dirs = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        dirs[root] = new string[] { root + "\\sub", root + "\\junction", root };
        dirs[root + "\\sub"] = new string[0];
        ScriptLib.CollectScriptsCore(root, files, 0, visited,
          delegate (string d) { return d.Equals(root, StringComparison.OrdinalIgnoreCase) ? new string[] { root + "\\a.Q" } : (d.Equals(root + "\\sub", StringComparison.OrdinalIgnoreCase) ? new string[] { root + "\\sub\\b.Q" } : new string[0]); },
          delegate (string d) { string[] r; return dirs.TryGetValue(d, out r) ? r : new string[0]; },
          delegate (string d) { return d.EndsWith("junction", StringComparison.OrdinalIgnoreCase) ? FileAttributes.ReparsePoint : FileAttributes.Normal; });
        bool ok = files.Count == 2 && files.Contains(root + "\\a.Q") && files.Contains(root + "\\sub\\b.Q");
        Check("脚本库扫描：跳过 junction/重解析点并防循环目录重复/爆栈", ok, "files=" + files.Count);
      } catch (Exception ex) { Check("脚本库 junction/循环防护", false, ex.ToString()); }

      // 18.18 图标牌弱引用清理：超过旧 512 上限后新图标牌仍可登记并随高对比度刷新
      try
      {
        bool origHc = Theme.IsHighContrast;
        Theme.IsHighContrast = false;
        List<Border> stale = new List<Border>();
        for (int i = 0; i < 600; i++) stale.Add(Ui.Tile("play", Color.FromRgb(231, 183, 92), 24, 12));
        stale.Clear();
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        Border fresh = Ui.Tile("star", Color.FromRgb(79, 142, 247), 24, 12);
        Theme.IsHighContrast = true;
        Ui.RefreshDynamicVisuals();
        bool hcOk = ReferenceEquals(fresh.Background, Theme.Bg2);
        Theme.IsHighContrast = false;
        Ui.RefreshDynamicVisuals();
        bool backOk = fresh.Background is LinearGradientBrush;
        Theme.IsHighContrast = origHc;
        Ui.RefreshDynamicVisuals();
        Check("图标牌弱引用：清理死引用后新控件仍登记并可刷新", hcOk && backOk,
          "hc=" + hcOk + " back=" + backOk + " tracked=" + Ui.TileVisualCountForTest);
      } catch (Exception ex) { Check("图标牌弱引用清理", false, ex.ToString()); }

      // 18.19 界面定制：自动流金默认色号再次应用不会钉成固定色
      try
      {
        bool ok = AppearancePage.IsAutoDefaultHex("#E7B75C") && AppearancePage.IsAutoDefaultHex("#82531a")
          && AppearancePage.IsAutoDefaultHex("") && !AppearancePage.IsAutoDefaultHex("#4F8EF7");
        Check("界面定制色号：自动流金默认色（深/浅两套）保持自动适配，自定义色不变", ok, "auto=" + ok);
      } catch (Exception ex) { Check("界面定制自动色号判断", false, ex.ToString()); }

      // 18.20 取色器快照失败提示
      try
      {
        string okHint = ScreenPickerWindow.HintText(true);
        string failHint = ScreenPickerWindow.HintText(false);
        bool ok = okHint.IndexOf("快照不可用", StringComparison.Ordinal) < 0
          && failHint.IndexOf("快照不可用", StringComparison.Ordinal) >= 0
          && failHint.IndexOf("偏暗", StringComparison.Ordinal) >= 0;
        Check("取色器：快照不可用文案提示遮罩下可能偏暗，正常快照不提示", ok, "fail=" + failHint);
      } catch (Exception ex) { Check("取色器快照失败提示", false, ex.ToString()); }

      // 18.21 脚本停止有界等待
      try
      {
        Engine.StartScript("__selftest_stopwait__", "Do\nDelay 400\nLoop", 1, 1, _dir, "F12");
        Thread.Sleep(150);
        Stopwatch sw = Stopwatch.StartNew();
        Engine.StopAndWaitForScript(1500);
        sw.Stop();
        Thread.Sleep(40);
        bool ok = Engine.ActiveId != "qscript" && sw.ElapsedMilliseconds < 1400 && Engine.LastScriptResult == "已手动停止";
        Check("脚本停止：StopAndWaitForScript 有界等待脚本退出并得到手动停止结果", ok,
          "ms=" + sw.ElapsedMilliseconds + " result=" + Engine.LastScriptResult + " id=" + (Engine.ActiveId ?? "null"));
      } catch (Exception ex) { Check("脚本停止有界等待", false, ex.ToString()); }

      // 18.22 SplitCommandLine 相对路径解析与空引号
      try
      {
        string sdir = Path.Combine(Path.GetTempPath(), "tg_split_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(sdir);
        string tool = Path.Combine(sdir, "my tool.cmd");
        File.WriteAllText(tool, "@echo off\r\n");
        string fRel, aRel;
        Win32ScriptHost.SplitCommandLine("\"my tool.cmd\" /x", sdir, out fRel, out aRel);
        bool relOk = string.Equals(fRel, tool, StringComparison.OrdinalIgnoreCase) && aRel == "/x";
        string fAbs, aAbs;
        Win32ScriptHost.SplitCommandLine("\"" + tool + "\" --n", sdir, out fAbs, out aAbs);
        bool absOk = string.Equals(fAbs, tool, StringComparison.OrdinalIgnoreCase) && aAbs == "--n";
        bool emptyQuote = false;
        try { string fa, aa; Win32ScriptHost.SplitCommandLine("\"\"", out fa, out aa); }
        catch (ArgumentException ex) { emptyQuote = ex.Message.IndexOf("路径为空", StringComparison.Ordinal) >= 0; }
        Check("SplitCommandLine：带引号的相对命令按脚本目录解析，空引号明确报错", relOk && absOk && emptyQuote,
          "rel=" + fRel + " " + aRel + " abs=" + absOk + " empty=" + emptyQuote);
      } catch (Exception ex) { Check("SplitCommandLine 相对路径与空引号", false, ex.ToString()); }

      // 18.23 MouseWheel 命令
      try
      {
        MockScriptHost mh = new MockScriptHost();
        string rc = RunCode("MouseWheel 120\nMouseWheel -240, 2\n", mh, 100, 1);
        string acts = JoinActs(mh, 20);
        bool ok = rc == "OK" && acts == "Wheel:120 ; Wheel:-240 ; Delay:20 ; Wheel:-240";
        MockScriptHost mh0 = new MockScriptHost();
        string rc0 = RunCode("MouseWheel 0\n", mh0, 100, 1);
        bool zeroErr = rc0.StartsWith("ERR:1:", StringComparison.Ordinal) && rc0.IndexOf("滚动量不能为 0", StringComparison.Ordinal) >= 0;
        // 部分注入兜底：按键按下+抬起序列仅成功注入 1 个事件时，必须补发未注入的抬起事件（避免卡键）
        INPUT[] pair = new INPUT[2];
        pair[0].type = 1; pair[0].U.ki.wVk = 65; pair[0].U.ki.dwFlags = 0;
        pair[1] = pair[0]; pair[1].U.ki.dwFlags = 2;
        INPUT released = default(INPUT);
        int releasedCount = Native.ReleaseRemaining(pair, 1, delegate(INPUT ev) { released = ev; });
        bool partialOk = releasedCount == 1 && released.type == 1 && (released.U.ki.dwFlags & 2u) != 0
          && Native.ReleaseRemaining(pair, 0, delegate(INPUT ev) { }) == 0
          && Native.ReleaseRemaining(pair, 2, delegate(INPUT ev) { }) == 0
          && Native.IsExtendedKey(0xA3) && Native.IsExtendedKey(0xA5) && Native.IsExtendedKey(0x90)
          && Native.IsExtendedKey(0x6F) && Native.IsExtendedKey(0x5B) && Native.IsExtendedKey(0x5C)
          && !Native.IsExtendedKey(0x41);
        Check("MouseWheel 命令：正负滚动量/重复次数执行，0 滚动量报错，SendInput 部分注入补发抬起事件与扩展键判定", ok && zeroErr && partialOk,
          "rc=" + rc + " acts=" + acts + " zero=" + rc0 + " partial=" + partialOk);
      } catch (Exception ex) { Check("MouseWheel 命令", false, ex.ToString()); }

      // 18.24 宏录制中键与滚轮
      try
      {
        MacroSession ms = new MacroSession();
        ms.MiddleClick(10, 20);
        ms.Wheel(120);
        ms.Wheel(-240);
        ms.Wheel(0);
        string joined = string.Join(" / ", ms.Lines.ToArray());
        bool ok = joined.IndexOf("MoveTo 10, 20", StringComparison.Ordinal) >= 0
          && joined.IndexOf("MiddleClick 1", StringComparison.Ordinal) >= 0
          && joined.IndexOf("MouseWheel 120", StringComparison.Ordinal) >= 0
          && joined.IndexOf("MouseWheel -240", StringComparison.Ordinal) >= 0
          && joined.IndexOf("MouseWheel 0", StringComparison.Ordinal) < 0
          && ms.ActionCount == 3;
        Check("宏录制：中键生成 MoveTo+MiddleClick，滚轮生成 MouseWheel 并忽略 0", ok, "lines=" + joined);
      } catch (Exception ex) { Check("宏录制中键与滚轮", false, ex.ToString()); }

      // 18.25 Plugin.File / File* 文件函数与编码
      try
      {
        string fdir = Path.Combine(Path.GetTempPath(), "tg_qfile_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(fdir);
        MockScriptHost fh = new MockScriptHost();
        fh.MockDir = fdir;
        string fcode = "r = Plugin.File.Write(\"sub\\a.txt\", \"第一行\" & Chr(10) & \"第二行\")\n"
          + "t1 = Plugin.File.Read(\"sub\\a.txt\")\n"
          + "e1 = Plugin.File.Exists(\"sub\\a.txt\")\n"
          + "Plugin.File.Append \"sub\\a.txt\", \"!\"\n"
          + "t2 = Plugin.File.Read(\"sub\\a.txt\")\n"
          + "Plugin.File.Delete \"sub\\a.txt\"\n"
          + "e2 = Plugin.File.Exists(\"sub\\a.txt\")\n"
          + "FileMakeDir \"sub2\"\n"
          + "FileWrite \"sub2\\b.txt\", \"B\"\n"
          + "FileAppend \"sub2\\b.txt\", \"C\"\n"
          + "t3 = FileRead(\"sub2\\b.txt\")\n"
          + "e3 = FileExists(\"sub2\\b.txt\")\n"
          + "TracePrint r & \"|\" & e1 & \"|\" & t2 & \"|\" & e2 & \"|\" & t3 & \"|\" & e3\n"
          + "FileDelete \"sub2\\b.txt\"\n"
          + "TracePrint FileExists(\"sub2\\b.txt\")\n";
        string frc = RunCode(fcode, fh, 500, 1);
        string facts = JoinActs(fh, 20);
        bool fileOk = frc == "OK" && facts.IndexOf("Trace:-1|-1|第一行\n第二行!|0|BC|-1", StringComparison.Ordinal) >= 0
          && facts.IndexOf("Trace:0", StringComparison.Ordinal) >= 0
          && !File.Exists(Path.Combine(fdir, "sub\\a.txt")) && Directory.Exists(Path.Combine(fdir, "sub2"));

        File.WriteAllBytes(Path.Combine(fdir, "gbk.txt"), Encoding.GetEncoding(936).GetBytes("中文GBK内容"));
        byte[] bomText = new byte[] { 0xEF, 0xBB, 0xBF, 0x42, 0x4F, 0x4D, 0xE6, 0x96, 0x87, 0xE6, 0x9C, 0xAC };
        File.WriteAllBytes(Path.Combine(fdir, "utf8bom.txt"), bomText);
        MockScriptHost eh = new MockScriptHost();
        eh.MockDir = fdir;
        string encCode = "a = FileRead(\"gbk.txt\")\nb = FileRead(\"utf8bom.txt\")\n"
          + "FileWrite \"utf8out.txt\", \"写入UTF8\"\nTracePrint a & \"|\" & b\n";
        string erc = RunCode(encCode, eh, 200, 1);
        string eacts = JoinActs(eh, 10);
        byte[] outBytes = File.Exists(Path.Combine(fdir, "utf8out.txt")) ? File.ReadAllBytes(Path.Combine(fdir, "utf8out.txt")) : new byte[0];
        byte[] wantBytes = new UTF8Encoding(false).GetBytes("写入UTF8");
        bool encOk = erc == "OK" && eacts.IndexOf("Trace:中文GBK内容|BOM文本", StringComparison.Ordinal) >= 0 && BytesEqual(outBytes, wantBytes);

        string webRc = RunCode("x = Plugin.Web.Something()\n", fh, 50, 1);
        bool webErr = webRc.IndexOf("未移植", StringComparison.Ordinal) >= 0;

        // 大文件读取上限：16MB+1 应在读取前被拒绝，不把整文件读入内存
        string bigPath = Path.Combine(fdir, "huge.txt");
        using (FileStream bfs = new FileStream(bigPath, FileMode.Create, FileAccess.Write, FileShare.None)) { bfs.SetLength(16L * 1024 * 1024 + 1); }
        MockScriptHost bh = new MockScriptHost();
        bh.MockDir = fdir;
        string bigRc = RunCode("x = FileRead(\"huge.txt\")\n", bh, 50, 1);
        bool bigErr = bigRc.IndexOf("文件过大", StringComparison.Ordinal) >= 0;
        try { File.Delete(bigPath); } catch { }
        // 读取过程中收到停止请求：必须原样传播 QStopException，不能被包装成“读取文件失败”脚本错误
        string stopPath = Path.Combine(fdir, "stop-read.txt");
        File.WriteAllText(stopPath, new string('x', 100000), new UTF8Encoding(false));
        MockScriptHost sh = new MockScriptHost();
        sh.MockDir = fdir;
        sh.StopAfterChecks = 2; // 语句前检查通过，FileRead 起始检查通过，首块读取后的检查触发停止
        string stopRc = RunCode("x = FileRead(\"stop-read.txt\")\n", sh, 50, 1);
        bool stopOk = stopRc == "STOP";
        try { File.Delete(stopPath); } catch { }
        Check("Plugin.File/File*：读写追加存在删除建目录、相对路径按脚本目录、GBK/UTF-8 BOM 自动识别、Web 仍明确拒绝、16MB 读取上限、读取中途停止不被误报为运行错误",
          fileOk && encOk && webErr && bigErr && stopOk, "file=" + fileOk + " enc=" + encOk + " web=" + webErr + " big=" + bigErr + " stop=" + stopRc + " rc=" + frc + " facts=" + facts.Replace("\n", "\\n"));
      } catch (Exception ex) { Check("Plugin.File 文件函数", false, ex.ToString()); }

      // 18.26 Plugin.Window 安全路径
      try
      {
        MockScriptHost wh = new MockScriptHost();
        string wcode = "h = Plugin.Window.Find(\"天工工作台_不存在窗口_测试_9f3a\")\n"
          + "ex = Plugin.Window.Exists(h)\n"
          + "ac = Plugin.Window.Activate(h)\n"
          + "mv = Plugin.Window.Move(h, 0, 0, 100, 100)\n"
          + "cl = Plugin.Window.Close(h)\n"
          + "fg = Plugin.Window.Find(\"\")\n"
          + "ft = Plugin.Window.Title(fg)\n"
          + "fl = Len(ft)\n"
          + "TracePrint h & \"|\" & ex & \"|\" & ac & \"|\" & mv & \"|\" & cl & \"|\" & (fl >= 0)\n";
        string wrc = RunCode(wcode, wh, 200, 1);
        string wacts = JoinActs(wh, 10);
        bool ok = wrc == "OK" && wacts.IndexOf("Trace:0|0|0|0|0|-1", StringComparison.Ordinal) >= 0;
        Check("Plugin.Window：不存在的标题返回 0，0 句柄操作安全返回且不抛错", ok, "rc=" + wrc + " acts=" + wacts);
      } catch (Exception ex) { Check("Plugin.Window 安全路径", false, ex.ToString()); }

      // 18.27 COM 属性读取/写入与释放
      try
      {
        MockScriptHost ch = new MockScriptHost();
        string ccode = "Set d = CreateObject(\"Scripting.Dictionary\")\n"
          + "m0 = d.CompareMode\n"
          + "d.CompareMode = 1\n"
          + "m1 = d.CompareMode\n"
          + "d.Add \"a\", 1\n"
          + "d.Add \"b\", 2\n"
          + "c0 = d.Count\n"
          + "c1 = d.Count\n"
          + "d.Remove \"a\"\n"
          + "c2 = d.Count\n"
          + "d.Item(\"b\") = 9\n"
          + "iv = d.Item(\"b\")\n"
          + "If True Then d.Item(\"b\") = 7\n"
          + "iv2 = d.Item(\"b\")\n"
          + "Set fso = CreateObject(\"Scripting.FileSystemObject\")\n"
          + "dn = fso.Drives.Count\n"
          + "fn = fso.GetSpecialFolder(0).Name\n"
          + "For i = 1 To 30\n"
          + "  Set tmp = CreateObject(\"Scripting.Dictionary\")\n"
          + "Next\n"
          + "TracePrint c0 & \"|\" & m0 & \"|\" & m1 & \"|\" & c1 & \"|\" & c2 & \"|\" & iv & \"|\" & iv2 & \"|\" & (dn > 0) & \"|\" & Len(fn)\n";
        string crc = RunCode(ccode, ch, 2000, 1);
        string cacts = JoinActs(ch, 10);
        bool ok = crc == "OK" && cacts.IndexOf("Trace:2|0|1|2|1|9|7|-1|", StringComparison.Ordinal) >= 0;
        Check("COM 对象：方法调用 + 属性读取 + 属性赋值 + 子对象链式访问 + 带参数索引属性读写（含单行 If） + 循环创建对象释放（Scripting.Dictionary/FileSystemObject）",
          ok, "rc=" + crc + " acts=" + cacts);
      } catch (Exception ex) { Check("COM 属性读写", false, ex.ToString()); }

      // 18.28 全用户内置脚本播种：官方更新覆盖未改动文件、用户修改不覆盖、map 跟踪
      try
      {
        string sroot = Path.Combine(Path.GetTempPath(), "tg_seed_" + Guid.NewGuid().ToString("N"));
        string ssrc = Path.Combine(sroot, "src");
        string sdst = Path.Combine(sroot, "dst");
        Directory.CreateDirectory(ssrc);
        File.WriteAllText(Path.Combine(ssrc, "a.Q"), "v1", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(ssrc, "b.Q"), "v1", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(ssrc, "c.Q"), "v1", new UTF8Encoding(false));
        MethodInfo seedMi = typeof(MainWindow).GetMethod("SeedScripts", BindingFlags.NonPublic | BindingFlags.Static);
        seedMi.Invoke(null, new object[] { ssrc, sdst });
        string mapPath = Path.Combine(sdst, ".tg-seeded.tsv");
        bool first = File.ReadAllText(Path.Combine(sdst, "a.Q")) == "v1" && File.ReadAllText(Path.Combine(sdst, "b.Q")) == "v1"
          && File.ReadAllText(Path.Combine(sdst, "c.Q")) == "v1" && File.Exists(mapPath);

        File.WriteAllText(Path.Combine(ssrc, "a.Q"), "v2", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(ssrc, "d.Q"), "new", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(sdst, "b.Q"), "user-edit", new UTF8Encoding(false));
        seedMi.Invoke(null, new object[] { ssrc, sdst });
        bool second = File.ReadAllText(Path.Combine(sdst, "a.Q")) == "v2" && File.ReadAllText(Path.Combine(sdst, "b.Q")) == "user-edit"
          && File.ReadAllText(Path.Combine(sdst, "d.Q")) == "new";

        File.WriteAllText(Path.Combine(ssrc, "a.Q"), "v3", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(sdst, "a.Q"), "user-edit-a", new UTF8Encoding(false));
        seedMi.Invoke(null, new object[] { ssrc, sdst });
        string mapText = File.ReadAllText(mapPath);
        bool third = File.ReadAllText(Path.Combine(sdst, "a.Q")) == "user-edit-a"
          && mapText.IndexOf("a.Q\t", StringComparison.Ordinal) < 0
          && mapText.IndexOf("b.Q\t", StringComparison.Ordinal) < 0
          && mapText.IndexOf("c.Q\t", StringComparison.Ordinal) >= 0;

        // 旧版升级（无 .tg-seeded.tsv）：旧模板哈希命中 .tg-legacy-hashes.tsv 的未改副本应更新；用户改过的保留并取消跟踪；元数据文件不播种
        string lsrc = Path.Combine(sroot, "legacy_src");
        string ldst = Path.Combine(sroot, "legacy_dst");
        Directory.CreateDirectory(lsrc);
        Directory.CreateDirectory(ldst);
        File.WriteAllText(Path.Combine(lsrc, "old1.Q"), "v2", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(lsrc, "old2.Q"), "v2", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(lsrc, ".tg-legacy-hashes.tsv"),
          "old1.Q\t" + Sha256Text("v0") + "\nold1.Q\t" + Sha256Text("v1") + "\nold2.Q\t" + Sha256Text("v1") + "\n", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(ldst, "old1.Q"), "v1", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(ldst, "old2.Q"), "user-edit", new UTF8Encoding(false));
        seedMi.Invoke(null, new object[] { lsrc, ldst });
        string lmap = File.ReadAllText(Path.Combine(ldst, ".tg-seeded.tsv"));
        bool legacyOk = File.ReadAllText(Path.Combine(ldst, "old1.Q")) == "v2"
          && File.ReadAllText(Path.Combine(ldst, "old2.Q")) == "user-edit"
          && lmap.IndexOf("old1.Q\t", StringComparison.Ordinal) >= 0
          && lmap.IndexOf("old2.Q\t", StringComparison.Ordinal) < 0
          && !File.Exists(Path.Combine(ldst, ".tg-legacy-hashes.tsv"));
        // 原子播种替换：覆盖成功且不留下临时文件；目标为目录时失败并清理临时文件、保留目录
        string asrc = Path.Combine(sroot, "atomic_src.Q");
        string adst = Path.Combine(sroot, "atomic_dst.Q");
        File.WriteAllText(asrc, "new-content", new UTF8Encoding(false));
        File.WriteAllText(adst, "old-content", new UTF8Encoding(false));
        MainWindow.CopySeedFileAtomic(asrc, adst);
        string adir = Path.Combine(sroot, "atomic_dir");
        Directory.CreateDirectory(adir);
        bool dirFailed = false;
        try { MainWindow.CopySeedFileAtomic(asrc, adir); } catch { dirFailed = true; }
        bool atomicOk = File.ReadAllText(adst) == "new-content" && dirFailed && Directory.Exists(adir)
          && Directory.GetFiles(sroot, ".tg-seed-*.tmp").Length == 0;
        Check("内置脚本播种：模板更新覆盖未改动副本、用户修改不覆盖并取消跟踪、新增内置脚本复制、旧版哈希认领未改旧副本（单脚本多历史哈希）、原子替换无残留临时文件",
          first && second && third && legacyOk && atomicOk,
          "first=" + first + " second=" + second + " third=" + third + " legacy=" + legacyOk + " atomic=" + atomicOk);
      } catch (Exception ex) { Check("内置脚本播种更新", false, ex.ToString()); }

      // 18.29 脚本风险确认覆盖新指令
      try
      {
        string r1 = MainWindow.DescribeScriptRisks("Plugin.File.Write \"a.txt\", \"x\"");
        string r2 = MainWindow.DescribeScriptRisks("Plugin.Window.Close 0");
        string r3 = MainWindow.DescribeScriptRisks("TracePrint 1");
        string r4 = MainWindow.DescribeScriptRisks("Plugin . File.Write \"a.txt\", \"x\"");
        string r5 = MainWindow.DescribeScriptRisks("Plugin . Window.Close 0");
        bool ok = r1 != null && r1.IndexOf("Plugin.File", StringComparison.Ordinal) >= 0
          && r2 != null && r2.IndexOf("Plugin.Window", StringComparison.Ordinal) >= 0 && r3 == null
          && r4 != null && r4.IndexOf("Plugin.File", StringComparison.Ordinal) >= 0
          && r5 != null && r5.IndexOf("Plugin.Window", StringComparison.Ordinal) >= 0;
        Check("脚本风险提示：Plugin.File 与 Plugin.Window（含点号两侧空白）触发运行前确认，普通脚本不提示", ok,
          "file=" + (r1 != null) + " win=" + (r2 != null) + " plain=" + (r3 == null) + " wsFile=" + (r4 != null) + " wsWin=" + (r5 != null));
      } catch (Exception ex) { Check("脚本风险提示扩展", false, ex.ToString()); }

      _r.AppendLine(new string('-', 60));
      _r.AppendLine("合计: PASS " + _pass + " / FAIL " + _fail);
      try { File.WriteAllText(outPath, _r.ToString(), new UTF8Encoding(false)); } catch { }
      return _fail == 0 ? 0 : 1;
    }

    static string Sha256Text(string text) {
      using (SHA256 sha = SHA256.Create()) {
        byte[] h = sha.ComputeHash(new UTF8Encoding(false).GetBytes(text ?? ""));
        StringBuilder sb = new StringBuilder(h.Length * 2);
        for (int i = 0; i < h.Length; i++) sb.Append(h[i].ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
        return sb.ToString();
      }
    }

    static string WaitDone(int timeoutMs) {
      int waited = 0;
      while (waited < timeoutMs) {
        if (Engine.ActiveId != "qscript") return Engine.LastScriptResult;
        Thread.Sleep(25); waited += 25;
      }
      Engine.StopAll();
      return "TIMEOUT(" + Engine.LastScriptResult + ")";
    }
  }
}