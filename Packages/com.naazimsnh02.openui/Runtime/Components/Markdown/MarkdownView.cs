using System;
using System.Collections.Generic;
using System.Globalization;
using OpenUI.UIToolkit;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.UIElements.Experimental;

namespace OpenUI.Components
{
    /// <summary>
    /// Renders (possibly half-received, streaming) markdown as native UI Toolkit elements.
    /// Shared by every component that shows markdown text.
    /// <para>
    /// Pipeline: <see cref="MarkdownParser"/> to a small block model, then an in-place reconcile:
    /// block <i>i</i> keeps its element while its kind stays the same, so a streaming paragraph is
    /// one <see cref="Label"/> whose text grows, and a growing list only gains rows.
    /// Links are <c>&lt;link&gt;</c> tags; clicks raise <see cref="LinkClicked"/>.
    /// </para>
    /// </summary>
    public class MarkdownView : VisualElement
    {
        public const string UssClassName = "oui-markdown";
        public const string ParagraphUssClassName = UssClassName + "__p";
        public const string HeadingUssClassName = UssClassName + "__h";
        public const string ListUssClassName = UssClassName + "__list";
        public const string ListItemUssClassName = UssClassName + "__li";
        public const string MarkerUssClassName = UssClassName + "__marker";
        public const string ItemBodyUssClassName = UssClassName + "__li-body";
        public const string QuoteUssClassName = UssClassName + "__quote";
        public const string RuleUssClassName = UssClassName + "__hr";
        public const string TableUssClassName = UssClassName + "__table";
        public const string RowUssClassName = UssClassName + "__tr";
        public const string HeaderRowUssClassName = UssClassName + "__tr--head";
        public const string CellUssClassName = UssClassName + "__td";
        public const string CodeUssClassName = UssClassName + "__code";
        public const string InlineUssClassName = UssClassName + "--inline";
        public const string ImageUssClassName = UssClassName + "__image";

        private static readonly CustomStyleProperty<Color> LinkColorProperty = new CustomStyleProperty<Color>("--oui-md-link");
        private static readonly CustomStyleProperty<Color> CodeTextProperty = new CustomStyleProperty<Color>("--oui-md-code-text");
        private static readonly CustomStyleProperty<Color> CodeBackgroundProperty = new CustomStyleProperty<Color>("--oui-md-code-background");

        private readonly List<BlockView> _views = new List<BlockView>();
        private string _markdown;
        private MdPalette _palette = MdPalette.Default;
        private bool _rendered;
        private bool _streaming;
        private bool _tail;

        // Incremental parsing: blocks of a prefix that later text can no longer change.
        private string _stableSource = "";
        private readonly List<MdBlock> _stableBlocks = new List<MdBlock>();

        public MarkdownView()
        {
            AddToClassList(UssClassName);
            OpenUITheme.AddStyleSheet(this, "OpenUI/markdown");
            RegisterCallback<CustomStyleResolvedEvent>(OnCustomStyle);
        }

        /// <summary>Markdown source. Setting the same text again is a no-op.</summary>
        public string Markdown
        {
            get => _markdown;
            set
            {
                if (_markdown == value) return;
                _markdown = value;
                Render(false);
            }
        }

        /// <summary>
        /// True while the text is still streaming: only then is unfinished markup in the last block
        /// (<c>**bold</c>, <c>[link](ur</c>) closed provisionally. Setting it to false re-renders, so
        /// a finished answer shows CommonMark's literal reading.
        /// </summary>
        public bool Streaming
        {
            get => _streaming;
            set
            {
                if (_streaming == value) return;
                _streaming = value;
                if (_rendered) Render(true);
            }
        }

        /// <summary>Raised with the link target when a link is clicked.</summary>
        public event Action<string> LinkClicked;

        /// <summary>Animate blocks that appear after the first render (they fade in like new elements).</summary>
        public bool AnimateNewBlocks { get; set; } = true;

        /// <summary>Number of top-level blocks currently drawn.</summary>
        public int BlockCount => _views.Count;

        /// <summary>Colors baked into rich text (links, inline code), resolved from USS.</summary>
        public MdPalette Palette => _palette;

