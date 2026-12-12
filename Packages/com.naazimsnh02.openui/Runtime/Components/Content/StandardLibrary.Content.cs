using OpenUI.UIToolkit;

namespace OpenUI.Components
{
    public static partial class StandardLibrary
    {
        static partial void RegisterContent(ComponentRegistry registry)
        {
            registry
                .Register<CardComponent>()
                .Register<CardHeaderComponent>()
                .Register<TextContentComponent>()
                .Register<MarkDownRendererComponent>()
                .Register<CalloutComponent>()
                .Register<TextCalloutComponent>()
                .Register<ImageComponent>()
                .Register<ImageBlockComponent>()
                .Register<ImageGalleryComponent>()
                .Register<CodeBlockComponent>()
                .Register<InlineHeaderComponent>();
        }
    }
}
