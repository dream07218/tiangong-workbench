using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace QmModern {
  /// <summary>宏录制会话：把键鼠动作按时间顺序转成 Q 语言语句。</summary>
  public class MacroSession {
    Stopwatch _sw = Stopwatch.StartNew();
    double _lastMs = 0;
    public List<string> Lines = new List<string>();
    public int ActionCount = 0;
    public const double MinDelayMs = 20;
    public const double MaxDelayMs = 5000;
    public const double MaxFirstDelayMs = 1500;
    readonly HashSet<int> _modsDown = new HashSet<int>();

    static bool IsModifier(int vk) {
      return vk == 16 || vk == 17 || vk == 18 || vk == 91 || vk == 92;
    }

    double Now() { return _sw.Elapsed.TotalMilliseconds; }

    void PushDelay(double now) {
      double d = now - _lastMs;
      if (Lines.Count == 0 && d < 500) { _lastMs = now; return; }
      // 小于阈值的零碎时间不写 Delay，但也不推进基准时间：累积到下一次动作，避免快速操作被系统性压缩
      if (d < MinDelayMs) return;
      double cap = Lines.Count == 0 ? MaxFirstDelayMs : MaxDelayMs;
      if (d > cap) d = cap;
      Lines.Add("Delay " + ((int)Math.Round(d)).ToString());
      _lastMs = now;
    }

    public void KeyDown(int vk) {
      double t = Now();
      if (IsModifier(vk)) {
        PushDelay(t);
        _modsDown.Add(vk);
        Lines.Add("KeyDown " + vk.ToString());
        ActionCount++;
      } else {
        PushDelay(t);
        Lines.Add("KeyPress " + vk.ToString() + ",1");
        ActionCount++;
      }
    }

    public void KeyUp(int vk) {
      if (!IsModifier(vk)) return;
      if (!_modsDown.Contains(vk)) return;
      _modsDown.Remove(vk);
      double t = Now();
      PushDelay(t);
      Lines.Add("KeyUp " + vk.ToString());
      ActionCount++;
    }

    /// <summary>停止录制/保存前补发仍处于按下状态的修饰键 KeyUp，避免回放时修饰键卡住。</summary>
    public void ReleaseHeldModifiers() {
      if (_modsDown.Count == 0) return;
      int[] keys = new int[_modsDown.Count];
      _modsDown.CopyTo(keys);
      Array.Sort(keys);
      _modsDown.Clear();
      PushDelay(Now());
      foreach (int vk in keys) {
        Lines.Add("KeyUp " + vk.ToString());
        ActionCount++;
      }
    }

    public void LeftClick(int x, int y) {
      PushDelay(Now());
      Lines.Add("MoveTo " + x + ", " + y);
      Lines.Add("LeftClick 1");
      ActionCount++;
    }

    public void RightClick(int x, int y) {
      PushDelay(Now());
      Lines.Add("MoveTo " + x + ", " + y);
      Lines.Add("RightClick 1");
      ActionCount++;
    }

    public void MiddleClick(int x, int y) {
      PushDelay(Now());
      Lines.Add("MoveTo " + x + ", " + y);
      Lines.Add("MiddleClick 1");
      ActionCount++;
    }

    /// <summary>记录一次鼠标滚轮事件：delta 正数向上滚、负数向下滚（Windows 每格 120）。</summary>
    public void Wheel(int delta) {
      if (delta == 0) return;
      PushDelay(Now());
      Lines.Add("MouseWheel " + delta.ToString());
      ActionCount++;
    }

    /// <summary>把录制结果写入脚本库，返回生成的 .Q 路径。</summary>
    public static string SaveScript(string dir, MacroSession s) {
      s.ReleaseHeldModifiers();
      Directory.CreateDirectory(dir);
      string baseName = "录制_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
      string name = baseName; int n = 1;
      while (File.Exists(Path.Combine(dir, name + ".Q"))) { n++; name = baseName + "_" + n; }
      string path = Path.Combine(dir, name + ".Q");
      QScriptDoc doc = new QScriptDoc();
      doc.Header.AddRange(new string[] {
        "[General]",
        "Description=宏录制（" + s.ActionCount + " 个动作，" + DateTime.Now.ToString("MM-dd HH:mm") + "）",
        "SyntaxVersion=2",
        "BeginHotkey=121",
        "StopHotkey=123",
        "MacroID=" + Guid.NewGuid().ToString("N").Substring(0, 8).ToUpperInvariant(),
        "Author=",
        "Enable=0",
        "[Repeat]",
        "Type=0",
        "Number=1",
        "[SetupUI]",
        "Type=2",
        "QUI=",
        "[Relative]",
        "SetupCfg=",
        "[Comment]"
      });
      doc.CodeLines.Add("// 由宏录制器生成 · " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
      doc.CodeLines.AddRange(s.Lines);
      doc.CodeLines.Add("");
      doc.Save(path);
      return path;
    }
  }
}