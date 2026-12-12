<#
.SYNOPSIS
  Installs the package into a brand-new Unity project and runs its EditMode tests there.

.DESCRIPTION
  1. Creates an empty project in a temp folder (Unity -createProject, batchmode).
  2. Adds com.naazimsnh02.openui to Packages/manifest.json, plus com.unity.test-framework, and
     lists the package in "testables" so its tests run.
  3. Imports every sample from the package's Samples~ folder the way Package Manager does
     (copied to Assets/Samples/<package display name>/<version>/<sample display name>), so they
     are compiled with the test run.
  4. Adds a scene check (an EditMode test in Assets/OpenUISceneCheck) that opens every imported
     sample scene and fails on a Missing Script, a component that did not load, an embedded
     MonoScript instead of a guid reference, or a scene without its OpenUI.Samples component.
  5. Runs the EditMode tests (batchmode) and prints a summary: totals, failures, ignored tests
     grouped by reason, the scene check, compiler errors and warnings from the package or samples.
  6. Deletes the project unless -KeepProject. Logs and the results XML are copied to
     Logs/clean-install/<source>/ in this repo.

  Package sources (-Source):
    Local    file: reference to this repo's package folder (default). Unity uses the folder in
             place, so tests that look for repo data next to the package still find it.
    Tarball  the package as committed at HEAD (git archive), installed as a file:*.tgz. This is
             what a git-URL install sees: only tracked files, read-only, no repo around it, so
             repo-only data (tests-data/, spec/) is absent and those tests must Ignore cleanly.
    Git      the public git URL (works once the repository is public).

  Exit code: 0 when the package compiled and no test failed, 1 otherwise.

.EXAMPLE
  tools/clean-install-test.ps1
  tools/clean-install-test.ps1 -Source Tarball -MinimalManifest
  tools/clean-install-test.ps1 -Source Git -GitRef main
#>
param(
  [ValidateSet('Local', 'Tarball', 'Git')][string]$Source = 'Local',
  [string]$GitUrl = 'https://github.com/Naazimsnh02/openui-unity.git?path=/Packages/com.naazimsnh02.openui',
  # Branch, tag or commit appended to the git URL as #ref.
  [string]$GitRef = '',
  # Replace the template's packages with only this package and the test framework, so a missing
  # module dependency in package.json shows up as a compile error.
  [switch]$MinimalManifest,
  [switch]$KeepProject,
  [string]$WorkDir = (Join-Path ([System.IO.Path]::GetTempPath()) 'openui-clean-install')
)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$unity = Join-Path $PSScriptRoot 'unity.ps1'
$pkgName = 'com.naazimsnh02.openui'
$pkgDir = Join-Path $repo "Packages/$pkgName"
$pkgJson = Get-Content (Join-Path $pkgDir 'package.json') -Raw | ConvertFrom-Json

$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$root = Join-Path $WorkDir "$Source-$stamp"
$project = Join-Path $root 'Project'
$logs = Join-Path $root 'Logs'
$outDir = Join-Path $repo "Logs/clean-install/$($Source.ToLowerInvariant())"
New-Item -ItemType Directory -Force $root, $logs, $outDir | Out-Null

function Write-Step([string]$text) { Write-Host "== $text" }
function Invoke-Unity([string]$name, [string[]]$unityArgs) {
  $log = Join-Path $logs "$name.log"
  $sw = [System.Diagnostics.Stopwatch]::StartNew()
  # unity.ps1 checks the lock file of '.' when there is no -projectPath: run from the temp root.
  Push-Location $root
  try { & $unity @unityArgs -logFile $log; $code = $LASTEXITCODE } finally { Pop-Location }
  Write-Host ("   {0}: exit {1} in {2:n0} s (log: {3})" -f $name, $code, $sw.Elapsed.TotalSeconds, $log)
  return $code
}
function ConvertTo-ForwardSlash([string]$p) { return $p -replace '\\', '/' }

# Writes JSON as UTF-8 without a BOM (Windows PowerShell's Set-Content -Encoding utf8 adds one).
function Write-Utf8([string]$path, [string]$text) {
  [System.IO.File]::WriteAllText($path, $text, (New-Object System.Text.UTF8Encoding $false))
}

