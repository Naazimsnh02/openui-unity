using System;

namespace OpenUI.Lang
{
    /// <summary>
    /// A value a component reads and writes: a bound <c>$var</c>, a form field, or local state.
    /// The equivalent of react-lang's <c>useStateField</c>.
    /// </summary>
    public sealed class StateField
    {
        private readonly Func<object> _get;
        private readonly Action<object> _set;

        public StateField(string name, bool isBound, Func<object> get, Action<object> set)
        {
            Name = name;
            IsBound = isBound;
            _get = get;
            _set = set;
        }

        public string Name { get; }
        public bool IsBound { get; }
        public object Value => _get();
        public void SetValue(object value) => _set(value);
    }
}
