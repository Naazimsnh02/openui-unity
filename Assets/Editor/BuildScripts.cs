using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Dev-project build scripts (not part of the package). <see cref="BuildSmokeWindows"/> builds a
/// Windows standalone player of a generated one-scene smoke test (<c>Assets/BuildSmoke</c>) with
/// Mono and, when the IL2CPP module is installed, IL2CPP. Both use High managed stripping so the
/// package's link.xml (applied by OpenUILinkerProcessor) is exercised.
///
/// Batchmode (see tools/build-player.ps1):
///   Unity -batchmode -quit -projectPath . -executeMethod BuildScripts.BuildSmokeWindows
///         [-smokeBackends mono,il2cpp] [-smokeOutput Builds/Smoke]
/// Prints one <c>BUILD-RESULT backend=... result=... size=... path=...</c> line per backend.
/// Player settings are restored afterwards, so ProjectSettings.asset is not modified.
/// </summary>
public static class BuildScripts
{
    private const string SmokeDir = "Assets/BuildSmoke";
    private const string GeneratedDir = SmokeDir + "/Generated"; // git-ignored
    private const string ScenePath = GeneratedDir + "/BuildSmoke.unity";
    private const string ProgramPath = SmokeDir + "/revenue-dashboard.oui.txt";
    private const string ExeName = "OpenUIBuildSmoke.exe";

    [MenuItem("OpenUI Dev/Build Smoke Player (Windows)")]
    public static void BuildSmokeWindows()
    {
        var backends = (Arg("-smokeBackends") ?? "mono,il2cpp").ToLowerInvariant()
            .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).ToList();
        var output = Arg("-smokeOutput") ?? "Builds/Smoke";
        bool failed = false;

        try
        {
            var scene = PrepareScene();
            foreach (var backend in backends)
            {
                if (backend == "il2cpp" && !Il2CppInstalled())
                {
                    Debug.Log("BUILD-RESULT backend=il2cpp result=Skipped reason=\"Windows IL2CPP module not installed\"");
                    continue;
                }
                var impl = backend == "il2cpp" ? ScriptingImplementation.IL2CPP : ScriptingImplementation.Mono2x;
                var dir = Path.GetFullPath(Path.Combine(output, backend));
                if (!Build(scene, impl, dir)) failed = true;
            }
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            failed = true;
        }

        if (Application.isBatchMode) EditorApplication.Exit(failed ? 1 : 0);
    }

    private static bool Il2CppInstalled()
    {
        var variations = Path.Combine(EditorApplication.applicationContentsPath,
            "PlaybackEngines", "windowsstandalonesupport", "Variations");
        return Directory.Exists(variations) &&
               Directory.GetDirectories(variations).Any(d => d.EndsWith("_il2cpp", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Creates the theme, panel settings and scene under Assets/BuildSmoke/Generated.</summary>
    private static string PrepareScene()
    {
        Directory.CreateDirectory(GeneratedDir);

        // The default runtime theme, as Unity's "Create > UI Toolkit > Panel Settings" makes it.
        var themePath = GeneratedDir + "/BuildSmokeTheme.tss";
        if (!File.Exists(themePath))
        {
            File.WriteAllText(themePath, "@import url(\"unity-theme://default\");\n");
            AssetDatabase.ImportAsset(themePath, ImportAssetOptions.ForceSynchronousImport);
        }
        var theme = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(themePath);
        if (theme == null) throw new BuildFailedException("Could not import " + themePath);

        var panelPath = GeneratedDir + "/BuildSmokePanel.asset";
        var panel = AssetDatabase.LoadAssetAtPath<PanelSettings>(panelPath);
        if (panel == null)
        {
            panel = ScriptableObject.CreateInstance<PanelSettings>();
            AssetDatabase.CreateAsset(panel, panelPath);
        }
        panel.themeStyleSheet = theme;
        panel.scaleMode = PanelScaleMode.ConstantPixelSize;
        EditorUtility.SetDirty(panel);

        var program = AssetDatabase.LoadAssetAtPath<TextAsset>(ProgramPath);
        if (program == null) throw new BuildFailedException("Missing " + ProgramPath);

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var cameraGo = new GameObject("Camera");
        var camera = cameraGo.AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.07f, 0.07f, 0.08f);

        var uiGo = new GameObject("OpenUI");
        var doc = uiGo.AddComponent<UIDocument>();
        doc.panelSettings = panel;
        var smoke = uiGo.AddComponent<BuildSmoke>();
        smoke.program = program;

        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.SaveAssets();
        return ScenePath;
    }

    private static bool Build(string scene, ScriptingImplementation backend, string dir)
    {
        var group = NamedBuildTarget.Standalone;
        var saved = new
        {
            Backend = PlayerSettings.GetScriptingBackend(group),
            Stripping = PlayerSettings.GetManagedStrippingLevel(group),
            Mode = PlayerSettings.fullScreenMode,
            Width = PlayerSettings.defaultScreenWidth,
            Height = PlayerSettings.defaultScreenHeight,
            Resizable = PlayerSettings.resizableWindow,
            Background = PlayerSettings.runInBackground,
        };
        try
        {
            PlayerSettings.SetScriptingBackend(group, backend);
            PlayerSettings.SetManagedStrippingLevel(group, ManagedStrippingLevel.High);
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 800;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;

            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            var options = new BuildPlayerOptions
            {
                scenes = new[] { scene },
                locationPathName = Path.Combine(dir, ExeName),
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.None,
            };
            var report = BuildPipeline.BuildPlayer(options);
            var s = report.summary;
            long size = DirectorySize(dir);
            Debug.Log(string.Format(
                "BUILD-RESULT backend={0} result={1} errors={2} warnings={3} size={4} sizeMB={5:0.0} seconds={6:0} path={7}",
                backend == ScriptingImplementation.IL2CPP ? "il2cpp" : "mono", s.result, s.totalErrors, s.totalWarnings,
                size, size / (1024.0 * 1024.0), s.totalTime.TotalSeconds, options.locationPathName));
            return s.result == BuildResult.Succeeded;
        }
        finally
        {
            PlayerSettings.SetScriptingBackend(group, saved.Backend);
            PlayerSettings.SetManagedStrippingLevel(group, saved.Stripping);
            PlayerSettings.fullScreenMode = saved.Mode;
            PlayerSettings.defaultScreenWidth = saved.Width;
            PlayerSettings.defaultScreenHeight = saved.Height;
            PlayerSettings.resizableWindow = saved.Resizable;
            PlayerSettings.runInBackground = saved.Background;
            AssetDatabase.SaveAssets();
        }
    }

    private static long DirectorySize(string dir) =>
        Directory.Exists(dir) ? new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length) : 0;

    private static string Arg(string name)
    {
        var args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
        return null;
    }
}
