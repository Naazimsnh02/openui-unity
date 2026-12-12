using System.Collections;
using System.Collections.Generic;

namespace OpenUI.Lang
{
    /// <summary>
    /// Insertion-ordered string-keyed map (a JS object or Map with string keys). Replacing a value
    /// keeps the key at its first position; removing a key closes the gap. Note: unlike a JS object,
    /// integer-like keys are not moved first; OpenUI Lang props and args are never integer-like.
    /// </summary>
    public sealed class OrderedMap<TValue> : IEnumerable<KeyValuePair<string, TValue>>
    {
        private readonly List<string> _keys = new List<string>();
        private readonly Dictionary<string, TValue> _values = new Dictionary<string, TValue>();

        public int Count => _keys.Count;
        public IReadOnlyList<string> Keys => _keys;

        public TValue this[string key]
        {
            get => _values.TryGetValue(key, out var v) ? v : default;
            set
            {
                if (!_values.ContainsKey(key)) _keys.Add(key);
                _values[key] = value;
            }
        }

        public bool ContainsKey(string key) => _values.ContainsKey(key);

        public bool TryGetValue(string key, out TValue value) => _values.TryGetValue(key, out value);

        public bool Remove(string key)
        {
            if (!_values.Remove(key)) return false;
            _keys.Remove(key);
            return true;
        }

        public void Clear()
        {
            _keys.Clear();
            _values.Clear();
        }

        public IEnumerator<KeyValuePair<string, TValue>> GetEnumerator()
        {
            foreach (var k in _keys) yield return new KeyValuePair<string, TValue>(k, _values[k]);
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
