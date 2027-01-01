param(
  [string]$Version = '',
  [string]$OutDir = '',
  [string]$CscPath = '',
  [string]$SourceZip = '',
  [string]$RefSourceZip = '',
  [string]$Python = 'python',
  [switch]$AppOnly,
  [switch]$KeepWork,
  [switch]$DevTools,
  [switch]$NoSign,
  [string]$SignTool = $env:TG_SIGNTOOL,
  [string]$CertThumbprint = $env:TG_CERT_THUMBPRINT,
  [string]$TimestampUrl = 'http://timestamp.digicert.com'
)

# 天工工作台 可复现构建脚本
# - 使用固定版本 Roslyn (fetch-roslyn.ps1) + /deterministic+ + /pathmap
# - 使用固定版本 .NET Framework 4.8 参考程序集 (fetch-net48-ref.ps1) + /noconfig + /nostdlib+，不依赖本机 GAC/csc.rsp
# - 载荷使用确定的 ZIP（固定时间戳/属性/不压缩），脚本统一转为 GBK + CRLF
# - 仅在配置了代码签名证书指纹（TG_CERT_THUMBPRINT 或 -CertThumbprint）时才调用 signtool 签名
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not $Version) {
  $vf = Join-Path $root 'VERSION'
  if (-not (Test-Path -LiteralPath $vf)) { throw '缺少 VERSION 文件，且未通过 -Version 指定版本号。' }
  $Version = ([IO.File]::ReadAllText($vf)).Trim()
}
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "版本号格式无效：$Version（应为 x.y.z）" }
if (-not $OutDir) { $OutDir = Join-Path $root 'dist' }
$OutDir = [IO.Path]::GetFullPath($OutDir)
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

$src = Join-Path $root '源码\现代界面'
$icon = Join-Path $src 'app.ico'

function Resolve-Csc {
  param([string]$explicit, [string]$zip)
  if ($explicit) {
    if (-not (Test-Path -LiteralPath $explicit)) { throw "找不到指定编译器：$explicit" }
    return (Resolve-Path -LiteralPath $explicit).Path
  }
  $fetch = Join-Path $PSScriptRoot 'fetch-roslyn.ps1'
  $found = @(& $fetch -SourceZip $zip)
  $path = ($found | Where-Object { $_ -is [string] } | Select-Object -Last 1)
  if (-not $path -or -not (Test-Path -LiteralPath $path)) { throw '未能获取 Roslyn 编译器（fetch-roslyn.ps1 未返回 csc.exe）。' }
  return $path
}

function Resolve-Net48Refs {
  param([string]$zip)
  $fetch = Join-Path $PSScriptRoot 'fetch-net48-ref.ps1'
  $found = @(& $fetch -SourceZip $zip)
  $path = ($found | Where-Object { $_ -is [string] } | Select-Object -Last 1)
  if (-not $path -or -not (Test-Path -LiteralPath (Join-Path $path 'mscorlib.dll'))) { throw '未能获取 .NET Framework 4.8 参考程序集（fetch-net48-ref.ps1 未返回有效目录）。' }
  return $path
}

$csc = Resolve-Csc -explicit $CscPath -zip $SourceZip
$refDir = Resolve-Net48Refs -zip $RefSourceZip
$refNames = @(
  'mscorlib.dll', 'System.dll', 'System.Core.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll',
  'System.Web.Extensions.dll', 'System.Management.dll', 'System.IO.Compression.dll',
  'System.IO.Compression.FileSystem.dll', 'WindowsBase.dll', 'PresentationCore.dll',
  'PresentationFramework.dll', 'System.Xaml.dll', 'System.Configuration.dll', 'Microsoft.CSharp.dll',
  'UIAutomationProvider.dll', 'UIAutomationTypes.dll', 'System.Xml.dll', 'System.Xml.Linq.dll',
  'System.Web.dll', 'System.Runtime.Serialization.dll'
)
$refArgs = @('/noconfig', '/nostdlib+')
foreach ($n in $refNames) {
  $rp = Join-Path $refDir $n
  if (-not (Test-Path -LiteralPath $rp)) { throw "参考程序集缺少 $n：$rp" }
  $refArgs += ('/r:{0}' -f $rp)
}
Write-Host "版本: $Version | 编译器: $csc"
Write-Host "参考程序集: $refDir"

$work = Join-Path $OutDir ('_work_' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $work | Out-Null
$mainOut = Join-Path $work 'app\天工工作台.exe'
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $mainOut) | Out-Null

