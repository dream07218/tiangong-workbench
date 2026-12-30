# 将脚本库中的 .Q / .bak 统一转为 GBK + CRLF（供不使用 .gitattributes 检出或手工拷贝后运行）。
# 自动识别 UTF-8 与 GBK：已经是 GBK 的文件只规范换行，不会被二次转码弄乱。
$ErrorActionPreference = 'Stop'
$root = Join-Path (Split-Path $PSScriptRoot -Parent) '脚本库'
$gbk = [Text.Encoding]::GetEncoding(936)
$utf8Strict = New-Object System.Text.UTF8Encoding($false, $true)
$converted = 0
$normalized = 0
Get-ChildItem -LiteralPath $root -Recurse -File | Where-Object { $_.Extension -in '.Q', '.bak' } | ForEach-Object {
  $bytes = [IO.File]::ReadAllBytes($_.FullName)
  $hasBom = ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF)
  $isUtf8 = $true
  try {
    if ($hasBom) { $text = $utf8Strict.GetString($bytes, 3, $bytes.Length - 3) }
    else { $text = $utf8Strict.GetString($bytes) }
  } catch {
    $isUtf8 = $false
    $text = $gbk.GetString($bytes)
    if ($text.Length -gt 0 -and $text[0] -eq [char]0xFEFF) { $text = $text.Substring(1) }
  }
  $newText = $text.Replace("`r`n", "`n").Replace("`r", "`n").Replace("`n", "`r`n")
  $newBytes = $gbk.GetBytes($newText)
  if ($isUtf8) { $converted++ } else { $normalized++ }
  if ([Convert]::ToBase64String($bytes) -ne [Convert]::ToBase64String($newBytes)) {
    [IO.File]::WriteAllBytes($_.FullName, $newBytes)
  }
}
Write-Host "脚本编码处理完成：UTF-8 转 GBK $converted 个，已是 GBK 仅规范换行 $normalized 个。"
