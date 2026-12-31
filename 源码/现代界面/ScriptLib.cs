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

    /// <summary>递归枚举脚本库内的 .Q 文件（跳过 _回收站、重解析点与循环目录），与安装器/播种逻辑保持一致。</summary>
    public static List<string> ScriptFiles(string dir) {
      List<string> files = new List<string>();
      if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return files;
      HashSet<string> visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
      CollectScripts(dir, files, 0, visited);
      files.Sort(StringComparer.OrdinalIgnoreCase);
      return files;
    }

    static void CollectScripts(string dir, List<string> files, int depth, HashSet<string> visited) {
      CollectScriptsCore(
        dir, files, depth, visited,
        delegate (string d) { return Directory.GetFiles(d, "*.Q"); },
        delegate (string d) { return Directory.GetDirectories(d); },
        delegate (string d) { return File.GetAttributes(d); });
    }

    /// <summary>可注入文件系统抽象的递归核心：跳过重解析点（junction/符号链接）并用规范路径 visited 防环，深度只作兜底。</summary>
    internal static void CollectScriptsCore(string dir, List<string> files, int depth, HashSet<string> visited,
      Func<string, string[]> getFiles, Func<string, string[]> getDirs, Func<string, FileAttributes> getAttr) {
      if (depth > 32 || string.IsNullOrEmpty(dir)) return;
      string full;
      try { full = Path.GetFullPath(dir); } catch { return; }
      if (!visited.Add(full)) return;
      try { foreach (string f in getFiles(dir)) files.Add(f); } catch { }
      string[] subs = null;
      try { subs = getDirs(dir); } catch { }
      if (subs == null) return;
      foreach (string sub in subs) {
        try {
          string n = Path.GetFileName(sub);
          if (n.Equals("_回收站", StringComparison.OrdinalIgnoreCase)) continue;
          // 跳过 junction / 符号链接，避免递归跟随到父目录或自身形成环
          if ((getAttr(sub) & FileAttributes.ReparsePoint) != 0) continue;
        } catch { continue; }
        CollectScriptsCore(sub, files, depth + 1, visited, getFiles, getDirs, getAttr);
      }
    }

    // 元数据缓存：Library 每次保存/刷新与热键重注册复用未改动脚本的解析结果，避免 UI 线程反复全量读取。
    class CachedDoc {
      public long WriteTicks, Length;
      public QScriptDoc Doc;
    }
    static readonly object CacheLock = new object();
    static readonly Dictionary<string, CachedDoc> DocCache = new Dictionary<string, CachedDoc>(StringComparer.OrdinalIgnoreCase);

    /// <summary>清空脚本解析缓存（应用内保存/删除脚本后调用；外部修改也会因时间戳/长度变化自动失效）。</summary>
    public static void InvalidateCache() {
      lock (CacheLock) DocCache.Clear();
    }

    /// <summary>只读缓存加载：仅用于扫描/热键/冲突检查等只读场景；调用方不得修改返回的 QScriptDoc。</summary>
    public static QScriptDoc LoadCached(string path) {
      string full = Path.GetFullPath(path);
      FileInfo fi = new FileInfo(full);
      if (!fi.Exists) throw new FileNotFoundException("脚本不存在", full);
      long ticks = fi.LastWriteTimeUtc.Ticks, len = fi.Length;
      lock (CacheLock) {
        CachedDoc c;
        if (DocCache.TryGetValue(full, out c) && c.WriteTicks == ticks && c.Length == len) return c.Doc;
      }
      QScriptDoc doc = QScriptDoc.Load(full);
      lock (CacheLock) {
        DocCache[full] = new CachedDoc { WriteTicks = ticks, Length = len, Doc = doc };
      }
      return doc;
    }

    /// <summary>脚本显示名：顶层为去扩展名文件名；子目录脚本为「子目录\文件名」，保证名称唯一并与编辑器标题一致。</summary>
    public static string DisplayName(string root, string file) {
      try {
        string rootFull = Path.GetFullPath(root).TrimEnd('\\') + "\\";
        string full = Path.GetFullPath(file);
        if (full.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase)) {
          string rel = full.Substring(rootFull.Length);
          if (rel.EndsWith(".Q", StringComparison.OrdinalIgnoreCase)) rel = rel.Substring(0, rel.Length - 2);
          return rel;
        }
      } catch { }
      return Path.GetFileNameWithoutExtension(file);
    }

    public static List<ScriptItem> Scan(string dir) {
      List<ScriptItem> list = new List<ScriptItem>();
      foreach (string f in ScriptFiles(dir)) {
        string name = DisplayName(dir, f);
        string baseName = Path.GetFileNameWithoutExtension(f);
        ScriptItem it = new ScriptItem();
        it.FilePath = f; it.Name = name;
        string desc = "", begin = "", stop = "";
        try {
          QScriptDoc doc = LoadCached(f);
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
        if (BuiltinMap.TryGetValue(baseName, out tid)) it.ToolId = tid;
        list.Add(it);
      }
      // 内置映射的排前面，其次按名称
      list.Sort(delegate (ScriptItem a, ScriptItem b) {
        int ba = a.Builtin ? 0 : 1, bb = b.Builtin ? 0 : 1;
        if (ba != bb) return ba - bb;
        return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
      });
      return list;
    }
  }
}