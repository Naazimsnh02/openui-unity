// Port of lang-core/src/runtime/store.ts @ d347e54
using System;
using System.Collections.Generic;

namespace OpenUI.Lang
{
    /// <summary>
    /// Flat <c>$name -> value</c> store. Defaults apply only when a key is unset (or still holds its
    /// pristine declared default); re-parsing never overwrites user values or deletes keys.
    /// </summary>
    public sealed class StateStore
    {
        private readonly OuiObject _values = new OuiObject();
        // Keys still holding their declared default; a later parse may replace it.
        private readonly HashSet<string> _pristine = new HashSet<string>();
        private readonly List<Action> _listeners = new List<Action>();
        private OuiObject _snapshot = new OuiObject();

        /// <summary>Raised with the variable name after a value changes (null after a bulk Initialize).</summary>
        public event Action<string> Changed;

        public object Get(string name) => _values[name];

        public bool Has(string name) => _values.ContainsKey(name);

        public void Set(string name, object value) => Set(name, value, false);

        /// <summary><paramref name="pristine"/>: restores a declared default that a later parse may still replace.</summary>
        public void Set(string name, object value, bool pristine)
        {
            if (pristine) _pristine.Add(name);
            else _pristine.Remove(name);
            var exists = _values.TryGetValue(name, out var existing);
            if (exists && Ecma.ObjectIs(existing, value)) return;
            // Shallow-compare plain objects (form data)
            if (value is OuiObject nv && existing is OuiObject ov && nv.Count == ov.Count)
            {
                bool same = true;
                foreach (var kv in nv)
                {
                    if (!ov.TryGetValue(kv.Key, out var o) || !Ecma.ObjectIs(kv.Value, o))
                    {
                        same = false;
                        break;
                    }
                }
                if (same) return;
            }
            _values[name] = value;
            RebuildSnapshot();
            Notify(name);
        }

        /// <summary>Applies a declared default if the variable has no value yet.</summary>
        public void ApplyDefault(string name, object value)
        {
            if (_values.ContainsKey(name)) return;
            _values[name] = value;
            _pristine.Add(name);
            RebuildSnapshot();
        }

        /// <summary>
        /// Defaults replace a pristine value (one read from a truncated statement while streaming).
        /// User-set and persisted values are never overwritten, and keys are never deleted.
        /// </summary>
        public void Initialize(OuiObject defaults, OuiObject persisted)
        {
            bool changed = false;
            if (persisted != null)
            {
                foreach (var kv in persisted)
                {
                    _pristine.Remove(kv.Key);
                    if (!_values.TryGetValue(kv.Key, out var cur) || !Ecma.ObjectIs(cur, kv.Value))
                    {
                        _values[kv.Key] = kv.Value;
                        changed = true;
                    }
                }
            }
            if (defaults != null)
            {
                foreach (var kv in defaults)
                {
                    if (!_values.ContainsKey(kv.Key))
                    {
                        _values[kv.Key] = kv.Value;
                        _pristine.Add(kv.Key);
                        changed = true;
                    }
                    else if (_pristine.Contains(kv.Key) && !Ecma.ObjectIs(_values[kv.Key], kv.Value))
                    {
                        _values[kv.Key] = kv.Value;
                        changed = true;
                    }
                }
            }
            if (changed)
            {
                RebuildSnapshot();
                Notify(null);
            }
        }

        /// <summary>Adds a listener; dispose the result to remove it.</summary>
        public IDisposable Subscribe(Action listener)
        {
            _listeners.Add(listener);
            return new Subscription(this, listener);
        }

        private sealed class Subscription : IDisposable
        {
            private StateStore _store;
            private readonly Action _listener;

            public Subscription(StateStore store, Action listener)
            {
                _store = store;
                _listener = listener;
            }

            public void Dispose()
            {
                _store?._listeners.Remove(_listener);
                _store = null;
            }
        }

        /// <summary>The current values; a new object after every change, the same object otherwise.</summary>
        public OuiObject GetSnapshot() => _snapshot;

        /// <summary>A fresh copy of the current values.</summary>
        public OuiObject Snapshot()
        {
            var copy = new OuiObject();
            foreach (var kv in _values) copy[kv.Key] = kv.Value;
            return copy;
        }

        /// <summary>Removes every value (a new answer); listeners stay subscribed.</summary>
        public void Clear()
        {
            _pristine.Clear();
            if (_values.Count == 0) return;
            _values.Clear();
            RebuildSnapshot();
            Notify(null);
        }

        public void Dispose()
        {
            _values.Clear();
            _pristine.Clear();
            _listeners.Clear();
            _snapshot = new OuiObject();
            Changed = null;
        }

        private void RebuildSnapshot() => _snapshot = Snapshot();

        private void Notify(string name)
        {
            foreach (var listener in _listeners.ToArray()) listener();
            Changed?.Invoke(name);
        }
    }
}
