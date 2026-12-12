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
    }
}
