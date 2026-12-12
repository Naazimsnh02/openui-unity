using System.Collections.Generic;
using OpenUI.Lang;
using OpenUI.UIToolkit;
using UnityEngine.UIElements;

namespace OpenUI.Components
{
    /// <summary>
    /// <c>Steps(items: StepsItem[])</c>: a numbered vertical stepper. Each step has a number
    /// badge on a rail, a title and markdown details. Steps are added in place as they stream.
    /// </summary>
    [OpenUIComponent("Steps")]
    public sealed class StepsComponent : OpenUIComponent
    {
        public const string UssClassName = "oui-steps";
        public const string ItemUssClassName = UssClassName + "__item";
        public const string RailUssClassName = UssClassName + "__rail";
        public const string BadgeUssClassName = UssClassName + "__badge";
        public const string LineUssClassName = UssClassName + "__line";
        public const string BodyUssClassName = UssClassName + "__body";
        public const string TitleUssClassName = UssClassName + "__title";
        public const string DetailsUssClassName = UssClassName + "__details";

        private readonly List<StepView> _steps = new List<StepView>();
        private RenderContext _ctx;

        public int StepCount => _steps.Count;

        public StepView StepAt(int i) => _steps[i];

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
                if (item.TypeName == "StepsItem") items.Add(item);
            for (int i = 0; i < items.Count; i++)
            {
                if (i >= _steps.Count)
                {
                    var step = new StepView(() => _ctx);
                    _steps.Add(step);
                    Root.Add(step.Element);
                }
                _steps[i].Apply(i + 1, LayoutUtil.ItemProps(items[i]), i == items.Count - 1, ctx.IsStreaming);
            }
            for (int k = _steps.Count - 1; k >= items.Count; k--)
            {
                _steps[k].Element.RemoveFromHierarchy();
                _steps.RemoveAt(k);
            }
        }

        /// <summary>One drawn step (number badge, title, details).</summary>
        public sealed class StepView
        {
            public readonly VisualElement Element = new VisualElement();
            public readonly Label Badge = LayoutUtil.PlainLabel(BadgeUssClassName);
            public readonly Label Title = LayoutUtil.PlainLabel(TitleUssClassName);
            public readonly MarkdownView Details = new MarkdownView();

            public StepView(System.Func<RenderContext> ctx)
            {
                Element.AddToClassList(ItemUssClassName);
                var rail = new VisualElement();
                rail.AddToClassList(RailUssClassName);
                var line = new VisualElement();
                line.AddToClassList(LineUssClassName);
                rail.Add(Badge);
                rail.Add(line);
                var body = new VisualElement();
                body.AddToClassList(BodyUssClassName);
                Details.AddToClassList(DetailsUssClassName);
                LayoutUtil.WireLinks(Details, ctx);
                body.Add(Title);
                body.Add(Details);
                Element.Add(rail);
                Element.Add(body);
            }

            public void Apply(int number, Props p, bool last, bool streaming = false)
            {
                var n = number.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (Badge.text != n) Badge.text = n;
                LayoutUtil.SetText(Title, p.String("title"));
                Details.Streaming = streaming;
                Details.Markdown = p.String("details") ?? "";
                LayoutUtil.Show(Details, !string.IsNullOrEmpty(Details.Markdown));
                Element.EnableInClassList(ItemUssClassName + "--last", last);
            }
        }
    }

    /// <summary><c>StepsItem(title, details)</c>: data for <see cref="StepsComponent"/>; alone it draws a single step.</summary>
    [OpenUIComponent("StepsItem")]
    public sealed class StepsItemComponent : OpenUIComponent
    {
        private StepsComponent.StepView _step;
        private RenderContext _ctx;

        protected override VisualElement Create(RenderContext ctx)
        {
            _ctx = ctx;
            var root = new VisualElement();
            root.AddToClassList(StepsComponent.UssClassName);
            OpenUITheme.AddStyleSheet(root, "OpenUI/layout");
            _step = new StepsComponent.StepView(() => _ctx);
            root.Add(_step.Element);
            return root;
        }

        protected override void Update(Props props, RenderContext ctx)
        {
            _ctx = ctx;
            _step.Apply(1, props, true, ctx.IsStreaming);
        }
    }
}
