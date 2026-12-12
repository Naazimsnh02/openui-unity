using System.Collections.Generic;
using OpenUI.Lang;
using OpenUI.UIToolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenUI.Components
{
    /// <summary>
    /// An image tile: an <see cref="UnityEngine.UIElements.Image"/> loaded through
    /// <see cref="ImageLoader"/>, with the alt text as a placeholder while loading or on error.
    /// </summary>
    internal sealed class ImageTile : VisualElement
    {
        public const string UssClassName = "oui-image-tile";

        private readonly Label _alt;
        private string _src;

        public ImageTile(ScaleMode scaleMode)
        {
            AddToClassList(UssClassName);
            _alt = LayoutUtil.PlainLabel(UssClassName + "__alt");
            _alt.pickingMode = PickingMode.Ignore;
            Image = new Image { scaleMode = scaleMode, pickingMode = PickingMode.Ignore };
            Image.AddToClassList(UssClassName + "__image");
            Add(_alt);
            Add(Image);
        }

        public Image Image { get; }
        public string Src => _src;

        /// <param name="streaming">While the answer streams the URL may still be growing: show the
        /// placeholder and bind once the stream completes, instead of downloading every prefix.</param>
        public void Set(string src, string alt, bool streaming = false)
        {
            LayoutUtil.SetText(_alt, alt ?? "");
            tooltip = alt ?? "";
            src = string.IsNullOrWhiteSpace(src) ? null : src.Trim();
            if (src == _src) return;
            if (src == null)
            {
                Release();
                AddToClassList(UssClassName + "--empty");
                return;
            }
            RemoveFromClassList(UssClassName + "--empty");
            if (streaming)
            {
                // _src stays unset so the post-stream update binds the final URL.
                Release();
                Image.AddToClassList(ImageLoader.LoadingClassName);
                return;
            }
            _src = src;
            ImageLoader.Shared.Bind(Image, src);
        }

        /// <summary>Drops the texture reference and ignores any response still in flight.</summary>
        public void Release()
        {
            _src = null;
            ImageLoader.Shared.Release(Image);
            Image.image = null;
            Image.RemoveFromClassList(ImageLoader.ErrorClassName);
        }
    }

    /// <summary><c>Image(alt, src?)</c>: a 3:2 image, cropped to fill, with rounded corners.</summary>
    [OpenUIComponent("Image")]
    public sealed class ImageComponent : OpenUIComponent
    {
        public const string UssClassName = "oui-image";

        private ImageTile _tile;

        internal ImageTile Tile => _tile;
        public UnityEngine.UIElements.Image ImageElement => _tile.Image;

        protected override VisualElement Create(RenderContext ctx)
        {
            _tile = new ImageTile(ScaleMode.ScaleAndCrop);
            _tile.AddToClassList(UssClassName);
            OpenUITheme.AddStyleSheet(_tile, "OpenUI/content");
            // UI Toolkit has no aspect-ratio: keep 3:2 from the laid-out width.
            _tile.RegisterCallback<GeometryChangedEvent>(e =>
            {
                float h = Mathf.Round(e.newRect.width * 2f / 3f);
                if (h > 0 && Mathf.Abs(_tile.resolvedStyle.height - h) > 0.5f) _tile.style.height = h;
            });
            return _tile;
        }

        protected override void Update(Props props, RenderContext ctx) => _tile.Set(props.String("src"), props.String("alt"), ctx.IsStreaming);

        protected override void OnUnmount() => _tile.Release();
    }

    /// <summary><c>ImageBlock(src, alt?)</c>: a 240px stage that shows the whole image, with a loading state.</summary>
    [OpenUIComponent("ImageBlock")]
    public sealed class ImageBlockComponent : OpenUIComponent
    {
        public const string UssClassName = "oui-image-block";

        private ImageTile _tile;

        internal ImageTile Tile => _tile;
        public UnityEngine.UIElements.Image ImageElement => _tile.Image;

        protected override VisualElement Create(RenderContext ctx)
        {
            var root = new VisualElement();
            root.AddToClassList(UssClassName);
            OpenUITheme.AddStyleSheet(root, "OpenUI/content");
            _tile = new ImageTile(ScaleMode.ScaleToFit);
            root.Add(_tile);
            return root;
        }

        protected override void Update(Props props, RenderContext ctx)
        {
            var src = props.String("src");
            LayoutUtil.Show(Root, !string.IsNullOrWhiteSpace(src));
            _tile.Set(src, props.String("alt"), ctx.IsStreaming);
        }

        protected override void OnUnmount() => _tile.Release();
    }

    /// <summary>
    /// <c>ImageGallery(images: {src, alt?, details?}[])</c>: a mosaic of up to five tiles (the
    /// first one large); a click opens a lightbox with the full image, its caption and a
    /// thumbnail strip. More than five images show a "+N" badge on the last tile.
    /// </summary>
    [OpenUIComponent("ImageGallery")]
    public sealed class ImageGalleryComponent : OpenUIComponent
    {
        public const string UssClassName = "oui-gallery";
        public const int MaxTiles = 5;

        private readonly List<ImageTile> _tiles = new List<ImageTile>();
        private readonly List<GalleryImage> _images = new List<GalleryImage>();
        private VisualElement _grid;
        private VisualElement[] _columns;
        private Label _more;
        private Lightbox _lightbox;
        private int _layoutCount = -1;

        public int TileCount
        {
            get
            {
                int n = 0;
                foreach (var t in _tiles) if (t.parent != null) n++;
                return n;
            }
        }

        public int ImageCount => _images.Count;

        /// <summary>The open lightbox index, or -1.</summary>
        public int PreviewIndex => _lightbox != null && _lightbox.IsOpen ? _lightbox.Index : -1;

        internal VisualElement LightboxElement => _lightbox?.Overlay.Root;

        protected override VisualElement Create(RenderContext ctx)
        {
            var root = new VisualElement();
            root.AddToClassList(UssClassName);
            OpenUITheme.AddStyleSheet(root, "OpenUI/layout");
            OpenUITheme.AddStyleSheet(root, "OpenUI/content");
            _grid = new VisualElement();
            _grid.AddToClassList(UssClassName + "__grid");
            _grid.AddToClassList(LayoutUtil.FlexClass);
            _grid.AddToClassList(LayoutUtil.FlexClass + "--row");
            _grid.AddToClassList("oui-gap-s");
            _columns = new VisualElement[3];
            for (int i = 0; i < 3; i++)
            {
                var col = new VisualElement();
                col.AddToClassList(UssClassName + "__column");
                col.AddToClassList(LayoutUtil.FlexClass);
                col.AddToClassList(LayoutUtil.FlexClass + "--column");
                col.AddToClassList("oui-gap-s");
                _columns[i] = col;
            }
            root.Add(_grid);
            _more = LayoutUtil.PlainLabel(UssClassName + "__more");
            _more.pickingMode = PickingMode.Ignore;
            return root;
        }

        protected override void Update(Props props, RenderContext ctx)
        {
            _images.Clear();
            foreach (var item in props.List("images"))
            {
                if (!(item is OuiObject o)) continue;
                var p = new Props(o);
                var src = p.String("src");
                if (string.IsNullOrWhiteSpace(src)) continue;
                _images.Add(new GalleryImage { Src = src, Alt = p.String("alt"), Details = p.String("details") });
            }
            LayoutUtil.Show(Root, _images.Count > 0);

            int shown = Mathf.Min(_images.Count, MaxTiles);
            while (_tiles.Count < shown)
            {
                int index = _tiles.Count;
                var tile = new ImageTile(ScaleMode.ScaleAndCrop);
                tile.AddToClassList(UssClassName + "__tile");
                tile.pickingMode = PickingMode.Position;
                tile.RegisterCallback<ClickEvent>(_ => OpenPreview(index));
                _tiles.Add(tile);
            }
            for (int i = 0; i < shown; i++) _tiles[i].Set(_images[i].Src, _images[i].Alt, ctx.IsStreaming);
            if (shown != _layoutCount) Arrange(shown);

            int extra = _images.Count - MaxTiles;
            if (extra > 0)
            {
                _more.text = "+" + extra.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (_more.parent != _tiles[MaxTiles - 1]) _tiles[MaxTiles - 1].Add(_more);
            }
            else _more.RemoveFromHierarchy();

            if (_lightbox != null && _lightbox.IsOpen) _lightbox.Refresh(_images);
        }

        /// <summary>Places tiles into up to three columns; tiles move, they are never rebuilt.</summary>
        private void Arrange(int count)
        {
            _layoutCount = count;
            foreach (var t in _tiles) t.RemoveFromHierarchy();
            foreach (var c in _columns) c.RemoveFromHierarchy();
            int[][] plan;
            switch (count)
            {
                case 0: plan = new int[0][]; break;
                case 1: plan = new[] { new[] { 0 } }; break;
                case 2: plan = new[] { new[] { 0 }, new[] { 1 } }; break;
                case 3: plan = new[] { new[] { 0 }, new[] { 1, 2 } }; break;
                case 4: plan = new[] { new[] { 0, 2 }, new[] { 1, 3 } }; break;
                default: plan = new[] { new[] { 0 }, new[] { 1, 3 }, new[] { 2, 4 } }; break;
            }
            for (int c = 0; c < plan.Length; c++)
            {
                var col = _columns[c];
                col.EnableInClassList(UssClassName + "__column--wide", c == 0 && count >= 5);
                foreach (var i in plan[c]) col.Add(_tiles[i]);
                _grid.Add(col);
            }
            Root.EnableInClassList(UssClassName + "--single", count == 1);
        }

        /// <summary>Opens the lightbox at <paramref name="index"/>.</summary>
        public void OpenPreview(int index)
        {
            if (index < 0 || index >= _images.Count) return;
            _lightbox ??= new Lightbox(Root);
            _lightbox.Open(_images, index);
        }

        public void ClosePreview() => _lightbox?.Close();

        protected override void OnUnmount()
        {
            foreach (var t in _tiles) t.Release();
            _lightbox?.Destroy();
        }

        internal struct GalleryImage
        {
            public string Src;
            public string Alt;
            public string Details;
        }

        private sealed class Lightbox
        {
            private readonly List<ImageTile> _thumbs = new List<ImageTile>();
            private readonly ImageTile _main;
            private readonly Label _caption;
            private readonly Label _details;
            private readonly Label _counter;
            private readonly ScrollView _strip;
            private List<GalleryImage> _images = new List<GalleryImage>();

            public Lightbox(VisualElement anchor)
            {
                Overlay = new Overlay(anchor, "OpenUI/content");
                OpenUITheme.AddStyleSheet(Overlay.Root, "OpenUI/layout");
                var panel = Overlay.Panel;
                panel.AddToClassList(UssClassName + "__lightbox");

                var header = new VisualElement();
                header.AddToClassList(UssClassName + "__lightbox-header");
                _counter = LayoutUtil.PlainLabel(UssClassName + "__lightbox-title");
                var close = new Button(Close) { text = "×", tooltip = "Close" };
                close.AddToClassList("oui-modal__close");
                header.Add(_counter);
                header.Add(close);
                panel.Add(header);

                var stage = new VisualElement();
                stage.AddToClassList(UssClassName + "__lightbox-stage");
                _main = new ImageTile(ScaleMode.ScaleToFit);
                _main.AddToClassList(UssClassName + "__lightbox-image");
                var prev = new Button(() => Show(Index - 1)) { text = "‹", tooltip = "Previous" };
                prev.AddToClassList("oui-carousel__nav");
                prev.AddToClassList("oui-carousel__nav--prev");
                prev.AddToClassList(UssClassName + "__lightbox-nav");
                var next = new Button(() => Show(Index + 1)) { text = "›", tooltip = "Next" };
                next.AddToClassList("oui-carousel__nav");
                next.AddToClassList("oui-carousel__nav--next");
                next.AddToClassList(UssClassName + "__lightbox-nav");
                stage.Add(_main);
                stage.Add(prev);
                stage.Add(next);
                panel.Add(stage);

                _caption = LayoutUtil.PlainLabel(UssClassName + "__caption");
                _details = LayoutUtil.PlainLabel(UssClassName + "__details");
                panel.Add(_caption);
                panel.Add(_details);

                _strip = new ScrollView(ScrollViewMode.Horizontal)
                {
                    horizontalScrollerVisibility = ScrollerVisibility.Hidden,
                    verticalScrollerVisibility = ScrollerVisibility.Hidden,
                };
                _strip.AddToClassList(UssClassName + "__strip");
                panel.Add(_strip);

                Overlay.Dismissed += Close;
                Overlay.Root.RegisterCallback<KeyDownEvent>(e =>
                {
                    if (e.keyCode == KeyCode.LeftArrow) Show(Index - 1);
                    else if (e.keyCode == KeyCode.RightArrow) Show(Index + 1);
                });
            }

            public Overlay Overlay { get; }
            public int Index { get; private set; }
            public bool IsOpen => Overlay.IsOpen;

            public void Open(List<GalleryImage> images, int index)
            {
                Refresh(images);
                Overlay.SetOpen(true);
                Show(index);
            }

            public void Refresh(List<GalleryImage> images)
            {
                _images = new List<GalleryImage>(images);
                while (_thumbs.Count < _images.Count)
                {
                    int i = _thumbs.Count;
                    var t = new ImageTile(ScaleMode.ScaleAndCrop);
                    t.AddToClassList(UssClassName + "__thumb");
                    t.RegisterCallback<ClickEvent>(_ => Show(i));
                    _thumbs.Add(t);
                    _strip.Add(t);
                }
                for (int i = _thumbs.Count - 1; i >= _images.Count; i--)
                {
                    _thumbs[i].Release();
                    _thumbs[i].RemoveFromHierarchy();
                    _thumbs.RemoveAt(i);
                }
                for (int i = 0; i < _images.Count; i++) _thumbs[i].Set(_images[i].Src, _images[i].Alt);
                LayoutUtil.Show(_strip, _images.Count > 1);
            }

            public void Show(int index)
            {
                if (_images.Count == 0) return;
                Index = (index % _images.Count + _images.Count) % _images.Count;
                var img = _images[Index];
                _main.Set(img.Src, img.Alt);
                LayoutUtil.SetText(_caption, img.Alt);
                LayoutUtil.SetText(_details, img.Details);
                _counter.text = (Index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + " / " + _images.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
                for (int i = 0; i < _thumbs.Count; i++)
                    _thumbs[i].EnableInClassList(UssClassName + "__thumb--active", i == Index);
                if (Index < _thumbs.Count && _strip.panel != null) _strip.ScrollTo(_thumbs[Index]);
            }

            public void Close() => Overlay.SetOpen(false);

            public void Destroy()
            {
                foreach (var t in _thumbs) t.Release();
                _main.Release();
                Overlay.Destroy();
            }
        }
    }
}
