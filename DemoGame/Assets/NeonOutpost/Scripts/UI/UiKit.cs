using OpenUI.Components;
using UnityEngine;
using UnityEngine.UIElements;

namespace NeonOutpost
{
    /// <summary>Small helpers for building the game's UI Toolkit chrome in code.</summary>
    public static class UiKit
    {
        public const string ThemeResource = "NeonOutpost/UI/NeonOutpostTheme";

        public static Label Text(string text, string className, VisualElement parent = null)
        {
            var l = new Label(text);
            l.AddToClassList(className);
            parent?.Add(l);
            return l;
        }

        public static VisualElement Box(string className, VisualElement parent = null)
        {
            var v = new VisualElement();
            v.AddToClassList(className);
            parent?.Add(v);
            return v;
        }

        /// <summary>A Lucide icon glyph (the package's icon font).</summary>
        public static Label Icon(string name, string className, VisualElement parent = null)
        {
            var l = Text(LucideIcons.GlyphFor(name), className, parent);
            LucideIcons.ApplyFont(l);
            return l;
        }

        public static void AddStyle(VisualElement element, string resource)
        {
            var sheet = Resources.Load<StyleSheet>(resource);
            if (sheet != null) element.styleSheets.Add(sheet);
            else Debug.LogWarning("NeonOutpost: style sheet missing: " + resource);
        }

        public static void Fill(VisualElement e)
        {
            e.style.position = Position.Absolute;
            e.style.left = e.style.top = e.style.right = e.style.bottom = 0;
        }

        public static PanelSettings Panel(string name, RenderTexture target = null)
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            settings.name = name;
            settings.themeStyleSheet = Resources.Load<ThemeStyleSheet>(ThemeResource);
            if (settings.themeStyleSheet == null) settings.themeStyleSheet = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.targetTexture = target;
            settings.clearColor = target != null;
            settings.colorClearValue = new Color(0f, 0f, 0f, 0f);
            return settings;
        }
    }
}
