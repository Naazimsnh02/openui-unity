<#
.SYNOPSIS
  Runs the pinned Unity editor with the given arguments and returns its exit code.
  Refuses to start when the target project is already open (Temp/UnityLockfile exists).
.EXAMPLE
  tools/unity.ps1 -batchmode -nographics -quit -projectPath . -logFile Logs/compile.log
#>
$ErrorActionPreference = 'Stop'
$unity = $env:UNITY_EDITOR
if (-not $unity) { $unity = 'C:\Program Files\Unity\Hub\Editor\6000.6.5f1\Editor\Unity.exe' }
if (-not (Test-Path $unity)) { throw "Unity editor not found at '$unity'. Set UNITY_EDITOR." }

$projectPath = '.'
for ($i = 0; $i -lt $args.Count - 1; $i++) {
  if ($args[$i] -eq '-projectPath') { $projectPath = $args[$i + 1] }
}
$lock = Join-Path $projectPath 'Temp/UnityLockfile'
if (Test-Path $lock) {
  try {
    $stream = [System.IO.File]::Open((Resolve-Path $lock), 'Open', 'ReadWrite', 'None')
    $stream.Close()
  } catch {
    throw "Project '$projectPath' is open in another Unity instance. Close it or use a separate git worktree."
  }
}

# Call operator with splatting keeps each argument intact (paths with spaces), unlike
# Start-Process -ArgumentList, which joins arguments unquoted in Windows PowerShell 5.1.
# Piping through Out-Default makes PowerShell wait for the GUI-subsystem Unity.exe to exit.
& $unity @args | Out-Default
exit $LASTEXITCODE
