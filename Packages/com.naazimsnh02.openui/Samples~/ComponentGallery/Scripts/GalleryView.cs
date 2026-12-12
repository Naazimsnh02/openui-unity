using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using OpenUI.Components;
using OpenUI.Lang;
using OpenUI.Net;
using OpenUI.UIToolkit;
using UnityEngine.UIElements;

namespace OpenUI.Samples.ComponentGallery
{
    /// <summary>
    /// Browses all 82 standard components: groups on the left, the selected program rendered by an
    /// <see cref="OpenUIView"/> on the right, its OpenUI Lang source beside it, a streaming replay and
    /// a theme switch. Actions raised by the rendered UI show in a toast.
    /// </summary>
    public sealed class GalleryView : VisualElement
    {
        public const string StyleSheetResource = "OpenUISamples/ComponentGallery/ComponentGallery";

        private readonly List<GalleryEntry> _entries;
        private readonly Dictionary<GalleryEntry, Button> _navItems = new Dictionary<GalleryEntry, Button>();
        private readonly Dictionary<string, VisualElement> _navGroups = new Dictionary<string, VisualElement>();
        private readonly ScrollView _nav;
        private readonly Label _title;
        private readonly Label _group;
        private readonly Label _description;
        private readonly Label _themeText;
        private readonly Label _themeIcon;
        private readonly Button _sourceButton;
        private readonly Button _replayButton;
        private readonly ScrollView _canvas;
        private readonly VisualElement _sourcePane;
        private readonly Label _sourceText;
        private readonly Label _sourceMeta;
        private readonly Label _toast;
        private IVisualElementScheduledItem _toastHide;
        private CancellationTokenSource _replay;
        private ThemeMode _theme = ThemeMode.Dark;

        public GalleryView(List<GalleryEntry> entries = null)
        {
            _entries = entries ?? GalleryCatalog.Load();
            AddToClassList("gallery");
            OpenUITheme.AddStyleSheets(this);
            OpenUITheme.AddStyleSheet(this, StyleSheetResource);
            OpenUITheme.Apply(this, _theme);
            style.flexGrow = 1;

            // Sidebar
            var sidebar = new VisualElement();
            sidebar.AddToClassList("gallery-sidebar");
            Add(sidebar);
            var brand = new VisualElement();
            brand.AddToClassList("gallery-brand");
            brand.Add(Text("OpenUI for Unity", "gallery-brand__title"));
            int components = _entries.FindAll(e => e.Group != GalleryCatalog.ShowcaseGroup).Count;
            brand.Add(Text(components + " standard components · native UI Toolkit", "gallery-brand__subtitle"));
            sidebar.Add(brand);
            var search = new TextField { name = "search" };
            search.AddToClassList("gallery-search");
            search.RegisterValueChangedCallback(e => Filter(e.newValue));
            var searchHint = Text("Filter components", "gallery-search__placeholder");
            searchHint.pickingMode = PickingMode.Ignore;
            search.RegisterValueChangedCallback(e => searchHint.style.display = string.IsNullOrEmpty(e.newValue) ? DisplayStyle.Flex : DisplayStyle.None);
            var searchWrap = new VisualElement();
            searchWrap.AddToClassList("gallery-search-wrap");
            searchWrap.Add(search);
            searchWrap.Add(searchHint);
            sidebar.Add(searchWrap);
            _nav = new ScrollView { name = "nav" };
            _nav.AddToClassList("gallery-nav");
            sidebar.Add(_nav);
            BuildNav();

            // Main
            var main = new VisualElement();
            main.AddToClassList("gallery-main");
            Add(main);
            var header = new VisualElement();
            header.AddToClassList("gallery-header");
            main.Add(header);
            var titles = new VisualElement();
            titles.AddToClassList("gallery-header__titles");
            _group = Text("", "gallery-header__group");
            _title = Text("", "gallery-header__title");
            _description = Text("", "gallery-header__description");
            titles.Add(_group);
            titles.Add(_title);
            titles.Add(_description);
            header.Add(titles);

            _replayButton = ToolButton("play", "Replay streaming", () => _ = ReplaySelected());
            _replayButton.name = "replay";
            _replayButton.AddToClassList("gallery-tool--primary");
            header.Add(_replayButton);
            _sourceButton = ToolButton("code", "Hide source", () => ShowSource(_sourcePane.style.display == DisplayStyle.None));
            header.Add(_sourceButton);
            var themeButton = ToolButton("sun", "Light", ToggleTheme);
            themeButton.name = "theme";
            _themeIcon = (Label)themeButton[0];
            _themeText = (Label)themeButton[1];
            header.Add(themeButton);

            var body = new VisualElement();
            body.AddToClassList("gallery-body");
            main.Add(body);
            _canvas = new ScrollView { name = "canvas" };
            _canvas.AddToClassList("gallery-canvas");
            body.Add(_canvas);
            View = new OpenUIView { name = "preview", ThemeMode = _theme, AnimateEntries = true };
            View.Library = StandardLibrary.Create();
            View.Components = StandardLibrary.CreateRegistry();
            View.AddToClassList("gallery-preview");
            View.ActionTriggered += OnAction;
            _canvas.Add(View);

            _sourcePane = new VisualElement { name = "source" };
            _sourcePane.AddToClassList("gallery-source");
            var sourceHeader = new VisualElement();
            sourceHeader.AddToClassList("gallery-source__header");
            sourceHeader.Add(Text("OpenUI Lang", "gallery-source__title"));
            _sourceMeta = Text("", "gallery-source__meta");
            sourceHeader.Add(_sourceMeta);
            _sourcePane.Add(sourceHeader);
            var sourceScroll = new ScrollView();
            sourceScroll.AddToClassList("gallery-source__scroll");
            _sourceText = Text("", "gallery-source__text");
            sourceScroll.Add(_sourceText);
            _sourcePane.Add(sourceScroll);
            body.Add(_sourcePane);

            _toast = Text("", "gallery-toast");
            _toast.style.display = DisplayStyle.None;
            _toast.pickingMode = PickingMode.Ignore;
            main.Add(_toast);

            if (_entries.Count > 0) Select(_entries[0]);
        }

