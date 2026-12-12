using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenUI.Components
{
    /// <summary>
    /// The bundled Lucide icon font (ISC, from the <c>lucide-static</c> npm package): the TTF in
    /// <c>Resources/OpenUI/lucide.ttf</c> and its name-to-codepoint map in
    /// <c>Resources/OpenUI/lucide-codepoints.json</c>. Both load lazily on first use.
    /// </summary>
    public static class LucideIcons
    {
        public const string FontResource = "OpenUI/lucide";
        public const string CodepointsResource = "OpenUI/lucide-codepoints";

        /// <summary>Drawn when neither the name nor its category resolves (react-ui's default).</summary>
        public const string DefaultFallbackName = "circle-dot";

        /// <summary>Drawn when the font itself is missing.</summary>
        public const string MissingFontGlyph = "●";

        /// <summary>Category to a representative icon, as in react-ui's <c>categoryFallbacks</c>.</summary>
        public static readonly IReadOnlyDictionary<string, string> CategoryFallbacks =
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["accessibility"] = "accessibility", ["account"] = "user", ["animals"] = "cat",
                ["arrows"] = "arrow-right", ["brands"] = "box", ["buildings"] = "building",
                ["charts"] = "chart-line", ["communication"] = "message-square", ["connectivity"] = "wifi",
                ["cursors"] = "mouse-pointer", ["design"] = "palette", ["development"] = "code",
                ["devices"] = "smartphone", ["emoji"] = "smile", ["files"] = "file",
                ["finance"] = "dollar-sign", ["food-beverage"] = "cooking-pot", ["gaming"] = "gamepad",
                ["home"] = "house", ["layout"] = "layout", ["mail"] = "mail", ["math"] = "calculator",
                ["medical"] = "heart-pulse", ["multimedia"] = "music", ["nature"] = "tree-pine",
                ["navigation"] = "map-pin", ["notifications"] = "bell", ["people"] = "users",
                ["photography"] = "camera", ["science"] = "microscope", ["seasons"] = "sun",
                ["security"] = "shield", ["shapes"] = "circle", ["shopping"] = "shopping-cart",
                ["social"] = "share-2", ["sports"] = "trophy", ["sustainability"] = "leaf",
                ["text"] = "type", ["time"] = "clock", ["tools"] = "wrench",
                ["transportation"] = "car", ["travel"] = "plane", ["weather"] = "cloud",
            };

        private static Dictionary<string, int> _codepoints;
        private static Font _font;
        private static bool _fontLoaded;

        /// <summary>The icon font, or null when the resource is missing.</summary>
        public static Font Font
        {
            get
            {
                if (!_fontLoaded)
                {
                    _fontLoaded = true;
                    _font = Resources.Load<Font>(FontResource);
                }
                return _font;
            }
        }

        /// <summary>Number of icon names (aliases included) the font knows.</summary>
        public static int Count => Codepoints.Count;

        private static Dictionary<string, int> Codepoints => _codepoints ??= LoadCodepoints();

        /// <summary>Sets the icon font on a label (no-op when the font is missing).</summary>
        public static void ApplyFont(VisualElement element)
        {
            var font = Font;
            if (font != null) element.style.unityFontDefinition = FontDefinition.FromFont(font);
        }

        /// <summary>
        /// The codepoint for a Lucide name. Accepts kebab-case (the canonical form), plus PascalCase,
        /// camelCase, snake_case and spaces, e.g. "CircleCheck" or "circle_check".
        /// </summary>
        public static bool TryGetCodepoint(string name, out int codepoint)
        {
            codepoint = 0;
            if (string.IsNullOrWhiteSpace(name)) return false;
            var map = Codepoints;
            var trimmed = name.Trim();
            if (map.TryGetValue(trimmed, out codepoint)) return true;
            var normalized = Normalize(trimmed);
            return map.TryGetValue(normalized, out codepoint);
        }

        public static bool IsKnown(string name) => TryGetCodepoint(name, out _);

        /// <summary>The glyph text for <paramref name="name"/>, or null when unknown.</summary>
        public static string GlyphFor(string name)
        {
            if (Font == null) return string.IsNullOrEmpty(name) ? null : MissingFontGlyph;
            return TryGetCodepoint(name, out var cp) ? char.ConvertFromUtf32(cp) : null;
        }

        /// <summary>The category's representative icon, else <see cref="DefaultFallbackName"/>.</summary>
        public static string FallbackGlyph(string category)
        {
            if (Font == null) return MissingFontGlyph;
            var key = category?.Trim().ToLowerInvariant() ?? "";
            if (CategoryFallbacks.TryGetValue(key, out var fallbackName) && TryGetCodepoint(fallbackName, out var cp))
                return char.ConvertFromUtf32(cp);
            return TryGetCodepoint(DefaultFallbackName, out cp) ? char.ConvertFromUtf32(cp) : MissingFontGlyph;
        }

        /// <summary>"CircleCheck" / "circle_check" / "Circle Check" to "circle-check".</summary>
        public static string Normalize(string name)
        {
            var sb = new StringBuilder(name.Length + 4);
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (c == '_' || c == ' ' || c == '-')
                {
                    if (sb.Length > 0 && sb[sb.Length - 1] != '-') sb.Append('-');
                    continue;
                }
                if (char.IsUpper(c))
                {
                    bool prevLowerOrDigit = i > 0 && (char.IsLower(name[i - 1]) || char.IsDigit(name[i - 1]));
                    if (prevLowerOrDigit && sb.Length > 0 && sb[sb.Length - 1] != '-') sb.Append('-');
                    sb.Append(char.ToLowerInvariant(c));
                }
                else if (char.IsDigit(c))
                {
                    // "Undo2" -> "undo-2", as lucide-react's export names map to kebab names.
                    if (i > 0 && char.IsLetter(name[i - 1]) && sb.Length > 0 && sb[sb.Length - 1] != '-') sb.Append('-');
                    sb.Append(c);
                }
                else sb.Append(c);
            }
            return sb.ToString().Trim('-');
        }

        private static Dictionary<string, int> LoadCodepoints()
        {
            var map = new Dictionary<string, int>(2600, StringComparer.Ordinal);
            var asset = Resources.Load<TextAsset>(CodepointsResource);
            if (asset != null) Parse(asset.text, map);
            return map;
        }

        /// <summary>Parses the flat <c>{"name": 57400, ...}</c> map.</summary>
        internal static void Parse(string json, Dictionary<string, int> into)
        {
            int i = 0, n = json.Length;
            while (i < n)
            {
                int q = json.IndexOf('"', i);
                if (q < 0) break;
                int end = json.IndexOf('"', q + 1);
                if (end < 0) break;
                var key = json.Substring(q + 1, end - q - 1);
                i = json.IndexOf(':', end) + 1;
                if (i <= 0) break;
                while (i < n && char.IsWhiteSpace(json[i])) i++;
                int value = 0;
                bool any = false;
                while (i < n && json[i] >= '0' && json[i] <= '9')
                {
                    value = value * 10 + (json[i] - '0');
                    i++;
                    any = true;
                }
                if (any) into[key] = value;
            }
        }
    }
}
