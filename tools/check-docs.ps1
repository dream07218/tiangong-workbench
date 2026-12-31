# 文档与版本文档门禁：VERSION / AssemblyInfo / 安装器版本 / README / 使用说明 / CHANGELOG / release-notes 必须一致，
# 并校验文档中的脚本数量与自测、E2E 实测结果一致，防止计数再次过期。
param(
  [string]$Root = '',
  [string]$SelfTestReport = '',
  [string]$E2ELog = '',
  [int]$SelfTestPass = 0,
  [int]$E2EPass = 0
)
$ErrorActionPreference = 'Stop'
if (-not $Root) { $Root = Split-Path -Parent $PSScriptRoot }
$rootFull = [IO.Path]::GetFullPath($Root).TrimEnd('\', '/')
$errors = New-Object System.Collections.Generic.List[string]

function Assert-True([bool]$cond, [string]$message) {
  if (-not $cond) { $errors.Add($message) }
}
function Read-Text([string]$rel) {
  $p = Join-Path $rootFull $rel
  if (-not (Test-Path -LiteralPath $p)) { $errors.Add("缺少文件：$rel"); return '' }
  return [IO.File]::ReadAllText($p, [Text.Encoding]::UTF8)
}

if ($SelfTestReport) {
  $rp = [IO.Path]::GetFullPath($SelfTestReport)
  if (-not (Test-Path -LiteralPath $rp)) { throw "找不到自测报告：$rp" }
  $rt = [IO.File]::ReadAllText($rp, [Text.Encoding]::UTF8)
  $m = [regex]::Match($rt, '合计: PASS (\d+) / FAIL (\d+)')
  if (-not $m.Success) { throw '自测报告缺少“合计: PASS x / FAIL y”汇总。' }
  if ([int]$m.Groups[2].Value -ne 0) { throw "自测报告存在 FAIL=$($m.Groups[2].Value)，先修复自测再运行文档门禁。" }
  $SelfTestPass = [int]$m.Groups[1].Value
}
if ($E2ELog) {
  $ep = [IO.Path]::GetFullPath($E2ELog)
  if (-not (Test-Path -LiteralPath $ep)) { throw "找不到 E2E 日志：$ep" }
  $et = [IO.File]::ReadAllText($ep, [Text.Encoding]::UTF8)
  # 优先取非管理员基线口径（管理员环境额外执行 6 项全用户检查，不计入文档基线）
  $m = [regex]::Match($et, 'E2E 文档基线: PASS (\d+) / FAIL (\d+)')
  if (-not $m.Success) { $m = [regex]::Match($et, 'E2E 结果: PASS (\d+) / FAIL (\d+)') }
  if (-not $m.Success) { throw 'E2E 日志缺少“E2E 结果: PASS x / FAIL y”汇总。' }
  if ([int]$m.Groups[2].Value -ne 0) { throw "E2E 日志存在 FAIL=$($m.Groups[2].Value)，先修复 E2E 再运行文档门禁。" }
  $E2EPass = [int]$m.Groups[1].Value
}
if ($SelfTestPass -le 0) { throw '需要提供 -SelfTestReport <自测报告> 或 -SelfTestPass <通过项数>。' }
if ($E2EPass -le 0) { throw '需要提供 -E2ELog <E2E 日志> 或 -E2EPass <通过项数>。' }

$vRaw = Read-Text 'VERSION'
$v = $vRaw.Trim()
Assert-True ($v -match '^\d+\.\d+\.\d+$') "VERSION 格式无效：$v"

$asm = Read-Text '源码\现代界面\AssemblyInfo.cs'
Assert-True ($asm.Contains('AssemblyVersion("' + $v + '.0")')) "AssemblyInfo.cs AssemblyVersion 不是 $v.0"
Assert-True ($asm.Contains('AssemblyFileVersion("' + $v + '.0")')) "AssemblyInfo.cs AssemblyFileVersion 不是 $v.0"
Assert-True ($asm.Contains('AssemblyInformationalVersion("' + $v + '")')) "AssemblyInfo.cs AssemblyInformationalVersion 不是 $v"

$ins = Read-Text 'installer\Installer.cs'
Assert-True ($ins.Contains('AppVersion = "' + $v + '"')) "installer/Installer.cs AppVersion 不是 $v"

$readme = Read-Text 'README.md'
$usage = Read-Text '使用说明.md'
$changelog = Read-Text 'CHANGELOG.md'
$notes = Read-Text ("release-notes\v$v.md")
Assert-True ($notes.Length -gt 200) "release-notes/v$v.md 内容过短或缺失"
Assert-True ($changelog.Contains("## v$v —") -or $changelog.Contains("## v$v -")) "CHANGELOG.md 缺少 v$v 条目"
foreach ($ph in @('{{VERSION}}', '{{DATE}}', '{{COMMIT}}', '{{SIZE}}', '{{KB}}', '{{SIGNATURE}}', '{{SHA256}}')) {
  Assert-True ($notes.Contains($ph)) "release-notes/v$v.md 缺少发布占位符 $ph"
}

# 当前版本号在 README / 使用说明中不得残留旧版本号引用
foreach ($pair in @(@('README.md', $readme), @('使用说明.md', $usage))) {
  $name = $pair[0]; $text = $pair[1]
  Assert-True ($text.Contains($v)) "$name 未包含当前版本 v$v"
  Assert-True ($text.Contains($v + '.0')) "$name 未包含文件版本 $v.0"
  $vers = New-Object System.Collections.Generic.List[string]
  foreach ($m in [regex]::Matches($text, 'v(\d+\.\d+\.\d+)')) { if (-not $vers.Contains($m.Groups[1].Value)) { $vers.Add($m.Groups[1].Value) } }
  foreach ($fv in $vers) { Assert-True ($fv -eq $v) "$name 残留旧版本引用 v$fv（当前 v$v）" }
}
Assert-True ($readme.Contains("releases/download/v$v/TianGong-Workbench-v$v-Setup.exe")) "README 下载链接未指向 v$v 安装包"

# 脚本库实际计数
$lib = Join-Path $rootFull '脚本库'
$qAll = @(Get-ChildItem -LiteralPath $lib -Recurse -File | Where-Object { $_.Extension -ieq '.Q' })
$bakAll = @(Get-ChildItem -LiteralPath $lib -Recurse -File | Where-Object { $_.Extension -ieq '.bak' })
$qTotal = $qAll.Count
$bak = $bakAll.Count
$top = @($qAll | Where-Object { $_.Directory.Name -ieq '脚本库' }).Count
$web = @($qAll | Where-Object { $_.Directory.Name -ieq '网页' }).Count
$auto = @($qAll | Where-Object { $_.Directory.Name -ieq '自动备份' }).Count
Assert-True ($qTotal -eq ($top + $web + $auto)) "脚本库存在未归类的 .Q 目录（总计 $qTotal，分类 $top+$web+$auto）"
Assert-True ($qTotal -gt 0 -and $bak -gt 0) '脚本库为空或缺少备份示例'

$baselineTpl = '{0} · {1} 个 `.Q`（{2} 个顶层 + `网页\` {3} 个 + `自动备份\` {4} 个）+ {5} 个 `.bak` · 主程序自测 {6} 项 · 安装器端到端测试 {7} 项'
$baseline = $baselineTpl -f $v, $qTotal, $top, $web, $auto, $bak, $SelfTestPass, $E2EPass
Assert-True ($readme.Contains($baseline)) 'README.md 的当前基线行与实际版本/脚本计数/自测/E2E 计数不一致（需要出现：' + $baseline + '）'
Assert-True ($usage.Contains($baseline)) '使用说明.md 的当前基线行与实际版本/脚本计数/自测/E2E 计数不一致（需要出现：' + $baseline + '）'
Assert-True ($readme.Contains("**$qTotal 个开箱脚本**")) "README 功能简介未写 $qTotal 个开箱脚本"
Assert-True ($notes.Contains('主程序内置自测：**' + $SelfTestPass + ' 项全部通过**')) "release-notes/v$v.md 自测计数不是 $SelfTestPass"
Assert-True ($notes.Contains('端到端测试：**' + $E2EPass + ' 项全部通过**')) "release-notes/v$v.md 端到端测试计数不是 $E2EPass"

# 当前文档中所有“自测 N 项 / E2E N 项”的声明都必须等于实测计数，防止别处残留旧计数
foreach ($pair in @(@('README.md', $readme), @('使用说明.md', $usage), @("release-notes/v$v.md", $notes))) {
  $name = $pair[0]; $text = $pair[1]
  foreach ($m in [regex]::Matches($text, '自测[^\r\n]{0,14}?(\d+)\s*项')) {
    $n = [int]$m.Groups[1].Value
    Assert-True ($n -eq $SelfTestPass) "$name 中“自测…$n 项”与实测 $SelfTestPass 项不一致"
  }
  foreach ($m in [regex]::Matches($text, '(\d+)\s*项自测')) {
    $n = [int]$m.Groups[1].Value
    Assert-True ($n -eq $SelfTestPass) "$name 中“$n 项自测”与实测 $SelfTestPass 项不一致"
  }
  foreach ($m in [regex]::Matches($text, '端到端测试[^\r\n]{0,16}?(\d+)\s*项')) {
    $n = [int]$m.Groups[1].Value
    Assert-True ($n -eq $E2EPass) "$name 中“端到端测试…$n 项”与实测 $E2EPass 项不一致"
  }
  foreach ($m in [regex]::Matches($text, 'E2E[^\r\n]{0,12}?(\d+)\s*项')) {
    $n = [int]$m.Groups[1].Value
    Assert-True ($n -eq $E2EPass) "$name 中“E2E…$n 项”与实测 $E2EPass 项不一致"
  }
}

if ($errors.Count -gt 0) {
  Write-Host "文档与版本门禁失败（$($errors.Count) 项）："
  $errors | ForEach-Object { Write-Host ("  - " + $_) }
  exit 1
}
Write-Host ("文档与版本门禁通过：v{0} · 脚本 {1} 个 .Q（{2}/{3}/{4}）+ {5} 个 .bak · 自测 {6} 项 · 端到端测试 {7} 项" -f $v, $qTotal, $top, $web, $auto, $bak, $SelfTestPass, $E2EPass)
exit 0
