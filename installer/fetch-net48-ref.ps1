# Pinned .NET Framework 4.8 reference assemblies (cross-machine reproducible builds).
# 不使用本机 GAC/运行时程序集，也不读取 csc.rsp 默认引用，确保不同 Windows 机器编译出相同二进制。
param(
  [string]$CacheRoot = (Join-Path $env:LOCALAPPDATA 'TianGongTools'),
  [string]$SourceZip = ''
)

$ErrorActionPreference = 'Stop'
$version = '1.0.3'
$expectedSha = '8a7e348538e7eb91351696911689f49e3d4f63f8bab517432bbe159b8b1104a2'
$url = "https://www.nuget.org/api/v2/package/Microsoft.NETFramework.ReferenceAssemblies.net48/$version"

$target = Join-Path $CacheRoot "net48-ref-$version"
$refDir = Join-Path $target 'build\.NETFramework\v4.8'
$marker = Join-Path $target 'refset.sha256'
$required = @(
  'mscorlib.dll', 'System.dll', 'System.Core.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll',
  'System.Web.Extensions.dll', 'System.Management.dll', 'System.IO.Compression.dll',
  'System.IO.Compression.FileSystem.dll', 'WindowsBase.dll', 'PresentationCore.dll',
  'PresentationFramework.dll', 'System.Xaml.dll', 'System.Configuration.dll', 'Microsoft.CSharp.dll',
  'UIAutomationProvider.dll', 'UIAutomationTypes.dll', 'System.Xml.dll', 'System.Xml.Linq.dll',
  'System.Web.dll', 'System.Runtime.Serialization.dll'
)

function Get-Sha256([string]$path) {
  return (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
}

function Get-RefSetHash([string]$dir) {
  $lines = New-Object System.Collections.Generic.List[string]
  foreach ($name in ($required | Sort-Object)) {
    $p = Join-Path $dir $name
    if (-not (Test-Path -LiteralPath $p)) { return '' }
    $lines.Add($name + '=' + (Get-Sha256 $p))
  }
  $text = ($lines -join "`n") + "`n"
  $sha = [Security.Cryptography.SHA256]::Create()
  try {
    $bytes = $sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($text))
    return (($bytes | ForEach-Object { $_.ToString('x2') }) -join '')
  } finally { $sha.Dispose() }
}

if (Test-Path -LiteralPath $refDir) {
  if (Test-Path -LiteralPath $marker) {
    try {
      $want = ([IO.File]::ReadAllText($marker)).Trim().ToLowerInvariant()
      $got = Get-RefSetHash $refDir
      if ($want.Length -eq 64 -and $want -eq $got) {
        Write-Host "使用已缓存的 .NET Framework 4.8 参考程序集 $version（引用集哈希校验通过）：$refDir"
        Write-Output $refDir
        exit 0
      }
    } catch { }
  }
  Write-Host '检测到 .NET Framework 参考程序集缓存缺失校验标记或被修改，重新解压校验...'
  try { Remove-Item -LiteralPath $target -Recurse -Force } catch { }
}

New-Item -ItemType Directory -Force -Path $CacheRoot | Out-Null
$zip = Join-Path $CacheRoot "Microsoft.NETFramework.ReferenceAssemblies.net48.$version.nupkg"
if ($SourceZip) {
  if (-not (Test-Path -LiteralPath $SourceZip)) { throw "找不到 -SourceZip 指定的文件：$SourceZip" }
  $zip = $SourceZip
}

if (-not (Test-Path -LiteralPath $zip)) {
  Write-Host "下载 .NET Framework 4.8 参考程序集 $version：$url"
  [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
  $downloaded = $false
  for ($attempt = 1; $attempt -le 3; $attempt++) {
    try {
      Invoke-WebRequest -Uri $url -OutFile $zip -UseBasicParsing -TimeoutSec 180
      $downloaded = $true
      break
    } catch {
      Write-Host ("下载失败（第 {0}/3 次）：{1}" -f $attempt, $_.Exception.Message)
      try { if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force } } catch { }
      if ($attempt -lt 3) { Start-Sleep -Seconds (2 * $attempt) }
    }
  }
  if (-not $downloaded) { throw "下载 .NET Framework 参考程序集失败，请检查网络后重试。" }
}
$actual = Get-Sha256 $zip
if ($actual -ne $expectedSha) {
  throw "参考程序集包 SHA256 校验失败：期望 $expectedSha，实际 $actual（$zip）"
}

$extract = Join-Path $CacheRoot ("net48-ref-$version.tmp-" + [guid]::NewGuid().ToString('N'))
try {
  Add-Type -AssemblyName System.IO.Compression.FileSystem
  [IO.Compression.ZipFile]::ExtractToDirectory($zip, $extract)
  $extractedRef = Join-Path $extract 'build\.NETFramework\v4.8'
  $setHash = Get-RefSetHash $extractedRef
  if ($setHash.Length -ne 64) { throw '解压后的 .NET Framework 4.8 参考程序集缺少必要文件。' }
  if (Test-Path -LiteralPath $target) { Remove-Item -LiteralPath $target -Recurse -Force }
  Move-Item -LiteralPath $extract -Destination $target
  [IO.File]::WriteAllText($marker, $setHash, [Text.Encoding]::ASCII)
} catch {
  try { if (Test-Path -LiteralPath $extract) { Remove-Item -LiteralPath $extract -Recurse -Force } } catch { }
  throw
}
Write-Host ".NET Framework 4.8 参考程序集 $version 已校验并解压到 $target"
Write-Output $refDir
