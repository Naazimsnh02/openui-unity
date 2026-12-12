using OpenUI.UIToolkit;

namespace OpenUI.Components
{
    public static partial class StandardLibrary
    {
        static partial void RegisterDataDisplay(ComponentRegistry registry)
        {
            registry.Register("Icon", () => new IconComponent());
            registry.Register("Tag", () => new TagComponent());
            registry.Register("TagBlock", () => new TagBlockComponent());
            registry.Register("ListBlock", () => new ListBlockComponent());
            registry.Register("ListItem", () => new ListItemComponent());
            registry.Register("EntityList", () => new EntityListComponent());
        }
    }
}
