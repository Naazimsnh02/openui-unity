using System.Collections.Generic;
using OpenUI.Lang;
using UnityEngine.UIElements;

namespace OpenUI.UIToolkit
{
    /// <summary>
    /// One rendered element: its component instance, the <see cref="VisualElement"/> it put in the
    /// parent container, and the slots it renders children into. Lives as long as its key matches.
    /// </summary>
    internal sealed class Mount
    {
        public Mount(string key, ElementNode node)
        {
            Key = key;
            Node = node;
        }

        /// <summary>Identity within the parent slot (see <see cref="Slot.KeyOf"/>).</summary>
        public readonly string Key;

        public ElementNode Node;
        public OpenUIComponent Component;
        public RenderContext Context;

        /// <summary>What sits in the parent container: the component root, or a placeholder.</summary>
        public VisualElement Element;

        /// <summary>True once <see cref="OpenUIComponent.Mount"/> succeeded.</summary>
        public bool Created;

        /// <summary>The current render-error, or null when the last Create/Update succeeded.</summary>
        public OpenUIError Error;

        public bool Disposed;

        /// <summary><see cref="NodeTree.StateVersion"/> at the last Update; -1 forces the next one.</summary>
        public int Version = -1;

        /// <summary>Child slots by container, created on first <see cref="RenderContext.RenderChildren"/>.</summary>
        public Dictionary<VisualElement, Slot> Slots;

        public Slot GetSlot(VisualElement container)
        {
            Slots ??= new Dictionary<VisualElement, Slot>();
            if (!Slots.TryGetValue(container, out var slot))
            {
                slot = new Slot(container);
                Slots.Add(container, slot);
            }
            return slot;
        }
    }

    /// <summary>
    /// An ordered list of mounts drawn into one container. The container is owned by the slot:
    /// put other children in a sibling element, not in the same container.
    /// </summary>
    internal sealed class Slot
    {
        public Slot(VisualElement container)
        {
            Container = container;
        }

        public readonly VisualElement Container;
        public List<Mount> Mounts = new List<Mount>();

        /// <summary>
        /// Key of a child: its statement id when it came from a named statement, else its component
        /// id (<c>name.n</c>, stable while the source grows), else its type name. The caller adds an
        /// occurrence suffix so repeated keys (<c>[a, a]</c>, unkeyed siblings) match in order.
        /// </summary>
        public static string KeyOf(ElementNode node)
        {
            if (node.TypeName == NodeTree.TextTypeName) return "v:";
            if (node.StatementId != null) return "s:" + node.StatementId;
            if (node.ComponentId != null) return "c:" + node.ComponentId + ":" + node.TypeName;
            return "t:" + node.TypeName;
        }

        /// <summary>Flattens a slot value: an element, nested lists, primitives as text; nulls and data skipped.</summary>
        public static void Flatten(object value, List<ElementNode> into, int depth)
        {
            if (value == null || depth > 32) return;
            switch (value)
            {
                case ElementNode e:
                    into.Add(e);
                    break;
                case OuiList list:
                    foreach (var item in list) Flatten(item, into, depth + 1);
                    break;
                case string _:
                case double _:
                case bool _:
                case int _:
                case long _:
                case float _:
                    into.Add(new ElementNode
                    {
                        TypeName = NodeTree.TextTypeName,
                        Props = new OuiObject { ["value"] = value },
                    });
                    break;
            }
        }
    }
}
