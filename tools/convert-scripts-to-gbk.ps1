$ErrorActionPreference = 'Stop'
$root = Join-Path (Split-Path $PSScriptRoot -Parent) '脚本库'
$gbk = [Text.Encoding]::GetEncoding(936)
$utf8 = New-Object Text.UTF8Encoding($false)
$count = 0
Get-ChildItem -LiteralPath $root -Recurse -File | Where-Object { $_.Extension -in '.Q', '.bak' } | ForEach-Object {
  $text = [IO.File]::ReadAllText($_.FullName, $utf8)
  [IO.File]::WriteAllText($_.FullName, $text, $gbk)
  $count++
}
Write-Host "已转换 $count 个脚本为 GBK 编码。"
