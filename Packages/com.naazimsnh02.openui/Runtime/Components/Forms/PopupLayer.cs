using System;
using OpenUI.UIToolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenUI.Components.Forms
{
    /// <summary>
    /// A popup anchored under an element and drawn on top of the whole panel, so scroll views and
    /// clipping parents never cut it off. The layer copies the theme of the nearest OpenUI view so
    /// tokens resolve the same. Closes on outside press, Escape, or <see cref="Close"/>.
    /// Used by Select and DatePicker; reusable by any component that needs a dropdown.
    /// </summary>
    public sealed class PopupLayer
    {
        public const string LayerUssClassName = "oui-popup-layer";
        public const string PopupUssClassName = "oui-popup";

        private readonly VisualElement _anchor;
        private readonly VisualElement _layer;
        private readonly VisualElement _popup;
        private readonly Action _onClosed;
        private bool _closed;

        private PopupLayer(VisualElement anchor, VisualElement content, Action onClosed)
        {
            _anchor = anchor;
            _onClosed = onClosed;

            _layer = new VisualElement { name = "oui-popup-layer", pickingMode = PickingMode.Position };
            _layer.AddToClassList(OpenUIView.UssClassName);
            _layer.AddToClassList(LayerUssClassName);
            OpenUITheme.AddStyleSheets(_layer);
            OpenUITheme.AddStyleSheet(_layer, FormUi.StyleSheet);
            var view = anchor.GetFirstAncestorOfType<OpenUIView>();
            OpenUITheme.Apply(_layer, view != null ? view.ThemeMode : ThemeMode.Dark);

            _popup = new VisualElement { focusable = true };
            _popup.AddToClassList(PopupUssClassName);
            _popup.Add(content);
            _layer.Add(_popup);

            _layer.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.target == _layer) Close();
            });
            _popup.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode != KeyCode.Escape) return;
                e.StopPropagation();
                Close();
                _anchor.Focus();
            }, TrickleDown.TrickleDown);
            _popup.RegisterCallback<GeometryChangedEvent>(_ => Position());
            _anchor.RegisterCallback<DetachFromPanelEvent>(OnAnchorDetached);
        }

        /// <summary>The open popup's frame (content is its only child).</summary>
        public VisualElement Popup => _popup;

        public bool IsOpen => !_closed;

        /// <summary>
        /// Opens <paramref name="content"/> under <paramref name="anchor"/>. Returns null when the anchor
        /// is not in a panel (nothing to draw on).
        /// </summary>
        public static PopupLayer Open(VisualElement anchor, VisualElement content, Action onClosed = null)
        {
            var root = anchor?.panel?.visualTree;
            if (root == null) return null;
            var popup = new PopupLayer(anchor, content, onClosed);
            root.Add(popup._layer);
            popup.Position();
            popup._popup.schedule.Execute(() => popup._popup.Focus());
            return popup;
        }

        public void Close()
        {
            if (_closed) return;
            _closed = true;
            _anchor.UnregisterCallback<DetachFromPanelEvent>(OnAnchorDetached);
            _layer.RemoveFromHierarchy();
            _onClosed?.Invoke();
        }

        private void OnAnchorDetached(DetachFromPanelEvent e) => Close();

        private void Position()
        {
            if (_closed || _layer.parent == null) return;
            var root = _layer.parent;
            var a = _anchor.worldBound;
            if (float.IsNaN(a.width)) return;
            var topLeft = root.WorldToLocal(new Vector2(a.xMin, a.yMax));
            var anchorTop = root.WorldToLocal(new Vector2(a.xMin, a.yMin)).y;
            float rootW = root.layout.width, rootH = root.layout.height;
            float w = _popup.layout.width, h = _popup.layout.height;
            const float gap = 4f;

            _popup.style.minWidth = a.width;
            float left = topLeft.x;
            if (!float.IsNaN(w) && !float.IsNaN(rootW) && rootW > 0) left = Mathf.Clamp(left, 4f, Mathf.Max(4f, rootW - w - 4f));
            float top = topLeft.y + gap;
            bool flip = !float.IsNaN(h) && !float.IsNaN(rootH) && rootH > 0 && top + h > rootH - 4f && anchorTop - gap - h >= 4f;
            if (flip) top = anchorTop - gap - h;
            _popup.EnableInClassList("oui-popup--above", flip);
            if (!Mathf.Approximately(_popup.resolvedStyle.left, left)) _popup.style.left = left;
            if (!Mathf.Approximately(_popup.resolvedStyle.top, top)) _popup.style.top = top;
        }
    }
}
