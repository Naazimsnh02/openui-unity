using System;
using System.Collections.Generic;
using OpenUI.Lang;
using OpenUI.UIToolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenUI.Components
{
    internal static class DataDisplayStyles
    {
        public const string Path = "OpenUI/datadisplay";

        public static T Use<T>(T root) where T : VisualElement
        {
            ComponentKit.UseStyleSheet(root, Path);
            return root;
        }
    }

    /// <summary><c>Icon(name, category?)</c>: a Lucide glyph; unknown names fall back by category.</summary>
    public sealed class IconComponent : OpenUIComponent
    {
        private IconElement _icon;

        protected override VisualElement Create(RenderContext ctx)
        {
            _icon = DataDisplayStyles.Use(new IconElement());
            _icon.AddToClassList("oui-icon--standalone");
            return _icon;
        }

        protected override void Update(Props props, RenderContext ctx) =>
            _icon.Set(props.String("name"), props.String("category"));
    }

    /// <summary><c>Tag(text, icon?, size?, variant?)</c>.</summary>
    public sealed class TagComponent : OpenUIComponent
    {
        private TagElement _tag;

        protected override VisualElement Create(RenderContext ctx)
        {
            _tag = DataDisplayStyles.Use(new TagElement());
            _tag.AddToClassList("oui-tag--standalone");
            return _tag;
        }

        protected override void Update(Props props, RenderContext ctx)
        {
            var icon = props.Raw("icon") as ElementNode;
            _tag.Set(props.String("text", ""), ComponentKit.StringProp(icon, "name"), ComponentKit.StringProp(icon, "category"),
                props.String("size", "md"), props.String("variant", "neutral"));
        }
    }

    /// <summary><c>TagBlock(tags: string[], size?)</c>: a wrapping row of neutral tags.</summary>
    public sealed class TagBlockComponent : OpenUIComponent
    {
        private VisualElement _root;
        private readonly List<TagElement> _tags = new List<TagElement>();

        public IReadOnlyList<TagElement> Tags => _tags;

        protected override VisualElement Create(RenderContext ctx)
        {
            _root = DataDisplayStyles.Use(ComponentKit.Box("oui-tag-block"));
            return _root;
        }

        protected override void Update(Props props, RenderContext ctx)
        {
            var items = props.List("tags");
            var size = props.String("size", "md");
            var texts = new List<string>(items.Count);
            foreach (var item in items)
            {
                if (item is ElementNode node && node.TypeName == "Tag") texts.Add(ComponentKit.StringProp(node, "text"));
                else if (item is string || item is double || item is bool) texts.Add(new Props(new OuiObject { ["v"] = item }).String("v"));
            }
            while (_tags.Count < texts.Count)
            {
                var tag = new TagElement();
                tag.AddToClassList("oui-tag-block__tag");
                _root.Add(tag);
                _tags.Add(tag);
            }
            while (_tags.Count > texts.Count)
            {
                _tags[_tags.Count - 1].RemoveFromHierarchy();
                _tags.RemoveAt(_tags.Count - 1);
            }
            for (int i = 0; i < texts.Count; i++) _tags[i].Set(texts[i] ?? "", null, null, size, "neutral");
        }
    }

    /// <summary>One drawn ListBlock row: indicator (number or image), title, subtitle and action.</summary>
    public sealed class ListRow : VisualElement
    {
        public readonly VisualElement Item;
        public readonly VisualElement Indicator;
        public readonly Label Number;
        public readonly Image Image;
        public readonly Label Title;
        public readonly Label Subtitle;
        public readonly VisualElement Action;
        public readonly Label ActionLabel;
        private string _imageUrl;
        private Action _onClick;

        public ListRow()
        {
            AddToClassList("oui-list-item");
            Item = ComponentKit.Box("oui-list-item__row", this);
            Indicator = ComponentKit.Box("oui-list-item__indicator", Item);
            Number = ComponentKit.Label("oui-list-item__number", Indicator);
            Image = new Image { scaleMode = ScaleMode.ScaleAndCrop, pickingMode = PickingMode.Ignore };
            Image.AddToClassList("oui-list-item__image");
            Indicator.Add(Image);
            var content = ComponentKit.Box("oui-list-item__content", Item);
            Title = ComponentKit.Label("oui-list-item__title", content);
            Subtitle = ComponentKit.Label("oui-list-item__subtitle", content);
            Action = ComponentKit.Box("oui-list-item__action", Item);
            ActionLabel = ComponentKit.Label("oui-list-item__action-label", Action);
            var chevron = new IconElement("chevron-right");
            chevron.AddToClassList("oui-list-item__chevron");
            Action.Add(chevron);
            Item.AddManipulator(new Clickable(() => _onClick?.Invoke()));
        }

        public bool Clickable => _onClick != null;

        /// <summary>Activates the row as a click would.</summary>
        public void Click() => _onClick?.Invoke();

        public void Bind(int index, Props item, string variant, string size, bool listHasSubtitle, Action onClick, bool streaming = false)
        {
            _onClick = onClick;
            EnableInClassList("oui-list-item--small", size == "small");
            EnableInClassList("oui-list-item--clickable", onClick != null);
            Indicator.EnableInClassList("oui-list-item__indicator--compact", !listHasSubtitle);

            ComponentKit.SetText(Title, item.String("title", ""));
            ComponentKit.SetText(Subtitle, item.String("subtitle", ""));
            Item.EnableInClassList("oui-list-item__row--center", string.IsNullOrEmpty(item.String("subtitle")));

            bool image = variant == "image";
            var img = item.Object("image");
            var src = img != null ? new Props(img).String("src") : null;
            ComponentKit.Show(Number, !image);
            Number.text = (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            ComponentKit.Show(Image, image && !string.IsNullOrEmpty(src));
            ComponentKit.Show(Indicator, !image || !string.IsNullOrEmpty(src));
            if (!image || string.IsNullOrEmpty(src)) src = null;
            if (src != _imageUrl)
            {
                if (src == null || streaming)
                {
                    // Cancels a load in flight; while streaming the URL may still be growing, so the
                    // post-stream update binds the final one.
                    Release();
                    if (src != null) Image.AddToClassList(ImageLoader.LoadingClassName);
                }
                else
                {
                    _imageUrl = src;
                    ImageLoader.Shared.Bind(Image, src);
                }
            }

            var label = onClick != null ? item.String("actionLabel") : null;
            ComponentKit.Show(Action, onClick != null);
            ComponentKit.SetText(ActionLabel, label);
        }

        public void Release()
        {
            ImageLoader.Shared.Release(Image);
            _imageUrl = null;
        }
    }

    /// <summary><c>ListBlock(items: ListItem[], variant?, size?)</c>: numbered or image list; items with an action are clickable.</summary>
    public sealed class ListBlockComponent : OpenUIComponent
    {
        private VisualElement _root;
        private readonly List<ListRow> _rows = new List<ListRow>();
        private readonly List<ElementNode> _items = new List<ElementNode>();
        private RenderContext _ctx;

        public IReadOnlyList<ListRow> Rows => _rows;

        protected override VisualElement Create(RenderContext ctx)
        {
            _ctx = ctx;
            _root = DataDisplayStyles.Use(ComponentKit.Box("oui-list-block"));
            return _root;
        }

        protected override void Update(Props props, RenderContext ctx)
        {
            _items.Clear();
            foreach (var e in props.Elements("items"))
                if (e.TypeName == "ListItem") _items.Add(e);
            var variant = props.String("variant", "number") == "image" ? "image" : "number";
            var size = props.String("size", "default") == "small" ? "small" : "default";
            _root.EnableInClassList("oui-list-block--small", size == "small");
            ListRows.Sync(_root, _rows, _items, variant, size, ctx);
        }

        protected override void OnUnmount()
        {
            foreach (var r in _rows) r.Release();
        }
    }

    /// <summary><c>ListItem(...)</c> outside a ListBlock: drawn as a one-row list.</summary>
    public sealed class ListItemComponent : OpenUIComponent
    {
        private VisualElement _root;
        private readonly List<ListRow> _rows = new List<ListRow>();

        protected override VisualElement Create(RenderContext ctx)
        {
            _root = DataDisplayStyles.Use(ComponentKit.Box("oui-list-block"));
            return _root;
        }

        protected override void Update(Props props, RenderContext ctx) =>
            ListRows.Sync(_root, _rows, new List<ElementNode> { Element(props) }, "number", "default", ctx);

        private ElementNode Element(Props props) => new ElementNode { TypeName = "ListItem", Props = props.Values };

        protected override void OnUnmount()
        {
            foreach (var r in _rows) r.Release();
        }
    }

    internal static class ListRows
    {
        public static void Sync(VisualElement root, List<ListRow> rows, List<ElementNode> items, string variant, string size, RenderContext ctx)
        {
            while (rows.Count < items.Count)
            {
                var row = new ListRow();
                root.Add(row);
                rows.Add(row);
            }
            while (rows.Count > items.Count)
            {
                rows[rows.Count - 1].Release();
                rows[rows.Count - 1].RemoveFromHierarchy();
                rows.RemoveAt(rows.Count - 1);
            }
            bool hasSubtitle = false;
            foreach (var it in items)
                if (!string.IsNullOrEmpty(ComponentKit.StringProp(it, "subtitle"))) hasSubtitle = true;
            for (int i = 0; i < items.Count; i++)
            {
                var p = new Props(items[i].Props);
                var action = p.Action("action");
                var title = p.String("title", "");
                Action click = action != null ? () => ctx.Trigger(title, action) : (Action)null;
                rows[i].Bind(i, p, variant, size, hasSubtitle, click, ctx.IsStreaming);
                rows[i].EnableInClassList("oui-list-item--gap", i > 0);
                rows[i].EnableInClassList("oui-list-item--last", i == items.Count - 1);
            }
        }
    }

    /// <summary><c>EntityList(rows?, size?, header?, footer?)</c>: two-column key/value rows.</summary>
    public sealed class EntityListComponent : OpenUIComponent
    {
        private VisualElement _root;
        private readonly List<VisualElement> _rows = new List<VisualElement>();

        public IReadOnlyList<VisualElement> RowElements => _rows;

        protected override VisualElement Create(RenderContext ctx)
        {
            _root = DataDisplayStyles.Use(ComponentKit.Box("oui-entity-list"));
            return _root;
        }

        protected override void Update(Props props, RenderContext ctx)
        {
            var size = props.String("size", "default") == "small" ? "small" : "default";
            _root.EnableInClassList("oui-entity-list--small", size == "small");
            _root.EnableInClassList("oui-entity-list--default", size == "default");

            var entries = new List<(OuiObject row, string kind)>();
            if (size == "default" && props.Object("header") != null) entries.Add((props.Object("header"), "header"));
            foreach (var r in props.List("rows"))
                if (r is OuiObject o) entries.Add((o, "body"));
            if (size == "default" && props.Object("footer") != null) entries.Add((props.Object("footer"), "footer"));

            while (_rows.Count < entries.Count)
            {
                var row = ComponentKit.Box("oui-entity-list__row", _root);
                ComponentKit.Label("oui-entity-list__left", row);
                ComponentKit.Label("oui-entity-list__right", row);
                _rows.Add(row);
            }
            while (_rows.Count > entries.Count)
            {
                _rows[_rows.Count - 1].RemoveFromHierarchy();
                _rows.RemoveAt(_rows.Count - 1);
            }
            for (int i = 0; i < entries.Count; i++)
            {
                var (data, kind) = entries[i];
                var p = new Props(data);
                var row = _rows[i];
                row.EnableInClassList("oui-entity-list__row--header", kind == "header");
                row.EnableInClassList("oui-entity-list__row--footer", kind == "footer");
                row.EnableInClassList("oui-entity-list__row--last", i == entries.Count - 1);
                var left = (Label)row[0];
                var right = (Label)row[1];
                left.text = ComponentKit.PlainText(p.String("left", ""));
                right.text = ComponentKit.PlainText(p.String("right", ""));
                right.EnableInClassList("oui-entity-list__right--number", p.String("rightVariant") == "number");
            }
        }
    }
}