        internal void RaiseLink(string url)
        {
            if (MarkdownInline.IsSafeUrl(url)) LinkClicked?.Invoke(url);
        }

        private void OnCustomStyle(CustomStyleResolvedEvent e)
        {
            if (ReadPalette(e.customStyle, ref _palette)) Render(true);
        }

        /// <summary>
        /// Reads <c>--oui-md-link</c>, <c>--oui-md-code-text</c> and <c>--oui-md-code-background</c>
        /// (theme colors baked into rich text) into <paramref name="palette"/>; true if it changed.
        /// </summary>
        public static bool ReadPalette(ICustomStyle style, ref MdPalette palette)
        {
            var next = palette;
            if (style.TryGetValue(LinkColorProperty, out var link)) next.Link = Hex(link);
            if (style.TryGetValue(CodeTextProperty, out var codeText)) next.CodeText = Hex(codeText);
            if (style.TryGetValue(CodeBackgroundProperty, out var codeBg)) next.CodeBackground = Hex(codeBg);
            if (next.Link == palette.Link && next.CodeText == palette.CodeText && next.CodeBackground == palette.CodeBackground) return false;
            palette = next;
            return true;
        }

        private static string Hex(Color c) => "#" + ColorUtility.ToHtmlStringRGBA(c);

        private void Render(bool force)
        {
            var blocks = ParseIncremental(_markdown ?? "");
            Reconcile(this, this, _views, blocks, force, _rendered && AnimateNewBlocks);
            _rendered = true;
        }

        /// <summary>
        /// Parses <paramref name="markdown"/>, reusing the blocks of the longest already-parsed
        /// prefix that ends before a top-level blank line outside a code fence and is followed by
        /// an unindented, non-list line (so nothing after it can extend those blocks). Streaming
        /// then costs O(tail) per chunk instead of O(answer).
        /// </summary>
        internal List<MdBlock> ParseIncremental(string markdown)
        {
            int stable = _stableSource.Length;
            if (stable > 0 && (markdown.Length < stable || string.CompareOrdinal(markdown, 0, _stableSource, 0, stable) != 0))
            {
                _stableSource = "";
                _stableBlocks.Clear();
                stable = 0;
            }
            int cut = StableCut(markdown, stable);
            if (cut > stable)
            {
                _stableBlocks.AddRange(MarkdownParser.Parse(markdown.Substring(stable, cut - stable)));
                _stableSource = markdown.Substring(0, cut);
                stable = cut;
            }
            var tail = MarkdownParser.Parse(markdown.Substring(stable));
            var all = new List<MdBlock>(_stableBlocks.Count + tail.Count);
            all.AddRange(_stableBlocks);
            all.AddRange(tail);
            return all;
        }

        /// <summary>The last safe cut at or after <paramref name="from"/> (a line start outside any fence), or <paramref name="from"/>.</summary>
        private static int StableCut(string s, int from)
        {
            int best = from;
            string fence = null;
            bool prevBlank = false;
            int i = from;
            while (i < s.Length)
            {
                int nl = s.IndexOf('\n', i);
                if (nl < 0) break; // the last line may still grow: never cut at or after it
                var line = s.Substring(i, nl - i);
                var t = line.Trim();
                if (fence != null)
                {
                    if (t.StartsWith(fence, StringComparison.Ordinal) && t.TrimEnd(fence[0]).Length == 0) fence = null;
                    prevBlank = false;
                }
                else if (t.Length == 0)
                {
                    prevBlank = true;
                }
                else
                {
                    if (prevBlank && i > from && line[0] != ' ' && line[0] != '\t'
                        && !MarkdownParser.IsListItem(line, out _, out _, out _, out _))
                        best = i;
                    if (MarkdownParser.IsFence(t, out var f, out _)) fence = f;
                    prevBlank = false;
                }
                i = nl + 1;
            }
            return best;
        }

