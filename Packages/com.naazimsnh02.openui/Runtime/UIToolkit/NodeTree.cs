using System;
using System.Collections.Generic;
using OpenUI.Lang;
using UnityEngine.UIElements;

namespace OpenUI.UIToolkit
{
    /// <summary>
    /// Keyed, in-place reconciler from <see cref="ElementNode"/> trees to VisualElements
    /// (plan D3.4). Children match by statement id, else component id, else type and position;
    /// a matched mount is updated in place and its Update is skipped when the element renders the
    /// same; unmatched mounts are disposed; new ones are inserted without moving the others.
    /// A title growing from "Mon" to "Monthly Revenue" stays one Label whose text changes.
    /// </summary>
    public sealed class NodeTree
    {
        /// <summary>Type name of the synthetic element that draws a bare string, number or boolean.</summary>
        public const string TextTypeName = "#text";

        public const string EnterClassName = "oui-enter";
        public const string RevealClassName = "oui-reveal";
        public const string DiagnosticClassName = "oui-diagnostic-chip";
        public const string PlaceholderClassName = "oui-placeholder";

        private static readonly IReadOnlyList<OpenUIError> NoErrors = Array.Empty<OpenUIError>();

        private readonly Slot _root;
        private readonly RenderContext _rootContext;
        private IReadOnlyList<OpenUIError> _errors = NoErrors;
        private int _passDepth;

        public NodeTree(VisualElement container, ComponentRegistry registry = null, IRenderHost host = null)
        {
            Container = container ?? throw new ArgumentNullException(nameof(container));
            Registry = registry ?? new ComponentRegistry();
            Host = host ?? OpenUISessionAdapter.Detached();
            _root = new Slot(container);
            _rootContext = new RenderContext(this, null, null);
        }

        public VisualElement Container { get; }
        public ComponentRegistry Registry { get; set; }
        public IRenderHost Host { get; set; }
        public bool IsStreaming { get; private set; }

        /// <summary>New elements get <see cref="EnterClassName"/> for one frame so USS fades them in.</summary>
        public bool AnimateEntries { get; set; } = true;

        /// <summary>Show a small chip for unknown components and failed renders (development aid).</summary>
        public bool ShowDiagnostics { get; set; } = UnityEngine.Debug.isDebugBuild;

        /// <summary>
        /// Called for a component name the registry does not know. Return a renderer to use instead,
        /// or null to draw nothing (a diagnostic chip when <see cref="ShowDiagnostics"/> is on).
        /// </summary>
        public Func<ElementNode, OpenUIComponent> OnUnknownComponent { get; set; }

        /// <summary>Current render errors (code <c>render-error</c>), one per failing component.</summary>
        public IReadOnlyList<OpenUIError> RenderErrors => _errors;

        /// <summary>Raised when <see cref="RenderErrors"/> changes; never re-raised for an unchanged list.</summary>
        public event Action<IReadOnlyList<OpenUIError>> RenderErrorsChanged;

        /// <summary>
        /// Bumped whenever something outside the props changes what components draw: state, form or
        /// query values (a forced render) and the end of streaming. A mount whose last Update ran at an
        /// older version updates even when its element renders the same, including mounts in slots
        /// that were hidden (not re-rendered) when the change happened.
        /// </summary>
        public int StateVersion { get; private set; }

        /// <summary>Marks every mount stale; each updates the next time its slot is reconciled.</summary>
        public void InvalidateState() => StateVersion++;

        /// <summary>Number of mounted elements, including nested ones.</summary>
        public int MountCount
        {
            get
            {
                int n = 0;
                Walk(_root, _ => n++);
                return n;
            }
        }

        /// <summary>
        /// Reconciles the tree into the container. <paramref name="forceUpdate"/> re-runs Update on
        /// every mount (state, form or query values changed). While streaming, a null root keeps
        /// the current UI instead of blanking it.
        /// </summary>
        public void Render(ElementNode root, bool isStreaming, bool forceUpdate = false)
        {
            // The streaming flag is read by components (inputs are disabled while streaming), so a flip
            // must reach them even though their props render the same.
            if (forceUpdate || isStreaming != IsStreaming) StateVersion++;
            IsStreaming = isStreaming;
            if (root == null && isStreaming && _root.Mounts.Count > 0) return;
            var items = new List<ElementNode>(1);
            if (root != null) items.Add(root);
            BeginPass();
            try
            {
                Reconcile(_root, items, _rootContext);
            }
            finally
            {
                EndPass();
            }
        }

        /// <summary>Disposes every mount and empties the container.</summary>
        public void Clear()
        {
            foreach (var m in _root.Mounts) DisposeMount(m, true);
            _root.Mounts.Clear();
            UpdateErrors();
        }

