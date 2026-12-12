using System.Collections;
using System.Collections.Generic;

namespace OpenUI.Lang
{
    /// <summary>
    /// Insertion-ordered string-keyed map: the runtime equivalent of a JavaScript object.
    /// Key order is significant (positional argument order), so this never reorders keys.
    /// </summary>
    public sealed class OuiObject : IEnumerable<KeyValuePair<string, object>>
    {
        private readonly List<string> _keys = new List<string>();
        private readonly Dictionary<string, object> _values = new Dictionary<string, object>();

        public int Count => _keys.Count;
        public IReadOnlyList<string> Keys => _keys;

        public object this[string key]
        {
            get => _values.TryGetValue(key, out var v) ? v : null;
            set
            {
                if (!_values.ContainsKey(key)) _keys.Add(key);
                _values[key] = value;
            }
        }

        public bool ContainsKey(string key) => _values.ContainsKey(key);

        public bool TryGetValue(string key, out object value) => _values.TryGetValue(key, out value);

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

        public IEnumerator<KeyValuePair<string, object>> GetEnumerator()
        {
            foreach (var k in _keys) yield return new KeyValuePair<string, object>(k, _values[k]);
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
