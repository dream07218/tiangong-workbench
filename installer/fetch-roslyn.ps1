# Pinned Roslyn compiler (deterministic builds).
# Microsoft.Net.Compilers 3.11.0 is the last 3.x package that runs on .NET Framework 4.x (csc.exe).
# The legacy %WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe does not support /deterministic.
param(
  [string]$CacheRoot = (Join-Path $env:LOCALAPPDATA 'TianGongTools'),
  [string]$SourceZip = ''
)

$ErrorActionPreference = 'Stop'
$version = '3.11.0'
$expectedSha = 'e4a540a9cb41d15e6e1cc05fa2cadb847454df9ebe49d683cded2780506ef880'
$url = "https://www.nuget.org/api/v2/package/Microsoft.Net.Compilers/$version"

$target = Join-Path $CacheRoot "roslyn-$version"
$csc = Join-Path $target 'tools\csc.exe'
if (Test-Path -LiteralPath $csc) {
  Write-Host "使用已缓存的 Roslyn $version：$target"
  Write-Output $csc
  exit 0
}

New-Item -ItemType Directory -Force -Path $CacheRoot | Out-Null
$zip = Join-Path $CacheRoot "Microsoft.Net.Compilers.$version.nupkg"
if ($SourceZip) {
  if (-not (Test-Path -LiteralPath $SourceZip)) { throw "找不到 -SourceZip 指定的文件：$SourceZip" }
  $zip = $SourceZip
}

function Get-Sha256([string]$path) {
  return (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
}

if (-not (Test-Path -LiteralPath $zip)) {
  Write-Host "下载 Roslyn $version：$url"
  [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
  Invoke-WebRequest -Uri $url -OutFile $zip -UseBasicParsing
}
$actual = Get-Sha256 $zip
if ($actual -ne $expectedSha) {
  throw "Roslyn 包 SHA256 校验失败：期望 $expectedSha，实际 $actual（$zip）"
}

if (Test-Path -LiteralPath $target) { Remove-Item -LiteralPath $target -Recurse -Force }
$extract = Join-Path $CacheRoot ("roslyn-$version.tmp-" + [guid]::NewGuid().ToString('N'))
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::ExtractToDirectory($zip, $extract)
Move-Item -LiteralPath $extract -Destination $target
if (-not (Test-Path -LiteralPath $csc)) { throw "Roslyn 解压后缺少 tools\csc.exe：$target" }
Write-Host "Roslyn $version 已校验并解压到 $target"
Write-Output $csc
