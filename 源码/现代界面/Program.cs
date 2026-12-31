using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace QmModern {
  public class Program {
    [STAThread]
    public static void Main(string[] args) {
      if (args.Length >= 2 && args[0] == "--mkico") { IconMaker.Make(args[1]); return; }
      if (args.Length >= 2 && args[0] == "--shot") { Shot(args[1]); return; }
      if (args.Length >= 2 && args[0] == "--compile") {
        string outFile = args.Length >= 3 ? args[2] : Path.GetTempPath() + "qm_compile.txt";
        try {
          QScriptDoc doc = QScriptDoc.Load(args[1]);
          new QInterpreter(doc, new MockScriptHost());
          File.WriteAllText(outFile, "OK " + doc.CodeLines.Count);
        } catch (QError qe) { File.WriteAllText(outFile, "ERR line " + qe.Line + ": " + qe.Message); }
        catch (Exception ex) { File.WriteAllText(outFile, "ERR " + ex); }
        return;
      }
      if (args.Length >= 2 && args[0] == "--selftest") {
        string sd = args.Length >= 3 ? args[2] : Path.Combine(MainWindow.BaseDir, "脚本库");
        int code = 1;
        try { code = SelfTest.Run(args[1], sd); }
        catch (Exception ex) { try { File.WriteAllText(args[1], "自测崩溃: " + ex); } catch { } }
        Environment.Exit(code);
        return;
      }
      bool elevatedArg = Array.IndexOf(args, "--elevated") >= 0;
      bool created = false;
      Mutex mtx = null;
      int attempts = elevatedArg ? 40 : 1;
      for (int i = 0; i < attempts; i++) {
        try {
          mtx = new Mutex(true, "TianGongWorkbench_SingleInstance", out created);
        } catch (Exception ex) {
          Log("Mutex create err: " + ex.Message);
          mtx = null; created = false;
          break;
        }
        if (created) break;
        mtx.Dispose(); mtx = null;
        if (i + 1 < attempts) Thread.Sleep(250); // 提权重启时等待旧实例退出并释放单实例锁
      }
      if (!created) {
        if (!elevatedArg) {
          // 已有实例在运行：通知它把主窗口带到前台，而不是再开一个窗口
          SignalExistingInstance();
        } else {
          try { MessageBox.Show("未能获取单实例锁：已有一个天工工作台实例正在运行（旧窗口可能尚未退出）。\r\n请关闭旧窗口后再试。", "天工工作台", MessageBoxButton.OK, MessageBoxImage.Warning); } catch { }
        }
        return;
      }

      EventWaitHandle activateEvent = null;
      try { activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "TianGongWorkbench_Activate"); } catch (Exception ex) { Log("Activate event err: " + ex.Message); }

      AppDomain.CurrentDomain.UnhandledException += delegate (object s, UnhandledExceptionEventArgs e) { Log("Unhandled: " + e.ExceptionObject); };
      Application app = new Application();
      app.ShutdownMode = ShutdownMode.OnMainWindowClose;
      int dispatcherErrors = 0;
      app.DispatcherUnhandledException += delegate (object s, DispatcherUnhandledExceptionEventArgs e) {
        Log("DispatcherUnhandled: " + e.Exception);
        // 记录并提示前几次异常，避免完全静默；不无限弹框，也不让程序直接崩溃
        if (dispatcherErrors < 3) {
          dispatcherErrors++;
          try {
            MessageBox.Show("程序遇到未处理的错误，已写入日志：\r\n" + e.Exception.Message + "\r\n\r\n日志位置：" + LogPath, "天工工作台", MessageBoxButton.OK, MessageBoxImage.Error);
          } catch { }
        }
        e.Handled = true;
      };
      Theme.Init();
      MainWindow win = new MainWindow();
      app.MainWindow = win;
      win.Show();
      if (activateEvent != null) {
        Thread listener = new Thread(delegate () {
          try {
            while (true) {
              activateEvent.WaitOne();
              try { app.Dispatcher.BeginInvoke(new Action(delegate { win.ActivateExistingInstance(); })); } catch { }
            }
          } catch { }
        });
        listener.IsBackground = true; listener.Name = "instance-activate"; listener.Start();
      }
      Log("app run");
      app.Run();
      GC.KeepAlive(mtx);
      GC.KeepAlive(activateEvent);
    }

    /// <summary>唤醒已运行实例（等它创建好命名事件后再发信号，最多重试约 1.5 秒）。</summary>
    static void SignalExistingInstance() {
      for (int i = 0; i < 15; i++) {
        try {
          using (EventWaitHandle ev = EventWaitHandle.OpenExisting("TianGongWorkbench_Activate")) {
            ev.Set();
            return;
          }
        } catch (WaitHandleCannotBeOpenedException) {
          Thread.Sleep(100);
        } catch { return; }
      }
    }

    static readonly object LogLock = new object();
    public static string LogPath {
      get {
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TianGong", "logs", "app.log");
      }
    }
    public static void Log(string msg) {
      try {
        lock (LogLock) {
          string path = LogPath;
          string dir = Path.GetDirectoryName(path);
          if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
          FileInfo fi = new FileInfo(path);
          if (fi.Exists && fi.Length > 256 * 1024) {
            string old = path + ".1";
            try { if (File.Exists(old)) File.Delete(old); File.Move(path, old); } catch { }
          }
          if (msg != null && msg.Length > 1200) msg = msg.Substring(0, 1200) + "…";
          File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " " + msg + "\r\n");
        }
      } catch { }
    }

    static void Shot(string dir) {
      Directory.CreateDirectory(dir);
      try {
        Application app = new Application();
        Config.SuppressLoad = true; Config.SuppressSave = true; Config.ResetAllForShot();
        Theme.Init();
        MainWindow win = new MainWindow();
        ShotPage(win, "tools", true, 1240, 790, Path.Combine(dir, "shot_dark_tools.png"));
        ShotPage(win, "tools", true, 1240, 1400, Path.Combine(dir, "shot_dark_tools_tall.png"));
        ShotPage(win, "library", true, 1240, 790, Path.Combine(dir, "shot_dark_library.png"));
        ShotPage(win, "settings", true, 1240, 790, Path.Combine(dir, "shot_dark_settings.png"));
        ShotPage(win, "appearance", true, 1240, 790, Path.Combine(dir, "shot_dark_appearance.png"));
        ShotPage(win, "tools", false, 1240, 790, Path.Combine(dir, "shot_light_tools.png"));
        ShotPage(win, "library", false, 1240, 790, Path.Combine(dir, "shot_light_library.png"));
        ShotPage(win, "appearance", false, 1240, 790, Path.Combine(dir, "shot_light_appearance.png"));

        // 界面定制的自定义外观样例（靛蓝 + 方格底纹 + 自定义品牌 + 236px 侧栏）
        try {
          Config.ThemeName = "dark"; Config.AccentHex = "#4F8EF7"; Config.Pattern = "grid";
          Config.BrandName = "星河工坊"; Config.BrandMeta = "XINGHE / AUTOMATION 2026"; Config.SideWidth = 236;
          win.ApplyAppearance(false);
          ShotPage(win, "appearance", true, 1240, 790, Path.Combine(dir, "shot_dark_appearance_custom.png"));
          ShotPage(win, "tools", true, 1240, 790, Path.Combine(dir, "shot_dark_tools_custom.png"));
        } catch (Exception ex) { File.WriteAllText(Path.Combine(dir, "shot_custom_err.txt"), ex.ToString()); }
        finally {
          Config.ResetAllForShot();
          win.ApplyAppearance(false);
        }
        // 编辑页（深色 / 浅色）
        try {
          win.PrepareEditorShot(Path.Combine(MainWindow.BaseDir, "脚本库", "连点器Pro.Q"));
          ShotPage(win, "editor", true, 1240, 790, Path.Combine(dir, "shot_dark_editor.png"));
          ShotPage(win, "editor", false, 1240, 790, Path.Combine(dir, "shot_light_editor.png"));
        } catch (Exception ex) { File.WriteAllText(Path.Combine(dir, "shot_editor_err.txt"), ex.ToString()); }
        // 运行态（连点器运行中 + 番茄钟专注中）
        Engine.ActiveId = "clicker"; Engine.Phase = "running"; Engine.RunDesc = "左键 · 每 50 ms";
        ShotPage(win, "tools", true, 1240, 790, Path.Combine(dir, "shot_dark_active.png"));
        Engine.ActiveId = "pomodoro"; Engine.Phase = "work"; Engine.RunDesc = "";
        Engine.SetDeadlineForShot(44 * 60 + 37);
        ShotPage(win, "tools", true, 1240, 790, Path.Combine(dir, "shot_dark_pomo.png"));
        Engine.ActiveId = null; Engine.Phase = ""; Engine.RunDesc = "";
        // 提醒卡片单独渲染
        try {
          NoticeWindow nw = new NoticeWindow("该休息一下了", "你已连续专注 45 分钟。\r\n起身活动、远眺 5 分钟吧。", Theme.ToolAccent[4], 20);
          FrameworkElement card = (FrameworkElement)nw.Content;
          card.Measure(new Size(470, double.PositiveInfinity));
          Size csz = card.DesiredSize;
          card.Arrange(new Rect(0, 0, csz.Width, csz.Height)); card.UpdateLayout();
          RenderTargetBitmap crtb = new RenderTargetBitmap((int)Math.Ceiling(csz.Width), (int)Math.Ceiling(csz.Height), 96, 96, PixelFormats.Pbgra32);
          crtb.Render(card);
          PngBitmapEncoder cenc = new PngBitmapEncoder(); cenc.Frames.Add(BitmapFrame.Create(crtb));
          using (FileStream cfs = File.Create(Path.Combine(dir, "shot_notice.png"))) cenc.Save(cfs);
        } catch (Exception ex) { File.WriteAllText(Path.Combine(dir, "shot_notice_err.txt"), ex.ToString()); }
        ShotPage(win, "tools", true, 1240, 790, Path.Combine(dir, "shot_dark_tools.png"));
        // HUD 单独渲染
        try {
          Engine.ActiveId = "clicker"; Engine.Phase = "running"; Engine.RunDesc = "左键 · 每 50 ms";
          HudWindow hud = new HudWindow();
          FrameworkElement pill = hud.ComposeForShot();
          pill.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
          Size sz = pill.DesiredSize;
          pill.Arrange(new Rect(0, 0, sz.Width, sz.Height)); pill.UpdateLayout();
          int w = (int)Math.Ceiling(sz.Width), h = (int)Math.Ceiling(sz.Height);
          RenderTargetBitmap rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
          rtb.Render(pill);
          PngBitmapEncoder enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(rtb));
          using (FileStream fs = File.Create(Path.Combine(dir, "shot_hud.png"))) enc.Save(fs);
          Engine.ActiveId = null; Engine.Phase = ""; Engine.RunDesc = "";
        } catch (Exception ex) {
          File.WriteAllText(Path.Combine(dir, "shot_hud_err.txt"), ex.ToString());
        }
        // 屏幕标尺单独渲染
        try {
          RulerWindow rw = new RulerWindow(delegate { return false; });
          rw.SetMeasurementForShot(100, 120, 740, 600, 1240, 790);
          FrameworkElement rc = (FrameworkElement)rw.Content;
          rc.Width = 1240; rc.Height = 790;
          rc.Measure(new Size(1240, 790));
          rc.Arrange(new Rect(0, 0, 1240, 790)); rc.UpdateLayout();
          RenderTargetBitmap rrtb = new RenderTargetBitmap(1240, 790, 96, 96, PixelFormats.Pbgra32);
          rrtb.Render(rc);
          PngBitmapEncoder renc = new PngBitmapEncoder(); renc.Frames.Add(BitmapFrame.Create(rrtb));
          using (FileStream rfs = File.Create(Path.Combine(dir, "shot_ruler.png"))) renc.Save(rfs);
          rw.Close();
        } catch (Exception ex) {
          File.WriteAllText(Path.Combine(dir, "shot_ruler_err.txt"), ex.ToString());
        }
        app.Shutdown();
      } catch (Exception ex) {
        File.WriteAllText(Path.Combine(dir, "err.txt"), ex.ToString());
      }
    }

    static void ShotPage(MainWindow win, string page, bool dark, int w, int h, string file) {
      win.PrepareShot(page, dark);
      Grid root = win.Root;
      root.Width = w; root.Height = h;
      root.Measure(new Size(w, h));
      root.Arrange(new Rect(0, 0, w, h));
      root.UpdateLayout();
      RenderTargetBitmap rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
      rtb.Render(root);
      PngBitmapEncoder enc = new PngBitmapEncoder();
      enc.Frames.Add(BitmapFrame.Create(rtb));
      using (FileStream fs = File.Create(file)) enc.Save(fs);
    }
  }

  public static class IconMaker {
    public static void Make(string path) {
      int[] sizes = new int[] { 16, 24, 32, 48, 64, 128, 256 };
      List<byte[]> blobs = new List<byte[]>();
      foreach (int s in sizes) blobs.Add(RenderPng(s));
      using (FileStream fs = File.Create(path)) {
        BinaryWriter bw = new BinaryWriter(fs);
        bw.Write((short)0); bw.Write((short)1); bw.Write((short)sizes.Length);
        int offset = 6 + 16 * sizes.Length;
        for (int i = 0; i < sizes.Length; i++) {
          int s = sizes[i];
          bw.Write((byte)(s >= 256 ? 0 : s)); bw.Write((byte)(s >= 256 ? 0 : s));
          bw.Write((byte)0); bw.Write((byte)0);
          bw.Write((short)1); bw.Write((short)32);
          bw.Write((int)blobs[i].Length); bw.Write((int)offset);
          offset += blobs[i].Length;
        }
        foreach (byte[] b in blobs) bw.Write(b);
      }
    }

    static byte[] RenderPng(int s) {
      DrawingVisual dv = new DrawingVisual();
      using (DrawingContext dc = dv.RenderOpen()) {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, s, s));
        double pad = s * 0.045;
        Rect r = new Rect(pad, pad, s - 2 * pad, s - 2 * pad);
        double rad = s * 0.23;
        LinearGradientBrush bg = new LinearGradientBrush();
        bg.StartPoint = new Point(0, 0); bg.EndPoint = new Point(1, 1);
        bg.GradientStops.Add(new GradientStop(Color.FromRgb(0xFB, 0xDE, 0x9C), 0.0));
        bg.GradientStops.Add(new GradientStop(Color.FromRgb(0xE7, 0xB7, 0x5C), 0.52));
        bg.GradientStops.Add(new GradientStop(Color.FromRgb(0xB2, 0x7C, 0x30), 1.0));
        dc.DrawRoundedRectangle(bg, null, r, rad, rad);
        // 内描边：给金印一圈细墨边，小尺寸下也更清晰
        Pen rim = new Pen(new SolidColorBrush(Color.FromArgb(0x55, 0x15, 0x10, 0x09)), Math.Max(1.0, s * 0.02));
        double inset = s * 0.095;
        dc.DrawRoundedRectangle(null, rim, new Rect(inset, inset, s - 2 * inset, s - 2 * inset), rad * 0.72, rad * 0.72);
        Geometry glyph = LucideIcons.Build("drafting-compass").Clone();
        double f = s * 0.60 / 24.0;
        TransformGroup tg = new TransformGroup();
        tg.Children.Add(new ScaleTransform(f, f));
        tg.Children.Add(new TranslateTransform(s / 2 - 12 * f, s / 2 - 12 * f));
        glyph.Transform = tg;
        Pen ink = new Pen(new SolidColorBrush(Color.FromRgb(0x16, 0x11, 0x09)), Math.Max(1.25, s * 0.060));
        ink.StartLineCap = PenLineCap.Round; ink.EndLineCap = PenLineCap.Round; ink.LineJoin = PenLineJoin.Round;
        dc.DrawGeometry(null, ink, glyph);
      }
      RenderTargetBitmap rtb = new RenderTargetBitmap(s, s, 96, 96, PixelFormats.Pbgra32);
      rtb.Render(dv);
      PngBitmapEncoder enc = new PngBitmapEncoder();
      enc.Frames.Add(BitmapFrame.Create(rtb));
      using (MemoryStream ms = new MemoryStream()) { enc.Save(ms); return ms.ToArray(); }
    }
  }
}