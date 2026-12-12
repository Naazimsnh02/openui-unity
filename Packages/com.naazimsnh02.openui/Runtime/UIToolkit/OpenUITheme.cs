using UnityEngine;
using UnityEngine.UIElements;

namespace OpenUI.UIToolkit
{
    public enum ThemeMode
    {
        Dark,
        Light,
    }

    /// <summary>
    /// Loads the OpenUI stylesheets and switches themes. <c>tokens.uss</c> defines the
    /// <c>--oui-*</c> custom properties (colors, radii, spacing, type scale); the theme sheets only
    /// override tokens under <see cref="DarkClassName"/> / <see cref="LightClassName"/>; components
    /// reference tokens only. To restyle, add your own USS after ours and override the tokens.
    /// </summary>
    public static class OpenUITheme
    {
        public const string DarkClassName = "oui-theme-dark";
        public const string LightClassName = "oui-theme-light";

        /// <summary>Resources paths, in load order.</summary>
        public static readonly string[] StyleSheets =
        {
            "OpenUI/tokens",
            "OpenUI/theme-dark",
            "OpenUI/theme-light",
            "OpenUI/base",
        };

        /// <summary>Adds the kernel stylesheets to <paramref name="element"/> once.</summary>
        public static void AddStyleSheets(VisualElement element)
        {
            foreach (var path in StyleSheets) AddStyleSheet(element, path);
        }

        /// <summary>Adds a stylesheet from Resources (e.g. a component group's USS) once. Returns false if missing.</summary>
        public static bool AddStyleSheet(VisualElement element, string resourcesPath)
        {
            var sheet = Resources.Load<StyleSheet>(resourcesPath);
            if (sheet == null) return false;
            if (!element.styleSheets.Contains(sheet)) element.styleSheets.Add(sheet);
            return true;
        }

        public static string ClassNameFor(ThemeMode mode) => mode == ThemeMode.Light ? LightClassName : DarkClassName;

        /// <summary>Switches theme classes in place: no element is rebuilt.</summary>
        public static void Apply(VisualElement element, ThemeMode mode)
        {
            element.EnableInClassList(DarkClassName, mode == ThemeMode.Dark);
            element.EnableInClassList(LightClassName, mode == ThemeMode.Light);
        }
    }
}
