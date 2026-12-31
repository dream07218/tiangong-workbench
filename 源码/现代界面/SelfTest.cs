using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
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

      _r.AppendLine(new string('-', 60));
      _r.AppendLine("合计: PASS " + _pass + " / FAIL " + _fail);
      try { File.WriteAllText(outPath, _r.ToString(), new UTF8Encoding(false)); } catch { }
      return _fail == 0 ? 0 : 1;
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