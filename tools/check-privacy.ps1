# 公开仓库脱敏门禁：扫描提交/工作区中的本机用户目录、个人邮箱、手机号、访问令牌与运行环境用户名/计算机名。
# 发现疑似隐私信息时返回退出码 1；不输出敏感原文，只报告文件、行号与规则名。
param(
  [string]$Root = ''
)
$ErrorActionPreference = 'Stop'
if (-not $Root) { $Root = Split-Path -Parent $PSScriptRoot }
$rootFull = [IO.Path]::GetFullPath($Root).TrimEnd('\', '/')

$excludeDirs = @('.git', 'dist', 'dist-again', 'dist-e2e', 'bin', 'obj', 'node_modules')
$textExt = @('.md', '.txt', '.yml', '.yaml', '.ps1', '.py', '.cs', '.json', '.xml', '.manifest', '.cmd', '.bat', '.q', '.bak', '.tsv', '.ini', '.config', '.gitignore', '.gitattributes', '.csv')
$rules = @(
  @{ Name = 'Windows 用户目录'; Pattern = '(?i)[A-Z]:[\\/]+Users[\\/]+(?!Public\b|Default\b|Default User\b|All Users\b|WDAGUtilityAccount\b)[^\\/\s"''<>:\r\n]+' },
  @{ Name = 'Unix 用户目录'; Pattern = '(?i)(?<![\w.])/(?:home|Users)/(?!Shared\b|Public\b|runner\b|ubuntu\b|user\b|username\b|yourname\b|example\b)[A-Za-z0-9._-]+/' },
  @{ Name = '电子邮箱'; Pattern = '[A-Za-z0-9._%+-]+@(?!example\.(?:com|org|net)\b)[A-Za-z0-9.-]+\.[A-Za-z]{2,}' },
  @{ Name = '手机号'; Pattern = '(?<![0-9A-Fa-f])1[3-9]\d{9}(?![0-9A-Fa-f])' },
  @{ Name = 'GitHub 令牌'; Pattern = '(?:gh[pousr]_[A-Za-z0-9]{30,}|github_pat_[A-Za-z0-9_]{30,})' },
  @{ Name = '云访问密钥'; Pattern = 'AKIA[0-9A-Z]{16}' },
  @{ Name = '私钥文件内容'; Pattern = '-----BEGIN [A-Z ]*PRIVATE KEY-----' }
)

$envNeedles = @()
$genericUsers = @('runner', 'runneradmin', 'user', 'admin', 'administrator', 'root', 'ubuntu', 'public', 'default')
foreach ($candidate in @($env:USERNAME, $env:USER, $env:COMPUTERNAME)) {
  if ($candidate -and $candidate.Length -ge 4 -and ($genericUsers -notcontains $candidate.ToLowerInvariant()) -and ($envNeedles -notcontains $candidate)) { $envNeedles += $candidate }
}

function Get-TextOrNull([string]$path) {
  $bytes = [IO.File]::ReadAllBytes($path)
  if ($bytes.Length -eq 0 -or $bytes.Length -gt 4MB) { return $null }
  # 二进制文件跳过（UTF-16 BOM 除外）
  if ($bytes.Length -ge 2 -and (($bytes[0] -eq 0xFF -and $bytes[1] -eq 0xFE) -or ($bytes[0] -eq 0xFE -and $bytes[1] -eq 0xFF))) {
    $enc = if ($bytes[0] -eq 0xFF) { [Text.Encoding]::Unicode } else { [Text.Encoding]::BigEndianUnicode }
    return $enc.GetString($bytes, 2, $bytes.Length - 2)
  }
  $probe = [Math]::Min($bytes.Length, 4096)
  for ($i = 0; $i -lt $probe; $i++) { if ($bytes[$i] -eq 0) { return $null } }
  $utf8Strict = New-Object System.Text.UTF8Encoding($false, $true)
  try {
    $offset = if ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) { 3 } else { 0 }
    return $utf8Strict.GetString($bytes, $offset, $bytes.Length - $offset)
  } catch {
    return [Text.Encoding]::GetEncoding(936).GetString($bytes)
  }
}

$files = Get-ChildItem -LiteralPath $rootFull -Recurse -File | Where-Object {
  $rel = $_.FullName.Substring($rootFull.Length).TrimStart('\', '/')
  $parts = $rel -split '[\\/]'
  $excluded = $false
  foreach ($p in $parts[0..([Math]::Max(0, $parts.Length - 2))]) { if ($excludeDirs -contains $p.ToLowerInvariant()) { $excluded = $true; break } }
  if ($excluded) { return $false }
  $ext = $_.Extension.ToLowerInvariant()
  if ($textExt -contains $ext) { return $true }
  if ($ext -eq '' -and $_.Length -le 1MB) { return $true }
  return $false
}

$hits = New-Object System.Collections.Generic.List[string]
foreach ($f in $files) {
  $rel = $f.FullName.Substring($rootFull.Length).TrimStart('\', '/')
  $text = Get-TextOrNull $f.FullName
  if ($null -eq $text) { continue }
  $lines = $text -split "`r?`n"
  for ($ln = 0; $ln -lt $lines.Length; $ln++) {
    $line = $lines[$ln]
    if (-not $line) { continue }
    foreach ($r in $rules) {
      if ([regex]::IsMatch($line, $r.Pattern)) {
        $hits.Add(("{0}:{1} [{2}]" -f $rel, ($ln + 1), $r.Name))
      }
    }
    foreach ($needle in $envNeedles) {
      if ($line.IndexOf($needle, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
        $hits.Add(("{0}:{1} [运行环境用户名/计算机名]" -f $rel, ($ln + 1)))
      }
    }
  }
}

if ($hits.Count -gt 0) {
  Write-Host "隐私脱敏检查失败：发现 $($hits.Count) 处疑似隐私信息（仅显示位置与规则，不输出原文）："
  $hits | Select-Object -First 80 | ForEach-Object { Write-Host ("  - " + $_) }
  if ($hits.Count -gt 80) { Write-Host ("  ... 其余 {0} 处省略" -f ($hits.Count - 80)) }
  exit 1
}
Write-Host ("隐私脱敏检查通过：已扫描 {0} 个文本文件，未发现本机路径、邮箱、手机号、令牌或运行环境用户名/计算机名。" -f $files.Count)
exit 0