        internal static void Reconcile(MarkdownView owner, VisualElement container, List<BlockView> views, List<MdBlock> blocks, bool force, bool animate)
        {
            bool top = container == owner;
            int i = 0;
            for (; i < blocks.Count; i++)
            {
                var block = blocks[i];
                // Unfinished markup is closed provisionally only in the streaming tail.
                if (top) owner._tail = owner._streaming && i == blocks.Count - 1;
                if (i < views.Count && views[i].Accepts(block))
                {
                    // A reused (stable) block is unchanged: skip it entirely.
                    if (force || !ReferenceEquals(views[i].Last, block))
                    {
                        views[i].Update(block, force);
                        views[i].Last = block;
                    }
                    continue;
                }
                var view = BlockView.Create(owner, block);
                view.Update(block, true);
                view.Last = block;
                if (i < views.Count)
                {
                    int index = container.IndexOf(views[i].Element);
                    views[i].Element.RemoveFromHierarchy();
                    container.Insert(Math.Max(0, index), view.Element);
                    views[i] = view;
                }
                else
                {
                    container.Add(view.Element);
                    views.Add(view);
                }
                if (animate) PlayEnter(view.Element);
            }
            if (top) owner._tail = false;
            for (int k = views.Count - 1; k >= i; k--)
            {
                views[k].Element.RemoveFromHierarchy();
                views.RemoveAt(k);
            }
            for (int k = 0; k < views.Count; k++)
            {
                views[k].Element.EnableInClassList(UssClassName + "__first", k == 0);
                views[k].Element.EnableInClassList(UssClassName + "__last", k == views.Count - 1);
            }
        }

        private static void PlayEnter(VisualElement el)
        {
            el.AddToClassList(NodeTree.RevealClassName);
            el.AddToClassList(NodeTree.EnterClassName);
            el.schedule.Execute(() => el.RemoveFromClassList(NodeTree.EnterClassName)).StartingIn(16);
        }

        internal static Label RichLabel(MarkdownView owner)
        {
            var label = new Label { enableRichText = true };
            label.RegisterCallback<PointerUpLinkTagEvent>(e => owner.RaiseLink(e.linkID));
            label.RegisterCallback<PointerOverLinkTagEvent>(_ => label.AddToClassList(UssClassName + "--link-hover"));
            label.RegisterCallback<PointerOutLinkTagEvent>(_ => label.RemoveFromClassList(UssClassName + "--link-hover"));
            return label;
        }

        // ------------------------------------------------------------------ block views

        internal abstract class BlockView
        {
            protected readonly MarkdownView Owner;

            protected BlockView(MarkdownView owner)
            {
                Owner = owner;
            }

            public VisualElement Element { get; protected set; }

            /// <summary>The block last drawn (identity check for reused stable blocks).</summary>
            public MdBlock Last;

            public abstract MdBlockKind Kind { get; }

            public virtual bool Accepts(MdBlock block) => block.Kind == Kind;

            public abstract void Update(MdBlock block, bool force);

            public static BlockView Create(MarkdownView owner, MdBlock block)
            {
                switch (block.Kind)
                {
                    case MdBlockKind.Heading:
                    case MdBlockKind.Paragraph: return new TextView(owner, block.Kind);
                    case MdBlockKind.Code: return new CodeBlockView(owner);
                    case MdBlockKind.List: return new ListView(owner);
                    case MdBlockKind.Quote: return new QuoteView(owner);
                    case MdBlockKind.Table: return new TableView(owner);
                    case MdBlockKind.Image: return new ImageView(owner);
                    default: return new RuleView(owner);
                }
            }
        }

        private sealed class TextView : BlockView
        {
            private readonly Label _label;
            private readonly MdBlockKind _kind;
            private string _text;
            private int _level;

            public TextView(MarkdownView owner, MdBlockKind kind) : base(owner)
            {
                _kind = kind;
                _label = RichLabel(owner);
                _label.AddToClassList(kind == MdBlockKind.Heading ? HeadingUssClassName : ParagraphUssClassName);
                Element = _label;
            }

            public override MdBlockKind Kind => _kind;

            public override void Update(MdBlock block, bool force)
            {
                if (_kind == MdBlockKind.Heading && block.Level != _level)
                {
                    if (_level > 0) _label.RemoveFromClassList(HeadingUssClassName + _level);
                    _level = Mathf.Clamp(block.Level, 1, 6);
                    _label.AddToClassList(HeadingUssClassName + _level);
                }
                if (!force && _text == block.Text) return;
                _text = block.Text;
                _label.text = MarkdownInline.ToRichText(_text, Owner._palette, Owner._tail);
            }
        }

