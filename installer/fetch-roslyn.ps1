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

function Get-Sha256([string]$path) {
  return (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
}

if (Test-Path -LiteralPath $csc) {
  $marker = Join-Path $target 'csc.sha256'
  $cacheOk = $false
  if (Test-Path -LiteralPath $marker) {
    try {
      $want = ([IO.File]::ReadAllText($marker)).Trim().ToLowerInvariant()
      $got = Get-Sha256 $csc
      $cacheOk = ($want.Length -eq 64 -and $want -eq $got)
    } catch { $cacheOk = $false }
  }
  if ($cacheOk) {
    Write-Host "使用已缓存的 Roslyn $version（csc.exe SHA256 校验通过）：$target"
    Write-Output $csc
    exit 0
  }
  Write-Host "检测到 Roslyn 缓存缺失校验标记或 csc.exe 被修改，重新解压校验..."
  try { Remove-Item -LiteralPath $target -Recurse -Force } catch { }
}

New-Item -ItemType Directory -Force -Path $CacheRoot | Out-Null
$zip = Join-Path $CacheRoot "Microsoft.Net.Compilers.$version.nupkg"
if ($SourceZip) {
  if (-not (Test-Path -LiteralPath $SourceZip)) { throw "找不到 -SourceZip 指定的文件：$SourceZip" }
  $zip = $SourceZip
}

if (-not (Test-Path -LiteralPath $zip)) {
  Write-Host "下载 Roslyn $version：$url"
  [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
  $downloaded = $false
  for ($attempt = 1; $attempt -le 3; $attempt++) {
    try {
      Invoke-WebRequest -Uri $url -OutFile $zip -UseBasicParsing -TimeoutSec 120
      $downloaded = $true
      break
    } catch {
      Write-Host ("下载失败（第 {0}/3 次）：{1}" -f $attempt, $_.Exception.Message)
      try { if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force } } catch { }
      if ($attempt -lt 3) { Start-Sleep -Seconds (2 * $attempt) }
    }
  }
  if (-not $downloaded) { throw "下载 Roslyn $version 失败，请检查网络后重试。" }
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
[IO.File]::WriteAllText((Join-Path $target 'csc.sha256'), (Get-Sha256 $csc), [Text.Encoding]::ASCII)
Write-Host "Roslyn $version 已校验并解压到 $target（已记录 csc.exe SHA256）"
Write-Output $csc
