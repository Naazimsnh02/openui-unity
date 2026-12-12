<#
.SYNOPSIS
  Checks the package's .meta files as a git-URL install will see them: from what git tracks,
  not from the working tree. Fails on:
    - a tracked file or folder in the package without a tracked .meta
    - a tracked .meta whose file or folder is not tracked (orphan; empty folders are not in git)
    - a file in the package that git ignores (it would silently be missing from the install)
  Unity ignores names ending in ~ and hidden entries, so those need no .meta. Samples~ is the
  exception: Package Manager copies each sample with its .meta files into the user's Assets, and
  this repo mounts Samples~ as a local package (Packages/manifest.json), so its contents are checked
  like the package itself (the Samples~ folder needs no .meta).
#>
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$pkg = 'Packages/com.naazimsnh02.openui'
Push-Location $repo
try {
  # Include staged-but-uncommitted files so the check works before a commit too.
  $tracked = @(git ls-files --cached --others --exclude-standard -- $pkg) | Where-Object { $_ }
  $set = New-Object 'System.Collections.Generic.HashSet[string]'
  foreach ($f in $tracked) { [void]$set.Add($f) }

  $skip = {
    param($p)
    if ($p -eq '/Samples~') { return $true }
    if ($p.StartsWith('/Samples~/')) { $p = $p.Substring(9) }
    $p -match '(^|/)[^/]*~(/|$)' -or $p -match '(^|/)\.'
  }

  # Folders implied by tracked files (git has no empty folders).
  $dirs = New-Object 'System.Collections.Generic.HashSet[string]'
  foreach ($f in $tracked) {
    $d = Split-Path $f -Parent
    while ($d -and ($d -replace '\\', '/') -ne $pkg -and $d.Length -gt $pkg.Length) {
      [void]$dirs.Add(($d -replace '\\', '/'))
      $d = Split-Path $d -Parent
    }
  }

  $problems = @()
  foreach ($f in $tracked) {
    if (& $skip $f.Substring($pkg.Length)) { continue }
    if ($f.EndsWith('.meta')) {
      $asset = $f.Substring(0, $f.Length - 5)
      if (-not $set.Contains($asset) -and -not $dirs.Contains($asset)) { $problems += "orphan meta: $f" }
    } elseif (-not $set.Contains("$f.meta")) {
      $problems += "missing meta: $f"
    }
  }
  foreach ($d in $dirs) {
    if (& $skip $d.Substring($pkg.Length)) { continue }
    if (-not $set.Contains("$d.meta")) { $problems += "missing folder meta: $d" }
  }
  $ignored = @(git ls-files --others --ignored --exclude-standard -- $pkg) | Where-Object { $_ }
  foreach ($f in $ignored) { $problems += "ignored by git (would be missing from installs): $f" }
  # Untracked files count as present above (so new sources can be checked before staging),
  # but an untracked .meta is a GUID that other clones will regenerate differently: stage it.
  $untracked = @(git ls-files --others --exclude-standard -- $pkg) | Where-Object { $_ }
  foreach ($f in $untracked) { $problems += "untracked (git add it): $f" }

  if ($problems.Count -gt 0) {
    $problems | Sort-Object | ForEach-Object { Write-Host $_ }
    Write-Host "check-meta: $($problems.Count) problem(s). Run Unity (tools/test.ps1 -Level B) to generate .meta files, remove orphans, then stage them."
    exit 1
  }
  Write-Host "check-meta: ok ($($tracked.Count) tracked files)"
  exit 0
} finally {
  Pop-Location
}
