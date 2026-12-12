using UnityEngine.UIElements;

namespace OpenUI.UIToolkit
{
    /// <summary>
    /// Factories for elements that show model-written text. Rich text is off: the model's text is
    /// data, so a stray <c>&lt;size=500&gt;</c> or <c>&lt;link&gt;</c> in an answer must print as typed,
    /// not restyle the UI. Use these instead of <c>new Label()</c> / <c>new TextField()</c>.
    /// </summary>
    public static class OpenUIElements
    {
        public const string TextClassName = "oui-text";

        /// <summary>A Label with rich text disabled and the <c>oui-text</c> class.</summary>
        public static Label PlainLabel(string text = null, string className = null)
        {
            var label = new Label(text ?? string.Empty) { enableRichText = false };
            label.AddToClassList(TextClassName);
            if (!string.IsNullOrEmpty(className)) label.AddToClassList(className);
            return label;
        }

        /// <summary>A TextField with rich text disabled (the value is user or model text, never markup).</summary>
        public static TextField PlainTextField(string label = null, bool multiline = false)
        {
            var field = new TextField(label) { multiline = multiline };
            DisableRichText(field);
            return field;
        }

        /// <summary>Turns off rich text on a text element and its text-bearing children.</summary>
        public static void DisableRichText(VisualElement element)
        {
            if (element is TextElement te) te.enableRichText = false;
            element.Query<TextElement>().ForEach(t => t.enableRichText = false);
        }
    }
}
