param(
  [string]$Setup = '',
  [switch]$KeepWork
)
# 安装器端到端测试（必须使用 build-installer.ps1 -DevTools 生成的测试构建）：
# UI smoke → 全新安装（含快捷方式冲突备份/恢复、特殊路径、日志目录）→ 故障注入回滚 → 升级保留用户脚本 →
# 修复安装 → 崩溃恢复（含非法 journal 拒绝）→ 卸载清理 → 全用户正向安装/卸载 → 非管理员拒绝。
# 通过 DEV_TOOLS 专用环境变量 TIANGONG_TEST_ROOT 把注册表、服务目录、快捷方式和日志重定向到临时沙盒，不会修改真实安装。
$ErrorActionPreference = 'Stop'
trap {
  $m = ("{0} (line {1})" -f $_.Exception.Message, $_.InvocationInfo.ScriptLineNumber) -replace "`r?`n", ' '
  if ($m.Length -gt 900) { $m = $m.Substring(0, 900) }
  Write-Host "::error title=E2E_TRAP::$m"
  exit 1
}
$root = Split-Path -Parent $PSScriptRoot
$ver = ([IO.File]::ReadAllText((Join-Path $root 'VERSION'))).Trim()
if (-not $Setup) {
  $Setup = Join-Path $root "dist-e2e\TianGong-Workbench-v$ver-Setup.exe"
}
$Setup = [IO.Path]::GetFullPath($Setup)
if (-not (Test-Path -LiteralPath $Setup)) { throw "找不到 DEV_TOOLS 测试安装包：$Setup（请先运行 installer\build-installer.ps1 -DevTools -OutDir dist-e2e）" }

# 防误用：普通发布安装包不包含沙盒后门，直接跑本脚本会写入真实系统；先确认是 DevTools 构建
$setupBytes = [IO.File]::ReadAllBytes($Setup)
$needleUnicode = [Text.Encoding]::Unicode.GetBytes('TIANGONG_TEST_ROOT')
$hasBackdoor = $false
for ($i = 0; $i -le $setupBytes.Length - $needleUnicode.Length; $i++) {
  if ($setupBytes[$i] -eq $needleUnicode[0] -and $setupBytes[$i + 1] -eq $needleUnicode[1]) {
    $ok = $true
    for ($j = 2; $j -lt $needleUnicode.Length; $j++) { if ($setupBytes[$i + $j] -ne $needleUnicode[$j]) { $ok = $false; break } }
    if ($ok) { $hasBackdoor = $true; break }
  }
}
if (-not $hasBackdoor) { throw '该安装包不是 DEV_TOOLS 测试构建，拒绝在真实系统上执行沙盒 E2E 测试。' }

$testReg = 'HKCU:\Software\TianGongWorkbenchTest'
$testRegHklm = 'HKLM:\Software\TianGongWorkbenchTest'
$script:passCount = 0
$script:failCount = 0

function Check([string]$name, [bool]$ok, [string]$detail = '') {
  if ($ok) { $script:passCount++; Write-Host ("[PASS] {0} {1}" -f $name, $detail) }
  else {
    $script:failCount++
    Write-Host ("[FAIL] {0} {1}" -f $name, $detail)
    if ($env:GITHUB_ACTIONS) {
      $msg = ("{0} :: {1}" -f $name, $detail) -replace "`r?`n", ' '
      if ($msg.Length -gt 900) { $msg = $msg.Substring(0, 900) }
      Write-Host ("::error title=E2E_FAIL::{0}" -f $msg)
    }
  }
}

function Invoke-Exe([string]$exe, [string[]]$arguments) {
  $quoted = @()
  foreach ($a in $arguments) {
    if ($a -match '[\s"&]') { $quoted += ('"' + ($a -replace '"', '\"') + '"') } else { $quoted += $a }
  }
  $argLine = $quoted -join ' '
  $p = Start-Process -FilePath $exe -ArgumentList $argLine -PassThru -Wait -WindowStyle Hidden
  return $p.ExitCode
}

function Invoke-ExeCapture([string]$exe, [string[]]$arguments) {
  $quoted = @()
  foreach ($a in $arguments) {
    if ($a -match '[\s"&]') { $quoted += ('"' + ($a -replace '"', '\"') + '"') } else { $quoted += $a }
  }
  $psi = New-Object Diagnostics.ProcessStartInfo
  $psi.FileName = $exe
  $psi.Arguments = $quoted -join ' '
  $psi.UseShellExecute = $false
  $psi.RedirectStandardOutput = $true
  $psi.RedirectStandardError = $true
  $psi.StandardOutputEncoding = [Text.Encoding]::UTF8
  $psi.StandardErrorEncoding = [Text.Encoding]::UTF8
  $psi.CreateNoWindow = $true
  $p = [Diagnostics.Process]::Start($psi)
  $errTask = $p.StandardError.ReadToEndAsync()
  $out = $p.StandardOutput.ReadToEnd()
  $p.WaitForExit()
  $err = $errTask.Result
  return @{ Code = $p.ExitCode; Out = (($out + "`n" + $err).Trim()) }
}

function Invoke-SelfTest([string]$appExe, [string]$scriptDir, [string]$reportPath) {
  if (Test-Path -LiteralPath $reportPath) { Remove-Item -LiteralPath $reportPath -Force }
  $code = Invoke-Exe $appExe @('--selftest', $reportPath, $scriptDir)
  if (-not (Test-Path -LiteralPath $reportPath)) { return @{ Code = $code; Pass = 0; Fail = -1; Header = '' } }
  $text = [IO.File]::ReadAllText($reportPath, [Text.Encoding]::UTF8)
  $m = [regex]::Match($text, '合计: PASS (\d+) / FAIL (\d+)')
  $header = ($text -split "`r?`n")[0]
  return @{
    Code = $code
    Pass = $(if ($m.Success) { [int]$m.Groups[1].Value } else { 0 })
    Fail = $(if ($m.Success) { [int]$m.Groups[2].Value } else { -1 })
    Header = $header
  }
}

function Get-GbkText([string]$path) {
  return [IO.File]::ReadAllText($path, [Text.Encoding]::GetEncoding(936))
}

