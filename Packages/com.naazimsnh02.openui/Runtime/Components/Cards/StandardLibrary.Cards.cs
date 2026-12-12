using OpenUI.UIToolkit;

namespace OpenUI.Components
{
    public static partial class StandardLibrary
    {
        static partial void RegisterCards(ComponentRegistry registry)
        {
            registry.Register("Text", () => new TextComponent(false));
            registry.Register("BoldText", () => new TextComponent(true));
            registry.Register("IconText", () => new IconTextComponent());
            registry.Register("ImageText", () => new ImageTextComponent());
            registry.Register("ImageTextLarge", () => new ImageTextLargeComponent());
            registry.Register("MetricIndicatorInline", () => new MetricIndicatorComponent(true));
            registry.Register("MetricIndicatorWithStrikethrough", () => new MetricIndicatorComponent(false));

            registry.Register("OverviewCardBlock", () => new CardBlockComponent(CardBlockKind.Overview));
            registry.Register("OverviewCardItem", () => new CardItemComponent(CardBlockKind.Overview));
            registry.Register("CompositeCardBlock", () => new CardBlockComponent(CardBlockKind.Composite));
            registry.Register("CompositeCardItem", () => new CardItemComponent(CardBlockKind.Composite));
            registry.Register("ContextCardBlock", () => new CardBlockComponent(CardBlockKind.Context));
            registry.Register("ContextCardItem", () => new CardItemComponent(CardBlockKind.Context));
            registry.Register("SnippetCardBlock", () => new CardBlockComponent(CardBlockKind.Snippet));
            registry.Register("SnippetCardItem", () => new CardItemComponent(CardBlockKind.Snippet));
            registry.Register("VisualCardBlock", () => new CardBlockComponent(CardBlockKind.Visual));
            registry.Register("VisualCardItem", () => new CardItemComponent(CardBlockKind.Visual));
        }
    }
}
