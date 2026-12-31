param(
  [string]$Setup = '',
  [switch]$KeepWork
)
# 安装器端到端测试：安装 → 运行自测 → 升级保留用户脚本 → 修复安装 → 崩溃恢复 → 卸载清理 → 全用户拒绝
# 通过 TIANGONG_TEST_ROOT 把注册表、服务目录、快捷方式和日志重定向到临时沙盒，不会修改真实安装。
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not $Setup) {
  $ver = ([IO.File]::ReadAllText((Join-Path $root 'VERSION'))).Trim()
  $Setup = Join-Path $root "dist\TianGong-Workbench-v$ver-Setup.exe"
}
$Setup = [IO.Path]::GetFullPath($Setup)
if (-not (Test-Path -LiteralPath $Setup)) { throw "找不到安装包：$Setup（请先运行 installer\build-installer.ps1）" }

$work = Join-Path $env:TEMP ('tg_e2e_' + [guid]::NewGuid().ToString('N'))
$sandbox = Join-Path $work 'sandbox'
$testReg = 'HKCU:\Software\TianGongWorkbenchTest'
New-Item -ItemType Directory -Force -Path $work | Out-Null
$env:TIANGONG_TEST_ROOT = $sandbox
$script:passCount = 0
$script:failCount = 0

function Check([string]$name, [bool]$ok, [string]$detail = '') {
  if ($ok) { $script:passCount++; Write-Host ("[PASS] {0} {1}" -f $name, $detail) }
  else { $script:failCount++; Write-Host ("[FAIL] {0} {1}" -f $name, $detail) }
}