function Test-IsAdmin {
  try {
    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    return (New-Object Security.Principal.WindowsPrincipal($id)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
  } catch { return $false }
}

# 部分 CI runner 的 %TEMP% 是 8.3 短路径（RUNNER~1），比较注册表 InstallLocation 前统一展开为长路径。
if (-not ('TgNativePath' -as [type])) {
  Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class TgNativePath {
  [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
  static extern uint GetLongPathName(string shortPath, StringBuilder longPath, uint bufferLength);
  public static string Long(string path) {
    if (string.IsNullOrEmpty(path)) return path;
    StringBuilder sb = new StringBuilder(4096);
    uint n = GetLongPathName(path, sb, (uint)sb.Capacity);
    return n > 0 ? sb.ToString(0, (int)n) : path;
  }
}
'@
}
function Get-LongPath([string]$path) {
  if ([string]::IsNullOrEmpty($path)) { return $path }
  return [TgNativePath]::Long($path)
}

# 统一 %TEMP% 为长路径，避免系统/快捷方式返回长路径而测试仍持有 8.3 短路径导致比较误判。
$longTemp = Get-LongPath $env:TEMP
if ($longTemp) { $env:TEMP = $longTemp; $env:TMP = $longTemp }
$work = Join-Path $env:TEMP ('tg_e2e_' + [guid]::NewGuid().ToString('N'))
$sandbox = Join-Path $work 'sandbox'
New-Item -ItemType Directory -Force -Path $work | Out-Null
$env:TIANGONG_TEST_ROOT = $sandbox

try {
  if (Test-Path -LiteralPath $testReg) { Remove-Item -LiteralPath $testReg -Recurse -Force }
  $isAdmin = Test-IsAdmin
  if ($isAdmin -and (Test-Path -LiteralPath $testRegHklm)) { Remove-Item -LiteralPath $testRegHklm -Recurse -Force }
  $service = Join-Path $sandbox 'service'
  $deskLnk = Join-Path $sandbox 'shortcuts\desktop\天工工作台.lnk'
  $menuLnk = Join-Path $sandbox 'shortcuts\programs\天工工作台\天工工作台.lnk'
  $gbk = [Text.Encoding]::GetEncoding(936)

  # ---------- 0. GUI smoke：依次构造/释放安装、卸载、高对比度安装/卸载窗体（仅 DevTools 可用） ----------
  $code = Invoke-Exe $Setup @('--ui-smoke')
  Check '图形安装/卸载向导构造与高对比度 smoke' ($code -eq 0) "exit=$code"
  $quoteOut = Join-Path $work 'cli_quote.txt'
  $code = Invoke-Exe $Setup @('--test-cli-quote', $quoteOut)
  $quoteGot = if (Test-Path -LiteralPath $quoteOut) { [IO.File]::ReadAllText($quoteOut) } else { '' }
  $quoteExp = '"C:\a b\\" plain "x\"y" ""'
  Check '命令行引号转义：结尾反斜杠翻倍/空参数/引号参数' ($code -eq 0 -and $quoteGot -eq $quoteExp) "got=$quoteGot"

  # 磁盘空间预检：估算内嵌 payload 体积；目标盘空间不足在解包前即拦截并给出明确提示
  $code = Invoke-Exe $Setup @('--test-disk-preflight')
  Check '磁盘空间预检：成功估算安装载荷体积并校验临时盘可用空间' ($code -eq 0) "exit=$code"
  $pre = Invoke-ExeCapture $Setup @('--test-disk-preflight', $work)
  Check '磁盘空间预检：目标盘空间不足在解包前拦截且错误文案明确' ($pre.Code -eq 0 -and $pre.Out.Contains('空间不足')) "exit=$($pre.Code) out=$($pre.Out)"

  # 单实例锁：同一会话内第二个安装/卸载进程必须被拒绝
  $lockMarker = Join-Path $work 'single-instance.lock'
  $holder = Start-Process -FilePath $Setup -ArgumentList ('--test-single-lock 4000 "' + $lockMarker + '"') -PassThru -WindowStyle Hidden
  $lockReady = $false
  for ($i = 0; $i -lt 50; $i++) {
    if (Test-Path -LiteralPath $lockMarker) { $lockReady = $true; break }
    if ($holder.HasExited) { break }
    Start-Sleep -Milliseconds 100
  }
  $secondCode = if ($lockReady) { Invoke-Exe $Setup @('--test-single-lock', '100') } else { -1 }
  $holder.WaitForExit(10000) | Out-Null
  $holderOk = $holder.HasExited -and ($holder.ExitCode -eq 0)
  try { if (-not $holder.HasExited) { $holder.Kill() } } catch { }
  Check '单实例锁：持有锁期间第二个安装/卸载进程被拒绝，释放后可再次获取' ($lockReady -and $holderOk -and ($secondCode -eq 1)) "ready=$lockReady holder=$($holder.ExitCode) second=$secondCode"

  # 服务目录 ACL 规则（无需管理员即可验证：在临时目录上应用与全用户安装相同的 ACL）
  $aclDir = Join-Path $work 'acl service'
  New-Item -ItemType Directory -Force -Path $aclDir | Out-Null
  $preAcl = Get-Acl -LiteralPath $aclDir
  $selfSid = [Security.Principal.WindowsIdentity]::GetCurrent().User
  $preAcl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new($selfSid, 'FullControl', 'ContainerInherit,ObjectInherit', 'None', 'Allow'))
  Set-Acl -LiteralPath $aclDir -AclObject $preAcl
  $code = Invoke-Exe $Setup @('--test-service-acl', $aclDir)
  $acl = $null; $usersRule = $null; $selfRule = $null
  if (Test-Path -LiteralPath $aclDir) {
    $acl = Get-Acl -LiteralPath $aclDir
    foreach ($r in $acl.Access) {
      try { $sid = $r.IdentityReference.Translate([Security.Principal.SecurityIdentifier]).Value } catch { continue }
      if ($sid -eq 'S-1-5-32-545' -and $r.AccessControlType -eq 'Allow') { $usersRule = $r }
      if ($sid -eq $selfSid.Value -and $r.AccessControlType -eq 'Allow') { $selfRule = $r }
    }
  }
  $userRights = if ($usersRule) { [int]$usersRule.FileSystemRights } else { -1 }
  $aclOk = ($code -eq 0) -and $acl -and ($acl.AreAccessRulesProtected -eq $true) -and $usersRule -and (($userRights -band 0x200A9) -eq 0x200A9) -and (($userRights -band 0xD0156) -eq 0) -and (-not $selfRule)
  Check '服务目录 ACL：Users 仅读取执行、无写删权限、继承已保护、预置显式 ACE 被重建清除' $aclOk "exit=$code protected=$($acl.AreAccessRulesProtected) rights=$userRights explicitSelf=$([bool]$selfRule)"
  try {
    if ($acl) {
      $me = [Security.Principal.WindowsIdentity]::GetCurrent().User
      $acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new($me, 'FullControl', 'ContainerInherit,ObjectInherit', 'None', 'Allow'))
      Set-Acl -LiteralPath $aclDir -AclObject $acl
      Remove-Item -LiteralPath $aclDir -Recurse -Force -ErrorAction SilentlyContinue
    }
  } catch { }

  # ---------- 1. 全新安装（冲突快捷方式备份、特殊路径、日志） ----------
  $app1 = Join-Path $work '应用 100% & 测试'
  $appExe1 = Join-Path $app1 '天工工作台.exe'
  $preEmpty = Join-Path $app1 '预留空目录\子目录'
  New-Item -ItemType Directory -Force -Path $preEmpty | Out-Null
  $originalUserLnkHash = ''
  $code = Invoke-Exe $Setup @('--test-create-shortcut', $deskLnk, 'C:\Windows\notepad.exe')
  Check '预置用户已有桌面快捷方式（用于冲突备份/恢复测试）' ($code -eq 0 -and (Test-Path -LiteralPath $deskLnk)) "exit=$code"
  if (Test-Path -LiteralPath $deskLnk) { $originalUserLnkHash = (Get-FileHash -LiteralPath $deskLnk -Algorithm SHA256).Hash }

  $code = Invoke-Exe $Setup @('--silent-install', $app1)
  Check '全新静默安装（含空格/中文/%/& 路径）返回 0' ($code -eq 0) "exit=$code"
  Check '目标目录只有空子目录时视为空目录：允许安装并保留原空目录' ($code -eq 0 -and (Test-Path -LiteralPath $preEmpty)) "exit=$code"
  Check '主程序、清单、使用说明已安装' ((Test-Path -LiteralPath $appExe1) -and (Test-Path -LiteralPath (Join-Path $app1 '.tiangong-manifest.tsv')) -and (Test-Path -LiteralPath (Join-Path $app1 '使用说明.md')))
  Check '卸载助手与修复入口已写入服务目录' ((Test-Path -LiteralPath (Join-Path $service 'uninstall.exe')) -and (Test-Path -LiteralPath (Join-Path $service 'setup.exe')))
  Check '未残留安装恢复日志' (-not (Test-Path -LiteralPath (Join-Path $service 'pending-install.txt')))
  Check '沙盒桌面快捷方式已创建' (Test-Path -LiteralPath $deskLnk)
  Check '沙盒开始菜单快捷方式已创建' (Test-Path -LiteralPath $menuLnk)
  $targetFile = Join-Path $work 'desk_target.txt'
  $null = Invoke-Exe $Setup @('--test-shortcut-target', $deskLnk, $targetFile)
  $deskTarget = if (Test-Path -LiteralPath $targetFile) { [IO.File]::ReadAllText($targetFile, [Text.Encoding]::UTF8).Trim() } else { '' }
  Check '冲突桌面快捷方式已指向天工工作台并保存原备份' ($deskTarget -ieq $appExe1 -and (Test-Path -LiteralPath ($deskLnk + '.tiangong-backup'))) "target=$deskTarget"
  $reg = Get-ItemProperty -LiteralPath "$testReg\Uninstall" -ErrorAction SilentlyContinue
  $modifyOk = $reg.ModifyPath -and ($reg.ModifyPath -like '*--repair-ui*')
  $noLegacyFlags = ($null -eq $reg.PSObject.Properties['NoModify']) -and ($null -eq $reg.PSObject.Properties['NoRepair'])
  $locationOk = ((Get-LongPath $reg.InstallLocation).TrimEnd('\') -ieq (Get-LongPath $app1).TrimEnd('\'))
  Check '注册表记录版本/位置/修复入口' ($reg -and $reg.DisplayVersion -eq $ver -and $locationOk -and $modifyOk -and $noLegacyFlags) "ver=$($reg.DisplayVersion) loc=$($reg.InstallLocation)"
  $logPath = Join-Path $sandbox 'logs\setup.log'
  Check '安装日志写入应用数据目录（非 %TEMP%）' (Test-Path -LiteralPath $logPath)
  $st = Invoke-SelfTest $appExe1 (Join-Path $app1 '脚本库') (Join-Path $work 'selftest1.txt')
  Check '已安装主程序自测全部通过' ($st.Code -eq 0 -and $st.Fail -eq 0 -and $st.Pass -ge 87) ("PASS=$($st.Pass) FAIL=$($st.Fail)")
  Check '自测报告版本号与程序版本一致' ($st.Header -like "*v$ver*") $st.Header
  $appLog = Join-Path $env:LOCALAPPDATA 'TianGong\logs\app.log'
  Check '主程序日志写入 %LOCALAPPDATA%\\TianGong\\logs' (Test-Path -LiteralPath $appLog)

  # ---------- 1b. 故障注入：磁盘空间不足在解包/落盘前拦截；注册表写入后强制失败验证完整回滚 ----------
  $lowDiskApp = Join-Path $work '低磁盘空间 应用'
  $env:TIANGONG_TEST_FAULT = 'low-disk'
  try { $code = Invoke-Exe $Setup @('--silent-install', $lowDiskApp, '--no-desktop') }
  finally { Remove-Item Env:TIANGONG_TEST_FAULT -ErrorAction SilentlyContinue }
  Check '注入磁盘空间不足：安装返回非 0 且不创建目标目录' ($code -ne 0 -and -not (Test-Path -LiteralPath $lowDiskApp)) "exit=$code"
  Check '磁盘空间不足拦截不影响已有安装与恢复日志' ((Test-Path -LiteralPath $appExe1) -and (Test-Path -LiteralPath (Join-Path $app1 '.tiangong-manifest.tsv')) -and -not (Test-Path -LiteralPath (Join-Path $service 'pending-install.txt')))

  $faultApp = Join-Path $work '故障回滚 100% & 应用'
  $env:TIANGONG_TEST_FAULT = 'after-registry'
  try { $code = Invoke-Exe $Setup @('--silent-install', $faultApp, '--no-desktop') }
  finally { Remove-Item Env:TIANGONG_TEST_FAULT -ErrorAction SilentlyContinue }
  Check '注入故障的安装返回非 0' ($code -ne 0) "exit=$code"
  Check '故障回滚清除新目录中的半安装文件' (-not (Test-Path -LiteralPath (Join-Path $faultApp '天工工作台.exe')) -and -not (Test-Path -LiteralPath (Join-Path $faultApp '.tiangong-manifest.tsv')))
  Check '故障回滚清理新建的安装根目录与空子目录（无残留）' (-not (Test-Path -LiteralPath $faultApp))
  Check '故障回滚不影响原有安装与恢复日志清理' ((Test-Path -LiteralPath $appExe1) -and (Test-Path -LiteralPath (Join-Path $app1 '.tiangong-manifest.tsv')) -and -not (Test-Path -LiteralPath (Join-Path $service 'pending-install.txt')))
  $regAfterFault = Get-ItemProperty -LiteralPath "$testReg\Uninstall" -ErrorAction SilentlyContinue
  $locAfterFault = if ($regAfterFault) { ((Get-LongPath $regAfterFault.InstallLocation).TrimEnd('\') -ieq (Get-LongPath $app1).TrimEnd('\')) } else { $false }
  $null = Invoke-Exe $Setup @('--test-shortcut-target', $deskLnk, $targetFile)
  $deskTargetAfterFault = if (Test-Path -LiteralPath $targetFile) { [IO.File]::ReadAllText($targetFile, [Text.Encoding]::UTF8).Trim() } else { '' }
  Check '故障回滚恢复注册表、快捷方式及其原始用户备份原状态' ($locAfterFault -and ($deskTargetAfterFault -ieq $appExe1) -and (Test-Path -LiteralPath $menuLnk) -and (Test-Path -LiteralPath ($deskLnk + '.tiangong-backup')) -and ((Get-FileHash -LiteralPath ($deskLnk + '.tiangong-backup') -Algorithm SHA256).Hash -eq $originalUserLnkHash)) "regLoc=$($regAfterFault.InstallLocation) lnk=$deskTargetAfterFault"

  # ---------- 2. 升级安装：保留用户修改/新增的脚本 ----------
  $official = Get-ChildItem -LiteralPath (Join-Path $app1 '脚本库') -Filter '*.Q' -File | Sort-Object Name | Select-Object -First 1
  $marker = "`r`n// e2e-user-edit-marker`r`n"
  [IO.File]::AppendAllText($official.FullName, $marker, $gbk)
  $custom = Join-Path $app1 '脚本库\我的自定义脚本.Q'
  [IO.File]::WriteAllText($custom, "TracePrint 1`r`nEndScript`r`n", $gbk)
  $code = Invoke-Exe $Setup @('--silent-install', $app1, '--no-desktop')
  Check '覆盖升级返回 0' ($code -eq 0) "exit=$code"
  $afterOfficial = Get-GbkText $official.FullName
  Check '升级保留用户修改过的官方脚本' ($afterOfficial.Contains('e2e-user-edit-marker')) $official.Name
  Check '升级保留用户新增的自定义脚本' (Test-Path -LiteralPath $custom)
  $legacyMapPath = Join-Path $app1 '脚本库\.tg-legacy-hashes.tsv'
  $legacyMapText = if (Test-Path -LiteralPath $legacyMapPath) { [IO.File]::ReadAllText($legacyMapPath, [Text.Encoding]::UTF8) } else { '' }
  Check '升级记录旧版官方脚本模板哈希（供无 .tg-seeded.tsv 的旧用户副本认领更新）' ((Test-Path -LiteralPath $legacyMapPath) -and ($legacyMapText -like "*$($official.Name)`t*"))
  # 连续升级（中间未启动程序）：已有历史哈希表必须在清理旧清单文件前读取并累积合并，不能丢失更早版本模板哈希
  $sentinelRel = '旧版哨兵.Q'
  $sentinelHash = ('a' * 64)
  [IO.File]::AppendAllText($legacyMapPath, "$sentinelRel`t$sentinelHash`n", (New-Object Text.UTF8Encoding($false)))
  $code = Invoke-Exe $Setup @('--silent-install', $app1, '--no-desktop')
  $legacyAfter = if (Test-Path -LiteralPath $legacyMapPath) { [IO.File]::ReadAllText($legacyMapPath, [Text.Encoding]::UTF8) } else { '' }
  Check '连续升级累积保留旧版脚本历史哈希（旧清单清理不丢历史版本）' ($code -eq 0 -and $legacyAfter.Contains("$sentinelRel`t$sentinelHash") -and ($legacyAfter -like "*$($official.Name)`t*")) "exit=$code lines=$(($legacyAfter -split "`n").Count)"
  Check '升级后桌面快捷方式未受影响' (Test-Path -LiteralPath $deskLnk)

  # ---------- 3. 修复安装：恢复被改动的官方脚本，保留用户新增文件 ----------
  $code = Invoke-Exe $Setup @('--silent-install', $app1, '--no-desktop', '--repair')
  Check '修复安装返回 0' ($code -eq 0) "exit=$code"
  $afterRepair = Get-GbkText $official.FullName
  Check '修复安装恢复官方脚本内容' (-not $afterRepair.Contains('e2e-user-edit-marker')) $official.Name
  Check '修复安装保留用户新增脚本' (Test-Path -LiteralPath $custom)
  $st2 = Invoke-SelfTest $appExe1 (Join-Path $app1 '脚本库') (Join-Path $work 'selftest2.txt')
  Check '修复后自测全部通过' ($st2.Code -eq 0 -and $st2.Fail -eq 0 -and $st2.Pass -ge 87) ("PASS=$($st2.Pass) FAIL=$($st2.Fail)")
  # 参数顺序无关：选项写在 --silent-install 之前、目录之后混排都应被识别
  $code = Invoke-Exe $Setup @('--no-desktop', '--hc', '--silent-install', $app1, '--repair')
  Check '静默安装参数顺序无关（--no-desktop/--hc 在 --silent-install 之前）' ($code -eq 0 -and (Test-Path -LiteralPath (Join-Path $app1 '天工工作台.exe'))) "exit=$code"

  # ---------- 3c. 无清单旧版目录升级：写入内置历史模板哈希基线，用户修改/新增脚本保留，未改旧模板可被认领 ----------
  $legacyApp = Join-Path $work '旧版无清单 目录'
  New-Item -ItemType Directory -Force -Path $legacyApp | Out-Null
  Copy-Item -LiteralPath $appExe1 -Destination (Join-Path $legacyApp '天工工作台.exe') -Force
  Copy-Item -LiteralPath (Join-Path $app1 '脚本库') -Destination (Join-Path $legacyApp '脚本库') -Recurse -Force
  Remove-Item -LiteralPath (Join-Path $legacyApp '.tiangong-manifest.tsv') -Force -ErrorAction SilentlyContinue
  Remove-Item -LiteralPath (Join-Path $legacyApp '脚本库\.tg-legacy-hashes.tsv') -Force -ErrorAction SilentlyContinue
  $legacyOfficial = Join-Path $legacyApp ('脚本库\' + $official.Name)
  [IO.File]::AppendAllText($legacyOfficial, $marker, $gbk)
  Set-ItemProperty -LiteralPath "$testReg\Uninstall" -Name InstallLocation -Value $legacyApp
  $code = Invoke-Exe $Setup @('--silent-install', $legacyApp, '--no-desktop')
  $legacyNoManifestMap = Join-Path $legacyApp '脚本库\.tg-legacy-hashes.tsv'
  $lnmText = if (Test-Path -LiteralPath $legacyNoManifestMap) { [IO.File]::ReadAllText($legacyNoManifestMap, [Text.Encoding]::UTF8) } else { '' }
  $lnmLines = @($lnmText -split "`n" | Where-Object { $_.Trim().Length -gt 0 }).Count
  Check '无清单旧版目录升级成功并写入内置历史哈希基线' ($code -eq 0 -and (Test-Path -LiteralPath (Join-Path $legacyApp '.tiangong-manifest.tsv')) -and ($lnmText -like "*$($official.Name)`t*") -and ($lnmLines -ge 10)) "exit=$code lines=$lnmLines"
  Check '无清单旧版目录升级保留用户修改与新增脚本' ((Test-Path -LiteralPath (Join-Path $legacyApp '脚本库\我的自定义脚本.Q')) -and (Get-GbkText $legacyOfficial).Contains('e2e-user-edit-marker')) $official.Name
  Set-ItemProperty -LiteralPath "$testReg\Uninstall" -Name InstallLocation -Value $app1
  Remove-Item -LiteralPath $legacyApp -Recurse -Force -ErrorAction SilentlyContinue

  # ---------- 3b. 换目录安装：迁移用户新增/修改脚本，清理旧目录官方文件并恢复用户原桌面快捷方式 ----------
  [IO.File]::AppendAllText($official.FullName, $marker, $gbk)
  $app2 = Join-Path $work '迁移后的新目录 100%'
  $appExe2 = Join-Path $app2 '天工工作台.exe'
  $code = Invoke-Exe $Setup @('--silent-install', $app2, '--no-desktop')
  Check '换目录静默安装返回 0' ($code -eq 0) "exit=$code"
  $migratedOfficial = Join-Path $app2 ('脚本库\' + $official.Name)
  $custom2 = Join-Path $app2 '脚本库\我的自定义脚本.Q'
  Check '换目录迁移用户新增的自定义脚本' ((Test-Path -LiteralPath $custom2) -and (Get-GbkText $custom2).Contains('TracePrint 1'))
  Check '换目录迁移用户修改过的官方脚本（不被新模板覆盖）' ((Test-Path -LiteralPath $migratedOfficial) -and (Get-GbkText $migratedOfficial).Contains('e2e-user-edit-marker')) $official.Name
  Check '换目录后清理旧目录官方程序/清单并保留旧目录用户脚本' ((-not (Test-Path -LiteralPath $appExe1)) -and (-not (Test-Path -LiteralPath (Join-Path $app1 '.tiangong-manifest.tsv'))) -and (Test-Path -LiteralPath $custom))
  $regMoved = Get-ItemProperty -LiteralPath "$testReg\Uninstall" -ErrorAction SilentlyContinue
  $locMovedOk = $regMoved -and ((Get-LongPath $regMoved.InstallLocation).TrimEnd('\') -ieq (Get-LongPath $app2).TrimEnd('\'))
  $null = Invoke-Exe $Setup @('--test-shortcut-target', $menuLnk, $targetFile)
  $menuTarget = if (Test-Path -LiteralPath $targetFile) { [IO.File]::ReadAllText($targetFile, [Text.Encoding]::UTF8).Trim() } else { '' }
  Check '换目录且不创建桌面快捷方式：注册表/开始菜单指向新目录，旧桌面快捷方式移除并恢复用户原快捷方式' ($locMovedOk -and ($menuTarget -ieq $appExe2) -and (Test-Path -LiteralPath $deskLnk) -and ((Get-FileHash -LiteralPath $deskLnk -Algorithm SHA256).Hash -eq $originalUserLnkHash) -and (-not (Test-Path -LiteralPath ($deskLnk + '.tiangong-backup')))) "loc=$($regMoved.InstallLocation) menu=$menuTarget"
  $custom = $custom2

  # ---------- 4. 崩溃恢复：非法 journal（旧 %TEMP% 备份路径）拒绝；--help/错误参数不触发恢复；服务目录 work 下合法 journal 完整回滚 ----------
  $badTargetFile = Join-Path $work 'not_a_dir_target.txt'
  [IO.File]::WriteAllText($badTargetFile, 'x', [Text.Encoding]::UTF8)
  $unsafeDir = Join-Path $work 'unsafe_target'
  New-Item -ItemType Directory -Force -Path $unsafeDir | Out-Null
  [IO.File]::WriteAllText((Join-Path $unsafeDir 'keep.txt'), 'DO-NOT-TOUCH', [Text.Encoding]::UTF8)
  $legacyBak = Join-Path $env:TEMP ('TianGongBackup-e2e-legacy-' + [guid]::NewGuid().ToString('N'))
  $legacyStage = Join-Path $env:TEMP ('TianGongStage-e2e-legacy-' + [guid]::NewGuid().ToString('N'))
  New-Item -ItemType Directory -Force -Path $service, $legacyBak, $legacyStage | Out-Null
  [IO.File]::WriteAllText((Join-Path $legacyBak 'old.txt'), 'LEGACY-KEEP', [Text.Encoding]::UTF8)
  [IO.File]::WriteAllText((Join-Path $legacyStage 'junk.bin'), 'junk', [Text.Encoding]::UTF8)
  [IO.File]::WriteAllLines((Join-Path $service 'pending-install.txt'), @($unsafeDir, $legacyBak, $legacyStage), (New-Object Text.UTF8Encoding($false)))
  $code = Invoke-Exe $Setup @('--silent-install', $badTargetFile)
  Check '非法 journal（备份仍在旧 %TEMP% 路径）被拒绝：目标与旧备份不被改动、日志删除' ($code -eq 1 -and (Test-Path -LiteralPath (Join-Path $unsafeDir 'keep.txt')) -and (Test-Path -LiteralPath (Join-Path $legacyBak 'old.txt')) -and (Test-Path -LiteralPath (Join-Path $legacyStage 'junk.bin')) -and -not (Test-Path -LiteralPath (Join-Path $service 'pending-install.txt'))) "exit=$code"
  Remove-Item -LiteralPath $legacyBak, $legacyStage -Recurse -Force -ErrorAction SilentlyContinue

  $workRoot = Join-Path $service 'work'
  $rec = Join-Path $work 'recover_app'
  $bak = Join-Path $workRoot ('backup-' + [guid]::NewGuid().ToString('N'))
  $crashStage = Join-Path $workRoot ('stage-' + [guid]::NewGuid().ToString('N'))
  New-Item -ItemType Directory -Force -Path $rec, $bak, $crashStage | Out-Null
  $crashSub = Join-Path $rec 'created_sub\leaf'
  New-Item -ItemType Directory -Force -Path $crashSub | Out-Null
  [IO.File]::WriteAllText((Join-Path $rec 'old.txt'), 'HALF-NEW', [Text.Encoding]::UTF8)
  [IO.File]::WriteAllText((Join-Path $rec 'created.txt'), 'SHOULD-BE-REMOVED', [Text.Encoding]::UTF8)
  [IO.File]::WriteAllText((Join-Path $rec '.tiangong-manifest.tsv'), 'HALF-MANIFEST', [Text.Encoding]::UTF8)
  [IO.File]::WriteAllText((Join-Path $bak 'old.txt'), 'ORIGINAL-OLD', [Text.Encoding]::UTF8)
  [IO.File]::WriteAllText((Join-Path $bak '__manifest.tsv'), 'ORIGINAL-MANIFEST', [Text.Encoding]::UTF8)
  $bakOldHash = (Get-FileHash -LiteralPath (Join-Path $bak 'old.txt') -Algorithm SHA256).Hash.ToLowerInvariant()
  $bakManifestHash = (Get-FileHash -LiteralPath (Join-Path $bak '__manifest.tsv') -Algorithm SHA256).Hash.ToLowerInvariant()
  [IO.File]::WriteAllText((Join-Path $bak '__files.sha256'), "old.txt`t$bakOldHash`n__manifest.tsv`t$bakManifestHash`n", (New-Object Text.UTF8Encoding($false)))
  [IO.File]::WriteAllText((Join-Path $bak '__created.txt'), "created.txt`n", [Text.Encoding]::UTF8)
  [IO.File]::WriteAllText((Join-Path $bak '__created_dirs.txt'), "created_sub`ncreated_sub\leaf`n", (New-Object Text.UTF8Encoding($false)))
  [IO.File]::WriteAllText((Join-Path $crashStage 'junk.bin'), 'junk', [Text.Encoding]::UTF8)
  $crashSnapDir = Join-Path $bak '__shortcuts'
  New-Item -ItemType Directory -Force -Path $crashSnapDir | Out-Null
  Copy-Item -LiteralPath $deskLnk -Destination (Join-Path $crashSnapDir 'desktop.lnk') -Force
  Copy-Item -LiteralPath $menuLnk -Destination (Join-Path $crashSnapDir 'menu.lnk') -Force
  [IO.File]::WriteAllText((Join-Path $crashSnapDir 'desktop.state'), 'absent', (New-Object Text.UTF8Encoding($false)))
  [IO.File]::WriteAllText((Join-Path $crashSnapDir 'menu.state'), 'absent', (New-Object Text.UTF8Encoding($false)))
  $deskSnapHash = (Get-FileHash -LiteralPath $deskLnk -Algorithm SHA256).Hash
  $menuSnapHash = (Get-FileHash -LiteralPath $menuLnk -Algorithm SHA256).Hash
  Copy-Item -LiteralPath (Join-Path $service 'uninstall.exe') -Destination (Join-Path $bak '__uninstaller.exe') -Force
  Copy-Item -LiteralPath (Join-Path $service 'setup.exe') -Destination (Join-Path $bak '__setup.exe') -Force
  $uHash = (Get-FileHash -LiteralPath (Join-Path $service 'uninstall.exe') -Algorithm SHA256).Hash.ToLowerInvariant()
  $sHash = (Get-FileHash -LiteralPath (Join-Path $service 'setup.exe') -Algorithm SHA256).Hash.ToLowerInvariant()
  [IO.File]::WriteAllText((Join-Path $bak '__helper_marker.txt'), "existed`n$uHash`n", (New-Object Text.UTF8Encoding($false)))
  [IO.File]::WriteAllText((Join-Path $bak '__setup_marker.txt'), "existed`n$sHash`n", (New-Object Text.UTF8Encoding($false)))
  $crashReg = @(
    'present',
    "string`tDisplayName`t天工工作台",
    "string`tDisplayVersion`t$ver",
    "string`tInstallLocation`t$app2",
    "string`tUninstallString`t`"$(Join-Path $service 'uninstall.exe')`" --uninstall",
    "string`tModifyPath`t`"$(Join-Path $service 'setup.exe')`" --repair-ui `"$app2`""
  )
  [IO.File]::WriteAllLines((Join-Path $bak '__uninstall_registry.txt'), $crashReg, (New-Object Text.UTF8Encoding($false)))
  [IO.File]::WriteAllLines((Join-Path $service 'pending-install.txt'), @($rec, $bak, $crashStage), (New-Object Text.UTF8Encoding($false)))
  $code = Invoke-Exe $Setup @('--not-a-real-option')
  $noRec1 = ($code -eq 2) -and ([IO.File]::ReadAllText((Join-Path $rec 'old.txt')) -eq 'HALF-NEW') -and (Test-Path -LiteralPath (Join-Path $rec 'created.txt')) -and (Test-Path -LiteralPath $bak) -and (Test-Path -LiteralPath $crashStage) -and (Test-Path -LiteralPath (Join-Path $service 'pending-install.txt'))
  Check '未知参数返回 2 且不触发恢复副作用' $noRec1 "exit=$code"
  $code = Invoke-Exe $Setup @('--repair-ui', (Join-Path $work 'no_such_app'))
  $noRec2 = ($code -eq 2) -and ([IO.File]::ReadAllText((Join-Path $rec 'old.txt')) -eq 'HALF-NEW') -and (Test-Path -LiteralPath (Join-Path $rec 'created.txt')) -and (Test-Path -LiteralPath $bak) -and (Test-Path -LiteralPath $crashStage) -and (Test-Path -LiteralPath (Join-Path $service 'pending-install.txt'))
  Check '无效修复入口返回 2 且不触发恢复副作用' $noRec2 "exit=$code"
  $code = Invoke-Exe $Setup @('--silent-install', $badTargetFile)
  Check '真正安装动作先执行崩溃恢复（目标校验失败返回 1）' ($code -eq 1) "exit=$code"
  Check '崩溃恢复还原因安装被替换的文件' ([IO.File]::ReadAllText((Join-Path $rec 'old.txt')) -eq 'ORIGINAL-OLD')
  Check '崩溃恢复删除半安装新建的文件' (-not (Test-Path -LiteralPath (Join-Path $rec 'created.txt')))
  Check '崩溃恢复删除本次新建的空目录（含多级空子目录）' (-not (Test-Path -LiteralPath (Join-Path $rec 'created_sub')))
  Check '崩溃恢复清理暂存与备份目录' ((-not (Test-Path -LiteralPath $crashStage)) -and (-not (Test-Path -LiteralPath $bak)))
  Check '崩溃恢复完成后删除恢复日志并回收空 work 工作区' ((-not (Test-Path -LiteralPath (Join-Path $service 'pending-install.txt'))) -and (-not (Test-Path -LiteralPath $workRoot)))
  Check '崩溃恢复成功还原新格式备份（__files.sha256 校验通过、安装清单与快捷方式快照恢复）' ((Test-Path -LiteralPath (Join-Path $rec '.tiangong-manifest.tsv')) -and ([IO.File]::ReadAllText((Join-Path $rec '.tiangong-manifest.tsv'), [Text.Encoding]::UTF8) -eq 'ORIGINAL-MANIFEST') -and ((Get-FileHash -LiteralPath $deskLnk -Algorithm SHA256).Hash -eq $deskSnapHash) -and ((Get-FileHash -LiteralPath $menuLnk -Algorithm SHA256).Hash -eq $menuSnapHash) -and (-not (Test-Path -LiteralPath ($deskLnk + '.tiangong-backup'))) -and (-not (Test-Path -LiteralPath ($menuLnk + '.tiangong-backup')))) "manifest=$([IO.File]::ReadAllText((Join-Path $rec '.tiangong-manifest.tsv'), [Text.Encoding]::UTF8))"
  Check '崩溃恢复不影响正常安装的程序与清单' ((Test-Path -LiteralPath $appExe2) -and (Test-Path -LiteralPath (Join-Path $app2 '.tiangong-manifest.tsv')))

  # ---------- 4b. 恢复失败保留现场：辅助文件备份哈希被篡改时回滚失败，日志/备份保留且卸载被拒绝 ----------
  $rec2 = Join-Path $work 'recover_fail_app'
  $bak2 = Join-Path $workRoot ('backup-' + [guid]::NewGuid().ToString('N'))
  $stage2 = Join-Path $workRoot ('stage-' + [guid]::NewGuid().ToString('N'))
  New-Item -ItemType Directory -Force -Path $rec2, $bak2, $stage2 | Out-Null
  [IO.File]::WriteAllText((Join-Path $rec2 'old2.txt'), 'HALF-NEW-2', [Text.Encoding]::UTF8)
  [IO.File]::WriteAllText((Join-Path $rec2 'created2.txt'), 'SHOULD-BE-REMOVED-2', [Text.Encoding]::UTF8)
  [IO.File]::WriteAllText((Join-Path $bak2 'old2.txt'), 'ORIGINAL-OLD-2', [Text.Encoding]::UTF8)
  [IO.File]::WriteAllText((Join-Path $bak2 '__created.txt'), "created2.txt`n", [Text.Encoding]::UTF8)
  [IO.File]::WriteAllText((Join-Path $stage2 'junk.bin'), 'junk', [Text.Encoding]::UTF8)
  Copy-Item -LiteralPath (Join-Path $service 'uninstall.exe') -Destination (Join-Path $bak2 '__uninstaller.exe') -Force
  Copy-Item -LiteralPath (Join-Path $service 'setup.exe') -Destination (Join-Path $bak2 '__setup.exe') -Force
  $badHash = '0' * 64
  [IO.File]::WriteAllText((Join-Path $bak2 '__helper_marker.txt'), "existed`n$badHash`n", (New-Object Text.UTF8Encoding($false)))
  [IO.File]::WriteAllText((Join-Path $bak2 '__setup_marker.txt'), "existed`n$sHash`n", (New-Object Text.UTF8Encoding($false)))
  $curReg = Get-ItemProperty -LiteralPath "$testReg\Uninstall" -ErrorAction SilentlyContinue
  $snapLines = New-Object System.Collections.Generic.List[string]
  $snapLines.Add('present')
  if ($curReg) {
    foreach ($prop in $curReg.PSObject.Properties) {
      if ($prop.Name -like 'PS*') { continue }
      $val = ([string]$prop.Value) -replace "`t", ' ' -replace "`r", ' ' -replace "`n", ' '
      $snapLines.Add("string`t$($prop.Name)`t$val")
    }
  }
  [IO.File]::WriteAllLines((Join-Path $bak2 '__uninstall_registry.txt'), $snapLines.ToArray(), (New-Object Text.UTF8Encoding($false)))
  [IO.File]::WriteAllLines((Join-Path $service 'pending-install.txt'), @($rec2, $bak2, $stage2), (New-Object Text.UTF8Encoding($false)))
  $code = Invoke-Exe $Setup @('--silent-install', $badTargetFile)
  $keptOk = ($code -eq 1) -and ([IO.File]::ReadAllText((Join-Path $rec2 'old2.txt')) -eq 'ORIGINAL-OLD-2') -and (-not (Test-Path -LiteralPath (Join-Path $rec2 'created2.txt'))) -and (Test-Path -LiteralPath (Join-Path $service 'pending-install.txt')) -and (Test-Path -LiteralPath $bak2) -and (Test-Path -LiteralPath $workRoot) -and (-not (Test-Path -LiteralPath $stage2))
  Check '恢复失败保留现场：备份哈希校验失败时不删除恢复日志与备份，下次启动仍可重试' $keptOk "exit=$code journal=$(Test-Path -LiteralPath (Join-Path $service 'pending-install.txt')) bak=$(Test-Path -LiteralPath $bak2)"
  $journalSnap = [IO.File]::ReadAllText((Join-Path $service 'pending-install.txt'), [Text.Encoding]::UTF8)
  $codeRetry = Invoke-Exe $Setup @('--silent-install', $badTargetFile)
  $retryKept = ($codeRetry -eq 1) -and ([IO.File]::ReadAllText((Join-Path $service 'pending-install.txt'), [Text.Encoding]::UTF8) -eq $journalSnap) -and (Test-Path -LiteralPath $bak2)
  Check '恢复失败后再次安装被拒绝且不覆盖原恢复日志与备份' $retryKept "exit=$codeRetry"
  $uninstGuard = Invoke-ExeCapture (Join-Path $service 'uninstall.exe') @('--silent-uninstall', $app2)
  Check '存在未完成恢复日志时卸载被拒绝并提示先重新运行安装程序完成恢复' ($uninstGuard.Code -eq 1 -and $uninstGuard.Out.Contains('回滚日志') -and (Test-Path -LiteralPath $appExe2) -and (Test-Path -LiteralPath (Join-Path $service 'pending-install.txt'))) "exit=$($uninstGuard.Code) out=$($uninstGuard.Out)"
  Remove-Item -LiteralPath (Join-Path $service 'pending-install.txt') -Force -ErrorAction SilentlyContinue
  Remove-Item -LiteralPath $bak2, $rec2, $workRoot -Recurse -Force -ErrorAction SilentlyContinue

  # ---------- 4c. 普通载荷备份哈希校验：__files.sha256 与备份内容不符时拒绝用损坏备份覆盖当前文件 ----------
  $rec3 = Join-Path $work 'recover_payload_hash_app'
  $bak3 = Join-Path $workRoot ('backup-' + [guid]::NewGuid().ToString('N'))
  $stage3 = Join-Path $workRoot ('stage-' + [guid]::NewGuid().ToString('N'))
  New-Item -ItemType Directory -Force -Path $rec3, $bak3, $stage3 | Out-Null
  [IO.File]::WriteAllText((Join-Path $rec3 'payload.txt'), 'CURRENT-GOOD', [Text.Encoding]::UTF8)
  [IO.File]::WriteAllText((Join-Path $bak3 'payload.txt'), 'CORRUPTED-HALF', [Text.Encoding]::UTF8)
  [IO.File]::WriteAllText((Join-Path $bak3 '__files.sha256'), ("payload.txt`t" + ('0' * 64) + "`n"), (New-Object Text.UTF8Encoding($false)))
  [IO.File]::WriteAllText((Join-Path $bak3 '__uninstall_registry.txt'), "present`n", (New-Object Text.UTF8Encoding($false)))
  [IO.File]::WriteAllLines((Join-Path $service 'pending-install.txt'), @($rec3, $bak3, $stage3), (New-Object Text.UTF8Encoding($false)))
  $code3 = Invoke-Exe $Setup @('--silent-install', $badTargetFile)
  $payloadGuardOk = ($code3 -eq 1) -and ([IO.File]::ReadAllText((Join-Path $rec3 'payload.txt'), [Text.Encoding]::UTF8) -eq 'CURRENT-GOOD') -and (Test-Path -LiteralPath (Join-Path $service 'pending-install.txt')) -and (Test-Path -LiteralPath $bak3)
  Check '普通载荷备份完整性：__files.sha256 不匹配时拒绝覆盖当前文件并保留日志/备份' $payloadGuardOk "exit=$code3 cur=$([IO.File]::ReadAllText((Join-Path $rec3 'payload.txt'), [Text.Encoding]::UTF8))"
  Remove-Item -LiteralPath (Join-Path $service 'pending-install.txt') -Force -ErrorAction SilentlyContinue
  Remove-Item -LiteralPath $bak3, $rec3, $workRoot -Recurse -Force -ErrorAction SilentlyContinue

  # ---------- 4d. 损坏/截断的恢复日志不再被静默删除：保留现场并拒绝继续安装 ----------
  New-Item -ItemType Directory -Force -Path $service | Out-Null
  $corruptJournal = Join-Path $service 'pending-install.txt'
  [IO.File]::WriteAllText($corruptJournal, "truncated-journal`n", (New-Object Text.UTF8Encoding($false)))
  $code4 = Invoke-Exe $Setup @('--silent-install', $badTargetFile)
  $corruptKept = ($code4 -eq 1) -and (Test-Path -LiteralPath $corruptJournal) -and ([IO.File]::ReadAllText($corruptJournal, [Text.Encoding]::UTF8) -eq "truncated-journal`n") -and (-not (Test-Path -LiteralPath $workRoot))
  Check '损坏的恢复日志保留现场并拒绝继续安装（不再静默删除，且不遗留新建 work 工作区）' $corruptKept "exit=$code4 kept=$(Test-Path -LiteralPath $corruptJournal) work=$(Test-Path -LiteralPath $workRoot)"
  Remove-Item -LiteralPath $corruptJournal -Force -ErrorAction SilentlyContinue
  Remove-Item -LiteralPath $workRoot -Recurse -Force -ErrorAction SilentlyContinue

  # ---------- 4e. work 下备份路径缺失或损坏：fail-closed 保留日志与现场 ----------
  $missRec = Join-Path $work 'recover_missing_backup_app'
  New-Item -ItemType Directory -Force -Path $missRec | Out-Null
  [IO.File]::WriteAllText((Join-Path $missRec 'keep.txt'), 'KEEP-MISSING', [Text.Encoding]::UTF8)
  $missingBak = Join-Path $workRoot ('backup-' + [guid]::NewGuid().ToString('N'))
  [IO.File]::WriteAllLines((Join-Path $service 'pending-install.txt'), @($missRec, $missingBak, ''), (New-Object Text.UTF8Encoding($false)))
  $code5 = Invoke-Exe $Setup @('--silent-install', $badTargetFile)
  $missingFailClosed = ($code5 -eq 1) -and (Test-Path -LiteralPath (Join-Path $service 'pending-install.txt')) -and (Test-Path -LiteralPath (Join-Path $missRec 'keep.txt'))
  Check 'work 下备份目录缺失时恢复 fail-closed：保留恢复日志与现场并拒绝继续安装' $missingFailClosed "exit=$code5 journal=$(Test-Path -LiteralPath (Join-Path $service 'pending-install.txt'))"
  Remove-Item -LiteralPath (Join-Path $service 'pending-install.txt') -Force -ErrorAction SilentlyContinue
  Remove-Item -LiteralPath $workRoot -Recurse -Force -ErrorAction SilentlyContinue

  New-Item -ItemType Directory -Force -Path $workRoot | Out-Null
  $fileBak = Join-Path $workRoot ('backup-' + [guid]::NewGuid().ToString('N'))
  [IO.File]::WriteAllText($fileBak, 'NOT-A-DIRECTORY', [Text.Encoding]::UTF8)
  [IO.File]::WriteAllLines((Join-Path $service 'pending-install.txt'), @($missRec, $fileBak, ''), (New-Object Text.UTF8Encoding($false)))
  $code6 = Invoke-Exe $Setup @('--silent-install', $badTargetFile)
  $fileFailClosed = ($code6 -eq 1) -and (Test-Path -LiteralPath (Join-Path $service 'pending-install.txt')) -and (Test-Path -LiteralPath $fileBak)
  Check 'work 下备份路径被替换为普通文件时恢复 fail-closed：保留日志与现场' $fileFailClosed "exit=$code6 journal=$(Test-Path -LiteralPath (Join-Path $service 'pending-install.txt'))"
  Remove-Item -LiteralPath (Join-Path $service 'pending-install.txt') -Force -ErrorAction SilentlyContinue
  Remove-Item -LiteralPath $fileBak, $missRec, $workRoot -Recurse -Force -ErrorAction SilentlyContinue

  # ---------- 4f. 回滚记录损坏 / 新装根目录回滚后非空：计失败并保留日志与备份，不再静默跳过 ----------
  $badListRec = Join-Path $work 'recover_badlist_app'
  $badListBak = Join-Path $workRoot ('backup-' + [guid]::NewGuid().ToString('N'))
  $badListStage = Join-Path $workRoot ('stage-' + [guid]::NewGuid().ToString('N'))
  New-Item -ItemType Directory -Force -Path $badListRec, $badListBak, $badListStage | Out-Null
  [IO.File]::WriteAllText((Join-Path $badListBak '__created.txt'), "..\evil.txt`n", (New-Object Text.UTF8Encoding($false)))
  [IO.File]::WriteAllText((Join-Path $badListBak '__uninstall_registry.txt'), "present`n", (New-Object Text.UTF8Encoding($false)))
  [IO.File]::WriteAllLines((Join-Path $service 'pending-install.txt'), @($badListRec, $badListBak, $badListStage), (New-Object Text.UTF8Encoding($false)))
  $code7 = Invoke-Exe $Setup @('--silent-install', $badTargetFile)
  $badListKept = ($code7 -eq 1) -and (Test-Path -LiteralPath (Join-Path $service 'pending-install.txt')) -and (Test-Path -LiteralPath $badListBak)
  Check '回滚清单含非法新建文件路径时计失败并保留恢复日志/备份（不再静默跳过）' $badListKept "exit=$code7 journal=$(Test-Path -LiteralPath (Join-Path $service 'pending-install.txt'))"
  Remove-Item -LiteralPath (Join-Path $service 'pending-install.txt') -Force -ErrorAction SilentlyContinue
  Remove-Item -LiteralPath $badListBak, $badListRec, $badListStage, $workRoot -Recurse -Force -ErrorAction SilentlyContinue

  $rootRec = Join-Path $work 'recover_nonempty_root_app'
  $rootBak = Join-Path $workRoot ('backup-' + [guid]::NewGuid().ToString('N'))
  $rootStage = Join-Path $workRoot ('stage-' + [guid]::NewGuid().ToString('N'))
  New-Item -ItemType Directory -Force -Path $rootRec, $rootBak, $rootStage | Out-Null
  [IO.File]::WriteAllText((Join-Path $rootRec 'untracked-leftover.txt'), 'LEFTOVER', [Text.Encoding]::UTF8)
  [IO.File]::WriteAllText((Join-Path $rootBak '__created_root.txt'), '1', (New-Object Text.UTF8Encoding($false)))
  [IO.File]::WriteAllText((Join-Path $rootBak '__uninstall_registry.txt'), "present`n", (New-Object Text.UTF8Encoding($false)))
  [IO.File]::WriteAllLines((Join-Path $service 'pending-install.txt'), @($rootRec, $rootBak, $rootStage), (New-Object Text.UTF8Encoding($false)))
  $code8 = Invoke-Exe $Setup @('--silent-install', $badTargetFile)
  $rootNonEmptyKept = ($code8 -eq 1) -and (Test-Path -LiteralPath (Join-Path $service 'pending-install.txt')) -and (Test-Path -LiteralPath $rootBak) -and (Test-Path -LiteralPath (Join-Path $rootRec 'untracked-leftover.txt'))
  Check '新建安装根目录回滚后仍非空时计失败并保留现场（不再静默跳过）' $rootNonEmptyKept "exit=$code8 journal=$(Test-Path -LiteralPath (Join-Path $service 'pending-install.txt'))"
  Remove-Item -LiteralPath (Join-Path $service 'pending-install.txt') -Force -ErrorAction SilentlyContinue
  Remove-Item -LiteralPath $rootBak, $rootRec, $rootStage, $workRoot -Recurse -Force -ErrorAction SilentlyContinue

  # ---------- 4g. 严格清单与回滚元数据校验：截断/非法清单、缺少哈希的辅助标记、非法注册表快照都应 fail-closed ----------
  $strictApp = Join-Path $work 'strict_manifest_app'
  New-Item -ItemType Directory -Force -Path $strictApp | Out-Null
  Copy-Item -LiteralPath $appExe2 -Destination (Join-Path $strictApp '天工工作台.exe') -Force
  Copy-Item -LiteralPath (Join-Path $app2 '.tiangong-manifest.tsv') -Destination (Join-Path $strictApp '.tiangong-manifest.tsv') -Force
  [IO.File]::AppendAllText((Join-Path $strictApp '.tiangong-manifest.tsv'), "broken-manifest-line`n", (New-Object Text.UTF8Encoding($false)))
  $codeStrict = Invoke-Exe (Join-Path $service 'uninstall.exe') @('--silent-uninstall', $strictApp)
  Check '非法安装清单：卸载拒绝且不删除任何文件（不再静默跳过坏行）' ($codeStrict -ne 0 -and (Test-Path -LiteralPath (Join-Path $strictApp '天工工作台.exe')) -and (Test-Path -LiteralPath (Join-Path $strictApp '.tiangong-manifest.tsv'))) "exit=$codeStrict"
  Remove-Item -LiteralPath $strictApp -Recurse -Force -ErrorAction SilentlyContinue

  function Get-TestRegistrySnapshotLines {
    $lines = New-Object System.Collections.Generic.List[string]
    $lines.Add('present')
    $cur = Get-ItemProperty -LiteralPath "$testReg\Uninstall" -ErrorAction SilentlyContinue
    if ($cur) {
      foreach ($prop in $cur.PSObject.Properties) {
        if ($prop.Name -like 'PS*') { continue }
        $val = ([string]$prop.Value) -replace "`t", ' ' -replace "`r", ' ' -replace "`n", ' '
        $lines.Add("string`t$($prop.Name)`t$val")
      }
    }
    return $lines.ToArray()
  }

  $auxRec = Join-Path $work 'recover_aux_nohash_app'
  $auxBak = Join-Path $workRoot ('backup-' + [guid]::NewGuid().ToString('N'))
  $auxStage = Join-Path $workRoot ('stage-' + [guid]::NewGuid().ToString('N'))
  New-Item -ItemType Directory -Force -Path $auxRec, $auxBak, $auxStage | Out-Null
  [IO.File]::WriteAllText((Join-Path $auxRec 'keep.txt'), 'KEEP-AUX', [Text.Encoding]::UTF8)
  Copy-Item -LiteralPath (Join-Path $service 'uninstall.exe') -Destination (Join-Path $auxBak '__uninstaller.exe') -Force
  [IO.File]::WriteAllText((Join-Path $auxBak '__helper_marker.txt'), "existed`n", (New-Object Text.UTF8Encoding($false)))
  [IO.File]::WriteAllLines((Join-Path $auxBak '__uninstall_registry.txt'), (Get-TestRegistrySnapshotLines), (New-Object Text.UTF8Encoding($false)))
  [IO.File]::WriteAllLines((Join-Path $service 'pending-install.txt'), @($auxRec, $auxBak, $auxStage), (New-Object Text.UTF8Encoding($false)))
  $codeAux = Invoke-Exe $Setup @('--silent-install', $badTargetFile)
  $auxKept = ($codeAux -eq 1) -and (Test-Path -LiteralPath (Join-Path $service 'pending-install.txt')) -and (Test-Path -LiteralPath $auxBak) -and (Test-Path -LiteralPath (Join-Path $auxRec 'keep.txt'))
  Check '辅助文件回滚标记缺少 SHA256 哈希时拒绝恢复并保留日志/备份' $auxKept "exit=$codeAux"
  Remove-Item -LiteralPath (Join-Path $service 'pending-install.txt') -Force -ErrorAction SilentlyContinue
  Remove-Item -LiteralPath $auxBak, $auxRec, $auxStage, $workRoot -Recurse -Force -ErrorAction SilentlyContinue

  $badRegRec = Join-Path $work 'recover_badreg_app'
  $badRegBak = Join-Path $workRoot ('backup-' + [guid]::NewGuid().ToString('N'))
  $badRegStage = Join-Path $workRoot ('stage-' + [guid]::NewGuid().ToString('N'))
  New-Item -ItemType Directory -Force -Path $badRegRec, $badRegBak, $badRegStage | Out-Null
  New-Item -Path "$testReg\Uninstall" -Force | Out-Null
  Set-ItemProperty -LiteralPath "$testReg\Uninstall" -Name 'ReviewSentinel' -Value 'KEEP-ME'
  [IO.File]::WriteAllText((Join-Path $badRegRec 'keep.txt'), 'KEEP-REG', [Text.Encoding]::UTF8)
  [IO.File]::WriteAllText((Join-Path $badRegBak '__uninstall_registry.txt'), "present`nbroken-registry-line`n", (New-Object Text.UTF8Encoding($false)))
  [IO.File]::WriteAllLines((Join-Path $service 'pending-install.txt'), @($badRegRec, $badRegBak, $badRegStage), (New-Object Text.UTF8Encoding($false)))
  $codeBadReg = Invoke-Exe $Setup @('--silent-install', $badTargetFile)
  $regAfterBad = Get-ItemProperty -LiteralPath "$testReg\Uninstall" -ErrorAction SilentlyContinue
  $badRegKept = ($codeBadReg -eq 1) -and (Test-Path -LiteralPath (Join-Path $service 'pending-install.txt')) -and (Test-Path -LiteralPath $badRegBak) -and (Test-Path -LiteralPath (Join-Path $badRegRec 'keep.txt')) -and $regAfterBad -and ($regAfterBad.ReviewSentinel -eq 'KEEP-ME')
  Check '注册表回滚快照含非法行时先校验后改动：恢复失败、保留现场且现有卸载项不被先删除' $badRegKept "exit=$codeBadReg sentinel=$($regAfterBad.ReviewSentinel)"
  Remove-Item -LiteralPath (Join-Path $service 'pending-install.txt') -Force -ErrorAction SilentlyContinue
  Remove-Item -LiteralPath $badRegBak, $badRegRec, $badRegStage, $workRoot -Recurse -Force -ErrorAction SilentlyContinue
  Remove-Item function:Get-TestRegistrySnapshotLines -ErrorAction SilentlyContinue

  # ---------- 4i. 升级在载荷阶段失败：必须保留安装前已存在的桌面快捷方式（快照前移） ----------
  $deskSaveForFail = Join-Path $work 'desk_before_shortcut_fail.lnk'
  Copy-Item -LiteralPath $deskLnk -Destination $deskSaveForFail -Force
  $codeMakeLnk = Invoke-Exe $Setup @('--test-create-shortcut', $deskLnk, $appExe2)
  $lockOfficial = Join-Path $app2 '使用说明.md'
  $lockStream = $null
  try {
    $lockStream = [IO.File]::Open($lockOfficial, [IO.FileMode]::Open, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
    $codeShortcutFail = Invoke-Exe $Setup @('--silent-install', $app2, '--no-desktop')
  } finally {
    if ($lockStream) { $lockStream.Dispose() }
  }
  $scFailTargetFile = Join-Path $work 'shortcut_target_after_fail.txt'
  $null = Invoke-Exe $Setup @('--test-shortcut-target', $deskLnk, $scFailTargetFile)
  $scFailTarget = if (Test-Path -LiteralPath $scFailTargetFile) { [IO.File]::ReadAllText($scFailTargetFile, [Text.Encoding]::UTF8).Trim() } else { '' }
  $shortcutKept = ($codeMakeLnk -eq 0) -and ($codeShortcutFail -ne 0) -and (Test-Path -LiteralPath $deskLnk) -and ($scFailTarget -ieq $appExe2) -and (-not (Test-Path -LiteralPath (Join-Path $service 'pending-install.txt')))
  Check '升级在载荷写入阶段失败时保留安装前已有的桌面快捷方式（不再误删）' $shortcutKept "exit=$codeShortcutFail target=$scFailTarget"
  Copy-Item -LiteralPath $deskSaveForFail -Destination $deskLnk -Force
  Remove-Item -LiteralPath $deskSaveForFail, $scFailTargetFile -Force -ErrorAction SilentlyContinue

  # ---------- 4j. 卸载重解析点预检：脚本子目录被替换为 junction 时拒绝卸载且外部文件与安装目录保持原样 ----------
  $rpUninstApp = Join-Path $work 'uninstall_junction_app'
  Set-ItemProperty -LiteralPath "$testReg\Uninstall" -Name InstallLocation -Value $rpUninstApp
  $codeRpInstall = Invoke-Exe $Setup @('--silent-install', $rpUninstApp, '--no-desktop')
  $rpWeb = Join-Path $rpUninstApp '脚本库\网页'
  $rpOutside = Join-Path $work 'uninstall_junction_outside'
  $rpUninstOk = $false
  $rpUninstDetail = "install=$codeRpInstall"
  if ($codeRpInstall -eq 0 -and (Test-Path -LiteralPath $rpWeb)) {
    Move-Item -LiteralPath $rpWeb -Destination $rpOutside
    $rpOutsideBefore = @(Get-ChildItem -LiteralPath $rpOutside -File | Sort-Object Name)
    $rpOutsideCount = $rpOutsideBefore.Count
    $rpOutsideFile = $rpOutsideBefore | Select-Object -First 1
    $rpOutsideHashBefore = if ($rpOutsideFile) { (Get-FileHash -LiteralPath $rpOutsideFile.FullName -Algorithm SHA256).Hash } else { '' }
    & cmd.exe /c mklink /J "$rpWeb" "$rpOutside" | Out-Null
    try {
      $codeRpUninst = Invoke-Exe (Join-Path $service 'uninstall.exe') @('--silent-uninstall', $rpUninstApp)
      $rpOutsideAfter = @(Get-ChildItem -LiteralPath $rpOutside -File | Sort-Object Name)
      $rpOutsideHashAfter = if ($rpOutsideFile -and (Test-Path -LiteralPath $rpOutsideFile.FullName)) { (Get-FileHash -LiteralPath $rpOutsideFile.FullName -Algorithm SHA256).Hash } else { '' }
      $rpUninstOk = ($rpOutsideCount -gt 0) -and ($codeRpUninst -ne 0) -and ($rpOutsideAfter.Count -eq $rpOutsideCount) -and ($rpOutsideHashBefore -eq $rpOutsideHashAfter) -and (Test-Path -LiteralPath (Join-Path $rpUninstApp '天工工作台.exe')) -and (Test-Path -LiteralPath (Join-Path $rpUninstApp '.tiangong-manifest.tsv'))
      $rpUninstDetail = "exit=$codeRpUninst before=$rpOutsideCount after=$($rpOutsideAfter.Count)"
    } finally {
      & cmd.exe /c rmdir "$rpWeb" | Out-Null
    }
  }
  Check '卸载前整树重解析点预检：脚本子目录为 junction 时拒绝卸载，外部文件与安装目录均未被改动' $rpUninstOk $rpUninstDetail
  Set-ItemProperty -LiteralPath "$testReg\Uninstall" -Name InstallLocation -Value $app2
  $null = Invoke-Exe $Setup @('--test-create-shortcut', $menuLnk, $appExe2)
  Remove-Item -LiteralPath ($menuLnk + '.tiangong-backup') -Force -ErrorAction SilentlyContinue
  Remove-Item -LiteralPath $rpUninstApp, $rpOutside -Recurse -Force -ErrorAction SilentlyContinue

  # ---------- 5. 卸载（当前安装为换目录后的 app2）：只删清单内未改动文件，保留用户脚本，自清理助手/日志 ----------
  $code = Invoke-Exe (Join-Path $service 'uninstall.exe') @('--silent-uninstall', $app2)
  Check '静默卸载返回 0' ($code -eq 0) "exit=$code"
  Check '卸载移除程序与清单' (-not (Test-Path -LiteralPath $appExe2) -and -not (Test-Path -LiteralPath (Join-Path $app2 '.tiangong-manifest.tsv')))
  Check '卸载保留用户自定义脚本' (Test-Path -LiteralPath $custom)
  Check '卸载移除沙盒开始菜单快捷方式并恢复用户原桌面快捷方式' ((-not (Test-Path -LiteralPath $menuLnk)) -and (Test-Path -LiteralPath $deskLnk) -and ((Get-FileHash -LiteralPath $deskLnk -Algorithm SHA256).Hash -eq $originalUserLnkHash))
  Check '卸载移除注册表卸载项' (-not (Test-Path -LiteralPath "$testReg\Uninstall"))
  Start-Sleep -Seconds 6
  $serviceLeft = Test-Path -LiteralPath $service
  $logsLeft = Test-Path -LiteralPath (Join-Path $sandbox 'logs')
  $appLogLeft = Test-Path -LiteralPath $appLog
  Check '卸载后延迟自清理服务目录（助手、修复入口、日志）' ((-not $serviceLeft) -and (-not $logsLeft) -and (-not $appLogLeft)) "service=$serviceLeft logs=$logsLeft appLog=$appLogLeft"

  # ---------- 6. 全用户安装/卸载正向流程（管理员；沙盒 HKLM 测试键） ----------
  if ($isAdmin) {
    $au = Join-Path $work '全用户 100% & 应用'
    $code = Invoke-Exe $Setup @('--silent-install', $au, '--no-desktop', '--all-users')
    Check '管理员全用户静默安装返回 0' ($code -eq 0) "exit=$code"
    $regAll = Get-ItemProperty -LiteralPath "$testRegHklm\Uninstall" -ErrorAction SilentlyContinue
    Check '全用户安装写入 HKLM 卸载项与程序文件' ($regAll -and $regAll.DisplayVersion -eq $ver -and (Test-Path -LiteralPath (Join-Path $au '天工工作台.exe')) -and (Test-Path -LiteralPath (Join-Path $service 'uninstall.exe'))) "ver=$($regAll.DisplayVersion)"
    # 服务目录 ACL：保护继承，仅 Administrators/SYSTEM 全控，BUILTIN\Users 仅 ReadAndExecute 无任何写/删权限
    $acl = Get-Acl -LiteralPath $service
    $usersRule = $null
    foreach ($r in $acl.Access) {
      try { $sid = $r.IdentityReference.Translate([Security.Principal.SecurityIdentifier]).Value } catch { continue }
      if ($sid -eq 'S-1-5-32-545' -and $r.AccessControlType -eq 'Allow') { $usersRule = $r; break }
    }
    $userRights = if ($usersRule) { [int]$usersRule.FileSystemRights } else { -1 }
    $aclOk = ($acl.AreAccessRulesProtected -eq $true) -and $usersRule -and (($userRights -band 0x200A9) -eq 0x200A9) -and (($userRights -band 0xD0156) -eq 0)
    Check '全用户服务目录 ACL：Users 只读执行、无写权限、继承已保护' $aclOk "protected=$($acl.AreAccessRulesProtected) rights=$userRights"
    $code = Invoke-Exe (Join-Path $service 'uninstall.exe') @('--silent-uninstall', $au)
    Check '全用户静默卸载返回 0' ($code -eq 0) "exit=$code"
    Check '全用户卸载清理 HKLM 项与程序文件' ((-not (Test-Path -LiteralPath "$testRegHklm\Uninstall")) -and (-not (Test-Path -LiteralPath (Join-Path $au '天工工作台.exe'))))
    Start-Sleep -Seconds 6
    Check '全用户卸载后服务目录已清理' (-not (Test-Path -LiteralPath $service))
  } else {
    Write-Host '[SKIP] 当前进程非管理员，跳过全用户正向用例'
  }

  # ---------- 7. 非管理员执行 --all-users 应被拒绝且不落盘 ----------
  # 在管理员环境通过 DEV_TOOLS 专用开关模拟非管理员，保证 CI 不再跳过该用例；生产构建不包含该开关。
  $na = Join-Path $work 'nonadmin_app'
  $env:TIANGONG_TEST_FORCE_NONADMIN = '1'
  try { $code = Invoke-Exe $Setup @('--silent-install', $na, '--no-desktop', '--all-users') }
  finally { Remove-Item Env:TIANGONG_TEST_FORCE_NONADMIN -ErrorAction SilentlyContinue }
  Check '非管理员使用 --all-users 被拒绝（非 0 退出）' ($code -ne 0) "exit=$code"
  Check '被拒绝的全用户安装不创建安装目录' (-not (Test-Path -LiteralPath $na))

  # ---------- 8. 命令行参数边界：未知参数 / 缺少目录 / 互斥 / 依赖参数 ----------
  $code = Invoke-Exe $Setup @('--definitely-unknown')
  Check '未知参数返回参数错误（退出码 2）' ($code -eq 2) "exit=$code"
  $code = Invoke-Exe $Setup @('--silent-install')
  Check '--silent-install 缺少目录返回退出码 2' ($code -eq 2) "exit=$code"
  $code = Invoke-Exe $Setup @('--no-desktop')
  Check '--no-desktop 未配合 --silent-install 返回退出码 2' ($code -eq 2) "exit=$code"
  $code = Invoke-Exe $Setup @('--repair-ui', (Join-Path $work 'x'), '--silent-install', (Join-Path $work 'y'))
  Check '--repair-ui 与 --silent-install 互斥返回退出码 2' ($code -eq 2) "exit=$code"
  $codeAdm = Invoke-Exe $Setup @('--test-admin-member', 'S-1-5-32-544')
  $codeUsr = Invoke-Exe $Setup @('--test-admin-member', 'S-1-5-32-545')
  Check '管理员所有者可信判定：Administrators 组 SID 接受、Users 组 SID 拒绝' ($codeAdm -eq 0 -and $codeUsr -eq 1) "admins=$codeAdm users=$codeUsr"
  $ownerProbe = Join-Path $work 'owner_probe_dir'
  New-Item -ItemType Directory -Force -Path $ownerProbe | Out-Null
  [IO.File]::WriteAllText((Join-Path $ownerProbe 'probe.txt'), 'probe', (New-Object Text.UTF8Encoding($false)))
  $codeOwner = Invoke-Exe $Setup @('--test-service-owner', $ownerProbe)
  $expectOwner = if ($isAdmin) { 0 } else { 1 }
  Check '服务目录树所有者校验：当前账户自有目录在管理员/非管理员环境下判定符合预期' ($codeOwner -eq $expectOwner) "exit=$codeOwner expect=$expectOwner"
  $ownerLink = Join-Path $work 'owner_probe_junction'
  & cmd.exe /c mklink /J "$ownerLink" "$ownerProbe" | Out-Null
  try {
    $codeOwnerLink = Invoke-Exe $Setup @('--test-service-owner', $ownerLink)
    Check '服务目录树所有者校验：树内出现 junction 时拒绝' ($codeOwnerLink -eq 1) "exit=$codeOwnerLink"
  } finally { & cmd.exe /c rmdir "$ownerLink" | Out-Null }
  Remove-Item -LiteralPath $ownerProbe -Recurse -Force -ErrorAction SilentlyContinue

  # ---------- 9. 重解析点防护：安装根目录或已有脚本子目录为 junction 时在写入前拒绝 ----------
  $rpReal = Join-Path $work 'junction_real'
  $rpLink = Join-Path $work 'junction_link'
  New-Item -ItemType Directory -Force -Path $rpReal | Out-Null
  New-Item -ItemType Junction -Path $rpLink -Target $rpReal | Out-Null
  try {
    $code9 = Invoke-Exe $Setup @('--silent-install', $rpLink, '--no-desktop')
    Check '安装根目录为 junction 时在写入前拒绝且不触碰真实目录' ($code9 -ne 0 -and @(Get-ChildItem -LiteralPath $rpReal -Force).Count -eq 0 -and -not (Test-Path -LiteralPath (Join-Path $rpReal '.tiangong-manifest.tsv'))) "exit=$code9"
  } finally { & cmd.exe /c rmdir "$rpLink" | Out-Null }

  $rpApp = Join-Path $work 'reparse_child_app'
  $code10 = Invoke-Exe $Setup @('--silent-install', $rpApp, '--no-desktop')
  $rpWebLink = Join-Path $rpApp '脚本库\网页'
  $rpOutside = Join-Path $work 'reparse_outside'
  if ($code10 -eq 0 -and (Test-Path -LiteralPath $rpWebLink)) {
    Move-Item -LiteralPath $rpWebLink -Destination $rpOutside
    New-Item -ItemType Junction -Path $rpWebLink -Target $rpOutside | Out-Null
    $rpExeHashBefore = (Get-FileHash -LiteralPath (Join-Path $rpApp '天工工作台.exe') -Algorithm SHA256).Hash
    $rpOutFile = Get-ChildItem -LiteralPath $rpOutside -Filter '*.Q' -File | Sort-Object Name | Select-Object -First 1
    $rpOutHashBefore = (Get-FileHash -LiteralPath $rpOutFile.FullName -Algorithm SHA256).Hash
    try {
      $code11 = Invoke-Exe $Setup @('--silent-install', $rpApp, '--no-desktop')
      $rpExeHashAfter = (Get-FileHash -LiteralPath (Join-Path $rpApp '天工工作台.exe') -Algorithm SHA256).Hash
      $rpOutHashAfter = (Get-FileHash -LiteralPath $rpOutFile.FullName -Algorithm SHA256).Hash
      Check '升级目标脚本子目录为 junction 时写前预检拒绝，程序与外部目录均未被改动' ($code11 -ne 0 -and $rpExeHashBefore -eq $rpExeHashAfter -and $rpOutHashBefore -eq $rpOutHashAfter -and -not (Test-Path -LiteralPath (Join-Path $service 'pending-install.txt'))) "upgrade=$code11"
    } finally { & cmd.exe /c rmdir "$rpWebLink" | Out-Null }
  } else {
    Check '升级目标脚本子目录为 junction 时写前预检拒绝，程序与外部目录均未被改动' $false "prep=$code10"
  }
}
finally {
  Remove-Item Env:TIANGONG_TEST_ROOT -ErrorAction SilentlyContinue
  Remove-Item Env:TIANGONG_TEST_FAULT -ErrorAction SilentlyContinue
  Remove-Item Env:TIANGONG_TEST_FORCE_NONADMIN -ErrorAction SilentlyContinue
  try { if (Test-Path -LiteralPath $testReg) { Remove-Item -LiteralPath $testReg -Recurse -Force } } catch { }
  try { if (Test-Path -LiteralPath $testRegHklm) { Remove-Item -LiteralPath $testRegHklm -Recurse -Force } } catch { }
  if ($script:failCount -gt 0 -or $KeepWork) {
    Write-Host ("工作目录保留: {0}" -f $work)
  } else {
    Start-Sleep -Milliseconds 500
    try { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue } catch { }
  }
}

Write-Host ("E2E 结果: PASS {0} / FAIL {1}" -f $script:passCount, $script:failCount)
# 文档基线固定按非管理员环境的实测项数计；管理员环境额外执行 6 项全用户正向检查，但不计入文档基线，避免 CI 与文档计数漂移。
$docBaseline = if ($isAdmin) { $script:passCount - 6 } else { $script:passCount }
Write-Host ("E2E 文档基线: PASS {0} / FAIL {1}" -f $docBaseline, $script:failCount)
if ($script:failCount -gt 0) { exit 1 }
exit 0
