# Release 构建阶段：版本一致性检查 → 可选代码签名 → 隐私/文档门禁 → 确定性构建/二次比对 →
# 自测 → 安装器沙盒端到端测试 → winget 清单 → 发布说明替占位符并写出 GitHub Actions outputs。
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
$asm = Get-Content -LiteralPath (Join-Path $root '源码\现代界面\AssemblyInfo.cs') -Raw
if ($asm -notmatch ('AssemblyVersion\("' + [regex]::Escape("$v.0") + '"\)')) { throw "AssemblyInfo.cs 的 AssemblyVersion 不是 $v.0" }
if ($asm -notmatch ('AssemblyFileVersion\("' + [regex]::Escape("$v.0") + '"\)')) { throw "AssemblyInfo.cs 的 AssemblyFileVersion 不是 $v.0" }
if ($asm -notmatch ('AssemblyInformationalVersion\("' + [regex]::Escape($v) + '"\)')) { throw "AssemblyInfo.cs 的 AssemblyInformationalVersion 不是 $v" }
$ins = Get-Content -LiteralPath (Join-Path $root 'installer\Installer.cs') -Raw
if ($ins -notmatch ('AppVersion = "' + [regex]::Escape($v) + '"')) { throw "installer/Installer.cs 的 AppVersion 不是 $v" }
$notesPath = "release-notes/v$v.md"
if (-not (Test-Path -LiteralPath (Join-Path $root $notesPath))) { throw "缺少发布说明：$notesPath" }
$releaseDate = (Get-Date).ToString('yyyy-MM-dd')
Write-Host "Release 构建开始：v$v ($releaseDate)"

$certThumb = $null
$pfxPath = $null
try {
  Write-Host '--- 可选代码签名证书 ---'
  if ($env:TG_CERT_PFX_BASE64) {
    $pfxPath = Join-Path $env:RUNNER_TEMP ('tg_codesign_' + [guid]::NewGuid().ToString('N') + '.pfx')
    [IO.File]::WriteAllBytes($pfxPath, [Convert]::FromBase64String($env:TG_CERT_PFX_BASE64))
    $pwd = ConvertTo-SecureString -String $env:TG_CERT_PFX_PASSWORD -AsPlainText -Force
    $cert = Import-PfxCertificate -FilePath $pfxPath -CertStoreLocation Cert:\CurrentUser\My -Password $pwd
    if (-not $cert) { throw '导入 PFX 失败。' }
    $env:TG_CERT_THUMBPRINT = $cert.Thumbprint
    $certThumb = $cert.Thumbprint
    Write-Host "已导入代码签名证书，指纹 $certThumb"
  } else {
    Write-Host '未配置 TG_CERT_PFX_BASE64：安装包保持未签名（不会生成或使用自签证书）。'
  }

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
  $mainA = (Get-FileHash -LiteralPath (Join-Path $root 'dist\天工工作台.exe') -Algorithm SHA256).Hash.ToLowerInvariant()
  $mainB = (Get-FileHash -LiteralPath (Join-Path $root 'dist-again\天工工作台.exe') -Algorithm SHA256).Hash.ToLowerInvariant()
  Write-Host "主程序: $mainA vs $mainB"
  if ($mainA -ne $mainB) { throw '同一源码两次构建的主程序哈希不一致。' }
  if ($env:TG_CERT_THUMBPRINT) {
    Write-Host '已启用代码签名：安装包带时间戳签名，不比较两次签名后的哈希（主程序仍逐字节一致）。'
  } else {
    $sa = (Get-FileHash -LiteralPath $prodPath -Algorithm SHA256).Hash.ToLowerInvariant()
    $sb = (Get-FileHash -LiteralPath (Join-Path $root "dist-again\TianGong-Workbench-v$v-Setup.exe") -Algorithm SHA256).Hash.ToLowerInvariant()
    Write-Host "安装包: $sa vs $sb"
    if ($sa -ne $sb) { throw '同一源码两次构建的安装包哈希不一致，确定性构建失败。' }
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

  Write-Host '--- 8/8 winget 清单生成校验与发布元数据 ---'
  & pwsh -NoProfile -File (Join-Path $root 'installer\make-winget-manifest.ps1') -ReleaseDate $releaseDate
  Assert-Ok $LASTEXITCODE 'winget 清单生成'
  $setupName = "TianGong-Workbench-v$v-Setup.exe"
  $wingetName = "TianGong-Workbench-v$v-winget.zip"
  $setup = Join-Path $root "dist\$setupName"
  $winget = Join-Path $root "dist\$wingetName"
  if (-not (Test-Path -LiteralPath $setup)) { throw "找不到安装包：$setup" }
  if (-not (Test-Path -LiteralPath $winget)) { throw "找不到 winget 清单包：$winget" }
  $hash = (Get-FileHash -LiteralPath $setup -Algorithm SHA256).Hash.ToLowerInvariant()
  $wingetHash = (Get-FileHash -LiteralPath $winget -Algorithm SHA256).Hash.ToLowerInvariant()
  $size = (Get-Item -LiteralPath $setup).Length
  $sig = Get-AuthenticodeSignature -FilePath $setup
  if ($sig.Status -ne 'Valid' -and $sig.Status -ne 'NotSigned') { throw "安装包签名状态异常：$($sig.Status) $($sig.StatusMessage)" }
  $signed = ($sig.Status -eq 'Valid')
  if ($env:TG_CERT_THUMBPRINT -and -not $signed) { throw '已配置签名证书，但安装包未通过 Authenticode 校验。' }
  $sigText = if ($signed) { "已签名（Authenticode 校验通过：$($sig.SignerCertificate.Subject)）" } else { '未签名（未配置受信任代码签名证书；请核对下方 SHA256 后再运行）' }
  $notes = [IO.File]::ReadAllText((Join-Path $root $notesPath), [Text.Encoding]::UTF8)
  $notes = $notes.Replace('{{VERSION}}', $v).Replace('{{SHA256}}', $hash).Replace('{{SIZE}}', "$size").Replace('{{KB}}', "$([math]::Round($size / 1KB))").Replace('{{SIGNATURE}}', $sigText).Replace('{{DATE}}', $releaseDate).Replace('{{COMMIT}}', "$env:GITHUB_SHA")
  if ($notes -match '\{\{[A-Z]+\}\}') { throw '发布说明中仍存在未替换的占位符。' }
  [IO.File]::WriteAllText((Join-Path $root 'dist\release-notes.md'), $notes, (New-Object System.Text.UTF8Encoding($false)))
  if ($env:GITHUB_OUTPUT) {
    Add-Content -LiteralPath $env:GITHUB_OUTPUT -Encoding utf8 -Value @(
      "version=$v",
      "release_date=$releaseDate",
      "hash=$hash",
      "size=$size",
      "signed=$($signed.ToString().ToLowerInvariant())",
      "setup=$setupName",
      "winget=$wingetName",
      "winget_hash=$wingetHash"
    )
  }
  Write-Host "SHA256=$hash size=$size signed=$signed wingetSHA=$wingetHash"
} finally {
  if ($certThumb) { Remove-Item -LiteralPath "Cert:\CurrentUser\My\$certThumb" -Force -ErrorAction SilentlyContinue }
  if ($pfxPath -and (Test-Path -LiteralPath $pfxPath)) { Remove-Item -LiteralPath $pfxPath -Force -ErrorAction SilentlyContinue }
  if ($certThumb -or $pfxPath) { Write-Host '已清理本次一次性 runner 上的临时证书与 PFX 文件。' }
}
exit 0
