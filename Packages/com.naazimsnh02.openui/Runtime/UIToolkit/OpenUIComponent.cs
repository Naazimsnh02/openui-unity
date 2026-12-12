using OpenUI.Lang;
using UnityEngine.UIElements;

namespace OpenUI.UIToolkit
{
    /// <summary>
    /// Base class for a renderer of one OpenUI component. One instance per mounted element:
    /// <see cref="Create"/> runs once, <see cref="Update"/> runs whenever the props change
    /// (including while the answer streams), and the element is updated in place. Never rebuild
    /// child elements in <see cref="Update"/>: set text, classes and values, so focus, caret and
    /// scroll position survive every chunk.
    /// </summary>
    public abstract class OpenUIComponent
    {
        /// <summary>The element returned by <see cref="Create"/>.</summary>
        public VisualElement Root { get; private set; }

        /// <summary>The element node this component currently draws (latest props).</summary>
        public ElementNode Node { get; internal set; }

        internal void Mount(RenderContext ctx) => Root = Create(ctx);

        internal void Refresh(Props props, RenderContext ctx) => Update(props, ctx);

        internal void Unmount() => OnUnmount();

        /// <summary>Builds the element tree once. Props arrive in the first <see cref="Update"/>.</summary>
        protected abstract VisualElement Create(RenderContext ctx);

        /// <summary>Applies props. Skipped when the element renders the same as last time.</summary>
        protected abstract void Update(Props props, RenderContext ctx);

        /// <summary>Releases resources (textures, callbacks). Child mounts are disposed by the renderer.</summary>
        protected virtual void OnUnmount() { }
    }
}
