using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

#if UNINSTALLER_BUILD
[assembly: AssemblyTitle("天工工作台 卸载程序")]
[assembly: AssemblyDescription("天工工作台 v4.1.9 卸载程序")]
#else
[assembly: AssemblyTitle("天工工作台 安装程序")]
[assembly: AssemblyDescription("天工工作台 v4.1.9 安装程序")]
#endif
[assembly: AssemblyCompany("天工工作台项目组")]
[assembly: AssemblyProduct("天工工作台")]
[assembly: AssemblyCopyright("Copyright © 2026 天工工作台项目组")]
[assembly: ComVisible(false)]
[assembly: AssemblyVersion("4.1.9.0")]
[assembly: AssemblyFileVersion("4.1.9.0")]
[assembly: AssemblyInformationalVersion("4.1.9")]

namespace TianGongSetup
{
  // 非交互会话（如 CI runner）里 WScript.Shell 创建快捷方式可能失败，用原生 ShellLink COM 兜底。
  [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
  class ShellLink { }

  [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
  interface IShellLinkW
  {
    void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, IntPtr pfd, uint fFlags);
    void GetIDList(out IntPtr ppidl);
    void SetIDList(IntPtr pidl);
    void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);
    void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
    void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);
    void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
    void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);
    void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
    void GetHotkey(out short pwHotkey);
    void SetHotkey(short wHotkey);
    void GetShowCmd(out int piShowCmd);
    void SetShowCmd(int iShowCmd);
    void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cchIconPath, out int piIcon);
    void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
    void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
    void Resolve(IntPtr hwnd, uint fFlags);
    void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
  }

  [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("0000010b-0000-0000-C000-000000000046")]
  interface IPersistFile
  {
    void GetClassID(out Guid pClassID);
    [PreserveSig] int IsDirty();
    void Load([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, uint dwMode);
    void Save([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, [MarshalAs(UnmanagedType.Bool)] bool fRemember);
    void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string pszFileName);
    void GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string ppszFileName);
  }

  static class Program
  {
    public const string AppName = "天工工作台";
    public const string AppVersion = "4.1.9";
    public const string AppExe = "天工工作台.exe";
    public const string Publisher = "天工工作台项目组";
    public const string ProjectUrl = "https://github.com/dream07218/tiangong-workbench";
    public const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\TianGongWorkbench";
    const string SandboxUninstallKey = @"Software\TianGongWorkbenchTest\Uninstall";
    // 仅 DEV_TOOLS 测试构建启用：设置 TIANGONG_TEST_ROOT 后，注册表、服务目录、快捷方式和日志全部重定向到沙盒。
    // 正式发布的安装包不包含该分支，环境变量无法改变生产安装行为。
    public static string SandboxRoot()
    {
#if DEV_TOOLS
      try
      {
        string t = Environment.GetEnvironmentVariable("TIANGONG_TEST_ROOT");
        if (string.IsNullOrWhiteSpace(t)) return null;
        return Path.GetFullPath(t.Trim()).TrimEnd('\\');
      }
      catch { return null; }
#else
      return null;
#endif
    }
    public static bool InSandbox { get { return SandboxRoot() != null; } }
    static string EffectiveUninstallKey() { return InSandbox ? SandboxUninstallKey : UninstallKey; }
    public const string ManifestName = ".tiangong-manifest.tsv";
    public const string ManifestHeader = "TIANGONG_MANIFEST_V1";
    public const string ShortcutBackupSuffix = ".tiangong-backup";
    const string JournalFileName = "pending-install.txt";
    const string ResourceName = "payload.zip";
    const string UninstallerResource = "uninstaller.bin";
    const string LegacyBaselineResource = "legacy-script-hashes.tsv";
    static string SelfPath = Assembly.GetExecutingAssembly().Location;
    public static bool AllUsersMode = false;

    // 安装/卸载单实例锁：同一会话内只允许一个安装或卸载流程运行，避免 %TEMP% 日志/恢复日志互相覆盖导致回滚错乱。
    static Mutex _singleInstanceMutex;
    static bool _singleInstanceHeld;
    static readonly object _singleInstanceGate = new object();

    static string SingleInstanceSuffix()
    {
#if DEV_TOOLS
      string sb = SandboxRoot();
      if (!string.IsNullOrEmpty(sb))
      {
        uint h = 2166136261;
        string low = sb.ToLowerInvariant();
        for (int i = 0; i < low.Length; i++) { h ^= low[i]; h *= 16777619; }
        return "-dev-" + h.ToString("x8");
      }
#endif
      return "";
    }

    static string SingleInstanceMutexName()
    {
      // 全用户安装/卸载经 UAC 提权运行，用 Global\ 让同一台机器上的所有登录会话共用一把锁；
      // 普通权限下仍用 Local\（非管理员全用户安装会在 Install 中直接被拒绝，不在此处触发全局命名空间权限错误）。
      string scope = (AllUsersMode && IsAdministrator()) ? "Global\\" : "Local\\";
      return scope + "TianGongSetupMutex-v1" + SingleInstanceSuffix();
    }

    static bool TryAcquireSingleInstance(out string error)
    {
      lock (_singleInstanceGate)
      {
        if (_singleInstanceHeld) { error = null; return true; }
        try
        {
          Mutex m = new Mutex(false, SingleInstanceMutexName());
          bool acquired;
          try { acquired = m.WaitOne(0, false); }
          catch (AbandonedMutexException) { acquired = true; }
          if (!acquired)
          {
            try { m.Dispose(); } catch { }
            error = "另一个安装或卸载程序正在运行，请先关闭后再试。";
            return false;
          }
          _singleInstanceMutex = m;
          _singleInstanceHeld = true;
          error = null;
          return true;
        }
        catch (Exception ex)
        {
          error = "无法获取安装程序运行锁：" + ex.Message;
          return false;
        }
      }
    }

    static void EnsureSingleInstance()
    {
      string err;
      if (!TryAcquireSingleInstance(out err)) throw new InvalidOperationException(err);
    }
    // 安装日志改放到应用数据目录（而非 %TEMP%），避免临时目录长期残留本机路径
    public static string LogPath
    {
      get
      {
        string sb = SandboxRoot();
        if (sb != null) return Path.Combine(sb, "logs", "setup.log");
        string root = Environment.GetFolderPath(AllUsersMode ? Environment.SpecialFolder.CommonApplicationData : Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(root, "TianGong", "logs", "setup.log");
      }
    }

    public static void Log(string message)
    {
      try
      {
        if (message != null && message.Length > 1200) message = message.Substring(0, 1200) + "…";
        string dir = Path.GetDirectoryName(LogPath);
        if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
        // 日志轮转：超过 256 KB 时只保留一份 .old，避免长期累积本机路径信息
        FileInfo fi = new FileInfo(LogPath);
        if (fi.Exists && fi.Length > 256 * 1024)
        {
          try
          {
            string old = LogPath + ".old";
            if (File.Exists(old)) File.Delete(old);
            File.Move(LogPath, old);
          }
          catch { }
        }
        File.AppendAllText(LogPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + (message ?? "") + Environment.NewLine, Encoding.UTF8);
      }
      catch { }
    }

    static bool IsAdministrator()
    {
#if DEV_TOOLS
      if (Environment.GetEnvironmentVariable("TIANGONG_TEST_FORCE_NONADMIN") == "1") return false;
#endif
      try
      {
        System.Security.Principal.WindowsIdentity id = System.Security.Principal.WindowsIdentity.GetCurrent();
        System.Security.Principal.WindowsPrincipal p = new System.Security.Principal.WindowsPrincipal(id);
        return p.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
      }
      catch { return false; }
    }

    static RegistryKey UninstallRegistryRoot()
    {
      return AllUsersMode ? Registry.LocalMachine : Registry.CurrentUser;
    }

    public static string ExpectedServiceDir(bool allUsers)
    {
      string baseDir = allUsers
        ? Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)
        : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
      return Path.Combine(baseDir, "TianGong");
    }

    public static string ServiceDir()
    {
      string sb = SandboxRoot();
      if (sb != null) return Path.Combine(sb, "service");
      return ExpectedServiceDir(AllUsersMode);
    }

    // 全用户模式下把服务目录 ACL 收紧为：仅 Administrators / SYSTEM 可写，普通 Users 仅可读取和执行。
    // 关键安全要求：必须从空白 ACL 重建（不能只在旧 ACL 上追加规则），并校验目录所有者可信、拒绝重解析点；
    // 否则普通用户可抢先在 C:\ProgramData 下创建同名目录，保留所有者/显式 ACE/伪造恢复日志形成提权链。
    static FileSystemSecurity BuildFreshServiceSecurity(bool directory)
    {
      FileSystemSecurity sec = directory ? (FileSystemSecurity)new DirectorySecurity() : new FileSecurity();
      sec.SetAccessRuleProtection(true, false);
      SecurityIdentifier admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
      SecurityIdentifier system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
      SecurityIdentifier users = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);
      InheritanceFlags inh = directory ? (InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit) : InheritanceFlags.None;
      sec.AddAccessRule(new FileSystemAccessRule(admins, FileSystemRights.FullControl, inh, PropagationFlags.None, AccessControlType.Allow));
      sec.AddAccessRule(new FileSystemAccessRule(system, FileSystemRights.FullControl, inh, PropagationFlags.None, AccessControlType.Allow));
      sec.AddAccessRule(new FileSystemAccessRule(users, FileSystemRights.ReadAndExecute, inh, PropagationFlags.None, AccessControlType.Allow));
      return sec;
    }

    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
    static extern int NetLocalGroupGetMembers(string servername, string localgroupname, int level, out IntPtr bufptr, int prefmaxlen, out int entriesread, out int totalentries, IntPtr resumehandle);
    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
    static extern int NetUserGetLocalGroups(string servername, string username, int level, int flags, out IntPtr bufptr, int prefmaxlen, out int entriesread, out int totalentries);
    [DllImport("netapi32.dll")]
    static extern int NetApiBufferFree(IntPtr buffer);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool LookupAccountSid(string systemName, IntPtr sid, StringBuilder name, ref int cbName, StringBuilder domain, ref int cbDomain, out int peUse);

    static string GetAccountNameFromSid(SecurityIdentifier sid, out string domain, out int sidType)
    {
      domain = "";
      sidType = 0;
      IntPtr p = IntPtr.Zero;
      try
      {
        byte[] bytes = new byte[sid.BinaryLength];
        sid.GetBinaryForm(bytes, 0);
        p = Marshal.AllocHGlobal(bytes.Length);
        Marshal.Copy(bytes, 0, p, bytes.Length);
        int cbName = 0, cbDomain = 0;
        LookupAccountSid(null, p, null, ref cbName, null, ref cbDomain, out sidType);
        if (cbName <= 0) return null;
        StringBuilder name = new StringBuilder(cbName + 1);
        StringBuilder dom = new StringBuilder(Math.Max(1, cbDomain) + 1);
        int use;
        if (!LookupAccountSid(null, p, name, ref cbName, dom, ref cbDomain, out use)) return null;
        sidType = use;
        domain = dom.ToString();
        return name.ToString();
      }
      catch { return null; }
      finally { if (p != IntPtr.Zero) Marshal.FreeHGlobal(p); }
    }

    static bool IsLocalAdministratorsGroupMember(SecurityIdentifier memberSid, SecurityIdentifier adminsSid)
    {
      IntPtr buf = IntPtr.Zero;
      try
      {
        string adminName = "Administrators";
        try
        {
          NTAccount acc = (NTAccount)adminsSid.Translate(typeof(NTAccount));
          if (acc != null) {
            string v = acc.Value;
            int slash = v.LastIndexOf('\\');
            adminName = slash >= 0 ? v.Substring(slash + 1) : v;
          }
        }
        catch { }
        int read, total;
        int rc = NetLocalGroupGetMembers(null, adminName, 0, out buf, -1, out read, out total, IntPtr.Zero);
        if (rc != 0 || buf == IntPtr.Zero) return false;
        for (int i = 0; i < read; i++)
        {
          IntPtr sp = Marshal.ReadIntPtr(buf, i * IntPtr.Size);
          if (sp == IntPtr.Zero) continue;
          try { SecurityIdentifier s = new SecurityIdentifier(sp); if (s.Equals(memberSid)) return true; } catch { }
        }
        return false;
      }
      catch { return false; }
      finally { if (buf != IntPtr.Zero) { try { NetApiBufferFree(buf); } catch { } } }
    }

    static bool IsUserIndirectLocalAdmin(string userName, string domain, SecurityIdentifier adminsSid)
    {
      IntPtr buf = IntPtr.Zero;
      try
      {
        int read, total;
        string full = string.IsNullOrEmpty(domain) ? userName : domain + "\\" + userName;
        int rc = NetUserGetLocalGroups(null, full, 0, 1, out buf, -1, out read, out total);
        if (rc != 0 || buf == IntPtr.Zero) return false;
        for (int i = 0; i < read; i++)
        {
          IntPtr np = Marshal.ReadIntPtr(buf, i * IntPtr.Size);
          string g = np == IntPtr.Zero ? null : Marshal.PtrToStringUni(np);
          if (string.IsNullOrEmpty(g)) continue;
          try
          {
            SecurityIdentifier gs = (SecurityIdentifier)new NTAccount(g).Translate(typeof(SecurityIdentifier));
            if (gs.Equals(adminsSid)) return true;
          }
          catch { }
        }
        return false;
      }
      catch { return false; }
      finally { if (buf != IntPtr.Zero) { try { NetApiBufferFree(buf); } catch { } } }
    }

    // 所有者可以是 Administrators 组、SYSTEM，或任意属于本机 Administrators 组的管理员账户（含经全局组间接加入者）。
    static bool IsAdministratorsGroupMemberSid(SecurityIdentifier owner)
    {
      try
      {
        if (owner == null) return false;
        SecurityIdentifier admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        SecurityIdentifier system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        if (owner.Equals(admins) || owner.Equals(system)) return true;
        if (IsLocalAdministratorsGroupMember(owner, admins)) return true;
        string domain; int sidType;
        string userName = GetAccountNameFromSid(owner, out domain, out sidType);
        if (!string.IsNullOrEmpty(userName) && sidType == 1)
          return IsUserIndirectLocalAdmin(userName, domain, admins);
        return false;
      }
      catch { return false; }
    }

    static bool IsTrustedEntryOwner(string path, bool directory)
    {
      try
      {
        FileSystemSecurity sec = directory
          ? (FileSystemSecurity)Directory.GetAccessControl(path, AccessControlSections.Owner)
          : (FileSystemSecurity)File.GetAccessControl(path, AccessControlSections.Owner);
        SecurityIdentifier owner = (SecurityIdentifier)sec.GetOwner(typeof(SecurityIdentifier));
        if (owner == null) return false;
        // 无 UAC/内置管理员等环境由管理员本人创建目录时所有者可能是当前提升账户，也属于可信管理员所有者
        try {
          using (WindowsIdentity me = WindowsIdentity.GetCurrent()) {
            if (me != null && me.User != null && owner.Equals(me.User)) return IsAdministrator();
          }
        } catch { }
        // 内置 Administrator、关闭 UAC、组策略默认所有者或旧目录由其他管理员创建时，所有者可能是另一管理员用户 SID；
        // 只要该 SID 属于本机 Administrators 组（直接或经全局组间接加入）即视为可信，跨管理员账户可继续升级/卸载/恢复。
        return IsAdministratorsGroupMemberSid(owner);
      }
      catch { return false; }
    }

    static bool IsTrustedServiceOwner(string path)
    {
      return IsTrustedEntryOwner(path, true);
    }

    // 在重建 ACL 之前遍历校验整棵服务目录树：拒绝重解析点，并确保每个已有子项的所有者都可信，
    // 防止旧版本遗留的低权限用户自有子目录在仅重建 DACL 后仍保留 Owner 权限（所有者可自行改回 DACL）。
    static void ValidateTrustedServiceTree(string root)
    {
      if (!Directory.Exists(root)) return;
      Stack<string> stack = new Stack<string>();
      stack.Push(root);
      while (stack.Count > 0)
      {
        string cur = stack.Pop();
        FileAttributes attr;
        try { attr = File.GetAttributes(cur); }
        catch (Exception ex) { throw new InvalidOperationException("无法读取服务目录条目属性：" + cur + " :: " + ex.Message); }
        if ((attr & FileAttributes.ReparsePoint) != 0)
          throw new InvalidOperationException("服务目录树不能包含重解析点（junction/symlink）：" + cur);
        bool isDir = (attr & FileAttributes.Directory) != 0;
        if (!IsTrustedEntryOwner(cur, isDir))
          throw new InvalidOperationException("服务目录条目所有者不可信（必须为 Administrators、SYSTEM 或本机管理员组成员）：" + cur + "。请管理员检查并清理该目录后重试。");
        if (isDir)
        {
          string[] entries;
          try { entries = Directory.GetFileSystemEntries(cur); }
          catch (Exception ex) { throw new InvalidOperationException("无法枚举服务目录：" + cur + " :: " + ex.Message); }
          for (int i = 0; i < entries.Length; i++) stack.Push(entries[i]);
        }
      }
    }

    static void ApplyFreshAclToTree(string path)
    {
      if (File.Exists(path) && !Directory.Exists(path))
      {
        FileAttributes fa = File.GetAttributes(path);
        if ((fa & FileAttributes.ReparsePoint) != 0)
          throw new InvalidOperationException("服务目录内不能包含重解析点（junction/symlink）：" + path);
        File.SetAccessControl(path, (FileSecurity)BuildFreshServiceSecurity(false));
        return;
      }
      if (!Directory.Exists(path)) return;
      if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
        throw new InvalidOperationException("服务目录内不能包含重解析点（junction/symlink）：" + path);
      Directory.SetAccessControl(path, (DirectorySecurity)BuildFreshServiceSecurity(true));
      string[] entries = Directory.GetFileSystemEntries(path);
      for (int i = 0; i < entries.Length; i++) ApplyFreshAclToTree(entries[i]);
    }

    // 抽出供 DEV_TOOLS 非管理员直接断言 ACL 规则（生产路径全用户仅经 EnsureSecureAllUsersServiceDir 调用）
    static void ApplyServiceDirAcl(string dir)
    {
      if (!Directory.Exists(dir))
      {
        Directory.CreateDirectory(dir, (DirectorySecurity)BuildFreshServiceSecurity(true));
      }
      Directory.SetAccessControl(dir, (DirectorySecurity)BuildFreshServiceSecurity(true));
    }

    static void CreateSecureDirectory(string dir)
    {
      if (Directory.Exists(dir)) return;
      Directory.CreateDirectory(dir, (DirectorySecurity)BuildFreshServiceSecurity(true));
      if (!IsTrustedServiceOwner(dir))
        throw new InvalidOperationException("服务目录创建后所有者不可信（应由 Administrators/SYSTEM 所有）：" + dir);
      Directory.SetAccessControl(dir, (DirectorySecurity)BuildFreshServiceSecurity(true));
    }

    static void EnsureSecureAllUsersServiceDir(bool includeWork)
    {
      if (!AllUsersMode || !IsAdministrator()) return;
      string svc = ServiceDir();
      if (File.Exists(svc) && !Directory.Exists(svc))
        throw new InvalidOperationException("服务目录路径被文件占用，已拒绝继续：" + svc);
      if (Directory.Exists(svc))
      {
        if ((File.GetAttributes(svc) & FileAttributes.ReparsePoint) != 0)
          throw new InvalidOperationException("服务目录不能是重解析点（junction/symlink）：" + svc);
        if (!IsTrustedServiceOwner(svc))
          throw new InvalidOperationException("服务目录已存在但所有者不可信（必须为 Administrators 或 SYSTEM）：" + svc + "。请管理员检查并清理该目录后重试。");
        ValidateTrustedServiceTree(svc);
        ApplyFreshAclToTree(svc);
      }
      else
      {
        CreateSecureDirectory(svc);
      }
      if (!includeWork) return;
      string work = WorkRoot();
      if (Directory.Exists(work))
      {
        if ((File.GetAttributes(work) & FileAttributes.ReparsePoint) != 0)
          throw new InvalidOperationException("服务目录工作区不能是重解析点（junction/symlink）：" + work);
        if (!IsTrustedServiceOwner(work))
          throw new InvalidOperationException("服务目录工作区所有者不可信（必须为 Administrators 或 SYSTEM）：" + work);
        ApplyFreshAclToTree(work);
      }
      else
      {
        CreateSecureDirectory(work);
      }
      Directory.SetAccessControl(svc, (DirectorySecurity)BuildFreshServiceSecurity(true));
    }

    // 暂存与崩溃恢复备份统一放在服务目录的 work 子目录，不再依赖当前用户的 %TEMP%：
    // 全用户安装提权后与普通用户处于不同账户上下文，跨管理员账户恢复时也能读到同一份日志与备份；
    // 服务目录与工作区在读取任何恢复日志之前先完成所有者校验与全新 DACL 重建。
    public static string WorkRoot()
    {
      return Path.Combine(ServiceDir(), "work");
    }

    public static void PrepareServiceDirectory()
    {
      string svc = ServiceDir();
      if (AllUsersMode && IsAdministrator())
      {
        EnsureSecureAllUsersServiceDir(true);
        return;
      }
      Directory.CreateDirectory(svc);
      if ((File.GetAttributes(svc) & FileAttributes.ReparsePoint) != 0)
        throw new InvalidOperationException("服务目录不能是重解析点（junction/symlink）：" + svc);
      string work = WorkRoot();
      Directory.CreateDirectory(work);
      if ((File.GetAttributes(work) & FileAttributes.ReparsePoint) != 0)
        throw new InvalidOperationException("服务目录工作区不能是重解析点（junction/symlink）：" + work);
    }

    static void TryDeleteEmptyWorkRoot()
    {
      try
      {
        string work = WorkRoot();
        if (Directory.Exists(work) && Directory.GetFileSystemEntries(work).Length == 0) Directory.Delete(work);
      }
      catch { }
    }

    static void SafeError(string message)
    {
      try
      {
        // 被测试/CI 重定向时统一输出无 BOM UTF-8，避免英文系统控制台代码页把中文错误文案写成问号
        if (Console.IsErrorRedirected)
        {
          byte[] bytes = Encoding.UTF8.GetBytes(message + Environment.NewLine);
          using (Stream err = Console.OpenStandardError())
          {
            err.Write(bytes, 0, bytes.Length);
            err.Flush();
          }
        }
        else
        {
          Console.Error.WriteLine(message);
        }
      }
      catch { }
    }

    // Windows 命令行/CRT 解析规则转义：含空白或引号时加引号，引号前反斜杠翻倍，结尾反斜杠翻倍
    // （旧实现只把结尾反斜杠去掉，遇到 "C:\a b\" 这类以反斜杠结尾的目录会直接改写路径）。
    static string EscapeArg(string value, bool alwaysQuote)
    {
      if (value == null) value = "";
      bool needQuote = alwaysQuote || value.Length == 0;
      if (!needQuote)
      {
        foreach (char c in value)
          if (c == ' ' || c == '\t' || c == '"' || c == '\n' || c == '\v') { needQuote = true; break; }
      }
      if (!needQuote) return value;
      StringBuilder sb = new StringBuilder();
      sb.Append('"');
      int backslashes = 0;
      foreach (char c in value)
      {
        if (c == '\\') { backslashes++; continue; }
        if (c == '"')
        {
          sb.Append('\\', backslashes * 2 + 1);
          sb.Append('"');
        }
        else
        {
          if (backslashes > 0) sb.Append('\\', backslashes);
          sb.Append(c);
        }
        backslashes = 0;
      }
      if (backslashes > 0) sb.Append('\\', backslashes * 2);
      sb.Append('"');
      return sb.ToString();
    }

    static string QuoteArg(string value)
    {
      return EscapeArg(value, true);
    }

    static string QuoteArgCli(string value)
    {
      return EscapeArg(value, false);
    }

    static string JoinArgsCli(string[] args)
    {
      if (args == null || args.Length == 0) return "";
      StringBuilder sb = new StringBuilder();
      for (int i = 0; i < args.Length; i++)
      {
        if (i > 0) sb.Append(' ');
        sb.Append(QuoteArgCli(args[i]));
      }
      return sb.ToString();
    }

    static bool RelaunchElevatedAndWait(string[] args, out int exitCode)
    {
      exitCode = 1;
      try
      {
        ProcessStartInfo ep = new ProcessStartInfo(SelfPath, JoinArgsCli(args));
        ep.UseShellExecute = true;
        ep.Verb = "runas";
        ep.WorkingDirectory = Path.GetDirectoryName(SelfPath) ?? "";
        Process p = Process.Start(ep);
        if (p == null) return false;
        p.WaitForExit();
        exitCode = p.ExitCode;
        return true;
      }
      catch { return false; }
    }

    static bool SamePath(string a, string b)
    {
      try { return string.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); }
      catch { return false; }
    }

    static bool IsPathInside(string child, string dir)
    {
      try
      {
        if (string.IsNullOrEmpty(child) || string.IsNullOrEmpty(dir)) return false;
        string c = Path.GetFullPath(child).TrimEnd('\\');
        string d = Path.GetFullPath(dir).TrimEnd('\\');
        return c.Length > d.Length && c.StartsWith(d + "\\", StringComparison.OrdinalIgnoreCase);
      }
      catch { return false; }
    }

    static bool IsSelfInside(string dir)
    {
      try { return IsPathInside(SelfPath, dir); }
      catch { return false; }
    }

    static string Sha256File(string path)
    {
      using (SHA256 sha = SHA256.Create())
      using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
      {
        byte[] h = sha.ComputeHash(fs);
        StringBuilder sb = new StringBuilder(h.Length * 2);
        for (int i = 0; i < h.Length; i++) sb.Append(h[i].ToString("x2"));
        return sb.ToString();
      }
    }

    // 持久化写盘工具：所有回滚备份正文、恢复文件与元数据先写唯一临时文件并 Flush(true)，再原子替换目标路径。
    // 避免断电时目标被截断，也避免多个写入者共用固定 .tmp 名称互相覆盖。
    static string UniqueTempPath(string path)
    {
      return path + ".d-" + Guid.NewGuid().ToString("N") + ".tmp";
    }

    static void WriteAllBytesDurable(string path, byte[] bytes)
    {
      if (IsReparseEntry(path)) throw new InvalidOperationException("拒绝写入重解析点路径：" + path);
      string dir = Path.GetDirectoryName(path);
      if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
      string tmp = UniqueTempPath(path);
      try
      {
        using (FileStream fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
          fs.Write(bytes, 0, bytes.Length);
          fs.Flush(true);
        }
        ReplaceFileDurable(tmp, path);
      }
      catch { TryDeleteFileQuiet(tmp); throw; }
    }

    static void CopyFileDurable(string src, string dst, bool overwrite)
    {
      if (IsReparseEntry(dst)) throw new InvalidOperationException("拒绝写入重解析点路径：" + dst);
      string dir = Path.GetDirectoryName(dst);
      if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
      if (!overwrite && (File.Exists(dst) || Directory.Exists(dst))) throw new IOException("目标文件已存在：" + dst);
      string tmp = UniqueTempPath(dst);
      try
      {
        using (FileStream input = new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.Read))
        using (FileStream output = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
          input.CopyTo(output, 81920);
          output.Flush(true);
        }
        if (overwrite) ReplaceFileDurable(tmp, dst);
        else
        {
          if (File.Exists(dst) || Directory.Exists(dst)) throw new IOException("目标文件已存在：" + dst);
          File.Move(tmp, dst);
        }
      }
      catch { TryDeleteFileQuiet(tmp); throw; }
    }

    static void ReplaceFileDurable(string tmp, string dst)
    {
      if (IsReparseEntry(tmp) || IsReparseEntry(dst))
        throw new InvalidOperationException("拒绝原子替换重解析点路径：" + dst);
      if (File.Exists(dst))
      {
        try { File.SetAttributes(dst, FileAttributes.Normal); } catch { }
        File.Replace(tmp, dst, null);
      }
      else
      {
        File.Move(tmp, dst);
      }
    }

    static void WriteTextDurableAtomic(string path, string text)
    {
      WriteAllBytesDurable(path, new UTF8Encoding(false).GetBytes(text ?? ""));
    }

    static void TryDeleteFileQuiet(string path)
    {
      try { if (File.Exists(path)) { File.SetAttributes(path, FileAttributes.Normal); File.Delete(path); } } catch { }
    }

    static bool TryGetEntryAttributes(string path, out bool exists, out bool reparse)
    {
      exists = false; reparse = false;
      try
      {
        FileAttributes a = File.GetAttributes(path);
        exists = true;
        reparse = (a & FileAttributes.ReparsePoint) != 0;
        return true;
      }
      catch (FileNotFoundException) { return true; }
      catch (DirectoryNotFoundException) { return true; }
      catch (IOException) { return false; }
      catch (UnauthorizedAccessException) { return false; }
      catch { return false; }
    }

    static bool IsReparseEntry(string path)
    {
      bool exists, reparse;
      if (!TryGetEntryAttributes(path, out exists, out reparse)) return true;
      return exists && reparse;
    }

    /// <summary>检查 root 自身以及 root 到 fullPath 之间所有已存在的路径段是否包含重解析点；无法确认时按不安全返回 true。</summary>
    static bool HasReparseComponent(string root, string fullPath)
    {
      try
      {
        string rootFull = Path.GetFullPath(root).TrimEnd('\\');
        string full = Path.GetFullPath(fullPath).TrimEnd('\\');
        if (!(SamePath(full, rootFull) || IsPathInside(full, rootFull))) return true;
        bool exists, reparse;
        if (!TryGetEntryAttributes(rootFull, out exists, out reparse)) return true;
        if (exists && reparse) return true;
        if (SamePath(full, rootFull)) return false;
        string rel = full.Substring(rootFull.Length).TrimStart('\\');
        string cur = rootFull;
        string[] parts = rel.Split('\\');
        for (int i = 0; i < parts.Length; i++)
        {
          if (parts[i].Length == 0) continue;
          cur = Path.Combine(cur, parts[i]);
          if (!TryGetEntryAttributes(cur, out exists, out reparse)) return true;
          if (!exists) return false;
          if (reparse) return true;
        }
        return false;
      }
      catch { return true; }
    }

    static bool IsHexHash(string s)
    {
      if (string.IsNullOrEmpty(s) || s.Length != 64) return false;
      for (int i = 0; i < s.Length; i++)
      {
        char c = s[i];
        if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F'))) return false;
      }
      return true;
    }

    static bool TryParseLegacyHashLine(string raw, out string rel, out string hash)
    {
      rel = null; hash = null;
      string line = raw ?? "";
      int tab = line.IndexOf('\t');
      if (tab <= 0 || tab >= line.Length - 1) return false;
      string r = line.Substring(0, tab).Replace('\\', '/').Trim().TrimStart('/');
      string h = line.Substring(tab + 1).Trim().ToLowerInvariant();
      if (r.Length == 0 || !IsHexHash(h)) return false;
      if (r.IndexOf(':') >= 0) return false;
      string[] parts = r.Split('/');
      for (int i = 0; i < parts.Length; i++)
        if (parts[i].Length == 0 || parts[i] == "." || parts[i] == "..") return false;
      rel = r; hash = h;
      return true;
    }

    static Dictionary<string, SortedSet<string>> LoadLegacyBaseline()
    {
      Dictionary<string, SortedSet<string>> map = new Dictionary<string, SortedSet<string>>(StringComparer.OrdinalIgnoreCase);
      try
      {
        using (Stream rs = Assembly.GetExecutingAssembly().GetManifestResourceStream(LegacyBaselineResource))
        {
          if (rs == null) return map;
          using (StreamReader sr = new StreamReader(rs, Encoding.UTF8))
          {
            string line;
            while ((line = sr.ReadLine()) != null)
            {
              string rel, hash;
              if (!TryParseLegacyHashLine(line, out rel, out hash)) continue;
              SortedSet<string> set;
              if (!map.TryGetValue(rel, out set)) { set = new SortedSet<string>(StringComparer.Ordinal); map[rel] = set; }
              set.Add(hash);
            }
          }
        }
      }
      catch (Exception ex) { Log("读取内置旧版脚本哈希基线失败: " + ex.Message); }
      return map;
    }

    static void AddLegacyHash(Dictionary<string, SortedSet<string>> map, string rel, string hash)
    {
      if (string.IsNullOrEmpty(rel) || !IsHexHash(hash)) return;
      string key = rel.Replace('\\', '/').TrimStart('/');
      SortedSet<string> set;
      if (!map.TryGetValue(key, out set)) { set = new SortedSet<string>(StringComparer.Ordinal); map[key] = set; }
      set.Add(hash.ToLowerInvariant());
    }

    public static string DefaultDir()
    {
      return AllUsersMode ? @"%ProgramFiles%\TianGong" : @"%LOCALAPPDATA%\Programs\TianGong";
    }

    static string UninstallerExePath()
    {
      return Path.Combine(ServiceDir(), "uninstall.exe");
    }

    static string SetupExePath()
    {
      return Path.Combine(ServiceDir(), "setup.exe");
    }

    static string JournalPath()
    {
      return Path.Combine(ServiceDir(), JournalFileName);
    }

    public static string DesktopDir()
    {
      string sb = SandboxRoot();
      if (sb != null) return Path.Combine(sb, "shortcuts", "desktop");
      return Environment.GetFolderPath(AllUsersMode ? Environment.SpecialFolder.CommonDesktopDirectory : Environment.SpecialFolder.DesktopDirectory);
    }

    public static string ProgramsDir()
    {
      string sb = SandboxRoot();
      if (sb != null) return Path.Combine(sb, "shortcuts", "programs");
      return Environment.GetFolderPath(AllUsersMode ? Environment.SpecialFolder.CommonPrograms : Environment.SpecialFolder.Programs);
    }

    public static string ReadInstallLocation()
    {
      // 只读取当前作用域的卸载登记，避免 per-user 安装误读 all-users 路径或跨作用域误删。
      try
      {
        using (RegistryKey k = UninstallRegistryRoot().OpenSubKey(EffectiveUninstallKey()))
        {
          if (k != null)
          {
            string v = k.GetValue("InstallLocation") as string;
            if (!string.IsNullOrEmpty(v)) return v;
          }
        }
      }
      catch { }
      return null;
    }

    static bool IsLegacyUpgradeDir(string dir)
    {
      try
      {
        string prev = ReadInstallLocation();
        if (string.IsNullOrEmpty(prev) || !SamePath(prev, dir)) return false;
        return File.Exists(Path.Combine(dir, AppExe)) && !File.Exists(Path.Combine(dir, ManifestName));
      }
      catch { return false; }
    }

    public static string NormalizeDir(string raw)
    {
      if (string.IsNullOrWhiteSpace(raw)) throw new ArgumentException("请输入安装位置。");
      string s = raw.Trim();
      if (s.Length >= 2 && s[0] == '"' && s[s.Length - 1] == '"') s = s.Substring(1, s.Length - 2).Trim();
      if (s.Length == 0) throw new ArgumentException("请输入安装位置。");
      s = Environment.ExpandEnvironmentVariables(s);
      if (!Path.IsPathRooted(s)) throw new ArgumentException("请输入完整路径，例如 D:\\Apps\\TianGong。");
      char[] invalid = Path.GetInvalidPathChars();
      if (s.IndexOfAny(invalid) >= 0 || s.IndexOfAny(new char[] { '"', '<', '>', '|', '?', '*' }) >= 0)
        throw new ArgumentException("路径中包含无效字符，请重新选择。");
      s = Path.GetFullPath(s).TrimEnd('\\');
      string root = Path.GetPathRoot(s);
      if (root != null) root = root.TrimEnd('\\');
      if (s.Length <= 3 || string.Equals(s, root, StringComparison.OrdinalIgnoreCase))
        throw new ArgumentException("不能安装到磁盘根目录，请选择子文件夹。");
      if (s.Length > 180)
        throw new ArgumentException("安装路径过长，请缩短到 180 个字符以内。");
      return s;
    }

    /// <summary>判断目录是否含真实文件或重解析点；仅含空目录树不视为“非空”，避免回滚残留空目录后同目录重试被拒绝。</summary>
    static bool HasNonEmptyContent(string dir)
    {
      try
      {
        if (!Directory.Exists(dir)) return false;
        foreach (string entry in Directory.EnumerateFileSystemEntries(dir))
        {
          FileAttributes attr;
          try { attr = File.GetAttributes(entry); } catch { return true; }
          if ((attr & FileAttributes.ReparsePoint) != 0) return true;
          if ((attr & FileAttributes.Directory) == 0) return true;
          if (HasNonEmptyContent(entry)) return true;
        }
        return false;
      }
      catch { return true; }
    }

    public static bool ValidateInstallTarget(string raw, out string dir, out string message)
    {
      dir = null;
      try { dir = NormalizeDir(raw); }
      catch (Exception ex) { message = ex.Message; return false; }
      try
      {
        if (File.Exists(dir)) { message = "该路径是一个文件，请选择文件夹。"; return false; }
        if (Directory.Exists(dir) && HasReparseComponent(dir, dir)) { message = "安装位置不能是重解析点（junction/symlink），请选择其他文件夹。"; return false; }
        bool marker = File.Exists(Path.Combine(dir, ManifestName));
        bool legacy = !marker && IsLegacyUpgradeDir(dir);
        if (Directory.Exists(dir) && !marker && !legacy && HasNonEmptyContent(dir))
        {
          message = "目标文件夹非空，请选择空文件夹或新文件夹。";
          return false;
        }
        string prev = ReadInstallLocation();
        bool relocating = !string.IsNullOrEmpty(prev) && !SamePath(prev, dir) && Directory.Exists(prev) && File.Exists(Path.Combine(prev, ManifestName));
        if (marker || legacy) message = (AllUsersMode ? "将升级此位置的全用户安装，用户脚本会保留。" : "将升级此位置的现有安装，用户脚本会保留。");
        else message = AllUsersMode ? "全用户安装：写入 Program Files，所有账户均可使用。" : "默认安装到当前用户目录，无需管理员权限。";
        if (relocating) message += " 检测到旧安装在 " + prev + "，新目录安装后会迁移其中用户新增或修改的脚本。";
        return true;
      }
      catch (Exception ex)
      {
        message = "无法检查安装位置：" + ex.Message;
        return false;
      }
    }

    static void EnsureAppNotRunning()
    {
      Process[] procs = Process.GetProcessesByName("天工工作台");
      if (procs != null && procs.Length > 0)
      {
        for (int i = 0; i < procs.Length; i++) { try { procs[i].Dispose(); } catch { } }
        throw new InvalidOperationException("天工工作台正在运行，请先关闭后再继续。");
      }
    }

    // ---------- Manifest ----------
    class InstallManifest
    {
      public string Version = "";
      public Dictionary<string, string> Files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    static string NormalizeRel(string rel)
    {
      if (string.IsNullOrEmpty(rel)) return null;
      rel = rel.Replace('/', '\\').TrimStart('\\');
      if (rel.Length == 0 || rel.IndexOf(':') >= 0) return null;
      string[] parts = rel.Split('\\');
      for (int i = 0; i < parts.Length; i++)
      {
        if (parts[i].Length == 0 || parts[i] == "." || parts[i] == "..") return null;
      }
      return rel;
    }

    static InstallManifest ReadManifest(string path)
    {
      string[] lines = File.ReadAllLines(path, Encoding.UTF8);
      if (lines.Length == 0 || lines[0].Trim('\uFEFF', ' ', '\t', '\r') != ManifestHeader)
        throw new InvalidDataException("安装清单格式无效。");
      InstallManifest m = new InstallManifest();
      bool versionSeen = false;
      for (int i = 1; i < lines.Length; i++)
      {
        string line = lines[i];
        if (string.IsNullOrEmpty(line)) continue;
        string[] p = line.Split('\t');
        if (p.Length == 2 && p[0] == "version" && p[1].Length > 0)
        {
          if (versionSeen) throw new InvalidDataException("安装清单包含重复的版本行（第 " + (i + 1) + " 行）。");
          m.Version = p[1];
          versionSeen = true;
        }
        else if (p.Length == 3 && p[0] == "file")
        {
          string rel = NormalizeRel(p[2]);
          if (!IsHexHash(p[1]) || rel == null)
            throw new InvalidDataException("安装清单包含无效的文件行（第 " + (i + 1) + " 行）。");
          if (m.Files.ContainsKey(rel))
            throw new InvalidDataException("安装清单包含重复的文件记录：" + rel);
          m.Files[rel] = p[1].ToLowerInvariant();
        }
        else
        {
          throw new InvalidDataException("安装清单包含无法识别的行（第 " + (i + 1) + " 行）。");
        }
      }
      if (!versionSeen) throw new InvalidDataException("安装清单缺少版本行。");
      return m;
    }

    static void WriteManifest(string path, InstallManifest m)
    {
      StringBuilder sb = new StringBuilder();
      sb.Append(ManifestHeader).Append("\r\n");
      sb.Append("version\t").Append(m.Version).Append("\r\n");
      List<string> keys = new List<string>(m.Files.Keys);
      keys.Sort(StringComparer.OrdinalIgnoreCase);
      for (int i = 0; i < keys.Count; i++)
        sb.Append("file\t").Append(m.Files[keys[i]]).Append("\t").Append(keys[i]).Append("\r\n");
      WriteTextDurableAtomic(path, sb.ToString());
      try { File.SetAttributes(path, FileAttributes.Hidden); } catch { }
    }

    // ---------- Payload extraction (staging) ----------
    /// <summary>快速估算内嵌 payload.zip 解压后的总字节数（只读 Central Directory，不解压写盘），供解包前磁盘空间预检。</summary>
    static long EstimatePayloadBytes()
    {
      using (Stream rs = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName))
      {
        if (rs == null) throw new InvalidOperationException("安装包资源缺失：" + ResourceName);
        using (ZipArchive za = new ZipArchive(rs, ZipArchiveMode.Read))
        {
          long total = 0;
          foreach (ZipArchiveEntry e in za.Entries)
          {
            if (e.FullName.EndsWith("/")) continue;
            total += e.Length;
          }
          return total;
        }
      }
    }

    static long? TryGetFreeSpace(string path)
    {
      try
      {
        if (string.IsNullOrEmpty(path)) return null;
        string root = Path.GetPathRoot(Path.GetFullPath(path));
        if (string.IsNullOrEmpty(root)) return null;
        return new DriveInfo(root).AvailableFreeSpace;
      }
      catch { return null; } // UNC 或无法查询时跳过
    }

    static string FormatMb(long bytes)
    {
      return ((bytes + 1024L * 1024L - 1) / (1024L * 1024L)).ToString();
    }

    /// <summary>解包到服务工作区之前先检查目标盘与工作区所在盘空间，避免解包中途才报 I/O 错误。</summary>
    static void CheckDiskSpacePreflight(string dir, string workDir, long payloadBytes)
    {
      long need;
      try { need = checked(payloadBytes * 2L + 16L * 1024L * 1024L); }
      catch { need = long.MaxValue; }
      long? targetFree = TryGetFreeSpace(dir);
      if (targetFree.HasValue && targetFree.Value < need)
        throw new InvalidOperationException("目标磁盘剩余空间不足：至少需要约 " + FormatMb(need) + " MB 可用空间，请清理后重试。");
      long? workFree = TryGetFreeSpace(workDir);
      if (workFree.HasValue && workFree.Value < need)
        throw new InvalidOperationException("服务工作区所在磁盘剩余空间不足：至少需要约 " + FormatMb(need) + " MB 可用空间，请清理磁盘后重试。");
    }

    static long ExtractPayloadToStaging(string staging, Action<string, int> progress)
    {
      Directory.CreateDirectory(staging);
      using (Stream rs = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName))
      {
        if (rs == null) throw new InvalidOperationException("安装包资源缺失：" + ResourceName);
        using (ZipArchive za = new ZipArchive(rs, ZipArchiveMode.Read))
        {
          int total = 0;
          long totalBytes = 0;
          foreach (ZipArchiveEntry e in za.Entries)
          {
            if (e.FullName.EndsWith("/")) continue;
            total++;
            totalBytes += e.Length;
          }
          int done = 0;
          string stagingFull = Path.GetFullPath(staging).TrimEnd('\\') + "\\";
          foreach (ZipArchiveEntry e in za.Entries)
          {
            if (e.FullName.EndsWith("/")) continue;
            string rel = e.FullName.Replace('/', '\\');
            if (rel.StartsWith("app\\", StringComparison.OrdinalIgnoreCase)) rel = rel.Substring(4);
            rel = NormalizeRel(rel);
            if (rel == null) throw new InvalidDataException("安装包中包含无效路径：" + e.FullName);
            string dest = Path.GetFullPath(Path.Combine(staging, rel));
            if (!dest.StartsWith(stagingFull, StringComparison.OrdinalIgnoreCase))
              throw new InvalidDataException("安装包中包含越界路径：" + e.FullName);
            string dir = Path.GetDirectoryName(dest);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            using (Stream input = e.Open())
            using (FileStream fs = new FileStream(dest, FileMode.Create, FileAccess.Write, FileShare.None))
              input.CopyTo(fs);
            done++;
            if (progress != null)
              progress("正在解压 " + Path.GetFileName(rel) + "…", 5 + (int)(done * 40L / Math.Max(1, total)));
          }
          return totalBytes;
        }
      }
    }