        public OpenUIView View { get; }
        public GalleryEntry Selected { get; private set; }
        public IReadOnlyList<GalleryEntry> Entries => _entries;

        public ThemeMode Theme
        {
            get => _theme;
            set
            {
                _theme = value;
                OpenUITheme.Apply(this, value);
                View.ThemeMode = value;
                _themeIcon.text = LucideIcons.GlyphFor(value == ThemeMode.Dark ? "sun" : "moon");
                _themeText.text = value == ThemeMode.Dark ? "Light" : "Dark";
            }
        }

        public void ToggleTheme() => Theme = _theme == ThemeMode.Dark ? ThemeMode.Light : ThemeMode.Dark;

        public void Select(GalleryEntry entry)
        {
            if (entry == null) return;
            CancelReplay();
            if (Selected != null && _navItems.TryGetValue(Selected, out var old)) old.RemoveFromClassList("gallery-nav__item--selected");
            Selected = entry;
            if (_navItems.TryGetValue(entry, out var item)) item.AddToClassList("gallery-nav__item--selected");
            _group.text = GalleryCatalog.TitleOf(entry.Group).ToUpperInvariant();
            _title.text = entry.Name;
            _description.text = entry.Description;
            SetSource(entry.Source, entry.Source.Length, false);
            View.ClearAnswer();
            View.SetResponse(entry.Source, false);
            _canvas.scrollOffset = UnityEngine.Vector2.zero;
        }

        /// <summary>Streams the selected program in small chunks, like a model answer.</summary>
        public async Task ReplaySelected(float speed = 1f)
        {
            if (Selected == null) return;
            CancelReplay();
            var cts = new CancellationTokenSource();
            _replay = cts;
            var source = Selected.Source;
            var stream = new ReplayStream(source, charsPerChunk: 9, delayMs: 24) { Speed = speed };
            var received = new StringBuilder();
            var tap = new TapSource(stream, chunk =>
            {
                received.Append(chunk);
                SetSource(received.ToString(), source.Length, true);
            });
            _replayButton.SetEnabled(false);
            try
            {
                await View.Play(tap, cts.Token);
            }
            finally
            {
                if (_replay == cts) _replay = null;
                cts.Dispose();
                _replayButton.SetEnabled(true);
                if (Selected != null && Selected.Source == source) SetSource(source, source.Length, false);
            }
        }

