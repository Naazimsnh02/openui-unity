using System;
using System.Collections.Generic;
using OpenUI.Components;
using OpenUI.UIToolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenUI.Samples.ChatDemo
{
    /// <summary>
    /// The chat window: header (provider status, theme, new chat), the message list, and the composer.
    /// Pure UI Toolkit, built in code and styled by ChatDemo.uss with the OpenUI theme tokens.
    /// Logic lives in <see cref="ChatController"/>.
    /// </summary>
    public sealed class ChatDemoView : VisualElement
    {
        public const string StyleSheetResource = "OpenUISamples/ChatDemo/ChatDemo";

        private readonly Button _providerPill;
        private readonly Label _providerLabel;
        private readonly Label _providerDetail;
        private readonly Button _themeButton;
        private readonly Label _themeIcon;
        private readonly Label _themeText;
        private readonly ScrollView _scroll;
        private readonly VisualElement _column;
        private readonly VisualElement _empty;
        private readonly VisualElement _suggestionGrid;
        private readonly VisualElement _offlineNote;
        private readonly Label _offlineNoteText;
        private readonly VisualElement _chips;
        private readonly TextField _input;
        private readonly Label _placeholder;
        private readonly Button _send;
        private readonly List<AssistantMessageView> _answers = new List<AssistantMessageView>();
        private bool _busy;
        private bool _followBottom = true;
        private ThemeMode _theme = ThemeMode.Dark;

        public event Action<string> SendRequested;
        public event Action StopRequested;
        public event Action ThemeToggleRequested;
        public event Action NewChatRequested;
        public event Action ProviderClicked;

        public ChatDemoView()
        {
            AddToClassList("chat-app");
            OpenUITheme.AddStyleSheets(this);
            OpenUITheme.AddStyleSheet(this, StyleSheetResource);
            OpenUITheme.Apply(this, _theme);
            style.flexGrow = 1;

            // Header
            var header = new VisualElement();
            header.AddToClassList("chat-header");
            Add(header);
            var logo = Icon("sparkles", "chat-logo");
            header.Add(logo);
            var brand = new VisualElement();
            brand.Add(Text("OpenUI for Unity", "chat-brand-title"));
            brand.Add(Text("Generative UI, rendered natively with UI Toolkit while it streams", "chat-brand-subtitle"));
            header.Add(brand);
            header.Add(new VisualElement().WithClass("chat-spacer"));

            _providerPill = new Button(() => ProviderClicked?.Invoke()) { name = "provider" };
            _providerPill.AddToClassList("chat-pill");
            _providerPill.Add(new VisualElement().WithClass("chat-pill__dot"));
            _providerLabel = Text("Offline replay", "chat-pill__label");
            _providerDetail = Text("", "chat-pill__detail");
            _providerPill.Add(_providerLabel);
            _providerPill.Add(_providerDetail);
            header.Add(_providerPill);

            _themeButton = new Button(() => ThemeToggleRequested?.Invoke()) { name = "theme" };
            _themeButton.AddToClassList("chat-button");
            _themeIcon = Icon("sun", "chat-button__icon");
            _themeText = Text("Light", null);
            _themeButton.Add(_themeIcon);
            _themeButton.Add(_themeText);
            header.Add(_themeButton);

            var newChat = new Button(() => NewChatRequested?.Invoke()) { name = "new-chat" };
            newChat.AddToClassList("chat-button");
            newChat.Add(Icon("square-pen", "chat-button__icon"));
            newChat.Add(Text("New chat", null));
            header.Add(newChat);

            // Messages
            _scroll = new ScrollView(ScrollViewMode.Vertical) { name = "messages" };
            _scroll.AddToClassList("chat-scroll");
            _scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            Add(_scroll);
            _column = new VisualElement { name = "column" };
            _column.AddToClassList("chat-column");
            _scroll.Add(_column);
            _scroll.verticalScroller.valueChanged += _ =>
            {
                var s = _scroll.verticalScroller;
                _followBottom = s.highValue - s.value < 40f;
            };
            _scroll.contentContainer.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                if (_busy && _followBottom) ScrollToBottom();
            });

            _empty = new VisualElement { name = "empty" };
            _empty.AddToClassList("chat-empty");
            _empty.Add(Text("Claude answers with UI, not text", "chat-empty__badge"));
            _empty.Add(Text("What should I build?", "chat-empty__title"));
            _empty.Add(Text("Every answer is an OpenUI Lang program, drawn as native Unity UI Toolkit elements while the tokens arrive. Charts, tables and forms are live: buttons and form submits continue the conversation.", "chat-empty__subtitle"));
            _suggestionGrid = new VisualElement();
            _suggestionGrid.AddToClassList("chat-suggestions");
            _empty.Add(_suggestionGrid);
            _offlineNote = new VisualElement();
            _offlineNote.AddToClassList("chat-offline-note");
            _offlineNote.Add(Icon("wifi-off", "chat-offline-note__icon"));
            _offlineNoteText = Text("", "chat-offline-note__text");
            _offlineNote.Add(_offlineNoteText);
            _empty.Add(_offlineNote);
            _column.Add(_empty);

            // Composer
            var composerWrap = new VisualElement();
            composerWrap.AddToClassList("chat-composer-wrap");
            Add(composerWrap);
            var composerColumn = new VisualElement();
            composerColumn.AddToClassList("chat-column");
            composerWrap.Add(composerColumn);
            _chips = new VisualElement();
            _chips.AddToClassList("chat-chips");
            composerColumn.Add(_chips);
            var composer = new VisualElement();
            composer.AddToClassList("chat-composer");
            composerColumn.Add(composer);
            _input = new TextField { name = "input" };
            _input.AddToClassList("chat-input");
            _input.RegisterCallback<KeyDownEvent>(OnInputKey, TrickleDown.TrickleDown);
            _input.RegisterCallback<FocusInEvent>(_ => composer.AddToClassList("chat-composer--focus"));
            _input.RegisterCallback<FocusOutEvent>(_ => composer.RemoveFromClassList("chat-composer--focus"));
            _input.RegisterValueChangedCallback(e => _placeholder.style.display = string.IsNullOrEmpty(e.newValue) ? DisplayStyle.Flex : DisplayStyle.None);
            composer.Add(_input);
            _placeholder = Text("Ask for a dashboard, a form, a comparison, a plan…", "chat-placeholder");
            _placeholder.pickingMode = PickingMode.Ignore;
            composer.Add(_placeholder);
            _send = new Button(OnSendClicked) { name = "send", text = "Send" };
            _send.AddToClassList("chat-send");
            composer.Add(_send);
            composerColumn.Add(Text("Enter to send  ·  click the status pill to switch live / offline  ·  every answer is native UI Toolkit", "chat-hint"));
        }

        public string InputText
        {
            get => _input.value;
            set => _input.value = value ?? string.Empty;
        }

        public IReadOnlyList<AssistantMessageView> Answers => _answers;

        public ThemeMode Theme
        {
            get => _theme;
            set
            {
                _theme = value;
                OpenUITheme.Apply(this, value);
                LucideIcons.ApplyFont(_themeIcon);
                _themeIcon.text = LucideIcons.GlyphFor(value == ThemeMode.Dark ? "sun" : "moon");
                _themeText.text = value == ThemeMode.Dark ? "Light" : "Dark";
                foreach (var a in _answers) a.Answer.ThemeMode = value;
            }
        }

        public void SetProvider(IChatBackend backend, string hint = null)
        {
            _providerLabel.text = backend.Label;
            _providerDetail.text = backend.Detail;
            _providerPill.EnableInClassList("chat-pill--live", backend.IsLive);
            _providerPill.tooltip = hint ?? string.Empty;
            _offlineNote.style.display = backend.IsLive ? DisplayStyle.None : DisplayStyle.Flex;
            _offlineNoteText.text = hint ?? string.Empty;
        }

        public void SetSuggestions(IEnumerable<ChatSuggestion> suggestions)
        {
            _suggestionGrid.Clear();
            _chips.Clear();
            foreach (var s in suggestions)
            {
                var prompt = s.Prompt;
                var card = new Button(() => SendRequested?.Invoke(prompt)) { name = "suggestion-" + s.Slug };
                card.AddToClassList("chat-suggestion");
                card.Add(Icon(s.Icon, "chat-suggestion__icon"));
                var text = new VisualElement();
                text.AddToClassList("chat-suggestion__text");
                text.Add(Text(s.Title, "chat-suggestion__title"));
                text.Add(Text(s.Prompt, "chat-suggestion__prompt"));
                card.Add(text);
                _suggestionGrid.Add(card);

                var chip = new Button(() => SendRequested?.Invoke(prompt)) { text = s.Title, name = "chip-" + s.Slug };
                chip.AddToClassList("chat-chip");
                _chips.Add(chip);
            }
            UpdateEmptyState();
        }

        public void SetBusy(bool busy)
        {
            _busy = busy;
            _send.text = busy ? "Stop" : "Send";
            _send.EnableInClassList("chat-send--stop", busy);
            if (busy) _followBottom = true;
        }

        public void ClearMessages()
        {
            foreach (var a in _answers)
            {
                a.Answer.ClearAnswer();
                // Stops its tools and refresh timers and disposes its session. The view is dropped with
                // the message (and OpenUIView.Dispose leaves a view reusable anyway).
                a.Answer.Dispose();
            }
            _answers.Clear();
            for (int i = _column.childCount - 1; i >= 0; i--)
                if (_column[i] != _empty) _column.RemoveAt(i);
            UpdateEmptyState();
        }

        public VisualElement AddUserMessage(ChatTurn turn)
        {
            var row = new VisualElement();
            row.AddToClassList("chat-user");
            var bubble = new VisualElement();
            bubble.AddToClassList("chat-user__bubble");
            if (turn.FromAction) bubble.Add(Text("Clicked in the answer", "chat-user__chip"));
            bubble.Add(Text(turn.DisplayText, "chat-user__text"));
            var detail = DescribeContext(turn);
            if (detail != null) bubble.Add(Text(detail, "chat-user__detail"));
            row.Add(bubble);
            _column.Add(row);
            UpdateEmptyState();
            _followBottom = true;
            ScrollToBottom();
            return row;
        }

        /// <summary>Fade new answer elements in (on by default; captures turn it off).</summary>
        public bool AnimateAnswers { get; set; } = true;

        public AssistantMessageView AddAssistantMessage()
        {
            var message = new AssistantMessageView(_theme);
            message.Answer.AnimateEntries = AnimateAnswers;
            _answers.Add(message);
            _column.Add(message);
            UpdateEmptyState();
            return message;
        }

        public void ScrollToBottom() =>
            schedule.Execute(() => _scroll.scrollOffset = new Vector2(0, float.MaxValue));

        private void UpdateEmptyState()
        {
            bool empty = _column.childCount <= 1;
            _empty.style.display = empty ? DisplayStyle.Flex : DisplayStyle.None;
            _chips.style.display = empty ? DisplayStyle.None : DisplayStyle.Flex;
        }

        private void OnInputKey(KeyDownEvent e)
        {
            if (e.keyCode != KeyCode.Return && e.keyCode != KeyCode.KeypadEnter && e.character != '\n') return;
            if (e.shiftKey) return;
            e.StopImmediatePropagation();
            if (e.keyCode != KeyCode.None) Submit();
        }

        private void OnSendClicked()
        {
            if (_busy) StopRequested?.Invoke();
            else Submit();
        }

        private void Submit()
        {
            var text = _input.value?.Trim();
            if (string.IsNullOrEmpty(text) || _busy) return;
            _input.value = string.Empty;
            SendRequested?.Invoke(text);
        }

        private static string DescribeContext(ChatTurn turn)
        {
            if (turn.Context == null || turn.Context.Count < 2) return null;
            if (!(turn.Context[1] is OpenUI.Lang.OuiObject form) || form.Count == 0) return null;
            var names = new List<string>();
            foreach (var kv in form)
            {
                if (kv.Value is OpenUI.Lang.OuiObject fields)
                    foreach (var f in fields) names.Add(f.Key);
                else names.Add(kv.Key);
            }
            return names.Count == 0 ? null : "with form values: " + string.Join(", ", names);
        }

        internal static Label Text(string text, string className)
        {
            var label = new Label(text);
            if (className != null) label.AddToClassList(className);
            return label;
        }

        internal static Label Icon(string name, string className)
        {
            var label = new Label(LucideIcons.GlyphFor(name));
            LucideIcons.ApplyFont(label);
            if (className != null) label.AddToClassList(className);
            label.pickingMode = PickingMode.Ignore;
            return label;
        }
    }

    /// <summary>One assistant answer: an <see cref="OpenUIView"/> plus status, source and error UI.</summary>
    public sealed class AssistantMessageView : VisualElement
    {
        private readonly Label _banner;
        private readonly VisualElement _typing;
        private readonly Label _status;
        private readonly Button _sourceButton;
        private readonly VisualElement _source;
        private readonly Label _sourceText;
        private readonly VisualElement _errorSlot;
        private IVisualElementScheduledItem _typingAnimation;
        private string _sourceValue = string.Empty;

        public AssistantMessageView(ThemeMode theme)
        {
            AddToClassList("chat-assistant");
            Add(ChatDemoView.Icon("sparkles", "chat-avatar"));
            var body = new VisualElement();
            body.AddToClassList("chat-assistant__body");
            Add(body);

            _banner = ChatDemoView.Text("", "chat-banner");
            _banner.style.display = DisplayStyle.None;
            body.Add(_banner);

            _typing = new VisualElement();
            _typing.AddToClassList("chat-typing");
            for (int i = 0; i < 3; i++) _typing.Add(new VisualElement().WithClass("chat-typing__dot"));
            body.Add(_typing);

            Answer = new OpenUIView { name = "answer", ThemeMode = theme, AnimateEntries = true };
            Answer.AddToClassList("chat-answer");
            body.Add(Answer);

            _errorSlot = new VisualElement();
            body.Add(_errorSlot);

            var footer = new VisualElement();
            footer.AddToClassList("chat-footer");
            _status = ChatDemoView.Text("", "chat-status");
            footer.Add(_status);
            _sourceButton = new Button(ToggleSource) { text = "</> Source" };
            _sourceButton.AddToClassList("chat-footer__button");
            footer.Add(_sourceButton);
            body.Add(footer);

            _source = new VisualElement();
            _source.AddToClassList("chat-source");
            _source.style.display = DisplayStyle.None;
            _sourceText = ChatDemoView.Text("", "chat-source__text");
            _source.Add(_sourceText);
            body.Add(_source);

            SetWaiting(true);
        }

        public OpenUIView Answer { get; }

        public bool SourceVisible => _source.resolvedStyle.display != DisplayStyle.None && _source.style.display != DisplayStyle.None;

        public string StatusText => _status.text;

        public void SetBanner(string text)
        {
            _banner.text = text ?? string.Empty;
            _banner.style.display = string.IsNullOrEmpty(text) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        /// <summary>Animated dots until the first chunk arrives.</summary>
        public void SetWaiting(bool waiting)
        {
            _typing.style.display = waiting ? DisplayStyle.Flex : DisplayStyle.None;
            _typingAnimation?.Pause();
            if (!waiting) return;
            int tick = 0;
            _typingAnimation = schedule.Execute(() =>
            {
                for (int i = 0; i < _typing.childCount; i++)
                    _typing[i].EnableInClassList("chat-typing__dot--on", i == tick % 3);
                tick++;
            }).Every(220);
        }

        public void SetStatus(string text, string modifier = null)
        {
            _status.text = text ?? string.Empty;
            _status.EnableInClassList("chat-status--streaming", modifier == "streaming");
            _status.EnableInClassList("chat-status--warning", modifier == "warning");
            _status.EnableInClassList("chat-status--error", modifier == "error");
        }

        public void SetSource(string program)
        {
            _sourceValue = program ?? string.Empty;
            if (_source.style.display != DisplayStyle.None) _sourceText.text = _sourceValue;
        }

        public void ShowSource(bool show)
        {
            _source.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            _sourceButton.text = show ? "Hide source" : "</> Source";
            if (show) _sourceText.text = _sourceValue;
        }

        private void ToggleSource() => ShowSource(_source.style.display == DisplayStyle.None);

        public void ShowError(string title, string detail, string actionLabel = null, Action action = null)
        {
            _errorSlot.Clear();
            var box = new VisualElement();
            box.AddToClassList("chat-error");
            box.Add(ChatDemoView.Icon("circle-alert", "chat-error__icon"));
            var text = new VisualElement();
            text.AddToClassList("chat-error__text");
            text.Add(ChatDemoView.Text(title, "chat-error__title"));
            if (!string.IsNullOrEmpty(detail)) text.Add(ChatDemoView.Text(detail, "chat-error__detail"));
            if (actionLabel != null && action != null)
            {
                var button = new Button(action) { text = actionLabel };
                button.AddToClassList("chat-button");
                button.AddToClassList("chat-error__action");
                text.Add(button);
            }
            box.Add(text);
            _errorSlot.Add(box);
        }
    }

    internal static class VisualElementExtensions
    {
        public static T WithClass<T>(this T element, string className) where T : VisualElement
        {
            element.AddToClassList(className);
            return element;
        }
    }
}
