<#
.SYNOPSIS
  Runs the verification commands described in the README Development section.
.PARAMETER Level
  A  = core tests under dotnet (seconds)
  B  = Unity compile, .meta generation, check-meta
  C  = Unity EditMode tests
  D  = Unity PlayMode tests
  All = A, B, C
#>
param([ValidateSet('A', 'B', 'C', 'D', 'All')][string]$Level = 'A')
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
Push-Location $repo
try {
  New-Item -ItemType Directory -Force Logs, TestResults | Out-Null
  $unity = Join-Path $PSScriptRoot 'unity.ps1'

  function Invoke-Step([string]$name, [scriptblock]$body) {
    Write-Host "== $name"
    & $body
    if ($LASTEXITCODE -ne 0) { throw "$name failed (exit $LASTEXITCODE)" }
  }

  if ($Level -in 'A', 'All') {
    Invoke-Step 'A: dotnet core tests' { dotnet test dotnet/OpenUI.Lang.Tests -c Release }
  }
  if ($Level -in 'B', 'All') {
    Invoke-Step 'B: Unity compile' { & $unity -batchmode -nographics -quit -projectPath . -logFile Logs/compile.log }
    Invoke-Step 'B: check-meta' { & (Join-Path $PSScriptRoot 'check-meta.ps1') }
  }
  if ($Level -in 'C', 'All') {
    # Do not pass -quit with -runTests. Exit code 0 = pass, 2 = test failures.
    Invoke-Step 'C: Unity EditMode tests' {
      & $unity -batchmode -projectPath . -runTests -testPlatform EditMode -testResults TestResults/editmode.xml -logFile Logs/editmode.log
    }
  }
  if ($Level -eq 'D') {
    Invoke-Step 'D: Unity PlayMode tests' {
      & $unity -batchmode -projectPath . -runTests -testPlatform PlayMode -testResults TestResults/playmode.xml -logFile Logs/playmode.log
    }
  }
} finally {
  Pop-Location
}
