using System;
using System.Collections.Generic;
using OpenUI.Lang;
using OpenUI.UIToolkit;
using UnityEngine.UIElements;

namespace OpenUI.Components
{
    /// <summary>Flex helpers shared by Stack and Card: prop values map to USS modifier classes.</summary>
    internal static class LayoutUtil
    {
        public const string FlexClass = "oui-flex";

        private static readonly string[] Gaps = { "none", "xs", "s", "m", "l", "xl", "2xl" };
        private static readonly string[] Aligns = { "start", "center", "end", "stretch", "baseline" };
        private static readonly string[] Justifies = { "start", "center", "end", "between", "around", "evenly" };

        /// <summary>
        /// Applies direction, gap, align, justify and wrap as classes (<c>oui-flex--row</c>,
        /// <c>oui-gap-m</c>, ...). Unknown or missing values use the defaults (column, gap m).
        /// </summary>
        public static void ApplyFlex(VisualElement el, Props props, string defaultGap = "m")
        {
            el.AddToClassList(FlexClass);
            bool row = props.String("direction") == "row";
            el.EnableInClassList(FlexClass + "--row", row);
            el.EnableInClassList(FlexClass + "--column", !row);
            bool wrap = props.Bool("wrap");
            el.EnableInClassList(FlexClass + "--wrap", wrap);

            SetChoice(el, "oui-gap-", Gaps, props.String("gap"), defaultGap);
            SetChoice(el, FlexClass + "--align-", Aligns, props.String("align"), null);
            var justify = props.String("justify");
            if (wrap && justify == "between") justify = "start"; // as react-ui
            SetChoice(el, FlexClass + "--justify-", Justifies, justify, null);
        }

        /// <summary>Enables exactly one <paramref name="prefix"/>+value class (or none).</summary>
        public static void SetChoice(VisualElement el, string prefix, IReadOnlyList<string> values, string value, string fallback)
        {
            if (value == null || Array.IndexOf((string[])values, value) < 0) value = fallback;
            foreach (var v in values) el.EnableInClassList(prefix + v, v == value);
        }

        /// <summary>A Label that shows model text literally (no rich text tags).</summary>
        public static Label PlainLabel(string className) => OpenUIElements.PlainLabel(null, className);

        /// <summary>Sets text and hides the label when empty.</summary>
        public static void SetText(Label label, string text)
        {
            text ??= "";
            if (label.text != text) label.text = text;
            label.style.display = text.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
        }

        public static void Show(VisualElement el, bool visible) =>
            el.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;

        /// <summary>An action plan that opens <paramref name="url"/> (markdown links).</summary>
        public static ActionPlan OpenUrlPlan(string url) => new ActionPlan
        {
            Steps = { new ActionStep { Type = ActionStepTypes.OpenUrl, Url = url } },
        };

        /// <summary>Wires a MarkdownView's links to the open_url action of the component's context.</summary>
        public static void WireLinks(MarkdownView view, Func<RenderContext> ctx)
        {
            view.LinkClicked += url =>
            {
                if (MarkdownInline.IsSafeUrl(url)) ctx()?.Trigger(url, OpenUrlPlan(url));
            };
        }

        /// <summary>Data-only item props: the item element's props, or empty for anything else.</summary>
        public static Props ItemProps(ElementNode item) => new Props(item?.Props);

        /// <summary>
        /// The overlay layer for modals and lightboxes: the enclosing <see cref="OpenUIView"/> (so
        /// tokens and theme apply), else the topmost ancestor.
        /// </summary>
        public static VisualElement OverlayLayer(VisualElement from)
        {
            var view = from.GetFirstAncestorOfType<OpenUIView>();
            if (view != null) return view;
            VisualElement top = from;
            while (top.parent != null) top = top.parent;
            return top;
        }
    }

    /// <summary>
    /// A full-surface overlay (backdrop + centered panel) that lives on the view's overlay layer while
    /// its anchor element is attached. Escape and backdrop clicks call <see cref="Dismissed"/>.
    /// </summary>
    internal sealed class Overlay
    {
        public const string UssClassName = "oui-overlay";
        public const string PanelUssClassName = UssClassName + "__panel";
        public const string OpenUssClassName = UssClassName + "--open";

        private readonly VisualElement _anchor;
        private bool _open;

        public Overlay(VisualElement anchor, string styleSheet)
        {
            _anchor = anchor;
            Root = new VisualElement();
            Root.AddToClassList(UssClassName);
            Root.focusable = true;
            Root.tabIndex = 0;
            if (styleSheet != null) OpenUITheme.AddStyleSheet(Root, styleSheet);
            Panel = new VisualElement();
            Panel.AddToClassList(PanelUssClassName);
            Root.Add(Panel);

            Root.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.target == Root) Dismissed?.Invoke();
            });
            Root.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == UnityEngine.KeyCode.Escape)
                {
                    e.StopPropagation();
                    Dismissed?.Invoke();
                }
            }, TrickleDown.TrickleDown);

            anchor.RegisterCallback<AttachToPanelEvent>(_ => anchor.schedule.Execute(Sync));
            anchor.RegisterCallback<DetachFromPanelEvent>(_ => Root.RemoveFromHierarchy());
        }

        public VisualElement Root { get; }
        public VisualElement Panel { get; }
        public bool IsOpen => _open;

        public event Action Dismissed;

        public void SetOpen(bool open)
        {
            if (_open == open) return;
            _open = open;
            Sync();
        }

        /// <summary>Removes the overlay for good (component unmounted).</summary>
        public void Destroy()
        {
            _open = false;
            Root.RemoveFromHierarchy();
        }

        private void Sync()
        {
            if (!_open)
            {
                Root.RemoveFromClassList(OpenUssClassName);
                Root.RemoveFromHierarchy();
                return;
            }
            if (_anchor.panel == null)
            {
                // Not attached yet (or a headless test): keep it with the anchor so it still exists.
                if (Root.parent == null) _anchor.Add(Root);
            }
            else
            {
                var layer = LayoutUtil.OverlayLayer(_anchor);
                if (Root.parent != layer)
                {
                    Root.RemoveFromHierarchy();
                    layer.Add(Root);
                }
            }
            Root.BringToFront();
            Root.schedule.Execute(() =>
            {
                if (!_open) return;
                Root.AddToClassList(OpenUssClassName);
                Root.Focus();
            });
        }
    }
}