        public void ShowSource(bool show)
        {
            _sourcePane.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            ((Label)_sourceButton[1]).text = show ? "Hide source" : "Show source";
        }

        private void CancelReplay()
        {
            _replay?.Cancel();
            _replay = null;
        }

        private void SetSource(string text, int total, bool streaming)
        {
            _sourceText.text = streaming ? text + "|" : text;
            _sourceMeta.text = streaming
                ? "streaming  " + text.Length + " / " + total + " chars"
                : total + " chars · " + CountStatements(text) + " statements";
            _sourceMeta.EnableInClassList("gallery-source__meta--live", streaming);
        }

        private static int CountStatements(string text)
        {
            int n = 0;
            foreach (var line in text.Split('\n'))
            {
                var t = line.TrimStart();
                if (t.Length > 0 && !t.StartsWith("//", StringComparison.Ordinal) && t.IndexOf('=') > 0 && !char.IsWhiteSpace(line.Length > 0 ? line[0] : ' ')) n++;
            }
            return n;
        }

        private void BuildNav()
        {
            string current = null;
            VisualElement groupBox = null;
            foreach (var entry in _entries)
            {
                if (entry.Group != current)
                {
                    current = entry.Group;
                    groupBox = new VisualElement();
                    groupBox.AddToClassList("gallery-nav__group");
                    groupBox.Add(Text(GalleryCatalog.TitleOf(current), "gallery-nav__group-title"));
                    _navGroups[current] = groupBox;
                    _nav.Add(groupBox);
                }
                var e = entry;
                var item = new Button(() => Select(e)) { text = entry.Name, name = "nav-" + entry.Name };
                item.AddToClassList("gallery-nav__item");
                if (entry.Group == GalleryCatalog.ShowcaseGroup) item.AddToClassList("gallery-nav__item--showcase");
                _navItems[entry] = item;
                groupBox.Add(item);
            }
        }

        private void Filter(string query)
        {
            query = (query ?? string.Empty).Trim();
            var visibleGroups = new HashSet<string>();
            foreach (var kv in _navItems)
            {
                bool show = query.Length == 0 || kv.Key.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
                kv.Value.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
                if (show) visibleGroups.Add(kv.Key.Group);
            }
            foreach (var kv in _navGroups)
                kv.Value.style.display = visibleGroups.Contains(kv.Key) ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void OnAction(ActionEvent e)
        {
            var text = e.Type == BuiltinActionType.ContinueConversation
                ? "continue_conversation  →  “" + e.HumanFriendlyMessage + "”"
                : e.Type == BuiltinActionType.OpenUrl ? "open_url  →  " + (e.Params?["url"] as string) : e.Type;
            if (e.FormState != null && e.FormState.Count > 0) text += "  ·  with form state";
            _toast.text = "Action event: " + text;
            _toast.style.display = DisplayStyle.Flex;
            _toastHide?.Pause();
            _toastHide = _toast.schedule.Execute(() => _toast.style.display = DisplayStyle.None).StartingIn(3500);
        }

        private static Button ToolButton(string icon, string text, Action onClick)
        {
            var button = new Button(onClick);
            button.AddToClassList("gallery-tool");
            var glyph = new Label(LucideIcons.GlyphFor(icon));
            LucideIcons.ApplyFont(glyph);
            glyph.AddToClassList("gallery-tool__icon");
            button.Add(glyph);
            button.Add(new Label(text));
            return button;
        }

        private static Label Text(string text, string className)
        {
            var label = new Label(text);
            label.AddToClassList(className);
            return label;
        }

        /// <summary>Passes chunks through and reports each one.</summary>
        private sealed class TapSource : IChunkSource
        {
            private readonly IChunkSource _inner;
            private readonly Action<string> _onChunk;

            public TapSource(IChunkSource inner, Action<string> onChunk)
            {
                _inner = inner;
                _onChunk = onChunk;
            }

            public async Task<string> NextAsync(CancellationToken ct)
            {
                var chunk = await _inner.NextAsync(ct);
                if (chunk != null) _onChunk(chunk);
                return chunk;
            }
        }
    }
}
