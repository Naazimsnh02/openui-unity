using System;
using System.Collections.Generic;
using OpenUI.Lang;
using OpenUI.UIToolkit;
using UnityEngine.UIElements;

namespace OpenUI.Components
{
    /// <summary>What differs between the five card block kinds.</summary>
    public sealed class CardBlockKind
    {
        public string Name;
        public string ItemType;
        public string CssClass;
        public int MaxPerRow;
        public float CarouselItemWidth;
        public bool AllowCarousel = true;
        internal Func<CardShell> NewShell;

        public static readonly CardBlockKind Overview = new CardBlockKind
        {
            Name = "OverviewCardBlock", ItemType = "OverviewCardItem", CssClass = "oui-card-block--overview",
            MaxPerRow = 3, CarouselItemWidth = 240, NewShell = () => new OverviewShell(),
        };

        public static readonly CardBlockKind Snippet = new CardBlockKind
        {
            Name = "SnippetCardBlock", ItemType = "SnippetCardItem", CssClass = "oui-card-block--snippet",
            MaxPerRow = 2, CarouselItemWidth = 280, AllowCarousel = false, NewShell = () => new SnippetShell(),
        };

        public static readonly CardBlockKind Composite = new CardBlockKind
        {
            Name = "CompositeCardBlock", ItemType = "CompositeCardItem", CssClass = "oui-card-block--composite",
            MaxPerRow = 2, CarouselItemWidth = 320, NewShell = () => new CompositeShell(),
        };

        public static readonly CardBlockKind Context = new CardBlockKind
        {
            Name = "ContextCardBlock", ItemType = "ContextCardItem", CssClass = "oui-card-block--context",
            MaxPerRow = 3, CarouselItemWidth = 280, NewShell = () => new ContextShell(),
        };

        public static readonly CardBlockKind Visual = new CardBlockKind
        {
            Name = "VisualCardBlock", ItemType = "VisualCardItem", CssClass = "oui-card-block--visual",
            MaxPerRow = 3, CarouselItemWidth = 320, NewShell = () => new VisualShell(),
        };
    }

    /// <summary>
    /// <c>*CardBlock(items, layout?, responsive?, action?, gap?)</c>: a grid (rows of up to 2 or 3,
    /// never ending on a lonely card when avoidable) or a horizontal carousel. Narrow blocks collapse
    /// to 2 then 1 per row when <c>responsive</c> (default true). An <c>action</c> makes every card
    /// clickable and tells the assistant which item was picked. Cards are kept per index, so items
    /// arriving mid-stream never rebuild earlier cards.
    /// </summary>
    public sealed class CardBlockComponent : OpenUIComponent
    {
        public const float DefaultGap = 12f;

        private readonly CardBlockKind _kind;
        private readonly List<CardShell> _shells = new List<CardShell>();
        private readonly List<ElementNode> _items = new List<ElementNode>();
        private VisualElement _root, _track;
        private ScrollView _scroll;
        private RenderContext _ctx;
        private bool _carousel, _responsive = true;
        private float _gap = DefaultGap;
        private int _perRow = -1;
        private ActionPlan _action;

        public CardBlockComponent(CardBlockKind kind)
        {
            _kind = kind;
        }

        public IReadOnlyList<CardShell> Shells => _shells;
        public VisualElement Track => _track;
        public bool IsCarousel => _carousel;

        /// <summary>Items per row the grid currently uses.</summary>
        public int PerRow => _perRow;

        protected override VisualElement Create(RenderContext ctx)
        {
            _ctx = ctx;
            _root = CardStyles.Use(ComponentKit.Box("oui-card-block"));
            _root.AddToClassList(_kind.CssClass);
            _track = ComponentKit.Box("oui-card-block__track", _root);
            _root.RegisterCallback<GeometryChangedEvent>(_ => Layout(false));
            return _root;
        }