function Invoke-Csc {
  param([string[]]$CompilerArgs, [string]$Label)
  & $csc @CompilerArgs
  if ($LASTEXITCODE -ne 0) { throw "$Label 编译失败（退出码 $LASTEXITCODE）" }
}

try {
  # 1. 主程序（asInvoker + 版本资源 + 确定性编译 + 路径映射）
  $cs = Get-ChildItem -LiteralPath $src -Filter '*.cs' -File | Sort-Object Name | ForEach-Object { $_.FullName }
  if (-not $cs -or $cs.Count -eq 0) { throw "未找到主程序源码：$src" }
  $appArgs = $refArgs + @(
    '/nologo', '/deterministic+', '/debug-', '/optimize+', '/codepage:65001',
    '/target:winexe', '/platform:anycpu', ('/pathmap:{0}=/_/repo' -f $root),
    ('/win32icon:{0}' -f $icon), ('/win32manifest:{0}' -f (Join-Path $src 'app_modern.manifest')),
    ('/out:{0}' -f $mainOut)
  ) + $cs
  Invoke-Csc -CompilerArgs $appArgs -Label '主程序'
  $appCopy = Join-Path $OutDir '天工工作台.exe'
  Copy-Item -LiteralPath $mainOut -Destination $appCopy -Force
  $appHash = (Get-FileHash -LiteralPath $appCopy -Algorithm SHA256).Hash.ToLowerInvariant()
  Write-Host ("主程序: {0} ({1} 字节)" -f $appCopy, (Get-Item -LiteralPath $appCopy).Length)
  Write-Host ("主程序 SHA256: {0}" -f $appHash)
  if ($AppOnly) { return }

  # 2. 准备载荷：主程序 + 使用说明 + 脚本库（统一转为 GBK + CRLF；已是 GBK 的脚本也规范化换行）
  $stageApp = Join-Path $work 'payload\app'
  $stageScripts = Join-Path $stageApp '脚本库'
  New-Item -ItemType Directory -Force -Path $stageApp | Out-Null
  Copy-Item -LiteralPath $mainOut -Destination (Join-Path $stageApp '天工工作台.exe') -Force
  Copy-Item -LiteralPath (Join-Path $root '脚本库') -Destination $stageScripts -Recurse -Force

  $gbk = [Text.Encoding]::GetEncoding(936)
  $utf8Strict = New-Object System.Text.UTF8Encoding($false, $true)
  $utf8NoBom = New-Object System.Text.UTF8Encoding($false)

  # 使用说明：统一为 UTF-8 无 BOM + LF
  $mdBytes = [IO.File]::ReadAllBytes((Join-Path $root '使用说明.md'))
  $mdText = $utf8Strict.GetString($mdBytes).TrimStart([char]0xFEFF).Replace("`r`n", "`n").Replace("`r", "`n")
  [IO.File]::WriteAllText((Join-Path $stageApp '使用说明.md'), $mdText, $utf8NoBom)

  $scriptCount = 0
  Get-ChildItem -LiteralPath $stageScripts -Recurse -File | Sort-Object FullName | ForEach-Object {
    if ($_.Extension -notin '.Q', '.bak') { return }
    $bytes = [IO.File]::ReadAllBytes($_.FullName)
    $isUtf8 = $true
    $hasBom = ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF)
    try {
      if ($hasBom) { $text = $utf8Strict.GetString($bytes, 3, $bytes.Length - 3) }
      else { $text = $utf8Strict.GetString($bytes) }
    } catch {
      $isUtf8 = $false
      $text = $gbk.GetString($bytes)
      if ($text.Length -gt 0 -and $text[0] -eq [char]0xFEFF) { $text = $text.Substring(1) }
    }
    $text = $text.Replace("`r`n", "`n").Replace("`r", "`n").Replace("`n", "`r`n")
    [IO.File]::WriteAllText($_.FullName, $text, $gbk)
    $scriptCount++
    if ($isUtf8) { Write-Host ("  转为 GBK: {0}" -f $_.Name) }
  }
  Write-Host ("脚本载荷: {0} 个 .Q/.bak 文件已规范化为 GBK + CRLF" -f $scriptCount)

  $payload = Join-Path $work 'payload.zip'
  & $Python (Join-Path $PSScriptRoot 'pack_payload.py') $stageApp $payload
  if ($LASTEXITCODE -ne 0) { throw '载荷打包失败' }
  Write-Host ("载荷 ZIP 大小: {0} 字节" -f (Get-Item -LiteralPath $payload).Length)

  # 3. 卸载助手与安装程序（同样使用确定性编译）
  $common = $refArgs + @(
    '/nologo', '/deterministic+', '/debug-', '/optimize+', '/codepage:65001',
    '/target:winexe', '/platform:anycpu', ('/pathmap:{0}=/_/repo' -f $root),
    ('/win32icon:{0}' -f $icon), ('/win32manifest:{0}' -f (Join-Path $PSScriptRoot 'setup.manifest'))
  )
  if ($DevTools) {
    Write-Host 'DEV_TOOLS 测试构建：包含 TIANGONG_TEST_ROOT 沙盒、--ui-smoke、--screenshot 等测试入口；不要作为正式安装包发布。'
  }
  $source = Join-Path $PSScriptRoot 'Installer.cs'

  $helperDir = Join-Path $work 'helper'
  New-Item -ItemType Directory -Force -Path $helperDir | Out-Null
  $uninstaller = Join-Path $helperDir 'uninstaller.exe'
  $uninstallDefines = if ($DevTools) { '/define:UNINSTALLER_BUILD;DEV_TOOLS' } else { '/define:UNINSTALLER_BUILD' }
  Invoke-Csc -CompilerArgs ($common + $uninstallDefines + ('/out:{0}' -f $uninstaller) + $source) -Label '卸载助手'

  $setupWorkDir = Join-Path $work 'setup'
  New-Item -ItemType Directory -Force -Path $setupWorkDir | Out-Null
  $setupName = "TianGong-Workbench-v$Version-Setup.exe"
  $setupWork = Join-Path $setupWorkDir $setupName
  $legacyBaseline = Join-Path $PSScriptRoot 'legacy-script-hashes.tsv'
  if (-not (Test-Path -LiteralPath $legacyBaseline)) { throw "缺少旧版脚本哈希基线：$legacyBaseline" }
  $setupDefines = if ($DevTools) { @('/define:DEV_TOOLS') } else { @() }
  Invoke-Csc -CompilerArgs ($common + $setupDefines + ('/resource:{0},payload.zip' -f $payload) + ('/resource:{0},uninstaller.bin' -f $uninstaller) + ('/resource:{0},legacy-script-hashes.tsv' -f $legacyBaseline) + ('/out:{0}' -f $setupWork) + $source) -Label '安装程序'

  $setup = Join-Path $OutDir $setupName
  Copy-Item -LiteralPath $setupWork -Destination $setup -Force

  # 4. 可选代码签名：只有显式配置受信任证书指纹才会签名，不生成或使用自签证书
  if (-not $NoSign -and $CertThumbprint) {
    $st = $null
    if ($SignTool -and (Test-Path -LiteralPath $SignTool)) { $st = $SignTool }
    else {
      $cmd = Get-Command signtool.exe -ErrorAction SilentlyContinue | Select-Object -First 1
      if ($cmd) { $st = $cmd.Source }
      else {
        $kits = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
        if (Test-Path -LiteralPath $kits) {
          $st = Get-ChildItem -LiteralPath $kits -Filter 'signtool.exe' -Recurse -File -ErrorAction SilentlyContinue |
            Where-Object { $_.FullName -match '\\x64\\signtool\.exe$' } |
            Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
        }
      }
    }
    if (-not $st) { throw '已配置代码签名证书，但找不到 signtool.exe（请安装 Windows SDK 或传入 -SignTool）。' }
    Write-Host "使用 signtool 签名安装包：$st"
    & $st sign /sha1 $CertThumbprint /fd SHA256 /tr $TimestampUrl /td SHA256 $setup
    if ($LASTEXITCODE -ne 0) { throw "signtool 签名失败（退出码 $LASTEXITCODE）" }
  } else {
    Write-Host '未配置代码签名证书（TG_CERT_THUMBPRINT），安装包保持未签名。'
  }

  # 5. 校验文件（放在 dist 中随 Release 一起上传）：只列出实际随 Release 发布的安装包，
  # 不列未上传的单文件主程序（主程序已内嵌在安装包里，避免校验清单出现下载不到的资产）。
  $setupHash = (Get-FileHash -LiteralPath $setup -Algorithm SHA256).Hash.ToLowerInvariant()
  $sums = "$setupHash  $setupName`n"
  [IO.File]::WriteAllText((Join-Path $OutDir 'SHA256SUMS.txt'), $sums, $utf8NoBom)

  Write-Host ("构建完成: {0} ({1} 字节)" -f $setup, (Get-Item -LiteralPath $setup).Length)
  Write-Host ("安装包 SHA256: {0}" -f $setupHash)
  Write-Host ("主程序 SHA256: {0}" -f $appHash)
}
finally {
  if (-not $KeepWork) {
    try { if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force } } catch { }
  }
}
