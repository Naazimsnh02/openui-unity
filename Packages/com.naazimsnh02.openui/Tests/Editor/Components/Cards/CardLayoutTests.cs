using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace OpenUI.UIToolkit.Tests.Components
{
    /// <summary>Card layouts that need a real panel (an editor window) to lay out.</summary>
    public class CardLayoutTests
    {
        private EditorWindow _window;

        [TearDown]
        public void TearDown()
        {
            if (_window != null) _window.Close();
            _window = null;
        }

        // Regression: in a narrow column the long left-hand label and the right-hand value shrank together,
        // so the value (the point of the card) was cut to "4.2 ..." while the label still had room to wrap.
        [UnityTest]
        public IEnumerator SnippetCardValueIsNotTruncatedByALongLabel()
        {
            _window = ScriptableObject.CreateInstance<EditorWindow>();
            _window.position = new Rect(80, 80, 280, 400);
            _window.Show();
            var view = Programs.View();
            _window.rootVisualElement.Add(view);
            Programs.Batch(view,
                "root = SnippetCardBlock([a])\n" +
                "a = SnippetCardItem(\"a\", IconText(Icon(\"thermometer\", \"weather\"), \"info\", \"m\", \"Surface temperature\", \"Falls sharply after midnight\"), BoldText(\"number\", \"-142 °C\"))");
            Assert.That(view.Errors, Is.Empty);

            for (int i = 0; i < 4; i++)
            {
                _window.Repaint();
                yield return null;
            }

            var value = view.Query<Label>().Where(l => l.text == "-142 °C").First();
            Assert.That(value, Is.Not.Null);
            if (float.IsNaN(value.layout.width) || value.layout.width <= 0f)
                Assert.Ignore("The editor did not lay out the window in this mode.");

            var needed = value.MeasureTextSize(value.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined).x;
            Assert.That(value.layout.width, Is.GreaterThanOrEqualTo(needed - 0.5f), "the value was ellipsized");
            var card = view.Q(className: "oui-snippet-card");
            Assert.That(value.worldBound.xMax, Is.LessThanOrEqualTo(card.worldBound.xMax + 0.5f), "the value overflowed the card");
        }

        // Regression: two snippet cards per row in a narrow panel broke the label "No transponder" inside the word
        // ("transpond" / "er"). react-ui never breaks a word there: its value comes first and the label is one
        // ellipsized line. Here the label wraps at word boundaries when its longest word fits beside the value, and
        // otherwise falls back to react-ui's single ellipsized line. The value stays whole (up to 60% of the card).
        [UnityTest]
        public IEnumerator SnippetCardLabelNeverBreaksInsideAWord([Values(500, 560, 760)] int width)
        {
            _window = ScriptableObject.CreateInstance<EditorWindow>();
            _window.position = new Rect(80, 80, width, 500);
            _window.Show();
            var view = Programs.View();
            _window.rootVisualElement.Add(view);
            Programs.Batch(view,
                "root = SnippetCardBlock([a, b, c, d])\n" +
                "a = SnippetCardItem(\"a\", IconText(Icon(\"radar\", \"security\"), \"danger\", \"m\", \"Range\", \"Closing fast\"), BoldText(\"number\", \"4.2 km\"))\n" +
                "b = SnippetCardItem(\"b\", IconText(Icon(\"compass\", \"navigation\"), \"warning\", \"m\", \"Bearing\", \"North ridge\"), BoldText(\"number\", \"008°\"))\n" +
                "c = SnippetCardItem(\"c\", IconText(Icon(\"help-circle\", \"security\"), \"warning\", \"m\", \"Contact\", \"No transponder\"), BoldText(\"text\", \"UNKNOWN CONTACT\"))\n" +
                "d = SnippetCardItem(\"d\", IconText(Icon(\"timer\", \"time\"), \"danger\", \"m\", \"Est. Arrival\", \"At current closure\"), BoldText(\"number\", \"~70 s\"))");
            Assert.That(view.Errors, Is.Empty);

            for (int i = 0; i < 6; i++)
            {
                _window.Repaint();
                yield return null;
            }

            var label = view.Query<Label>().Where(l => l.text == "No transponder").First();
            Assert.That(label, Is.Not.Null);
            if (float.IsNaN(label.layout.width) || label.layout.width <= 0f)
                Assert.Ignore("The editor did not lay out the window in this mode.");

            foreach (var card in view.Query(className: "oui-snippet-card").ToList())
            {
                var lhs = card.Q(className: "oui-snippet-card__lhs");
                foreach (var l in lhs.Query<Label>().ToList())
                {
                    if (l.resolvedStyle.whiteSpace == WhiteSpace.NoWrap) continue; // one ellipsized line, as in react-ui
                    float word = l.text.Split(' ').Max(w => l.MeasureTextSize(w, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined).x);
                    Assert.That(l.layout.width, Is.GreaterThanOrEqualTo(word - 0.5f), $"'{l.text}' wraps inside a word at {width}px");
                }
                var rhs = card.Q(className: "oui-snippet-card__rhs");
                Assert.That(rhs.worldBound.xMax, Is.LessThanOrEqualTo(card.worldBound.xMax + 0.5f), $"the value overflowed the card at {width}px");

                // The value comes first: whole unless it alone is wider than 60% of the card.
                var value = rhs.Q<Label>();
                var needed = value.MeasureTextSize(value.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined).x;
                if (needed + 2f < card.contentRect.width * 0.6f)
                    Assert.That(value.layout.width, Is.GreaterThanOrEqualTo(needed - 0.5f), $"'{value.text}' was ellipsized at {width}px");
            }
        }
    }
}
