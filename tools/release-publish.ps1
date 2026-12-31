# Release 发布阶段：校验下载的构建资产 → 不可变发布门禁（已存在 Release 只读复核/同提交 tag-only 用 --verify-tag 补建）→
# 创建 GitHub Release → 远端资产大小、SHA256 与说明正文复核。绝不覆盖已存在资产或移动标签。
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location -LiteralPath $root

$v = "$($env:VERSION)".Trim()
if ($v -notmatch '^\d+\.\d+\.\d+$') { throw "VERSION 无效：$v" }
$tag = "v$v"
$repo = if ($env:GH_REPO) { $env:GH_REPO } else { 'dream07218/tiangong-workbench' }
$targetSha = "$($env:TARGET_SHA)".Trim()
if (-not $targetSha) { throw '缺少 TARGET_SHA。' }
$setupName = "TianGong-Workbench-v$v-Setup.exe"
$wingetName = "TianGong-Workbench-v$v-winget.zip"
$dist = Join-Path $root 'dist'
$setupPath = Join-Path $dist $setupName
$wingetPath = Join-Path $dist $wingetName
$sumsPath = Join-Path $dist 'SHA256SUMS.txt'
$notesPath = Join-Path $dist 'release-notes.md'
foreach ($f in @($setupPath, $sumsPath, $wingetPath, $notesPath)) {
  if (-not (Test-Path -LiteralPath $f)) { throw "发布产物缺少文件：$f" }
}
$setupHash = (Get-FileHash -LiteralPath $setupPath -Algorithm SHA256).Hash.ToLowerInvariant()
$setupSize = [int64](Get-Item -LiteralPath $setupPath).Length
$wingetHash = (Get-FileHash -LiteralPath $wingetPath -Algorithm SHA256).Hash.ToLowerInvariant()
$wingetSize = [int64](Get-Item -LiteralPath $wingetPath).Length
$sumsHash = (Get-FileHash -LiteralPath $sumsPath -Algorithm SHA256).Hash.ToLowerInvariant()
$sumsSize = [int64](Get-Item -LiteralPath $sumsPath).Length
$sums = [IO.File]::ReadAllText($sumsPath, [Text.Encoding]::UTF8)
if ($sums -notmatch (([regex]::Escape($setupHash)) + '\s+' + [regex]::Escape($setupName))) { throw 'SHA256SUMS.txt 未记录正确的安装包哈希。' }
$notes = [IO.File]::ReadAllText($notesPath, [Text.Encoding]::UTF8)
if ($notes -match '\{\{[A-Z_]+\}\}' -or $notes.Length -lt 200 -or $notes -notmatch [regex]::Escape($setupHash)) { throw 'release-notes.md 内容不完整或与安装包哈希不一致。' }
$tmp = Join-Path $env:RUNNER_TEMP ('tg_winget_check_' + [guid]::NewGuid().ToString('N'))
try {
  Expand-Archive -LiteralPath $wingetPath -DestinationPath $tmp -Force
  $files = @(Get-ChildItem -LiteralPath $tmp -Recurse -File)
  if ($files.Count -ne 3) { throw "winget 清单包应恰好包含 3 个文件，实际 $($files.Count)" }
  $verDir = Join-Path $tmp "manifests\t\TianGong\Workbench\$v"
  if (-not (Test-Path -LiteralPath $verDir)) { throw 'winget 清单包缺少当前版本目录' }
  $all = ($files | ForEach-Object { $_.FullName }) -join "`n"
  if ($all -notmatch [regex]::Escape("Workbench\$v")) { throw 'winget 清单包包含其他版本目录' }
} finally { Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue }
Write-Host "发布资产复核通过：$setupName ($setupSize 字节, $setupHash)"