        /// <summary>The component drawing the element from statement <paramref name="statementId"/>, or null.</summary>
        public OpenUIComponent Find(string statementId)
        {
            OpenUIComponent found = null;
            Walk(_root, m =>
            {
                if (found == null && m.Node?.StatementId == statementId) found = m.Component;
            });
            return found;
        }

        internal void RenderSlot(Mount owner, VisualElement container, object value, RenderContext ctx)
        {
            if (container == null) throw new ArgumentNullException(nameof(container));
            var slot = owner != null ? owner.GetSlot(container) : _root.Container == container ? _root : null;
            if (slot == null) throw new InvalidOperationException("RenderChildren needs the context of the component that owns the container.");
            var items = new List<ElementNode>();
            Slot.Flatten(value, items, 0);
            BeginPass();
            try
            {
                Reconcile(slot, items, ctx);
            }
            finally
            {
                EndPass();
            }
        }

        internal void ClearSlot(Mount owner, VisualElement container)
        {
            if (owner?.Slots == null || !owner.Slots.TryGetValue(container, out var slot)) return;
            foreach (var m in slot.Mounts) DisposeMount(m, true);
            slot.Mounts.Clear();
            owner.Slots.Remove(container);
        }

        private void BeginPass() => _passDepth++;

        private void EndPass()
        {
            if (--_passDepth == 0)
            {
                UpdateErrors();
            }
        }

        private void Reconcile(Slot slot, List<ElementNode> items, RenderContext parentCtx)
        {
            var old = new Dictionary<string, Mount>(slot.Mounts.Count, StringComparer.Ordinal);
            var occurrences = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var m in slot.Mounts) old[m.Key] = m;

            var next = new List<Mount>(items.Count);
            foreach (var node in items)
            {
                var baseKey = Slot.KeyOf(node);
                occurrences.TryGetValue(baseKey, out var n);
                occurrences[baseKey] = n + 1;
                var key = baseKey + "#" + n;

                if (old.TryGetValue(key, out var mount) && mount.Node.TypeName == node.TypeName)
                {
                    old.Remove(key);
                    if (mount.Context.FormName != parentCtx.FormName)
                    {
                        // The enclosing form was renamed (streaming or an edit patch): re-resolve fields.
                        mount.Context.FormName = parentCtx.FormName;
                        mount.Version = -1;
                    }
                    UpdateMount(mount, node);
                }
                else
                {
                    mount = CreateMount(key, node, parentCtx);
                }
                next.Add(mount);
            }

            foreach (var gone in old.Values) DisposeMount(gone, true);

            // Place: matched elements already sit in order, so only new ones are inserted.
            var container = slot.Container;
            for (int i = 0; i < next.Count; i++)
            {
                var el = next[i].Element;
                if (i < container.childCount && container[i] == el) continue;
                container.Insert(Math.Min(i, container.childCount), el);
            }
            slot.Mounts = next;
        }

        private Mount CreateMount(string key, ElementNode node, RenderContext parentCtx)
        {
            var mount = new Mount(key, node);
            mount.Context = new RenderContext(this, mount, parentCtx.FormName);
            mount.Component = ResolveComponent(node);
            TryCreate(mount);
            if (mount.Created) RunUpdate(mount);
            if (AnimateEntries && mount.Created) PlayEnter(mount.Element);
            return mount;
        }

        private OpenUIComponent ResolveComponent(ElementNode node)
        {
            if (node.TypeName == TextTypeName) return new TextValueComponent();
            var component = Registry?.Create(node.TypeName);
            if (component != null) return component;
            component = OnUnknownComponent?.Invoke(node);
            if (component != null) return component;
            return ShowDiagnostics
                ? new DiagnosticComponent("Unknown component: " + node.TypeName)
                : (OpenUIComponent)new EmptyComponent();
        }

        private void TryCreate(Mount mount)
        {
            var component = mount.Component;
            component.Node = mount.Node;
            var error = ErrorBoundary.Run(mount.Node, "Create", () => component.Mount(mount.Context));
            var previous = mount.Element;
            if (error == null && component.Root != null)
            {
                mount.Created = true;
                mount.Error = null;
                mount.Element = component.Root;
                component.Root.AddToClassList(RevealClassName);
            }
            else
            {
                mount.Error = error ?? new OpenUIError
                {
                    Source = OpenUIErrorSources.Runtime,
                    Code = ErrorBoundary.RenderErrorCode,
                    Component = mount.Node.TypeName,
                    StatementId = mount.Node.StatementId,
                    Message = $"Component {mount.Node.TypeName} returned no element from Create.",
                };
                mount.Element ??= Placeholder(mount.Node);
            }
            if (previous != null && previous != mount.Element) previous.RemoveFromHierarchy();
        }

