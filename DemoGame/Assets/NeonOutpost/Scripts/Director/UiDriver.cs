using System;
using System.Linq;
using OpenUI.Components.Forms;
using UnityEngine;
using UnityEngine.UIElements;

namespace NeonOutpost
{
    /// <summary>
    /// Operates the generated UI the way a player would, through the real controls and their events
    /// (button submit, select keyboard navigation, switch and checkbox clicks, slider drags), so the
    /// scripted demo exercises the same code paths as a mouse.
    /// </summary>
    public sealed class UiDriver
    {
        private readonly VisualElement _root;

        public UiDriver(VisualElement root)
        {
            _root = root;
        }

        /// <summary>Centre of <paramref name="e"/> in panel coordinates (where the HUD pointer is drawn).</summary>
        public static Vector2 Center(VisualElement e) => e.worldBound.center;

        public Button FindButton(Func<string, bool> label) =>
            _root.Query<Button>().ToList().FirstOrDefault(b => b.text != null && label(b.text));

        public Button FindButton(params string[] words) =>
            FindButton(text => words.Any(w => text.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0));

        public static void Press(Button button)
        {
            using (var e = NavigationSubmitEvent.GetPooled())
            {
                e.target = button;
                button.SendEvent(e);
            }
        }

        public VisualElement FindSelect() => _root.Q(className: "oui-select__trigger");

        public static void OpenSelect(VisualElement trigger) => SendKey(trigger, KeyCode.Return);

        /// <summary>The open select list's option rows (the popup lives in the panel's popup layer).</summary>
        public VisualElement[] SelectOptions() =>
            _root.panel.visualTree.Query(className: "oui-select__option").ToList().ToArray();

        /// <summary>Moves the highlight to the option whose label contains <paramref name="label"/> and picks it.</summary>
        public bool ChooseOption(string label)
        {
            var rows = SelectOptions();
            int index = Array.FindIndex(rows, r => r.Q<Label>()?.text?.IndexOf(label, StringComparison.OrdinalIgnoreCase) >= 0);
            if (index < 0) return false;
            var list = rows[index].parent;
            for (int i = 0; i < index; i++) SendKey(list, KeyCode.DownArrow);
            SendKey(list, KeyCode.Return);
            return true;
        }

        public VisualElement FindOption(string label) =>
            SelectOptions().FirstOrDefault(r => r.Q<Label>()?.text?.IndexOf(label, StringComparison.OrdinalIgnoreCase) >= 0);

        public ChoiceRow FindChoice(params string[] words) =>
            _root.Query<ChoiceRow>().ToList().FirstOrDefault(r => words.Any(w => (r.LabelText ?? r.Key ?? "").IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0
                                                                              || (r.Key ?? "").IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0));

        public RangeSliderElement FindSlider() => _root.Q<RangeSliderElement>();

        public static VisualElement FindForm(VisualElement root) => root.Q(className: "oui-form") ?? root;

        private static void SendKey(VisualElement target, KeyCode key)
        {
            using (var e = KeyDownEvent.GetPooled('\0', key, EventModifiers.None))
            {
                e.target = target;
                target.SendEvent(e);
            }
        }
    }
}
