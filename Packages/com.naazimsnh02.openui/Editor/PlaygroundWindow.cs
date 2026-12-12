using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using OpenUI.Components;
using OpenUI.Lang;
using OpenUI.UIToolkit;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenUI.Editor
{
    /// <summary>
    /// Window > OpenUI > Playground: OpenUI Lang on the left, a live <see cref="OpenUIView"/> on the right
    /// with the standard library. Load gallery programs and recordings, scrub through the text as if it
    /// were streaming, replay it in chunks, switch themes, and watch errors and <c>$state</c>.
    /// </summary>
    public sealed class PlaygroundWindow : EditorWindow
    {
        private const string Placeholder = "(type or pick a file)";
        private static readonly string[] Folders = { "tests-data/gallery", "tests-data/recordings" };

        [SerializeField] private string _text =
            "root = Stack([title, card])\ntitle = TextContent(\"Hello from OpenUI\", \"large-heavy\")\n" +
            "card = Card([CardHeader(\"Playground\", \"Type OpenUI Lang on the left\"), Button(\"Tell me more\")])\n";
        [SerializeField] private ThemeMode _theme = ThemeMode.Dark;

        private TextField _editor;
        private OpenUIView _view;
        private Slider _scrub;
        private Label _status;
        private Label _errors;
        private Label _state;
        private Button _replayButton;
        private List<string> _files = new List<string>();
        private int _replayPos = -1;
        private double _nextTick;
        private bool _settingText;

        [MenuItem("Window/OpenUI/Playground")]
        public static void Open()
        {
            var window = GetWindow<PlaygroundWindow>();
            window.titleContent = new GUIContent("OpenUI Playground");
            window.minSize = new Vector2(720, 400);
        }

        private void CreateGUI()
        {
            var root = rootVisualElement;
            root.style.flexDirection = FlexDirection.Column;

            // ─── toolbar ───
            var toolbar = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, flexShrink = 0, paddingLeft = 4, paddingRight = 4 } };
            _files = FindFiles();
            var choices = new List<string> { Placeholder };
            choices.AddRange(_files.Select(Relative));
            var picker = new DropdownField(choices, 0) { style = { minWidth = 240 } };
            picker.RegisterValueChangedCallback(e =>
            {
                int i = choices.IndexOf(e.newValue) - 1;
                if (i >= 0) LoadFile(_files[i]);
            });
            toolbar.Add(picker);
            _replayButton = new Button(ToggleReplay) { text = "Replay stream" };
            toolbar.Add(_replayButton);
            var theme = new EnumField("Theme", _theme) { style = { minWidth = 160 } };
            theme.RegisterValueChangedCallback(e =>
            {
                _theme = (ThemeMode)e.newValue;
                if (_view != null) _view.ThemeMode = _theme;
            });
            toolbar.Add(theme);
            toolbar.Add(new Button(() => EditorGUIUtility.systemCopyBuffer = StandardLibrary.SystemPrompt()) { text = "Copy system prompt" });
            root.Add(toolbar);

            _scrub = new Slider("Stream", 0, 1) { showInputField = false, style = { flexShrink = 0, marginLeft = 4, marginRight = 4 } };
            _scrub.RegisterValueChangedCallback(e =>
            {
                if (_settingText) return;
                StopReplay();
                RenderPrefix(Mathf.RoundToInt(e.newValue * _text.Length));
            });
            root.Add(_scrub);

            // ─── editor | view ───
            var split = new TwoPaneSplitView(0, 360, TwoPaneSplitViewOrientation.Horizontal) { style = { flexGrow = 1 } };
            var left = new VisualElement { style = { flexGrow = 1 } };
            _editor = new TextField { multiline = true, value = _text, style = { flexGrow = 1, whiteSpace = WhiteSpace.Normal } };
            _editor.RegisterValueChangedCallback(e =>
            {
                _text = e.newValue ?? "";
                StopReplay();
                RenderAll();
            });
            var editorScroll = new ScrollView(ScrollViewMode.VerticalAndHorizontal) { style = { flexGrow = 1 } };
            editorScroll.Add(_editor);
            left.Add(editorScroll);
            _status = new Label { style = { flexShrink = 0, unityFontStyleAndWeight = FontStyle.Bold, marginLeft = 4 } };
            _errors = new Label { style = { flexShrink = 0, whiteSpace = WhiteSpace.Normal, color = new Color(1f, 0.55f, 0.45f), marginLeft = 4 } };
            _state = new Label { style = { flexShrink = 0, whiteSpace = WhiteSpace.Normal, marginLeft = 4, marginBottom = 4 } };
            left.Add(_status);
            left.Add(_errors);
            left.Add(_state);
            split.Add(left);

            var right = new ScrollView(ScrollViewMode.Vertical) { style = { flexGrow = 1 } };
            try
            {
                _view = new OpenUIView
                {
                    Library = StandardLibrary.Create(),
                    Components = StandardLibrary.CreateRegistry(),
                    ThemeMode = _theme,
                    ShowDiagnostics = true,
                };
                _view.style.flexGrow = 1;
                _view.ErrorsChanged += ShowErrors;
                _view.ActionTriggered += a => _status.text = "Action: " + a.Type + (string.IsNullOrEmpty(a.HumanFriendlyMessage) ? "" : " \"" + a.HumanFriendlyMessage + "\"");
                right.Add(_view);
            }
            catch (Exception e)
            {
                right.Add(new Label("Could not create the view: " + e.Message));
            }
            split.Add(right);
            root.Add(split);

            EditorApplication.update += Tick;
            RenderAll();
        }

        private void OnDisable() => EditorApplication.update -= Tick;

        private static string RepoRoot => Directory.GetCurrentDirectory();

        private static string Relative(string path) =>
            path.Substring(RepoRoot.Length).TrimStart('/', '\\').Replace('\\', '/');

        private static List<string> FindFiles()
        {
            var files = new List<string>();
            foreach (var folder in Folders)
            {
                var dir = Path.Combine(RepoRoot, folder);
                if (Directory.Exists(dir))
                    files.AddRange(Directory.GetFiles(dir, "*.oui", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal));
            }
            return files;
        }

        private void LoadFile(string path)
        {
            StopReplay();
            _text = File.ReadAllText(path, Encoding.UTF8).Replace("\r\n", "\n");
            _editor.SetValueWithoutNotify(_text);
            RenderAll();
        }

        private void RenderAll()
        {
            RenderPrefix(_text.Length);
            SetScrub(1);
        }

        private void RenderPrefix(int length)
        {
            if (_view == null) return;
            length = Mathf.Clamp(length, 0, _text.Length);
            _view.SetResponse(_text.Substring(0, length), length < _text.Length);
            _status.text = length < _text.Length ? "Streaming " + length + " / " + _text.Length + " chars" : "Complete (" + _text.Length + " chars)";
            ShowState();
        }

        private void SetScrub(float value)
        {
            _settingText = true;
            _scrub.SetValueWithoutNotify(value);
            _settingText = false;
        }

        private void ToggleReplay()
        {
            if (_replayPos >= 0)
            {
                StopReplay();
                RenderAll();
                return;
            }
            if (_view == null) return;
            _view.ClearAnswer();
            _replayPos = 0;
            _nextTick = 0;
            _replayButton.text = "Stop";
        }

        private void StopReplay()
        {
            if (_replayPos < 0) return;
            _replayPos = -1;
            _replayButton.text = "Replay stream";
        }

        // Feeds the text through AppendChunk in 6 to 24 char chunks every 30 ms, like a network stream.
        private void Tick()
        {
            if (_replayPos < 0 || _view == null) return;
            if (EditorApplication.timeSinceStartup < _nextTick) return;
            _nextTick = EditorApplication.timeSinceStartup + 0.03;
            int size = Math.Min(UnityEngine.Random.Range(6, 25), _text.Length - _replayPos);
            if (size > 0)
            {
                _view.AppendChunk(_text.Substring(_replayPos, size));
                _replayPos += size;
            }
            SetScrub(_text.Length == 0 ? 1 : (float)_replayPos / _text.Length);
            _status.text = "Replaying " + _replayPos + " / " + _text.Length + " chars";
            if (_replayPos >= _text.Length)
            {
                _view.Complete();
                StopReplay();
                _status.text = "Replay complete (" + _text.Length + " chars)";
            }
            ShowState();
            _view.MarkDirtyRepaint();
            Repaint();
        }

        private void ShowErrors(IReadOnlyList<OpenUIError> errors)
        {
            if (_errors == null) return;
            _errors.text = errors == null || errors.Count == 0
                ? ""
                : "Errors (" + errors.Count + "):\n" + string.Join("\n", errors.Take(20).Select(e =>
                    "- " + e.Code + (string.IsNullOrEmpty(e.StatementId) ? "" : " [" + e.StatementId + "]") + ": " + e.Message));
        }

        private void ShowState()
        {
            var store = _view?.Session?.Store;
            var snapshot = store?.GetSnapshot();
            _state.text = snapshot == null || snapshot.Count == 0 ? "" : "$state: " + Json.Stringify(snapshot);
        }
    }
}
