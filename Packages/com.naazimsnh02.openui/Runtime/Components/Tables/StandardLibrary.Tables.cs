using OpenUI.UIToolkit;

namespace OpenUI.Components
{
    public static partial class StandardLibrary
    {
        static partial void RegisterTables(ComponentRegistry registry)
        {
            registry.Register("Table", () => new TableComponent());
            registry.Register("Col", () => new ColComponent());
            registry.Register("EditableTable", () => new EditableTableComponent());
        }
    }
}
