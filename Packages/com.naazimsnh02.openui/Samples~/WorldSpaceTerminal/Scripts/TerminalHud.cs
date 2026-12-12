using System;
using System.Collections.Generic;
using System.Globalization;
using OpenUI.Components;
using OpenUI.UIToolkit;
using UnityEngine.UIElements;

namespace OpenUI.Samples.WorldSpaceTerminal
{
    /// <summary>Screen-space overlay: caption, credits, request buttons, and a live prompt when a key is set.</summary>
    public sealed class TerminalHud : VisualElement
    {
        private readonly Label _captionTitle;
        private readonly Label _captionText;
        private readonly Label _credits;
        private readonly Label _flash;
        private readonly Dictionary<TerminalShowcase.Item, Button> _buttons = new Dictionary<TerminalShowcase.Item, Button>();
        private IVisualElementScheduledItem _flashHide;

        public event Action<int> ItemRequested;
        public event Action<string> LiveRequested;
        public event Action CameraToggled;

        public TerminalHud(IReadOnlyList<TerminalShowcase.Item> playlist, bool live)
        {
            AddToClassList("hud");
            OpenUITheme.AddStyleSheets(this);
            OpenUITheme.AddStyleSheet(this, TerminalScreen.StyleSheetResource);
            OpenUITheme.Apply(this, ThemeMode.Dark);
            pickingMode = PickingMode.Ignore;

            var top = new VisualElement();
            top.AddToClassList("hud-top");
            top.pickingMode = PickingMode.Ignore;
            var brand = new VisualElement();
            brand.AddToClassList("hud-brand");
            brand.Add(Text("OpenUI for Unity", "hud-brand__title"));
            brand.Add(Text("World-space UI Toolkit terminal  ·  generative UI inside the game", "hud-brand__subtitle"));
            top.Add(brand);
            top.Add(new VisualElement { pickingMode = PickingMode.Ignore, style = { flexGrow = 1 } });
            var credits = new VisualElement();
            credits.AddToClassList("hud-credits");
            var coin = new Label(LucideIcons.GlyphFor("coins"));
            LucideIcons.ApplyFont(coin);
            coin.AddToClassList("hud-credits__icon");
            credits.Add(coin);
            _credits = Text("0", "hud-credits__value");
            credits.Add(_credits);
            credits.Add(Text("credits", "hud-credits__label"));
            top.Add(credits);
            Add(top);

            _flash = Text("", "hud-flash");
            _flash.style.display = DisplayStyle.None;
            Add(_flash);

            var bottom = new VisualElement();
            bottom.AddToClassList("hud-bottom");
            bottom.pickingMode = PickingMode.Ignore;
            var caption = new VisualElement();
            caption.AddToClassList("hud-caption");
            _captionTitle = Text("", "hud-caption__title");
            _captionText = Text("", "hud-caption__text");
            caption.Add(_captionTitle);
            caption.Add(_captionText);
            bottom.Add(caption);
            bottom.Add(new VisualElement { pickingMode = PickingMode.Ignore, style = { flexGrow = 1 } });

            var controls = new VisualElement();
            controls.AddToClassList("hud-controls");
            var row = new VisualElement();
            row.AddToClassList("hud-row");
            for (int i = 0; i < playlist.Count; i++)
            {
                int index = i;
                var button = new Button(() => ItemRequested?.Invoke(index)) { text = playlist[i].Title };
                button.AddToClassList("hud-button");
                _buttons[playlist[i]] = button;
                row.Add(button);
            }
            var cam = new Button(() => CameraToggled?.Invoke()) { text = "Camera" };
            cam.AddToClassList("hud-button");
            cam.AddToClassList("hud-button--ghost");
            row.Add(cam);
            controls.Add(row);

            if (live)
            {
                var ask = new VisualElement();
                ask.AddToClassList("hud-ask");
                var field = new TextField { name = "ask" };
                field.AddToClassList("hud-ask__field");
                var send = new Button(() =>
                {
                    LiveRequested?.Invoke(field.value);
                    field.value = string.Empty;
                }) { text = "Ask Claude" };
                send.AddToClassList("hud-button");
                send.AddToClassList("hud-button--primary");
                ask.Add(field);
                ask.Add(send);
                controls.Add(ask);
            }
            else
            {
                controls.Add(Text("Offline replay of recorded claude-opus-5-5 answers · set ANTHROPIC_API_KEY to ask live", "hud-note"));
            }
            bottom.Add(controls);
            Add(bottom);
        }

        public string CaptionTitle => _captionTitle.text;
        public string CaptionText => _captionText.text;

        public void SetCaption(string title, string text)
        {
            _captionTitle.text = title ?? string.Empty;
            _captionText.text = text ?? string.Empty;
        }

        public void SetActive(TerminalShowcase.Item item)
        {
            foreach (var kv in _buttons) kv.Value.EnableInClassList("hud-button--active", kv.Key == item);
        }

        public void SetCredits(double credits) =>
            _credits.text = credits.ToString("N0", CultureInfo.InvariantCulture);

        public void Flash(string text)
        {
            _flash.text = text;
            _flash.style.display = DisplayStyle.Flex;
            _flashHide?.Pause();
            _flashHide = schedule.Execute(() => _flash.style.display = DisplayStyle.None).StartingIn(2600);
        }

        private static Label Text(string text, string className)
        {
            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.AddToClassList(className);
            return label;
        }
    }
}
