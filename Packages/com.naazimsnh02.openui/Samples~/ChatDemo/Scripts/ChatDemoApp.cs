using OpenUI.Net;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenUI.Samples.ChatDemo
{
    /// <summary>
    /// Entry point of the ChatDemo scene: creates a UIDocument, the chat window and its controller.
    /// With <c>ANTHROPIC_API_KEY</c> set (environment variable, <c>UserSettings/OpenUISecrets.json</c>,
    /// or <c>.env</c> in the Editor) answers stream live from claude-opus-5-5; without a key the demo
    /// starts in offline replay mode and plays recorded answers with their real timing. A player build
    /// reads the environment variable or <c>&lt;build folder&gt;/UserSettings/OpenUISecrets.json</c>, never
    /// <c>.env</c> (see the sample README; a key shipped with a build can be extracted, so a real game
    /// calls its own backend through <c>ProviderPreset.Custom</c>).
    /// </summary>
    [AddComponentMenu("OpenUI/Samples/Chat Demo")]
    public sealed class ChatDemoApp : MonoBehaviour
    {
        public const string ThemeResource = "OpenUISamples/ChatDemo/ChatDemoTheme";

        [Tooltip("Optional. When empty, a screen-space panel is created at runtime.")]
        [SerializeField] private PanelSettings panelSettings;

        [Tooltip("Use the live model when a key is configured. Off: always replay recordings.")]
        [SerializeField] private bool preferLive = true;

        [Tooltip("Replay speed of the recorded answers (1 = the original timing).")]
        [SerializeField, Range(0.25f, 4f)] private float replaySpeed = 1f;

        [Tooltip("Send this prompt on start (useful for recording a video).")]
        [SerializeField] private string autoSendPrompt = "";

        private UIDocument _document;
        private ChatDemoView _view;
        private ChatController _controller;
        private bool _hasKey;

        public ChatController Controller => _controller;
        public ChatDemoView View => _view;

        private void Start()
        {
            _document = GetComponent<UIDocument>();
            if (_document == null) _document = gameObject.AddComponent<UIDocument>();
            if (_document.panelSettings == null)
                _document.panelSettings = panelSettings != null ? panelSettings : SamplePanels.ScreenSpace(ThemeResource);

            _hasKey = AnthropicBackend.IsConfigured();
            _view = new ChatDemoView();
            _view.style.position = Position.Absolute;
            _view.style.left = _view.style.top = _view.style.right = _view.style.bottom = 0;
            _document.rootVisualElement.Add(_view);

            _controller = new ChatController(_view, CreateBackend(preferLive && _hasKey)) { ProviderHint = Hint, ReplaySpeed = replaySpeed };
            _controller.Backend = _controller.Backend; // refresh the pill with the hint
            _view.ProviderClicked += ToggleProvider;

            if (!string.IsNullOrWhiteSpace(autoSendPrompt)) _ = _controller.Send(autoSendPrompt);
        }

        private IChatBackend CreateBackend(bool live) =>
            live ? new AnthropicBackend() : new ReplayBackend(replaySpeed);

        private void ToggleProvider()
        {
            if (!_hasKey)
            {
                _controller.Backend = _controller.Backend; // re-shows the hint
                return;
            }
            _controller.Backend = CreateBackend(!_controller.Backend.IsLive);
        }

        private string Hint(IChatBackend backend)
        {
            if (backend.IsLive) return "Live: answers stream from the Anthropic Messages API. Click to switch to offline replay.";
            return _hasKey
                ? "Offline replay of recorded claude-opus-5-5 answers. Click to go live."
                : "Offline replay: no ANTHROPIC_API_KEY found, so these are real claude-opus-5-5 answers replayed with their original streaming timing. Set the key and restart to go live: in the Editor an environment variable, UserSettings/OpenUISecrets.json or .env; in a player build the environment variable or <build folder>/UserSettings/OpenUISecrets.json (no .env). A key shipped with a build can be extracted: a real game should call its own backend (ProviderPreset.Custom).";
        }

        private void OnDestroy()
        {
            _controller?.Dispose();
            _view?.RemoveFromHierarchy();
        }
    }

    /// <summary>Runtime panel settings for the sample (no asset needed).</summary>
    internal static class SamplePanels
    {
        public static PanelSettings ScreenSpace(string themeResource)
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            settings.name = "ChatDemo Panel (runtime)";
            settings.themeStyleSheet = Resources.Load<ThemeStyleSheet>(themeResource);
            if (settings.themeStyleSheet == null)
            {
                Debug.LogWarning("OpenUI ChatDemo: theme " + themeResource + " not found; default controls will be unstyled.");
                settings.themeStyleSheet = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            }
            settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            settings.referenceResolution = new Vector2Int(1600, 900);
            settings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            settings.match = 0.5f;
            settings.clearColor = true;
            return settings;
        }
    }
}
