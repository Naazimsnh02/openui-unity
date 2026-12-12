using OpenUI.Lang;
using UnityEngine.UIElements;

namespace OpenUI.UIToolkit
{
    /// <summary>
    /// What a component can ask of the renderer while it creates or updates its UI. Each mounted
    /// component gets its own context; keep it and use it from callbacks (clicks, value changes).
    /// </summary>
    public sealed class RenderContext
    {
        private readonly NodeTree _tree;
        private readonly Mount _owner;

        internal RenderContext(NodeTree tree, Mount owner, string formName)
        {
            _tree = tree;
            _owner = owner;
            FormName = formName;
        }

        /// <summary>True while the answer is still arriving. Interactive components should look disabled.</summary>
        public bool IsStreaming => _tree.IsStreaming;

        /// <summary>Name of the enclosing <c>Form</c>, or null at page level.</summary>
        public string FormName { get; internal set; }

        public bool IsQueryLoading => _tree.Host?.IsQueryLoading ?? false;

        /// <summary>The element this context belongs to (latest props), or null at the root.</summary>
        public ElementNode Element => _owner?.Node;

        /// <summary>
        /// Reconciles child elements (an element, or a possibly nested list of elements; nulls are
        /// skipped, strings and numbers draw as text) into a container this component owns. Children
        /// are matched by identity, so unchanged ones keep their VisualElements, focus and state.
        /// </summary>
        public void RenderChildren(VisualElement container, object value) =>
            _tree.RenderSlot(_owner, container, value, this);

        /// <summary>Disposes the children rendered into <paramref name="container"/> (e.g. a closed panel).</summary>
        public void ClearChildren(VisualElement container) => _tree.ClearSlot(_owner, container);

        /// <summary>
        /// A context whose children belong to form <paramref name="formName"/>: a <c>Form</c>
        /// component renders its fields through it so their values are stored per form.
        /// </summary>
        public RenderContext ForForm(string formName) => new RenderContext(_tree, _owner, formName);

        /// <summary>A readable, writable value for an input: bound <c>$var</c>, form field, or page-level state.</summary>
        public StateField Field(string name, object valueProp, string componentType) =>
            _tree.Host.Field(name, valueProp, componentType, FormName);

        /// <summary>The host's form surface (validation, defaults, form state), or null when the host has none.</summary>
        public IFormHost Forms => _tree.Host as IFormHost;

        /// <summary>
        /// The validator of the enclosing form; null outside a form (react-lang's <c>useFormValidation</c>:
        /// fields at page level are not validated). Fields register their rules with it, and errors
        /// shown next to a field are read from it.
        /// </summary>
        public FieldValidator Validator => string.IsNullOrEmpty(FormName) ? null : Forms?.Validator(FormName);

        /// <summary>
        /// react-ui's Button rule: false when a button inside a form must not fire because the form
        /// fails validation (primary variant, and a plan that sends something or no plan). Errors
        /// become visible through <see cref="Validator"/>.
        /// </summary>
        public bool ValidateBeforeAction(ActionPlan action, string variant)
        {
            var forms = Forms;
            return forms == null || string.IsNullOrEmpty(FormName) || forms.ValidateBeforeAction(FormName, action, variant);
        }

        /// <summary>
        /// Persists a component's default into form state once the stream has ended, unless the field
        /// already has a value (react-ui's <c>useHydrateDefaultFieldValue</c>). Not a user change:
        /// the host's state callback is not raised.
        /// </summary>
        public void ApplyDefault(string componentType, string name, object defaultValue)
        {
            if (IsStreaming || string.IsNullOrEmpty(name) || defaultValue == null) return;
            Forms?.ApplyDefault(new DefaultValueRequest
            {
                FormName = FormName,
                ComponentType = componentType,
                Name = name,
                DefaultValue = defaultValue,
            });
        }

        /// <summary>
        /// Runs an action plan; a null plan sends the label to the assistant. Ignored while the
        /// answer streams (queries and mutations only run after the stream completes), except a
        /// plan that only opens URLs: links work mid-stream, as an HTML anchor does.
        /// </summary>
        public void Trigger(string label, ActionPlan action)
        {
            if (IsStreaming && !IsOpenUrlOnly(action)) return;
            _tree.Host.Trigger(label, FormName, action);
        }

        /// <summary>True for a non-empty plan whose every step is <c>open_url</c>.</summary>
        public static bool IsOpenUrlOnly(ActionPlan action)
        {
            if (action?.Steps == null || action.Steps.Count == 0) return false;
            foreach (var step in action.Steps)
                if (step == null || step.Type != ActionStepTypes.OpenUrl) return false;
            return true;
        }
    }
}