#if DEV_TOOLS
    static void CopyPayloadToStagingForTest(string target)
    {
      ExtractPayloadToStaging(target, null);
    }
#endif

    // ---------- Shortcut helpers ----------
    static string GetShortcutTargetViaShellLink(string lnkPath)
    {
      IShellLinkW link = null;
      try
      {
        link = (IShellLinkW)new ShellLink();
        ((IPersistFile)link).Load(lnkPath, 0);
        StringBuilder sb = new StringBuilder(1024);
        link.GetPath(sb, sb.Capacity, IntPtr.Zero, 0);
        return sb.ToString();
      }
      catch { return ""; }
      finally
      {
        if (link != null) { try { Marshal.FinalReleaseComObject(link); } catch { } }
      }
    }

    static string GetShortcutTarget(string lnkPath)
    {
      string viaWsh = "";
      try
      {
        Type t = Type.GetTypeFromProgID("WScript.Shell");
        if (t != null)
        {
          object shell = Activator.CreateInstance(t);
          try
          {
            object sc = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
            if (sc != null)
            {
              try
              {
                object v = sc.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, sc, null);
                viaWsh = v as string ?? "";
              }
              finally { Marshal.FinalReleaseComObject(sc); }
            }
          }
          finally { Marshal.FinalReleaseComObject(shell); }
        }
      }
      catch { viaWsh = ""; }
      if (!string.IsNullOrEmpty(viaWsh)) return viaWsh;
      return GetShortcutTargetViaShellLink(lnkPath);
    }

    static void CreateShortcutViaShellLink(string lnkPath, string target, string workDir, string iconPath, string desc)
    {
      IShellLinkW link = null;
      try
      {
        link = (IShellLinkW)new ShellLink();
        link.SetPath(target);
        link.SetWorkingDirectory(workDir);
        link.SetIconLocation(iconPath, 0);
        link.SetDescription(desc);
        ((IPersistFile)link).Save(lnkPath, true);
      }
      finally
      {
        if (link != null) { try { Marshal.FinalReleaseComObject(link); } catch { } }
      }
    }

    static void CreateShortcut(string lnkPath, string target, string workDir, string iconPath, string desc)
    {
      string dir = Path.GetDirectoryName(lnkPath);
      if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
      Exception wshError = null;
      try
      {
        Type t = Type.GetTypeFromProgID("WScript.Shell");
        if (t == null) throw new InvalidOperationException("系统缺少 WScript.Shell。");
        object shell = Activator.CreateInstance(t);
        if (shell == null) throw new InvalidOperationException("无法创建快捷方式组件。");
        try
        {
          object sc = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
          if (sc == null) throw new InvalidOperationException("无法创建快捷方式：" + lnkPath);
          try
          {
            Type st = sc.GetType();
            st.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { target });
            st.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { workDir });
            st.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { iconPath + ",0" });
            st.InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { desc });
            st.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
          }
          finally { Marshal.FinalReleaseComObject(sc); }
        }
        finally { Marshal.FinalReleaseComObject(shell); }
        return;
      }
      catch (Exception ex) { wshError = ex; }
      try
      {
        CreateShortcutViaShellLink(lnkPath, target, workDir, iconPath, desc);
      }
      catch (Exception ex2)
      {
        throw new InvalidOperationException("WScript.Shell: " + wshError.Message + "; IShellLink: " + ex2.Message, ex2);
      }
    }

    static void InstallShortcut(string lnkPath, string targetExe, string workDir, string previousDir)
    {
      try
      {
        if (File.Exists(lnkPath))
        {
          string existingTarget = GetShortcutTarget(lnkPath);
          if (!SamePath(existingTarget, targetExe))
          {
            // 指向旧安装目录的快捷方式属于本软件自身，直接接管，不把旧路径当作“用户的快捷方式”备份
            bool fromPrevious = !string.IsNullOrEmpty(previousDir) && IsPathInside(existingTarget, previousDir);
            if (!fromPrevious)
            {
              string bak = lnkPath + ShortcutBackupSuffix;
              if (!File.Exists(bak)) CopyFileDurable(lnkPath, bak, true);
            }
          }
        }
        CreateShortcut(lnkPath, targetExe, workDir, targetExe + ",0", AppName + " · 自动化工作台");
      }
      catch (Exception ex)
      {
        throw new InvalidOperationException("创建快捷方式失败：" + ex.Message, ex);
      }
    }

    static bool RestoreShortcutBackup(string lnkPath)
    {
      string bak = lnkPath + ShortcutBackupSuffix;
      if (!File.Exists(bak)) return true;
      try
      {
        if (File.Exists(lnkPath)) { File.SetAttributes(lnkPath, FileAttributes.Normal); File.Delete(lnkPath); }
        File.Move(bak, lnkPath);
        return true;
      }
      catch (Exception ex) { Log("恢复快捷方式备份失败: " + lnkPath + " :: " + ex.Message); return false; }
    }

    static void RemoveShortcutIfOurs(string lnkPath, string installDir)
    {
      if (!File.Exists(lnkPath)) return;
      try
      {
        string target = GetShortcutTarget(lnkPath);
        if (!IsPathInside(target, installDir)) return; // 属于别的副本，保留
        File.SetAttributes(lnkPath, FileAttributes.Normal);
        File.Delete(lnkPath);
        if (!RestoreShortcutBackup(lnkPath)) throw new InvalidOperationException("恢复原快捷方式备份失败：" + lnkPath);
      }
      catch (Exception ex)
      {
        Log("移除快捷方式失败: " + lnkPath + " :: " + ex.Message);
        throw new InvalidOperationException("移除快捷方式失败（可能缺少权限）：" + lnkPath + "：" + ex.Message, ex);
      }
    }

    // 在写恢复日志/修改系统之前快照快捷方式本体：先写内容再写 linkstate 标记。
    // 与侧边备份状态（tag.state）分开命名，便于区分“快捷方式本体快照”和“.tiangong-backup”侧边备份快照。
    static void SnapshotShortcut(string lnkPath, string snapshotDir, string tag)
    {
      Directory.CreateDirectory(snapshotDir);
      string snap = Path.Combine(snapshotDir, tag + ".lnk");
      string state = Path.Combine(snapshotDir, tag + ".linkstate");
      if (!File.Exists(lnkPath))
      {
        WriteTextDurableAtomic(state, "absent");
        return;
      }
      try
      {
        CopyFileDurable(lnkPath, snap, true);
        WriteTextDurableAtomic(state, "present");
      }
      catch (Exception ex)
      {
        throw new InvalidOperationException("备份快捷方式快照失败：" + lnkPath + " :: " + ex.Message, ex);
      }
    }

    // 快照快捷方式对应的原始用户备份副本（.tiangong-backup）：记录 present/absent 与内容，
    // 回滚时连同快捷方式本体一起还原（换目录安装失败时 RemoveShortcutIfOurs 会把备份移回快捷方式本体）。
    static void SnapshotShortcutSidecar(string lnkPath, string snapshotDir, string tag)
    {
      Directory.CreateDirectory(snapshotDir);
      string side = lnkPath + ShortcutBackupSuffix;
      string marker = Path.Combine(snapshotDir, tag + ".state");
      if (File.Exists(side))
      {
        string bakSnap = Path.Combine(snapshotDir, tag + ".bak");
        string tmp = bakSnap + ".tmp";
        try
        {
          CopyFileDurable(side, tmp, true);
          ReplaceFileDurable(tmp, bakSnap);
        }
        catch { TryDeleteFileQuiet(tmp); throw; }
        WriteTextDurableAtomic(marker, "present");
      }
      else
      {
        WriteTextDurableAtomic(marker, "absent");
      }
    }

    static bool RestoreShortcutSidecar(string lnkPath, string snapshotDir, string tag)
    {
      try
      {
        string marker = Path.Combine(snapshotDir, tag + ".state");
        if (!File.Exists(marker)) return true; // 尚未记录快照：快捷方式也还没被改动
        string state = File.ReadAllText(marker, Encoding.UTF8).Trim();
        string side = lnkPath + ShortcutBackupSuffix;
        if (state == "present")
        {
          string snap = Path.Combine(snapshotDir, tag + ".bak");
          if (!File.Exists(snap)) { Log("恢复快捷方式备份失败：缺少快照 " + snap); return false; }
          if (File.Exists(side)) { File.SetAttributes(side, FileAttributes.Normal); File.Delete(side); }
          CopyFileDurable(snap, side, true);
        }
        else if (state == "absent")
        {
          if (File.Exists(side)) { File.SetAttributes(side, FileAttributes.Normal); File.Delete(side); }
        }
        else
        {
          Log("恢复快捷方式备份失败：无效状态标记 " + marker);
          return false;
        }
        return true;
      }
      catch (Exception ex) { Log("恢复快捷方式备份失败: " + lnkPath + " :: " + ex.Message); return false; }
    }

    static bool RestoreOneShortcut(string lnk, string snapshotDir, string tag, string installDir)
    {
      try
      {
        string snapshot = Path.Combine(snapshotDir, tag + ".lnk");
        string statePath = Path.Combine(snapshotDir, tag + ".linkstate");
        string state = File.Exists(statePath) ? File.ReadAllText(statePath, Encoding.UTF8).Trim() : "";
        bool hasSnapshot = File.Exists(snapshot);
        if (state == "present" || (state.Length == 0 && hasSnapshot))
        {
          // 有明确 present 标记，或旧版备份目录里只有快照文件（兼容旧日志）：恢复原始快捷方式
          if (!hasSnapshot) { Log("恢复快捷方式失败：缺少快照 " + snapshot); return false; }
          if (File.Exists(lnk)) { File.SetAttributes(lnk, FileAttributes.Normal); File.Delete(lnk); }
          Directory.CreateDirectory(Path.GetDirectoryName(lnk));
          CopyFileDurable(snapshot, lnk, true);
        }
        else if (state == "absent")
        {
          // 明确记录安装前不存在快捷方式：删除本次新建且指向安装目录的快捷方式
          if (File.Exists(lnk) && IsPathInside(GetShortcutTarget(lnk), installDir))
          {
            File.SetAttributes(lnk, FileAttributes.Normal);
            File.Delete(lnk);
            RestoreShortcutBackup(lnk);
          }
        }
        else if (state.Length != 0)
        {
          Log("恢复快捷方式失败：无效状态标记 " + statePath);
          return false;
        }
        // 既无状态标记也无快照（旧版日志在快照前中断）：无法证明快捷方式原本不存在，保守不动，避免误删已有快捷方式。
        return true;
      }
      catch (Exception ex) { Log("回滚快捷方式失败: " + lnk + " :: " + ex.Message); return false; }
    }

    // ---------- Crash recovery journal ----------
    /// <summary>恢复日志中的备份/暂存目录必须是服务目录 work 下的直接子目录（指定前缀、非重解析点、真实存在），不接受 %TEMP% 或任意路径。</summary>
    static bool IsServiceWorkChild(string path, string prefix, out string full)
    {
      full = "";
      try
      {
        if (string.IsNullOrWhiteSpace(path)) return false;
        string workRoot = Path.GetFullPath(WorkRoot()).TrimEnd('\\');
        if (!Directory.Exists(workRoot)) return false;
        if ((File.GetAttributes(workRoot) & FileAttributes.ReparsePoint) != 0) return false;
        full = Path.GetFullPath(path.Trim()).TrimEnd('\\');
        if (!SamePath(Path.GetDirectoryName(full), workRoot)) return false;
        if (!Path.GetFileName(full).StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
        if ((File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0) return false;
        return Directory.Exists(full);
      }
      catch { return false; }
    }

    // 只做词法判断：路径是否“声称”位于服务目录 work 下且带指定前缀（不要求目录存在）。
    // 用于区分“损坏/被篡改的 work 恢复日志”（必须 fail-closed 保留现场）与“旧版 %TEMP% 日志”。
    static bool LooksLikeServiceWorkChild(string path, string prefix)
    {
      try
      {
        if (string.IsNullOrWhiteSpace(path)) return false;
        string workRoot = Path.GetFullPath(WorkRoot()).TrimEnd('\\');
        string full = Path.GetFullPath(path.Trim()).TrimEnd('\\');
        if (!SamePath(Path.GetDirectoryName(full), workRoot)) return false;
        return Path.GetFileName(full).StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
      }
      catch { return false; }
    }

    // 兼容旧版安装器留在 %TEMP% 的恢复日志：仅当备份路径确为系统临时目录下的 TianGongBackup-* 时，才按历史策略忽略并删除日志。
    static bool IsLegacyTempBackupPath(string path)
    {
      try
      {
        if (string.IsNullOrWhiteSpace(path)) return false;
        string temp = Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\');
        string full = Path.GetFullPath(path.Trim()).TrimEnd('\\');
        if (!SamePath(Path.GetDirectoryName(full), temp)) return false;
        return Path.GetFileName(full).StartsWith("TianGongBackup-", StringComparison.OrdinalIgnoreCase);
      }
      catch { return false; }
    }

    // 记录卸载注册表快照；失败必须在修改任何系统状态之前中止安装（调用方会清理暂存/备份并原样抛出）。
    static void BackupRegistryState(string backup)
    {
      string path = Path.Combine(backup, "__uninstall_registry.txt");
      StringBuilder sb = new StringBuilder();
      using (RegistryKey k = UninstallRegistryRoot().OpenSubKey(EffectiveUninstallKey(), false))
      {
        if (k == null) sb.Append("absent\n");
        else
        {
          sb.Append("present\n");
          foreach (string name in k.GetValueNames())
          {
            try
            {
              RegistryValueKind kind = k.GetValueKind(name);
              object val = k.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
              if (kind == RegistryValueKind.DWord)
                sb.Append("dword\t").Append(name).Append('\t').Append(Convert.ToInt32(val)).Append('\n');
              else if (kind == RegistryValueKind.String || kind == RegistryValueKind.ExpandString)
                sb.Append("string\t").Append(name).Append('\t').Append(((val as string) ?? "").Replace("\t", " ").Replace("\r", " ").Replace("\n", " ")).Append('\n');
            }
            catch { }
          }
        }
      }
      WriteTextDurableAtomic(path, sb.ToString());
    }

    static bool RestoreRegistryState(string backup)
    {
      try
      {
        string path = Path.Combine(backup, "__uninstall_registry.txt");
        if (!File.Exists(path))
        {
          Log("恢复卸载注册表失败：缺少快照文件 " + path);
          return false;
        }
        string[] lines = File.ReadAllLines(path, Encoding.UTF8);
        if (lines.Length == 0)
        {
          Log("恢复卸载注册表失败：快照为空");
          return false;
        }
        string head = lines[0].Trim();
        bool absent = head == "absent";
        if (!absent && head != "present")
        {
          Log("恢复卸载注册表失败：快照格式无效");
          return false;
        }
        // 先完整校验快照，再改动注册表：损坏快照不能先删掉当前卸载项再失败。
        List<string> kinds = new List<string>();
        List<string> names = new List<string>();
        List<string> values = new List<string>();
        for (int i = 1; i < lines.Length; i++)
        {
          if (string.IsNullOrEmpty(lines[i])) continue;
          if (absent) { Log("恢复卸载注册表失败：absent 快照不应包含值行（第 " + (i + 1) + " 行）"); return false; }
          string[] p = lines[i].Split(new char[] { '\t' }, 3);
          if (p.Length != 3) { Log("恢复卸载注册表失败：快照第 " + (i + 1) + " 行格式无效"); return false; }
          if (p[0] == "dword")
          {
            int n;
            if (!int.TryParse(p[2], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out n))
            { Log("恢复卸载注册表失败：快照第 " + (i + 1) + " 行 DWORD 无效"); return false; }
            values.Add(n.ToString(System.Globalization.CultureInfo.InvariantCulture));
          }
          else if (p[0] == "string") values.Add(p[2]);
          else { Log("恢复卸载注册表失败：快照第 " + (i + 1) + " 行类型未知"); return false; }
          kinds.Add(p[0]);
          names.Add(p[1]);
        }
        RegistryKey root = UninstallRegistryRoot();
        root.DeleteSubKeyTree(EffectiveUninstallKey(), false);
        if (absent) return true;
        using (RegistryKey k = root.CreateSubKey(EffectiveUninstallKey()))
        {
          if (k == null)
          {
            Log("恢复卸载注册表失败：无法创建注册表项");
            return false;
          }
          for (int i = 0; i < kinds.Count; i++)
          {
            if (kinds[i] == "dword") k.SetValue(names[i], int.Parse(values[i], System.Globalization.CultureInfo.InvariantCulture), RegistryValueKind.DWord);
            else k.SetValue(names[i], values[i], RegistryValueKind.String);
          }
        }
        return true;
      }
      catch (Exception ex) { Log("恢复卸载注册表失败: " + ex.Message); return false; }
    }

    static void DeleteUninstallRegistration(string dir)
    {
      try
      {
        RegistryKey root = UninstallRegistryRoot();
        using (RegistryKey k = root.OpenSubKey(EffectiveUninstallKey(), false))
        {
          if (k == null) return;
          string loc = k.GetValue("InstallLocation") as string;
          if (!string.IsNullOrEmpty(loc) && !SamePath(loc, dir))
          {
            Log("跳过卸载注册表：InstallLocation 不指向当前目录 " + loc);
            return;
          }
        }
        root.DeleteSubKeyTree(EffectiveUninstallKey(), false);
      }
      catch (Exception ex)
      {
        throw new InvalidOperationException("删除卸载注册表失败（可能缺少管理员权限）：" + ex.Message, ex);
      }
    }

    static void WriteJournal(string dir, string backup, string staging)
    {
      Directory.CreateDirectory(ServiceDir());
      string jp = JournalPath();
      if (File.Exists(jp))
        throw new InvalidOperationException("存在尚未完成的恢复日志，拒绝覆盖：" + jp);
      if (IsReparseEntry(jp))
        throw new InvalidOperationException("恢复日志路径是重解析点，拒绝写入：" + jp);
      string tmp = jp + ".d-" + Guid.NewGuid().ToString("N") + ".tmp";
      byte[] data = new UTF8Encoding(false).GetBytes(dir + "\r\n" + backup + "\r\n" + (staging ?? "") + "\r\n");
      try
      {
        using (FileStream fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
          fs.Write(data, 0, data.Length);
          fs.Flush(true); // 必须先把元数据与内容刷到磁盘，再原子改名；否则断电可能丢失/截断恢复日志
        }
        if (File.Exists(jp))
          throw new InvalidOperationException("存在尚未完成的恢复日志，拒绝覆盖：" + jp);
        File.Move(tmp, jp);
      }
      catch
      {
        TryDeleteFileQuiet(tmp);
        throw;
      }
    }

    static void AppendLineDurable(string path, string line)
    {
      byte[] data = Encoding.UTF8.GetBytes((line ?? "") + "\n");
      using (FileStream fs = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read))
      {
        fs.Write(data, 0, data.Length);
        fs.Flush(true);
      }
    }

    static bool DeleteJournal()
    {
      try
      {
        string jp = JournalPath();
        if (File.Exists(jp)) { File.SetAttributes(jp, FileAttributes.Normal); File.Delete(jp); }
        return !File.Exists(jp);
      }
      catch (Exception ex) { Log("删除恢复日志失败: " + ex.Message); return false; }
    }

    static string EnsureUniquePath(string path)
    {
      if (!File.Exists(path) && !Directory.Exists(path)) return path;
      string dir = Path.GetDirectoryName(path) ?? "";
      string name = Path.GetFileNameWithoutExtension(path);
      string ext = Path.GetExtension(path);
      for (int i = 1; i < 1000; i++)
      {
        string p = Path.Combine(dir, name + " (旧安装" + (i == 1 ? "" : i.ToString()) + ")" + ext);
        if (!File.Exists(p) && !Directory.Exists(p)) return p;
      }
      return Path.Combine(dir, name + " (旧安装-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ")" + ext);
    }

    static void AppendCreatedFile(string backup, List<string> createdFiles, HashSet<string> createdSet, string rel)
    {
      if (!createdSet.Add(rel)) return;
      createdFiles.Add(rel);
      AppendLineDurable(Path.Combine(backup, "__created.txt"), rel);
    }

    static void AppendCreatedDir(string backup, List<string> createdDirs, HashSet<string> createdDirSet, string rel)
    {
      if (string.IsNullOrEmpty(rel) || !createdDirSet.Add(rel)) return;
      createdDirs.Add(rel);
      AppendLineDurable(Path.Combine(backup, "__created_dirs.txt"), rel);
    }

    /// <summary>普通文件备份：先复制到 backup\__tmp 下的临时文件并计算哈希、记录到 __files.sha256，再原子移动到最终备份路径。
    /// 回滚时只有哈希校验通过才允许覆盖原文件；备份中途断开不会把半截备份当成原件恢复。</summary>
    static void BackupNamedFileForRollback(string src, string backup, string rel)
    {
      string tmpDir = Path.Combine(backup, "__tmp");
      Directory.CreateDirectory(tmpDir);
      string part = Path.Combine(tmpDir, Guid.NewGuid().ToString("N") + ".part");
      CopyFileDurable(src, part, true);
      File.SetAttributes(part, FileAttributes.Normal);
      string hash = Sha256File(part);
      AppendLineDurable(Path.Combine(backup, "__files.sha256"), rel + "\t" + hash);
      string b = Path.Combine(backup, rel);
      Directory.CreateDirectory(Path.GetDirectoryName(b));
      TryDeleteFileQuiet(b);
      File.Move(part, b);
    }

    static void BackupFileForRollback(string src, string backup, string rel)
    {
      BackupNamedFileForRollback(src, backup, rel);
    }

    static Dictionary<string, string> ReadBackupHashes(string backup, out bool hasManifest)
    {
      Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
      string p = Path.Combine(backup, "__files.sha256");
      hasManifest = File.Exists(p);
      if (!hasManifest) return map;
      int lineNo = 0;
      foreach (string raw in File.ReadAllLines(p, Encoding.UTF8))
      {
        lineNo++;
        string line = raw ?? "";
        if (line.Length == 0) continue;
        int tab = line.IndexOf('\t');
        if (tab <= 0 || tab >= line.Length - 1)
          throw new InvalidDataException("备份哈希清单第 " + lineNo + " 行格式无效。");
        string relText = line.Substring(0, tab);
        string rel = NormalizeRel(relText);
        string hash = line.Substring(tab + 1).Trim();
        if (rel == null || !IsHexHash(hash))
          throw new InvalidDataException("备份哈希清单第 " + lineNo + " 行内容无效。");
        if (map.ContainsKey(rel))
          throw new InvalidDataException("备份哈希清单包含重复记录：" + rel);
        map[rel] = hash.ToLowerInvariant();
      }
      return map;
    }

    // 逐级创建并登记新目录：先持久追加目录记录再创建，断电后回滚也能清理本次新建目录。
    static void EnsureDirTracked(string path, string installRoot, string backup, List<string> createdDirs, HashSet<string> createdDirSet)
    {
      if (string.IsNullOrEmpty(path)) return;
      string root = Path.GetFullPath(installRoot).TrimEnd('\\');
      string full = Path.GetFullPath(path).TrimEnd('\\');
      if (!(SamePath(full, root) || IsPathInside(full, root)))
      {
        Directory.CreateDirectory(full);
        return;
      }
      if (HasReparseComponent(root, full))
        throw new InvalidOperationException("安装目录路径包含重解析点（junction/symlink），已拒绝创建目录：" + full);
      List<string> missing = new List<string>();
      string cur = full;
      while (!Directory.Exists(cur) && !File.Exists(cur))
      {
        if (!(SamePath(cur, root) || IsPathInside(cur, root))) break;
        missing.Add(cur);
        if (SamePath(cur, root)) break;
        cur = Path.GetDirectoryName(cur) ?? "";
      }
      for (int i = missing.Count - 1; i >= 0; i--)
      {
        string m = missing[i];
        if (SamePath(m, root)) continue;
        if (!IsPathInside(m, root)) continue;
        string rel = NormalizeRel(m.Substring(root.Length).TrimStart('\\'));
        if (rel != null) AppendCreatedDir(backup, createdDirs, createdDirSet, rel);
      }
      Directory.CreateDirectory(full);
    }

    // 写入辅助文件（卸载助手/修复入口）备份标记：existed + 备份副本 SHA256，或 absent。没有标记表示本次安装未改动该文件。
    static void WriteAuxBackupMarker(string backup, string markerName, string backupName, string src, bool existed)
    {
      if (existed)
      {
        string b = Path.Combine(backup, backupName);
        string tmpDir = Path.Combine(backup, "__tmp");
        Directory.CreateDirectory(tmpDir);
        string part = Path.Combine(tmpDir, Guid.NewGuid().ToString("N") + ".part");
        CopyFileDurable(src, part, true);
        File.SetAttributes(part, FileAttributes.Normal);
        string hash = Sha256File(part);
        TryDeleteFileQuiet(b);
        File.Move(part, b);
        WriteTextDurableAtomic(Path.Combine(backup, markerName), "existed\n" + hash + "\n");
      }
      else
      {
        WriteTextDurableAtomic(Path.Combine(backup, markerName), "absent\n");
      }
    }

    static bool RestoreAuxFromBackup(string backup, string markerName, string backupName, string dest, out string failure)
    {
      failure = null;
      try
      {
        string marker = Path.Combine(backup, markerName);
        if (!File.Exists(marker)) return true; // 本次安装未改动该辅助文件（例如从服务目录自身 setup 运行时）
        string[] lines = File.ReadAllLines(marker, Encoding.UTF8);
        string state = lines.Length > 0 ? lines[0].Trim() : "";
        if (state == "existed")
        {
          string b = Path.Combine(backup, backupName);
          if (!File.Exists(b)) { failure = "备份缺少 " + backupName; return false; }
          if (lines.Length < 2 || !IsHexHash(lines[1].Trim()))
          { failure = "备份 " + backupName + " 缺少有效 SHA256 校验记录"; return false; }
          string actual = Sha256File(b);
          if (!string.Equals(actual, lines[1].Trim(), StringComparison.OrdinalIgnoreCase))
          { failure = "备份 " + backupName + " 的 SHA256 校验失败"; return false; }
          Directory.CreateDirectory(Path.GetDirectoryName(dest));
          if (File.Exists(dest)) { try { File.SetAttributes(dest, FileAttributes.Normal); } catch { } }
          CopyFileDurable(b, dest, true);
        }
        else if (state == "absent")
        {
          if (File.Exists(dest)) { File.SetAttributes(dest, FileAttributes.Normal); File.Delete(dest); }
        }
        else { failure = "辅助文件回滚标记无效：" + markerName; return false; }
        return true;
      }
      catch (Exception ex) { failure = "恢复辅助文件失败 " + dest + " :: " + ex.Message; return false; }
    }

    /// <summary>统一回滚/崩溃恢复核心：逐项统计失败，任何失败都不删日志与备份，返回 false 并给出原因。</summary>
    static bool RollbackCore(string dir, string backup, out string error)
    {
      List<string> failures = new List<string>();
      Action<string> fail = delegate(string m) { failures.Add(m); Log("回滚/恢复: " + m); };
      try
      {
        // 1. 删除本次新建文件
        string createdList = Path.Combine(backup, "__created.txt");
        if (File.Exists(createdList))
        {
          foreach (string raw in File.ReadAllLines(createdList, Encoding.UTF8))
          {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            string rel = NormalizeRel(raw);
            if (rel == null) { fail("新建文件记录无效: " + raw); continue; }
            string dest = Path.Combine(dir, rel);
            try
            {
              if (!IsPathInside(dest, dir)) { fail("新建文件路径越界: " + rel); continue; }
              if (HasReparseComponent(dir, dest)) { fail("新建文件路径包含重解析点，拒绝删除: " + rel); continue; }
              if (File.Exists(dest)) { File.SetAttributes(dest, FileAttributes.Normal); File.Delete(dest); }
            }
            catch (Exception ex) { fail("删除新建文件失败 " + rel + " :: " + ex.Message); }
          }
        }
        // 2. 恢复被覆盖/替换的原文件（备份根目录下非 __ 开头的文件按相对路径映射）
        if (Directory.Exists(backup))
        {
          bool hasBackupManifest;
          Dictionary<string, string> backupHashes = ReadBackupHashes(backup, out hasBackupManifest);
          string backupFull = Path.GetFullPath(backup).TrimEnd('\\') + "\\";
          string[] backed = Directory.GetFiles(backup, "*", SearchOption.AllDirectories);
          for (int i = 0; i < backed.Length; i++)
          {
            string full = Path.GetFullPath(backed[i]);
            if (!full.StartsWith(backupFull, StringComparison.OrdinalIgnoreCase)) continue;
            try { if ((File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0) continue; } catch { continue; }
            string rel = full.Substring(backupFull.Length);
            if (rel.StartsWith("__", StringComparison.Ordinal)) continue;
            if (hasBackupManifest)
            {
              string expectedHash;
              if (!backupHashes.TryGetValue(rel, out expectedHash))
              { fail("备份缺少完整性校验记录，拒绝覆盖原文件: " + rel); continue; }
              try
              {
                string actualHash = Sha256File(full);
                if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
                { fail("备份文件 SHA256 校验失败，拒绝覆盖原文件: " + rel); continue; }
              }
              catch (Exception ex) { fail("校验备份文件失败 " + rel + " :: " + ex.Message); continue; }
            }
            string dest = Path.Combine(dir, rel);
            try
            {
              if (!IsPathInside(dest, dir)) { fail("恢复文件路径越界: " + rel); continue; }
              if (HasReparseComponent(dir, dest)) { fail("恢复文件路径包含重解析点，拒绝写入: " + rel); continue; }
              Directory.CreateDirectory(Path.GetDirectoryName(dest));
              if (File.Exists(dest)) { try { File.SetAttributes(dest, FileAttributes.Normal); } catch { } }
              CopyFileDurable(full, dest, true);
            }
            catch (Exception ex) { fail("恢复原文件失败 " + rel + " :: " + ex.Message); }
          }
        }
        // 3. 安装清单
        string mb = Path.Combine(backup, "__manifest.tsv");
        string manifestPath = Path.Combine(dir, ManifestName);
        try
        {
          if (File.Exists(mb))
          {
            bool hasHashManifest;
            Dictionary<string, string> manifestHashes = ReadBackupHashes(backup, out hasHashManifest);
            bool verified = true;
            if (hasHashManifest)
            {
              string expectedManifestHash;
              if (!manifestHashes.TryGetValue("__manifest.tsv", out expectedManifestHash))
              { fail("安装清单备份缺少完整性校验记录"); verified = false; }
              else if (!string.Equals(Sha256File(mb), expectedManifestHash, StringComparison.OrdinalIgnoreCase))
              { fail("安装清单备份 SHA256 校验失败"); verified = false; }
            }
            if (verified)
            {
              if (HasReparseComponent(dir, manifestPath)) fail("安装清单路径包含重解析点，拒绝写入");
              else
              {
                Directory.CreateDirectory(dir);
                if (File.Exists(manifestPath)) { try { File.SetAttributes(manifestPath, FileAttributes.Normal); } catch { } }
                CopyFileDurable(mb, manifestPath, true);
              }
            }
          }
          else if (File.Exists(manifestPath))
          {
            if (HasReparseComponent(dir, manifestPath)) fail("安装清单路径包含重解析点，拒绝删除");
            else
            {
              File.SetAttributes(manifestPath, FileAttributes.Normal);
              File.Delete(manifestPath);
            }
          }
        }
        catch (Exception ex) { fail("恢复安装清单失败 :: " + ex.Message); }
        // 4. 卸载助手/修复入口副本（仅恢复本次安装实际改动且带标记的文件，并校验备份哈希）
        string auxErr;
        if (!RestoreAuxFromBackup(backup, "__helper_marker.txt", "__uninstaller.exe", UninstallerExePath(), out auxErr)) fail(auxErr);
        if (!RestoreAuxFromBackup(backup, "__setup_marker.txt", "__setup.exe", SetupExePath(), out auxErr)) fail(auxErr);
        // 5. 快捷方式
        string deskLnk = Path.Combine(DesktopDir(), AppName + ".lnk");
        string menuLnk = Path.Combine(ProgramsDir(), AppName, AppName + ".lnk");
        string scDir = Path.Combine(backup, "__shortcuts");
        if (!RestoreOneShortcut(deskLnk, scDir, "desktop", dir)) fail("恢复桌面快捷方式失败");
        if (!RestoreOneShortcut(menuLnk, scDir, "menu", dir)) fail("恢复开始菜单快捷方式失败");
        // 同时恢复桌面/开始菜单快捷方式的原始用户备份副本（.tiangong-backup），避免回滚后备份被移走导致后续无法还原用户原快捷方式
        if (!RestoreShortcutSidecar(deskLnk, scDir, "desktop")) fail("恢复桌面快捷方式原始备份失败");
        if (!RestoreShortcutSidecar(menuLnk, scDir, "menu")) fail("恢复开始菜单快捷方式原始备份失败");
        // 6. 卸载注册表
        if (!RestoreRegistryState(backup)) fail("恢复卸载注册表失败");
        // 7. 删除本次新建的空目录（按深度逆序）与新建的安装根目录
        try
        {
          List<string> createdDirs = new List<string>();
          string dl = Path.Combine(backup, "__created_dirs.txt");
          if (File.Exists(dl))
          {
            foreach (string raw in File.ReadAllLines(dl, Encoding.UTF8))
            {
              if (string.IsNullOrWhiteSpace(raw)) continue;
              string rel = NormalizeRel(raw);
              if (rel == null) { fail("新建目录记录无效: " + raw); continue; }
              createdDirs.Add(rel);
            }
          }
          createdDirs.Sort(delegate(string a, string b) { return b.Length.CompareTo(a.Length); });
          for (int i = 0; i < createdDirs.Count; i++)
          {
            string dpath = Path.Combine(dir, createdDirs[i]);
            try
            {
              if (!IsPathInside(dpath, dir)) { fail("新建目录路径越界: " + createdDirs[i]); continue; }
              if (HasReparseComponent(dir, dpath)) { fail("新建目录路径包含重解析点，拒绝删除: " + createdDirs[i]); continue; }
              if (Directory.Exists(dpath) && Directory.GetFileSystemEntries(dpath).Length == 0) Directory.Delete(dpath);
            }
            catch (Exception ex) { fail("删除新建空目录失败 " + createdDirs[i] + " :: " + ex.Message); }
          }
          if (File.Exists(Path.Combine(backup, "__created_root.txt")) && Directory.Exists(dir))
          {
            try
            {
              if (HasReparseComponent(dir, dir)) { fail("新建安装目录是重解析点，拒绝删除: " + dir); }
              else if (Directory.GetFileSystemEntries(dir).Length == 0) Directory.Delete(dir);
              else fail("新建安装目录在回滚后仍包含未跟踪内容: " + dir);
            }
            catch (Exception ex) { fail("删除新建安装目录失败 :: " + ex.Message); }
          }
        }
        catch (Exception ex) { fail("清理新建空目录失败 :: " + ex.Message); }
      }
      catch (Exception ex) { fail("回滚核心异常: " + ex.Message); }
      error = failures.Count == 0 ? null : string.Join("; ", failures.ToArray());
      return failures.Count == 0;
    }

    public static string LastRecoveryError = "";

    /// <summary>上次安装被强制终止/断电后，下次启动时按日志回滚；恢复不完整时保留日志与备份并返回 false，调用方必须停止本次安装/卸载。</summary>
    public static bool RecoverPendingInstall()
    {
      LastRecoveryError = "";
      string jp = JournalPath();
      if (!File.Exists(jp)) return true;
      try
      {
        // 读取任何恢复日志之前先验证并重建服务目录安全边界（全用户模式会校验所有者、拒绝重解析点、清空旧 ACE）
        PrepareServiceDirectory();
        string[] lines = File.ReadAllLines(jp, Encoding.UTF8);
        if (lines.Length < 2)
        {
          LastRecoveryError = "恢复日志已损坏（内容不完整），已保留日志与备份现场：" + jp;
          Log(LastRecoveryError + "，请管理员检查后再继续");
          TryDeleteEmptyWorkRoot();
          return false;
        }
        string dir;
        try { dir = NormalizeDir(lines[0]); }
        catch (Exception ex)
        {
          LastRecoveryError = "恢复日志已损坏（安装目录无效）：" + ex.Message + "；已保留日志与备份现场：" + jp;
          Log(LastRecoveryError);
          TryDeleteEmptyWorkRoot();
          return false;
        }
        string backupRaw = lines[1];
        string stagingRaw = lines.Length >= 3 ? lines[2] : "";
        string backupFull;
        if (!IsServiceWorkChild(backupRaw, "backup-", out backupFull))
        {
          // 备份路径声称位于服务目录 work\backup-* 但目录缺失、被替换成文件/重解析点或名称损坏：fail-closed，保留日志与现场。
          if (LooksLikeServiceWorkChild(backupRaw, "backup-"))
          {
            LastRecoveryError = "恢复日志指向的备份目录缺失或无效，已保留恢复日志与现场：" + jp + "（备份路径：" + backupRaw + "）";
            Log(LastRecoveryError);
            TryDeleteEmptyWorkRoot();
            return false;
          }
          // 仅兼容旧版安装器遗留在 %TEMP% 的合法日志格式；其余任意/损坏路径同样 fail-closed，不静默丢弃恢复现场。
          if (!IsLegacyTempBackupPath(backupRaw))
          {
            LastRecoveryError = "恢复日志已损坏（备份路径无效），已保留恢复日志与现场：" + jp + "（备份路径：" + backupRaw + "）";
            Log(LastRecoveryError);
            TryDeleteEmptyWorkRoot();
            return false;
          }
          Log("忽略旧版 %TEMP% 恢复日志（备份位于旧临时目录）：" + backupRaw);
          if (!DeleteJournal())
          {
            LastRecoveryError = "旧版恢复日志已忽略但无法删除：" + jp;
            Log(LastRecoveryError);
            return false;
          }
          TryDeleteEmptyWorkRoot();
          return true;
        }
        if (!string.IsNullOrEmpty(stagingRaw))
        {
          string sf;
          if (IsServiceWorkChild(stagingRaw, "stage-", out sf))
          { try { Directory.Delete(sf, true); } catch (Exception ex) { Log("清理暂存目录失败: " + ex.Message); } }
          else Log("忽略无效暂存目录（不在服务目录 work 下）：" + stagingRaw);
        }
        string err;
        if (RollbackCore(dir, backupFull, out err))
        {
          Log("已恢复上次中断的安装: " + dir);
          // 提交顺序必须是先删除恢复日志、再清理备份：若在两者之间断电或日志删除失败，
          // 下次仍能凭完整日志与备份幂等重跑恢复；反向顺序会留下“日志存在但备份已删”的永久 fail-closed 卡死状态。
          if (!DeleteJournal())
          {
            LastRecoveryError = "恢复已完成但无法删除恢复日志（备份已保留）：" + jp;
            Log(LastRecoveryError);
            return false;
          }
          bool backupGone = !Directory.Exists(backupFull);
          if (!backupGone)
          {
            try { Directory.Delete(backupFull, true); backupGone = !Directory.Exists(backupFull); }
            catch (Exception ex) { Log("删除恢复备份失败: " + ex.Message); }
          }
          if (!backupGone) Log("恢复完成并已删除恢复日志，但备份目录未能清理（可稍后手动删除）: " + backupFull);
          TryDeleteEmptyWorkRoot();
          return true;
        }
        LastRecoveryError = "恢复中断安装未完整完成，已保留回滚日志与备份: " + dir + " :: " + err;
        Log(LastRecoveryError);
        return false;
      }
      catch (Exception ex)
      {
        LastRecoveryError = "恢复中断安装失败，已保留恢复日志与现场: " + ex.Message;
        Log(LastRecoveryError);
        TryDeleteEmptyWorkRoot();
        return false;
      }
    }
    // ---------- Install ----------
    static string RelativeToDir(string dir, string full)
    {
      try
      {
        string root = Path.GetFullPath(dir).TrimEnd('\\');
        string f = Path.GetFullPath(full);
        if (!f.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase)) return null;
        return NormalizeRel(f.Substring(root.Length + 1));
      }
      catch { return null; }
    }

    public static void Install(string rawDir, bool desktopShortcut, bool repairMode, Action<string, int> progress)
    {
      if (AllUsersMode && !IsAdministrator())
        throw new InvalidOperationException("全用户安装需要管理员权限，请右键以管理员身份运行安装程序后再使用 --all-users。");
      EnsureSingleInstance();
      if (!RecoverPendingInstall())
        throw new InvalidOperationException("上次中断的安装尚未恢复完成，已停止本次安装："
          + (string.IsNullOrEmpty(LastRecoveryError) ? "请处理恢复日志后重试。" : LastRecoveryError));
      string dir = NormalizeDir(rawDir);
      Log("开始安装: " + dir + " desktop=" + desktopShortcut + " repair=" + repairMode);
      if (File.Exists(dir)) throw new InvalidOperationException("该路径是一个文件，请选择文件夹。");
      bool dirExists = Directory.Exists(dir);
      if (dirExists && HasReparseComponent(dir, dir))
        throw new InvalidOperationException("安装位置不能是重解析点（junction/symlink），已拒绝安装：" + dir);
      string manifestPath = Path.Combine(dir, ManifestName);
      InstallManifest oldManifest = null;
      bool legacy = IsLegacyUpgradeDir(dir);
      if (dirExists)
      {
        if (File.Exists(manifestPath))
        {
          try { oldManifest = ReadManifest(manifestPath); }
          catch (Exception ex) { throw new InvalidOperationException("现有安装清单损坏，已取消安装：" + ex.Message); }
        }
        else if (!legacy && HasNonEmptyContent(dir))
        {
          throw new InvalidOperationException("目标文件夹非空，请选择空文件夹或新文件夹。");
        }
      }
      // 记录旧安装位置与旧清单（用于换目录时迁移用户脚本与清理旧官方文件）；必须在写入前读取，避免被后续注册表更新覆盖。
      string prevDir = ReadInstallLocation();
      bool relocating = false;
      InstallManifest prevManifest = null;
      if (!repairMode && !string.IsNullOrEmpty(prevDir) && !SamePath(prevDir, dir) && Directory.Exists(prevDir) && File.Exists(Path.Combine(prevDir, ManifestName)))
      {
        try
        {
          prevManifest = ReadManifest(Path.Combine(prevDir, ManifestName));
          relocating = true;
        }
        catch (Exception ex) { Log("读取旧安装清单失败，跳过脚本迁移: " + ex.Message); }
      }
      EnsureAppNotRunning();
      if (progress != null) progress("正在检查磁盘空间…", 2);

      // 暂存与备份统一放在服务目录 work 下（不依赖 %TEMP%）
      string workRoot = WorkRoot();
      string staging = Path.Combine(workRoot, "stage-" + Guid.NewGuid().ToString("N"));
      string backup = Path.Combine(workRoot, "backup-" + Guid.NewGuid().ToString("N"));
      List<string> createdFiles = new List<string>();
      HashSet<string> createdFileSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
      List<string> createdDirs = new List<string>();
      HashSet<string> createdDirSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
      bool rollbackNeeded = false;
      bool journalWritten = false;
      bool dirCreatedNow = false;
      bool helperExistedBefore = false;
      bool setupWillChange = false;
      bool setupExistedBefore = false;
      try
      {
        PrepareServiceDirectory();
        // 解包前先读取内嵌清单估算体积并预检目标盘/服务工作区；工作区也保存回滚备份，按 2 倍 payload + 16 MB 预留
        long estimatedBytes = EstimatePayloadBytes();
        CheckDiskSpacePreflight(dir, workRoot, estimatedBytes);
#if DEV_TOOLS
        if (string.Equals(Environment.GetEnvironmentVariable("TIANGONG_TEST_FAULT"), "low-disk", StringComparison.OrdinalIgnoreCase))
          throw new InvalidOperationException("磁盘剩余空间不足，请清理后重试。");
#endif
        long payloadBytes;
        try { payloadBytes = ExtractPayloadToStaging(staging, progress); }
        catch (IOException ex)
        {
          throw new InvalidOperationException("解压安装包失败：服务工作区写入失败或磁盘空间不足（" + ex.Message + "）。请清理磁盘空间后重试。", ex);
        }
        catch (UnauthorizedAccessException ex)
        {
          throw new InvalidOperationException("解压安装包失败：无法写入服务工作区（" + ex.Message + "）。请检查服务目录权限后重试。", ex);
        }
        // 解包后再核验一次实际体积（防止极端情况下估算与实际不一致）
        CheckDiskSpacePreflight(dir, workRoot, payloadBytes);

        List<string> payloadFiles = new List<string>();
        string stagingFull = Path.GetFullPath(staging).TrimEnd('\\') + "\\";
        string[] staged = Directory.GetFiles(staging, "*", SearchOption.AllDirectories);
        for (int i = 0; i < staged.Length; i++)
        {
          string full = Path.GetFullPath(staged[i]);
          string rel = NormalizeRel(full.Substring(stagingFull.Length));
          if (rel != null) payloadFiles.Add(rel);
        }
        payloadFiles.Sort(StringComparer.OrdinalIgnoreCase);
        if (payloadFiles.Count == 0) throw new InvalidOperationException("安装包内容为空。");
        if (!payloadFiles.Contains(AppExe)) throw new InvalidOperationException("安装包中缺少 " + AppExe);

        // 换目录迁移计划：旧脚本库中“用户新增或相对旧清单已修改”的文件，复制到新目录并覆盖同名模板脚本。
        List<string> migrateRels = new List<string>();
        HashSet<string> preserveInPayload = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (relocating)
        {
          string oldScriptRoot = Path.Combine(prevDir, "脚本库");
          if (Directory.Exists(oldScriptRoot) && (File.GetAttributes(oldScriptRoot) & FileAttributes.ReparsePoint) == 0)
          {
            string oldRootFull = Path.GetFullPath(oldScriptRoot).TrimEnd('\\');
            string oldRootPrefix = oldRootFull + "\\";
            Stack<string> dirs = new Stack<string>();
            HashSet<string> visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            dirs.Push(oldRootFull);
            visited.Add(oldRootFull);
            while (dirs.Count > 0)
            {
              string cur = dirs.Pop();
              string[] files;
              try { files = Directory.GetFiles(cur); } catch (Exception ex) { Log("遍历旧脚本目录失败: " + cur + " :: " + ex.Message); files = new string[0]; }
              Array.Sort(files, StringComparer.OrdinalIgnoreCase);
              for (int i = 0; i < files.Length; i++)
              {
                string f = Path.GetFullPath(files[i]);
                if (!f.StartsWith(oldRootPrefix, StringComparison.OrdinalIgnoreCase)) continue;
                try { if ((File.GetAttributes(f) & FileAttributes.ReparsePoint) != 0) continue; } catch { continue; }
                string sub = f.Substring(oldRootFull.Length).TrimStart('\\');
                string rel = NormalizeRel("脚本库\\" + sub);
                if (rel == null) continue;
                bool userOwned = true;
                string oldHash;
                if (prevManifest != null && prevManifest.Files.TryGetValue(rel, out oldHash))
                {
                  try { if (string.Equals(Sha256File(f), oldHash, StringComparison.OrdinalIgnoreCase)) userOwned = false; } catch { }
                }
                if (userOwned)
                {
                  migrateRels.Add(rel);
                  preserveInPayload.Add(rel);
                }
              }
              string[] subs;
              try { subs = Directory.GetDirectories(cur); } catch { subs = new string[0]; }
              for (int i = 0; i < subs.Length; i++)
              {
                string d = Path.GetFullPath(subs[i]);
                if (!IsPathInside(d, oldRootFull)) continue;
                try { if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) continue; } catch { continue; }
                if (visited.Add(d)) dirs.Push(d);
              }
            }
            migrateRels.Sort(StringComparer.OrdinalIgnoreCase);
          }
        }

        // 判断每个脚本是否需要写入：用户修改过的脚本保留，未修改的官方脚本随版本更新；旧目录迁移来的用户版本优先于模板。
        // 无清单旧版目录用内置历史模板哈希基线识别未修改的旧官方脚本；有清单升级同时参考旧清单。
        Dictionary<string, SortedSet<string>> legacyBaseline = LoadLegacyBaseline();
        Dictionary<string, bool> writeMap = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        int preservedScripts = 0;
        for (int i = 0; i < payloadFiles.Count; i++)
        {
          string rel = payloadFiles[i];
          string dest = Path.Combine(dir, rel);
          bool isScript = rel.StartsWith("脚本库\\", StringComparison.OrdinalIgnoreCase);
          bool write = true;
          if (isScript && File.Exists(dest) && !repairMode)
          {
            string oldHash = null;
            if (oldManifest != null) oldManifest.Files.TryGetValue(rel, out oldHash);
            string curHash = Sha256File(dest);
            if (oldHash != null && string.Equals(oldHash, curHash, StringComparison.OrdinalIgnoreCase))
              write = true;
            else if (oldHash == null)
            {
              string subKey = rel.Substring("脚本库\\".Length).Replace('\\', '/');
              SortedSet<string> known;
              write = legacyBaseline.TryGetValue(subKey, out known) && known.Contains(curHash.ToLowerInvariant());
            }
            else
              write = false;
          }
          if (isScript && preserveInPayload.Contains(rel)) write = false;
          writeMap[rel] = write;
          if (!write) preservedScripts++;
        }

        // 写前预检：任何待写入/待删除路径经过 junction/symlink 都在修改系统前直接拒绝（避免高权限安装越界写）。
        foreach (string rel in payloadFiles)
        {
          if (!writeMap[rel]) continue;
          string dest = Path.Combine(dir, rel);
          if (HasReparseComponent(dir, dest))
            throw new InvalidOperationException("安装目标包含重解析点（junction/symlink），已拒绝写入：" + dest);
        }
        if (HasReparseComponent(dir, manifestPath))
          throw new InvalidOperationException("安装清单路径包含重解析点（junction/symlink），已拒绝安装：" + manifestPath);
        string legacyRelCheck = "脚本库\\.tg-legacy-hashes.tsv";
        if (HasReparseComponent(dir, Path.Combine(dir, legacyRelCheck)))
          throw new InvalidOperationException("脚本库元数据路径包含重解析点（junction/symlink），已拒绝安装：" + Path.Combine(dir, legacyRelCheck));

        Directory.CreateDirectory(backup);
        string manifestBackup = Path.Combine(backup, "__manifest.tsv");
        if (File.Exists(manifestPath)) BackupNamedFileForRollback(manifestPath, backup, "__manifest.tsv");

        // 卸载助手与修复安装入口放在安装目录之外，卸载时才能真正同步删除整个安装目录
        string uninstPath = UninstallerExePath();
        string setupPath = SetupExePath();
        if (IsPathInside(uninstPath, dir) || IsPathInside(setupPath, dir) || SamePath(Path.GetDirectoryName(uninstPath), dir))
          throw new InvalidOperationException("请选择其他文件夹：该位置与安装程序/卸载程序目录冲突。");
        // 修改前先备份并记录回滚标记与哈希；若从服务目录的 setup.exe 自身运行，不覆盖 setup 也不写其回滚标记
        helperExistedBefore = File.Exists(uninstPath);
        WriteAuxBackupMarker(backup, "__helper_marker.txt", "__uninstaller.exe", uninstPath, helperExistedBefore);
        setupWillChange = !SamePath(SelfPath, setupPath);
        if (setupWillChange)
        {
          setupExistedBefore = File.Exists(setupPath);
          WriteAuxBackupMarker(backup, "__setup_marker.txt", "__setup.exe", setupPath, setupExistedBefore);
        }
        BackupRegistryState(backup);
        // 在写恢复日志和修改任何文件之前先快照快捷方式本体与原有侧边备份：
        // 这样载荷/清单写入中途失败时，回滚能按明确状态还原或清理，不会误删安装前已存在的快捷方式。
        string deskLnk = Path.Combine(DesktopDir(), AppName + ".lnk");
        string menuDir = Path.Combine(ProgramsDir(), AppName);
        string menuLnk = Path.Combine(menuDir, AppName + ".lnk");
        string shortcutSnapshotDir = Path.Combine(backup, "__shortcuts");
        SnapshotShortcut(deskLnk, shortcutSnapshotDir, "desktop");
        SnapshotShortcut(menuLnk, shortcutSnapshotDir, "menu");
        SnapshotShortcutSidecar(deskLnk, shortcutSnapshotDir, "desktop");
        SnapshotShortcutSidecar(menuLnk, shortcutSnapshotDir, "menu");
        bool willCreateRoot = !Directory.Exists(dir);
        if (willCreateRoot)
        {
          // 先持久记录“安装根目录将由本次安装创建”，再创建目录，避免断电时目录已建但回滚清单无记录。
          WriteTextDurableAtomic(Path.Combine(backup, "__created_root.txt"), "1");
        }
        // 先落盘恢复日志，再开始修改安装目录与注册表；即使断电或进程被强杀，下次启动也能自动回滚
        WriteJournal(dir, backup, staging);
        journalWritten = true;
        rollbackNeeded = true;
        if (willCreateRoot)
        {
          Directory.CreateDirectory(dir);
          dirCreatedNow = true;
        }

        int migratedScripts = 0;
        if (migrateRels.Count > 0)
        {
          if (progress != null) progress("正在迁移旧目录的用户脚本…", 46);
          for (int i = 0; i < migrateRels.Count; i++)
          {
            string rel = migrateRels[i];
            string srcOld = Path.Combine(prevDir, rel);
            if (!File.Exists(srcOld)) continue;
            string dst = Path.Combine(dir, rel);
            string relOut = rel;
            if (File.Exists(dst))
            {
              bool same = false;
              try { same = string.Equals(Sha256File(dst), Sha256File(srcOld), StringComparison.OrdinalIgnoreCase); } catch { }
              if (same) { migratedScripts++; continue; }
              dst = EnsureUniquePath(dst);
              relOut = RelativeToDir(dir, dst);
              if (relOut == null) continue;
            }
            if (HasReparseComponent(dir, dst))
              throw new InvalidOperationException("迁移目标路径包含重解析点（junction/symlink），已拒绝写入：" + dst);
            EnsureDirTracked(Path.GetDirectoryName(dst), dir, backup, createdDirs, createdDirSet);
            // 先持久登记新建文件，再复制；断电后回滚会删除半成品副本
            AppendCreatedFile(backup, createdFiles, createdFileSet, relOut);
            CopyFileDurable(srcOld, dst, true);
            migratedScripts++;
            Log("迁移旧目录用户脚本: " + rel + (relOut != rel ? " -> " + relOut : ""));
          }
        }

        int step = 0;
        int totalSteps = payloadFiles.Count + 2;
        InstallManifest newManifest = new InstallManifest();
        newManifest.Version = AppVersion;

        for (int i = 0; i < payloadFiles.Count; i++)
        {
          string rel = payloadFiles[i];
          string src = Path.Combine(staging, rel);
          string dest = Path.Combine(dir, rel);
          bool write = writeMap[rel];
          if (write)
          {
            if (HasReparseComponent(dir, dest))
              throw new InvalidOperationException("安装目标路径包含重解析点（junction/symlink），已拒绝写入：" + dest);
            bool destExisted = File.Exists(dest);
            if (destExisted) BackupFileForRollback(dest, backup, rel);
            EnsureDirTracked(Path.GetDirectoryName(dest), dir, backup, createdDirs, createdDirSet);
            if (!destExisted)
            {
              // 先持久登记“本次新建”，再写入文件，避免断电后漏回滚
              AppendCreatedFile(backup, createdFiles, createdFileSet, rel);
            }
            else { try { File.SetAttributes(dest, FileAttributes.Normal); } catch { } }
            CopyFileDurable(src, dest, true);
            newManifest.Files[rel] = Sha256File(dest);
          }
          step++;
          if (progress != null)
          {
            string status = write ? ("正在安装 " + Path.GetFileName(rel) + "…") : ("已保留用户脚本 " + Path.GetFileName(rel));
            progress(status, 50 + (int)(step * 32L / totalSteps));
          }
        }

        // 写入精简卸载助手与修复安装入口副本（都在安装目录之外，回滚时按标记与备份哈希恢复）
        byte[] uninstBytes;
        using (Stream us = Assembly.GetExecutingAssembly().GetManifestResourceStream(UninstallerResource))
        {
          if (us == null) throw new InvalidOperationException("安装包缺少卸载程序资源。");
          using (MemoryStream ms = new MemoryStream()) { us.CopyTo(ms); uninstBytes = ms.ToArray(); }
        }
        if (helperExistedBefore) { try { File.SetAttributes(uninstPath, FileAttributes.Normal); } catch { } }
        Directory.CreateDirectory(Path.GetDirectoryName(uninstPath));
        WriteAllBytesDurable(uninstPath, uninstBytes);
        if (setupWillChange)
        {
          if (setupExistedBefore) { try { File.SetAttributes(setupPath, FileAttributes.Normal); } catch { } }
          Directory.CreateDirectory(Path.GetDirectoryName(setupPath));
          CopyFileDurable(SelfPath, setupPath, true);
        }
        step++;
        if (progress != null) progress("正在登记安装清单…", 50 + (int)(step * 32L / totalSteps));

        // 清理旧版本中已经移除、且未被用户修改的官方文件；清理会删掉不在当前载荷里的旧 .tg-legacy-hashes.tsv，
        // 因此先读取已有历史哈希表，后面与当前旧清单/内置基线合并，支持连续跨版本升级而不丢失更早版本的模板哈希。
        string legacyRel = "脚本库\\.tg-legacy-hashes.tsv";
        string legacyPath = Path.Combine(dir, legacyRel);
        Dictionary<string, SortedSet<string>> legacyEntries = new Dictionary<string, SortedSet<string>>(StringComparer.OrdinalIgnoreCase);
        if (File.Exists(legacyPath))
        {
          if (HasReparseComponent(dir, legacyPath))
            throw new InvalidOperationException("脚本库历史哈希表是重解析点，已拒绝安装：" + legacyPath);
          try
          {
            foreach (string raw in File.ReadAllLines(legacyPath, Encoding.UTF8))
            {
              string lrel, lhash;
              if (TryParseLegacyHashLine(raw, out lrel, out lhash)) AddLegacyHash(legacyEntries, lrel, lhash);
            }
          }
          catch (Exception ex) { Log("读取已有旧版脚本哈希表失败，将按当前清单/内置基线重建: " + ex.Message); }
        }
        if (oldManifest != null)
        {
          HashSet<string> current = new HashSet<string>(payloadFiles, StringComparer.OrdinalIgnoreCase);
          foreach (KeyValuePair<string, string> kv in oldManifest.Files)
          {
            string rel = kv.Key;
            if (current.Contains(rel)) continue;
            string dest = Path.Combine(dir, rel);
            if (!IsPathInside(dest, dir) || !File.Exists(dest)) continue;
            if (HasReparseComponent(dir, dest)) { Log("跳过包含重解析点的旧文件清理: " + rel); continue; }
            try
            {
              if (string.Equals(Sha256File(dest), kv.Value, StringComparison.OrdinalIgnoreCase))
              {
                BackupFileForRollback(dest, backup, rel);
                File.SetAttributes(dest, FileAttributes.Normal);
                File.Delete(dest);
                Log("移除旧版官方文件: " + rel);
              }
            }
            catch (Exception ex) { Log("清理旧文件失败 " + rel + " :: " + ex.Message); }
          }
        }

        // 记录旧版官方脚本模板哈希（累积合并内置历史基线 + 已有哈希表 + 旧清单/迁移前清单），
        // 供首次启动时认领“旧版播种但无 .tg-seeded.tsv 记录”的用户副本；无清单旧版目录也能获得历史基线。
        InstallManifest legacySource = relocating && prevManifest != null ? prevManifest : oldManifest;
        bool hadInstallContext = dirExists && (oldManifest != null || legacy);
        bool shouldWriteLegacy = legacySource != null || hadInstallContext || legacyEntries.Count > 0;
        if (shouldWriteLegacy)
        {
          foreach (KeyValuePair<string, SortedSet<string>> kv in LoadLegacyBaseline())
            foreach (string h in kv.Value) AddLegacyHash(legacyEntries, kv.Key, h);
          if (legacySource != null)
          {
            string scriptPrefix = "脚本库\\";
            foreach (KeyValuePair<string, string> kv in legacySource.Files)
            {
              if (!kv.Key.StartsWith(scriptPrefix, StringComparison.OrdinalIgnoreCase)) continue;
              string sub = kv.Key.Substring(scriptPrefix.Length);
              string fileName = Path.GetFileName(sub);
              if (fileName.StartsWith(".", StringComparison.Ordinal)) continue; // 跳过播种表/墓碑/历史哈希等元数据
              string key = sub.Replace('\\', '/');
              if (key.Length > 0 && IsHexHash(kv.Value)) AddLegacyHash(legacyEntries, key, kv.Value);
            }
          }
          if (legacyEntries.Count > 0)
          {
            bool legacyExisted = File.Exists(legacyPath);
            if (legacyExisted) BackupFileForRollback(legacyPath, backup, legacyRel);
            EnsureDirTracked(Path.GetDirectoryName(legacyPath), dir, backup, createdDirs, createdDirSet);
            StringBuilder lsb = new StringBuilder();
            foreach (string relKey in (new List<string>(legacyEntries.Keys)).OrderBy(x => x, StringComparer.Ordinal))
            {
              foreach (string h in legacyEntries[relKey].OrderBy(x => x, StringComparer.Ordinal))
                lsb.Append(relKey).Append('\t').Append(h).Append('\n');
            }
            if (!legacyExisted) AppendCreatedFile(backup, createdFiles, createdFileSet, legacyRel);
            WriteAllBytesDurable(legacyPath, new UTF8Encoding(false).GetBytes(lsb.ToString()));
            newManifest.Files[legacyRel] = Sha256File(legacyPath);
          }
        }

        WriteManifest(manifestPath, newManifest);
        if (progress != null) progress("正在配置快捷方式…", 88);

        try
        {
          if (desktopShortcut) InstallShortcut(deskLnk, Path.Combine(dir, AppExe), dir, prevDir);
          InstallShortcut(menuLnk, Path.Combine(dir, AppExe), dir, prevDir);
          // 换目录且不创建桌面快捷方式时，移除旧目录遗留的桌面快捷方式并恢复用户原备份
          if (!desktopShortcut && relocating) RemoveShortcutIfOurs(deskLnk, prevDir);
        }
        catch
        {
          RestoreOneShortcut(deskLnk, shortcutSnapshotDir, "desktop", dir);
          RestoreOneShortcut(menuLnk, shortcutSnapshotDir, "menu", dir);
          RestoreShortcutSidecar(deskLnk, shortcutSnapshotDir, "desktop");
          RestoreShortcutSidecar(menuLnk, shortcutSnapshotDir, "menu");
          throw;
        }

        if (progress != null) progress("正在写入卸载信息…", 95);
        long sizeBytes = 0;
        foreach (KeyValuePair<string, string> kv in newManifest.Files)
        {
          try { sizeBytes += new FileInfo(Path.Combine(dir, kv.Key)).Length; } catch { }
        }
        long sizeKb = Math.Max(1, sizeBytes / 1024);
        using (RegistryKey k = UninstallRegistryRoot().CreateSubKey(EffectiveUninstallKey()))
        {
          k.SetValue("DisplayName", AppName);
          k.SetValue("DisplayVersion", AppVersion);
          k.SetValue("Publisher", Publisher);
          k.SetValue("InstallLocation", dir);
          k.SetValue("DisplayIcon", Path.Combine(dir, AppExe) + ",0");
          k.SetValue("UninstallString", "\"" + uninstPath + "\" --uninstall");
          k.SetValue("QuietUninstallString", "\"" + uninstPath + "\" --silent-uninstall " + "\"" + dir + "\"");
          // 在系统「已安装的应用」中提供“修改/修复”入口：打开安装向导并预选修复安装
          k.SetValue("ModifyPath", "\"" + setupPath + "\" " + (AllUsersMode ? "--all-users " : "") + "--repair-ui " + QuoteArg(dir));
          try { k.DeleteValue("NoModify", false); k.DeleteValue("NoRepair", false); } catch { }
          k.SetValue("EstimatedSize", (int)Math.Min(int.MaxValue, sizeKb), RegistryValueKind.DWord);
          k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
          k.SetValue("InstallSource", Path.GetDirectoryName(SelfPath) ?? "");
          k.SetValue("URLInfoAbout", ProjectUrl);
          k.SetValue("HelpLink", ProjectUrl);
          k.SetValue("Comments", "天工 · 自动化工作台");
          k.SetValue("TianGongScope", AllUsersMode ? "all" : "user", RegistryValueKind.String);
        }

#if DEV_TOOLS
        if (string.Equals(Environment.GetEnvironmentVariable("TIANGONG_TEST_FAULT"), "after-registry", StringComparison.OrdinalIgnoreCase))
          throw new InvalidOperationException("模拟测试故障：注册表写入后中断");
#endif

        if (!DeleteJournal())
          throw new InvalidOperationException("安装已完成但无法删除恢复日志，将按未完成处理并保留备份：" + JournalPath());
        rollbackNeeded = false;

        // 提交完成后再清理旧位置的官方文件（用户文件保留）：即使这里失败或中途断电，新安装与旧目录都可继续使用，
        // 不会出现“旧目录已删但注册表回滚到旧目录”的不可恢复状态。
        if (relocating && Directory.Exists(prevDir) && File.Exists(Path.Combine(prevDir, ManifestName)))
        {
          try
          {
            int kept;
            RemoveManifestFiles(prevDir, null, out kept);
            Log("已清理旧安装目录: " + prevDir + " 保留用户文件=" + kept);
          }
          catch (Exception ex) { Log("清理旧安装目录失败（新安装已成功，可在旧目录手动删除残留官方文件）: " + ex.Message); }
        }

        Log("安装完成: " + dir + " 文件=" + newManifest.Files.Count + " 保留用户脚本=" + preservedScripts + " 迁移用户脚本=" + migratedScripts + " 修复=" + repairMode);
        if (progress != null)
        {
          string doneMsg = "安装完成";
          if (migratedScripts > 0) doneMsg += "，已迁移 " + migratedScripts + " 个用户脚本";
          if (preservedScripts > 0) doneMsg += (migratedScripts > 0 ? "，保留 " : "，已保留 ") + preservedScripts + " 个用户脚本";
          progress(doneMsg, 100);
        }
      }
      catch (Exception ex)
      {
        Log("安装失败: " + ex.Message);
        if (rollbackNeeded)
        {
          string rbErr;
          if (RollbackCore(dir, backup, out rbErr))
          {
            Log("已回滚未完成的安装。");
            if (!DeleteJournal()) Log("回滚完成但删除恢复日志失败，已保留备份: " + backup);
          }
          else
          {
            // 任何回滚失败都不能删日志与备份，留给下一次启动重试恢复
            Log("回滚未完整完成，已保留恢复日志与备份: " + rbErr);
          }
        }
        else if (dirCreatedNow && Directory.Exists(dir))
        {
          try { if (Directory.GetFileSystemEntries(dir).Length == 0) Directory.Delete(dir); } catch { }
        }
        throw;
      }
      finally
      {
        try { if (Directory.Exists(staging)) Directory.Delete(staging, true); } catch { }
        // 仅当恢复日志已消失（安装成功或回滚完整完成）才清理备份；否则留给下次启动自动恢复
        try { if (Directory.Exists(backup) && (!journalWritten || !File.Exists(JournalPath()))) Directory.Delete(backup, true); } catch { }
        TryDeleteEmptyWorkRoot();
      }
    }
    // ---------- Remove by manifest ----------
    static void EnsureNoReparseTree(string root)
    {
      if (string.IsNullOrEmpty(root)) return;
      if (HasReparseComponent(root, root))
        throw new InvalidOperationException("安装目录是重解析点（junction/symlink），已拒绝卸载：" + root);
      if (!Directory.Exists(root)) return;
      Stack<string> stack = new Stack<string>();
      stack.Push(Path.GetFullPath(root).TrimEnd('\\'));
      while (stack.Count > 0)
      {
        string cur = stack.Pop();
        FileAttributes attr;
        try { attr = File.GetAttributes(cur); } catch (Exception ex) { throw new InvalidOperationException("无法读取目录条目属性：" + cur + " :: " + ex.Message); }
        if ((attr & FileAttributes.ReparsePoint) != 0)
          throw new InvalidOperationException("安装目录内包含重解析点（junction/symlink），已拒绝卸载并保留现场：" + cur);
        if ((attr & FileAttributes.Directory) != 0)
        {
          string[] entries;
          try { entries = Directory.GetFileSystemEntries(cur); } catch (Exception ex) { throw new InvalidOperationException("无法枚举安装目录：" + cur + " :: " + ex.Message); }
          for (int i = 0; i < entries.Length; i++) stack.Push(entries[i]);
        }
      }
    }

    static void DeleteEmptyDirectoriesSafe(string root)
    {
      if (!Directory.Exists(root) || HasReparseComponent(root, root)) return;
      List<string> dirs = new List<string>();
      Stack<string> stack = new Stack<string>();
      stack.Push(Path.GetFullPath(root).TrimEnd('\\'));
      while (stack.Count > 0)
      {
        string cur = stack.Pop();
        FileAttributes attr;
        try { attr = File.GetAttributes(cur); } catch { continue; }
        if ((attr & FileAttributes.ReparsePoint) != 0 || (attr & FileAttributes.Directory) == 0) continue;
        string[] subs;
        try { subs = Directory.GetDirectories(cur); } catch { continue; }
        for (int i = 0; i < subs.Length; i++)
        {
          try
          {
            FileAttributes sa = File.GetAttributes(subs[i]);
            if ((sa & FileAttributes.ReparsePoint) != 0) continue; // 绝不进入重解析子目录
          }
          catch { continue; }
          dirs.Add(subs[i]);
          stack.Push(subs[i]);
        }
      }
      dirs.Sort(delegate(string a, string b) { return b.Length.CompareTo(a.Length); });
      for (int i = 0; i < dirs.Count; i++)
      {
        try { if (Directory.GetFileSystemEntries(dirs[i]).Length == 0) Directory.Delete(dirs[i]); } catch { }
      }
      try { if (Directory.GetFileSystemEntries(root).Length == 0) Directory.Delete(root); } catch { }
    }

    static int RemoveManifestFiles(string dir, Action<string, int> progress, out int preserved, bool deleteManifest = true)
    {
      preserved = 0;
      EnsureNoReparseTree(dir);
      string manifestPath = Path.Combine(dir, ManifestName);
      if (!File.Exists(manifestPath)) throw new InvalidOperationException("找不到安装清单，无法确认文件归属，已取消卸载。");
      InstallManifest m = ReadManifest(manifestPath);
      List<string> keys = new List<string>(m.Files.Keys);
      keys.Sort(StringComparer.OrdinalIgnoreCase);
      int total = keys.Count + 1;
      int done = 0;
      for (int i = 0; i < keys.Count; i++)
      {
        string rel = keys[i];
        string dest = Path.Combine(dir, rel);
        if (IsPathInside(dest, dir) && File.Exists(dest))
        {
          if (HasReparseComponent(dir, dest))
            throw new InvalidOperationException("安装清单目标路径经过重解析点（junction/symlink），已拒绝删除并保留现场：" + rel);
          try
          {
            if (string.Equals(Sha256File(dest), m.Files[rel], StringComparison.OrdinalIgnoreCase))
            {
              File.SetAttributes(dest, FileAttributes.Normal);
              File.Delete(dest);
            }
            else preserved++;
          }
          catch (Exception ex)
          {
            bool modified = false;
            try { if (File.Exists(dest)) modified = !string.Equals(Sha256File(dest), m.Files[rel], StringComparison.OrdinalIgnoreCase); } catch { }
            if (modified)
            {
              preserved++;
              Log("保留用户修改过的文件: " + rel + " :: " + ex.Message);
            }
            else
            {
              // 权限不足或文件被占用时不能伪装成“保留用户文件”，必须让卸载失败可重试。
              throw new InvalidOperationException("删除文件失败（可能缺少权限或被占用）：" + rel + "：" + ex.Message, ex);
            }
          }
        }
        done++;
        if (progress != null) progress("正在移除 " + Path.GetFileName(rel) + "…", 10 + (int)(done * 60L / total));
      }
      if (deleteManifest)
      {
        try
        {
          File.SetAttributes(manifestPath, FileAttributes.Normal);
          File.Delete(manifestPath);
        }
        catch (Exception ex) { throw new InvalidOperationException("删除安装清单失败：" + ex.Message, ex); }
      }

      // 仅删除空目录，绝不递归删除；手工遍历并跳过重解析子目录，避免 Directory.GetDirectories(AllDirectories) 跟随 junction 越界
      try
      {
        DeleteEmptyDirectoriesSafe(dir);
      }
      catch (Exception ex) { Log("清理空目录失败: " + ex.Message); }
      done++;
      if (progress != null) progress("已清理安装文件", 10 + (int)(done * 60L / total));
      return preserved;
    }

    static void FinishManifestRemoval(string dir)
    {
      string manifestPath = Path.Combine(dir, ManifestName);
      if (HasReparseComponent(dir, manifestPath))
        throw new InvalidOperationException("安装清单路径经过重解析点（junction/symlink），已拒绝删除并保留现场：" + manifestPath);
      try
      {
        if (File.Exists(manifestPath))
        {
          File.SetAttributes(manifestPath, FileAttributes.Normal);
          File.Delete(manifestPath);
        }
      }
      catch (Exception ex) { throw new InvalidOperationException("删除安装清单失败：" + ex.Message, ex); }
      try
      {
        DeleteEmptyDirectoriesSafe(dir);
      }
      catch (Exception ex) { Log("清理空目录失败: " + ex.Message); }
    }

    static void ScheduleSelfCleanup(string helperDir, string selfPath)
    {
      try
      {
        string sb = SandboxRoot();
        bool expected = SamePath(helperDir, ExpectedServiceDir(false))
          || SamePath(helperDir, ExpectedServiceDir(true))
          || (sb != null && SamePath(helperDir, Path.Combine(sb, "service")));
        if (!expected)
        {
          // 防止用户把 uninstall.exe 拷到其他目录后，误删同目录的 setup.exe 或尝试 rmdir 该目录
          Log("卸载器不在预期服务目录，跳过自清理: " + helperDir);
          return;
        }
        string logsDir = Path.Combine(helperDir, "logs");
        string setupCopy = Path.Combine(helperDir, "setup.exe");
        string appLogDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TianGong", "logs");
        string dataLogsDir;
        if (sb != null) dataLogsDir = Path.Combine(sb, "logs");
        else
        {
          string dataRoot = Environment.GetFolderPath(AllUsersMode ? Environment.SpecialFolder.CommonApplicationData : Environment.SpecialFolder.LocalApplicationData);
          dataLogsDir = Path.Combine(dataRoot, "TianGong", "logs");
        }
        string tempDir = Path.GetTempPath();
        string bat = Path.Combine(tempDir, "tg-clean-" + Guid.NewGuid().ToString("N") + ".cmd");
        string content =
          "@echo off\r\n" +
          "ping 127.0.0.1 -n 4 >nul\r\n" +
          "rmdir /s /q \"%TG_CLEAN_LOGS%\" >nul 2>nul\r\n" +
          "rmdir /s /q \"%TG_CLEAN_LOGS2%\" >nul 2>nul\r\n" +
          "del /f /q \"%TG_CLEAN_APPLOG%\" >nul 2>nul\r\n" +
          "del /f /q \"%TG_CLEAN_APPLOG1%\" >nul 2>nul\r\n" +
          "rmdir \"%TG_CLEAN_APPLOGDIR%\" >nul 2>nul\r\n" +
          "del /f /q \"%TG_CLEAN_LEGACYLOG%\" >nul 2>nul\r\n" +
          "del /f /q \"%TG_CLEAN_SETUP%\" >nul 2>nul\r\n" +
          "del /f /q \"%TG_CLEAN_SELF%\" >nul 2>nul\r\n" +
          "rmdir \"%TG_CLEAN_WORK%\" >nul 2>nul\r\n" +
          "rmdir \"%TG_CLEAN_HELPER%\" >nul 2>nul\r\n" +
          "del /f /q \"%~f0\" >nul 2>nul\r\n";
        File.WriteAllText(bat, content, Encoding.ASCII);
        ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", "/d /c \"\"" + bat + "\" >nul 2>nul\"");
        psi.UseShellExecute = false;
        psi.CreateNoWindow = true;
        // 路径通过环境变量传入，避免路径中的 % / & / ^ 被 batch 再次解释
        psi.EnvironmentVariables["TG_CLEAN_LOGS"] = logsDir;
        psi.EnvironmentVariables["TG_CLEAN_LOGS2"] = dataLogsDir;
        psi.EnvironmentVariables["TG_CLEAN_APPLOG"] = Path.Combine(appLogDir, "app.log");
        psi.EnvironmentVariables["TG_CLEAN_APPLOG1"] = Path.Combine(appLogDir, "app.log.1");
        psi.EnvironmentVariables["TG_CLEAN_APPLOGDIR"] = appLogDir;
        psi.EnvironmentVariables["TG_CLEAN_LEGACYLOG"] = Path.Combine(tempDir, "TianGong.log");
        psi.EnvironmentVariables["TG_CLEAN_SETUP"] = setupCopy;
        psi.EnvironmentVariables["TG_CLEAN_SELF"] = selfPath;
        psi.EnvironmentVariables["TG_CLEAN_WORK"] = Path.Combine(helperDir, "work");
        psi.EnvironmentVariables["TG_CLEAN_HELPER"] = helperDir;
        Process.Start(psi);
      }
      catch (Exception ex) { Log("启动自清理失败: " + ex.Message); }
    }

    public static void Uninstall(string rawDir, Action<string, int> progress)
    {
      if (AllUsersMode && !IsAdministrator())
        throw new InvalidOperationException("全用户卸载需要管理员权限，请重新以管理员身份运行卸载程序。");
      EnsureSingleInstance();
      string dir = NormalizeDir(rawDir);
      if (File.Exists(JournalPath()))
        throw new InvalidOperationException("存在尚未完整恢复的安装回滚日志，已保留恢复日志与备份；请先重新运行安装程序解决权限问题完成恢复后再卸载。");
      // 在任何快捷方式/清单/文件删除之前做整树预检，发现 junction/symlink 直接拒绝并保持现场原样。
      EnsureNoReparseTree(dir);
      Log("开始卸载: " + dir);
      EnsureAppNotRunning();
      if (progress != null) progress("正在移除快捷方式…", 5);
      string deskLnk = Path.Combine(DesktopDir(), AppName + ".lnk");
      RemoveShortcutIfOurs(deskLnk, dir);
      string menuDir = Path.Combine(ProgramsDir(), AppName);
      string menuLnk = Path.Combine(menuDir, AppName + ".lnk");
      RemoveShortcutIfOurs(menuLnk, dir);
      try
      {
        if (Directory.Exists(menuDir) && Directory.GetFileSystemEntries(menuDir).Length == 0) Directory.Delete(menuDir);
      }
      catch { }

      if (progress != null) progress("正在读取安装清单…", 8);
      int preserved = 0;
      bool hadDir = Directory.Exists(dir);
      if (hadDir)
      {
        preserved = RemoveManifestFiles(dir, progress, out preserved, false);
      }
      if (progress != null) progress("正在清理注册表…", 78);
      DeleteUninstallRegistration(dir);
      if (hadDir) FinishManifestRemoval(dir);

      if (progress != null) progress("正在完成卸载…", 90);
      string self = SelfPath;
      string helperDir = "";
      try { helperDir = Path.GetDirectoryName(self) ?? ""; } catch { }
      ScheduleSelfCleanup(helperDir, self);
      Log("卸载完成: " + dir + " 保留用户文件=" + preserved);
      if (progress != null) progress(preserved > 0 ? ("卸载完成，已保留 " + preserved + " 个用户文件") : "卸载完成", 100);
    }

    static string ResolveUninstallDir(string[] args)
    {
      if (args != null && args.Length >= 2 && !string.IsNullOrWhiteSpace(args[1])) return args[1];
      string reg = ReadInstallLocation();
      if (!string.IsNullOrEmpty(reg)) return reg;
      try
      {
        string selfDir = Path.GetDirectoryName(SelfPath);
        if (File.Exists(Path.Combine(selfDir, ManifestName))) return selfDir;
      }
      catch { }
      return null;
    }

