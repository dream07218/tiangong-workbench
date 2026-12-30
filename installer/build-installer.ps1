param(
  [string]$Version = '4.0.0',
  [string]$OutDir = ''
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not $OutDir) { $OutDir = Join-Path $root 'dist' }
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

$fw = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319'
$wpf = Join-Path $fw 'WPF'
$csc = Join-Path $fw 'csc.exe'
$src = Join-Path $root '源码\现代界面'
$icon = Join-Path $src 'app.ico'

# 1. 从源码构建主程序（asInvoker + 版本资源）
$mainExe = Join-Path $root '天工工作台.exe'
$appArgs = @(
  '/nologo', '/codepage:65001', '/target:winexe', '/platform:anycpu', '/optimize+',
  "/win32icon:$icon", "/win32manifest:$(Join-Path $src 'app_modern.manifest')",
  "/r:$wpf\PresentationCore.dll", "/r:$wpf\PresentationFramework.dll", "/r:$wpf\WindowsBase.dll",
  "/r:$fw\System.Xaml.dll", "/r:$fw\System.Web.Extensions.dll",
  "/r:$fw\System.Windows.Forms.dll", "/r:$fw\System.Drawing.dll",
  "/out:$mainExe"
)
$cs = Get-ChildItem -LiteralPath $src -Filter '*.cs' | ForEach-Object { $_.FullName }
& $csc @appArgs @cs
if ($LASTEXITCODE -ne 0) { throw '主程序编译失败' }

# 2. 准备载荷：主程序 + 使用说明 + 脚本库（转为 GBK/CRLF 的运行时编码）
$stage = Join-Path $env:TEMP ('tg_payload_' + [guid]::NewGuid().ToString('N'))
$stageApp = Join-Path $stage 'app'
New-Item -ItemType Directory -Force -Path $stageApp | Out-Null
Copy-Item -LiteralPath $mainExe -Destination (Join-Path $stageApp '天工工作台.exe') -Force
Copy-Item -LiteralPath (Join-Path $root '使用说明.md') -Destination (Join-Path $stageApp '使用说明.md') -Force
Copy-Item -LiteralPath (Join-Path $root '脚本库') -Destination (Join-Path $stageApp '脚本库') -Recurse -Force
$gbk = [Text.Encoding]::GetEncoding(936)
Get-ChildItem -LiteralPath (Join-Path $stageApp '脚本库') -Recurse -File |
  Where-Object { $_.Extension -in '.Q', '.bak' } | ForEach-Object {
    $text = [IO.File]::ReadAllText($_.FullName, [Text.Encoding]::UTF8)
    [IO.File]::WriteAllText($_.FullName, $text, $gbk)
  }
$payload = Join-Path $PSScriptRoot 'payload.zip'
& python (Join-Path $PSScriptRoot 'pack_payload.py') $stageApp $payload
if ($LASTEXITCODE -ne 0) { throw '载荷打包失败' }
Remove-Item -LiteralPath $stage -Recurse -Force

# 3. 编译精简卸载程序与安装程序
$refs = @(
  "/r:$fw\System.Windows.Forms.dll", "/r:$fw\System.Drawing.dll",
  "/r:$fw\System.IO.Compression.dll", "/r:$fw\System.IO.Compression.FileSystem.dll",
  "/r:$fw\System.Core.dll"
)
$common = @(
  '/nologo', '/codepage:65001', '/target:winexe', '/platform:anycpu', '/optimize+',
  "/win32icon:$icon", "/win32manifest:$(Join-Path $PSScriptRoot 'setup.manifest')"
) + $refs
$source = Join-Path $PSScriptRoot 'Installer.cs'
$uninstaller = Join-Path $PSScriptRoot 'uninstaller.exe'
& $csc @common '/define:UNINSTALLER_BUILD' "/out:$uninstaller" $source
if ($LASTEXITCODE -ne 0) { throw '卸载程序编译失败' }

$setup = Join-Path $OutDir ("TianGong-Workbench-v$Version-Setup.exe")
& $csc @common "/resource:$payload,payload.zip" "/resource:$uninstaller,uninstaller.bin" "/out:$setup" $source
if ($LASTEXITCODE -ne 0) { throw '安装程序编译失败' }

$hash = (Get-FileHash -LiteralPath $setup -Algorithm SHA256).Hash.ToLowerInvariant()
Write-Host ("构建完成: {0} ({1} 字节)" -f $setup, (Get-Item -LiteralPath $setup).Length)
Write-Host ("SHA256: {0}" -f $hash)
Write-Host ("主程序 SHA256: {0}" -f (Get-FileHash -LiteralPath $mainExe -Algorithm SHA256).Hash)
