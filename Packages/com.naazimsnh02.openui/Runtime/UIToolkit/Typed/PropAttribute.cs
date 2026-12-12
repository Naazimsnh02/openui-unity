using System;
using UnityEngine.Scripting;

namespace OpenUI.UIToolkit
{
    /// <summary>
    /// Marks a field or property of a <see cref="TypedComponent{TArgs}"/> args class as a prop.
    /// <see cref="Index"/> is the positional order in OpenUI Lang (<c>ModelViewer("crate", 2)</c>);
    /// the prop name is the member name unless <see cref="Name"/> is set.
    /// </summary>
    [Preserve]
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, Inherited = true)]
    public sealed class PropAttribute : Attribute
    {
        [Preserve]
        public PropAttribute(int index)
        {
            Index = index;
        }

        /// <summary>Positional order of the argument, from 0.</summary>
        public int Index { get; }

        public bool Required { get; set; }

        /// <summary>
        /// Written to the prop's JSON Schema (<c>description</c>). Like React, the prompt itself shows the
        /// component description and the signature, not per-prop text: put what the model must know there.
        /// </summary>
        public string Description { get; set; }

        /// <summary>
        /// For <see cref="OpenUI.Lang.ElementNode"/> props (or lists of them): the component names the
        /// prop accepts, e.g. <c>new[] { "TextContent", "Image" }</c> prints <c>(TextContent | Image)[]</c>.
        /// Empty means any component (<c>any</c>).
        /// </summary>
        public string[] Components { get; set; }

        /// <summary>
        /// For <see cref="OpenUI.Lang.StateBinding"/> props: the bound value's type (<c>typeof(bool)</c>
        /// prints <c>$binding&lt;boolean&gt;</c>). Default <c>string</c>.
        /// </summary>
        public Type BindingType { get; set; }

        /// <summary>Prop name in the language when it differs from the member name.</summary>
        public string Name { get; set; }
    }
}
