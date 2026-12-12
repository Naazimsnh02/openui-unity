using System.Collections.Generic;
using OpenUI.Lang;
using OpenUI.UIToolkit;
using UnityEngine.UIElements;

namespace OpenUI.Components
{
    /// <summary>
    /// <c>Tabs(items: TabItem[])</c>: a strip of triggers over one content host. Only the active
    /// tab's content is mounted (as react-ui). The first tab is selected on mount; while streaming
    /// the selection follows the tab whose content is growing, until the user picks a tab.
    /// </summary>
    [OpenUIComponent("Tabs")]
    public sealed class TabsComponent : OpenUIComponent
    {
        public const string UssClassName = "oui-tabs";
        public const string ListUssClassName = UssClassName + "__list";
        public const string TriggerUssClassName = UssClassName + "__trigger";
        public const string ActiveTriggerUssClassName = TriggerUssClassName + "--active";
        public const string ContentUssClassName = UssClassName + "__content";

        private readonly List<Button> _triggers = new List<Button>();
        private readonly List<object> _lastContent = new List<object>();
        private ScrollView _list;
        private VisualElement _content;
        private RenderContext _ctx;
        private IReadOnlyList<ElementNode> _items = System.Array.Empty<ElementNode>();
        private int _selected;
        private int _rendered = -1;
        private int _scrolledTo = -1;
        private bool _userPicked;

        public int SelectedIndex => _selected;
        public IReadOnlyList<Button> Triggers => _triggers;
        public VisualElement ContentHost => _content;

        protected override VisualElement Create(RenderContext ctx)
        {
            _ctx = ctx;
            var root = new VisualElement();
            root.AddToClassList(UssClassName);
            OpenUITheme.AddStyleSheet(root, "OpenUI/layout");
            _list = new ScrollView(ScrollViewMode.Horizontal)
            {
                horizontalScrollerVisibility = ScrollerVisibility.Hidden,
                verticalScrollerVisibility = ScrollerVisibility.Hidden,
            };
            _list.AddToClassList(ListUssClassName);
            root.Add(_list);
            var contentWrap = new VisualElement();
            contentWrap.AddToClassList(ContentUssClassName);
            _content = new VisualElement();
            _content.AddToClassList(LayoutUtil.FlexClass);
            _content.AddToClassList(LayoutUtil.FlexClass + "--column");
            _content.AddToClassList("oui-gap-l");
            contentWrap.Add(_content);
            root.Add(contentWrap);
            return root;
        }

        protected override void Update(Props props, RenderContext ctx)
        {
            _ctx = ctx;
            var items = new List<ElementNode>();
            foreach (var item in props.Elements("items"))
                if (item.TypeName == "TabItem") items.Add(item);
            _items = items;

            for (int i = 0; i < items.Count; i++)
            {
                if (i >= _triggers.Count)
                {
                    int index = i;
                    var button = new Button(() => Select(index, true)) { enableRichText = false };
                    button.AddToClassList(TriggerUssClassName);
                    _triggers.Add(button);
                    _list.Add(button);
                }
                var p = LayoutUtil.ItemProps(items[i]);
                var label = p.String("trigger") ?? p.String("value") ?? "Tab " + (i + 1);
                if (_triggers[i].text != label) _triggers[i].text = label;
            }
            for (int k = _triggers.Count - 1; k >= items.Count; k--)
            {
                _triggers[k].RemoveFromHierarchy();
                _triggers.RemoveAt(k);
            }

            // Follow the tab that is streaming (its content changed) until the user picks one.
            int grew = -1;
            for (int i = 0; i < items.Count; i++)
            {
                var content = items[i].Props?["content"];
                if (i >= _lastContent.Count) _lastContent.Add(null);
                if (!RendersSame.Check(_lastContent[i], content))
                {
                    if (_lastContent[i] != null || content != null) grew = i;
                    _lastContent[i] = content;
                }
            }
            if (_lastContent.Count > items.Count) _lastContent.RemoveRange(items.Count, _lastContent.Count - items.Count);
            if (ctx.IsStreaming && !_userPicked && grew >= 0 && _rendered >= 0) _selected = grew;
            if (_selected >= items.Count) _selected = items.Count - 1;
            if (_selected < 0) _selected = 0;

            Apply();
        }

        /// <summary>Selects a tab, as a click on its trigger does.</summary>
        public void Select(int index, bool byUser)
        {
            if (index < 0 || index >= _items.Count) return;
            if (byUser) _userPicked = true;
            _selected = index;
            Apply();
        }

        private void Apply()
        {
            for (int i = 0; i < _triggers.Count; i++)
                _triggers[i].EnableInClassList(ActiveTriggerUssClassName, i == _selected);
            if (_items.Count == 0)
            {
                _ctx.ClearChildren(_content);
                _rendered = -1;
                return;
            }
            if (_rendered != _selected)
            {
                // A different panel: its elements are not the previous panel's, so start clean.
                _ctx.ClearChildren(_content);
                _rendered = _selected;
            }
            _ctx.RenderChildren(_content, _items[_selected].Props?["content"]);
            // Scroll the strip only when the selection changes, not on every streamed chunk.
            if (_scrolledTo != _selected && _selected < _triggers.Count && _triggers[_selected].panel != null)
            {
                _list.ScrollTo(_triggers[_selected]);
                _scrolledTo = _selected;
            }
        }
    }

    /// <summary>
    /// <c>TabItem(value, trigger, content)</c>: data for <see cref="TabsComponent"/>. Rendered on
    /// its own (outside Tabs) it shows its content as a column.
    /// </summary>
    [OpenUIComponent("TabItem")]
    public sealed class TabItemComponent : OpenUIComponent
    {
        private VisualElement _content;

        protected override VisualElement Create(RenderContext ctx)
        {
            _content = new VisualElement();
            _content.AddToClassList("oui-tab-item");
            _content.AddToClassList(LayoutUtil.FlexClass);
            _content.AddToClassList(LayoutUtil.FlexClass + "--column");
            _content.AddToClassList("oui-gap-m");
            OpenUITheme.AddStyleSheet(_content, "OpenUI/layout");
            var root = new VisualElement();
            root.AddToClassList("oui-item-host");
            root.Add(_content);
            return root;
        }

        protected override void Update(Props props, RenderContext ctx) => ctx.RenderChildren(_content, props.Raw("content"));
    }
}
