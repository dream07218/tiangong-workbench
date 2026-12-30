param(
  [string]$Version = '',
  [string]$Setup = '',
  [string]$OutDir = '',
  [string]$InstallerUrl = '',
  [string]$ReleaseDate = '2026-12-30'
)
# 生成可提交到 microsoft/winget-pkgs 的三段式清单（版本 / 安装器 / zh-CN 语言），并打成 zip 作为 Release 附件。
# 说明：本脚本只生成清单包，不会自动向 winget 社区仓库提交 PR；安装包尚未做受信任代码签名，
# 提交到 winget-pkgs 前建议先配置签名证书（见 README 的“代码签名”章节）。
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not $Version) { $Version = ([IO.File]::ReadAllText((Join-Path $root 'VERSION'))).Trim() }
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "版本号格式无效：$Version" }
if (-not $Setup) { $Setup = Join-Path $root "dist\TianGong-Workbench-v$Version-Setup.exe" }
$Setup = [IO.Path]::GetFullPath($Setup)
if (-not (Test-Path -LiteralPath $Setup)) { throw "找不到安装包：$Setup" }
if (-not $OutDir) { $OutDir = Join-Path $root 'dist' }
$OutDir = [IO.Path]::GetFullPath($OutDir)
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
if (-not $InstallerUrl) {
  $InstallerUrl = "https://github.com/dream07218/tiangong-workbench/releases/download/v$Version/TianGong-Workbench-v$Version-Setup.exe"
}
$sha = (Get-FileHash -LiteralPath $Setup -Algorithm SHA256).Hash.ToLowerInvariant()
$utf8 = New-Object System.Text.UTF8Encoding($false)

$id = 'TianGong.Workbench'
$pkg = Join-Path $OutDir "winget\manifests\t\TianGong\Workbench\$Version"
if (Test-Path -LiteralPath $pkg) { Remove-Item -LiteralPath $pkg -Recurse -Force }
New-Item -ItemType Directory -Force -Path $pkg | Out-Null

$versionYaml = @"
# yaml-language-server: `$schema=https://aka.ms/winget-manifest.version.1.6.0.schema.json
PackageIdentifier: $id
PackageVersion: $Version
DefaultLocale: zh-CN
ManifestType: version
ManifestVersion: 1.6.0
"@

$installerYaml = @"
# yaml-language-server: `$schema=https://aka.ms/winget-manifest.installer.1.6.0.schema.json
PackageIdentifier: $id
PackageVersion: $Version
InstallerLocale: zh-CN
InstallerType: exe
Scope: user
InstallModes:
  - interactive
  - silent
InstallerSwitches:
  Silent: --silent-install "%LOCALAPPDATA%\Programs\TianGong" --no-desktop
  SilentWithProgress: --silent-install "%LOCALAPPDATA%\Programs\TianGong" --no-desktop
UpgradeBehavior: install
ReleaseDate: $ReleaseDate
Installers:
  - Architecture: x64
    InstallerUrl: $InstallerUrl
    InstallerSha256: $sha
AppsAndFeaturesEntries:
  - DisplayName: 天工工作台
    Publisher: 天工工作台项目组
    DisplayVersion: $Version
ManifestType: installer
ManifestVersion: 1.6.0
"@

$localeYaml = @"
# yaml-language-server: `$schema=https://aka.ms/winget-manifest.defaultLocale.1.6.0.schema.json
PackageIdentifier: $id
PackageVersion: $Version
PackageLocale: zh-CN
Publisher: 天工工作台项目组
PublisherUrl: https://github.com/dream07218/tiangong-workbench
PublisherSupportUrl: https://github.com/dream07218/tiangong-workbench/issues
PackageName: 天工工作台
PackageUrl: https://github.com/dream07218/tiangong-workbench
License: MIT
LicenseUrl: https://github.com/dream07218/tiangong-workbench/blob/main/LICENSE
Copyright: "Copyright (c) 2026 天工工作台项目组"
ShortDescription: 现代 Windows 桌面自动化工作台，支持脚本编辑与解释执行、键鼠录制、定时任务、原生小工具与界面定制。
Description: |
  天工工作台是一款面向 Windows 10/11 的现代桌面自动化套件（.NET Framework 4 / WPF 单文件主程序）。
  内置 Q 脚本编辑器和解释引擎，提供键鼠录制、定时任务、连点器、屏幕标尺、颜色拾取、剪贴板整理等原生工具，
  并支持主题、强调色、底纹、品牌字样与侧栏宽度等界面个性化定制。
  安装包内置官方脚本库与使用说明，支持普通用户安装、静默安装、升级与修复安装，默认不请求管理员权限。
Moniker: tiangong
Tags:
  - automation
  - macro
  - script
  - productivity
  - windows
  - qscript
ReleaseNotesUrl: https://github.com/dream07218/tiangong-workbench/releases/tag/v$Version
ManifestType: locale
ManifestVersion: 1.6.0
"@

[IO.File]::WriteAllText((Join-Path $pkg "$id.yaml"), $versionYaml.Replace("`r`n", "`n") + "`n", $utf8)
[IO.File]::WriteAllText((Join-Path $pkg "$id.installer.yaml"), $installerYaml.Replace("`r`n", "`n") + "`n", $utf8)
[IO.File]::WriteAllText((Join-Path $pkg "$id.locale.zh-CN.yaml"), $localeYaml.Replace("`r`n", "`n") + "`n", $utf8)

# 确定性 zip（固定时间戳、按路径排序），便于和 Release 资产核对
$zipPath = Join-Path $OutDir "TianGong-Workbench-v$Version-winget.zip"
if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$manifestRoot = Join-Path $OutDir 'winget'
$fs = [IO.File]::Create($zipPath)
try {
  $za = New-Object IO.Compression.ZipArchive($fs, [IO.Compression.ZipArchiveMode]::Create, $true)
  try {
    $files = Get-ChildItem -LiteralPath $manifestRoot -Recurse -File | Sort-Object FullName
    $base = [IO.Path]::GetFullPath($manifestRoot).TrimEnd('\') + '\'
    foreach ($f in $files) {
      $rel = ([IO.Path]::GetFullPath($f.FullName)).Substring($base.Length).Replace('\', '/')
      $entry = $za.CreateEntry($rel, [IO.Compression.CompressionLevel]::Optimal)
      $entry.LastWriteTime = [DateTimeOffset]::new(1980, 1, 1, 0, 0, 0, [TimeSpan]::Zero)
      $out = $entry.Open()
      try {
        $bytes = [IO.File]::ReadAllBytes($f.FullName)
        $out.Write($bytes, 0, $bytes.Length)
      } finally { $out.Dispose() }
    }
  } finally { $za.Dispose() }
} finally { $fs.Dispose() }

$zipHash = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
Write-Host ("winget 清单目录: {0}" -f $pkg)
Write-Host ("winget 清单包: {0} ({1} 字节)" -f $zipPath, (Get-Item -LiteralPath $zipPath).Length)
Write-Host ("winget 清单包 SHA256: {0}" -f $zipHash)
Write-Host ("安装包 SHA256: {0}" -f $sha)