        private sealed class CodeBlockView : BlockView
        {
            private readonly CodeView _code = new CodeView();

            public CodeBlockView(MarkdownView owner) : base(owner)
            {
                _code.AddToClassList(CodeUssClassName);
                Element = _code;
            }

            public override MdBlockKind Kind => MdBlockKind.Code;

            public override void Update(MdBlock block, bool force)
            {
                _code.Language = block.Language;
                _code.Code = block.Text;
            }
        }

        /// <summary>A paragraph that is only an image: loaded through <see cref="ImageLoader"/>, sized to its aspect.</summary>
        private sealed class ImageView : BlockView
        {
            private const float MaxHeight = 420f;
            private readonly Image _image;
            private readonly Label _alt;
            private string _url;

            public ImageView(MarkdownView owner) : base(owner)
            {
                Element = new VisualElement();
                Element.AddToClassList(ImageUssClassName);
                _alt = new Label();
                _alt.AddToClassList(ImageUssClassName + "-alt");
                _image = new Image { scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
                _image.AddToClassList(ImageUssClassName + "-element");
                Element.Add(_alt);
                Element.Add(_image);
                Element.RegisterCallback<GeometryChangedEvent>(_ => Resize());
            }

            public override MdBlockKind Kind => MdBlockKind.Image;

            public override void Update(MdBlock block, bool force)
            {
                _alt.text = block.Text ?? "";
                Element.tooltip = block.Text ?? "";
                var url = block.Url;
                if (url == _url) return;
                _url = url;
                ImageLoader.Shared.Release(_image);
                if (!ImageLoader.IsAllowedUrl(url, ImageLoader.Shared.AllowInsecureHttp))
                {
                    _image.AddToClassList(ImageLoader.ErrorClassName);
                    return;
                }
                _image.AddToClassList(ImageLoader.LoadingClassName);
                ImageLoader.Shared.Load(url, tex =>
                {
                    if (_url != url) return;
                    _image.image = tex;
                    _image.RemoveFromClassList(ImageLoader.LoadingClassName);
                    _image.AddToClassList(ImageLoader.LoadedClassName);
                    Resize();
                }, _ =>
                {
                    if (_url != url) return;
                    _image.RemoveFromClassList(ImageLoader.LoadingClassName);
                    _image.AddToClassList(ImageLoader.ErrorClassName);
                });
            }

            private void Resize()
            {
                var tex = _image.image;
                float w = Element.resolvedStyle.width;
                if (tex == null || tex.width <= 0 || float.IsNaN(w) || w <= 0) return;
                float h = Mathf.Min(MaxHeight, Mathf.Round(w * tex.height / tex.width));
                if (Mathf.Abs(Element.resolvedStyle.height - h) > 0.5f) Element.style.height = h;
            }
        }

        private sealed class RuleView : BlockView
        {
            public RuleView(MarkdownView owner) : base(owner)
            {
                Element = new VisualElement();
                Element.AddToClassList(RuleUssClassName);
            }

            public override MdBlockKind Kind => MdBlockKind.Rule;

            public override void Update(MdBlock block, bool force) { }
        }

        private sealed class QuoteView : BlockView
        {
            private readonly List<BlockView> _children = new List<BlockView>();

            public QuoteView(MarkdownView owner) : base(owner)
            {
                Element = new VisualElement();
                Element.AddToClassList(QuoteUssClassName);
            }

            public override MdBlockKind Kind => MdBlockKind.Quote;

            public override void Update(MdBlock block, bool force)
            {
                var inner = block.Items != null && block.Items.Count > 0 ? block.Items[0] : new List<MdBlock>();
                Reconcile(Owner, Element, _children, inner, force, false);
            }
        }

        private sealed class ListView : BlockView
        {
            private readonly List<Row> _rows = new List<Row>();
            private bool _ordered;

            public ListView(MarkdownView owner) : base(owner)
            {
                Element = new VisualElement();
                Element.AddToClassList(ListUssClassName);
            }

            public override MdBlockKind Kind => MdBlockKind.List;

