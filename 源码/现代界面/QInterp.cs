using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace QmModern {

  public class QError : Exception {
    public int Line; // 1 = 代码第一行（[Script] 之后）
    public QError(int line, string msg) : base(msg) { Line = line; }
  }
  public class QStopException : Exception { }
  public class QEndScriptException : Exception { }
  public class QGotoException : Exception { public string Label; public QGotoException(string l) { Label = l; } }
  public class QExitException : Exception { public string Kind; public QExitException(string k) { Kind = k; } }
  public class QTestLimitException : Exception { }

  #region 词法
  class Tok {
    public string Kind; // id / num / str / op
    public string Text;
    public double Num;
  }

  class StmtLine {
    public int Line;
    public string Text;
  }

  static class QLexer {
    static bool IsIdStart(char c) { return char.IsLetter(c) || c == '_'; }
    static bool IsIdChar(char c) { return char.IsLetterOrDigit(c) || c == '_'; }

    /// <summary>当前物理行冒号前的内容是否属于「单行 If ... Then ...」：是则冒号属于 Then/Else 子句内部，不能拆成顶层语句。</summary>
    static bool IsInlineIfHeader(string seg) {
      int i = 0;
      while (i < seg.Length && char.IsWhiteSpace(seg[i])) i++;
      int st = i;
      while (i < seg.Length && IsIdChar(seg[i])) i++;
      string first = seg.Substring(st, i - st);
      if (!first.Equals("If", StringComparison.OrdinalIgnoreCase) && !first.Equals("IfColor", StringComparison.OrdinalIgnoreCase)) return false;
      bool inStr = false;
      int depth = 0;
      for (; i < seg.Length; i++) {
        char c = seg[i];
        if (inStr) {
          if (c == '"') {
            if (i + 1 < seg.Length && seg[i + 1] == '"') i++;
            else inStr = false;
          }
          continue;
        }
        if (c == '"') { inStr = true; continue; }
        if (c == '(' || c == '{') { depth++; continue; }
        if (c == ')' || c == '}') { if (depth > 0) depth--; continue; }
        if (depth != 0 || !IsIdStart(c)) continue;
        int ws = i;
        while (i < seg.Length && IsIdChar(seg[i])) i++;
        string word = seg.Substring(ws, i - ws);
        i--;
        if (word.Equals("Then", StringComparison.OrdinalIgnoreCase)) return true;
      }
      return false;
    }

    public static List<StmtLine> SplitStatements(List<string> codeLines) {
      List<StmtLine> res = new List<StmtLine>();
      for (int li = 0; li < codeLines.Count; li++) {
        string raw = codeLines[li] ?? "";
        if (li == 0) raw = raw.TrimStart('\uFEFF');
        StringBuilder cur = new StringBuilder();
        bool inStr = false;
        int depth = 0;
        for (int i = 0; i < raw.Length; i++) {
          char c = raw[i];
          if (inStr) {
            cur.Append(c);
            if (c == '"') {
              if (i + 1 < raw.Length && raw[i + 1] == '"') { cur.Append('"'); i++; }
              else inStr = false;
            }
            continue;
          }
          if (c == '"') { inStr = true; cur.Append(c); continue; }
          if (c == '/' && i + 1 < raw.Length && raw[i + 1] == '/') break; // // 注释
          if (c == '\'') break;                                          // ' 注释
          if (c == '(' || c == '{') { depth++; cur.Append(c); continue; }
          if (c == ')' || c == '}') { if (depth > 0) depth--; cur.Append(c); continue; }
          if (c == ':' && depth == 0) {
            // 单行 If cond Then a = 1 : b = 2 [Else ...]：Then/Else 后的冒号是子句内语句分隔符
            if (IsInlineIfHeader(cur.ToString())) { cur.Append(c); continue; }
            string s = cur.ToString().Trim();
            if (s.Length > 0) res.Add(new StmtLine { Line = li + 1, Text = s });
            cur.Length = 0;
            continue;
          }
          cur.Append(c);
        }
        string rest = cur.ToString().Trim();
        if (rest.Length > 0) res.Add(new StmtLine { Line = li + 1, Text = rest });
      }
      return res;
    }

    public static List<Tok> Tokenize(string s, int line) {
      List<Tok> list = new List<Tok>();
      int i = 0;
      while (i < s.Length) {
        char c = s[i];
        if (char.IsWhiteSpace(c)) { i++; continue; }
        if (c == '"') {
          StringBuilder sb = new StringBuilder();
          i++;
          bool closed = false;
          while (i < s.Length) {
            if (s[i] == '"') {
              if (i + 1 < s.Length && s[i + 1] == '"') { sb.Append('"'); i += 2; continue; }
              i++; closed = true; break;
            }
            sb.Append(s[i]); i++;
          }
          if (!closed) throw new QError(line, "字符串缺少收尾引号");
          list.Add(new Tok { Kind = "str", Text = sb.ToString() });
          continue;
        }
        if (char.IsDigit(c) || (c == '.' && i + 1 < s.Length && char.IsDigit(s[i + 1]))) {
          int st = i;
          while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.')) i++;
          if (i < s.Length && (s[i] == 'e' || s[i] == 'E')) {
            int save = i; i++;
            if (i < s.Length && (s[i] == '+' || s[i] == '-')) i++;
            if (i < s.Length && char.IsDigit(s[i])) { while (i < s.Length && char.IsDigit(s[i])) i++; }
            else i = save;
          }
          string num = s.Substring(st, i - st);
          double d;
          if (!double.TryParse(num, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) throw new QError(line, "非法数字: " + num);
          list.Add(new Tok { Kind = "num", Text = num, Num = d });
          continue;
        }
        if (IsIdStart(c)) {
          int st = i;
          while (i < s.Length && IsIdChar(s[i])) i++;
          list.Add(new Tok { Kind = "id", Text = s.Substring(st, i - st) });
          continue;
        }
        string two = (i + 1 < s.Length) ? s.Substring(i, 2) : "";
        if (two == "<>" || two == "<=" || two == ">=") {
          list.Add(new Tok { Kind = "op", Text = two }); i += 2; continue;
        }
        if ("=<>+-*/\\^&(),.{}:".IndexOf(c) >= 0) {
          list.Add(new Tok { Kind = "op", Text = c.ToString() }); i++; continue;
        }
        throw new QError(line, "无法识别的字符: " + c);
      }
      return list;
    }
  }
  #endregion

  #region AST
  abstract class Expr { public int Line; }
  class LitE : Expr { public object V; }
  class VarE : Expr { public string Name; }
  class MemberE : Expr { public Expr Target; public string Name; }
  class CallE : Expr { public Expr Target; public string Name; public List<Expr> Args = new List<Expr>(); }
  class BinE : Expr { public string Op; public Expr L, R; }
  class UnE : Expr { public string Op; public Expr E; }

  abstract class St { public int Line; }
  class Block { public List<St> Stmts = new List<St>(); }
  class AssignSt : St { public string Name; public Expr Value; }
  class MemberAssignSt : St { public Expr Target; public string Name; public List<Expr> Args = new List<Expr>(); public Expr Value; }
  class DimSt : St { public List<string> Names = new List<string>(); }
  class CommandSt : St { public string Name; public List<Expr> Args; }
  class CallSt : St { public Expr Call; }
  class IfSt : St {
    public List<KeyValuePair<Expr, Block>> Branches = new List<KeyValuePair<Expr, Block>>();
    public Block ElseBody;
  }
  class ForSt : St {
    public bool IsRange; public string Var;
    public Expr From, To, Step, Count;
    public Block Body;
  }
  class DoSt : St {
    public Block Body;
    public Expr PreWhile, PreUntil, PostWhile, PostUntil;
  }
  class WhileSt : St { public Expr Cond; public Block Body; }
  class SelectSt : St {
    public Expr Target;
    public List<SelectClause> Clauses = new List<SelectClause>();
  }
  class SelectClause { public bool IsElse; public List<Expr> Values = new List<Expr>(); public Block Body = new Block(); }
  class ExitSt : St { public string Kind; }
  class EndScriptSt : St { }
  class GotoSt : St { public string Label; }
  class LabelSt : St { public string Label; }

  class SubDef { public string Name; public List<string> Params = new List<string>(); public HashSet<string> Locals = new HashSet<string>(StringComparer.OrdinalIgnoreCase); public Block Body = new Block(); public bool IsFunction; }
  #endregion

  #region 语法分析
  class QParser {
    List<StmtLine> lines;
    int idx;
    List<Tok> toks; int pos;
    int curLine;
    public Dictionary<string, SubDef> Defs = new Dictionary<string, SubDef>(StringComparer.OrdinalIgnoreCase);

    public QParser(List<StmtLine> ls) { lines = ls; }

    public Block ParseProgram() {
      Block b = ParseBlock();
      if (idx < lines.Count) throw new QError(lines[idx].Line, "多余的语句: " + lines[idx].Text);
      return b;
    }

    static string GetKey(List<Tok> t) {
      if (t.Count == 0) return "";
      string w1 = t[0].Kind == "id" ? t[0].Text.ToUpperInvariant() : "";
      if (w1.Length == 0) return "";
      if (w1 == "CASE") return "CASE";
      if ((w1 == "END" || w1 == "EXIT" || w1 == "SELECT") && t.Count > 1 && t[1].Kind == "id")
        return w1 + " " + t[1].Text.ToUpperInvariant();
      return w1;
    }

    /// <summary>只读取行首 1~2 个单词来识别关键字，避免对 UserVar 等含特殊字符的行做完整词法分析。</summary>
    static string KeyFromText(string text) {
      int i = 0;
      string w1 = ReadWord(text, ref i);
      if (w1.Length == 0) return "";
      w1 = w1.ToUpperInvariant();
      if (w1 == "CASE") return "CASE";
      if (w1 == "END" || w1 == "EXIT" || w1 == "SELECT") {
        string w2 = ReadWord(text, ref i);
        if (w2.Length > 0) return w1 + " " + w2.ToUpperInvariant();
      }
      return w1;
    }

    static string ReadWord(string s, ref int i) {
      while (i < s.Length && (s[i] == ' ' || s[i] == '\t')) i++;
      int st = i;
      while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_')) i++;
      if (i == st) return "";
      return s.Substring(st, i - st);
    }

    string PeekKey() {
      if (idx >= lines.Count) return "";
      return KeyFromText(lines[idx].Text);
    }

    void Load(int i) {
      idx = i;
      curLine = lines[i].Line;
      toks = QLexer.Tokenize(lines[i].Text, curLine);
      pos = 0;
    }

    Block ParseBlock(params string[] stops) {
      Block b = new Block();
      while (idx < lines.Count) {
        string k = PeekKey();
        if (k.Length == 0) { idx++; continue; }
        bool stop = false;
        foreach (string s in stops) if (k == s) { stop = true; break; }
        if (stop) break;
        int before = idx;
        // UserVar 声明行交给属性面板/解释器预解析，不当作普通语句
        string rawTrim = lines[idx].Text.TrimStart();
        if (rawTrim.Length > 7 && rawTrim.StartsWith("UserVar", StringComparison.OrdinalIgnoreCase) && char.IsWhiteSpace(rawTrim[7])) { idx = before + 1; continue; }
        Load(idx);
        St st = ParseStatement();
        if (st != null) b.Stmts.Add(st);
        if (idx == before) idx = before + 1; // 简单语句自己没推进；块语句已推进到结束行之后
      }
      return b;
    }

    void Expect(string key, int line, string msg) {
      if (idx >= lines.Count) throw new QError(line, "缺少 " + msg);
      Load(idx);
      if (GetKey(toks) != key) throw new QError(curLine, "此处应为 " + msg);
      idx++;
    }

    Tok Cur { get { return pos < toks.Count ? toks[pos] : null; } }
    Tok Next { get { return pos + 1 < toks.Count ? toks[pos + 1] : null; } }
    bool IsOp(Tok t, string op) { return t != null && t.Kind == "op" && t.Text == op; }
    bool IsWord(Tok t, string w) { return t != null && t.Kind == "id" && t.Text.Equals(w, StringComparison.OrdinalIgnoreCase); }
    void NeedOp(string op) {
      if (!IsOp(Cur, op)) throw new QError(curLine, "此处应为 '" + op + "'");
      pos++;
    }
    void NeedWord(string w) {
      if (!IsWord(Cur, w)) throw new QError(curLine, "此处应为 " + w);
      pos++;
    }
    string NeedId() {
      if (Cur == null || Cur.Kind != "id") throw new QError(curLine, "此处应为标识符");
      string s = Cur.Text; pos++; return s;
    }

    St ParseStatement() {
      string k = GetKey(toks);
      switch (k) {
        case "IF": return ParseIf();
        case "IFCOLOR": return ParseIfColor();
        case "EVENT": { // QUI 界面事件块：新版无窗体设计器，直接跳过整块（不参与编译）
          idx++;
          while (idx < lines.Count && PeekKey() != "END EVENT") idx++;
          if (idx < lines.Count) idx++;
          return null;
        }
        case "FOR": return ParseFor();
        case "DO": return ParseDo();
        case "WHILE": return ParseWhile();
        case "SELECT CASE": return ParseSelect();
        case "SUB": case "FUNCTION": ParseSub(); return null;
        case "DIM": {
          DimSt ds = new DimSt { Line = curLine };
          pos = 1;
          while (pos < toks.Count) {
            while (pos < toks.Count && IsOp(Cur, ",")) pos++;
            if (pos >= toks.Count) break;
            if (Cur.Kind == "id") {
              ds.Names.Add(Cur.Text);
              pos++;
              if (IsWord(Cur, "As")) { pos++; if (pos < toks.Count && Cur.Kind == "id") pos++; }
            } else pos++;
            if (pos < toks.Count && !IsOp(Cur, ",")) break; // 容忍非标准 Dim 写法，不阻断整份脚本编译
          }
          return ds.Names.Count > 0 ? ds : null;
        }
        case "EXIT": case "EXIT DO": case "EXIT FOR": case "EXIT WHILE": case "EXIT SUB": case "EXIT FUNCTION": {
          if (toks.Count < 2) throw new QError(curLine, "Exit 后缺少内容");
          string kind = toks[1].Text.ToUpperInvariant();
          if (kind == "SUB" || kind == "FUNCTION") kind = "SUB";
          return new ExitSt { Line = curLine, Kind = kind };
        }
        case "REM": {
          if (toks.Count < 2) return null;
          string lb = toks[1].Text;
          return new LabelSt { Line = curLine, Label = lb };
        }
        case "ENDSCRIPT": case "EXITSCRIPT": return new EndScriptSt { Line = curLine };
        case "GOTO": {
          if (toks.Count < 2) throw new QError(curLine, "Goto 后缺少标签");
          return new GotoSt { Line = curLine, Label = toks[1].Text };
        }
        case "CALL": {
          pos = 1;
          Expr e = ParseExpr();
          if (pos < toks.Count) throw new QError(curLine, "Call 语句有多余内容");
          VarE bare = e as VarE;
          if (bare != null) e = new CallE { Name = bare.Name, Line = curLine }; // Call 子程序名（无括号）
          return new CallSt { Line = curLine, Call = e };
        }
        case "SET": {
          pos = 1;
          string name = NeedId();
          NeedOp("=");
          Expr val = ParseExpr();
          return new AssignSt { Line = curLine, Name = name, Value = val };
        }
      }
      if (toks[0].Kind != "id") throw new QError(curLine, "语句无法识别: " + lines[idx].Text);
      if (toks[0].Text.Equals("UserVar", StringComparison.OrdinalIgnoreCase)) return null;

      // var = expr
      if (IsOp(Next, "=")) {
        string name = toks[0].Text;
        pos = 2;
        Expr val = ParseExpr();
        if (pos < toks.Count) throw new QError(curLine, "赋值语句有多余内容");
        return new AssignSt { Line = curLine, Name = name, Value = val };
      }
      // 成员调用语句  Obj.Run "xx"  /  Obj.Method(...)  /  Obj.A.B "xx"  /  Obj.Prop = 值
      if (IsOp(Next, ".")) {
        pos = 1;
        Expr target = new VarE { Name = toks[0].Text, Line = curLine };
        string mem = null;
        while (IsOp(Cur, ".")) {
          pos++;
          mem = NeedId();
          if (IsOp(Cur, ".")) { target = new MemberE { Target = target, Name = mem, Line = curLine }; mem = null; }
          else break;
        }
        List<Expr> margs = new List<Expr>();
        bool hasParen = false;
        if (IsOp(Cur, "(")) { pos++; margs = ParseArgsParen(); hasParen = true; }
        if (mem != null && IsOp(Cur, "=")) {
          pos++;
          Expr val = ParseExpr();
          if (pos < toks.Count) throw new QError(curLine, "赋值语句有多余内容");
          return new MemberAssignSt { Line = curLine, Target = target, Name = mem, Args = margs, Value = val };
        }
        if (!hasParen && pos < toks.Count) {
          while (true) {
            margs.Add(ParseExpr());
            if (IsOp(Cur, ",")) { pos++; continue; }
            break;
          }
        }
        if (pos < toks.Count) throw new QError(curLine, "语句有多余内容");
        return new CallSt { Line = curLine, Call = new CallE { Target = target, Name = mem, Args = margs, Line = curLine } };
      }
      // 命令/子程序调用
      if (IsOp(Next, "(")) {
        Expr e = ParseExpr();
        if (pos < toks.Count) throw new QError(curLine, "语句有多余内容");
        if (e is CallE) return new CallSt { Line = curLine, Call = e };
        return new CallSt { Line = curLine, Call = e };
      }
      string cmd = toks[0].Text;
      pos = 1;
      List<Expr> args = new List<Expr>();
      if (pos < toks.Count) {
        while (true) {
          args.Add(ParseExpr());
          if (IsOp(Cur, ",")) { pos++; continue; }
          break;
        }
      }
      if (pos < toks.Count) throw new QError(curLine, "命令参数无法解析: " + toks[pos].Text);
      return new CommandSt { Line = curLine, Name = cmd, Args = args };
    }

    St ParseIf() {
      pos = 1;
      Expr cond = ParseCondUntilThen();
      return ParseIfBody(cond, "If 缺少 Then");
    }

    St ParseIfColor() {
      pos = 1;
      List<Expr> args = new List<Expr>();
      while (true) {
        args.Add(ParseExpr());
        if (IsOp(Cur, ",")) { pos++; continue; }
        break;
      }
      if (!IsWord(Cur, "Then")) throw new QError(curLine, "IfColor 缺少 Then");
      pos++;
      Expr cond = new CallE { Name = "__IFCOLOR", Args = args, Line = curLine };
      return ParseIfBody(cond, "IfColor 缺少 Then");
    }

    St ParseIfBody(Expr cond, string missingThenMsg) {
      if (pos < toks.Count) return ParseInlineIfBody(cond, cond.Line, false);
      IfSt st = new IfSt { Line = cond.Line };
      idx++; // 跳过 If 头行
      Block body = ParseBlock("ELSEIF", "ELSE", "END IF");
      st.Branches.Add(new KeyValuePair<Expr, Block>(cond, body));
      while (PeekKey() == "ELSEIF") {
        Load(idx);
        pos = 1;
        Expr c2 = ParseCondUntilThen();
        if (pos < toks.Count) throw new QError(curLine, "ElseIf 不支持单行语句");
        idx++;
        Block b2 = ParseBlock("ELSEIF", "ELSE", "END IF");
        st.Branches.Add(new KeyValuePair<Expr, Block>(c2, b2));
      }
      if (PeekKey() == "ELSE") {
        int eline = lines[idx].Line;
        idx++;
        st.ElseBody = ParseBlock("END IF");
        Expect("END IF", eline, "End If");
      } else {
        Expect("END IF", st.Line, "End If");
      }
      return st;
    }

    Expr ParseCondUntilThen() {
      int start = pos;
      int depth = 0;
      while (pos < toks.Count) {
        Tok t = toks[pos];
        if (IsOp(t, "(")) depth++;
        else if (IsOp(t, ")")) depth--;
        else if (depth == 0 && IsWord(t, "Then")) break;
        pos++;
      }
      if (pos > toks.Count || pos >= toks.Count) {
        // 没有 Then
        throw new QError(curLine, "If 缺少 Then");
      }
      Expr e = ParseExprRange(start, pos - start);
      pos++; // 跳过 Then
      return e;
    }

    // 单行 If/IfColor 的 Then/Else 子句解析（支持冒号分隔多条语句、Else、嵌套单行 If 与完整简单语句）
    // 规则：Else 绑定最近的未匹配 If；嵌套 If 消费掉自己的 Else 后，后续第一个 Else 留给外层 If。
    St ParseInlineIfBody(Expr cond, int line, bool nested) {
      IfSt st = new IfSt { Line = line };
      Block tb = ParseInlineBlock(true);
      st.Branches.Add(new KeyValuePair<Expr, Block>(cond, tb));
      if (IsWord(Cur, "Else")) {
        pos++;
        st.ElseBody = ParseInlineBlock(true);
      }
      if (!nested && IsWord(Cur, "Else"))
        throw new QError(curLine, "单行 If 语句有多余内容: Else");
      return st;
    }

    Block ParseInlineBlock(bool stopAtElse) {
      Block b = new Block();
      while (true) {
        while (IsOp(Cur, ":")) pos++;
        if (pos >= toks.Count) break;
        if (IsWord(Cur, "Else")) break; // Else 始终结束当前 Then/Else 子句，由外层 If 决定是否消费
        if (IsWord(Cur, "ElseIf")) throw new QError(curLine, "单行 If 不支持 ElseIf，请改为多行 If/ElseIf/End If");
        St s = ParseInlineStatement(true);
        if (s != null) b.Stmts.Add(s);
        if (IsOp(Cur, ":")) { pos++; continue; }
        if (pos >= toks.Count) break;
        if (IsWord(Cur, "Else")) break;
        throw new QError(curLine, "单行 If 语句有多余内容: " + (Cur == null ? "" : Cur.Text));
      }
      return b;
    }

    void ExpectInlineEnd(bool allowElse) {
      if (pos >= toks.Count || IsOp(Cur, ":")) return;
      if (allowElse && IsWord(Cur, "Else")) return;
      throw new QError(curLine, "单行 If 语句有多余内容: " + (Cur == null ? "" : Cur.Text));
    }

    St ParseInlineStatement(bool allowElse) {
      if (pos >= toks.Count) return null;
      if (toks[pos].Kind != "id") throw new QError(curLine, "无法解析单行 If 语句");
      string k = GetKey(toks.GetRange(pos, toks.Count - pos));
      switch (k) {
        case "IF": {
          pos++;
          Expr c = ParseCondUntilThen();
          if (pos >= toks.Count) throw new QError(curLine, "嵌套的单行 If 缺少 Then 后的语句");
          return ParseInlineIfBody(c, curLine, true);
        }
        case "IFCOLOR": {
          pos++;
          List<Expr> a = new List<Expr>();
          while (true) {
            a.Add(ParseExpr());
            if (IsOp(Cur, ",")) { pos++; continue; }
            break;
          }
          if (!IsWord(Cur, "Then")) throw new QError(curLine, "IfColor 缺少 Then");
          pos++;
          if (pos >= toks.Count) throw new QError(curLine, "嵌套的单行 IfColor 缺少 Then 后的语句");
          return ParseInlineIfBody(new CallE { Name = "__IFCOLOR", Args = a, Line = curLine }, curLine, true);
        }
        case "DIM": {
          DimSt ds = new DimSt { Line = curLine };
          pos++;
          while (pos < toks.Count) {
            if (IsOp(Cur, ",")) { pos++; continue; }
            if (Cur.Kind != "id") break;
            ds.Names.Add(Cur.Text); pos++;
            if (IsWord(Cur, "As")) { pos++; if (pos < toks.Count && Cur.Kind == "id") pos++; }
            if (IsOp(Cur, ",")) { pos++; continue; }
            break;
          }
          ExpectInlineEnd(allowElse);
          return ds.Names.Count > 0 ? ds : null;
        }
        case "EXIT": case "EXIT DO": case "EXIT FOR": case "EXIT WHILE": case "EXIT SUB": case "EXIT FUNCTION": {
          if (toks.Count - pos < 2 || toks[pos + 1].Kind != "id") throw new QError(curLine, "Exit 后缺少内容");
          string kind = toks[pos + 1].Text.ToUpperInvariant();
          if (kind == "SUB" || kind == "FUNCTION") kind = "SUB";
          pos += 2;
          ExpectInlineEnd(allowElse);
          return new ExitSt { Line = curLine, Kind = kind };
        }
        case "REM": {
          if (toks.Count - pos < 2) { pos++; return null; }
          string lb = toks[pos + 1].Text;
          pos += 2;
          ExpectInlineEnd(allowElse);
          return new LabelSt { Line = curLine, Label = lb };
        }
        case "ENDSCRIPT": case "EXITSCRIPT": {
          pos++;
          ExpectInlineEnd(allowElse);
          return new EndScriptSt { Line = curLine };
        }
        case "GOTO": {
          if (toks.Count - pos < 2) throw new QError(curLine, "Goto 后缺少标签");
          string lb = toks[pos + 1].Text;
          pos += 2;
          ExpectInlineEnd(allowElse);
          return new GotoSt { Line = curLine, Label = lb };
        }
        case "CALL": {
          pos++;
          Expr e = ParseExpr();
          ExpectInlineEnd(allowElse);
          VarE bare = e as VarE;
          if (bare != null) e = new CallE { Name = bare.Name, Line = curLine };
          return new CallSt { Line = curLine, Call = e };
        }
        case "SET": {
          pos++;
          string name = NeedId();
          NeedOp("=");
          Expr v = ParseExpr();
          ExpectInlineEnd(allowElse);
          return new AssignSt { Line = curLine, Name = name, Value = v };
        }
        case "FOR": case "DO": case "WHILE": case "SELECT CASE": case "SUB": case "FUNCTION": case "ELSEIF":
          throw new QError(curLine, "单行 If 内不支持 " + k + " 块语句，请改用多行写法");
      }
      string first = toks[pos].Text;
      if (pos + 1 < toks.Count && IsOp(toks[pos + 1], "=")) {
        pos += 2;
        Expr v = ParseExpr();
        ExpectInlineEnd(allowElse);
        return new AssignSt { Line = curLine, Name = first, Value = v };
      }
      if (pos + 1 < toks.Count && IsOp(toks[pos + 1], ".")) {
        pos++;
        Expr target = new VarE { Name = first, Line = curLine };
        string mem = null;
        while (IsOp(Cur, ".")) {
          pos++;
          mem = NeedId();
          if (IsOp(Cur, ".")) { target = new MemberE { Target = target, Name = mem, Line = curLine }; mem = null; }
          else break;
        }
        // 与多行语句解析保持一致：先读取可选的 (args)，再判断是否为带参属性赋值（如 dict.Item("b") = 9）
        List<Expr> margs = new List<Expr>();
        bool hasParen = false;
        if (IsOp(Cur, "(")) { pos++; margs = ParseArgsParen(); hasParen = true; }
        if (mem != null && IsOp(Cur, "=")) {
          pos++;
          Expr v = ParseExpr();
          ExpectInlineEnd(allowElse);
          return new MemberAssignSt { Line = curLine, Target = target, Name = mem, Args = margs, Value = v };
        }
        if (!hasParen && pos < toks.Count && !IsOp(Cur, ":") && !(allowElse && IsWord(Cur, "Else"))) {
          while (true) {
            margs.Add(ParseExpr());
            if (IsOp(Cur, ",")) { pos++; continue; }
            break;
          }
        }
        ExpectInlineEnd(allowElse);
        return new CallSt { Line = curLine, Call = new CallE { Target = target, Name = mem, Args = margs, Line = curLine } };
      }
      if (pos + 1 < toks.Count && IsOp(toks[pos + 1], "(")) {
        Expr e = ParseExpr();
        ExpectInlineEnd(allowElse);
        return new CallSt { Line = curLine, Call = e };
      }
      string cmd = toks[pos].Text;
      pos++;
      List<Expr> args = new List<Expr>();
      while (pos < toks.Count && !IsOp(Cur, ":") && !(allowElse && IsWord(Cur, "Else"))) {
        args.Add(ParseExpr());
        if (IsOp(Cur, ",")) { pos++; continue; }
        break;
      }
      ExpectInlineEnd(allowElse);
      return new CommandSt { Line = curLine, Name = cmd, Args = args };
    }

    St ParseFor() {
      pos = 1;
      ForSt st = new ForSt { Line = curLine };
      if (Cur != null && Cur.Kind == "id" && IsOp(Next, "=")) {
        st.IsRange = true;
        st.Var = Cur.Text; pos += 2;
        st.From = ParseExpr();
        NeedWord("To");
        st.To = ParseExpr();
        if (IsWord(Cur, "Step")) { pos++; st.Step = ParseExpr(); }
      } else {
        st.Count = ParseExpr();
      }
      if (pos < toks.Count) throw new QError(curLine, "For 语句有多余内容");
      idx++;
      st.Body = ParseBlock("NEXT");
      Expect("NEXT", st.Line, "Next");
      return st;
    }

    St ParseDo() {
      DoSt st = new DoSt { Line = curLine };
      pos = 1;
      if (IsWord(Cur, "While")) { pos++; st.PreWhile = ParseExpr(); }
      else if (IsWord(Cur, "Until")) { pos++; st.PreUntil = ParseExpr(); }
      idx++;
      st.Body = ParseBlock("LOOP");
      if (idx >= lines.Count) throw new QError(st.Line, "缺少 Loop");
      Load(idx);
      pos = 1;
      if (IsWord(Cur, "While")) { pos++; st.PostWhile = ParseExpr(); }
      else if (IsWord(Cur, "Until")) { pos++; st.PostUntil = ParseExpr(); }
      idx++;
      return st;
    }

    St ParseWhile() {
      pos = 1;
      WhileSt st = new WhileSt { Line = curLine, Cond = ParseExpr() };
      if (pos < toks.Count) throw new QError(curLine, "While 语句有多余内容");
      idx++;
      st.Body = ParseBlock("WEND");
      Expect("WEND", st.Line, "Wend");
      return st;
    }

    St ParseSelect() {
      SelectSt st = new SelectSt { Line = curLine };
      pos = 2; // Select Case
      st.Target = ParseExpr();
      if (pos < toks.Count) throw new QError(curLine, "Select Case 有多余内容");
      idx++;
      while (idx < lines.Count) {
        Load(idx);
        string k = GetKey(toks);
        if (k == "END SELECT") { idx++; return st; }
        if (k != "CASE") throw new QError(curLine, "Select 内应为 Case 或 End Select");
        SelectClause c = new SelectClause();
        pos = 1;
        if (IsWord(Cur, "Else")) { c.IsElse = true; pos++; }
        else {
          while (true) {
            c.Values.Add(ParseExpr());
            if (IsOp(Cur, ",")) { pos++; continue; }
            break;
          }
        }
        if (pos < toks.Count) throw new QError(curLine, "Case 语句有多余内容");
        idx++;
        c.Body = ParseBlock("CASE", "END SELECT");
        st.Clauses.Add(c);
      }
      throw new QError(st.Line, "缺少 End Select");
    }

    void ParseSub() {
      SubDef d = new SubDef { IsFunction = toks[0].Text.Equals("Function", StringComparison.OrdinalIgnoreCase) };
      pos = 1;
      d.Name = NeedId();
      if (IsOp(Cur, "(")) {
        pos++;
        if (!IsOp(Cur, ")")) {
          while (true) {
            d.Params.Add(NeedId());
            if (IsOp(Cur, ",")) { pos++; continue; }
            break;
          }
        }
        NeedOp(")");
      }
      idx++;
      d.Body = ParseBlock("END SUB", "END FUNCTION");
      Expect(d.IsFunction ? "END FUNCTION" : "END SUB", curLine, d.IsFunction ? "End Function" : "End Sub");
      CollectDimNames(d.Body, d.Locals);
      Defs[d.Name] = d;
    }

    // Dim 是子程序级静态声明：即使位于不会执行的分支里，也必须在进入调用时预声明为局部变量
    static void CollectDimNames(Block b, HashSet<string> names) {
      if (b == null) return;
      foreach (St st in b.Stmts) {
        DimSt ds = st as DimSt;
        if (ds != null) { foreach (string n in ds.Names) names.Add(n); continue; }
        IfSt ifs = st as IfSt;
        if (ifs != null) {
          foreach (var br in ifs.Branches) CollectDimNames(br.Value, names);
          CollectDimNames(ifs.ElseBody, names);
          continue;
        }
        ForSt fs = st as ForSt; if (fs != null) { CollectDimNames(fs.Body, names); continue; }
        DoSt dos = st as DoSt; if (dos != null) { CollectDimNames(dos.Body, names); continue; }
        WhileSt ws = st as WhileSt; if (ws != null) { CollectDimNames(ws.Body, names); continue; }
        SelectSt sel = st as SelectSt;
        if (sel != null) { foreach (SelectClause c in sel.Clauses) CollectDimNames(c.Body, names); }
      }
    }

    // ---- 表达式 ----
    public Expr ParseExpr() { return ParseOr(); }

    Expr ParseExprRange(int start, int count) {
      // 用子列表解析（简单起见：复制 token 段到独立 parser 状态）
      List<Tok> all = toks;
      int savedPos = pos;
      toks = all.GetRange(start, count);
      pos = 0;
      Expr e = ParseOr();
      if (pos < toks.Count) throw new QError(curLine, "表达式无法完整解析");
      toks = all; pos = savedPos;
      return e;
    }

    Expr ParseOr() {
      Expr l = ParseAnd();
      while (IsWord(Cur, "or") || IsWord(Cur, "xor")) {
        string op = Cur.Text.ToLowerInvariant(); pos++;
        Expr r = ParseAnd();
        l = new BinE { Op = op, L = l, R = r, Line = curLine };
      }
      return l;
    }
    Expr ParseAnd() {
      Expr l = ParseNot();
      while (IsWord(Cur, "and")) {
        pos++;
        Expr r = ParseNot();
        l = new BinE { Op = "and", L = l, R = r, Line = curLine };
      }
      return l;
    }
    Expr ParseNot() {
      if (IsWord(Cur, "not")) {
        pos++;
        return new UnE { Op = "not", E = ParseNot(), Line = curLine };
      }
      return ParseCompare();
    }
    Expr ParseCompare() {
      Expr l = ParseConcat();
      while (Cur != null && Cur.Kind == "op" && (Cur.Text == "=" || Cur.Text == "<" || Cur.Text == ">" || Cur.Text == "<=" || Cur.Text == ">=" || Cur.Text == "<>")) {
        string op = Cur.Text; pos++;
        Expr r = ParseConcat();
        l = new BinE { Op = op, L = l, R = r, Line = curLine };
      }
      return l;
    }
    Expr ParseConcat() {
      Expr l = ParseAdd();
      while (IsOp(Cur, "&")) {
        pos++;
        Expr r = ParseAdd();
        l = new BinE { Op = "&", L = l, R = r, Line = curLine };
      }
      return l;
    }
    Expr ParseAdd() {
      Expr l = ParseMul();
      while (IsOp(Cur, "+") || IsOp(Cur, "-")) {
        string op = Cur.Text; pos++;
        Expr r = ParseMul();
        l = new BinE { Op = op, L = l, R = r, Line = curLine };
      }
      return l;
    }
    Expr ParseMul() {
      Expr l = ParseUnary();
      while (IsOp(Cur, "*") || IsOp(Cur, "/") || IsOp(Cur, "\\") || IsWord(Cur, "mod")) {
        string op = IsWord(Cur, "mod") ? "mod" : Cur.Text; pos++;
        Expr r = ParseUnary();
        l = new BinE { Op = op, L = l, R = r, Line = curLine };
      }
      return l;
    }
    Expr ParseUnary() {
      if (IsOp(Cur, "-")) { pos++; return new UnE { Op = "-", E = ParseUnary(), Line = curLine }; }
      if (IsOp(Cur, "+")) { pos++; return ParseUnary(); }
      return ParsePow();
    }
    Expr ParsePow() {
      Expr l = ParsePrimary();
      if (IsOp(Cur, "^")) {
        pos++;
        Expr r = ParseUnary();
        return new BinE { Op = "^", L = l, R = r, Line = curLine };
      }
      return l;
    }
    Expr ParsePrimary() {
      Tok t = Cur;
      if (t == null) throw new QError(curLine, "表达式不完整");
      if (t.Kind == "num") { pos++; return new LitE { V = t.Num, Line = curLine }; }
      if (t.Kind == "str") { pos++; return new LitE { V = t.Text, Line = curLine }; }
      if (IsOp(t, "(")) {
        pos++;
        Expr e = ParseExpr();
        NeedOp(")");
        return e;
      }
      if (t.Kind == "id") {
        pos++;
        var node = new VarE { Name = t.Text, Line = curLine };
        Expr cur = node;
        while (true) {
          if (IsOp(Cur, ".")) {
            pos++;
            string mem = NeedId();
            if (IsOp(Cur, "(")) {
              pos++;
              List<Expr> args = ParseArgsParen();
              cur = new CallE { Target = cur, Name = mem, Args = args, Line = curLine };
            } else {
              cur = new MemberE { Target = cur, Name = mem, Line = curLine };
            }
            continue;
          }
          if (IsOp(Cur, "(") && cur is VarE) {
            pos++;
            List<Expr> args = ParseArgsParen();
            cur = new CallE { Target = null, Name = ((VarE)cur).Name, Args = args, Line = curLine };
            continue;
          }
          break;
        }
        return cur;
      }
      throw new QError(curLine, "表达式里有无法识别的符号: " + t.Text);
    }
    List<Expr> ParseArgsParen() {
      List<Expr> args = new List<Expr>();
      if (IsOp(Cur, ")")) { pos++; return args; }
      while (true) {
        args.Add(ParseExpr());
        if (IsOp(Cur, ",")) { pos++; continue; }
        break;
      }
      NeedOp(")");
      return args;
    }
  }
  #endregion

  #region 脚本对象
  abstract class QObj { }
  class QWshShell : QObj { }
  class QPluginRoot : QObj { }
  class QPluginSys : QObj { }
  class QPluginWeb : QObj { }
  class QPluginFile : QObj { }
  class QPluginWindow : QObj { }
  class QGenericCom : QObj { public object Raw; }

  /// <summary>Plugin.Window 使用的只读窗口查询与窗口操作（当前交互桌面顶层窗口）。</summary>
  static class QPluginWindowApi {
    delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr hWnd, StringBuilder sb, int max);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hWnd, int cmd);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool MoveWindow(IntPtr hWnd, int x, int y, int w, int h, bool repaint);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    public static string TitleOf(IntPtr h) {
      if (h == IntPtr.Zero) return "";
      StringBuilder sb = new StringBuilder(512);
      int n = GetWindowText(h, sb, sb.Capacity);
      return n > 0 ? sb.ToString() : "";
    }

    public static IntPtr Find(string title) {
      if (string.IsNullOrEmpty(title)) return GetForegroundWindow();
      IntPtr found = IntPtr.Zero;
      EnumWindows(delegate(IntPtr h, IntPtr lp) {
        if (!IsWindowVisible(h)) return true;
        string t = TitleOf(h);
        if (t.Length > 0 && t.IndexOf(title, StringComparison.OrdinalIgnoreCase) >= 0) { found = h; return false; }
        return true;
      }, IntPtr.Zero);
      return found;
    }

    public static bool Exists(IntPtr h) { return h != IntPtr.Zero && IsWindow(h); }

    public static string Title(IntPtr h) {
      if (h == IntPtr.Zero) h = GetForegroundWindow();
      return TitleOf(h);
    }

    public static bool Activate(IntPtr h) {
      if (!Exists(h)) return false;
      if (IsIconic(h)) ShowWindow(h, 9); // SW_RESTORE
      bool ok = SetForegroundWindow(h);
      return ok || GetForegroundWindow() == h;
    }

    public static bool Move(IntPtr h, int x, int y, int w, int hgt) {
      return Exists(h) && MoveWindow(h, x, y, w, hgt, true);
    }

    public static bool Close(IntPtr h) {
      return Exists(h) && PostMessage(h, 0x0010, IntPtr.Zero, IntPtr.Zero); // WM_CLOSE
    }
  }
  #endregion

  /// <summary>Q 语言解释器：编译一次，可重复执行；请为每次运行新建实例。</summary>
  public class QInterpreter {
    IScriptHost host;
    Dictionary<string, SubDef> defs;
    Block main;
    Dictionary<string, object> vars = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
    class LocalScope { public HashSet<string> Declared = new HashSet<string>(StringComparer.OrdinalIgnoreCase); public Dictionary<string, object> Values = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase); }
    readonly List<LocalScope> _scopes = new List<LocalScope>();
    Dictionary<string, int> labels = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    int steps;
    int curLine;
    int callDepth;
    const int MaxCallDepth = 64;
    Random rnd = new Random();
    readonly List<QGenericCom> _comObjects = new List<QGenericCom>();

    public int RepeatType = 0;
    public int RepeatNumber = 1;
    public int MaxSteps = 0;         // 0 = 不限制（自测用）
    public int MaxRounds = 0;        // >0 时限制外层循环轮数（自测用）
    public Action<string> TraceSink;

    public static readonly string[] SupportedCommands = new string[] {
      "If/ElseIf/Else/End If", "For…Next", "Do…Loop", "While…Wend", "Select Case", "Sub/Function/Call/Exit",
      "Goto/Rem", "Dim", "UserVar", "Delay", "KeyPress/KeyDown/KeyUp", "SayString", "LeftClick/RightClick/MiddleClick",
      "MoveTo/MoveR/SaveMousePos/RestoreMousePos", "MouseWheel", "IfColor 条件判断", "MessageBox/TracePrint", "RunApp", "WaitKey",
      "InputBox/CreateObject(\"WScript.Shell\" 等 COM 对象，支持方法/属性读写)", "GetScreenResolution", "GetClipboard/SetClipboard",
      "Plugin.Sys.GetDir", "Plugin.File 文件读写(Read/Write/Append/Exists/Delete/MakeDir) 与 FileRead/FileWrite/FileAppend/FileExists/FileDelete/FileMakeDir",
      "Plugin.Window 窗口操作(Find/Exists/Title/Activate/Move/Close)", "SetSimMode", "EndScript"
    };

    public QInterpreter(string code, IScriptHost host) : this(code, host, null) { }

    public QInterpreter(string code, IScriptHost host, IDictionary<string, object> initialVars) {
      this.host = host;
      List<string> rawLines = new List<string>((code ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'));
      List<StmtLine> ls = QLexer.SplitStatements(new List<string>(rawLines));
      QParser p = new QParser(ls);
      main = p.ParseProgram();
      defs = p.Defs;
      // 先取脚本内 UserVar 声明行的默认值（直接以字符串启动脚本时也不丢失参数），再用调用方传入的当前值覆盖
      bool hasUserVar = false;
      foreach (string ln in rawLines) {
        string t = (ln ?? "").TrimStart();
        if (t.Length > 7 && t.StartsWith("UserVar", StringComparison.OrdinalIgnoreCase) && char.IsWhiteSpace(t[7])) { hasUserVar = true; break; }
      }
      if (hasUserVar) {
        try {
          QScriptDoc td = new QScriptDoc();
          td.CodeLines.AddRange(rawLines);
          td.ReparseVars();
          foreach (KeyValuePair<string, object> kv in VarsFromDoc(td)) vars[kv.Key] = kv.Value;
        } catch { }
      }
      if (initialVars != null) {
        foreach (KeyValuePair<string, object> kv in initialVars) vars[kv.Key] = kv.Value;
      }
    }

    /// <summary>把脚本文档中 UserVar 的当前值转换为解释器初始全局变量。</summary>
    public static Dictionary<string, object> VarsFromDoc(QScriptDoc doc) {
      Dictionary<string, object> d = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
      if (doc == null) return d;
      foreach (QUserVar v in doc.Vars) {
        if (v == null || string.IsNullOrEmpty(v.Name)) continue;
        if (v.Kind == "string") d[v.Name] = v.StrValue ?? "";
        else if (v.Kind == "droplist") d[v.Name] = (double)v.SelectedValue;
        else {
          double n;
          if (!double.TryParse((v.NumText ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out n)) n = 0;
          d[v.Name] = n;
        }
      }
      return d;
    }

    public QInterpreter(QScriptDoc doc, IScriptHost host) : this(string.Join("\n", doc.CodeLines.ToArray()), host, VarsFromDoc(doc)) {
      RepeatType = doc.RepeatType;
      RepeatNumber = doc.RepeatNumber;
    }

    public string Run() {
      try {
        int rounds = 0;
        while (true) {
          CheckStop();
          RunOnce();
          rounds++;
          if (MaxRounds > 0 && rounds >= MaxRounds) break;
          if (RepeatType == 1) continue;
          if (rounds >= Math.Max(1, RepeatNumber)) break;
        }
        return "执行完成";
      } finally {
        ReleaseComObjects();
      }
    }

    void ReleaseComWrapper(QGenericCom w) {
      if (w == null) return;
      object raw = w.Raw;
      w.Raw = null;
      try { if (raw != null && Marshal.IsComObject(raw)) Marshal.FinalReleaseComObject(raw); } catch { }
    }

    void ReleaseComObjects() {
      for (int i = _comObjects.Count - 1; i >= 0; i--) ReleaseComWrapper(_comObjects[i]);
      _comObjects.Clear();
    }

    QGenericCom WrapComObject(object raw) {
      for (int i = 0; i < _comObjects.Count; i++) {
        QGenericCom w = _comObjects[i];
        if (w.Raw != null && ReferenceEquals(w.Raw, raw)) return w; // 同一 RCW 复用包装，避免重复释放/共享对象失效
      }
      QGenericCom nw = new QGenericCom { Raw = raw };
      _comObjects.Add(nw);
      return nw;
    }

    /// <summary>每条语句执行后释放不再被任何变量/调用局部作用域引用的 COM 包装，避免循环大量创建对象时持续累积到 Run 结束。</summary>
    void SweepComObjects() {
      if (_comObjects.Count == 0) return;
      HashSet<QGenericCom> live = new HashSet<QGenericCom>();
      foreach (object v in vars.Values) { QGenericCom w = v as QGenericCom; if (w != null) live.Add(w); }
      for (int s = 0; s < _scopes.Count; s++) {
        foreach (object v in _scopes[s].Values.Values) { QGenericCom w = v as QGenericCom; if (w != null) live.Add(w); }
      }
      for (int i = _comObjects.Count - 1; i >= 0; i--) {
        QGenericCom w = _comObjects[i];
        if (!live.Contains(w)) { _comObjects.RemoveAt(i); ReleaseComWrapper(w); }
      }
    }

    void RunOnce() {
      labels.Clear();
      for (int i = 0; i < main.Stmts.Count; i++) {
        LabelSt lb = main.Stmts[i] as LabelSt;
        if (lb != null) labels[lb.Label] = i;
      }
      int pc = 0;
      while (pc < main.Stmts.Count) {
        CheckStop();
        Tick();
        St st = main.Stmts[pc];
        curLine = st.Line;
        try {
          ExecStmt(st);
          pc++;
        } catch (QGotoException g) {
          pc = JumpTo(g.Label, st.Line);
        } catch (QError) { throw; }
        catch (QStopException) { throw; }
        catch (QExitException) { throw; }
        catch (QEndScriptException) { throw; }
        catch (QTestLimitException) { throw; }
        catch (Exception ex) { throw new QError(st.Line, "运行时错误: " + ex.Message); }
        finally { SweepComObjects(); }
      }
    }

    int JumpTo(string label, int line) {
      int target;
      if (!labels.TryGetValue(label, out target)) throw new QError(line, "找不到标签: " + label);
      return target;
    }

    void CheckStop() { if (host.StopRequested()) throw new QStopException(); }
    void Tick() {
      steps++;
      if (MaxSteps > 0 && steps > MaxSteps) throw new QTestLimitException();
    }

    void Exec(Block b) {
      // 本块内的直接标签（Goto 可在块内前后跳转，例如 If 体里的 Rem InputTime）
      Dictionary<string, int> local = null;
      for (int k = 0; k < b.Stmts.Count; k++) {
        LabelSt lb = b.Stmts[k] as LabelSt;
        if (lb != null) {
          if (local == null) local = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
          local[lb.Label] = k;
        }
      }
      int i = 0;
      while (i < b.Stmts.Count) {
        St st = b.Stmts[i];
        CheckStop(); Tick(); curLine = st.Line;
        try {
          ExecStmt(st);
          i++;
        } catch (QGotoException g) {
          int target;
          if (local != null && local.TryGetValue(g.Label, out target)) { i = target; continue; }
          throw;
        } catch (QError) { throw; }
        catch (QStopException) { throw; }
        catch (QExitException) { throw; }
        catch (QEndScriptException) { throw; }
        catch (QTestLimitException) { throw; }
        catch (Exception ex) { throw new QError(st.Line, "运行时错误: " + ex.Message); }
        finally { SweepComObjects(); }
      }
    }

    void ExecStmt(St st) {
      if (st is AssignSt) {
        AssignSt a = (AssignSt)st;
        SetVar(a.Name, Eval(a.Value));
        return;
      }
      if (st is MemberAssignSt) {
        MemberAssignSt ma = (MemberAssignSt)st;
        object obj = Eval(ma.Target);
        object val = Eval(ma.Value);
        if (ma.Args != null && ma.Args.Count > 0) {
          object[] av = new object[ma.Args.Count];
          for (int i = 0; i < av.Length; i++) av[i] = Eval(ma.Args[i]);
          SetMember(obj, ma.Name, av, val, ma.Line);
        } else {
          SetMember(obj, ma.Name, val, ma.Line);
        }
        return;
      }
      if (st is DimSt) {
        DimSt ds = (DimSt)st;
        if (_scopes.Count > 0) {
          LocalScope sc = _scopes[_scopes.Count - 1];
          foreach (string name in ds.Names) {
            if (sc.Declared.Add(name) && !sc.Values.ContainsKey(name)) sc.Values[name] = 0.0;
          }
        }
        return;
      }
      if (st is CommandSt) {
        CommandSt c = (CommandSt)st;
        ExecCommand(c.Name, c.Args, c.Line);
        return;
      }
      if (st is CallSt) {
        CallSt c = (CallSt)st;
        ExecCall(c);
        return;
      }
      if (st is IfSt) {
        IfSt s = (IfSt)st;
        foreach (var br in s.Branches) {
          if (Truthy(Eval(br.Key))) { Exec(br.Value); return; }
        }
        if (s.ElseBody != null) Exec(s.ElseBody);
        return;
      }
      if (st is ForSt) { ExecFor((ForSt)st); return; }
      if (st is DoSt) { ExecDo((DoSt)st); return; }
      if (st is WhileSt) {
        WhileSt w = (WhileSt)st;
        while (Truthy(Eval(w.Cond))) {
          CheckStop(); Tick();
          try { Exec(w.Body); }
          catch (QExitException ex) { if (ex.Kind == "WHILE") break; throw; }
        }
        return;
      }
      if (st is SelectSt) { ExecSelect((SelectSt)st); return; }
      if (st is ExitSt) { throw new QExitException(((ExitSt)st).Kind); }
      if (st is EndScriptSt) { throw new QEndScriptException(); }
      if (st is GotoSt) { throw new QGotoException(((GotoSt)st).Label); }
      if (st is LabelSt) return;
      throw new QError(st.Line, "不支持的语句类型");
    }

    void ExecFor(ForSt s) {
      if (s.IsRange) {
        double from = Num(Eval(s.From));
        double to = Num(Eval(s.To));
        double step = s.Step == null ? 1 : Num(Eval(s.Step));
        if (step == 0) throw new QError(s.Line, "For Step 不能为 0");
        for (double v = from; step > 0 ? v <= to : v >= to; v += step) {
          CheckStop(); Tick();
          SetVar(s.Var, v);
          try { Exec(s.Body); }
          catch (QExitException ex) { if (ex.Kind == "FOR") break; throw; }
          object cur = GetVarValue(s.Var);
          if (cur is double) v = (double)cur; // Next 可修改循环变量
        }
      } else {
        int n = (int)Math.Round(Num(Eval(s.Count)));
        for (int i = 0; i < n; i++) {
          CheckStop(); Tick();
          try { Exec(s.Body); }
          catch (QExitException ex) { if (ex.Kind == "FOR") break; throw; }
        }
      }
    }

    void ExecDo(DoSt s) {
      while (true) {
        CheckStop(); Tick();
        if (s.PreWhile != null && !Truthy(Eval(s.PreWhile))) break;
        if (s.PreUntil != null && Truthy(Eval(s.PreUntil))) break;
        try { Exec(s.Body); }
        catch (QExitException ex) { if (ex.Kind == "DO") break; throw; }
        if (s.PostWhile != null && !Truthy(Eval(s.PostWhile))) break;
        if (s.PostUntil != null && Truthy(Eval(s.PostUntil))) break;
      }
    }

    void ExecSelect(SelectSt s) {
      object target = Eval(s.Target);
      SelectClause elseClause = null;
      foreach (SelectClause c in s.Clauses) {
        if (c.IsElse) { elseClause = c; continue; }
        foreach (Expr v in c.Values) {
          if (QEquals(target, Eval(v))) { Exec(c.Body); return; }
        }
      }
      if (elseClause != null) Exec(elseClause.Body);
    }

    void ExecCall(CallSt c) {
      CallE ce = c.Call as CallE;
      if (ce == null) {
        // 可能是对象方法属性访问之类的无调用表达式，计算即可
        Eval(c.Call);
        return;
      }
      if (ce.Target == null) {
        string up = ce.Name.ToUpperInvariant();
        if (up == "GETSCREENRESOLUTION" || up == "GETCURSORPOS") {
          int a, b;
          if (up == "GETSCREENRESOLUTION") host.GetScreenRes(out a, out b); else host.GetCursorPos(out a, out b);
          if (ce.Args.Count >= 2) {
            VarE v1 = ce.Args[0] as VarE; VarE v2 = ce.Args[1] as VarE;
            if (v1 != null) SetVar(v1.Name, (double)a);
            if (v2 != null) SetVar(v2.Name, (double)b);
          }
          return;
        }
        object r = InvokeCallable(ce);
        return;
      }
      EvalCallE(ce);
    }

    object InvokeCallable(CallE ce) {
      string up = ce.Name.ToUpperInvariant();
      if (up == "RUNAPP") return ExecRunApp(ce.Args, ce.Line);
      if (BuiltinFunctionNames.Contains(up)) return CallBuiltin(up, ce);
      SubDef d;
      if (defs.TryGetValue(ce.Name, out d)) return CallUser(d, ce);
      // 命令式子程序调用系统命令（如 Call MoveTo(1,2)? 罕见）
      if (IsCommandName(up)) { ExecCommandArgs(ce.Name, ce.Args, ce.Line); return 0.0; }
      throw new QError(ce.Line, "未知函数或子程序: " + ce.Name);
    }

    /// <summary>RunApp 命令/函数/子程序统一入口：第 2 参数 wait=True 时等待退出并返回退出码，默认不等待（返回 0）。</summary>
    double ExecRunApp(List<Expr> args, int line) {
      if (args == null || args.Count < 1) throw new QError(line, "RunApp 缺少要启动的命令（路径或命令行）");
      string cmd = ToStr(Eval(args[0]));
      bool wait = args.Count >= 2 && Truthy(Eval(args[1]));
      int style = args.Count >= 3 ? (int)Num(Eval(args[2])) : 1;
      return (double)host.RunCommand(cmd, wait, style);
    }

    /// <summary>执行用户 Sub/Function：形参、Dim 局部变量和函数返回名为调用局部作用域；其他变量直接读写全局，异常路径也会恢复局部作用域。</summary>
    object CallUser(SubDef d, CallE ce) {
      if (ce.Args.Count != d.Params.Count) throw new QError(ce.Line, d.Name + " 需要 " + d.Params.Count + " 个参数");
      object[] av = new object[ce.Args.Count];
      for (int i = 0; i < av.Length; i++) av[i] = Eval(ce.Args[i]);
      if (callDepth >= MaxCallDepth) throw new QError(ce.Line, "子程序调用层级过深（超过 " + MaxCallDepth + " 层，可能存在无限递归）");
      callDepth++;
      LocalScope sc = new LocalScope();
      for (int i = 0; i < d.Params.Count; i++) {
        sc.Declared.Add(d.Params[i]);
        sc.Values[d.Params[i]] = av[i];
      }
      if (d.IsFunction) {
        sc.Declared.Add(d.Name);
        sc.Values[d.Name] = 0.0;
      }
      foreach (string local in d.Locals) {
        if (sc.Declared.Add(local) && !sc.Values.ContainsKey(local)) sc.Values[local] = 0.0;
      }
      _scopes.Add(sc);
      try {
        try {
          Exec(d.Body);
        } catch (QExitException ex) {
          if (ex.Kind != "SUB") throw;
        }
        object ret = null;
        if (d.IsFunction) { sc.Values.TryGetValue(d.Name, out ret); }
        return ret;
      } finally {
        _scopes.RemoveAt(_scopes.Count - 1);
        callDepth--;
      }
    }

    void ExecCommand(string name, List<Expr> args, int line) {
      string up = name.ToUpperInvariant();
      if (IsCommandName(up)) { ExecCommandArgs(name, args, line); return; }
      // 内置函数也允许省略括号的指令式写法（如 MsgBox "hi"、FileWrite "a.txt","x"）
      if (BuiltinFunctionNames.Contains(up)) { CallBuiltin(up, new CallE { Name = name, Args = args, Line = line }); return; }
      SubDef d;
      if (defs.TryGetValue(name, out d)) {
        // 无括号调用用户子程序：复用 CallUser（参数求值、错误信息与局部作用域语义保持一致）
        CallUser(d, new CallE { Name = name, Args = args, Line = line });
        return;
      }
      throw new QError(line, "未知命令: " + name);
    }

    static readonly HashSet<string> CommandNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
      "Delay","KeyPress","KeyDown","KeyUp","SayString","LeftClick","RightClick","MiddleClick",
      "MoveTo","MoveR","SaveMousePos","RestoreMousePos","MouseWheel","MessageBox","TracePrint","RunApp",
      "SetSimMode","SendString","SetClipboard"
    };

    bool IsCommandName(string up) {
      foreach (string s in CommandNames) if (s.Equals(up, StringComparison.OrdinalIgnoreCase)) return true;
      return false;
    }

    void RequireArgs(CallE ce, int n) {
      if (ce.Args.Count < n) throw new QError(ce.Line, ce.Name + " 缺少参数");
    }

    void ExecCommandArgs(string name, List<Expr> args, int line) {
      string up = name.ToUpperInvariant();
      switch (up) {
        case "DELAY": {
          if (args.Count < 1) throw new QError(line, "Delay 缺少毫秒数");
          int ms = (int)Num(Eval(args[0]));
          if (ms < 0) ms = 0;
          host.Delay(ms);
          return;
        }
        case "KEYPRESS": {
          if (args.Count < 1) throw new QError(line, "KeyPress 缺少按键");
          int vk = KeyValue(Eval(args[0]), line);
          int count = args.Count >= 2 ? (int)Num(Eval(args[1])) : 1;
          if (count < 1) count = 1;
          host.KeyPress(vk, count);
          return;
        }
        case "KEYDOWN": {
          if (args.Count < 1) throw new QError(line, "KeyDown 缺少按键");
          int vk = KeyValue(Eval(args[0]), line);
          int count = args.Count >= 2 ? (int)Num(Eval(args[1])) : 1;
          if (count < 1) count = 1;
          for (int i = 0; i < count; i++) host.KeyDown(vk);
          return;
        }
        case "KEYUP": {
          if (args.Count < 1) throw new QError(line, "KeyUp 缺少按键");
          int vk = KeyValue(Eval(args[0]), line);
          int count = args.Count >= 2 ? (int)Num(Eval(args[1])) : 1;
          if (count < 1) count = 1;
          for (int i = 0; i < count; i++) host.KeyUp(vk);
          return;
        }
        case "SAYSTRING": case "SENDSTRING": {
          if (args.Count < 1) throw new QError(line, name + " 缺少文本");
          host.SayString(ToStr(Eval(args[0])));
          return;
        }
        case "LEFTCLICK": {
          int count = args.Count >= 1 ? (int)Num(Eval(args[0])) : 1;
          if (count < 1) count = 1;
          host.MouseClick(MouseButtonKind.Left, count);
          return;
        }
        case "RIGHTCLICK": {
          int count = args.Count >= 1 ? (int)Num(Eval(args[0])) : 1;
          if (count < 1) count = 1;
          host.MouseClick(MouseButtonKind.Right, count);
          return;
        }
        case "MIDDLECLICK": {
          int count = args.Count >= 1 ? (int)Num(Eval(args[0])) : 1;
          if (count < 1) count = 1;
          host.MouseClick(MouseButtonKind.Middle, count);
          return;
        }
        case "MOUSEWHEEL": {
          if (args.Count < 1) throw new QError(line, "MouseWheel 缺少滚动量（正数向上、负数向下，一格通常为 120）");
          int delta = (int)Math.Round(Num(Eval(args[0])));
          if (delta == 0) throw new QError(line, "MouseWheel 滚动量不能为 0");
          int count = args.Count >= 2 ? (int)Num(Eval(args[1])) : 1;
          if (count < 1) count = 1;
          if (count > 100) count = 100;
          for (int i = 0; i < count; i++) {
            CheckStop();
            host.MouseWheel(delta);
            if (count > 1 && i < count - 1) host.Delay(20);
          }
          return;
        }
        case "MOVETO": {
          if (args.Count < 2) throw new QError(line, "MoveTo 需要 x,y");
          host.MouseMoveTo((int)Math.Round(Num(Eval(args[0]))), (int)Math.Round(Num(Eval(args[1]))));
          return;
        }
        case "MOVER": {
          if (args.Count < 2) throw new QError(line, "MoveR 需要 dx,dy");
          host.MouseMoveRel((int)Math.Round(Num(Eval(args[0]))), (int)Math.Round(Num(Eval(args[1]))));
          return;
        }
        case "SAVEMOUSEPOS": host.SaveMousePos(); return;
        case "RESTOREMOUSEPOS": host.RestoreMousePos(); return;
        case "MESSAGEBOX": {
          if (args.Count < 1) throw new QError(line, "MessageBox 缺少内容");
          host.ShowMessage(ToStr(Eval(args[0])));
          return;
        }
        case "TRACEPRINT": {
          string t = args.Count >= 1 ? ToStr(Eval(args[0])) : "";
          if (TraceSink != null) TraceSink(t);
          host.Trace(t);
          return;
        }
        case "RUNAPP": {
          ExecRunApp(args, line);
          return;
        }
        case "SETSIMMODE": return;
        case "SETCLIPBOARD": {
          if (args.Count < 1) throw new QError(line, "SetClipboard 缺少要复制的文本");
          host.SetClipboard(ToStr(Eval(args[0])));
          return;
        }
      }
      throw new QError(line, "未知命令: " + name);
    }

    int KeyValue(object v, int line) {
      if (v is double) return (int)(double)v;
      string s = ToStr(v);
      int vk = QScriptDoc.NameToVk(s);
      if (vk == 0) {
        int n;
        if (int.TryParse(s, out n)) return n;
        throw new QError(line, "无法识别的按键名: " + s);
      }
      return vk;
    }

    static readonly HashSet<string> BuiltinFunctionNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
      "LEN","LEFT","RIGHT","MID","INSTR","REPLACE","UCASE","LCASE","TRIM","LTRIM","RTRIM","CSTR","CINT","CLNG","CDBL",
      "INT","FIX","ABS","SQR","SIN","COS","TAN","ATN","EXP","LOG","RND","ROUND","ASC","CHR","STR","VAL",
      "HOUR","MINUTE","SECOND","TIME","DATE","NOW","WAITKEY","INPUTBOX","CREATEOBJECT","RUNAPP","MSGBOX","SLEEP","__IFCOLOR",
      "GETCLIPBOARD","SETCLIPBOARD",
      "FILEREAD","FILEWRITE","FILEAPPEND","FILEEXISTS","FILEDELETE","FILEMAKEDIR"
    };

    object CallBuiltin(string up, CallE ce) {
      List<Expr> a = ce.Args;
      switch (up) {
        case "LEN": RequireArgs(ce, 1); return (double)ToStr(Eval(a[0])).Length;
        case "LEFT": RequireArgs(ce, 2); {
          string s = ToStr(Eval(a[0])); int n = (int)Num(Eval(a[1]));
          if (n < 0) n = 0; if (n > s.Length) n = s.Length;
          return s.Substring(0, n);
        }
        case "RIGHT": RequireArgs(ce, 2); {
          string s = ToStr(Eval(a[0])); int n = (int)Num(Eval(a[1]));
          if (n < 0) n = 0; if (n > s.Length) n = s.Length;
          return s.Substring(s.Length - n);
        }
        case "MID": RequireArgs(ce, 2); {
          string s = ToStr(Eval(a[0])); int st = (int)Num(Eval(a[1])) - 1;
          if (st < 0) st = 0;
          if (st >= s.Length) return "";
          if (a.Count >= 3) {
            int n = (int)Num(Eval(a[2]));
            if (n < 0) n = 0;
            if (st + n > s.Length) n = s.Length - st;
            return s.Substring(st, n);
          }
          return s.Substring(st);
        }
        case "INSTR": {
          if (a.Count == 2) {
            string s1 = ToStr(Eval(a[0])), s2 = ToStr(Eval(a[1]));
            return (double)(s1.IndexOf(s2, StringComparison.Ordinal) + 1);
          }
          if (a.Count >= 3) {
            int start = (int)Num(Eval(a[0]));
            string s1 = ToStr(Eval(a[1])), s2 = ToStr(Eval(a[2]));
            if (start < 1) start = 1;
            if (start > s1.Length + 1) return 0.0;
            int p = s1.IndexOf(s2, start - 1, StringComparison.Ordinal);
            return (double)(p + 1);
          }
          throw new QError(ce.Line, "InStr 参数个数不对");
        }
        case "UCASE": RequireArgs(ce, 1); return ToStr(Eval(a[0])).ToUpperInvariant();
        case "LCASE": RequireArgs(ce, 1); return ToStr(Eval(a[0])).ToLowerInvariant();
        case "REPLACE": {
            RequireArgs(ce, 3);
            string src = ToStr(Eval(a[0])), find = ToStr(Eval(a[1])), repl = ToStr(Eval(a[2]));
            if (find.Length == 0) return src;
            return src.Replace(find, repl);
        }
        case "TRIM": RequireArgs(ce, 1); return ToStr(Eval(a[0])).Trim();
        case "LTRIM": RequireArgs(ce, 1); return ToStr(Eval(a[0])).TrimStart();
        case "RTRIM": RequireArgs(ce, 1); return ToStr(Eval(a[0])).TrimEnd();
        case "CSTR": RequireArgs(ce, 1); return ToStr(Eval(a[0]));
        case "CINT": case "CLNG": RequireArgs(ce, 1); return (double)Math.Round(Num(Eval(a[0])), MidpointRounding.AwayFromZero);
        case "CDBL": RequireArgs(ce, 1); return Num(Eval(a[0]));
        case "INT": RequireArgs(ce, 1); return Math.Floor(Num(Eval(a[0])));
        case "FIX": RequireArgs(ce, 1); return Math.Truncate(Num(Eval(a[0])));
        case "ABS": RequireArgs(ce, 1); return Math.Abs(Num(Eval(a[0])));
        case "SQR": RequireArgs(ce, 1); return Math.Sqrt(Num(Eval(a[0])));
        case "SIN": RequireArgs(ce, 1); return Math.Sin(Num(Eval(a[0])));
        case "COS": RequireArgs(ce, 1); return Math.Cos(Num(Eval(a[0])));
        case "TAN": RequireArgs(ce, 1); return Math.Tan(Num(Eval(a[0])));
        case "ATN": RequireArgs(ce, 1); return Math.Atan(Num(Eval(a[0])));
        case "EXP": RequireArgs(ce, 1); return Math.Exp(Num(Eval(a[0])));
        case "LOG": RequireArgs(ce, 1); return Math.Log(Num(Eval(a[0])));
        case "ROUND": RequireArgs(ce, 1); {
          int d = a.Count >= 2 ? (int)Num(Eval(a[1])) : 0;
          return Math.Round(Num(Eval(a[0])), Math.Min(15, Math.Max(0, d)), MidpointRounding.AwayFromZero);
        }
        case "RND": return rnd.NextDouble();
        case "ASC": RequireArgs(ce, 1); { string s = ToStr(Eval(a[0])); return s.Length == 0 ? 0.0 : (double)s[0]; }
        case "CHR": RequireArgs(ce, 1); return ((char)((int)Num(Eval(a[0])) & 0xFFFF)).ToString();
        case "STR": RequireArgs(ce, 1); { double d = Num(Eval(a[0])); return (d >= 0 ? " " : "") + ToStr(d); }
        case "VAL": RequireArgs(ce, 1); { string s = ToStr(Eval(a[0])).Trim(); double d; double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d); return d; }
        case "HOUR": RequireArgs(ce, 1); return (double)ParseTimePart(ToStr(Eval(a[0])), 0);
        case "MINUTE": RequireArgs(ce, 1); return (double)ParseTimePart(ToStr(Eval(a[0])), 1);
        case "SECOND": RequireArgs(ce, 1); return (double)ParseTimePart(ToStr(Eval(a[0])), 2);
        case "TIME": return DateTime.Now.ToString("HH:mm:ss");
        case "DATE": return DateTime.Now.ToString("yyyy-MM-dd");
        case "NOW": return DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
        case "WAITKEY": return (double)host.WaitKey();
        case "INPUTBOX": {
          string prompt = a.Count >= 1 ? ToStr(Eval(a[0])) : "";
          string title = a.Count >= 2 ? ToStr(Eval(a[1])) : "请输入";
          string def = a.Count >= 3 ? ToStr(Eval(a[2])) : "";
          string r = host.InputBox(prompt, title, def);
          return r ?? "";
        }
        case "MSGBOX": {
          string msg = a.Count >= 1 ? ToStr(Eval(a[0])) : "";
          host.ShowMessage(msg);
          return 1.0;
        }
        case "SLEEP": {
          int ms = a.Count >= 1 ? (int)Num(Eval(a[0])) : 0;
          host.Delay(Math.Max(0, ms));
          return 0.0;
        }
        case "CREATEOBJECT": {
          RequireArgs(ce, 1);
          string prog = ToStr(Eval(a[0]));
          if (prog.Equals("WScript.Shell", StringComparison.OrdinalIgnoreCase)) return new QWshShell();
          try {
            Type t = Type.GetTypeFromProgID(prog);
            if (t == null) throw new QError(ce.Line, "系统未注册 COM 组件: " + prog);
            object raw = Activator.CreateInstance(t);
            return FromComValue(raw);
          } catch (QError) { throw; }
          catch (Exception ex) { throw new QError(ce.Line, "CreateObject 失败: " + ex.Message); }
        }
        case "RUNAPP": return ExecRunApp(ce.Args, ce.Line);
        case "GETCLIPBOARD": return host.GetClipboard() ?? "";
        case "SETCLIPBOARD": RequireArgs(ce, 1); host.SetClipboard(ToStr(Eval(a[0]))); return 0.0;
        case "FILEREAD": RequireArgs(ce, 1); return PluginFileRead(ToStr(Eval(a[0])), ce.Line);
        case "FILEWRITE": RequireArgs(ce, 2); PluginFileWrite(ToStr(Eval(a[0])), ToStr(Eval(a[1])), ce.Line); return -1.0;
        case "FILEAPPEND": RequireArgs(ce, 2); PluginFileAppend(ToStr(Eval(a[0])), ToStr(Eval(a[1])), ce.Line); return -1.0;
        case "FILEEXISTS": RequireArgs(ce, 1); return PluginFileExists(ToStr(Eval(a[0])), ce.Line) ? -1.0 : 0.0;
        case "FILEDELETE": RequireArgs(ce, 1); PluginFileDelete(ToStr(Eval(a[0])), ce.Line); return -1.0;
        case "FILEMAKEDIR": RequireArgs(ce, 1); PluginFileMakeDir(ToStr(Eval(a[0])), ce.Line); return -1.0;
        case "__IFCOLOR": {
          RequireArgs(ce, 4);
          int x = (int)Num(Eval(a[0])), y = (int)Num(Eval(a[1]));
          string cs = ToStr(Eval(a[2])).Trim().TrimStart('#');
          int want;
          if (!int.TryParse(cs, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out want)) return 0.0;
          int kind = (int)Num(Eval(a[3]));
          int got = host.GetPixel(x, y) & 0xFFFFFF;
          if (kind == 0) return got == want ? -1.0 : 0.0;
          if (kind == 1) return got != want ? -1.0 : 0.0;
          int tol = 12;
          int dr = Math.Abs(((got >> 16) & 255) - ((want >> 16) & 255));
          int dg = Math.Abs(((got >> 8) & 255) - ((want >> 8) & 255));
          int db = Math.Abs((got & 255) - (want & 255));
          return (dr <= tol && dg <= tol && db <= tol) ? -1.0 : 0.0;
        }
      }
      throw new QError(ce.Line, "未知函数: " + ce.Name);
    }

    static int ParseTimePart(string s, int part) {
      s = (s ?? "").Trim();
      double num;
      if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out num)) {
        int n = (int)num;
        if (part == 0) return n;
        return 0;
      }
      string[] ps = s.Split(':');
      if (part < ps.Length) {
        int v; if (int.TryParse(ps[part].Trim(), out v)) return v;
      }
      return 0;
    }

    // ---- 表达式求值 ----
    object Eval(Expr e) {
      if (e is LitE) return ((LitE)e).V;
      if (e is VarE) return GetVarValue(((VarE)e).Name);
      if (e is UnE) {
        UnE u = (UnE)e;
        object v = Eval(u.E);
        if (u.Op == "-") return -Num(v);
        if (u.Op == "not") return Truthy(v) ? 0.0 : -1.0;
        throw new QError(e.Line, "未知单目运算符");
      }
      if (e is BinE) {
        BinE b = (BinE)e;
        if (b.Op == "and") { object lv = Eval(b.L); if (!Truthy(lv)) return 0.0; return Truthy(Eval(b.R)) ? -1.0 : 0.0; }
        if (b.Op == "or") { object lv = Eval(b.L); if (Truthy(lv)) return -1.0; return Truthy(Eval(b.R)) ? -1.0 : 0.0; }
        if (b.Op == "xor") { bool l = Truthy(Eval(b.L)); bool r = Truthy(Eval(b.R)); return (l != r) ? -1.0 : 0.0; }
        object L = Eval(b.L), R = Eval(b.R);
        switch (b.Op) {
          case "&": return ToStr(L) + ToStr(R);
          case "+": {
            double a, c;
            if (TryNum(L, out a) && TryNum(R, out c)) return a + c;
            return ToStr(L) + ToStr(R);
          }
          case "-": return Num(L) - Num(R);
          case "*": return Num(L) * Num(R);
          case "/": { double d = Num(R); if (d == 0) throw new QError(e.Line, "除数不能为 0"); return Num(L) / d; }
          case "\\": { double d = Num(R); if (d == 0) throw new QError(e.Line, "除数不能为 0"); return Math.Truncate(Num(L) / d); }
          case "mod": { double d = Num(R); if (d == 0) throw new QError(e.Line, "除数不能为 0"); return Num(L) % d; }
          case "^": return Math.Pow(Num(L), Num(R));
          case "=": return QEquals(L, R) ? -1.0 : 0.0;
          case "<>": return !QEquals(L, R) ? -1.0 : 0.0;
          case "<": return QCompare(L, R) < 0 ? -1.0 : 0.0;
          case ">": return QCompare(L, R) > 0 ? -1.0 : 0.0;
          case "<=": return QCompare(L, R) <= 0 ? -1.0 : 0.0;
          case ">=": return QCompare(L, R) >= 0 ? -1.0 : 0.0;
        }
        throw new QError(e.Line, "未知运算符: " + b.Op);
      }
      if (e is MemberE) {
        MemberE m = (MemberE)e;
        object t = Eval(m.Target);
        return GetMember(t, m.Name, e.Line);
      }
      if (e is CallE) {
        CallE ce = (CallE)e;
        if (ce.Target == null) return InvokeCallable(ce);
        return EvalCallE(ce);
      }
      throw new QError(e.Line, "表达式无法求值");
    }

    object EvalCallE(CallE ce) {
      object t = Eval(ce.Target);
      object[] av = new object[ce.Args.Count];
      for (int i = 0; i < av.Length; i++) av[i] = Eval(ce.Args[i]);
      return CallMember(t, ce.Name, av, ce.Line);
    }

    object GetMember(object t, string name, int line) { return GetMember(t, name, null, line); }

    object GetMember(object t, string name, object[] args, int line) {
      if (t is QPluginRoot) {
        if (name.Equals("Sys", StringComparison.OrdinalIgnoreCase)) return new QPluginSys();
        if (name.Equals("File", StringComparison.OrdinalIgnoreCase)) return new QPluginFile();
        if (name.Equals("Window", StringComparison.OrdinalIgnoreCase)) return new QPluginWindow();
        if (name.Equals("Web", StringComparison.OrdinalIgnoreCase)) return new QPluginWeb();
        throw new QError(line, "不支持的旧版插件: Plugin." + name + "（支持 Sys/File/Window；Web 未移植）");
      }
      if (t is QGenericCom) {
        try {
          object raw = ((QGenericCom)t).Raw;
          if (raw == null) throw new InvalidOperationException("COM 对象已释放");
          object[] cargs = args != null && args.Length > 0 ? ToComArgs(args) : null;
          object r = raw.GetType().InvokeMember(name,
            BindingFlags.GetProperty | BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase,
            null, raw, cargs);
          return FromComValue(r);
        } catch (Exception ex) {
          throw new QError(line, "COM 读取属性 " + name + " 失败: " + ComErrorText(ex));
        }
      }
      if (t == null) throw new QError(line, "对象为空，无法访问 ." + name);
      if (args != null && args.Length > 0) throw new QError(line, "对象不支持带参数的属性: " + name);
      throw new QError(line, "对象不支持属性: " + name);
    }

    void SetMember(object t, string name, object value, int line) { SetMember(t, name, null, value, line); }

    void SetMember(object t, string name, object[] args, object value, int line) {
      if (t is QGenericCom) {
        try {
          object raw = ((QGenericCom)t).Raw;
          if (raw == null) throw new InvalidOperationException("COM 对象已释放");
          object[] cargs;
          if (args != null && args.Length > 0) {
            cargs = new object[args.Length + 1];
            for (int i = 0; i < args.Length; i++) cargs[i] = ToComValue(args[i]);
            cargs[args.Length] = ToComValue(value);
          } else {
            cargs = new object[] { ToComValue(value) };
          }
          raw.GetType().InvokeMember(name,
            BindingFlags.SetProperty | BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase,
            null, raw, cargs);
          return;
        } catch (Exception ex) {
          throw new QError(line, "COM 设置属性 " + name + " 失败: " + ComErrorText(ex));
        }
      }
      if (t == null) throw new QError(line, "对象为空，无法设置 ." + name);
      throw new QError(line, "对象不支持设置属性: " + name);
    }

    static object[] ToComArgs(object[] args) {
      object[] cargs = new object[args.Length];
      for (int i = 0; i < args.Length; i++) cargs[i] = ToComValue(args[i]);
      return cargs;
    }

    static object ToComValue(object v) {
      if (v is QGenericCom) v = ((QGenericCom)v).Raw;
      if (v == null) return "";
      if (v is double) {
        double d = (double)v;
        if (Math.Abs(d - Math.Round(d)) < 1e-9 && d >= int.MinValue && d <= int.MaxValue) return (int)Math.Round(d);
        return d;
      }
      if (v is bool) return ((bool)v) ? -1 : 0;
      return v;
    }

    static string ComErrorText(Exception ex) {
      Exception e = ex;
      while (e is TargetInvocationException && e.InnerException != null) e = e.InnerException;
      return e.Message;
    }

    object FromComValue(object v) {
      if (v == null || v == DBNull.Value) return "";
      if (v is QGenericCom) return v;
      if (v is bool) return ((bool)v) ? -1.0 : 0.0;
      if (v is int || v is long || v is short || v is byte || v is sbyte || v is ushort || v is uint || v is ulong || v is float || v is decimal) {
        try { return Convert.ToDouble(v, CultureInfo.InvariantCulture); } catch { return v; }
      }
      if (v is char) return v.ToString();
      if (Marshal.IsComObject(v)) return WrapComObject(v); // COM 子对象包装为 QGenericCom，支持 obj.A.B / GetFolder(...).Name 链式访问
      return v;
    }

    // ---- Plugin.File / File* 内置文件函数 ----
    static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

    string PluginFilePath(string raw, int line) {
      if (string.IsNullOrWhiteSpace(raw)) throw new QError(line, "文件路径为空");
      try {
        string p = raw.Trim();
        if (!Path.IsPathRooted(p)) {
          string baseDir = null;
          try { baseDir = host.GetPluginDir(0); } catch { }
          if (!string.IsNullOrEmpty(baseDir)) p = Path.Combine(baseDir, p);
        }
        return Path.GetFullPath(p);
      } catch (QError) { throw; }
      catch (Exception ex) { throw new QError(line, "文件路径无效: " + ex.Message); }
    }

    const int MaxReadTextBytes = 16 * 1024 * 1024;

    /// <summary>读取文本：识别 BOM；无 BOM 时先按严格 UTF-8 解码，失败再按 GBK(936)。限制 16MB，分块读取并检查停止请求。</summary>
    string ReadTextFileAuto(string full, int line) {
      CheckStop();
      byte[] b;
      using (FileStream fs = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) {
        if (fs.Length > MaxReadTextBytes) throw new QError(line, "文件过大（上限 16 MB）: " + full);
        using (MemoryStream ms = new MemoryStream(fs.Length > 0 && fs.Length < int.MaxValue ? (int)fs.Length : 0)) {
          byte[] buffer = new byte[81920];
          int total = 0, n;
          while ((n = fs.Read(buffer, 0, buffer.Length)) > 0) {
            total += n;
            if (total > MaxReadTextBytes) throw new QError(line, "文件过大（上限 16 MB）: " + full);
            ms.Write(buffer, 0, n);
            CheckStop();
          }
          b = ms.ToArray();
        }
      }
      if (b.Length >= 4 && b[0] == 0xFF && b[1] == 0xFE && b[2] == 0x00 && b[3] == 0x00)
        return new UTF32Encoding(false, true).GetString(b, 4, b.Length - 4);
      if (b.Length >= 4 && b[0] == 0x00 && b[1] == 0x00 && b[2] == 0xFE && b[3] == 0xFF)
        return new UTF32Encoding(true, true).GetString(b, 4, b.Length - 4);
      if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF)
        return Utf8NoBom.GetString(b, 3, b.Length - 3);
      if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE)
        return Encoding.Unicode.GetString(b, 2, b.Length - 2);
      if (b.Length >= 2 && b[0] == 0xFE && b[1] == 0xFF)
        return Encoding.BigEndianUnicode.GetString(b, 2, b.Length - 2);
      try { return new UTF8Encoding(false, true).GetString(b); }
      catch (DecoderFallbackException) { return Encoding.GetEncoding(936).GetString(b); }
    }

    string PluginFileRead(string raw, int line) {
      string full = PluginFilePath(raw, line);
      try {
        if (!File.Exists(full)) throw new QError(line, "文件不存在: " + full);
        return ReadTextFileAuto(full, line);
      } catch (QStopException) { throw; } // 停止请求必须原样向上抛，不能包装成“读取文件失败”脚本错误
      catch (QError) { throw; }
      catch (Exception ex) { throw new QError(line, "读取文件失败: " + ex.Message); }
    }

    void PluginFileWrite(string raw, string text, int line) {
      string full = PluginFilePath(raw, line);
      try {
        string dir = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(full, text ?? "", Utf8NoBom);
      } catch (Exception ex) { throw new QError(line, "写入文件失败: " + ex.Message); }
    }

    void PluginFileAppend(string raw, string text, int line) {
      string full = PluginFilePath(raw, line);
      try {
        string dir = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.AppendAllText(full, text ?? "", Utf8NoBom);
      } catch (Exception ex) { throw new QError(line, "追加文件失败: " + ex.Message); }
    }

    bool PluginFileExists(string raw, int line) {
      string full = PluginFilePath(raw, line);
      return File.Exists(full) || Directory.Exists(full);
    }

    void PluginFileDelete(string raw, int line) {
      string full = PluginFilePath(raw, line);
      try {
        if (Directory.Exists(full)) {
          if (Directory.GetFileSystemEntries(full).Length > 0) throw new QError(line, "目录非空，拒绝删除: " + full);
          Directory.Delete(full);
        } else if (File.Exists(full)) {
          File.Delete(full);
        } else {
          throw new QError(line, "要删除的文件不存在: " + full);
        }
      } catch (QError) { throw; }
      catch (Exception ex) { throw new QError(line, "删除文件失败: " + ex.Message); }
    }

    void PluginFileMakeDir(string raw, int line) {
      string full = PluginFilePath(raw, line);
      try { Directory.CreateDirectory(full); }
      catch (Exception ex) { throw new QError(line, "创建目录失败: " + ex.Message); }
    }

    IntPtr ToHwnd(object v, int line) {
      double d;
      if (TryNum(v, out d)) return new IntPtr((long)Math.Round(d));
      long l;
      if (long.TryParse(ToStr(v).Trim(), out l)) return new IntPtr(l);
      throw new QError(line, "窗口句柄无效: " + ToStr(v));
    }

    static double BoolNum(bool b) { return b ? -1.0 : 0.0; }

    object CallMember(object t, string method, object[] args, int line) {
      if (t is QWshShell) {
        string m = method.ToUpperInvariant();
        switch (m) {
          case "RUN": {
            if (args.Length < 1) throw new QError(line, "Obj.Run 缺少命令");
            int style = args.Length > 1 ? (int)Num(args[1]) : 1;
            bool wait = args.Length > 2 && Truthy(args[2]);
            int exitCode = host.RunCommand(ToStr(args[0]), wait, style);
            return (double)exitCode;
          }
          case "POPUP": {
            string text = args.Length > 0 ? ToStr(args[0]) : "";
            int secs = args.Length > 1 ? (int)Num(args[1]) : 0;
            string title = args.Length > 2 ? ToStr(args[2]) : "天工";
            int type = args.Length > 3 ? (int)Num(args[3]) : 0;
            return (double)host.Popup(text, secs, title, type);
          }
          case "REGREAD": {
            if (args.Length < 1) throw new QError(line, "Obj.RegRead 缺少路径");
            return host.RegRead(ToStr(args[0]));
          }
          case "EXPANDENVIRONMENTSTRINGS": {
            if (args.Length < 1) return "";
            return Environment.ExpandEnvironmentVariables(ToStr(args[0]));
          }
          case "REGWRITE": {
            if (args.Length >= 2) host.RegWrite(ToStr(args[0]), ToStr(args[1]));
            return 0.0;
          }
          default:
            throw new QError(line, "WScript.Shell 未支持的方法: " + method);
        }
      }
      if (t is QPluginSys) {
        if (method.Equals("GetDir", StringComparison.OrdinalIgnoreCase)) {
          int n = args.Length > 0 ? (int)Num(args[0]) : 0;
          return host.GetPluginDir(n);
        }
        throw new QError(line, "Plugin.Sys 未支持的方法: " + method + "（支持 GetDir）");
      }
      if (t is QPluginFile) {
        string m = method.ToUpperInvariant();
        switch (m) {
          case "READ":
            if (args.Length < 1) throw new QError(line, "Plugin.File.Read 缺少路径");
            return PluginFileRead(ToStr(args[0]), line);
          case "WRITE":
            if (args.Length < 2) throw new QError(line, "Plugin.File.Write 需要 路径, 文本");
            PluginFileWrite(ToStr(args[0]), ToStr(args[1]), line);
            return -1.0;
          case "APPEND":
            if (args.Length < 2) throw new QError(line, "Plugin.File.Append 需要 路径, 文本");
            PluginFileAppend(ToStr(args[0]), ToStr(args[1]), line);
            return -1.0;
          case "EXISTS":
            if (args.Length < 1) throw new QError(line, "Plugin.File.Exists 缺少路径");
            return BoolNum(PluginFileExists(ToStr(args[0]), line));
          case "DELETE":
            if (args.Length < 1) throw new QError(line, "Plugin.File.Delete 缺少路径");
            PluginFileDelete(ToStr(args[0]), line);
            return -1.0;
          case "MAKEDIR":
            if (args.Length < 1) throw new QError(line, "Plugin.File.MakeDir 缺少路径");
            PluginFileMakeDir(ToStr(args[0]), line);
            return -1.0;
          default:
            throw new QError(line, "Plugin.File 未支持的方法: " + method + "（支持 Read/Write/Append/Exists/Delete/MakeDir）");
        }
      }
      if (t is QPluginWindow) {
        string m = method.ToUpperInvariant();
        switch (m) {
          case "FIND": {
            string title = args.Length > 0 ? ToStr(args[0]) : "";
            return (double)QPluginWindowApi.Find(title).ToInt64();
          }
          case "EXISTS": case "ISWINDOW": {
            if (args.Length < 1) throw new QError(line, "Plugin.Window." + method + " 缺少窗口句柄");
            return BoolNum(QPluginWindowApi.Exists(ToHwnd(args[0], line)));
          }
          case "TITLE": {
            IntPtr h = args.Length > 0 ? ToHwnd(args[0], line) : IntPtr.Zero;
            return QPluginWindowApi.Title(h);
          }
          case "ACTIVATE": {
            if (args.Length < 1) throw new QError(line, "Plugin.Window.Activate 缺少窗口句柄");
            return BoolNum(QPluginWindowApi.Activate(ToHwnd(args[0], line)));
          }
          case "MOVE": {
            if (args.Length < 5) throw new QError(line, "Plugin.Window.Move 需要 句柄, x, y, 宽, 高");
            return BoolNum(QPluginWindowApi.Move(ToHwnd(args[0], line),
              (int)Math.Round(Num(args[1])), (int)Math.Round(Num(args[2])),
              (int)Math.Round(Num(args[3])), (int)Math.Round(Num(args[4]))));
          }
          case "CLOSE": {
            if (args.Length < 1) throw new QError(line, "Plugin.Window.Close 缺少窗口句柄");
            return BoolNum(QPluginWindowApi.Close(ToHwnd(args[0], line)));
          }
          default:
            throw new QError(line, "Plugin.Window 未支持的方法: " + method + "（支持 Find/Exists/Title/Activate/Move/Close）");
        }
      }
      if (t is QPluginWeb) {
        throw new QError(line, "旧版网页插件 Plugin.Web（WQM 浏览器）未移植，无法运行该网页宏脚本");
      }
      if (t is QGenericCom) {
        object raw = ((QGenericCom)t).Raw;
        if (raw == null) throw new QError(line, "COM 对象已释放");
        object[] cargs = ToComArgs(args);
        Exception methodErr = null;
        try {
          object r = raw.GetType().InvokeMember(method,
            BindingFlags.InvokeMethod | BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase,
            null, raw, cargs);
          return FromComValue(r);
        } catch (Exception ex) { methodErr = ex; }
        // 方法调用失败时回退为带参数属性读取（IDispatch 索引属性，如 dict.Item("a") / 集合索引属性）
        try {
          object r = raw.GetType().InvokeMember(method,
            BindingFlags.GetProperty | BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase,
            null, raw, cargs);
          return FromComValue(r);
        } catch (Exception propErr) {
          throw new QError(line, "COM 调用 " + method + " 失败: " + ComErrorText(methodErr) + "（按带参数属性读取也失败: " + ComErrorText(propErr) + "）");
        }
      }
      throw new QError(line, "对象不支持方法: " + method);
    }

    void SetVar(string name, object value) {
      if (_scopes.Count > 0) {
        LocalScope top = _scopes[_scopes.Count - 1];
        if (top.Declared.Contains(name)) { top.Values[name] = value; return; }
      }
      vars[name] = value;
    }

    object GetVarValue(string name) {
      if (_scopes.Count > 0) {
        LocalScope top = _scopes[_scopes.Count - 1];
        if (top.Declared.Contains(name)) {
          object lv;
          return top.Values.TryGetValue(name, out lv) ? lv : 0.0;
        }
      }
      object v;
      if (vars.TryGetValue(name, out v)) return v;
      switch (name.ToUpperInvariant()) {
        case "TIME": return DateTime.Now.ToString("HH:mm:ss");
        case "DATE": return DateTime.Now.ToString("yyyy-MM-dd");
        case "NOW": return DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
        case "VBCRLF": return "\r\n";
        case "VBCR": return "\r";
        case "VBLF": return "\n";
        case "VBTAB": return "\t";
        case "TRUE": return -1.0;
        case "FALSE": return 0.0;
        case "EMPTY": case "NULL": case "NOTHING": return "";
        case "PLUGIN": return new QPluginRoot();
      }
      throw new QError(curLine, "未定义的变量: " + name);
    }

    static bool TryNum(object v, out double d) {
      d = 0;
      if (v is double) { d = (double)v; return true; }
      if (v is string) return double.TryParse(((string)v).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out d);
      return false;
    }

    static double Num(object v) {
      double d;
      if (TryNum(v, out d)) return d;
      if (v == null) return 0;
      if (v is bool) return ((bool)v) ? -1 : 0;
      return 0;
    }

    public static string ToStr(object v) {
      if (v == null) return "";
      if (v is string) return (string)v;
      if (v is double) {
        double d = (double)v;
        if (Math.Abs(d - Math.Round(d)) < 1e-9 && Math.Abs(d) < 1e15) return ((long)Math.Round(d)).ToString(CultureInfo.InvariantCulture);
        return d.ToString("0.##########", CultureInfo.InvariantCulture);
      }
      if (v is bool) return ((bool)v) ? "-1" : "0";
      return v.ToString();
    }

    static bool Truthy(object v) {
      if (v == null) return false;
      if (v is double) return (double)v != 0;
      if (v is string) { string s = (string)v; return s.Length > 0 && s != "0" && !s.Equals("false", StringComparison.OrdinalIgnoreCase); }
      return true;
    }

    static bool QEquals(object a, object b) {
      double x, y;
      if (TryNum(a, out x) && TryNum(b, out y)) return x == y;
      return string.Equals(ToStr(a), ToStr(b), StringComparison.Ordinal);
    }

    static int QCompare(object a, object b) {
      double x, y;
      if (TryNum(a, out x) && TryNum(b, out y)) return x.CompareTo(y);
      return string.CompareOrdinal(ToStr(a), ToStr(b));
    }
  }
}
