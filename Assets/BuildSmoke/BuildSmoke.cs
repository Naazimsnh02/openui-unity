using System;
using System.Collections;
using System.IO;
using System.Threading.Tasks;
using OpenUI.Components;
using OpenUI.Net;
using OpenUI.UIToolkit;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Player build smoke test (dev project only, not part of the package). Streams a recorded answer
/// into an <see cref="OpenUIView"/>, takes a screenshot, logs one result line and quits:
/// <c>BUILD-SMOKE-OK elements=&lt;mounted components&gt; errors=&lt;view errors + logged errors&gt;</c>
/// (<c>BUILD-SMOKE-FAIL</c> when nothing rendered, the stream did not finish, or anything errored).
/// Command line: <c>-smokeOut &lt;dir&gt;</c> (screenshot folder, default next to the exe),
/// <c>-smokeSeconds &lt;n&gt;</c> (time budget before quitting, default 20).
/// </summary>
[RequireComponent(typeof(UIDocument))]
public sealed class BuildSmoke : MonoBehaviour
{
    public TextAsset program;
    public float timeoutSeconds = 20f;
    public float settleSeconds = 1.5f;

    private int _loggedErrors;
    private Task _play;
    private OpenUIView _view;

    private void Awake()
    {
        Application.logMessageReceived += OnLog;
    }

    private void OnDestroy()
    {
        Application.logMessageReceived -= OnLog;
    }

    private void OnLog(string message, string stackTrace, LogType type)
    {
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) _loggedErrors++;
    }

    private IEnumerator Start()
    {
        var started = Time.realtimeSinceStartup;
        float budget = ArgFloat("-smokeSeconds", timeoutSeconds);
        string outDir = Arg("-smokeOut") ?? Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

        _view = new OpenUIView
        {
            Library = StandardLibrary.Create(),
            Components = StandardLibrary.CreateRegistry(),
            ThemeMode = ThemeMode.Dark,
        };
        _view.style.flexGrow = 1;
        GetComponent<UIDocument>().rootVisualElement.Add(_view);

        // Stream the answer in small jittered chunks, as a model would.
        _play = _view.Play(new ReplayStream(program.text, charsPerChunk: 24, delayMs: 10));
        while (!_play.IsCompleted && Time.realtimeSinceStartup - started < budget) yield return null;

        // Let layout, chart animations and entry transitions settle before the screenshot.
        var settleUntil = Time.realtimeSinceStartup + settleSeconds;
        while (Time.realtimeSinceStartup < settleUntil) yield return null;

        Directory.CreateDirectory(outDir);
        var shot = Path.Combine(outDir, "build-smoke.png");
        if (File.Exists(shot)) File.Delete(shot);
        ScreenCapture.CaptureScreenshot(shot);
        var shotUntil = Time.realtimeSinceStartup + 5f;
        while (!File.Exists(shot) && Time.realtimeSinceStartup < shotUntil) yield return null;
        yield return null;

        bool finished = _play.IsCompleted;
        if (_play.IsFaulted) Debug.LogException(_play.Exception);
        int elements = _view.Tree.MountCount;
        int viewErrors = 0;
        foreach (var e in _view.Errors) if (!e.IsWarning) viewErrors++;
        int errors = viewErrors + _loggedErrors;
        bool ok = finished && !_play.IsFaulted && elements > 0 && errors == 0 && File.Exists(shot);

        Debug.Log(string.Format(
            "{0} elements={1} errors={2} viewErrors={3} loggedErrors={4} streamFinished={5} visualElements={6} seconds={7:0.0} screenshot={8}",
            ok ? "BUILD-SMOKE-OK" : "BUILD-SMOKE-FAIL", elements, errors, viewErrors, _loggedErrors,
            finished, _view.Query<VisualElement>().ToList().Count, Time.realtimeSinceStartup - started,
            File.Exists(shot) ? shot : "(missing)"));
        foreach (var e in _view.Errors)
            Debug.Log((e.IsWarning ? "  view warning: " : "  view error: ") + e.Code + " " + e.StatementId + " " + e.Message);

        Application.Quit(ok ? 0 : 1);
    }

    private static string Arg(string name)
    {
        var args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
        return null;
    }

    private static float ArgFloat(string name, float fallback) =>
        float.TryParse(Arg(name), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : fallback;
}
