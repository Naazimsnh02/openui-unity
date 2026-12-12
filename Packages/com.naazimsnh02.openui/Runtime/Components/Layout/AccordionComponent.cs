using System.Collections.Generic;
using OpenUI.Lang;
using OpenUI.UIToolkit;
using UnityEngine.UIElements;

namespace OpenUI.Components
{
    /// <summary>
    /// <c>Accordion(items: AccordionItem[])</c>: single-open, collapsible sections. The first item
    /// opens on mount; while items stream in, the newest one opens until the user interacts.
    /// Only the open section's content is mounted.
    /// </summary>
    [OpenUIComponent("Accordion")]
    public sealed class AccordionComponent : OpenUIComponent
    {
        public const string UssClassName = "oui-accordion";
        public const string ItemUssClassName = UssClassName + "__item";
        public const string OpenItemUssClassName = ItemUssClassName + "--open";
        public const string TriggerUssClassName = UssClassName + "__trigger";
        public const string TitleUssClassName = UssClassName + "__title";
        public const string ChevronUssClassName = UssClassName + "__chevron";
        public const string BodyUssClassName = UssClassName + "__body";

        private readonly List<Section> _sections = new List<Section>();
        private IReadOnlyList<ElementNode> _items = System.Array.Empty<ElementNode>();
        private RenderContext _ctx;
        private int _open = 0;
        private bool _userInteracted;

        /// <summary>Index of the open section, or -1 when all are closed.</summary>
        public int OpenIndex => _open;

        public int SectionCount => _sections.Count;

        public Button TriggerAt(int index) => _sections[index].Trigger;

        public VisualElement BodyAt(int index) => _sections[index].Body;

        protected override VisualElement Create(RenderContext ctx)
        {
            _ctx = ctx;
            var root = new VisualElement();
            root.AddToClassList(UssClassName);
            OpenUITheme.AddStyleSheet(root, "OpenUI/layout");
            return root;
        }

        protected override void Update(Props props, RenderContext ctx)
        {
            _ctx = ctx;
            var items = new List<ElementNode>();
            foreach (var item in props.Elements("items"))
                if (item.TypeName == "AccordionItem") items.Add(item);
            int previousCount = _sections.Count;
            _items = items;

            for (int i = 0; i < items.Count; i++)
            {
                if (i >= _sections.Count)
                {
                    var section = new Section(i, this);
                    _sections.Add(section);
                    Root.Add(section.Element);
                }
                var p = LayoutUtil.ItemProps(items[i]);
                var title = p.String("trigger") ?? p.String("value") ?? "";
                if (_sections[i].Title.text != title) _sections[i].Title.text = title;
                _sections[i].Element.EnableInClassList(ItemUssClassName + "--first", i == 0);
                _sections[i].Element.EnableInClassList(ItemUssClassName + "--last", i == items.Count - 1);
            }
            for (int k = _sections.Count - 1; k >= items.Count; k--)
            {
                ctx.ClearChildren(_sections[k].Body);
                _sections[k].Element.RemoveFromHierarchy();
                _sections.RemoveAt(k);
            }

            // While streaming, the newest section opens (as upstream), including the very first one.
            if (ctx.IsStreaming && !_userInteracted && items.Count > previousCount)
                _open = items.Count - 1;
            if (_open >= items.Count) _open = items.Count - 1;
            if (_open < 0 && !_userInteracted && items.Count > 0) _open = 0;
            Apply();
        }

        /// <summary>Toggles a section, as a click on its header does.</summary>
        public void Toggle(int index)
        {
            if (index < 0 || index >= _items.Count) return;
            _userInteracted = true;
            _open = _open == index ? -1 : index;
            Apply();
        }

        private void Apply()
        {
            for (int i = 0; i < _sections.Count; i++)
            {
                var s = _sections[i];
                bool open = i == _open;
                s.Element.EnableInClassList(OpenItemUssClassName, open);
                LayoutUtil.Show(s.BodyWrap, open);
                if (open) _ctx.RenderChildren(s.Body, _items[i].Props?["content"]);
                else _ctx.ClearChildren(s.Body);
            }
        }

        private sealed class Section
        {
            public readonly VisualElement Element = new VisualElement();
            public readonly Button Trigger;
            public readonly Label Title = LayoutUtil.PlainLabel(TitleUssClassName);
            public readonly VisualElement BodyWrap = new VisualElement();
            public readonly VisualElement Body = new VisualElement();

            public Section(int index, AccordionComponent owner)
            {
                Element.AddToClassList(ItemUssClassName);
                Trigger = new Button(() => owner.Toggle(index));
                Trigger.AddToClassList(TriggerUssClassName);
                var chevron = new Label("›") { pickingMode = PickingMode.Ignore };
                chevron.AddToClassList(ChevronUssClassName);
                Title.pickingMode = PickingMode.Ignore;
                Trigger.Add(Title);
                Trigger.Add(chevron);
                BodyWrap.AddToClassList(BodyUssClassName);
                Body.AddToClassList(LayoutUtil.FlexClass);
                Body.AddToClassList(LayoutUtil.FlexClass + "--column");
                Body.AddToClassList("oui-gap-m");
                BodyWrap.Add(Body);
                Element.Add(Trigger);
                Element.Add(BodyWrap);
            }
        }
    }

    /// <summary><c>AccordionItem(value, trigger, content)</c>: data for <see cref="AccordionComponent"/>; alone it draws one open section.</summary>
    [OpenUIComponent("AccordionItem")]
    public sealed class AccordionItemComponent : OpenUIComponent
    {
        private Label _title;
        private VisualElement _content;

        protected override VisualElement Create(RenderContext ctx)
        {
            var root = new VisualElement();
            root.AddToClassList(AccordionComponent.UssClassName);
            OpenUITheme.AddStyleSheet(root, "OpenUI/layout");
            var item = new VisualElement();
            item.AddToClassList(AccordionComponent.ItemUssClassName);
            item.AddToClassList(AccordionComponent.OpenItemUssClassName);
            item.AddToClassList(AccordionComponent.ItemUssClassName + "--last");
            _title = LayoutUtil.PlainLabel(AccordionComponent.TitleUssClassName);
            var header = new VisualElement();
            header.AddToClassList(AccordionComponent.TriggerUssClassName);
            header.Add(_title);
            var body = new VisualElement();
            body.AddToClassList(AccordionComponent.BodyUssClassName);
            _content = new VisualElement();
            _content.AddToClassList(LayoutUtil.FlexClass);
            _content.AddToClassList(LayoutUtil.FlexClass + "--column");
            _content.AddToClassList("oui-gap-m");
            body.Add(_content);
            item.Add(header);
            item.Add(body);
            root.Add(item);
            return root;
        }

        protected override void Update(Props props, RenderContext ctx)
        {
            _title.text = props.String("trigger") ?? props.String("value") ?? "";
            ctx.RenderChildren(_content, props.Raw("content"));
        }
    }
}
