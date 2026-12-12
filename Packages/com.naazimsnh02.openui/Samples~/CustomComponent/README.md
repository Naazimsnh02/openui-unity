# Custom Component

Add your own C# components to the model's vocabulary. This sample registers a 3D `ModelViewer`
(a live camera render of a primitive) and a `Rating` (stars that raise an action), then streams an
answer that uses them next to standard components.

```csharp
[OpenUIComponent("Rating", "Star rating. Clicking a star selects it and runs onRate.")]
public sealed class Rating : TypedComponent<Rating.Args>
{
    public sealed class Args
    {
        [Prop(0, Required = true)] public string label;
        [Prop(1)] public double? value;
        [Prop(2)] public int? max;
        [Prop(3)] public ActionPlan onRate;
    }

    protected override VisualElement Create(RenderContext ctx) { /* build once */ }
    protected override void Update(Args a, RenderContext ctx) { /* apply props, in place */ }
}

var library = StandardLibrary.Create().Extend()
    .Add<ModelViewer>(slot: "Card")   // allowed wherever a Card child is
    .Add<Rating>(slot: "Card")
    .Build();
view.Library = library;
view.Components = StandardLibrary.CreateRegistry(library);
string systemPrompt = StandardLibrary.SystemPrompt(library: library); // now documents both components
```

Enums become string unions in the prompt (`model: "cube" | "sphere" | ...`), `ActionPlan` props accept
`@ToAssistant(...)` / `Action([...])`, and `ctx.Trigger(label, plan)` runs the plan (or, with no plan,
sends the label to the assistant as a `continue_conversation` action).
