// Port of lang-core/src/runtime/field-validator.ts @ d347e54
using System;
using System.Collections.Generic;

namespace OpenUI.Lang
{
    /// <summary>
    /// Validation for one form: fields register their rules and a value getter; a submit validates
    /// every registered field. The first failing rule is the field's error. Rules come from
    /// <see cref="RuleValidation.ParseRules"/> (the <c>rules</c> prop).
    /// </summary>
    public sealed class FieldValidator
    {
        private sealed class Registration
        {
            public List<ParsedRule> Rules;
            public Func<object> GetValue;
        }

        private readonly Dictionary<string, Registration> _fields = new Dictionary<string, Registration>(StringComparer.Ordinal);
        private readonly List<string> _order = new List<string>();
        private Dictionary<string, string> _errors = new Dictionary<string, string>(StringComparer.Ordinal);

        public FieldValidator(string formName = null)
        {
            FormName = formName;
        }

        /// <summary>The form these fields belong to; null at page level.</summary>
        public string FormName { get; }

        /// <summary>Raised when any field's error changes.</summary>
        public event Action Changed;

        /// <summary>Custom validators by rule name, consulted after the built-in ones.</summary>
        public IDictionary<string, ValidatorFn> CustomValidators { get; set; }

        /// <summary>The field's current error message, or null.</summary>
        public string GetFieldError(string name) =>
            name != null && _errors.TryGetValue(name, out var e) ? e : null;

        /// <summary>The current errors by field name (fields without an error are absent).</summary>
        public IReadOnlyDictionary<string, string> Errors => _errors;

        /// <summary>Validates one value (e.g. on blur) and records its error; true when it passes.</summary>
        public bool ValidateField(string name, object value, List<ParsedRule> rules)
        {
            var error = RuleValidation.Validate(Unwrap(value), rules ?? new List<ParsedRule>(), CustomValidators);
            SetError(name, error);
            return error == null;
        }

        public void RegisterField(string name, List<ParsedRule> rules, Func<object> getValue)
        {
            if (name == null) return;
            if (!_fields.ContainsKey(name)) _order.Add(name);
            _fields[name] = new Registration { Rules = rules ?? new List<ParsedRule>(), GetValue = getValue };
        }

        public void UnregisterField(string name)
        {
            if (name == null || !_fields.Remove(name)) return;
            _order.Remove(name);
        }

        public bool IsRegistered(string name) => name != null && _fields.ContainsKey(name);

        /// <summary>Validates every registered field; the form submits only when this returns true.</summary>
        public bool ValidateForm()
        {
            bool allValid = true;
            var next = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var name in _order)
            {
                var reg = _fields[name];
                object value;
                try { value = reg.GetValue?.Invoke(); }
                catch (Exception) { value = null; }
                var error = RuleValidation.Validate(Unwrap(value), reg.Rules, CustomValidators);
                if (error != null)
                {
                    next[name] = error;
                    allValid = false;
                }
            }
            bool changed = next.Count != _errors.Count;
            if (!changed)
                foreach (var kv in next)
                    if (!_errors.TryGetValue(kv.Key, out var old) || old != kv.Value) { changed = true; break; }
            _errors = next;
            if (changed) Changed?.Invoke();
            return allValid;
        }

        public void ClearFieldError(string name) => SetError(name, null);

        /// <summary>Forgets every error and registration.</summary>
        public void Clear()
        {
            bool had = _errors.Count > 0;
            _errors = new Dictionary<string, string>(StringComparer.Ordinal);
            _fields.Clear();
            _order.Clear();
            if (had) Changed?.Invoke();
        }

        private void SetError(string name, string error)
        {
            if (name == null) return;
            _errors.TryGetValue(name, out var old);
            if (old == error) return;
            if (error == null) _errors.Remove(name);
            else _errors[name] = error;
            Changed?.Invoke();
        }

        /// <summary>Form state stores <c>{ value, componentType }</c>; validation reads the value.</summary>
        private static object Unwrap(object value) => FormState.UnwrapFieldValue(value);
    }
}
