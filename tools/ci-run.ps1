# CI 主流程：隐私脱敏扫描 → 确定性构建与二次构建比对 → 主程序自测 → 安装器沙盒端到端测试 →
# 文档/版本/计数门禁 → winget 清单生成校验。供 .github/workflows/ci.yml 调用，也可在本机直接运行。
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location -LiteralPath $root

function Assert-Ok([int]$code, [string]$label) {
  if ($code -ne 0) { throw ("{0}失败（退出码 {1}）。" -f $label, $code) }
}
function Test-BytesContain([byte[]]$hay, [string]$text) {
  foreach ($enc in @([Text.Encoding]::Unicode, [Text.Encoding]::UTF8)) {
    $needle = $enc.GetBytes($text)
    $limit = $hay.Length - $needle.Length
    for ($i = 0; $i -le $limit; $i++) {
      if ($hay[$i] -eq $needle[0]) {
        $ok = $true
        for ($j = 1; $j -lt $needle.Length; $j++) { if ($hay[$i + $j] -ne $needle[$j]) { $ok = $false; break } }
        if ($ok) { return $true }
      }
    }
  }
  return $false
}

$v = ([IO.File]::ReadAllText((Join-Path $root 'VERSION'))).Trim()
if ($v -notmatch '^\d+\.\d+\.\d+$') { throw "VERSION 格式无效：$v" }
$releaseDate = (Get-Date).ToString('yyyy-MM-dd')
Write-Host "CI 开始：v$v ($releaseDate)"

Write-Host '--- 1/8 隐私脱敏扫描 ---'
& pwsh -NoProfile -File (Join-Path $root 'tools\check-privacy.ps1')
Assert-Ok $LASTEXITCODE '隐私脱敏扫描'

Write-Host '--- 2/8 获取固定版本 Roslyn ---'
$csc = @(& (Join-Path $root 'installer\fetch-roslyn.ps1')) | Select-Object -Last 1
if (-not $csc -or -not (Test-Path -LiteralPath $csc)) { throw '未能获取 Roslyn 编译器。' }
Write-Host "csc=$csc"

Write-Host '--- 3/8 构建正式版与 DEV_TOOLS 测试版并扫描测试后门 ---'
& pwsh -NoProfile -File (Join-Path $root 'installer\build-installer.ps1') -OutDir 'dist'
Assert-Ok $LASTEXITCODE '正式版构建'
& pwsh -NoProfile -File (Join-Path $root 'installer\build-installer.ps1') -DevTools -OutDir 'dist-e2e'
Assert-Ok $LASTEXITCODE 'DEV_TOOLS 构建'
$prodPath = Join-Path $root "dist\TianGong-Workbench-v$v-Setup.exe"
$devPath = Join-Path $root "dist-e2e\TianGong-Workbench-v$v-Setup.exe"
if (-not (Test-Path -LiteralPath $prodPath)) { throw "找不到正式安装包：$prodPath" }
if (-not (Test-Path -LiteralPath $devPath)) { throw "找不到 DEV_TOOLS 安装包：$devPath" }
$prod = [IO.File]::ReadAllBytes($prodPath)
$dev = [IO.File]::ReadAllBytes($devPath)
foreach ($marker in @('TIANGONG_TEST_ROOT', 'TIANGONG_TEST_FORCE_NONADMIN', 'TIANGONG_TEST_FAULT', '--ui-smoke', '--test-single-lock', '--test-disk-preflight')) {
  if (Test-BytesContain $prod $marker) { throw "生产安装包含测试后门标记：$marker" }
  if (-not (Test-BytesContain $dev $marker)) { throw "DEV_TOOLS 测试安装包缺少预期测试入口标记：$marker" }
}
Write-Host '生产安装包未包含任何 DEV_TOOLS 测试后门字符串。'

Write-Host '--- 4/8 校验根目录主程序与确定性二次构建 ---'
$committed = (Get-FileHash -LiteralPath (Join-Path $root '天工工作台.exe') -Algorithm SHA256).Hash.ToLowerInvariant()
$rebuilt = (Get-FileHash -LiteralPath (Join-Path $root 'dist\天工工作台.exe') -Algorithm SHA256).Hash.ToLowerInvariant()
Write-Host "committed=$committed"
Write-Host "rebuilt  =$rebuilt"
if ($committed -ne $rebuilt) { throw '仓库根目录的 天工工作台.exe 与当前源码确定性重建结果不一致：请重新构建并提交主程序。' }
& pwsh -NoProfile -File (Join-Path $root 'installer\build-installer.ps1') -OutDir 'dist-again'
Assert-Ok $LASTEXITCODE '二次构建'
foreach ($name in @('天工工作台.exe', "TianGong-Workbench-v$v-Setup.exe")) {
  $a = (Get-FileHash -LiteralPath (Join-Path $root (Join-Path 'dist' $name)) -Algorithm SHA256).Hash.ToLowerInvariant()
  $b = (Get-FileHash -LiteralPath (Join-Path $root (Join-Path 'dist-again' $name)) -Algorithm SHA256).Hash.ToLowerInvariant()
  Write-Host ("{0}: {1} vs {2}" -f $name, $a, $b)
  if ($a -ne $b) { throw "同一源码两次构建的 $name 哈希不一致，确定性构建失败。" }
}

Write-Host '--- 5/8 主程序内置自测 ---'
$report = Join-Path $root 'dist\selftest.txt'
if (Test-Path -LiteralPath $report) { Remove-Item -LiteralPath $report -Force }
$exe = Join-Path $root 'dist\天工工作台.exe'
$scripts = Join-Path $root '脚本库'
$p = Start-Process -FilePath $exe -ArgumentList @('--selftest', "`"$report`"", "`"$scripts`"") -PassThru -Wait
if (-not (Test-Path -LiteralPath $report)) { throw '自测未生成报告。' }
$text = [IO.File]::ReadAllText($report, [Text.Encoding]::UTF8)
$lines = $text -split "`r?`n"
$lines | Where-Object { $_ -match '自测报告|FAIL|合计:' } | Select-Object -Last 8 | ForEach-Object { Write-Host $_ }
if ($p.ExitCode -ne 0 -or $text -notmatch '合计: PASS (\d+) / FAIL 0') {
  $lines | Select-Object -Last 25 | ForEach-Object { Write-Host $_ }
  throw '主程序自测未全部通过。'
}

Write-Host '--- 6/8 安装器端到端测试（DEV_TOOLS 沙盒） ---'
$e2eLog = Join-Path $root 'dist\e2e.log'
& pwsh -NoProfile -File (Join-Path $root 'installer\test-installer.ps1') -Setup $devPath *>&1 | Tee-Object -FilePath $e2eLog
Assert-Ok $LASTEXITCODE '安装器端到端测试'
$e2eText = [IO.File]::ReadAllText($e2eLog, [Text.Encoding]::UTF8)
if ($e2eText -notmatch 'E2E 结果: PASS (\d+) / FAIL 0') { throw '安装器端到端测试未全部通过。' }

Write-Host '--- 7/8 文档/版本/计数门禁 ---'
& pwsh -NoProfile -File (Join-Path $root 'tools\check-docs.ps1') -SelfTestReport $report -E2ELog $e2eLog
Assert-Ok $LASTEXITCODE '文档/版本/计数门禁'

Write-Host '--- 8/8 winget 清单生成与校验 ---'
& pwsh -NoProfile -File (Join-Path $root 'installer\make-winget-manifest.ps1') -ReleaseDate $releaseDate
Assert-Ok $LASTEXITCODE 'winget 清单生成'
Write-Host "CI 全部通过：v$v"
exit 0
