using OpenUI.UIToolkit;

namespace OpenUI.Components
{
    public static partial class StandardLibrary
    {
        static partial void RegisterLayout(ComponentRegistry registry)
        {
            registry
                .Register<StackComponent>()
                .Register<TabsComponent>()
                .Register<TabItemComponent>()
                .Register<AccordionComponent>()
                .Register<AccordionItemComponent>()
                .Register<StepsComponent>()
                .Register<StepsItemComponent>()
                .Register<CarouselComponent>()
                .Register<ModalComponent>()
                .Register<SeparatorComponent>();
        }
    }
}