            public override void Update(MdBlock block, bool force)
            {
                _ordered = block.Ordered;
                Element.EnableInClassList(ListUssClassName + "--ordered", _ordered);
                var items = block.Items ?? new List<List<MdBlock>>();
                for (int i = 0; i < items.Count; i++)
                {
                    if (i >= _rows.Count)
                    {
                        var row = new Row(Owner);
                        _rows.Add(row);
                        Element.Add(row.Element);
                    }
                    _rows[i].Marker.text = _ordered
                        ? (block.Start + i).ToString(CultureInfo.InvariantCulture) + "."
                        : "•";
                    Reconcile(Owner, _rows[i].Body, _rows[i].Children, items[i], force, false);
                }
                for (int k = _rows.Count - 1; k >= items.Count; k--)
                {
                    _rows[k].Element.RemoveFromHierarchy();
                    _rows.RemoveAt(k);
                }
            }

            private sealed class Row
            {
                public readonly VisualElement Element = new VisualElement();
                public readonly Label Marker = new Label();
                public readonly VisualElement Body = new VisualElement();
                public readonly List<BlockView> Children = new List<BlockView>();

                public Row(MarkdownView owner)
                {
                    Element.AddToClassList(ListItemUssClassName);
                    Marker.AddToClassList(MarkerUssClassName);
                    Body.AddToClassList(ItemBodyUssClassName);
                    Element.Add(Marker);
                    Element.Add(Body);
                }
            }
        }

        private sealed class TableView : BlockView
        {
            private readonly List<RowView> _rows = new List<RowView>();

            public TableView(MarkdownView owner) : base(owner)
            {
                Element = new VisualElement();
                Element.AddToClassList(TableUssClassName);
            }

            public override MdBlockKind Kind => MdBlockKind.Table;

            public override void Update(MdBlock block, bool force)
            {
                int columns = block.Header?.Count ?? 0;
                int total = 1 + (block.Rows?.Count ?? 0);
                for (int r = 0; r < total; r++)
                {
                    if (r >= _rows.Count)
                    {
                        var row = new RowView();
                        row.Element.AddToClassList(RowUssClassName);
                        row.Element.EnableInClassList(HeaderRowUssClassName, r == 0);
                        _rows.Add(row);
                        Element.Add(row.Element);
                    }
                    var cells = r == 0 ? block.Header : block.Rows[r - 1];
                    var rowView = _rows[r];
                    rowView.Element.EnableInClassList(RowUssClassName + "--even", r > 0 && r % 2 == 0);
                    rowView.Element.EnableInClassList(RowUssClassName + "--last", r == total - 1);
                    for (int c = 0; c < columns; c++)
                    {
                        if (c >= rowView.Cells.Count)
                        {
                            var cell = RichLabel(Owner);
                            cell.AddToClassList(CellUssClassName);
                            rowView.Cells.Add(cell);
                            rowView.Texts.Add(null);
                            rowView.Element.Add(cell);
                        }
                        var text = cells != null && c < cells.Count ? cells[c] : "";
                        var align = block.Align != null && c < block.Align.Count ? block.Align[c] : MdAlign.Left;
                        var label = rowView.Cells[c];
                        label.style.unityTextAlign = align == MdAlign.Right ? TextAnchor.UpperRight
                            : align == MdAlign.Center ? TextAnchor.UpperCenter : TextAnchor.UpperLeft;
                        if (force || rowView.Texts[c] != text)
                        {
                            rowView.Texts[c] = text;
                            label.text = MarkdownInline.ToRichText(text, Owner._palette, Owner._tail);
                        }
                    }
                    for (int c = rowView.Cells.Count - 1; c >= columns; c--)
                    {
                        rowView.Cells[c].RemoveFromHierarchy();
                        rowView.Cells.RemoveAt(c);
                        rowView.Texts.RemoveAt(c);
                    }
                }
                for (int k = _rows.Count - 1; k >= total; k--)
                {
                    _rows[k].Element.RemoveFromHierarchy();
                    _rows.RemoveAt(k);
                }
            }

            private sealed class RowView
            {
                public readonly VisualElement Element = new VisualElement();
                public readonly List<Label> Cells = new List<Label>();
                public readonly List<string> Texts = new List<string>();
            }
        }
    }
}