$failed = $false
$summary = New-Object System.Collections.Generic.List[string]
try {
  # ── 1. Package source ──────────────────────────────────────────────────────────────────────
  $samplesSource = $null
  switch ($Source) {
    'Local' {
      $dependency = 'file:' + (ConvertTo-ForwardSlash $pkgDir)
      $samplesSource = Join-Path $pkgDir 'Samples~'
    }
    'Tarball' {
      Write-Step 'Packing the package as committed at HEAD (git archive)'
      $tgz = Join-Path $root "$pkgName-$($pkgJson.version).tgz"
      Push-Location $repo
      try {
        # Archiving a subtree skips the root .gitattributes (eol=lf), so with core.autocrlf=true git
        # would write CRLF text; a git-URL install clones the whole repo and gets LF. Keep blobs as is.
        git -c core.autocrlf=false archive --format=tar.gz --prefix=package/ -o $tgz "HEAD:Packages/$pkgName"
        if ($LASTEXITCODE -ne 0) { throw 'git archive failed' }
        $dirty = @(git status --porcelain -- "Packages/$pkgName") | Where-Object { $_ }
        if ($dirty.Count -gt 0) { Write-Warning "Uncommitted changes in the package are NOT in the tarball ($($dirty.Count) path(s))." }
      } finally { Pop-Location }
      $extracted = Join-Path $root 'tarball'
      New-Item -ItemType Directory -Force $extracted | Out-Null
      # Windows' bsdtar: a GNU tar earlier on PATH (Git for Windows) reads 'C:' as a remote host.
      $tar = Join-Path $env:SystemRoot 'System32\tar.exe'
      if (-not (Test-Path $tar)) { $tar = 'tar' }
      & $tar -xzf $tgz -C $extracted
      if ($LASTEXITCODE -ne 0) { throw 'tar extraction failed' }
      $samplesSource = Join-Path $extracted 'package/Samples~'
      $dependency = 'file:' + (ConvertTo-ForwardSlash $tgz)
    }
    'Git' {
      $dependency = $GitUrl
      if ($GitRef) { $dependency = "$GitUrl#$GitRef" }
    }
  }
  Write-Host "   source: $Source -> $dependency"

  # ── 2. New project ─────────────────────────────────────────────────────────────────────────
  Write-Step "Creating an empty project in $project"
  $code = Invoke-Unity 'create' @('-batchmode', '-nographics', '-quit', '-createProject', $project)
  if ($code -ne 0 -or -not (Test-Path (Join-Path $project 'Packages/manifest.json'))) {
    throw "Unity -createProject failed (exit $code); see $logs/create.log"
  }

  # ── 3. Manifest ────────────────────────────────────────────────────────────────────────────
  $manifestPath = Join-Path $project 'Packages/manifest.json'
  $manifest = Get-Content $manifestPath -Raw | ConvertFrom-Json
  $repoManifest = Get-Content (Join-Path $repo 'Packages/manifest.json') -Raw | ConvertFrom-Json
  $testFramework = $repoManifest.dependencies.'com.unity.test-framework'
  if (-not $testFramework) { $testFramework = '1.8.0' }

  $deps = [ordered]@{}
  if (-not $MinimalManifest) {
    foreach ($p in $manifest.dependencies.PSObject.Properties) { $deps[$p.Name] = $p.Value }
  }
  $deps[$pkgName] = $dependency
  if (-not $deps.Contains('com.unity.test-framework')) { $deps['com.unity.test-framework'] = $testFramework }
  $newManifest = [ordered]@{ dependencies = $deps; testables = @($pkgName) }
  Write-Utf8 $manifestPath ($newManifest | ConvertTo-Json -Depth 5)
  Write-Host ("   manifest: {0} dependencies{1}, testables: {2}" -f $deps.Count, $(if ($MinimalManifest) { ' (minimal)' } else { '' }), $pkgName)

  # ── 4. Samples ─────────────────────────────────────────────────────────────────────────────
  if ($Source -eq 'Git') {
    # The package's files exist only after Package Manager resolves the URL.
    Write-Step 'Resolving the git package'
    $code = Invoke-Unity 'resolve' @('-batchmode', '-nographics', '-quit', '-projectPath', $project)
    if ($code -ne 0) { Write-Warning "resolve run exited $code (compile errors are reported by the test run)" }
    $cached = Get-ChildItem (Join-Path $project 'Library/PackageCache') -Directory -Filter "$pkgName*" -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($cached) { $samplesSource = Join-Path $cached.FullName 'Samples~' }
    else { throw "The git package did not resolve (is the repository public?). See $logs/resolve.log" }
  }

  $samples = @()
  if ($pkgJson.PSObject.Properties.Name -contains 'samples') {
    foreach ($s in $pkgJson.samples) { $samples += [pscustomobject]@{ Name = $s.displayName; Path = $s.path } }
  } elseif ($samplesSource -and (Test-Path $samplesSource)) {
    foreach ($d in Get-ChildItem $samplesSource -Directory) { $samples += [pscustomobject]@{ Name = $d.Name; Path = "Samples~/$($d.Name)" } }
  }
  $imported = @()
  foreach ($s in $samples) {
    $from = Join-Path (Split-Path $samplesSource -Parent) $s.Path
    if (-not (Test-Path $from)) { $summary.Add("sample '$($s.Name)': MISSING ($($s.Path))"); $failed = $true; continue }
    $to = Join-Path $project "Assets/Samples/$($pkgJson.displayName)/$($pkgJson.version)/$($s.Name)"
    New-Item -ItemType Directory -Force $to | Out-Null
    Copy-Item -Path (Join-Path $from '*') -Destination $to -Recurse -Force
    $imported += $s.Name
  }
  if ($samples.Count -eq 0) { Write-Host '   samples: none in the package (Samples~ absent or empty)' }
  else { Write-Host "   samples imported: $($imported -join ', ')" }

  # Scene check: each imported sample scene opens with its bootstrap component bound by guid.
  $checkDir = Join-Path $project 'Assets/OpenUISceneCheck'
  New-Item -ItemType Directory -Force $checkDir | Out-Null
  Write-Utf8 (Join-Path $checkDir 'OpenUISceneCheck.asmdef') @'
{
  "name": "OpenUISceneCheck",
  "references": ["UnityEngine.TestRunner", "UnityEditor.TestRunner"],
  "includePlatforms": ["Editor"],
  "overrideReferences": true,
  "precompiledReferences": ["nunit.framework.dll"],
  "defineConstraints": ["UNITY_INCLUDE_TESTS"],
  "autoReferenced": false
}
'@
  Write-Utf8 (Join-Path $checkDir 'SampleSceneCheck.cs') (@'
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public class OpenUISampleSceneCheck
{
    private const int ExpectedScenes = __SAMPLES__;

    private static IEnumerable<string> Scenes()
    {
        var found = new List<string>();
        foreach (var guid in AssetDatabase.FindAssets("t:Scene", new[] { "Assets/Samples" }))
            found.Add(AssetDatabase.GUIDToAssetPath(guid));
        found.Sort(System.StringComparer.Ordinal);
        return found;
    }

    [Test]
    public void EverySampleHasAScene() => Assert.That(new List<string>(Scenes()).Count, Is.EqualTo(ExpectedScenes));

    [TestCaseSource(nameof(Scenes))]
    public void SceneOpensWithoutMissingScripts(string path)
    {
        var yaml = File.ReadAllText(path);
        Assert.That(yaml, Does.Not.Contain("MonoScript:"), "embedded MonoScript instead of a guid reference");
        var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
        try
        {
            int missing = 0, nulls = 0, samples = 0;
            foreach (var root in scene.GetRootGameObjects())
            {
                missing += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(root);
                foreach (var c in root.GetComponentsInChildren<Component>(true))
                {
                    if (c == null) nulls++;
                    else if (c is MonoBehaviour && c.GetType().Namespace != null && c.GetType().Namespace.StartsWith("OpenUI.Samples")) samples++;
                }
            }
            Assert.That(missing, Is.EqualTo(0), "missing scripts");
            Assert.That(nulls, Is.EqualTo(0), "components that did not load");
            Assert.That(samples, Is.EqualTo(1), "OpenUI.Samples bootstrap component");
        }
        finally
        {
            EditorSceneManager.CloseScene(scene, true);
        }
    }
}
'@).Replace('__SAMPLES__', [string]$imported.Count)

  # ── 5. EditMode tests (compiles the package and the samples first) ─────────────────────────
  Write-Step 'Running EditMode tests in the new project'
  $results = Join-Path $root 'editmode.xml'
  # Not -nographics: UI Toolkit layout needs a graphics device. Do not pass -quit with -runTests.
  $code = Invoke-Unity 'editmode' @('-batchmode', '-projectPath', $project, '-runTests', '-testPlatform', 'EditMode', '-testResults', $results)

  $logText = ''
  $editLog = Join-Path $logs 'editmode.log'
  if (Test-Path $editLog) { $logText = Get-Content $editLog -Raw }
  $compileErrors = @([regex]::Matches($logText, '(?m)^.*error CS\d+.*$') | ForEach-Object { $_.Value.Trim() } | Sort-Object -Unique)
  $ourWarnings = @([regex]::Matches($logText, '(?m)^.*warning CS\d+.*$') | ForEach-Object { $_.Value.Trim() } |
      Where-Object { $_ -match [regex]::Escape($pkgName) -or $_ -match 'Assets[/\\]Samples' } | Sort-Object -Unique)

  if ($compileErrors.Count -gt 0) {
    $failed = $true
    $summary.Add("compile errors: $($compileErrors.Count)")
    $compileErrors | Select-Object -First 20 | ForEach-Object { $summary.Add("  $_") }
  }
  if ($ourWarnings.Count -gt 0) {
    $summary.Add("compiler warnings in package/samples: $($ourWarnings.Count)")
    $ourWarnings | Select-Object -First 10 | ForEach-Object { $summary.Add("  $_") }
  }

  if (Test-Path $results) {
    [xml]$xml = Get-Content $results -Raw
    $run = $xml.'test-run'
    $summary.Add(("tests: {0} total, {1} passed, {2} failed, {3} skipped/ignored, {4} inconclusive ({5:n0} s)" -f `
          $run.total, $run.passed, $run.failed, $run.skipped, $run.inconclusive, [double]$run.duration))
    if ([int]$run.failed -gt 0) {
      $failed = $true
      foreach ($tc in $xml.SelectNodes("//test-case[@result='Failed']")) {
        $msg = ''
        $node = $tc.SelectSingleNode('failure/message')
        if ($node) { $msg = ($node.InnerText -split "`n")[0].Trim() }
        $summary.Add("  FAILED $($tc.fullname): $msg")
      }
    }
    $ignored = @{}
    foreach ($tc in $xml.SelectNodes("//test-case[@result='Skipped' or @result='Inconclusive']")) {
      $reason = '(no reason)'
      $node = $tc.SelectSingleNode('reason/message')
      if ($node -and $node.InnerText.Trim()) { $reason = ($node.InnerText -split "`n")[0].Trim() }
      if (-not $ignored.ContainsKey($reason)) { $ignored[$reason] = 0 }
      $ignored[$reason]++
    }
    foreach ($k in ($ignored.Keys | Sort-Object)) { $summary.Add(("  ignored x{0}: {1}" -f $ignored[$k], $k)) }
    $sceneCases = @($xml.SelectNodes("//test-case[starts-with(@fullname, 'OpenUISampleSceneCheck.')]"))
    $scenePassed = @($sceneCases | Where-Object { $_.result -eq 'Passed' }).Count
    $summary.Add("sample scene check: $scenePassed of $($sceneCases.Count) passed (scenes opened without missing scripts)")
    if ($imported.Count -gt 0 -and ($sceneCases.Count -eq 0 -or $scenePassed -ne $sceneCases.Count)) { $failed = $true }
    Copy-Item $results (Join-Path $outDir 'editmode.xml') -Force
  } else {
    $failed = $true
    $summary.Add("no test results (exit $code): the project did not compile or Unity failed; see $editLog")
  }
  if ($code -ne 0 -and $code -ne 2) { $failed = $true; $summary.Add("Unity exit code $code") }
  if ($code -eq 2) { $failed = $true }
} catch {
  $failed = $true
  $summary.Add("ERROR: $($_.Exception.Message)")
} finally {
  Get-ChildItem $logs -Filter *.log -ErrorAction SilentlyContinue | Copy-Item -Destination $outDir -Force
  Write-Host ''
  Write-Host "== Clean install summary ($Source$(if ($MinimalManifest) { ', minimal manifest' }))"
  $summary | ForEach-Object { Write-Host "   $_" }
  Write-Host "   logs: $outDir"
  if ($KeepProject) { Write-Host "   project kept: $project" }
  else { Remove-Item -Recurse -Force $root -ErrorAction SilentlyContinue }
  if ($failed) { Write-Host '   RESULT: FAIL' } else { Write-Host '   RESULT: PASS' }
}
if ($failed) { exit 1 }
exit 0
