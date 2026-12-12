using System.Globalization;
using OpenUI.Components;
using OpenUI.Lang;
using OpenUI.UIToolkit;
using UnityEngine.UIElements;

namespace OpenUI.Samples.CustomComponent
{
    /// <summary>
    /// A custom component in about 60 lines. The attributes are the whole contract: the model
    /// sees <c>Rating(label: string, value?: number, max?: number, onRate?: ActionExpression)</c>
    /// in its system prompt, the parser validates against the same schema, and this class draws it.
    /// </summary>
    [OpenUIComponent("Rating", "Star rating. Clicking a star selects it and runs onRate (or sends the rating to the assistant).")]
    public sealed class Rating : TypedComponent<Rating.Args>
    {
        public sealed class Args
        {
            [Prop(0, Required = true, Description = "What is being rated")] public string label;
            [Prop(1, Description = "Current rating")] public double? value;
            [Prop(2, Description = "Number of stars, default 5")] public int? max;
            [Prop(3)] public ActionPlan onRate;
        }

        private Label _label;
        private VisualElement _stars;
        private Label _score;
        private Args _args = new Args();
        private int _selected;
        private RenderContext _ctx;

        protected override VisualElement Create(RenderContext ctx)
        {
            var root = new VisualElement();
            root.AddToClassList("rating");
            _label = new Label();
            _label.AddToClassList("rating__label");
            _stars = new VisualElement();
            _stars.AddToClassList("rating__stars");
            _score = new Label();
            _score.AddToClassList("rating__score");
            root.Add(_label);
            root.Add(_stars);
            root.Add(_score);
            return root;
        }

        protected override void Update(Args a, RenderContext ctx)
        {
            _ctx = ctx;
            _args = a;
            _label.text = a.label ?? string.Empty;
            int max = System.Math.Max(1, System.Math.Min(10, a.max ?? 5));
            _selected = (int)System.Math.Round(a.value ?? 0);
            // Update in place: add or remove stars only when max changes, never rebuild.
            while (_stars.childCount < max)
            {
                int index = _stars.childCount + 1;
                var star = new Button(() => Rate(index)) { text = LucideIcons.GlyphFor("star") };
                LucideIcons.ApplyFont(star);
                star.AddToClassList("rating__star");
                _stars.Add(star);
            }
            while (_stars.childCount > max) _stars.RemoveAt(_stars.childCount - 1);
            Paint();
        }

        private void Rate(int stars)
        {
            _selected = stars;
            Paint();
            int max = _stars.childCount;
            var message = (_args.label ?? "Rating") + ": " + stars + " of " + max + " stars";
            _ctx?.Trigger(message, _args.onRate);
        }

        private void Paint()
        {
            for (int i = 0; i < _stars.childCount; i++)
                _stars[i].EnableInClassList("rating__star--on", i < _selected);
            _score.text = _selected > 0
                ? _selected.ToString(CultureInfo.InvariantCulture) + " / " + _stars.childCount
                : "not rated";
        }
    }
}