        protected override void Update(Props props, RenderContext ctx)
        {
            _ctx = ctx;
            _items.Clear();
            foreach (var e in props.Elements("items")) _items.Add(e);
            _action = props.Action("action");
            _responsive = props.Bool("responsive", true);
            _gap = ComponentKit.Gap(props.Raw("gap")) ?? DefaultGap;
            SetCarousel(_kind.AllowCarousel && props.String("layout", "grid") == "carousel");

            for (int i = 0; i < _items.Count; i++)
            {
                var item = _items[i];
                bool expected = item.TypeName == _kind.ItemType;
                string type = expected ? _kind.ItemType : item.TypeName;
                if (i < _shells.Count && _shells[i].ItemType != type)
                {
                    _shells[i].Release(ctx);
                    _shells[i].Cell.RemoveFromHierarchy();
                    _shells.RemoveAt(i);
                }
                if (i >= _shells.Count || _shells[i].ItemType != type)
                {
                    var shell = expected ? _kind.NewShell() : new GenericShell(type);
                    _track.Insert(Math.Min(i, _track.childCount), shell.Cell);
                    _shells.Insert(i, shell);
                }
                if (_shells[i] is GenericShell g) g.SetNode(item);
                int index = i;
                _shells[i].Bind(item, ctx, _action != null ? () => Click(index) : (Action)null);
            }
            while (_shells.Count > _items.Count)
            {
                var last = _shells[_shells.Count - 1];
                last.Release(ctx);
                last.Cell.RemoveFromHierarchy();
                _shells.RemoveAt(_shells.Count - 1);
            }
            Layout(true);
        }

        protected override void OnUnmount()
        {
            foreach (var s in _shells) s.Release(_ctx);
        }

        private void SetCarousel(bool carousel)
        {
            if (_carousel == carousel && (_scroll != null || !carousel)) return;
            _carousel = carousel;
            _root.EnableInClassList("oui-card-block--carousel", carousel);
            if (carousel)
            {
                if (_scroll == null)
                {
                    _scroll = new ScrollView(ScrollViewMode.Horizontal)
                    {
                        horizontalScrollerVisibility = ScrollerVisibility.Auto,
                        verticalScrollerVisibility = ScrollerVisibility.Hidden,
                    };
                    _scroll.AddToClassList("oui-card-block__scroll");
                    // Mouse wheels scroll vertically; turn that into sideways motion over the carousel.
                    _scroll.RegisterCallback<WheelEvent>(e =>
                    {
                        if (Math.Abs(e.delta.x) > 0.01f || Math.Abs(e.delta.y) < 0.01f) return;
                        var max = _scroll.horizontalScroller.highValue;
                        var x = _scroll.scrollOffset.x;
                        var next = UnityEngine.Mathf.Clamp(x + e.delta.y * 40f, 0, max);
                        if (UnityEngine.Mathf.Approximately(next, x)) return;
                        _scroll.scrollOffset = new UnityEngine.Vector2(next, _scroll.scrollOffset.y);
                        e.StopPropagation();
                    });
                }
                _root.Add(_scroll);
                _scroll.Add(_track);
            }
            else
            {
                _root.Add(_track);
                _scroll?.RemoveFromHierarchy();
            }
            _perRow = -1;
        }

        private void Click(int index)
        {
            if (index >= _items.Count || _action == null) return;
            var item = _items[index];
            var p = new Props(item.Props);
            var title = CardShell.TitleOf(item);
            var context = new OuiObject { ["itemIndex"] = (double)index };
            var id = p.String("id");
            if (!string.IsNullOrEmpty(id)) context["itemId"] = id;
            if (!string.IsNullOrEmpty(title)) context["itemTitle"] = title;
            var label = title ?? id ?? $"{_kind.ItemType.Replace("Item", "")} {index + 1}";
            _ctx.Trigger(label, WithItemContext(_action, context));
        }

        /// <summary>
        /// react-ui's withItemContext: a copy of the plan whose @ToAssistant steps carry
        /// "Selected item: {json}" in their context, so the assistant knows which card was picked.
        /// </summary>
        public static ActionPlan WithItemContext(ActionPlan action, OuiObject context)
        {
            if (action == null) return null;
            var suffix = "Selected item: " + Json.Stringify(context);
            var copy = new ActionPlan();
            foreach (var s in action.Steps)
            {
                if (s == null || s.Type != ActionStepTypes.ContinueConversation)
                {
                    copy.Steps.Add(s);
                    continue;
                }
                var existing = !s.HasContext || s.Context == null ? null : s.Context as string ?? Json.Stringify(s.Context);
                copy.Steps.Add(new ActionStep
                {
                    Type = s.Type,
                    StatementId = s.StatementId,
                    RefType = s.RefType,
                    Message = s.Message,
                    Context = existing == null ? suffix : existing + "\n" + suffix,
                    HasContext = true,
                    Url = s.Url,
                    Target = s.Target,
                    ValueAst = s.ValueAst,
                    Targets = s.Targets,
                    Name = s.Name,
                    Params = s.Params,
                });
            }
            return copy;
        }

