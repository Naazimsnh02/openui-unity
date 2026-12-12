<#
.SYNOPSIS
  Builds the Windows standalone smoke player and runs it.

.DESCRIPTION
  1. Batchmode Unity runs BuildScripts.BuildSmokeWindows (Assets/Editor/BuildScripts.cs): a scene
     with an OpenUIView that streams Assets/BuildSmoke/revenue-dashboard.oui.txt, built for
     Windows x64 with Mono and, when the module is installed, IL2CPP (High managed stripping, so
     the package's link.xml is exercised). Output: Builds/Smoke/<backend>/OpenUIBuildSmoke.exe.
  2. Runs each built player windowed (UI Toolkit needs a graphics device, so not -batchmode). The
     player streams the answer, saves build-smoke.png next to the exe, logs
     "BUILD-SMOKE-OK elements=<n> errors=<m>" and quits by itself.
  Exit code: 0 when every built backend built and its smoke run printed BUILD-SMOKE-OK.

.EXAMPLE
  tools/build-player.ps1
  tools/build-player.ps1 -Backends mono
  tools/build-player.ps1 -SkipBuild          # rerun the existing players only
#>
param(
  [string]$Backends = 'mono,il2cpp',
  [string]$Output = 'Builds/Smoke',
  [switch]$SkipBuild,
  [int]$RunTimeoutSeconds = 120
)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$unity = Join-Path $PSScriptRoot 'unity.ps1'
Push-Location $repo
$failed = $false
$lines = New-Object System.Collections.Generic.List[string]
try {
  New-Item -ItemType Directory -Force Logs | Out-Null
  if (-not $SkipBuild) {
    Write-Host "== Building smoke players ($Backends)"
    $log = Join-Path $repo 'Logs/build-player.log'
    & $unity -batchmode -quit -projectPath . -executeMethod BuildScripts.BuildSmokeWindows `
      -smokeBackends $Backends -smokeOutput $Output -logFile $log
    $code = $LASTEXITCODE
    $results = @(Select-String -Path $log -Pattern '^BUILD-RESULT .*' | ForEach-Object { $_.Line })
    foreach ($r in $results) { $lines.Add($r) }
    if ($code -ne 0) {
      $failed = $true
      $lines.Add("Unity exited $code; see $log")
      Select-String -Path $log -Pattern 'error CS\d+|Build Failed|BuildFailedException' | Select-Object -First 15 |
        ForEach-Object { $lines.Add("  " + $_.Line.Trim()) }
    }
  }

  foreach ($backend in ($Backends -split ',' | ForEach-Object { $_.Trim().ToLowerInvariant() } | Where-Object { $_ })) {
    $dir = Join-Path $repo (Join-Path $Output $backend)
    $exe = Join-Path $dir 'OpenUIBuildSmoke.exe'
    if (-not (Test-Path $exe)) { $lines.Add("$($backend): no player at $exe (skipped or failed build)"); continue }
    Write-Host "== Running $backend player"
    $playerLog = Join-Path $dir 'player.log'
    $shot = Join-Path $dir 'build-smoke.png'
    Remove-Item $playerLog, $shot -ErrorAction SilentlyContinue
    $argLine = "-screen-width 1280 -screen-height 800 -screen-fullscreen 0 -logFile `"$playerLog`" -smokeOut `"$dir`""
    $p = Start-Process -FilePath $exe -ArgumentList $argLine -PassThru
    if (-not $p.WaitForExit($RunTimeoutSeconds * 1000)) {
      Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue
      $failed = $true
      $lines.Add("$($backend): player did not quit within $RunTimeoutSeconds s (killed)")
    }
    $smoke = $null
    if (Test-Path $playerLog) { $smoke = Select-String -Path $playerLog -Pattern 'BUILD-SMOKE-(OK|FAIL).*' | Select-Object -Last 1 }
    if ($smoke) { $lines.Add("$($backend): " + $smoke.Matches[0].Value) } else { $lines.Add("$($backend): no BUILD-SMOKE line in $playerLog") }
    if (-not $smoke -or $smoke.Matches[0].Value -notlike 'BUILD-SMOKE-OK*') { $failed = $true }
    $exceptions = @(Select-String -Path $playerLog -Pattern 'Exception|MissingMethod|TypeLoad|stripped' -ErrorAction SilentlyContinue)
    if ($exceptions.Count -gt 0) {
      $lines.Add("  $($exceptions.Count) exception-like log line(s), first: " + $exceptions[0].Line.Trim())
    }
    $size = (Get-ChildItem $dir -Recurse -File | Where-Object { $_.Name -notin 'player.log', 'build-smoke.png' } | Measure-Object Length -Sum).Sum
    $lines.Add(("  player folder {0:n1} MB, screenshot: {1}" -f ($size / 1MB), $(if (Test-Path $shot) { $shot } else { '(missing)' })))
  }
} finally {
  Pop-Location
  Write-Host ''
  Write-Host '== Build smoke summary'
  $lines | ForEach-Object { Write-Host "   $_" }
  if ($failed) { Write-Host '   RESULT: FAIL' } else { Write-Host '   RESULT: PASS' }
}
if ($failed) { exit 1 }
exit 0