        private void UpdateMount(Mount mount, ElementNode node)
        {
            var previous = mount.Node;
            mount.Node = node;
            bool changed = mount.Version != StateVersion || !RendersSame.Check(previous, node);
            if (!changed) return;
            if (!mount.Created)
            {
                // Create failed before: try again now that the input changed.
                TryCreate(mount);
                if (!mount.Created) return;
            }
            RunUpdate(mount);
        }

        private void RunUpdate(Mount mount)
        {
            var component = mount.Component;
            var node = mount.Node;
            component.Node = node;
            mount.Version = StateVersion;
            mount.Error = ErrorBoundary.Run(node, "Update", () => component.Refresh(new Props(node.Props), mount.Context));
        }

        private static void DisposeMount(Mount mount, bool detach)
        {
            if (mount.Disposed) return;
            mount.Disposed = true;
            if (mount.Slots != null)
            {
                foreach (var slot in mount.Slots.Values)
                    foreach (var child in slot.Mounts)
                        DisposeMount(child, false);
                mount.Slots = null;
            }
            if (mount.Created) ErrorBoundary.Run(mount.Node, "Dispose", mount.Component.Unmount);
            if (detach) mount.Element?.RemoveFromHierarchy();
        }

        private VisualElement Placeholder(ElementNode node)
        {
            if (ShowDiagnostics)
                return DiagnosticComponent.Chip($"{node.TypeName} failed to render");
            var el = new VisualElement { name = "oui-placeholder" };
            el.AddToClassList(PlaceholderClassName);
            el.style.display = DisplayStyle.None;
            return el;
        }

        private static void PlayEnter(VisualElement el)
        {
            el.AddToClassList(EnterClassName);
            // Remove the class after the element has been laid out once, so the USS transition runs.
            EventCallback<GeometryChangedEvent> onLayout = null;
            onLayout = _ =>
            {
                el.UnregisterCallback(onLayout);
                el.schedule.Execute(() => el.RemoveFromClassList(EnterClassName));
            };
            el.RegisterCallback(onLayout);
        }

        private void UpdateErrors()
        {
            List<OpenUIError> errors = null;
            Walk(_root, m =>
            {
                if (m.Error != null) (errors ??= new List<OpenUIError>()).Add(m.Error);
            });
            IReadOnlyList<OpenUIError> next = (IReadOnlyList<OpenUIError>)errors ?? NoErrors;
            if (SameErrors(_errors, next)) return;
            _errors = next;
            RenderErrorsChanged?.Invoke(next);
        }

        internal static bool SameErrors(IReadOnlyList<OpenUIError> a, IReadOnlyList<OpenUIError> b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a == null || b == null || a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
            {
                var x = a[i];
                var y = b[i];
                if (ReferenceEquals(x, y)) continue;
                if (x.Code != y.Code || x.Source != y.Source || x.Component != y.Component
                    || x.StatementId != y.StatementId || x.Path != y.Path || x.Message != y.Message
                    || x.ToolName != y.ToolName || x.IsWarning != y.IsWarning)
                    return false;
            }
            return true;
        }

        private static void Walk(Slot slot, Action<Mount> visit)
        {
            foreach (var m in slot.Mounts)
            {
                visit(m);
                if (m.Slots == null) continue;
                foreach (var child in m.Slots.Values) Walk(child, visit);
            }
        }

        /// <summary>Draws a bare string, number or boolean from a slot as text.</summary>
        private sealed class TextValueComponent : OpenUIComponent
        {
            private Label _label;

            protected override VisualElement Create(RenderContext ctx)
            {
                _label = OpenUIElements.PlainLabel();
                return _label;
            }

            protected override void Update(Props props, RenderContext ctx) => _label.text = props.String("value", "");
        }

        private sealed class EmptyComponent : OpenUIComponent
        {
            protected override VisualElement Create(RenderContext ctx)
            {
                var el = new VisualElement();
                el.AddToClassList(PlaceholderClassName);
                el.style.display = DisplayStyle.None;
                return el;
            }

            protected override void Update(Props props, RenderContext ctx) { }
        }

        private sealed class DiagnosticComponent : OpenUIComponent
        {
            private readonly string _text;

            public DiagnosticComponent(string text)
            {
                _text = text;
            }

            public static Label Chip(string text)
            {
                var chip = OpenUIElements.PlainLabel(text);
                chip.AddToClassList(DiagnosticClassName);
                return chip;
            }

            protected override VisualElement Create(RenderContext ctx) => Chip(_text);

            protected override void Update(Props props, RenderContext ctx) { }
        }
    }
}