        /// <summary>react-ui's getRowConfiguration: rows of at most <paramref name="maxPerRow"/>, avoiding a lone last card.</summary>
        public static List<int> RowConfiguration(int n, int maxPerRow)
        {
            var rows = new List<int>();
            if (n <= 0) return rows;
            if (maxPerRow <= 1)
            {
                for (int i = 0; i < n; i++) rows.Add(1);
                return rows;
            }
            if (n == 1)
            {
                rows.Add(1);
                return rows;
            }
            if (maxPerRow == 2)
            {
                for (int i = 0; i < n / 2; i++) rows.Add(2);
                if (n % 2 == 1) rows.Add(1);
                return rows;
            }
            if (n % 3 == 0)
            {
                for (int i = 0; i < n / 3; i++) rows.Add(3);
                return rows;
            }
            if (n % 3 == 2)
            {
                for (int i = 0; i < n / 3; i++) rows.Add(3);
                rows.Insert((rows.Count + 1) / 2, 2);
                return rows;
            }
            for (int i = 0; i < (n - 4) / 3; i++) rows.Add(3);
            rows.Add(2);
            rows.Add(2);
            return rows;
        }

        private int ColumnsFor(float width)
        {
            int max = _kind.MaxPerRow;
            if (!_responsive || float.IsNaN(width) || width <= 0) return max;
            if (width < 480) return 1;
            if (width < 768) return Math.Min(2, max);
            return max;
        }

        /// <summary>Sizes and spaces the cells. Only runs when the column count or item list changed.</summary>
        private void Layout(bool force)
        {
            if (_root == null) return;
            int perRow = ColumnsFor(_root.contentRect.width);
            if (!force && perRow == _perRow) return;
            _perRow = perRow;
            int n = _shells.Count;
            if (_carousel)
            {
                for (int i = 0; i < n; i++)
                {
                    var s = _shells[i].Cell.style;
                    s.width = _kind.CarouselItemWidth;
                    s.flexShrink = 0;
                    s.paddingLeft = 0;
                    s.paddingTop = 0;
                    s.paddingRight = i < n - 1 ? _gap : 0;
                }
                return;
            }
            var rows = RowConfiguration(n, perRow);
            int index = 0;
            for (int r = 0; r < rows.Count; r++)
            {
                int k = rows[r];
                for (int j = 0; j < k && index < n; j++, index++)
                {
                    var s = _shells[index].Cell.style;
                    s.width = Length.Percent(100f / k);
                    s.flexShrink = 1;
                    s.paddingLeft = _gap * j / k;
                    s.paddingRight = _gap * (k - 1 - j) / k;
                    s.paddingTop = r > 0 ? _gap : 0;
                }
            }
        }
    }

    /// <summary>A <c>*CardItem</c> drawn on its own (outside its block): one non-clickable card.</summary>
    public sealed class CardItemComponent : OpenUIComponent
    {
        private readonly CardBlockKind _kind;
        private CardShell _shell;
        private RenderContext _ctx;

        public CardItemComponent(CardBlockKind kind)
        {
            _kind = kind;
        }

        public CardShell Shell => _shell;

        protected override VisualElement Create(RenderContext ctx)
        {
            _ctx = ctx;
            _shell = _kind.NewShell();
            var root = CardStyles.Use(_shell.Cell);
            root.AddToClassList("oui-card-cell--standalone");
            return root;
        }

        protected override void Update(Props props, RenderContext ctx)
        {
            _ctx = ctx;
            _shell.Bind(new ElementNode { TypeName = _kind.ItemType, Props = props.Values }, ctx, null);
        }

        protected override void OnUnmount() => _shell.Release(_ctx);
    }
}
