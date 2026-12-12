<#
.SYNOPSIS
  Captures the scripted demo as 1920x1080 PNG frames at 60 fps of game time and encodes
  Recordings/demo.mp4 (H.264, yuv420p, CRF 18). Runs offline from the recorded answers.
.PARAMETER Every
  Keep one frame in N (previews). 1 for the final video.
.PARAMETER From
  Start recording at this many seconds of game time.
.PARAMETER To
  Stop at this many seconds (and exit).
.PARAMETER SkipCapture
  Only encode the frames already captured.
#>
param([int]$Every = 1, [double]$From = 0, [double]$To = 0, [switch]$SkipCapture)
$ErrorActionPreference = 'Stop'
$project = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$repo = (Resolve-Path (Join-Path $project '..')).Path
$frames = Join-Path $project 'Recordings/frames'
$video = Join-Path $project 'Recordings/demo.mp4'
New-Item -ItemType Directory -Force (Join-Path $project 'Logs'), $frames | Out-Null

if (-not $SkipCapture) {
  $unityArgs = @('-batchmode', '-force-d3d11', '-projectPath', $project, '-executeMethod', 'NeonOutpost.Editor.DemoCapture.Run',
    '-neonCapture', $frames, '-neonEvery', "$Every", '-logFile', (Join-Path $project 'Logs/capture.log'))
  if ($From -gt 0) { $unityArgs += @('-neonFrom', "$From") }
  if ($To -gt 0) { $unityArgs += @('-neonTo', "$To") }
  & (Join-Path $repo 'tools/unity.ps1') @unityArgs
  if ($LASTEXITCODE -ne 0) { throw "Capture failed (exit $LASTEXITCODE). See Logs/capture.log." }
}

if ($Every -eq 1 -and $From -eq 0 -and $To -eq 0) {
  & ffmpeg -y -hide_banner -loglevel warning -framerate 60 -i (Join-Path $frames 'frame_%05d.png') `
    -c:v libx264 -preset slow -crf 18 -pix_fmt yuv420p -r 60 -movflags +faststart $video
  if ($LASTEXITCODE -ne 0) { throw "ffmpeg failed (exit $LASTEXITCODE)" }
  Write-Host "Wrote $video"
} else {
  Write-Host "Preview frames in $frames"
}