#if UNINSTALLER_BUILD
    [STAThread]
    static int Main(string[] args)
    {
      Application.EnableVisualStyles();
      Application.SetCompatibleTextRenderingDefault(false);
      try
      {
        string helperDir = Path.GetDirectoryName(SelfPath) ?? "";
        string commonDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "TianGong");
        if (SamePath(helperDir, commonDir)) AllUsersMode = true;
#if DEV_TOOLS
        if (!AllUsersMode)
        {
          string sb = SandboxRoot();
          if (sb != null && SamePath(helperDir, Path.Combine(sb, "service")))
          {
            // 测试沙盒里全用户安装的助手也在沙盒 service 目录，通过 HKLM 的测试键判断作用域
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(EffectiveUninstallKey()))
              if (k != null) AllUsersMode = true;
          }
        }
#endif
      }
      catch { }
      string mode = args.Length > 0 ? args[0] : "--uninstall";
      bool helpMode = (mode == "--help" || mode == "-h" || mode == "/?");
      // 全用户卸载在应用和功能/静默卸载中默认以普通权限启动，必须通过 UAC 提权后再真正执行；
      // 否则删除 HKLM、Program Files 与公共快捷方式会失败，不能把失败伪装成成功。
      if (AllUsersMode && !IsAdministrator() && !helpMode)
      {
        int childExit;
        if (RelaunchElevatedAndWait(args, out childExit)) return childExit;
        SafeError("全用户卸载需要管理员权限（可能取消了 UAC 提示）。");
        return 1;
      }

      if (mode == "--silent-uninstall")
      {
        try
        {
          string dir = args.Length >= 2 ? NormalizeDir(args[1]) : ResolveUninstallDir(args);
          if (string.IsNullOrEmpty(dir)) { SafeError("未找到天工工作台的安装位置。"); return 2; }
          string lockErr;
          if (!TryAcquireSingleInstance(out lockErr)) { SafeError(lockErr); return 1; }
          if (!RecoverPendingInstall())
          {
            SafeError("上次中断的安装尚未恢复完成（回滚日志与备份已保留），无法卸载：" + (string.IsNullOrEmpty(LastRecoveryError) ? "请处理回滚日志后重试。" : LastRecoveryError));
            return 1;
          }
          Uninstall(dir, null);
          return 0;
        }
        catch (Exception ex)
        {
          Log("静默卸载失败: " + ex.Message);
          SafeError(ex.Message);
          return 1;
        }
      }

      if (mode == "--uninstall" || mode == "--help" || mode == "-h" || mode == "/?")
      {
        if (mode != "--uninstall")
        {
          MessageBox.Show("天工工作台 卸载程序\n\n用法：uninstall.exe [--uninstall] [目录]\n      uninstall.exe --silent-uninstall <目录>\n\n不带参数时打开图形卸载向导。", AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
          return 0;
        }
        string dir = ResolveUninstallDir(args);
        if (string.IsNullOrEmpty(dir))
        {
          MessageBox.Show("未找到天工工作台的安装位置，无法卸载。", AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
          return 2;
        }
        try { dir = NormalizeDir(dir); }
        catch (Exception ex)
        {
          MessageBox.Show("安装位置无效：" + ex.Message, AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
          return 2;
        }
        string guiLockErr;
        if (!TryAcquireSingleInstance(out guiLockErr))
        {
          MessageBox.Show(guiLockErr, AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
          return 1;
        }
        if (!RecoverPendingInstall())
        {
          MessageBox.Show("上次中断的安装尚未恢复完成，无法打开卸载向导：\n\n" + (string.IsNullOrEmpty(LastRecoveryError) ? "请处理恢复日志后重试。" : LastRecoveryError), AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
          return 1;
        }
        Application.Run(new InstallerForm(true, dir));
        return 0;
      }
      return 2;
    }
#else
    [STAThread]
    static int Main(string[] args)
    {
      Application.EnableVisualStyles();
      Application.SetCompatibleTextRenderingDefault(false);
      // 预扫描 --all-users / --hc（顺序无关），仅用于 DEV_TOOLS 入口与初始调色板；完整参数解析在下方进行
      bool preAllUsers = false, preHc = false;
      for (int i = 0; i < args.Length; i++)
      {
        if (string.Equals(args[i], "--all-users", StringComparison.OrdinalIgnoreCase)) preAllUsers = true;
        else if (string.Equals(args[i], "--hc", StringComparison.OrdinalIgnoreCase)) preHc = true;
      }
      AllUsersMode = preAllUsers;
      InstallerForm.ApplySystemPalette(preHc || SystemInformation.HighContrast);
      // 注意：RecoverPendingInstall() 必须等参数解析、--help 与错误参数返回之后再调用，避免查看帮助/误输参数时改动磁盘

#if DEV_TOOLS
      if (args.Length >= 2 && args[0] == "--test-service-acl")
      {
        try
        {
          // 先在目录内准备文件，再应用 ACL 并重建整棵目录（覆盖已有文件时的 ACL 路径：文件规则不能带继承标志）
          Directory.CreateDirectory(args[1]);
          string probe = Path.Combine(args[1], "probe.txt");
          File.WriteAllText(probe, "acl-probe", new UTF8Encoding(false));
          ApplyServiceDirAcl(args[1]);
          ApplyFreshAclToTree(args[1]);
          return 0;
        }
        catch (Exception ex) { SafeError(ex.ToString()); return 1; }
      }
      if (args.Length >= 2 && args[0] == "--test-cli-quote")
      {
        try
        {
          string[] cases = new string[] { "C:\\a b\\", "plain", "x\"y", "" };
          File.WriteAllText(args[1], JoinArgsCli(cases), new UTF8Encoding(false));
          return 0;
        }
        catch (Exception ex) { SafeError(ex.ToString()); return 1; }
      }
      if (args.Length >= 2 && args[0] == "--test-extract")
      {
        try { CopyPayloadToStagingForTest(args[1]); return 0; }
        catch (Exception ex) { SafeError(ex.ToString()); return 1; }
      }
      if (args.Length >= 2 && args[0] == "--test-single-lock")
      {
        // 测试单实例锁：--test-single-lock <holdMs> [<lockFile>]；第二个进程应返回 1 并提示已有安装/卸载程序在运行
        try
        {
          string lockErr;
          if (!TryAcquireSingleInstance(out lockErr)) { SafeError(lockErr); return 1; }
          if (args.Length >= 3) File.WriteAllText(args[2], "LOCKED", new UTF8Encoding(false));
          int ms; int.TryParse(args[1], out ms);
          Thread.Sleep(Math.Max(0, Math.Min(60000, ms)));
          return 0;
        }
        catch (Exception ex) { SafeError(ex.ToString()); return 1; }
      }
      if (args.Length >= 1 && args[0] == "--test-disk-preflight")
      {
        try
        {
          long est = EstimatePayloadBytes();
          if (est <= 0) throw new InvalidOperationException("无法估算安装包体积");
          if (args.Length >= 2)
          {
            // 用超大体积触发目标/临时空间预检失败，验证解包前即拦截且不发生产物
            CheckDiskSpacePreflight(args[1], args.Length >= 3 ? args[2] : Path.GetTempPath(), 1L << 50);
            throw new InvalidOperationException("空间预检未按预期拦截超大需求");
          }
          CheckDiskSpacePreflight(Path.GetTempPath(), Path.GetTempPath(), est);
          return 0;
        }
        catch (InvalidOperationException ex)
        {
          SafeError(ex.Message);
          return ex.Message.IndexOf("空间不足", StringComparison.Ordinal) >= 0 ? 0 : 1;
        }
        catch (Exception ex) { SafeError(ex.ToString()); return 1; }
      }
      if (args.Length >= 3 && args[0] == "--test-create-shortcut")
      {
        try
        {
          string lnkDir = Path.GetDirectoryName(Path.GetFullPath(args[1]));
          if (!string.IsNullOrEmpty(lnkDir)) Directory.CreateDirectory(lnkDir);
          CreateShortcutViaShellLink(args[1], args[2], Path.GetDirectoryName(args[2]), args[2], "tg test shortcut");
          return 0;
        }
        catch (Exception ex) { SafeError("创建测试快捷方式失败: " + ex.Message); return 1; }
      }
      if (args.Length >= 3 && args[0] == "--test-shortcut-target")
      {
        try { File.WriteAllText(args[2], GetShortcutTarget(args[1]) ?? "", new UTF8Encoding(false)); return 0; }
        catch (Exception ex) { SafeError("读取测试快捷方式失败: " + ex.Message); return 1; }
      }
      if (args.Length >= 2 && args[0] == "--test-admin-member")
      {
        try { return IsAdministratorsGroupMemberSid(new SecurityIdentifier(args[1])) ? 0 : 1; }
        catch (Exception ex) { SafeError("测试管理员组判定失败: " + ex.Message); return 2; }
      }
      if (args.Length >= 2 && args[0] == "--test-service-owner")
      {
        try { ValidateTrustedServiceTree(args[1]); return 0; }
        catch (Exception ex) { SafeError("服务目录树所有者校验失败: " + ex.Message); return 1; }
      }
      if (args.Length >= 1 && args[0] == "--ui-smoke")
      {
        try
        {
          // 高对比度重建后焦点恢复需要真实窗口句柄与激活态：离屏显示后校验 ActiveControl
          Action<InstallerForm> showForSmoke = delegate(InstallerForm f)
          {
            f.StartPosition = FormStartPosition.Manual;
            f.Location = new Point(-3000, -3000);
            f.ShowInTaskbar = false;
            f.Show();
            f.Activate();
            Application.DoEvents();
          };
          string fakeUninstallDir = Path.Combine(Path.GetTempPath(), "tg-ui-smoke");
          using (InstallerForm f1 = new InstallerForm(false, null)) { showForSmoke(f1); f1.SmokePaletteRebuild(); f1.Close(); }
          using (InstallerForm f2 = new InstallerForm(true, fakeUninstallDir)) { showForSmoke(f2); f2.SmokePaletteRebuild(); f2.Close(); }
          InstallerForm.ApplySystemPalette(true);
          using (InstallerForm f3 = new InstallerForm(false, null)) { showForSmoke(f3); f3.SmokePaletteRebuild(); f3.Close(); }
          using (InstallerForm f4 = new InstallerForm(true, fakeUninstallDir)) { showForSmoke(f4); f4.SmokePaletteRebuild(); f4.Close(); }
          return 0;
        }
        catch (Exception ex) { SafeError("UI smoke 失败: " + ex); return 1; }
      }
      if (args.Length >= 2 && args[0] == "--screenshot")
      {
        using (InstallerForm f = new InstallerForm(false, null))
        {
          f.StartPosition = FormStartPosition.Manual;
          f.Location = new Point(-2000, -2000);
          f.Show();
          Application.DoEvents();
          using (Bitmap bmp = new Bitmap(f.Width, f.Height))
          {
            f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
            bmp.Save(args[1], ImageFormat.Png);
          }
          f.Close();
        }
        return 0;
      }
      if (args.Length >= 3 && args[0] == "--screenshot-uninstall")
      {
        using (InstallerForm f = new InstallerForm(true, args[1]))
        {
          f.StartPosition = FormStartPosition.Manual;
          f.Location = new Point(-2000, -2000);
          f.Show();
          Application.DoEvents();
          using (Bitmap bmp = new Bitmap(f.Width, f.Height))
          {
            f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
            bmp.Save(args[2], ImageFormat.Png);
          }
          f.Close();
        }
        return 0;
      }
#endif

      // 顺序无关解析全部命令行参数（值参数必须紧跟其选项；未知参数返回 2，不弹任何安装界面）
      bool allUsers = false, forceHc = false, help = false, noDesktop = false, repair = false;
      string repairDir = null, silentDir = null, parseError = null;
      for (int i = 0; i < args.Length; i++)
      {
        string a = args[i] ?? "";
        string lo = a.ToLowerInvariant();
        if (lo == "--all-users") allUsers = true;
        else if (lo == "--hc") forceHc = true;
        else if (lo == "--help" || lo == "-h" || lo == "/?") help = true;
        else if (lo == "--no-desktop") noDesktop = true;
        else if (lo == "--repair") repair = true;
        else if (lo == "--repair-ui")
        {
          if (i + 1 >= args.Length || string.IsNullOrEmpty(args[i + 1]) || (args[i + 1].StartsWith("--") && args[i + 1].Length > 2))
          { parseError = "--repair-ui 需要一个安装目录参数：Setup.exe --repair-ui <目录>"; break; }
          repairDir = args[++i];
        }
        else if (lo == "--silent-install")
        {
          if (i + 1 >= args.Length || string.IsNullOrEmpty(args[i + 1]) || (args[i + 1].StartsWith("--") && args[i + 1].Length > 2))
          { parseError = "--silent-install 需要一个安装目录参数：Setup.exe --silent-install <目录> [--no-desktop] [--repair] [--all-users]"; break; }
          silentDir = args[++i];
        }
        else
        {
          parseError = "未知参数：" + a;
          break;
        }
      }
      if (parseError == null && repairDir != null && silentDir != null)
        parseError = "--repair-ui 与 --silent-install 不能同时使用。";
      if (parseError == null && (noDesktop || repair) && silentDir == null)
        parseError = "--no-desktop 与 --repair 只能与 --silent-install 一起使用。";
      if (parseError != null)
      {
        SafeError("参数错误：" + parseError + Environment.NewLine + HelpText());
        return 2;
      }
      AllUsersMode = allUsers;
      if (help)
      {
        MessageBox.Show(HelpText(), AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
        return 0;
      }
      if (repairDir != null)
      {
        try
        {
          string rdir = NormalizeDir(repairDir);
          if (!File.Exists(Path.Combine(rdir, ManifestName)))
            throw new InvalidOperationException("该目录不是已安装的天工工作台，无法启动修复。");
          if (AllUsersMode && !IsAdministrator())
          {
            // 系统“修改”入口为普通权限，这里通过 UAC 重新打开自身完成全用户修复
            try
            {
              List<string> elev = new List<string> { "--repair-ui", rdir, "--all-users" };
              if (forceHc) elev.Add("--hc");
              ProcessStartInfo ep = new ProcessStartInfo(SelfPath, JoinArgsCli(elev.ToArray()));
              ep.UseShellExecute = true; ep.Verb = "runas";
              ep.WorkingDirectory = Path.GetDirectoryName(SelfPath) ?? "";
              Process.Start(ep);
              return 0;
            }
            catch { SafeError("全用户修复需要管理员权限（可能取消了 UAC 提示）。"); return 1; }
          }
          string repairLockErr;
          if (!TryAcquireSingleInstance(out repairLockErr)) { SafeError(repairLockErr); return 1; }
          if (!RecoverPendingInstall())
          {
            SafeError("上次中断的安装尚未恢复完成，无法启动修复：" + (string.IsNullOrEmpty(LastRecoveryError) ? "请处理恢复日志后重试。" : LastRecoveryError));
            return 1;
          }
          Application.Run(new InstallerForm(false, null, rdir, true));
          return 0;
        }
        catch (Exception ex)
        {
          SafeError(ex.Message);
          return 2;
        }
      }
      if (silentDir != null)
      {
        try
        {
          // 静默安装不弹 UAC：--all-users 且非管理员时仍由 Install 拒绝并返回 1，便于部署脚本判断
          EnsureSingleInstance();
          Install(silentDir, !noDesktop, repair, null);
          return 0;
        }
        catch (Exception ex)
        {
          Log("静默安装失败: " + ex.Message);
          SafeError(ex.Message);
          return 1;
        }
      }
      if (allUsers)
      {
        if (!IsAdministrator())
        {
          // 图形入口直接弹出 UAC 重新打开自身，并完整保留用户原有参数（如 --hc、--all-users 的不同写法）
          try
          {
            ProcessStartInfo ep = new ProcessStartInfo(SelfPath, JoinArgsCli(args));
            ep.UseShellExecute = true; ep.Verb = "runas";
            ep.WorkingDirectory = Path.GetDirectoryName(SelfPath) ?? "";
            Process.Start(ep);
            return 0;
          }
          catch
          {
            SafeError("全用户安装需要管理员权限（可能取消了 UAC 提示）。");
            return 1;
          }
        }
        string guiErr;
        if (!TryAcquireSingleInstance(out guiErr))
        {
          MessageBox.Show(guiErr, AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
          return 1;
        }
        if (!RecoverPendingInstall())
        {
          MessageBox.Show("上次中断的安装尚未恢复完成，无法打开安装向导：\n\n" + (string.IsNullOrEmpty(LastRecoveryError) ? "请处理恢复日志后重试。" : LastRecoveryError), AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
          return 1;
        }
        Application.Run(new InstallerForm(false, null));
        return 0;
      }
      string defaultLockErr;
      if (!TryAcquireSingleInstance(out defaultLockErr))
      {
        MessageBox.Show(defaultLockErr, AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        return 1;
      }
      if (!RecoverPendingInstall())
      {
        MessageBox.Show("上次中断的安装尚未恢复完成，无法打开安装向导：\n\n" + (string.IsNullOrEmpty(LastRecoveryError) ? "请处理恢复日志后重试。" : LastRecoveryError), AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
        return 1;
      }
      Application.Run(new InstallerForm(false, null));
      return 0;
    }

    static string HelpText()
    {
      return "天工工作台 安装程序\n\n" +
        "用法（参数顺序无关）：\n" +
        "  Setup.exe                                          打开图形安装向导\n" +
        "  Setup.exe --all-users                              为所有用户安装到 Program Files（非管理员会自动请求 UAC）\n" +
        "  Setup.exe --all-users --hc                         同上，并强制高对比度配色\n" +
        "  Setup.exe --silent-install <目录> [--no-desktop] [--repair] [--all-users]\n" +
        "                                                     静默安装（不弹界面、不弹 UAC；--all-users 需已具备管理员权限）\n" +
        "  Setup.exe --repair-ui <目录> [--all-users]         打开修复向导；全用户安装自动经 UAC 提权\n" +
        "  Setup.exe --help | -h | /?                         显示本帮助\n\n" +
        "说明：\n" +
        "  · --repair-ui 与 --silent-install 不能同时使用；--no-desktop / --repair 只能配合 --silent-install。\n" +
        "  · 静默安装返回码：0 成功，1 安装失败（含权限不足），2 参数错误。\n" +
        "  · 图形安装/修复返回码：0 成功，1 提权或参数失败，2 参数错误。";
    }
#endif
  }

  // ---------- Modern folder picker (IFileOpenDialog) with fallback ----------
  static class FolderPicker
  {
    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem
    {
      void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
      void GetParent(out IShellItem ppsi);
      void GetDisplayName(uint sigdnName, [MarshalAs(UnmanagedType.LPWStr)] out string ppszName);
      void GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);
      void Compare(IShellItem psi, uint hint, out int piOrder);
    }

    [ComImport, Guid("d57c7288-d4ad-4768-be02-9d969532d960"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFileOpenDialog
    {
      [PreserveSig] int Show(IntPtr hwndOwner);
      void SetFileTypes(uint cFileTypes, IntPtr rgFilterSpec);
      void SetFileTypeIndex(uint iFileType);
      void GetFileTypeIndex(out uint piFileType);
      void Advise(IntPtr pfde, out uint pdwCookie);
      void Unadvise(uint dwCookie);
      void SetOptions(uint fos);
      void GetOptions(out uint pfos);
      void SetDefaultFolder(IShellItem psi);
      void SetFolder(IShellItem psi);
      void GetFolder(out IShellItem ppsi);
      void GetCurrentSelection(out IShellItem ppsi);
      void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string pszName);
      void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string pszName);
      void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string pszTitle);
      void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string pszText);
      void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string pszLabel);
      void GetResult(out IShellItem ppsi);
      void AddPlace(IShellItem psi, int fdap);
      void SetDefaultExtension([MarshalAs(UnmanagedType.LPWStr)] string pszDefaultExtension);
      void Close(int hr);
      void SetClientGuid(ref Guid guid);
      void ClearClientData();
      void SetFilter(IntPtr pFilter);
      void GetResults(out IntPtr ppenum);
      void GetSelectedItems(out IntPtr ppsai);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    static extern void SHCreateItemFromParsingName(string pszPath, IntPtr pbc, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IShellItem ppv);

    public static string Pick(IntPtr owner, string initial, string title)
    {
      try
      {
        Guid clsid = new Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7");
        Type t = Type.GetTypeFromCLSID(clsid);
        IFileOpenDialog dlg = (IFileOpenDialog)Activator.CreateInstance(t);
        try
        {
          uint opts;
          dlg.GetOptions(out opts);
          dlg.SetOptions(opts | 0x20u | 0x40u | 0x8u); // PICKFOLDERS | FORCEFILESYSTEM | PATHMUSTEXIST
          dlg.SetTitle(title);
          dlg.SetOkButtonLabel("选择此文件夹");
          if (!string.IsNullOrEmpty(initial) && Directory.Exists(initial))
          {
            try
            {
              Guid shellItemIid = new Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE");
              IShellItem folder;
              SHCreateItemFromParsingName(initial, IntPtr.Zero, ref shellItemIid, out folder);
              if (folder != null) dlg.SetFolder(folder);
            }
            catch { }
          }
          int hr = dlg.Show(owner);
          if (hr != 0) return null;
          IShellItem result;
          dlg.GetResult(out result);
          if (result == null) return null;
          string path;
          result.GetDisplayName(0x8005, out path); // SIGDN_FILESYSPATH
          return path;
        }
        finally { Marshal.FinalReleaseComObject(dlg); }
      }
      catch (Exception ex)
      {
        Program.Log("现代文件夹选择器不可用，回退旧对话框: " + ex.Message);
        using (FolderBrowserDialog dlg = new FolderBrowserDialog())
        {
          dlg.Description = title;
          dlg.ShowNewFolderButton = true;
          try { if (Directory.Exists(initial)) dlg.SelectedPath = initial; } catch { }
          return dlg.ShowDialog() == DialogResult.OK ? dlg.SelectedPath : null;
        }
      }
    }
  }

  class GoldBar : Control
  {
    int _value;
    public static bool HighContrast = false;
    public GoldBar()
    {
      SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
      HighContrast = InstallerForm.HcMode || SystemInformation.HighContrast;
      BackColor = HighContrast ? SystemColors.Control : Color.FromArgb(11, 17, 28);
      Height = 6;
    }
    public int Value { get { return _value; } set { _value = Math.Max(0, Math.Min(100, value)); Invalidate(); } }
    protected override void OnPaint(PaintEventArgs e)
    {
      e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
      Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
      if (HighContrast)
      {
        using (SolidBrush bg = new SolidBrush(SystemColors.Window))
        using (Pen frame = new Pen(SystemColors.WindowText, 1f))
        {
          e.Graphics.FillRectangle(bg, ClientRectangle);
          e.Graphics.DrawRectangle(frame, 0, 0, Width - 1, Height - 1);
        }
        if (_value > 0)
        {
          int w = Math.Max(2, (int)(Width * (_value / 100.0)));
          using (SolidBrush fg = new SolidBrush(SystemColors.Highlight))
            e.Graphics.FillRectangle(fg, 1, 1, Math.Max(0, w - 2), Height - 2);
        }
        return;
      }
      using (GraphicsPath p = Round(r, Height))
      using (SolidBrush b = new SolidBrush(Color.FromArgb(28, 42, 66)))
        e.Graphics.FillPath(b, p);
      if (_value > 0)
      {
        int w = Math.Max(Height, (int)(Width * (_value / 100.0)));
        Rectangle rf = new Rectangle(0, 0, Math.Min(w, Width), Height - 1);
        using (GraphicsPath p = Round(rf, Height))
        using (LinearGradientBrush b = new LinearGradientBrush(rf, Color.FromArgb(231, 183, 92), Color.FromArgb(246, 211, 138), LinearGradientMode.Horizontal))
          e.Graphics.FillPath(b, p);
      }
    }
    public static GraphicsPath Round(Rectangle r, int radius)
    {
      int d = Math.Min(radius, Math.Min(r.Width, r.Height));
      GraphicsPath p = new GraphicsPath();
      if (d <= 0) { p.AddRectangle(r); return p; }
      p.AddArc(r.X, r.Y, d, d, 180, 90);
      p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
      p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
      p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
      p.CloseFigure();
      return p;
    }
  }

  class InstallerForm : Form
  {
    static Color Bg = Color.FromArgb(11, 17, 28);
    static Color PanelBg = Color.FromArgb(16, 25, 41);
    static Color FieldBg = Color.FromArgb(12, 20, 34);
    static Color Line = Color.FromArgb(38, 52, 77);
    static Color Gold = Color.FromArgb(231, 183, 92);
    static Color TextCol = Color.FromArgb(232, 238, 246);
    static Color Muted = Color.FromArgb(139, 151, 171);
    static Color Green = Color.FromArgb(88, 201, 154);
    static Color ErrorCol = Color.FromArgb(230, 110, 120);
    static bool Hc = false;
    public static bool HcMode { get { return Hc; } }

    // 高对比度模式下改用 Windows 系统色：文字/描边统一用系统前景色，主按钮用 Highlight/HighlightText，
    // 避免装饰性金色/绿色/红色文字落在系统背景上对比度不足。
    public static void ApplySystemPalette() { ApplySystemPalette(SystemInformation.HighContrast); }
    public static void ApplySystemPalette(bool hc)
    {
      Hc = hc;
      if (Hc)
      {
        Bg = SystemColors.Window;
        PanelBg = SystemColors.Control;
        FieldBg = SystemColors.Window;
        Line = SystemColors.WindowText;
        Gold = SystemColors.WindowText;
        TextCol = SystemColors.WindowText;
        Muted = SystemColors.GrayText;
        Green = SystemColors.WindowText;
        ErrorCol = SystemColors.WindowText;
      }
      else
      {
        Bg = Color.FromArgb(11, 17, 28);
        PanelBg = Color.FromArgb(16, 25, 41);
        FieldBg = Color.FromArgb(12, 20, 34);
        Line = Color.FromArgb(38, 52, 77);
        Gold = Color.FromArgb(231, 183, 92);
        TextCol = Color.FromArgb(232, 238, 246);
        Muted = Color.FromArgb(139, 151, 171);
        Green = Color.FromArgb(88, 201, 154);
        ErrorCol = Color.FromArgb(230, 110, 120);
      }
      GoldBar.HighContrast = hc || SystemInformation.HighContrast;
    }

    readonly bool _uninstallMode;
    float _scale = 1f;
    float _dpi = 96f;
    string _dirOverride;
    readonly string _uninstallDirArg;
    readonly bool _repairPreset;
    bool _busy, _done, _rebuilding;
    bool _lastSystemHc;
    bool _hasPendingPalette, _pendingPaletteHc;
    bool _hasPendingDpi;
    int _pendingDpi;
    Rectangle _pendingDpiRect;
    string _installedDir;
    TextBox _pathBox;
    Button _browseBtn, _primaryBtn, _cancelBtn, _closeBtn;
    CheckBox _deskCheck, _launchCheck, _repairCheck;
    Label _hintLbl, _statusLbl, _pctLbl;
    GoldBar _bar;
    string _boot;
    bool _bootDesk, _bootLaunch, _bootRepair;

    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    [StructLayout(LayoutKind.Sequential)] struct NativePoint { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct NativeRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(NativePoint pt, uint flags);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

    static float QueryDpiForPoint(Point pt)
    {
      try
      {
        IntPtr hmon = MonitorFromPoint(new NativePoint { X = pt.X, Y = pt.Y }, 2 /* MONITOR_DEFAULTTONEAREST */);
        if (hmon != IntPtr.Zero)
        {
          uint dx, dy;
          if (GetDpiForMonitor(hmon, 0 /* MDT_EFFECTIVE_DPI */, out dx, out dy) == 0 && dx > 0) return dx;
        }
      }
      catch { }
      try { using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) return g.DpiX; } catch { }
      return 96f;
    }

    static float ComputeScaleFor(float dpi, Rectangle workArea)
    {
      float wanted = Math.Max(0.75f, dpi / 96f);
      float fit = Math.Min(workArea.Width / 610f, workArea.Height / 450f);
      return Math.Max(0.75f, Math.Min(wanted, fit));
    }

    int S(float px) { return (int)Math.Round(px * _scale); }

    public InstallerForm(bool uninstall, string uninstallDir)
      : this(uninstall, uninstallDir, null, false) { }

    public InstallerForm(bool uninstall, string uninstallDir, string initialDirOverride, bool repairPreset)
    {
      _uninstallMode = uninstall;
      _dirOverride = initialDirOverride;
      _uninstallDirArg = uninstallDir;
      _repairPreset = repairPreset && !uninstall;
      // 按鼠标所在显示器（多屏混合 DPI 时不再只认主屏）取工作区与真实 DPI，并把向导居中到该屏
      Point cursor = Control.MousePosition;
      Screen targetScreen = null;
      try { targetScreen = Screen.FromPoint(cursor); } catch { }
      if (targetScreen == null)
      {
        try { targetScreen = Screen.PrimaryScreen; } catch { }
      }
      Rectangle wa = targetScreen != null ? targetScreen.WorkingArea : new Rectangle(0, 0, 1024, 768);
      _dpi = QueryDpiForPoint(cursor);
      _scale = ComputeScaleFor(_dpi, wa);
      AutoScaleMode = AutoScaleMode.None;

      Text = uninstall ? "卸载天工工作台" : "天工工作台 安装程序";
      FormBorderStyle = FormBorderStyle.None;
      StartPosition = FormStartPosition.Manual;
      ClientSize = new Size(S(580), S(420));
      int initX = wa.X + Math.Max(0, (wa.Width - Width) / 2);
      int initY = wa.Y + Math.Max(0, (wa.Height - Height) / 2);
      Location = new Point(initX, initY);
      BackColor = Bg;
      DoubleBuffered = true;
      SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
      Font = UiFont(9.5f, FontStyle.Regular);
      KeyPreview = true;
      Icon icon = null;
      try { icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
      if (icon != null) Icon = icon;
      BuildUi(uninstallDir);
      Shown += delegate { FocusDefaultControl(); };
      _lastSystemHc = SystemInformation.HighContrast;
      try { SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged; } catch { }
      FormClosed += delegate { try { SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged; } catch { } };
      Disposed += delegate { try { SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged; } catch { } };
      Load += delegate
      {
        try
        {
          if (Environment.OSVersion.Version.Major >= 10 && Environment.OSVersion.Version.Build >= 22000)
          {
            int pref = 2; // DWMWCP_ROUND
            DwmSetWindowAttribute(Handle, 33, ref pref, 4);
          }
        }
        catch { }
      };
      FormClosing += delegate(object s, FormClosingEventArgs e)
      {
        if (_busy && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; }
      };
      MouseDown += delegate(object s, MouseEventArgs e)
      {
        if (e.Button == MouseButtons.Left && e.Y < S(100))
        {
          ReleaseCapture();
          SendMessage(Handle, 0xA1, 0x2, 0);
        }
      };
    }

    void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
      if (IsDisposed) return;
      try
      {
        if (InvokeRequired) { BeginInvoke(new Action(CheckSystemPaletteChange)); return; }
        CheckSystemPaletteChange();
      }
      catch { }
    }

    /// <summary>运行期间切换 Windows 高对比度时按新系统色重建向导控件；忙碌中先记录，操作结束/失败后自动应用并保留完成态。</summary>
    void CheckSystemPaletteChange()
    {
      if (IsDisposed || _rebuilding) return;
      bool now = false;
      try { now = SystemInformation.HighContrast; } catch { }
      if (now == _lastSystemHc) return;
      _lastSystemHc = now;
      RequestPaletteChange(now);
    }

    void RequestPaletteChange(bool hc)
    {
      if (IsDisposed || _rebuilding || _busy)
      {
        _pendingPaletteHc = hc;
        _hasPendingPalette = true;
        return;
      }
      RebuildForPalette(hc);
    }

    class UiState
    {
      public string Path;
      public bool Desk, Launch, Repair;
      public string FocusRole;
      public int SelStart, SelLen;
      public bool Done;
      public bool PathEnabled, BrowseEnabled, DeskEnabled, LaunchEnabled, RepairEnabled;
      public bool PrimaryEnabled, CancelEnabled, CloseEnabled, CancelVisible;
      public string PrimaryText, StatusText, PctText;
      public Color StatusColor;
      public int BarValue;
    }

    string CurrentFocusRole()
    {
      Control a = ActiveControl;
      if (a == _pathBox || (_pathBox != null && _pathBox.Focused)) return "path";
      if (a == _browseBtn) return "browse";
      if (a == _deskCheck) return "desk";
      if (a == _launchCheck) return "launch";
      if (a == _repairCheck) return "repair";
      if (a == _primaryBtn) return "primary";
      if (a == _cancelBtn) return "cancel";
      if (a == _closeBtn) return "close";
      return _uninstallMode ? "primary" : "path";
    }

    Control ResolveFocusControl(string role)
    {
      switch (role)
      {
        case "browse": return _browseBtn;
        case "desk": return _deskCheck;
        case "launch": return _launchCheck;
        case "repair": return _repairCheck;
        case "primary": return _primaryBtn;
        case "cancel": return _cancelBtn;
        case "close": return _closeBtn;
        case "path":
        default: return _pathBox != null ? (Control)_pathBox : (_uninstallMode ? (Control)_primaryBtn : null);
      }
    }

    UiState CaptureUiState()
    {
      UiState s = new UiState();
      s.Path = _pathBox != null ? _pathBox.Text : null;
      s.Desk = _deskCheck != null && _deskCheck.Checked;
      s.Launch = _launchCheck != null && _launchCheck.Checked;
      s.Repair = _repairCheck != null && _repairCheck.Checked;
      s.FocusRole = CurrentFocusRole();
      if (_pathBox != null)
      {
        if (s.FocusRole == "path") { s.SelStart = _pathBox.SelectionStart; s.SelLen = _pathBox.SelectionLength; }
        else { s.SelStart = _pathBox.TextLength; s.SelLen = 0; }
      }
      s.Done = _done;
      s.PathEnabled = _pathBox == null || _pathBox.Enabled;
      s.BrowseEnabled = _browseBtn == null || _browseBtn.Enabled;
      s.DeskEnabled = _deskCheck == null || _deskCheck.Enabled;
      s.LaunchEnabled = _launchCheck == null || _launchCheck.Enabled;
      s.RepairEnabled = _repairCheck == null || _repairCheck.Enabled;
      s.PrimaryEnabled = _primaryBtn == null || _primaryBtn.Enabled;
      s.CancelEnabled = _cancelBtn == null || _cancelBtn.Enabled;
      s.CloseEnabled = _closeBtn == null || _closeBtn.Enabled;
      s.CancelVisible = _cancelBtn != null && (_cancelBtn.Visible || !this.Visible);
      s.PrimaryText = _primaryBtn != null ? _primaryBtn.Text : "";
      s.StatusText = _statusLbl != null ? _statusLbl.Text : "";
      s.StatusColor = _statusLbl != null ? _statusLbl.ForeColor : TextCol;
      s.PctText = _pctLbl != null ? _pctLbl.Text : "";
      s.BarValue = _bar != null ? _bar.Value : 0;
      return s;
    }

    void RestoreUiState(UiState s)
    {
      if (_pathBox != null)
      {
        if (s.Path != null) _pathBox.Text = s.Path;
        _pathBox.Enabled = s.PathEnabled;
      }
      if (!_uninstallMode)
      {
        if (_browseBtn != null) _browseBtn.Enabled = s.BrowseEnabled;
        if (_deskCheck != null) { _deskCheck.Checked = s.Desk; _deskCheck.Enabled = s.DeskEnabled; }
        if (_launchCheck != null) { _launchCheck.Checked = s.Launch; _launchCheck.Enabled = s.LaunchEnabled; }
        if (_repairCheck != null) { _repairCheck.Checked = s.Repair; _repairCheck.Enabled = s.RepairEnabled; }
        UpdatePathHint();
      }
      _done = s.Done;
      if (_primaryBtn != null) { _primaryBtn.Text = s.PrimaryText; _primaryBtn.Enabled = s.PrimaryEnabled; }
      if (_cancelBtn != null) { _cancelBtn.Visible = s.CancelVisible; _cancelBtn.Enabled = s.CancelEnabled; }
      if (_closeBtn != null) _closeBtn.Enabled = s.CloseEnabled;
      if (_statusLbl != null) { _statusLbl.Text = s.StatusText; _statusLbl.ForeColor = s.StatusColor; }
      if (_pctLbl != null) _pctLbl.Text = s.PctText;
      if (_bar != null) _bar.Value = s.BarValue;
    }

    void RestoreFocusState(UiState s)
    {
      Control target = ResolveFocusControl(s.FocusRole);
      if (target == null) return;
      try
      {
        if (target.CanFocus) target.Focus();
        ActiveControl = target;
        TextBox tb = target as TextBox;
        if (tb != null)
        {
          int ss = Math.Max(0, Math.Min(s.SelStart, tb.TextLength));
          int sl = Math.Max(0, Math.Min(s.SelLen, tb.TextLength - ss));
          tb.Select(ss, sl);
        }
      }
      catch { }
    }

    void FocusDefaultControl()
    {
      Control target = _uninstallMode ? (Control)_primaryBtn : (Control)_pathBox;
      if (target == null) return;
      try
      {
        target.Focus();
        ActiveControl = target;
        if (_pathBox != null)
        {
          _pathBox.SelectionStart = _pathBox.TextLength;
          _pathBox.SelectionLength = 0;
        }
      }
      catch { }
    }

    void RebuildUiCore(UiState state)
    {
      if (!_uninstallMode && !string.IsNullOrEmpty(state.Path)) _dirOverride = state.Path;
      SuspendLayout();
      List<Control> oldControls = new List<Control>();
      foreach (Control old in Controls) oldControls.Add(old);
      Controls.Clear();
      foreach (Control old in oldControls) { try { old.Dispose(); } catch { } }
      _pathBox = null; _browseBtn = null; _primaryBtn = null; _cancelBtn = null; _closeBtn = null;
      _deskCheck = null; _launchCheck = null; _repairCheck = null;
      _hintLbl = null; _statusLbl = null; _pctLbl = null; _bar = null;
      BuildUi(_uninstallDirArg);
      RestoreUiState(state);
      BackColor = Bg; ForeColor = TextCol;
      ResumeLayout(true);
      RestoreFocusState(state);
      Invalidate(true);
    }

    void RebuildForPalette(bool hc)
    {
      if (IsDisposed || _rebuilding) return;
      _hasPendingPalette = false;
      UiState state = CaptureUiState();
      _rebuilding = true;
      try
      {
        ApplySystemPalette(hc);
        RebuildUiCore(state);
        _lastSystemHc = hc;
      }
      catch { try { ResumeLayout(true); } catch { } }
      finally { _rebuilding = false; }
    }

    void ApplyDeferredUiChanges()
    {
      if (IsDisposed || _busy || _rebuilding) return;
      if (_hasPendingDpi)
      {
        _hasPendingDpi = false;
        int dpi = _pendingDpi;
        Rectangle rect = _pendingDpiRect;
        ApplyDpiChange(dpi, rect);
      }
      if (_hasPendingPalette)
      {
        bool hc = _pendingPaletteHc;
        _hasPendingPalette = false;
        RebuildForPalette(hc);
      }
    }

    const int WM_DPICHANGED = 0x02E0;

    protected override void WndProc(ref Message m)
    {
      if (m.Msg == WM_DPICHANGED && _pathBox != null && !_rebuilding)
      {
        try
        {
          int newDpi = (int)(((long)m.WParam >> 16) & 0xFFFF);
          Rectangle suggested = Rectangle.Empty;
          if (m.LParam != IntPtr.Zero)
          {
            NativeRect r = (NativeRect)Marshal.PtrToStructure(m.LParam, typeof(NativeRect));
            suggested = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
          }
          if (newDpi > 0)
          {
            if (_busy)
            {
              _pendingDpi = newDpi;
              _pendingDpiRect = suggested;
              _hasPendingDpi = true;
            }
            else
            {
              ApplyDpiChange(newDpi, suggested);
            }
            return; // 已按新 DPI 重建并定位，不再交给默认缩放处理
          }
        }
        catch { }
      }
      base.WndProc(ref m);
    }

    void ApplyDpiChange(int newDpi, Rectangle suggested)
    {
      if (IsDisposed || _rebuilding) return;
      Rectangle wa;
      try { wa = Screen.FromRectangle(suggested.IsEmpty ? Bounds : suggested).WorkingArea; }
      catch { wa = new Rectangle(0, 0, 1024, 768); }
      float newScale = ComputeScaleFor(newDpi, wa);
      _dpi = newDpi;
      if (Math.Abs(newScale - _scale) > 0.0005f)
      {
        UiState state = CaptureUiState();
        _scale = newScale;
        _rebuilding = true;
        try { RebuildUiCore(state); }
        catch { try { ResumeLayout(true); } catch { } }
        finally { _rebuilding = false; }
      }
      try
      {
        ClientSize = new Size(S(580), S(420));
        int x = suggested.IsEmpty ? Left : suggested.X;
        int y = suggested.IsEmpty ? Top : suggested.Y;
        if (wa.Right - Width < wa.Left) x = wa.Left;
        else x = Math.Max(wa.Left, Math.Min(x, wa.Right - Width));
        if (wa.Bottom - Height < wa.Top) y = wa.Top;
        else y = Math.Max(wa.Top, Math.Min(y, wa.Bottom - Height));
        Location = new Point(x, y);
        Invalidate(true);
      }
      catch { }
    }

#if DEV_TOOLS
    internal void SmokePaletteRebuild()
    {
      if (ActiveControl == null) throw new InvalidOperationException("初始焦点为空");
      string roleBefore = CurrentFocusRole();
      RebuildForPalette(!Hc);
      if (Controls.Count == 0) throw new InvalidOperationException("重建后控件为空");
      if (ActiveControl == null) throw new InvalidOperationException("高对比度重建后焦点丢失");
      if (CurrentFocusRole() != roleBefore) throw new InvalidOperationException("重建后焦点角色变化：" + roleBefore + " -> " + CurrentFocusRole());
      // 完成态（按钮文字隐藏取消、状态文本/进度、焦点）在重建后必须保留
      _done = true; _primaryBtn.Text = "完成"; _cancelBtn.Visible = false; _statusLbl.Text = "测试完成态"; _pctLbl.Text = "100%";
      RebuildForPalette(!Hc);
      if (!_done || _primaryBtn.Text != "完成" || _cancelBtn.Visible || _statusLbl.Text != "测试完成态" || _pctLbl.Text != "100%")
        throw new InvalidOperationException("重建后完成态丢失");
      if (ActiveControl == null) throw new InvalidOperationException("完成态重建后焦点丢失");
      // 忙碌期间到达的高对比度请求必须先记录，忙碌结束后应用
      _busy = true;
      RequestPaletteChange(!Hc);
      if (!_hasPendingPalette) throw new InvalidOperationException("忙碌期间未记录待应用高对比度");
      _busy = false;
      ApplyDeferredUiChanges();
      if (_hasPendingPalette) throw new InvalidOperationException("忙碌结束后待应用高对比度未应用");
      if (ActiveControl == null) throw new InvalidOperationException("忙碌结束后高对比度重建丢失焦点");
      if (!_done || _statusLbl.Text != "测试完成态" || _cancelBtn.Visible) throw new InvalidOperationException("忙碌结束后完成态未保留");
      _lastSystemHc = SystemInformation.HighContrast;
    }
#endif

    Font UiFont(float sizePt, FontStyle style)
    {
      try { return new Font("Microsoft YaHei UI", sizePt * 96f / 72f * _scale, style, GraphicsUnit.Pixel); }
      catch { return new Font("Microsoft YaHei", sizePt * 96f / 72f * _scale, style, GraphicsUnit.Pixel); }
    }

    Label MakeLabel(string text, float size, Color color, FontStyle style, int x, int y, int w, int h)
    {
      Label l = new Label();
      l.Text = text; l.Font = UiFont(size, style); l.ForeColor = color; l.BackColor = Bg;
      l.AutoSize = false; l.Bounds = new Rectangle(S(x), S(y), S(w), S(h));
      l.TextAlign = ContentAlignment.MiddleLeft;
      l.MouseDown += delegate(object s, MouseEventArgs e)
      {
        if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(Handle, 0xA1, 0x2, 0); }
      };
      Controls.Add(l);
      return l;
    }

    Button MakeButton(string text, bool primary, int x, int y, int w, int h)
    {
      Button b = new Button();
      b.Text = text; b.Font = UiFont(9.5f, primary ? FontStyle.Bold : FontStyle.Regular);
      b.FlatStyle = FlatStyle.Flat;
      b.FlatAppearance.BorderSize = Hc ? 1 : 0;
      if (Hc) b.FlatAppearance.BorderColor = SystemColors.WindowText;
      Color idleBg = Hc ? (primary ? SystemColors.Highlight : SystemColors.Control) : (primary ? Gold : PanelBg);
      Color hoverBg = Hc ? (primary ? SystemColors.Highlight : SystemColors.Control) : (primary ? Color.FromArgb(246, 211, 138) : Color.FromArgb(26, 39, 61));
      Color disabledBg = Hc ? SystemColors.Control : Color.FromArgb(22, 32, 50);
      Color idleFg = primary ? (Hc ? SystemColors.HighlightText : Bg) : TextCol;
      Color disabledFg = Hc ? SystemColors.GrayText : idleFg;
      b.BackColor = idleBg;
      b.ForeColor = idleFg;
      b.Cursor = Cursors.Hand;
      b.Bounds = new Rectangle(S(x), S(y), S(w), S(h));
      b.TabStop = true;
      b.UseVisualStyleBackColor = false;
      b.MouseEnter += delegate { if (b.Enabled) b.BackColor = hoverBg; };
      b.MouseLeave += delegate { if (b.Enabled) b.BackColor = idleBg; };
      b.GotFocus += delegate { if (b.Enabled) b.BackColor = hoverBg; };
      b.LostFocus += delegate { if (b.Enabled) b.BackColor = idleBg; };
      b.EnabledChanged += delegate { b.BackColor = b.Enabled ? idleBg : disabledBg; b.ForeColor = b.Enabled ? idleFg : disabledFg; };
      Controls.Add(b);
      return b;
    }

    void BuildUi(string uninstallDir)
    {
      string existing = Program.ReadInstallLocation();
      bool existingUsable = false;
      if (!string.IsNullOrEmpty(existing))
      {
        try { existingUsable = Directory.Exists(Environment.ExpandEnvironmentVariables(existing)); }
        catch { existingUsable = false; }
      }
      // 升级时优先沿用当前安装位置（含全用户自定义目录）；仅当登记为空或目录已失效时才回退默认目录
      string initialDir = _uninstallMode
        ? (uninstallDir ?? existing ?? Program.DefaultDir())
        : (!string.IsNullOrEmpty(_dirOverride) ? _dirOverride
          : (existingUsable ? existing : Program.DefaultDir()));

      MakeLabel("天工工作台", 19, Hc ? TextCol : Color.FromArgb(244, 247, 252), FontStyle.Bold, 86, 22, 230, 34);
      MakeLabel("TIANGONG · AUTOMATION SUITE", 8.5f, Gold, FontStyle.Bold, 88, 56, 320, 18);
      Label badge = MakeLabel("v" + Program.AppVersion, 8.5f, Gold, FontStyle.Bold, 466, 28, 68, 24);
      badge.BackColor = PanelBg; badge.TextAlign = ContentAlignment.MiddleCenter;
      badge.Paint += delegate(object s, PaintEventArgs e)
      {
        using (Pen p = new Pen(Gold, 1f))
        using (GraphicsPath gp = GoldBar.Round(new Rectangle(0, 0, badge.Width - 1, badge.Height - 1), S(12)))
          e.Graphics.DrawPath(p, gp);
      };

      _closeBtn = MakeButton("×", false, 542, 8, 28, 28);
      _closeBtn.Font = UiFont(13f, FontStyle.Regular);
      _closeBtn.BackColor = Bg; _closeBtn.ForeColor = Muted;
      _closeBtn.AccessibleName = "关闭";
      _closeBtn.AccessibleDescription = "关闭安装向导";
      _closeBtn.MouseEnter += delegate { _closeBtn.ForeColor = Gold; };
      _closeBtn.MouseLeave += delegate { _closeBtn.ForeColor = Muted; };
      _closeBtn.Click += delegate { if (!_busy) Close(); };

      MakeLabel(_uninstallMode ? "卸载向导" : (_repairPreset ? "修复安装" : "安装向导"), 9.5f, Gold, FontStyle.Bold, 28, 108, 140, 20);
      MakeLabel(_uninstallMode ? "确定要移除天工工作台吗？" : (_repairPreset ? "将用官方文件覆盖程序与同名内置脚本，保留你新增的文件。" : "选择安装位置，然后点击「安装」。"), 10.5f, TextCol, FontStyle.Regular, 28, 128, 524, 24);
      MakeLabel("安装位置", 8.8f, Muted, FontStyle.Regular, 28, 162, 120, 18);

      Panel pathHost = new Panel();
      pathHost.BackColor = Line;
      pathHost.Bounds = new Rectangle(S(28), S(184), S(430), S(36));
      Controls.Add(pathHost);
      _pathBox = new TextBox();
      _pathBox.BorderStyle = BorderStyle.None;
      _pathBox.BackColor = FieldBg;
      _pathBox.ForeColor = TextCol;
      _pathBox.Font = UiFont(9.5f, FontStyle.Regular);
      _pathBox.Text = initialDir;
      _pathBox.AccessibleName = "安装位置";
      _pathBox.AccessibleDescription = "天工工作台的安装文件夹；卸载时显示要移除的安装位置。";
      _pathBox.Bounds = new Rectangle(S(2), S(2), S(426), S(30));
      _pathBox.Enter += delegate { if (!_uninstallMode) pathHost.BackColor = Gold; };
      _pathBox.Leave += delegate { pathHost.BackColor = Line; };
      if (_uninstallMode) _pathBox.ReadOnly = true;
      pathHost.Controls.Add(_pathBox);

      _browseBtn = MakeButton("浏览…", false, 468, 183, 84, 38);
      _browseBtn.AccessibleName = "浏览";
      _browseBtn.AccessibleDescription = "选择安装文件夹";
      _browseBtn.Click += delegate
      {
        string cur = "";
        try { cur = Environment.ExpandEnvironmentVariables(_pathBox.Text.Trim()); } catch { }
        string picked = FolderPicker.Pick(Handle, cur, "选择天工工作台的安装位置");
        if (!string.IsNullOrEmpty(picked)) _pathBox.Text = picked;
      };

      string hintText;
      if (_uninstallMode)
      {
        hintText = "仅删除安装清单内的文件，用户新增或修改的文件会保留。";
      }
      else
      {
        string norm; string msg;
        Program.ValidateInstallTarget(initialDir, out norm, out msg);
        hintText = msg;
        _pathBox.TextChanged += delegate { if (!_busy) UpdatePathHint(); };
      }
      _hintLbl = MakeLabel(hintText, 8.8f, Muted, FontStyle.Regular, 28, 230, 524, 20);
      if (!_uninstallMode) UpdatePathHint();

      _deskCheck = MakeCheckBox("创建桌面快捷方式", 28, 256, 260);
      _deskCheck.Checked = true;
      _deskCheck.AccessibleName = "创建桌面快捷方式";
      _launchCheck = MakeCheckBox("安装完成后立即启动天工工作台", 28, 280, 340);
      _launchCheck.Checked = !_repairPreset;
      _launchCheck.AccessibleName = "安装完成后立即启动天工工作台";
      _repairCheck = MakeCheckBox("覆盖已有内置脚本（修复安装）", 28, 304, 360);
      _repairCheck.Checked = _repairPreset;
      _repairCheck.AccessibleName = "覆盖已有内置脚本（修复安装）";
      _repairCheck.AccessibleDescription = "勾选后用安装包内的官方脚本覆盖同名内置脚本，保留用户自己新增的文件。";

      if (_uninstallMode)
      {
        _browseBtn.Visible = false;
        _deskCheck.Visible = false;
        _launchCheck.Visible = false;
        _repairCheck.Visible = false;
      }

      _statusLbl = MakeLabel(_uninstallMode ? "准备卸载" : "准备安装", 9f, Muted, FontStyle.Regular, 28, 330, 440, 20);
      _statusLbl.AutoEllipsis = true;
      _pctLbl = MakeLabel("", 9f, Gold, FontStyle.Bold, 470, 330, 82, 20);
      _pctLbl.TextAlign = ContentAlignment.MiddleRight;
      _bar = new GoldBar();
      _bar.Bounds = new Rectangle(S(28), S(354), S(524), S(6));
      Controls.Add(_bar);

      _primaryBtn = MakeButton(_uninstallMode ? "卸载" : (_repairPreset ? "开始修复" : "安装"), true, 410, 372, 142, 38);
      _cancelBtn = MakeButton("取消", false, 326, 372, 72, 38);
      _primaryBtn.AccessibleName = _uninstallMode ? "卸载" : (_repairPreset ? "开始修复" : "安装");
      _primaryBtn.AccessibleDescription = _uninstallMode ? "开始卸载天工工作台" : "按当前设置安装或修复天工工作台";
      _cancelBtn.AccessibleName = "取消";
      _cancelBtn.AccessibleDescription = "取消并关闭向导";
      _primaryBtn.Click += delegate { OnPrimary(); };
      _cancelBtn.Click += delegate { if (!_busy) Close(); };

      AcceptButton = _primaryBtn;
      CancelButton = _cancelBtn;
      _closeBtn.TabIndex = 0;
      _pathBox.TabIndex = 1;
      _browseBtn.TabIndex = 2;
      _deskCheck.TabIndex = 3;
      _launchCheck.TabIndex = 4;
      _repairCheck.TabIndex = 5;
      _cancelBtn.TabIndex = 6;
      _primaryBtn.TabIndex = 7;
    }

    CheckBox MakeCheckBox(string text, int x, int y, int w)
    {
      CheckBox c = new CheckBox();
      c.Text = text;
      c.Checked = false;
      c.Font = UiFont(9.5f, FontStyle.Regular);
      c.ForeColor = TextCol;
      c.BackColor = Bg;
      c.Bounds = new Rectangle(S(x), S(y), S(w), S(22));
      c.TabStop = true;
      Controls.Add(c);
      return c;
    }

    void UpdatePathHint()
    {
      if (_hintLbl == null) return;
      string norm; string msg;
      bool ok = Program.ValidateInstallTarget(_pathBox.Text, out norm, out msg);
      _hintLbl.Text = msg;
      _hintLbl.ForeColor = ok ? Muted : ErrorCol;
    }

    void SetProgress(string status, int value)
    {
      if (IsDisposed || !IsHandleCreated) return;
      if (InvokeRequired) { BeginInvoke(new Action<string, int>(SetProgress), status, value); return; }
      try
      {
        _statusLbl.Text = status;
        _pctLbl.Text = value + "%";
        _bar.Value = Math.Max(_bar.Value, value);
      }
      catch { }
    }

    void OnPrimary()
    {
      if (_done) { Close(); return; }
      if (_busy) return;
      if (_uninstallMode)
      {
        string dir = _pathBox.Text.Trim();
        if (dir.Length == 0) return;
        if (MessageBox.Show(this, "确定卸载天工工作台？\n将只移除安装清单中登记的文件；用户新增或修改的脚本与文件会保留。", "卸载确认", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        _busy = true; _primaryBtn.Enabled = false; _cancelBtn.Enabled = false; _closeBtn.Enabled = false;
        _browseBtn.Enabled = false;
        SetProgress("正在准备卸载…", 1);
        Thread t = new Thread(delegate()
        {
          try
          {
            Program.Uninstall(dir, SetProgress);
            try
            {
              BeginInvoke(new Action(delegate
              {
                _busy = false; _done = true;
                _primaryBtn.Enabled = true; _primaryBtn.Text = "完成";
                _cancelBtn.Visible = false; _closeBtn.Enabled = true;
                _statusLbl.Text = "卸载完成"; _statusLbl.ForeColor = Green;
                _pctLbl.Text = "100%";
                ApplyDeferredUiChanges();
              }));
            }
            catch { }
          }
          catch (Exception ex)
          {
            Program.Log("界面卸载失败: " + ex.Message);
            try
            {
              BeginInvoke(new Action(delegate
              {
                _busy = false; _primaryBtn.Enabled = true; _cancelBtn.Enabled = true; _closeBtn.Enabled = true;
                _statusLbl.Text = "卸载失败：" + ex.Message; _statusLbl.ForeColor = ErrorCol;
                ApplyDeferredUiChanges();
                MessageBox.Show(this, "卸载失败：" + ex.Message + "\n详情见 " + Program.LogPath, "天工工作台", MessageBoxButtons.OK, MessageBoxIcon.Error);
              }));
            }
            catch { }
          }
        });
        t.IsBackground = true; t.Start();
        return;
      }

      string target = _pathBox.Text.Trim();
      string norm; string vmsg;
      if (!Program.ValidateInstallTarget(target, out norm, out vmsg))
      {
        MessageBox.Show(this, vmsg, "天工工作台", MessageBoxButtons.OK, MessageBoxIcon.Information);
        _pathBox.Focus();
        return;
      }
      target = norm;
      _boot = target;
      _bootDesk = _deskCheck.Checked;
      _bootLaunch = _launchCheck.Checked;
      _bootRepair = _repairCheck.Checked;
      _busy = true;
      _browseBtn.Enabled = false; _pathBox.Enabled = false; _deskCheck.Enabled = false; _launchCheck.Enabled = false; _repairCheck.Enabled = false;
      _primaryBtn.Enabled = false; _cancelBtn.Enabled = false; _closeBtn.Enabled = false;
      _statusLbl.ForeColor = TextCol;
      _bar.Value = 0;
      SetProgress("正在准备安装…", 1);
      Thread t2 = new Thread(delegate()
      {
        try
        {
          Program.Install(_boot, _bootDesk, _bootRepair, SetProgress);
          try
          {
            BeginInvoke(new Action(delegate
            {
              _busy = false; _done = true; _installedDir = _boot;
              _primaryBtn.Enabled = true; _primaryBtn.Text = "完成";
              _cancelBtn.Visible = false; _closeBtn.Enabled = true;
              bool launchOk = true;
              if (_bootLaunch)
              {
                try
                {
                  ProcessStartInfo psi = new ProcessStartInfo(Path.Combine(_boot, Program.AppExe));
                  psi.WorkingDirectory = _boot;
                  psi.UseShellExecute = true;
                  Process.Start(psi);
                }
                catch (Exception lex) { launchOk = false; Program.Log("自动启动失败: " + lex.Message); }
              }
              if (!launchOk)
              {
                _statusLbl.Text = "安装完成，但自动启动失败，请手动运行"; _statusLbl.ForeColor = ErrorCol;
              }
              else
              {
                _statusLbl.Text = _bootDesk ? "安装完成，已创建桌面与开始菜单快捷方式" : "安装完成，已创建开始菜单快捷方式";
                _statusLbl.ForeColor = Green;
              }
              _pctLbl.Text = "100%";
              ApplyDeferredUiChanges();
            }));
          }
          catch { }
        }
        catch (Exception ex)
        {
          Program.Log("界面安装失败: " + ex.Message);
          try
          {
            BeginInvoke(new Action(delegate
            {
              _busy = false;
              _browseBtn.Enabled = true; _pathBox.Enabled = true; _deskCheck.Enabled = true; _launchCheck.Enabled = true; _repairCheck.Enabled = true;
              _primaryBtn.Enabled = true; _cancelBtn.Enabled = true; _closeBtn.Enabled = true;
              _statusLbl.Text = "安装失败：" + ex.Message; _statusLbl.ForeColor = ErrorCol;
              ApplyDeferredUiChanges();
              MessageBox.Show(this, "安装失败：" + ex.Message + "\n详情见 " + Program.LogPath, "天工工作台", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }));
          }
          catch { }
        }
      });
      t2.IsBackground = true; t2.Start();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
      base.OnPaint(e);
      e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
      if (Hc) return;
      using (Pen p = new Pen(Color.FromArgb(58, 48, 33), 1f))
        e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
      using (Pen p = new Pen(Line, 1f))
        e.Graphics.DrawLine(p, S(28), S(100), Width - S(28), S(100));
      using (SolidBrush b = new SolidBrush(Gold))
      using (Pen ring = new Pen(Gold, Math.Max(1f, S(1.6f))))
      {
        float cx = S(48), cy = S(50), r = S(21);
        using (SolidBrush inner = new SolidBrush(Color.FromArgb(239, 204, 131)))
          e.Graphics.FillEllipse(inner, cx - S(18), cy - S(18), S(36), S(36));
        using (Font f = UiFont(15f, FontStyle.Bold))
        using (SolidBrush dark = new SolidBrush(Bg))
        using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
          e.Graphics.DrawString("天", f, dark, new RectangleF(cx - S(20), cy - S(20), S(40), S(40)), sf);
        e.Graphics.DrawEllipse(ring, cx - r, cy - r, r * 2, r * 2);
      }
    }
  }
}
