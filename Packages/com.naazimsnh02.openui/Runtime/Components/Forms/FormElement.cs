using System.Collections.Generic;
using OpenUI.Lang;
using UnityEngine.UIElements;

namespace OpenUI.Components.Forms
{
    /// <summary>
    /// Root element of a <c>Form</c>. Validation lives in the session: <see cref="Validator"/> is the
    /// form's <see cref="FieldValidator"/> (react-lang's form validation context), and buttons gate
    /// submission with <c>RenderContext.ValidateBeforeAction</c>.
    /// </summary>
    public sealed class FormElement : VisualElement
    {
        public const string UssClassName = "oui-form";

        public FormElement()
        {
            AddToClassList(UssClassName);
        }

        /// <summary>The form name the fields write under.</summary>
        public string FormName { get; internal set; }

        /// <summary>The session's validator for this form, or null before the form has a name.</summary>
        public FieldValidator Validator { get; internal set; }

        /// <summary>The fields that belong to this form (nested forms keep their own fields).</summary>
        public List<FieldElement> Fields()
        {
            var result = new List<FieldElement>();
            this.Query<FieldElement>().ForEach(f =>
            {
                if (f.GetFirstAncestorOfType<FormElement>() == this) result.Add(f);
            });
            return result;
        }

        /// <summary>Validates every registered field (errors show on the next render); true when all pass.</summary>
        public bool ValidateAll() => Validator?.ValidateForm() ?? true;

        /// <summary>The current error per field name, from the session's validator.</summary>
        public Dictionary<string, string> Errors()
        {
            var result = new Dictionary<string, string>();
            if (Validator != null)
                foreach (var kv in Validator.Errors) result[kv.Key] = kv.Value;
            return result;
        }
    }
}
