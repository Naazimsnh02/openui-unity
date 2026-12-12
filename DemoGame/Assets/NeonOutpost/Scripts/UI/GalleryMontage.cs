using System.Collections.Generic;
using OpenUI.Components;
using OpenUI.Lang;
using OpenUI.Samples.ComponentGallery;
using OpenUI.UIToolkit;
using UnityEngine.UIElements;

namespace NeonOutpost
{
    /// <summary>
    /// A fast montage of the whole standard library: pages of tiles, each rendering one component's gallery
    /// program (from the package's Component Gallery sample) with a running "n / 82" counter.
    /// </summary>
    public sealed class GalleryMontage : VisualElement
    {
        public const int TilesPerPage = 12;

        private readonly ComponentRegistry _components;
        private readonly Library _library = StandardLibrary.Create();
        private readonly List<GalleryEntry> _entries = new List<GalleryEntry>();
        private readonly VisualElement _grid;
        private readonly Label _count;
        private readonly List<OpenUIView> _views = new List<OpenUIView>();
        private int _page = -1;

        public GalleryMontage(ComponentRegistry components)
        {
            _components = components;
            AddToClassList("montage");
            pickingMode = PickingMode.Ignore;
            foreach (var e in GalleryCatalog.Load())
                if (e.Group != GalleryCatalog.ShowcaseGroup) _entries.Add(e);

            var head = UiKit.Box("montage-head", this);
            _count = UiKit.Text("0 / " + Total, "montage-count", head);
            UiKit.Text("OPENUI STANDARD LIBRARY  ·  EVERY COMPONENT, NATIVE UI TOOLKIT", "montage-title", head);
            _grid = UiKit.Box("montage-grid", this);
            style.display = DisplayStyle.None;
        }

        public int Total => _entries.Count;
        public int PageCount => (_entries.Count + TilesPerPage - 1) / TilesPerPage;

        public void SetVisible(bool visible)
        {
            style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            EnableInClassList("montage--on", visible);
            if (!visible) Clear(-1);
        }

        /// <summary>Shows page <paramref name="page"/> (0-based) with its tiles rendered.</summary>
        public void ShowPage(int page, ThemeMode theme = ThemeMode.Dark)
        {
            if (page == _page || page < 0 || page >= PageCount) return;
            Clear(page);
            int start = page * TilesPerPage;
            for (int i = start; i < System.Math.Min(start + TilesPerPage, _entries.Count); i++)
            {
                var entry = _entries[i];
                var tile = UiKit.Box("tile", _grid);
                var head = UiKit.Box("tile-head", tile);
                UiKit.Text(entry.Name, "tile-name", head);
                UiKit.Text(GalleryCatalog.TitleOf(entry.Group), "tile-group", head);
                var body = UiKit.Box("tile-body", tile);
                var view = new OpenUIView { Library = _library, Components = _components, AnimateEntries = true, ThemeMode = theme, ShowDiagnostics = false };
                view.AddToClassList("tile-view");
                body.Add(view);
                view.SetResponse(entry.Source, false);
                _views.Add(view);
            }
            _count.text = System.Math.Min(start + TilesPerPage, _entries.Count) + " / " + Total;
        }

        private void Clear(int page)
        {
            foreach (var v in _views) v.Dispose();
            _views.Clear();
            _grid.Clear();
            _page = page;
        }
    }
}