$prevNative = $PSNativeCommandUseErrorActionPreference
$PSNativeCommandUseErrorActionPreference = $false
function Invoke-GhApi([string]$endpoint) {
  $text = @(& gh api $endpoint 2>$null) -join "`n"
  return @{ Exit = $LASTEXITCODE; Text = $text }
}
function Resolve-TagCommit([string]$refText) {
  $ref = $refText | ConvertFrom-Json
  $sha = $ref.object.sha
  if ($ref.object.type -eq 'tag') {
    $tagObj = Invoke-GhApi "repos/$repo/git/tags/$($ref.object.sha)"
    if ($tagObj.Exit -ne 0) { throw "无法解析附注标签 $tag" }
    $sha = ($tagObj.Text | ConvertFrom-Json).object.sha
  }
  return $sha
}
try {
  $relRes = Invoke-GhApi "repos/$repo/releases/tags/$tag"
  if ($relRes.Exit -eq 0 -and $relRes.Text.Trim().Length -gt 0) {
    $rel = $relRes.Text | ConvertFrom-Json
    if ($rel.draft) { throw "检测到草稿状态 Release $tag：草稿属于未完成发布，拒绝静默跳过并保持绿灯；请人工发布或删除草稿后重跑。" }
    $refRes = Invoke-GhApi "repos/$repo/git/ref/tags/$tag"
    if ($refRes.Exit -ne 0) { throw "Release $tag 存在但对应 tag 不存在，状态不一致。" }
    $commitSha = Resolve-TagCommit $refRes.Text
    if ($commitSha -ne $targetSha) { throw "Release $tag 已存在且指向提交 $commitSha，与当前提交 $targetSha 不一致；按不可变发布策略拒绝覆盖或移动标签，请提升 VERSION。" }
    $mode = 'verify_existing'
    Write-Host "Release $tag 已存在且指向当前提交：转入只读复核，不覆盖资产、不移动标签、不改写说明。"
  } else {
    $refRes = Invoke-GhApi "repos/$repo/git/ref/tags/$tag"
    if ($refRes.Exit -ne 0) {
      $mode = 'create'
      Write-Host "Release 与 tag 均不存在：将新建 $tag。"
    } else {
      $commitSha = Resolve-TagCommit $refRes.Text
      if ($commitSha -ne $targetSha) { throw "tag $tag 已存在但指向提交 $commitSha（当前提交 $targetSha）：可能是上次发布中断遗留的旧标签，拒绝移动不可变标签。" }
      $mode = 'recover_tag'
      Write-Host "tag $tag 已存在且指向当前提交但 Release 缺失：按 --verify-tag 仅补建缺失的 Release。"
    }
  }

  if ($mode -ne 'verify_existing') {
    $assets = @($setupPath, $sumsPath, $wingetPath)
    foreach ($a in $assets) { if (-not (Test-Path -LiteralPath $a)) { throw "缺少发布资产：$a" } }
    if ($mode -eq 'recover_tag') {
      & gh release create $tag @assets --verify-tag --title "天工工作台 v$v" --notes-file $notesPath --latest
    } else {
      & gh release create $tag @assets --target $targetSha --title "天工工作台 v$v" --notes-file $notesPath --latest
    }
    $createExit = $LASTEXITCODE
    $viewRes = Invoke-GhApi "repos/$repo/releases/tags/$tag"
    if ($createExit -ne 0) {
      if ($viewRes.Exit -eq 0 -and $viewRes.Text.Trim().Length -gt 0) {
        $relNow = $viewRes.Text | ConvertFrom-Json
        if (-not $relNow.draft -and $relNow.tag_name -eq $tag) {
          Write-Host "gh release create 返回退出码 $createExit，但 Release $tag 已实际创建，继续执行远端资产完整性复核。"
        } else { throw "gh release create 失败（退出码 $createExit）" }
      } else { throw "gh release create 失败（退出码 $createExit）" }
    } else {
      Write-Host 'gh release create 成功（退出码 0）。'
    }
  }

  $finalRes = Invoke-GhApi "repos/$repo/releases/tags/$tag"
  if ($finalRes.Exit -ne 0 -or $finalRes.Text.Trim().Length -eq 0) { throw "无法读取 Release $tag：发布未成功或无权访问。" }
  $rel = $finalRes.Text | ConvertFrom-Json
  if ($rel.draft) { throw "Release $tag 仍是草稿状态。" }
  if ($rel.tag_name -ne $tag) { throw "Release tag_name 不匹配：$($rel.tag_name)" }
  $expected = @{
    $setupName = @{ Sha = $setupHash; Size = $setupSize }
    'SHA256SUMS.txt' = @{ Sha = $sumsHash; Size = $sumsSize }
    $wingetName = @{ Sha = $wingetHash; Size = $wingetSize }
  }
  $remoteAssets = @($rel.assets)
  if ($remoteAssets.Count -ne $expected.Count) { throw "Release $tag 资产数量异常：期望 $($expected.Count) 个，实际 $($remoteAssets.Count) 个。" }
  foreach ($name in $expected.Keys) {
    $asset = @($remoteAssets | Where-Object { $_.name -eq $name })
    if ($asset.Count -ne 1) { throw "Release $tag 缺少资产或存在重名：$name" }
    $a = $asset[0]
    if ($a.state -ne 'uploaded') { throw "资产 $name 状态不是 uploaded：$($a.state)" }
    if ([int64]$a.size -ne $expected[$name].Size) { throw "资产 $name 大小不一致：远端 $($a.size) 本地 $($expected[$name].Size)" }
    $expectedDigest = 'sha256:' + $expected[$name].Sha
    if (-not $a.digest -or $a.digest.ToLowerInvariant() -ne $expectedDigest) { throw "资产 $name 的 GitHub digest 与本机 SHA256 不一致：远端 $($a.digest) 期望 $expectedDigest" }
    Write-Host "资产复核通过：$name size=$($a.size) digest=$($a.digest)"
  }
  $body = [string]$rel.body
  if ($body.Length -lt 200) { throw 'Release 说明正文异常偏短。' }
  if ($body -match '\{\{[A-Z_]+\}\}') { throw 'Release 说明仍含未替换占位符。' }
  if ($body -notmatch [regex]::Escape($setupHash)) { throw 'Release 说明未包含正确的安装包 SHA256。' }
  Write-Host "Release 远端复核通过：$($rel.html_url)（模式 $mode）"
} finally {
  $PSNativeCommandUseErrorActionPreference = $prevNative
}
exit 0
