using System;
using UnityEngine.Scripting;

namespace OpenUI.UIToolkit
{
    /// <summary>
    /// Declares a custom component for the model: its name in OpenUI Lang and what it is for.
    /// The description goes into the system prompt.
    /// </summary>
    /// <example><code>
    /// [OpenUIComponent("ModelViewer", "Shows a spinning 3D model from the game's catalog")]
    /// public sealed class ModelViewer : TypedComponent&lt;ModelViewer.Args&gt; { ... }
    /// </code></example>
    [Preserve]
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class OpenUIComponentAttribute : Attribute
    {
        [Preserve]
        public OpenUIComponentAttribute(string name, string description = null)
        {
            Name = name;
            Description = description;
        }

        public string Name { get; }
        public string Description { get; }
    }
}
