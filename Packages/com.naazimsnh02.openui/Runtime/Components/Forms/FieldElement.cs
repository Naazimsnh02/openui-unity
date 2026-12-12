using UnityEngine.UIElements;

namespace OpenUI.Components.Forms
{
    /// <summary>
    /// Root element of every form field (Input, Select, Slider, ...). Holds the control and, when the
    /// field is not inside a <c>FormControl</c>, its own inline error line.
    /// </summary>
    public sealed class FieldElement : VisualElement
    {
        public const string UssClassName = "oui-field";
        public const string InvalidUssClassName = "oui-field--invalid";

        private readonly FieldComponent _owner;
        private readonly VisualElement _errorRow;
        private readonly Label _errorText;

        internal FieldElement(FieldComponent owner)
        {
            _owner = owner;
            AddToClassList(UssClassName);
            Body = new VisualElement();
            Body.AddToClassList("oui-field__body");
            Add(Body);

            _errorRow = new VisualElement();
            _errorRow.AddToClassList("oui-field__error");
            _errorRow.Add(FormUi.AlertGlyph());
            _errorText = FormUi.Text("oui-field__error-text");
            _errorRow.Add(_errorText);
            _errorRow.style.display = DisplayStyle.None;
            Add(_errorRow);
        }

        /// <summary>Where the control lives.</summary>
        public VisualElement Body { get; }

        /// <summary>The field name (the <c>name</c> prop).</summary>
        public string FieldName => _owner.Name;

        /// <summary>The error shown now, or null.</summary>
        public string Error { get; private set; }

        /// <summary>The component drawing this field.</summary>
        public FieldComponent Component => _owner;

        /// <summary>Runs the field's rules against its current value and shows the result. True when valid.</summary>
        public bool Validate() => _owner.Validate();

        internal void SetError(string message)
        {
            Error = message;
            EnableInClassList(InvalidUssClassName, message != null);
            var control = GetFirstAncestorOfType<FormControlElement>();
            if (control != null)
            {
                control.SetError(message);
                _errorRow.style.display = DisplayStyle.None;
                return;
            }
            _errorText.text = message ?? "";
            _errorRow.style.display = message != null ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }

    /// <summary>Root of a <c>FormControl</c>: label, the input slot, and a hint that an error replaces.</summary>
    public sealed class FormControlElement : VisualElement
    {
        public const string UssClassName = "oui-form-control";

        private readonly Label _label;
        private readonly Label _required;
        private readonly VisualElement _message;
        private readonly VisualElement _alert;
        private readonly Label _messageText;
        private string _hint;

        public FormControlElement()
        {
            AddToClassList(UssClassName);
            var header = new VisualElement();
            header.AddToClassList("oui-form-control__header");
            _label = FormUi.Text("oui-form-control__label");
            _required = FormUi.Text("oui-form-control__required");
            _required.text = "*";
            header.Add(_label);
            header.Add(_required);
            Add(header);

            Input = new VisualElement();
            Input.AddToClassList("oui-form-control__input");
            Add(Input);

            _message = new VisualElement();
            _message.AddToClassList("oui-form-control__message");
            _alert = FormUi.AlertGlyph();
            _message.Add(_alert);
            _messageText = FormUi.Text("oui-form-control__message-text");
            _message.Add(_messageText);
            Add(_message);
            Refresh();
        }

        /// <summary>The slot the input is reconciled into (owned by the reconciler).</summary>
        public VisualElement Input { get; }

        public string Error { get; private set; }

        public string LabelText => _label.text;

        public string MessageText => _messageText.text;

        internal void SetLabel(string text, bool required)
        {
            if (_label.text != text) _label.text = text;
            _required.style.display = required ? DisplayStyle.Flex : DisplayStyle.None;
            _label.style.display = string.IsNullOrEmpty(text) && !required ? DisplayStyle.None : DisplayStyle.Flex;
        }

        internal void SetHint(string hint)
        {
            if (_hint == hint) return;
            _hint = hint;
            Refresh();
        }

        internal void SetError(string error)
        {
            if (Error == error) return;
            Error = error;
            Refresh();
        }

        private void Refresh()
        {
            bool hasError = !string.IsNullOrEmpty(Error);
            var text = hasError ? Error : _hint;
            _messageText.text = text ?? "";
            _message.EnableInClassList("oui-form-control__message--error", hasError);
            _alert.style.display = hasError ? DisplayStyle.Flex : DisplayStyle.None;
            _message.style.display = string.IsNullOrEmpty(text) ? DisplayStyle.None : DisplayStyle.Flex;
            EnableInClassList("oui-form-control--invalid", hasError);
        }
    }
}
