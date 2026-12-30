param(
  [string]$CscPath = '',
  [string]$SourceZip = $env:TG_ROSLYN_ZIP
)
# 仅重新编译主程序，输出到仓库根目录的 天工工作台.exe。
# 完整安装包构建请使用 installer\build-installer.ps1。
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$tmp = Join-Path $env:TEMP ('tg_apponly_' + [guid]::NewGuid().ToString('N'))
try {
  & (Join-Path $root 'installer\build-installer.ps1') -AppOnly -OutDir $tmp -CscPath $CscPath -SourceZip $SourceZip
  $built = Join-Path $tmp '天工工作台.exe'
  if (-not (Test-Path -LiteralPath $built)) { throw '未生成主程序。' }
  $target = Join-Path $root '天工工作台.exe'
  Copy-Item -LiteralPath $built -Destination $target -Force
  $hash = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash.ToLowerInvariant()
  Write-Host ("已更新 {0}" -f $target)
  Write-Host ("SHA256: {0}" -f $hash)
}
finally {
  try { if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp -Recurse -Force } } catch { }
}
