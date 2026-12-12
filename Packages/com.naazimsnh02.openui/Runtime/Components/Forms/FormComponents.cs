using OpenUI.Lang;
using OpenUI.UIToolkit;
using UnityEngine.UIElements;

namespace OpenUI.Components.Forms
{
    /// <summary>
    /// <c>Form(name, buttons, fields?)</c>: renders fields, then buttons, through <c>ctx.ForForm(name)</c>
    /// so every field inside writes under the form name and registers its rules with the form's
    /// validator in the session. Buttons gate submission with <c>ctx.ValidateBeforeAction</c>.
    /// </summary>
    public sealed class FormComponent : OpenUIComponent
    {
        private FormElement _root;
        private VisualElement _fields;
        private VisualElement _buttons;

        public FormElement Element => _root;

        protected override VisualElement Create(RenderContext ctx)
        {
            _root = new FormElement();
            OpenUITheme.AddStyleSheet(_root, FormUi.StyleSheet);
            _fields = new VisualElement();
            _fields.AddToClassList("oui-form__fields");
            _buttons = new VisualElement();
            _buttons.AddToClassList("oui-form__buttons");
            _root.Add(_fields);
            _root.Add(_buttons);
            return _root;
        }

        protected override void Update(Props props, RenderContext ctx)
        {
            var name = props.String("name", "") ?? "";
            _root.FormName = name;
            var formCtx = ctx.ForForm(name);
            _root.Validator = formCtx.Validator;
            formCtx.RenderChildren(_fields, props.Raw("fields"));
            formCtx.RenderChildren(_buttons, props.Raw("buttons"));
            FormUi.Show(_fields, _fields.childCount > 0);
            FormUi.Show(_buttons, _buttons.childCount > 0);
        }
    }

    /// <summary><c>FormControl(label, input, hint?)</c>: a label (with * when the input is required), the input, and a hint or the field error.</summary>
    public sealed class FormControlComponent : OpenUIComponent
    {
        private FormControlElement _root;

        public FormControlElement Element => _root;

        protected override VisualElement Create(RenderContext ctx)
        {
            _root = new FormControlElement();
            OpenUITheme.AddStyleSheet(_root, FormUi.StyleSheet);
            return _root;
        }

        protected override void Update(Props props, RenderContext ctx)
        {
            var input = props.Raw("input");
            bool required = input is ElementNode node && node.Props?["rules"] is OuiObject rules
                && rules["required"] is bool b && b;
            _root.SetLabel(props.String("label", ""), required);
            ctx.RenderChildren(_root.Input, input);
            _root.SetHint(props.String("hint"));
        }
    }

    /// <summary><c>Label(text)</c>.</summary>
    public sealed class LabelComponent : OpenUIComponent
    {
        private Label _label;

        protected override VisualElement Create(RenderContext ctx)
        {
            _label = FormUi.Text("oui-label");
            OpenUITheme.AddStyleSheet(_label, FormUi.StyleSheet);
            return _label;
        }

        protected override void Update(Props props, RenderContext ctx) => FormUi.SetText(_label, props.String("text", ""));
    }
}