function Invoke-Exe([string]$exe, [string[]]$arguments) {
  $quoted = @()
  foreach ($a in $arguments) {
    if ($a -match '[\s"]') { $quoted += ('"' + ($a -replace '"', '\"') + '"') } else { $quoted += $a }
  }
  $argLine = $quoted -join ' '
  $p = Start-Process -FilePath $exe -ArgumentList $argLine -PassThru -Wait -WindowStyle Hidden
  return $p.ExitCode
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
    StringBuilder sb = new StringBuilder(1024);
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

try {
  # 清理可能残留的测试注册表键
  if (Test-Path -LiteralPath $testReg) { Remove-Item -LiteralPath $testReg -Recurse -Force }
  $ver = ([IO.File]::ReadAllText((Join-Path $root 'VERSION'))).Trim()
  $service = Join-Path $sandbox 'service'
  $deskLnk = Join-Path $sandbox 'shortcuts\desktop\天工工作台.lnk'
  $menuLnk = Join-Path $sandbox 'shortcuts\programs\天工工作台\天工工作台.lnk'

  # ---------- 1. 全新安装（含桌面/开始菜单快捷方式、注册表、守护目录） ----------
  $app1 = Join-Path $work 'app1'
  $code = Invoke-Exe $Setup @('--silent-install', $app1)
  Check '全新静默安装返回 0' ($code -eq 0) "exit=$code"
  $appExe1 = Join-Path $app1 '天工工作台.exe'
  Check '主程序、清单、使用说明已安装' ((Test-Path -LiteralPath $appExe1) -and (Test-Path -LiteralPath (Join-Path $app1 '.tiangong-manifest.tsv')) -and (Test-Path -LiteralPath (Join-Path $app1 '使用说明.md')))
  Check '卸载助手与修复入口已写入服务目录' ((Test-Path -LiteralPath (Join-Path $service 'uninstall.exe')) -and (Test-Path -LiteralPath (Join-Path $service 'setup.exe')))
  Check '未残留安装恢复日志' (-not (Test-Path -LiteralPath (Join-Path $service 'pending-install.txt')))
  Check '沙盒桌面快捷方式已创建' (Test-Path -LiteralPath $deskLnk)
  Check '沙盒开始菜单快捷方式已创建' (Test-Path -LiteralPath $menuLnk)
  $reg = Get-ItemProperty -LiteralPath "$testReg\Uninstall" -ErrorAction SilentlyContinue
  $modifyOk = $reg.ModifyPath -and ($reg.ModifyPath -like '*--repair-ui*')
  $noLegacyFlags = ($null -eq $reg.PSObject.Properties['NoModify']) -and ($null -eq $reg.PSObject.Properties['NoRepair'])
  $locationOk = ((Get-LongPath $reg.InstallLocation).TrimEnd('\') -ieq (Get-LongPath $app1).TrimEnd('\'))
  Check '注册表记录版本/位置/修复入口' ($reg -and $reg.DisplayVersion -eq $ver -and $locationOk -and $modifyOk -and $noLegacyFlags) "ver=$($reg.DisplayVersion) loc=$($reg.InstallLocation)"
  $logPath = Join-Path $sandbox 'logs\setup.log'
  Check '日志写入应用数据目录（非 %TEMP%）' (Test-Path -LiteralPath $logPath)
  $st = Invoke-SelfTest $appExe1 (Join-Path $app1 '脚本库') (Join-Path $work 'selftest1.txt')
  Check '已安装主程序自测全部通过' ($st.Code -eq 0 -and $st.Fail -eq 0 -and $st.Pass -ge 34) ("PASS=$($st.Pass) FAIL=$($st.Fail)")
  Check '自测报告版本号与程序版本一致' ($st.Header -like "*v$ver*") $st.Header

  # ---------- 2. 升级安装：保留用户修改/新增的脚本 ----------
  $official = Get-ChildItem -LiteralPath (Join-Path $app1 '脚本库') -Filter '*.Q' -File | Sort-Object Name | Select-Object -First 1
  $marker = "`r`n// e2e-user-edit-marker`r`n"
  $gbk = [Text.Encoding]::GetEncoding(936)
  [IO.File]::AppendAllText($official.FullName, $marker, $gbk)
  $custom = Join-Path $app1 '脚本库\我的自定义脚本.Q'
  [IO.File]::WriteAllText($custom, "TracePrint 1`r`nEndScript`r`n", $gbk)
  $code = Invoke-Exe $Setup @('--silent-install', $app1, '--no-desktop')
  Check '覆盖升级返回 0' ($code -eq 0) "exit=$code"
  $afterOfficial = Get-GbkText $official.FullName
  Check '升级保留用户修改过的官方脚本' ($afterOfficial.Contains('e2e-user-edit-marker')) $official.Name
  Check '升级保留用户新增的自定义脚本' (Test-Path -LiteralPath $custom)
  Check '升级后桌面快捷方式未受影响' (Test-Path -LiteralPath $deskLnk)

  # ---------- 3. 修复安装：恢复被改动的官方脚本，保留用户新增文件 ----------
  $code = Invoke-Exe $Setup @('--silent-install', $app1, '--no-desktop', '--repair')
  Check '修复安装返回 0' ($code -eq 0) "exit=$code"
  $afterRepair = Get-GbkText $official.FullName
  Check '修复安装恢复官方脚本内容' (-not $afterRepair.Contains('e2e-user-edit-marker')) $official.Name
  Check '修复安装保留用户新增脚本' (Test-Path -LiteralPath $custom)
  $st2 = Invoke-SelfTest $appExe1 (Join-Path $app1 '脚本库') (Join-Path $work 'selftest2.txt')
  Check '修复后自测全部通过' ($st2.Code -eq 0 -and $st2.Fail -eq 0 -and $st2.Pass -ge 34) ("PASS=$($st2.Pass) FAIL=$($st2.Fail)")

  # ---------- 4. 崩溃恢复：按 pending-install.txt 回滚被替换/新建文件并清理临时目录 ----------
  $rec = Join-Path $work 'recover_app'
  $bak = Join-Path $work 'recover_backup'
  $crashStage = Join-Path $env:TEMP ('TianGongStage-e2e-crash-' + [guid]::NewGuid().ToString('N'))
  New-Item -ItemType Directory -Force -Path $rec, $bak, $crashStage | Out-Null
  [IO.File]::WriteAllText((Join-Path $rec 'old.txt'), 'HALF-NEW', [Text.Encoding]::UTF8)
  [IO.File]::WriteAllText((Join-Path $rec 'created.txt'), 'SHOULD-BE-REMOVED', [Text.Encoding]::UTF8)
  [IO.File]::WriteAllText((Join-Path $bak 'old.txt'), 'ORIGINAL-OLD', [Text.Encoding]::UTF8)
  [IO.File]::WriteAllText((Join-Path $bak '__created.txt'), "created.txt`n", [Text.Encoding]::UTF8)
  [IO.File]::WriteAllText((Join-Path $crashStage 'junk.bin'), 'junk', [Text.Encoding]::UTF8)
  Copy-Item -LiteralPath (Join-Path $service 'uninstall.exe') -Destination (Join-Path $bak '__uninstaller.exe') -Force
  Copy-Item -LiteralPath (Join-Path $service 'setup.exe') -Destination (Join-Path $bak '__setup.exe') -Force
  New-Item -ItemType Directory -Force -Path $service | Out-Null
  [IO.File]::WriteAllLines((Join-Path $service 'pending-install.txt'), @($rec, $bak, $crashStage), (New-Object Text.UTF8Encoding($false)))
  # 用一个无效的 --repair-ui 目标触发安装器启动流程（会先执行崩溃恢复，但不会真正安装）
  $code = Invoke-Exe $Setup @('--repair-ui', (Join-Path $work 'no_such_app'))
  Check '无效修复入口返回参数错误（退出码 2）' ($code -eq 2) "exit=$code"
  Check '崩溃恢复还原因安装被替换的文件' ([IO.File]::ReadAllText((Join-Path $rec 'old.txt')) -eq 'ORIGINAL-OLD')
  Check '崩溃恢复删除半安装新建的文件' (-not (Test-Path -LiteralPath (Join-Path $rec 'created.txt')))
  Check '崩溃恢复清理暂存与备份目录' ((-not (Test-Path -LiteralPath $crashStage)) -and (-not (Test-Path -LiteralPath $bak)))
  Check '崩溃恢复完成后删除恢复日志' (-not (Test-Path -LiteralPath (Join-Path $service 'pending-install.txt')))
  Check '崩溃恢复不影响正常安装的程序与清单' ((Test-Path -LiteralPath $appExe1) -and (Test-Path -LiteralPath (Join-Path $app1 '.tiangong-manifest.tsv')))

  # ---------- 5. 卸载：只删除清单内未改动文件，保留用户文件，自清理助手与快捷方式 ----------
  $code = Invoke-Exe (Join-Path $service 'uninstall.exe') @('--silent-uninstall', $app1)
  Check '静默卸载返回 0' ($code -eq 0) "exit=$code"
  Check '卸载移除程序与清单' (-not (Test-Path -LiteralPath $appExe1) -and -not (Test-Path -LiteralPath (Join-Path $app1 '.tiangong-manifest.tsv')))
  Check '卸载保留用户自定义脚本' (Test-Path -LiteralPath $custom)
  Check '卸载移除沙盒快捷方式' (-not (Test-Path -LiteralPath $deskLnk) -and -not (Test-Path -LiteralPath $menuLnk))
  Check '卸载移除注册表卸载项' (-not (Test-Path -LiteralPath "$testReg\Uninstall"))
  Start-Sleep -Seconds 4
  $helperLeft = (Test-Path -LiteralPath (Join-Path $service 'uninstall.exe')) -or (Test-Path -LiteralPath (Join-Path $service 'setup.exe'))
  Check '卸载后延迟自清理卸载助手与修复入口' (-not $helperLeft)

  # ---------- 6. 全用户安装：非管理员应被明确拒绝且不落盘 ----------
  $isAdmin = $false
  try {
    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    $isAdmin = (New-Object Security.Principal.WindowsPrincipal($id)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
  } catch { }
  if (-not $isAdmin) {
    $au = Join-Path $work 'allusers_app'
    $code = Invoke-Exe $Setup @('--silent-install', $au, '--no-desktop', '--all-users')
    Check '非管理员使用 --all-users 被拒绝（非 0 退出）' ($code -ne 0) "exit=$code"
    Check '被拒绝的全用户安装不创建安装目录' (-not (Test-Path -LiteralPath $au))
  } else {
    Write-Host '[SKIP] 当前进程为管理员，跳过非管理员拒绝用例'
  }
}
finally {
  Remove-Item Env:TIANGONG_TEST_ROOT -ErrorAction SilentlyContinue
  try { if (Test-Path -LiteralPath $testReg) { Remove-Item -LiteralPath $testReg -Recurse -Force } } catch { }
  if ($script:failCount -gt 0 -or $KeepWork) {
    Write-Host ("工作目录保留: {0}" -f $work)
  } else {
    Start-Sleep -Milliseconds 500
    try { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue } catch { }
  }
}

Write-Host ("E2E 结果: PASS {0} / FAIL {1}" -f $script:passCount, $script:failCount)
if ($script:failCount -gt 0) { exit 1 }
exit 0
