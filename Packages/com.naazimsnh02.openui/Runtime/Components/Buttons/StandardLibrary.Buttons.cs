using OpenUI.UIToolkit;

namespace OpenUI.Components
{
    public static partial class StandardLibrary
    {
        static partial void RegisterButtons(ComponentRegistry registry)
        {
            registry
                .Register<ButtonComponent>()
                .Register<ButtonsComponent>()
                .Register<IconButtonComponent>();
        }
    }
}
