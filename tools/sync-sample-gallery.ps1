<#
.SYNOPSIS
  Copies the gallery programs and the recorded answers that the samples bundle into Samples~,
  so the shipped samples never read tests-data at runtime.
    tests-data/gallery/<Group>/<Name>.oui   -> ComponentGallery/Resources/OpenUISamples/ComponentGallery/<Group>/<Name>.txt
    tests-data/gallery/ALL.oui               -> ComponentGallery/Resources/OpenUISamples/ComponentGallery/Showcase.txt
    tests-data/recordings/<slug>.sse.jsonl   -> ChatDemo/Resources/OpenUISamples/ChatDemo/Recordings/<slug>.txt
                                                WorldSpaceTerminal/Resources/OpenUISamples/WorldSpaceTerminal/Recordings/<slug>.txt
  Unity imports .txt as TextAsset (it does not know .oui or .jsonl). Existing .meta files are kept,
  so GUIDs stay stable; copies whose source disappeared are removed with their .meta.
.PARAMETER Check
  Report differences and exit 1 instead of writing (for CI).
#>
param([switch]$Check)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$samples = Join-Path $repo 'Packages/com.naazimsnh02.openui/Samples~'
$utf8 = New-Object System.Text.UTF8Encoding($false)
$script:changes = 0

function Sync-File([string]$src, [string]$dst) {
  $text = [System.IO.File]::ReadAllText($src, $utf8).Replace("`r`n", "`n")
  if ((Test-Path $dst) -and ([System.IO.File]::ReadAllText($dst, $utf8) -ceq $text)) { return }
  $script:changes++
  Write-Host "update $($dst.Substring($repo.Length + 1))"
  if ($Check) { return }
  New-Item -ItemType Directory -Force (Split-Path $dst -Parent) | Out-Null
  [System.IO.File]::WriteAllText($dst, $text, $utf8)
}

function Remove-Stale([string]$dir, [System.Collections.Generic.HashSet[string]]$keep) {
  if (-not (Test-Path $dir)) { return }
  Get-ChildItem $dir -Recurse -File -Filter *.txt | Where-Object { -not $keep.Contains($_.FullName) } | ForEach-Object {
    $script:changes++
    Write-Host "remove $($_.FullName.Substring($repo.Length + 1))"
    if (-not $Check) {
      Remove-Item $_.FullName
      if (Test-Path "$($_.FullName).meta") { Remove-Item "$($_.FullName).meta" }
    }
  }
}

# Gallery programs
$galleryDst = Join-Path $samples 'ComponentGallery/Resources/OpenUISamples/ComponentGallery'
$keep = New-Object 'System.Collections.Generic.HashSet[string]'
$gallerySrc = Join-Path $repo 'tests-data/gallery'
foreach ($f in Get-ChildItem $gallerySrc -Recurse -File -Filter *.oui) {
  $rel = $f.FullName.Substring($gallerySrc.Length + 1)
  if ($rel -eq 'ALL.oui') { $rel = 'Showcase.oui' }
  $dst = Join-Path $galleryDst ([System.IO.Path]::ChangeExtension($rel, '.txt'))
  [void]$keep.Add([System.IO.Path]::GetFullPath($dst))
  Sync-File $f.FullName $dst
}
Remove-Stale $galleryDst $keep

# Recorded answers (real claude-opus-5-5 streams with timing)
foreach ($sample in 'ChatDemo', 'WorldSpaceTerminal') {
  $dstDir = Join-Path $samples "$sample/Resources/OpenUISamples/$sample/Recordings"
  $keep = New-Object 'System.Collections.Generic.HashSet[string]'
  foreach ($f in Get-ChildItem (Join-Path $repo 'tests-data/recordings') -File -Filter *.sse.jsonl) {
    $slug = $f.Name.Substring(0, $f.Name.Length - '.sse.jsonl'.Length)
    $dst = Join-Path $dstDir "$slug.txt"
    [void]$keep.Add([System.IO.Path]::GetFullPath($dst))
    Sync-File $f.FullName $dst
  }
  Remove-Stale $dstDir $keep
}

if ($Check -and $script:changes -gt 0) { Write-Host "sync-sample-gallery: $($script:changes) file(s) out of date"; exit 1 }
Write-Host "sync-sample-gallery: ok ($($script:changes) change(s))"
exit 0
