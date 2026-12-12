using OpenUI.UIToolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenUI.Components.Forms
{
    /// <summary>
    /// Shared by Input and TextArea: one <see cref="TextField"/> created once. Values are set with
    /// <c>SetValueWithoutNotify</c> only when they differ, so focus, caret and selection survive every
    /// re-render. Typing writes the field and clears its error; leaving the field validates it.
    /// </summary>
    public abstract class TextInputComponent : FieldComponent
    {
        /// <summary>The text field (exposed for tests and host customization).</summary>
        public TextField TextField { get; private set; }

        protected override void Build(VisualElement body)
        {
            TextField = OpenUIElements.PlainTextField();
            TextField.AddToClassList("oui-input");
            TextField.textEdition.hidePlaceholderOnFocus = false;
            TextField.RegisterValueChangedCallback(e =>
            {
                if (e.target != TextField) return;
                Write(e.newValue);
                ClearError();
            });
            TextField.RegisterCallback<FocusInEvent>(_ => ClearError());
            TextField.RegisterCallback<FocusOutEvent>(_ => ValidateIfRules());
            Configure(TextField);
            body.Add(TextField);
        }

        protected virtual void Configure(TextField field) { }

        protected override void Apply(Props props, RenderContext ctx)
        {
            var placeholder = props.String("placeholder", "") ?? "";
            if (TextField.textEdition.placeholder != placeholder) TextField.textEdition.placeholder = placeholder;
            ApplyKind(props);
            var text = ToText(StoredValue);
            if (TextField.value != text) TextField.SetValueWithoutNotify(text);
        }

        protected virtual void ApplyKind(Props props) { }

        private static string ToText(object value)
        {
            switch (value)
            {
                case null: return "";
                case string s: return s;
                case bool b: return b ? "true" : "false";
                default:
                    return FormUi.TryNumber(value, out var d) ? Props.FormatNumber(d) : "";
            }
        }
    }

    /// <summary><c>Input(name, placeholder?, type?, rules?, value?)</c>: text, email, password, number or url.</summary>
    public sealed class InputComponent : TextInputComponent
    {
        private string _type;

        protected override string ComponentType => "input";

        protected override void ApplyKind(Props props)
        {
            var type = props.String("type", "text") ?? "text";
            if (type == _type) return;
            if (_type != null) TextField.RemoveFromClassList("oui-input--" + _type);
            _type = type;
            TextField.AddToClassList("oui-input--" + type);
            TextField.isPasswordField = type == "password";
            TextField.maskChar = '•';
            switch (type)
            {
                case "email": TextField.keyboardType = TouchScreenKeyboardType.EmailAddress; break;
                case "number": TextField.keyboardType = TouchScreenKeyboardType.DecimalPad; break;
                case "url": TextField.keyboardType = TouchScreenKeyboardType.URL; break;
                default: TextField.keyboardType = TouchScreenKeyboardType.Default; break;
            }
        }
    }

    /// <summary><c>TextArea(name, placeholder?, rows?, rules?, value?)</c>: multiline, wrapping, sized by rows.</summary>
    public sealed class TextAreaComponent : TextInputComponent
    {
        /// <summary>Height of one text row in pixels at the default font size.</summary>
        public const float RowHeight = 20f;

        private int _rows = -1;

        protected override string ComponentType => "textarea";

        protected override void Configure(TextField field)
        {
            field.multiline = true;
            field.AddToClassList("oui-textarea");
            field.verticalScrollerVisibility = ScrollerVisibility.Auto;
        }

        protected override void ApplyKind(Props props)
        {
            int rows = Mathf.Clamp((int)props.Number("rows", 3), 1, 30);
            if (rows == _rows) return;
            _rows = rows;
            // Rows plus the input's vertical padding (2 x 6px) and border.
            TextField.style.minHeight = rows * RowHeight + 16f;
        }
    }
}
