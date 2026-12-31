using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace QmModern {
  /// <summary>Q 脚本里的一条 UserVar 参数定义。</summary>
  public class QUserVar {
    public string Name;
    public string Kind = "int";           // int | string | droplist
    public string NumText = "0";          // int 原样文本
    public string StrValue = "";          // string 默认值
    public List<string> OptionLabels = new List<string>();
    public List<int> OptionValues = new List<int>();
    public int SelectedValue = 0;
    public string Desc = "";
    public int CodeLineIndex = -1;        // 位于 CodeLines 的下标
    public string DescOrName { get { return Desc.Length > 0 ? Desc : Name; } }
  }

  /// <summary>.Q 文件模型：Header（[Script] 之前的段）+ CodeLines（[Script] 后的代码），GBK + CRLF 读写。</summary>
  public class QScriptDoc {
    public string FilePath = "";
    public List<string> Header = new List<string>();   // 不含 [Script] 行
    public List<string> CodeLines = new List<string>();
    public List<QUserVar> Vars = new List<QUserVar>();

    public string Description = "";
    public int BeginHotkey = 0;
    public int StopHotkey = 0;
    public bool Enabled = false;
    public int RepeatType = 0;     // 0 = 按脚本自身逻辑执行一次 / 1 = 一直循环
    public int RepeatNumber = 1;

    public static readonly Encoding Gbk = Encoding.GetEncoding(936);

    /// <summary>读取脚本文本：兼容仓库中的 UTF-8 与运行时使用的 GBK（自动识别，ASCII 同样适用）。</summary>
    public static string ReadAllTextAuto(string path) {
      byte[] bytes = File.ReadAllBytes(path);
      if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
      if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
      try {
        // 严格 UTF-8 解码：合法的 UTF-8 中文脚本正常识别；GBK 字节序列通常会在此抛出异常
        return new UTF8Encoding(false, true).GetString(bytes);
      } catch (DecoderFallbackException) {
        return Gbk.GetString(bytes);
      }
    }

    public static string[] ReadAllLinesAuto(string path) {
      string text = ReadAllTextAuto(path);
      if (text.Length == 0) return new string[0];
      List<string> list = new List<string>(text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'));
      if (list.Count > 0 && list[list.Count - 1].Length == 0) list.RemoveAt(list.Count - 1);
      return list.ToArray();
    }

    #region 读写
    public static QScriptDoc Load(string path) {
      QScriptDoc d = new QScriptDoc();
      d.FilePath = path;
      string[] lines = ReadAllLinesAuto(path);
      int cut = -1;
      for (int i = 0; i < lines.Length; i++) {
        if (lines[i].Trim().Equals("[Script]", StringComparison.OrdinalIgnoreCase)) { cut = i; break; }
      }
      if (cut < 0) cut = lines.Length;
      for (int i = 0; i < cut; i++) d.Header.Add(lines[i]);
      for (int i = cut + 1; i < lines.Length; i++) d.CodeLines.Add(lines[i]);
      d.ReadHeader();
      d.ReparseVars();
      return d;
    }

    public void Save() { Save(FilePath); }

    public void Save(string path) {
      List<string> all = new List<string>();
      all.AddRange(Header);
      all.Add("[Script]");
      all.AddRange(CodeLines);
      if (CodeLines.Count == 0 || CodeLines[CodeLines.Count - 1].Length != 0) all.Add(""); // 末尾空行，和原生一致
      string tmp = path + ".tmp";
      try {
        File.WriteAllText(tmp, string.Join("\r\n", all.ToArray()), Gbk);
        if (File.Exists(path)) {
          try { File.Replace(tmp, path, path + ".bak", true); }
          catch {
            File.Copy(tmp, path, true);
            try { File.Delete(tmp); } catch { }
          }
        } else {
          File.Move(tmp, path);
        }
      } catch {
        try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
        throw;
      }
      FilePath = path;
    }
    #endregion

    #region Header 属性
    void ReadHeader() {
      string sec = "";
      Description = ""; BeginHotkey = 112; StopHotkey = 123; Enabled = false; RepeatType = 0; RepeatNumber = 1;
      foreach (string raw in Header) {
        string line = raw.Trim();
        if (line.StartsWith("[")) { sec = line.ToLowerInvariant(); continue; }
        int eq = line.IndexOf('=');
        if (eq <= 0) continue;
        string k = line.Substring(0, eq).Trim().ToLowerInvariant();
        string v = line.Substring(eq + 1).Trim();
        int n;
        if (sec == "[general]") {
          if (k == "description") Description = v;
          else if (k == "beginhotkey" && int.TryParse(v, out n)) BeginHotkey = n;
          else if (k == "stophotkey" && int.TryParse(v, out n)) StopHotkey = n;
          else if (k == "enable") Enabled = (v == "1");
        } else if (sec == "[repeat]") {
          if (k == "type" && int.TryParse(v, out n)) RepeatType = n;
          else if (k == "number" && int.TryParse(v, out n)) RepeatNumber = n;
        }
      }
    }

    public string GetValue(string section, string key) {
      string sec = ""; string target = section.ToLowerInvariant();
      foreach (string raw in Header) {
        string line = raw.Trim();
        if (line.StartsWith("[")) { sec = line.Trim('[', ']').Trim().ToLowerInvariant(); continue; }
        if (sec != target) continue;
        int eq = line.IndexOf('=');
        if (eq <= 0) continue;
        if (line.Substring(0, eq).Trim().Equals(key, StringComparison.OrdinalIgnoreCase)) return line.Substring(eq + 1).Trim();
      }
      return null;
    }

    /// <summary>修改（或新增）Header 里某段的某个键，保持其余内容原样。</summary>
    public void SetValue(string section, string key, string value) {
      string target = section.ToLowerInvariant();
      int secStart = -1, secEnd = Header.Count;
      string sec = "";
      for (int i = 0; i < Header.Count; i++) {
        string line = Header[i].Trim();
        if (line.StartsWith("[")) {
          if (secStart >= 0 && secEnd == Header.Count) secEnd = i;
          sec = line.Trim('[', ']').Trim().ToLowerInvariant();
          if (sec == target && secStart < 0) secStart = i;
        }
      }
      if (secStart >= 0) {
        for (int i = secStart + 1; i < secEnd; i++) {
          string line = Header[i];
          int eq = line.IndexOf('=');
          if (eq <= 0) continue;
          if (line.Substring(0, eq).Trim().Equals(key, StringComparison.OrdinalIgnoreCase)) {
            Header[i] = line.Substring(0, eq + 1) + value;
            return;
          }
        }
        Header.Insert(secEnd, key + "=" + value);
      } else {
        Header.Add("[" + section + "]");
        Header.Add(key + "=" + value);
      }
    }

    public void ApplyPropsToHeader() {
      SetValue("General", "Description", Description);
      SetValue("General", "BeginHotkey", BeginHotkey.ToString());
      SetValue("General", "StopHotkey", StopHotkey.ToString());
      SetValue("General", "Enable", Enabled ? "1" : "0");
      SetValue("Repeat", "Type", RepeatType.ToString());
      SetValue("Repeat", "Number", RepeatNumber.ToString());
    }
    #endregion

    #region UserVar 解析
    static readonly Regex RxVar = new Regex(@"^\s*UserVar\s+([\w\u4e00-\u9fff]+)\s*=(.*)$", RegexOptions.IgnoreCase);

    public void ReparseVars() {
      Vars.Clear();
      for (int i = 0; i < CodeLines.Count; i++) {
        Match m = RxVar.Match(CodeLines[i]);
        if (!m.Success) continue;
        QUserVar v = ParseVar(m.Groups[1].Value, m.Groups[2].Value);
        if (v == null) continue;
        v.CodeLineIndex = i;
        Vars.Add(v);
      }
    }

    public int FindVarLine(string name) {
      for (int i = 0; i < CodeLines.Count; i++) {
        Match m = RxVar.Match(CodeLines[i]);
        if (m.Success && m.Groups[1].Value.Equals(name, StringComparison.OrdinalIgnoreCase)) return i;
      }
      return -1;
    }

    static QUserVar ParseVar(string name, string rest) {
      QUserVar v = new QUserVar();
      v.Name = name;
      string s = rest.TrimStart();
      if (s.StartsWith("DropList", StringComparison.OrdinalIgnoreCase)) {
        v.Kind = "droplist";
        int lb = s.IndexOf('{');
        int rb = s.IndexOf('}');
        if (lb < 0 || rb < lb) return null;
        string inner = s.Substring(lb + 1, rb - lb - 1);
        foreach (string part in inner.Split('|')) {
          int c = part.LastIndexOf(':');
          if (c < 0) continue;
          string lbl = Unquote(part.Substring(0, c).Trim());
          int val;
          if (!int.TryParse(part.Substring(c + 1).Trim(), out val)) val = v.OptionValues.Count;
          v.OptionLabels.Add(lbl); v.OptionValues.Add(val);
        }
        string tail = s.Substring(rb + 1).TrimStart();
        if (tail.StartsWith("=")) {
          tail = tail.Substring(1).TrimStart();
          int sp = IndexOfSpace(tail);
          string num = sp < 0 ? tail : tail.Substring(0, sp);
          int n; if (int.TryParse(num, out n)) v.SelectedValue = n;
          tail = sp < 0 ? "" : tail.Substring(sp).Trim();
        }
        v.Desc = Unquote(tail.Trim());
        return v;
      }
      if (s.StartsWith("\"")) {
        v.Kind = "string";
        int pos = 0;
        v.StrValue = ReadStringLiteral(s, ref pos);
        v.Desc = Unquote(s.Substring(pos).Trim());
        return v;
      }
      // 数字
      v.Kind = "int";
      int sp2 = IndexOfSpace(s);
      string numPart = sp2 < 0 ? s : s.Substring(0, sp2);
      v.NumText = numPart;
      v.Desc = sp2 < 0 ? "" : Unquote(s.Substring(sp2).Trim());
      return v;
    }

    static int IndexOfSpace(string s) {
      for (int i = 0; i < s.Length; i++) if (char.IsWhiteSpace(s[i])) return i;
      return -1;
    }

    static string ReadStringLiteral(string s, ref int pos) {
      // s[pos] == '"'
      StringBuilder sb = new StringBuilder();
      pos++;
      while (pos < s.Length) {
        if (s[pos] == '"') {
          if (pos + 1 < s.Length && s[pos + 1] == '"') { sb.Append('"'); pos += 2; continue; }
          pos++; break;
        }
        sb.Append(s[pos]); pos++;
      }
      return sb.ToString();
    }

    static string Unquote(string s) {
      s = s.Trim();
      if (s.StartsWith("\"")) { int p = 0; return ReadStringLiteral(s, ref p); }
      return s;
    }

    public static string Quote(string s) { return "\"" + (s ?? "").Replace("\"", "\"\"") + "\""; }

    /// <summary>把某条 UserVar 的当前值写回代码行。</summary>
    public void WriteVarLine(QUserVar v) {
      if (v.CodeLineIndex < 0 || v.CodeLineIndex >= CodeLines.Count) return;
      string line;
      if (v.Kind == "droplist") {
        StringBuilder sb = new StringBuilder();
        sb.Append("UserVar ").Append(v.Name).Append("=DropList{");
        for (int i = 0; i < v.OptionLabels.Count; i++) {
          if (i > 0) sb.Append("|");
          sb.Append(Quote(v.OptionLabels[i])).Append(":").Append(v.OptionValues[i]);
        }
        sb.Append("}=").Append(v.SelectedValue).Append(" ").Append(Quote(v.Desc));
        line = sb.ToString();
      } else if (v.Kind == "string") {
        line = "UserVar " + v.Name + "=" + Quote(v.StrValue) + " " + Quote(v.Desc);
      } else {
        line = "UserVar " + v.Name + "=" + v.NumText + " " + Quote(v.Desc);
      }
      CodeLines[v.CodeLineIndex] = line;
    }
    #endregion

    #region 热键工具
    public static string VkToName(int vk) {
      if (vk == 0) return "无";
      if (vk >= 112 && vk <= 123) return "F" + (vk - 111);
      switch (vk) {
        case 0x20: return "空格";
        case 0x0D: return "回车";
        case 0x09: return "Tab";
        case 0x1B: return "Esc";
        case 0x24: return "Home";
        case 0x23: return "End";
        case 0x2D: return "Insert";
        case 0x2E: return "Delete";
      }
      if ((vk >= 0x30 && vk <= 0x39) || (vk >= 0x41 && vk <= 0x5A)) return ((char)vk).ToString();
      return "VK" + vk;
    }

    public static int NameToVk(string name) {
      if (string.IsNullOrEmpty(name) || name == "无") return 0;
      string u = name.Trim().ToUpperInvariant();
      if (u.Length >= 2 && u[0] == 'F') {
        int n; if (int.TryParse(u.Substring(1), out n) && n >= 1 && n <= 24) return 111 + n;
      }
      if (u.Length == 1) {
        char c = u[0];
        if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')) return (int)c;
      }
      switch (u) {
        case "空格": case "SPACE": return 0x20;
        case "回车": case "ENTER": return 0x0D;
        case "TAB": return 0x09;
        case "ESC": return 0x1B;
        case "HOME": return 0x24;
        case "END": return 0x23;
        case "INSERT": return 0x2D;
        case "DELETE": case "DEL": return 0x2E;
        case "PAGEUP": return 0x21;
        case "PAGEDOWN": return 0x22;
        case "UP": return 0x26; case "DOWN": return 0x28; case "LEFT": return 0x25; case "RIGHT": return 0x27;
        case "CTRL": case "CONTROL": return 0x11;
        case "ALT": return 0x12;
        case "SHIFT": return 0x10;
      }
      return 0;
    }
    #endregion
  }
}