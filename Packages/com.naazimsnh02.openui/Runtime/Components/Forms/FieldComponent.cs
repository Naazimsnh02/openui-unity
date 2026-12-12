using System.Collections.Generic;
using OpenUI.Lang;
using OpenUI.UIToolkit;
using UnityEngine.UIElements;

namespace OpenUI.Components.Forms
{
    /// <summary>
    /// Base for every form field. Resolves the value through <c>ctx.Field</c> on every read (a bound
    /// <c>$var</c>, the enclosing form's field, or page-level state), parses <c>rules</c> and registers
    /// them with the enclosing form's validator in the session (<c>ctx.Validator</c>), shows the
    /// session's error for the field inline, and disables the control while the answer streams.
    /// As in react-ui, fields outside a <c>Form</c> are not validated.
    /// Subclasses build their control once in <see cref="Build"/> and apply props in place in <see cref="Apply"/>.
    /// </summary>
    public abstract class FieldComponent : OpenUIComponent
    {
        private Props _props;
        private FieldValidator _registeredWith;
        private string _registeredName;

        /// <summary>The field root; holds the control in <see cref="FieldElement.Body"/>.</summary>
        protected FieldElement FieldRoot { get; private set; }

        /// <summary>The context of the latest Update; use it from callbacks.</summary>
        protected RenderContext Ctx { get; private set; }

        /// <summary>The latest props.</summary>
        protected Props CurrentProps => _props;

        /// <summary>The field name (<c>name</c> prop), "" until it streams in.</summary>
        public string Name { get; private set; } = "";

        /// <summary>The parsed <c>rules</c> prop.</summary>
        protected List<ParsedRule> Rules { get; private set; } = new List<ParsedRule>();

        protected bool HasRules => Rules.Count > 0;

        protected bool IsStreaming => Ctx != null && Ctx.IsStreaming;

        /// <summary>Stored with form values as <c>componentType</c>.</summary>
        protected abstract string ComponentType { get; }

        /// <summary>True when the <c>value</c> prop is a <c>$binding</c> (otherwise the prop is ignored for state).</summary>
        protected virtual bool HasValueProp => true;

        /// <summary>The field's state, resolved fresh (never cached).</summary>
        protected StateField State =>
            Ctx?.Field(Name, HasValueProp ? _props.Raw("value") : null, ComponentType);

        /// <summary>The stored value, or null.</summary>
        protected object StoredValue => State?.Value;

        protected sealed override VisualElement Create(RenderContext ctx)
        {
            Ctx = ctx;
            FieldRoot = new FieldElement(this);
            FieldRoot.AddToClassList("oui-field--" + ComponentType.ToLowerInvariant());
            OpenUITheme.AddStyleSheet(FieldRoot, FormUi.StyleSheet);
            Build(FieldRoot.Body);
            return FieldRoot;
        }

        protected sealed override void Update(Props props, RenderContext ctx)
        {
            Ctx = ctx;
            _props = props;
            Name = props.String("name", "") ?? "";
            Rules = RuleValidation.ParseStructuredRules(props.Raw("rules"));
            Apply(props, ctx);
            SyncValidation();
            FieldRoot.SetEnabled(!ctx.IsStreaming);
        }

        protected override void OnUnmount() => Unregister();

        /// <summary>
        /// Registers the rules with the form's validator once streaming has ended (react-ui fields do
        /// this in an effect), and shows the validator's current error for the field.
        /// </summary>
        private void SyncValidation()
        {
            var validator = Ctx.Validator;
            if (validator != null && HasRules && Name.Length > 0 && !Ctx.IsStreaming)
            {
                if (!ReferenceEquals(validator, _registeredWith) || _registeredName != Name) Unregister();
                validator.RegisterField(Name, Rules, () => ValidationValue);
                _registeredWith = validator;
                _registeredName = Name;
            }
            else
            {
                Unregister();
            }
            ShowError();
        }

        private void Unregister()
        {
            _registeredWith?.UnregisterField(_registeredName);
            _registeredWith = null;
            _registeredName = null;
        }

        private void ShowError()
        {
            var error = Name.Length > 0 ? Ctx?.Validator?.GetFieldError(Name) : null;
            if (FieldRoot.Error != error) FieldRoot.SetError(error);
        }

        /// <summary>Builds the control once.</summary>
        protected abstract void Build(VisualElement body);

        /// <summary>Applies props and the current state in place. Must be idempotent and cheap.</summary>
        protected abstract void Apply(Props props, RenderContext ctx);

        /// <summary>The value the rules check (react-ui: the stored field value).</summary>
        protected virtual object ValidationValue => StoredValue;

        /// <summary>
        /// Runs the rules on <see cref="ValidationValue"/> through the form's validator and shows the
        /// result. True when valid, and always outside a form or without rules.
        /// </summary>
        public bool Validate()
        {
            var validator = Ctx?.Validator;
            if (validator == null || !HasRules || Name.Length == 0) return true;
            bool ok = validator.ValidateField(Name, ValidationValue, Rules);
            ShowError();
            return ok;
        }

        /// <summary>Validates only when the field has rules (after a change or blur).</summary>
        protected void ValidateIfRules()
        {
            if (HasRules) Validate();
        }

        /// <summary>Clears the field's error in the form's validator (focus, typing).</summary>
        protected void ClearError()
        {
            if (Name.Length == 0) return;
            Ctx?.Validator?.ClearFieldError(Name);
            ShowError();
        }

        /// <summary>Writes a user change. Ignored while streaming (interactions are disabled) and before the name arrives.</summary>
        protected void Write(object value)
        {
            if (IsStreaming || Name.Length == 0) return;
            State?.SetValue(value);
        }

        /// <summary>
        /// Persists a default into form state through the session (react-ui's
        /// <c>useHydrateDefaultFieldValue</c>, used by Chips and OptionCards only): once the stream has
        /// ended, only when nothing is stored, and without notifying the host. Never writes a bound $var.
        /// </summary>
        protected void ApplyDefault(object defaultValue)
        {
            if (IsStreaming || defaultValue == null || Name.Length == 0) return;
            var state = State;
            if (state == null || state.IsBound || state.Value != null) return;
            Ctx.ApplyDefault(ComponentType, Name, defaultValue);
        }
    }

    /// <summary>A data-only item (SelectItem, RadioItem, ...): its parent draws it, so it renders nothing alone.</summary>
    internal sealed class ItemComponent : OpenUIComponent
    {
        protected override VisualElement Create(RenderContext ctx)
        {
            var el = new VisualElement { pickingMode = PickingMode.Ignore };
            el.AddToClassList("oui-form-item");
            el.style.display = DisplayStyle.None;
            return el;
        }

        protected override void Update(Props props, RenderContext ctx) { }
    }
}
