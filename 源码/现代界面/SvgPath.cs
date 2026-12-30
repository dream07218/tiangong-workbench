using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace QmModern {
  /// <summary>
  /// 轻量 SVG path 解析器：把 Lucide 的原始 d 字符串（支持 M/L/H/V/C/S/Q/T/A/Z 及相对小写、
  /// 省略命令的隐式重复、紧凑数字与 arc flag）转换为 WPF Geometry。
  /// </summary>
  public static class SvgPath {
    public static Geometry Parse(string d) {
      PathGeometry geom = new PathGeometry();
      if (string.IsNullOrEmpty(d)) return geom;
      foreach (string part in d.Split('|')) {
        if (!string.IsNullOrEmpty(part.Trim())) ParseInto(geom, part);
      }
      return geom;
    }

    static void ParseInto(PathGeometry geom, string d) {
      PathFigure fig = null;
      double cx = 0, cy = 0, sx = 0, sy = 0;
      double lastCpx = 0, lastCpy = 0, lastQx = 0, lastQy = 0;
      char prev = '\0';
      char cmd = '\0';
      int i = 0, n = d.Length;

      while (true) {
        SkipSep(d, ref i);
        if (i >= n) break;
        char ch = d[i];
        if (IsCommand(ch)) { cmd = ch; i++; }
        else if (cmd == '\0') break;

        char up = char.ToUpperInvariant(cmd);
        bool rel = char.IsLower(cmd);
        int before = i;
        double x1, y1, x2, y2, x, y;

        switch (up) {
          case 'M': {
            if (!ReadPair(d, ref i, out x1, out y1)) return;
            if (rel) { x1 += cx; y1 += cy; }
            cx = x1; cy = y1; sx = cx; sy = cy;
            fig = new PathFigure();
            fig.StartPoint = new Point(cx, cy);
            fig.IsFilled = false;
            geom.Figures.Add(fig);
            prev = 'M';
            cmd = rel ? 'l' : 'L'; // 后续隐式重复为 lineto
            break;
          }
          case 'L': {
            if (!ReadPair(d, ref i, out x1, out y1)) return;
            if (rel) { x1 += cx; y1 += cy; }
            EnsureFig(geom, ref fig, cx, cy);
            fig.Segments.Add(new LineSegment(new Point(x1, y1), true));
            cx = x1; cy = y1; prev = 'L';
            break;
          }
          case 'H': {
            if (!ReadNumber(d, ref i, out x1)) return;
            if (rel) x1 += cx;
            EnsureFig(geom, ref fig, cx, cy);
            fig.Segments.Add(new LineSegment(new Point(x1, cy), true));
            cx = x1; prev = 'L';
            break;
          }
          case 'V': {
            if (!ReadNumber(d, ref i, out y1)) return;
            if (rel) y1 += cy;
            EnsureFig(geom, ref fig, cx, cy);
            fig.Segments.Add(new LineSegment(new Point(cx, y1), true));
            cy = y1; prev = 'L';
            break;
          }
          case 'C': {
            if (!ReadNumber(d, ref i, out x1) || !ReadNumber(d, ref i, out y1) ||
                !ReadNumber(d, ref i, out x2) || !ReadNumber(d, ref i, out y2) ||
                !ReadPair(d, ref i, out x, out y)) return;
            if (rel) { x1 += cx; y1 += cy; x2 += cx; y2 += cy; x += cx; y += cy; }
            EnsureFig(geom, ref fig, cx, cy);
            fig.Segments.Add(new BezierSegment(new Point(x1, y1), new Point(x2, y2), new Point(x, y), true));
            lastCpx = x2; lastCpy = y2; cx = x; cy = y; prev = 'C';
            break;
          }
          case 'S': {
            if (!ReadNumber(d, ref i, out x2) || !ReadNumber(d, ref i, out y2) ||
                !ReadPair(d, ref i, out x, out y)) return;
            x1 = (prev == 'C' || prev == 'S') ? 2 * cx - lastCpx : cx;
            y1 = (prev == 'C' || prev == 'S') ? 2 * cy - lastCpy : cy;
            if (rel) { x2 += cx; y2 += cy; x += cx; y += cy; }
            EnsureFig(geom, ref fig, cx, cy);
            fig.Segments.Add(new BezierSegment(new Point(x1, y1), new Point(x2, y2), new Point(x, y), true));
            lastCpx = x2; lastCpy = y2; cx = x; cy = y; prev = 'S';
            break;
          }
          case 'Q': {
            if (!ReadNumber(d, ref i, out x1) || !ReadNumber(d, ref i, out y1) ||
                !ReadPair(d, ref i, out x, out y)) return;
            if (rel) { x1 += cx; y1 += cy; x += cx; y += cy; }
            EnsureFig(geom, ref fig, cx, cy);
            fig.Segments.Add(new QuadraticBezierSegment(new Point(x1, y1), new Point(x, y), true));
            lastQx = x1; lastQy = y1; cx = x; cy = y; prev = 'Q';
            break;
          }
          case 'T': {
            if (!ReadPair(d, ref i, out x, out y)) return;
            x1 = (prev == 'Q' || prev == 'T') ? 2 * cx - lastQx : cx;
            y1 = (prev == 'Q' || prev == 'T') ? 2 * cy - lastQy : cy;
            if (rel) { x += cx; y += cy; }
            EnsureFig(geom, ref fig, cx, cy);
            fig.Segments.Add(new QuadraticBezierSegment(new Point(x1, y1), new Point(x, y), true));
            lastQx = x1; lastQy = y1; cx = x; cy = y; prev = 'T';
            break;
          }
          case 'A': {
            double rx, ry, rot, ex, ey; bool large, sweep;
            if (!ReadNumber(d, ref i, out rx) || !ReadNumber(d, ref i, out ry) ||
                !ReadNumber(d, ref i, out rot) || !ReadFlag(d, ref i, out large) ||
                !ReadFlag(d, ref i, out sweep) || !ReadPair(d, ref i, out ex, out ey)) return;
            rx = Math.Abs(rx); ry = Math.Abs(ry);
            if (rel) { ex += cx; ey += cy; }
            EnsureFig(geom, ref fig, cx, cy);
            if (ex != cx || ey != cy) {
              if (rx < 1e-6 || ry < 1e-6) {
                fig.Segments.Add(new LineSegment(new Point(ex, ey), true));
              } else {
                ArcSegment arc = new ArcSegment();
                arc.Point = new Point(ex, ey);
                arc.Size = new Size(rx, ry);
                arc.RotationAngle = rot;
                arc.IsLargeArc = large;
                arc.SweepDirection = sweep ? SweepDirection.Clockwise : SweepDirection.Counterclockwise;
                arc.IsStroked = true;
                fig.Segments.Add(arc);
              }
            }
            cx = ex; cy = ey; prev = 'A';
            break;
          }
          case 'Z': {
            if (fig != null) { fig.IsClosed = true; fig = null; }
            cx = sx; cy = sy; prev = 'Z'; cmd = '\0';
            break;
          }
          default:
            return;
        }
        if (i <= before) break;
      }
      return;
    }

    static void EnsureFig(PathGeometry geom, ref PathFigure fig, double cx, double cy) {
      if (fig != null) return;
      fig = new PathFigure();
      fig.StartPoint = new Point(cx, cy);
      fig.IsFilled = false;
      geom.Figures.Add(fig);
    }

    static bool IsCommand(char c) {
      return (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z');
    }

    static void SkipSep(string s, ref int i) {
      while (i < s.Length) {
        char c = s[i];
        if (c == ' ' || c == '\t' || c == '\r' || c == '\n' || c == ',') i++;
        else break;
      }
    }

    static bool ReadNumber(string s, ref int i, out double value) {
      value = 0;
      SkipSep(s, ref i);
      int n = s.Length;
      if (i >= n) return false;
      int start = i;
      if (s[i] == '+' || s[i] == '-') i++;
      bool digits = false;
      while (i < n && s[i] >= '0' && s[i] <= '9') { i++; digits = true; }
      if (i < n && s[i] == '.') {
        i++;
        while (i < n && s[i] >= '0' && s[i] <= '9') { i++; digits = true; }
      }
      if (!digits) { i = start; return false; }
      if (i < n && (s[i] == 'e' || s[i] == 'E')) {
        int save = i;
        i++;
        if (i < n && (s[i] == '+' || s[i] == '-')) i++;
        bool expDigits = false;
        while (i < n && s[i] >= '0' && s[i] <= '9') { i++; expDigits = true; }
        if (!expDigits) i = save;
      }
      string token = s.Substring(start, i - start);
      if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) { i = start; return false; }
      return true;
    }

    static bool ReadFlag(string s, ref int i, out bool flag) {
      flag = false;
      SkipSep(s, ref i);
      if (i < s.Length && (s[i] == '0' || s[i] == '1')) {
        flag = s[i] == '1';
        i++;
        return true;
      }
      return false;
    }

    static bool ReadPair(string s, ref int i, out double a, out double b) {
      int save = i;
      if (!ReadNumber(s, ref i, out a)) { i = save; b = 0; return false; }
      if (!ReadNumber(s, ref i, out b)) { i = save; return false; }
      return true;
    }
  }
}