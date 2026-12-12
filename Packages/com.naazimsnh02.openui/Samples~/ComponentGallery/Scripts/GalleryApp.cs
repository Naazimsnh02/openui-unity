using UnityEngine;
using UnityEngine.UIElements;

namespace OpenUI.Samples.ComponentGallery
{
    /// <summary>Entry point of the ComponentGallery scene: a UIDocument hosting <see cref="GalleryView"/>.</summary>
    [AddComponentMenu("OpenUI/Samples/Component Gallery")]
    public sealed class GalleryApp : MonoBehaviour
    {
        public const string ThemeResource = "OpenUISamples/ComponentGallery/ComponentGalleryTheme";

        [Tooltip("Optional. When empty, a screen-space panel is created at runtime.")]
        [SerializeField] private PanelSettings panelSettings;

        [Tooltip("Component to open first (e.g. BarChart). Empty opens the showcase dashboard.")]
        [SerializeField] private string startWith = "";

        private GalleryView _view;

        public GalleryView View => _view;

        private void Start()
        {
            var document = GetComponent<UIDocument>();
            if (document == null) document = gameObject.AddComponent<UIDocument>();
            if (document.panelSettings == null) document.panelSettings = panelSettings != null ? panelSettings : CreatePanel();

            _view = new GalleryView();
            _view.style.position = Position.Absolute;
            _view.style.left = _view.style.top = _view.style.right = _view.style.bottom = 0;
            document.rootVisualElement.Add(_view);
            if (!string.IsNullOrEmpty(startWith))
                foreach (var e in _view.Entries)
                    if (e.Name == startWith) { _view.Select(e); break; }
        }

        private void OnDestroy() => _view?.RemoveFromHierarchy();

        private static PanelSettings CreatePanel()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            settings.name = "ComponentGallery Panel (runtime)";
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
