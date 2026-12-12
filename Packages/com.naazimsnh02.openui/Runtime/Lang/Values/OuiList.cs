using System.Collections.Generic;

namespace OpenUI.Lang
{
    /// <summary>Runtime equivalent of a JavaScript array. Elements may be null.</summary>
    public sealed class OuiList : List<object>
    {
        public OuiList() { }
        public OuiList(IEnumerable<object> items) : base(items) { }
    }
}
