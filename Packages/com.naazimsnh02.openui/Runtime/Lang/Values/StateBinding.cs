namespace OpenUI.Lang
{
    /// <summary>
    /// A <c>$name</c> passed to a bindable prop (one whose signature prints <c>$binding&lt;T&gt;</c>).
    /// The component reads and writes the state variable through it.
    /// </summary>
    public sealed class StateBinding
    {
        /// <summary>Variable name including the $, e.g. "$query".</summary>
        public string Name;

        public StateBinding(string name)
        {
            Name = name;
        }
    }
}
