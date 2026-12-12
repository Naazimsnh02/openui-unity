// Port of lang-core/src/runtime/renderer/state.ts (field access) and runtime/state-field.ts @ d347e54
using System;

namespace OpenUI.Lang
{
    /// <summary>
    /// Form fields live in the session's <see cref="StateStore"/> next to the <c>$vars</c>: a field
    /// inside <c>Form("contact", ...)</c> is <c>store["contact"]["email"]</c>, a page-level field is
    /// <c>store["note"]</c>, and each is stored as <c>{ value, componentType }</c>.
    /// </summary>
    public static class FormState
    {
        /// <summary>Unwrap a <c>{ value, componentType }</c> field entry to its value.</summary>
        public static object UnwrapFieldValue(object v) =>
            v is OuiObject o && o.ContainsKey("value") ? o["value"] : v;

        /// <summary>A field's value: page level when <paramref name="formName"/> is null or empty.</summary>
        public static object GetFieldValue(StateStore store, string formName, string name)
        {
            if (name == null) return null;
            if (string.IsNullOrEmpty(formName)) return UnwrapFieldValue(store.Get(name));
            if (!(store.Get(formName) is OuiObject formData)) return null;
            return UnwrapFieldValue(formData[name]);
        }

        /// <summary>True when the field has a stored entry (JS: the value is not undefined).</summary>
        public static bool HasFieldValue(StateStore store, string formName, string name)
        {
            if (name == null) return false;
            if (string.IsNullOrEmpty(formName)) return store.Has(name);
            return store.Get(formName) is OuiObject formData && formData.ContainsKey(name);
        }

        /// <summary>Stores <c>{ value, componentType }</c> for the field.</summary>
        public static void SetFieldValue(StateStore store, string formName, string componentType, string name, object value)
        {
            if (name == null) return;
            // JSON drops an undefined componentType; so does this.
            var wrapped = new OuiObject { ["value"] = value };
            if (componentType != null) wrapped["componentType"] = componentType;
            if (string.IsNullOrEmpty(formName))
            {
                store.Set(name, wrapped);
                return;
            }
            var next = new OuiObject();
            if (store.Get(formName) is OuiObject formData)
                foreach (var kv in formData) next[kv.Key] = kv.Value;
            next[name] = wrapped;
            store.Set(formName, next);
        }

        /// <summary>The form state an action event carries: <c>{ formName: fields }</c>, or the whole store.</summary>
        public static OuiObject GetFormPayload(StateStore store, string formName)
        {
            if (!string.IsNullOrEmpty(formName) && store.Get(formName) is OuiObject raw)
                return new OuiObject { [formName] = raw };
            return store.GetSnapshot();
        }

        /// <summary>
        /// Resolves a component's value the way react-lang's <c>useStateField</c> does: a bound
        /// <c>$var</c> (or <c>$var = expr</c>) reads and writes the variable; anything else is a form
        /// or page-level field whose stored value wins over the prop.
        /// </summary>
        public static StateField Resolve(StateStore store, EvaluationContext context, string name, object valueProp,
            string componentType, string formName)
        {
            switch (valueProp)
            {
                case StateBinding binding:
                {
                    var target = binding.Name;
                    return new StateField(name, true, () => store.Get(target), v => store.Set(target, v));
                }
                case ReactiveAssign assign:
                {
                    var target = assign.Target;
                    var expr = assign.Expr;
                    return new StateField(name, true, () => store.Get(target), v =>
                    {
                        var ctx = context?.Copy() ?? new EvaluationContext { GetState = n => UnwrapFieldValue(store.Get(n)) };
                        ctx.ExtraScope = new OuiObject { ["$value"] = v };
                        store.Set(target, expr != null ? Evaluator.Evaluate(expr, ctx) : v);
                    });
                }
                default:
                    return new StateField(
                        name,
                        false,
                        () => GetFieldValue(store, formName, name) ?? valueProp,
                        v => SetFieldValue(store, formName, componentType, name, v));
            }
        }
    }

    /// <summary>A component's default value, persisted once streaming finishes unless the user set one.</summary>
    public sealed class DefaultValueRequest
    {
        public string FormName;
        public string ComponentType;
        public string Name;
        /// <summary>False when the field has no value yet (JS undefined).</summary>
        public bool HasExistingValue;
        public object DefaultValue;
        public bool HasDefaultValue = true;
    }
}
