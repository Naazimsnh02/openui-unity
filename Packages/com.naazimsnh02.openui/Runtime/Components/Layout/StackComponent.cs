using OpenUI.UIToolkit;
using UnityEngine.UIElements;

namespace OpenUI.Components
{
    /// <summary>
    /// <c>Stack(children, direction?, gap?, align?, justify?, wrap?)</c>: a flex container.
    /// UI Toolkit has no <c>gap</c>, so children sit in an inner flex element whose USS gives each
    /// child a leading margin and itself the negative of it; the outer element stays margin-free.
    /// </summary>
    [OpenUIComponent("Stack")]
    public sealed class StackComponent : OpenUIComponent
    {
        public const string UssClassName = "oui-stack";
        public const string ContentUssClassName = UssClassName + "__content";

        private VisualElement _content;

        /// <summary>The flex container the children are rendered into.</summary>
        public VisualElement Content => _content;

        protected override VisualElement Create(RenderContext ctx)
        {
            var root = new VisualElement();
            root.AddToClassList(UssClassName);
            OpenUITheme.AddStyleSheet(root, "OpenUI/layout");
            _content = new VisualElement();
            _content.AddToClassList(ContentUssClassName);
            root.Add(_content);
            return root;
        }

        protected override void Update(Props props, RenderContext ctx)
        {
            LayoutUtil.ApplyFlex(_content, props);
            Root.EnableInClassList(UssClassName + "--row", props.String("direction") == "row");
            ctx.RenderChildren(_content, props.Raw("children"));
        }
    }

    /// <summary><c>Separator(orientation?, decorative?)</c>: a 1px divider.</summary>
    [OpenUIComponent("Separator")]
    public sealed class SeparatorComponent : OpenUIComponent
    {
        public const string UssClassName = "oui-separator";

        protected override VisualElement Create(RenderContext ctx)
        {
            var root = new VisualElement { pickingMode = PickingMode.Ignore };
            root.AddToClassList(UssClassName);
            root.AddToClassList("oui-layout-separator");
            OpenUITheme.AddStyleSheet(root, "OpenUI/layout");
            return root;
        }

        protected override void Update(Props props, RenderContext ctx)
        {
            bool vertical = props.String("orientation") == "vertical";
            Root.EnableInClassList("oui-layout-separator--vertical", vertical);
            Root.EnableInClassList("oui-layout-separator--horizontal", !vertical);
        }
    }
}
