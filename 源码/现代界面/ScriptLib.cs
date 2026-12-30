using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace QmModern {
  public class ScriptItem {
    public string FilePath, Name, Desc, HotkeyText, ToolId;
    public bool Enabled;
    public int BeginHotkey, StopHotkey, VarCount;
    public bool Builtin { get { return ToolId != null; } }
    public string Glyph { get { return Builtin ? Tools.Get(ToolId).Glyph : "file-text"; } }
    public System.Windows.Media.Color Accent {
      get {
        if (Builtin) return Tools.AccentOf(ToolId);
        int h = 0; string n = Name ?? "";
        for (int i = 0; i < n.Length; i++) h = (h * 31 + n[i]) & 0x7fffffff;
        return Theme.ToolAccent[h % Theme.ToolAccent.Length];
      }
    }
  }

  public static class ScriptLib {
    // 第四轮起所有 .Q 脚本均由内置 Q 语言解释器直接运行，不再映射到原生工具；
    // 保留空表仅作兼容（ScriptItem.Builtin 恒为 false）。
    public static readonly Dictionary<string, string> BuiltinMap = new Dictionary<string, string>();

    public static List<ScriptItem> Scan(string dir) {
      List<ScriptItem> list = new List<ScriptItem>();
      if (!Directory.Exists(dir)) return list;
      foreach (string f in Directory.GetFiles(dir, "*.Q")) {
        string name = Path.GetFileNameWithoutExtension(f);
        ScriptItem it = new ScriptItem();
        it.FilePath = f; it.Name = name;
        string desc = "", begin = "", stop = "";
        try {
          QScriptDoc doc = QScriptDoc.Load(f);
          desc = doc.Description; begin = QScriptDoc.VkToName(doc.BeginHotkey); stop = QScriptDoc.VkToName(doc.StopHotkey);
          it.Enabled = doc.Enabled; it.BeginHotkey = doc.BeginHotkey; it.StopHotkey = doc.StopHotkey; it.VarCount = doc.Vars.Count;
        } catch { }
        if (desc.Length == 0) desc = "（无描述）";
        desc = desc.Replace("\r", " ").Replace("\n", " ").Trim();
        if (desc.Length > 60) desc = desc.Substring(0, 60) + "…";
        it.Desc = desc;
        string hot = "";
        if (begin != "无" && begin.Length > 0) hot = begin;
        if (stop != "无" && stop.Length > 0) hot = (hot.Length > 0 ? hot + " / " : "") + stop;
        it.HotkeyText = hot.Length > 0 ? hot : "—";
        string tid;
        if (BuiltinMap.TryGetValue(name, out tid)) it.ToolId = tid;
        list.Add(it);
      }
      // 内置映射的排前面，其次按名称
      list.Sort(delegate (ScriptItem a, ScriptItem b) {
        int ba = a.Builtin ? 0 : 1, bb = b.Builtin ? 0 : 1;
        if (ba != bb) return ba - bb;
        return string.Compare(a.Name, b.Name, StringComparison.Ordinal);
      });
      return list;
    }
  }
}