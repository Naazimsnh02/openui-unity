using UnityEngine;
using UnityEngine.UIElements;

namespace OpenUI.Samples.CustomComponent
{
    /// <summary>Entry point of the CustomComponent scene: a UIDocument hosting <see cref="CustomComponentView"/>.</summary>
    [AddComponentMenu("OpenUI/Samples/Custom Component")]
    public sealed class CustomComponentApp : MonoBehaviour
    {
        public const string ThemeResource = "OpenUISamples/CustomComponent/CustomComponentTheme";

        [Tooltip("Optional. When empty, a screen-space panel is created at runtime.")]
        [SerializeField] private PanelSettings panelSettings;

        private CustomComponentView _view;

        public CustomComponentView View => _view;

        private void Start()
        {
            var document = GetComponent<UIDocument>();
            if (document == null) document = gameObject.AddComponent<UIDocument>();
            if (document.panelSettings == null) document.panelSettings = panelSettings != null ? panelSettings : CreatePanel();

            _view = new CustomComponentView();
            _view.style.position = Position.Absolute;
            _view.style.left = _view.style.top = _view.style.right = _view.style.bottom = 0;
            document.rootVisualElement.Add(_view);
            _ = _view.Replay();
        }

        private void OnDestroy()
        {
            _view?.View.ClearAnswer();
            _view?.RemoveFromHierarchy();
        }

        private static PanelSettings CreatePanel()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            settings.name = "CustomComponent Panel (runtime)";
            settings.themeStyleSheet = Resources.Load<ThemeStyleSheet>(ThemeResource);
            if (settings.themeStyleSheet == null) settings.themeStyleSheet = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            settings.referenceResolution = new Vector2Int(1600, 900);
            settings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            settings.match = 0.5f;
            return settings;
        }
    }
}
