using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace QmModern {
  public class UpdateInfo {
    public string Tag = "";
    public string HtmlUrl = "";
    public string Body = "";
    public string CurrentVersion = "";
    public bool IsNewer;
    public string Error = "";
  }

  public static class UpdateChecker {
    public const string LatestApi = "https://api.github.com/repos/dream07218/tiangong-workbench/releases/latest";
    public const string ReleasesUrl = "https://github.com/dream07218/tiangong-workbench/releases";
    public const string ReleaseUrlPrefix = "https://github.com/dream07218/tiangong-workbench/releases/";
    public static readonly TimeSpan AutoCheckInterval = TimeSpan.FromHours(24);

    static string AutoCheckStampPath {
      get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TianGong", "last_update_check.txt"); }
    }

    public static bool ShouldAutoCheck() {
      try {
        string p = AutoCheckStampPath;
        if (!File.Exists(p)) return true;
        long ticks;
        if (!long.TryParse(File.ReadAllText(p).Trim(), out ticks)) return true;
        return IsAutoCheckDue(ticks, DateTime.UtcNow);
      } catch { return true; }
    }

    /// <summary>上次成功检查时间戳是否已过期；未来时间戳（时钟回拨/损坏）视为无效，立即允许检查。</summary>
    public static bool IsAutoCheckDue(long lastUtcTicks, DateTime nowUtc) {
      if (lastUtcTicks <= 0) return true;
      DateTime last;
      try { last = new DateTime(lastUtcTicks, DateTimeKind.Utc); } catch { return true; }
      if (last > nowUtc.AddMinutes(5)) return true;
      return nowUtc - last >= AutoCheckInterval;
    }

    public static void MarkAutoCheck() {
      try {
        string p = AutoCheckStampPath;
        Directory.CreateDirectory(Path.GetDirectoryName(p));
        File.WriteAllText(p, DateTime.UtcNow.Ticks.ToString());
      } catch { }
    }

    public static bool IsAllowedReleaseUrl(string url) {
      return !string.IsNullOrEmpty(url) && url.StartsWith(ReleaseUrlPrefix, StringComparison.OrdinalIgnoreCase);
    }

    public static string CurrentVersion {
      get {
        Version v = Assembly.GetExecutingAssembly().GetName().Version;
        return v == null ? "0.0.0" : (v.Major + "." + v.Minor + "." + v.Build);
      }
    }

    public static bool IsNewer(string latestTag, string currentVersion) {
      try {
        string a = (latestTag ?? "").Trim().TrimStart('v', 'V');
        string b = (currentVersion ?? "").Trim().TrimStart('v', 'V');
        Version va, vb;
        if (!Version.TryParse(a, out va) || !Version.TryParse(b, out vb)) return false;
        return va > vb;
      } catch { return false; }
    }

    public static UpdateInfo ParseRelease(string json, string currentVersion) {
      UpdateInfo info = new UpdateInfo();
      info.CurrentVersion = currentVersion ?? CurrentVersion;
      info.HtmlUrl = ReleasesUrl;
      try {
        JavaScriptSerializer js = new JavaScriptSerializer();
        Dictionary<string, object> d = js.Deserialize<Dictionary<string, object>>(json);
        if (d != null) {
          object o;
          if (d.TryGetValue("tag_name", out o) && o != null) info.Tag = o.ToString();
          if (d.TryGetValue("html_url", out o) && o != null) {
            string u = o.ToString();
            // 只接受本项目 GitHub Releases 页面，拒绝 API 被篡改时指向任意外部地址
            if (IsAllowedReleaseUrl(u)) info.HtmlUrl = u;
          }
          if (d.TryGetValue("body", out o) && o != null) info.Body = o.ToString();
        }
        info.IsNewer = IsNewer(info.Tag, info.CurrentVersion);
      } catch (Exception ex) {
        info.Error = "返回内容无法解析：" + ex.Message;
      }
      return info;
    }

    public static void CheckAsync(Action<UpdateInfo> done) {
      ThreadPool.QueueUserWorkItem(delegate {
        UpdateInfo info = new UpdateInfo();
        info.CurrentVersion = CurrentVersion;
        info.HtmlUrl = ReleasesUrl;
        try {
          try { ServicePointManager.SecurityProtocol = ServicePointManager.SecurityProtocol | SecurityProtocolType.Tls12; } catch { }
          HttpWebRequest req = (HttpWebRequest)WebRequest.Create(LatestApi);
          req.Method = "GET";
          req.UserAgent = "TianGongWorkbench/" + CurrentVersion;
          req.Accept = "application/vnd.github+json";
          req.Timeout = 8000;
          req.ReadWriteTimeout = 8000;
          req.AllowAutoRedirect = true;
          using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
          using (Stream s = resp.GetResponseStream())
          using (StreamReader sr = new StreamReader(s, Encoding.UTF8))
          {
            info = ParseRelease(sr.ReadToEnd(), CurrentVersion);
          }
        } catch (WebException wex) {
          HttpWebResponse wr = wex.Response as HttpWebResponse;
          if (wr != null && (int)wr.StatusCode == 404) info.Error = "尚未发布可检查的正式版本。";
          else info.Error = "无法连接 GitHub（" + wex.Status + "），请检查网络后重试。";
        } catch (Exception ex) {
          info.Error = "检查更新失败：" + ex.Message;
        }
        try { if (done != null) done(info); } catch { }
      });
    }
  }

  public static class PlatformServices {
    public static bool IsAdministrator() {
      try {
        using (WindowsIdentity id = WindowsIdentity.GetCurrent()) {
          WindowsPrincipal p = new WindowsPrincipal(id);
          return p.IsInRole(WindowsBuiltInRole.Administrator);
        }
      } catch { return false; }
    }

    public static bool TryRelaunchElevated() {
      try {
        ProcessStartInfo psi = new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "--elevated");
        psi.UseShellExecute = true;
        psi.WorkingDirectory = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
        psi.Verb = "runas";
        using (Process p = Process.Start(psi)) { return true; }
      } catch { return false; }
    }

    public static void OpenUrl(string url) {
      try {
        if (string.IsNullOrEmpty(url)) return;
        using (Process p = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })) { }
      } catch { }
    }
  }
}
