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

namespace OpenUI.Samples.CustomComponent
{
    /// <summary>
    /// Extends the standard library with two C# components and shows the three places they appear:
    /// the rendered answer (left), the system prompt the model receives, and the registration code.
    /// </summary>
    public sealed class CustomComponentView : VisualElement
    {
        public const string StyleSheetResource = "OpenUISamples/CustomComponent/CustomComponent";

        /// <summary>The answer streamed on the left: what a model writes once the prompt includes the new components.</summary>
        public const string DemoProgram =
            "root = Stack([header, models, review])\n" +
            "header = CardHeader(\"Hangar inventory\", \"ModelViewer and Rating are C# components added with Extend()\")\n" +
            "models = Stack([m1, m2, m3], \"row\", \"m\", \"stretch\")\n" +
            "m1 = Card([ModelViewer(\"cube\", \"#818CF8\", 40, \"Cargo crate\"), Rating(\"Durability\", 4, 5)])\n" +
            "m2 = Card([ModelViewer(\"sphere\", \"#34D399\", 25, \"Power core\"), Rating(\"Output\", 5, 5)])\n" +
            "m3 = Card([ModelViewer(\"capsule\", \"#FBBF24\", 60, \"Escape pod\"), Rating(\"Comfort\", 3, 5)])\n" +
            "review = Card([CardHeader(\"How useful was this answer?\"), Rating(\"Your rating\", 0, 5, @ToAssistant(\"Rated the hangar answer\")), TextContent(\"Click a star: the component runs its action and the host receives an ActionEvent.\", \"small\")])\n";

        /// <summary>The registration, shown verbatim in the "Code" panel.</summary>
        public const string RegistrationCode =
            "var library = StandardLibrary.Create().Extend()\n" +
            "    .Add<ModelViewer>(slot: \"Card\")\n" +
            "    .Add<Rating>(slot: \"Card\")\n" +
            "    .Build();\n" +
            "view.Library = library;\n" +
            "view.Components = StandardLibrary.CreateRegistry(library);\n" +
            "string systemPrompt = StandardLibrary.SystemPrompt(library: library);";

        private readonly Label _log;
        private readonly Button _replay;
        private CancellationTokenSource _cts;
        private int _actions;

        public CustomComponentView()
        {
            AddToClassList("custom");
            OpenUITheme.AddStyleSheets(this);
            OpenUITheme.AddStyleSheet(this, StyleSheetResource);
            OpenUITheme.Apply(this, ThemeMode.Dark);
            style.flexGrow = 1;

            // The whole integration: extend the library, build the registry, generate the prompt.
            Library = StandardLibrary.Create().Extend()
                .Add<ModelViewer>(slot: "Card")
                .Add<Rating>(slot: "Card")
                .Build();
            Components = StandardLibrary.CreateRegistry(Library);
            SystemPrompt = StandardLibrary.SystemPrompt(library: Library);

            // Left: the answer
            var left = new VisualElement();
            left.AddToClassList("custom-left");
            Add(left);
            var header = new VisualElement();
            header.AddToClassList("custom-header");
            var titles = new VisualElement();
            titles.style.flexGrow = 1;
            titles.Add(Text("CUSTOM COMPONENTS", "custom-eyebrow"));
            titles.Add(Text("Your C# components, in the model's vocabulary", "custom-title"));
            header.Add(titles);
            _replay = new Button(() => _ = Replay()) { text = "Replay streaming", name = "replay" };
            _replay.AddToClassList("custom-button");
            header.Add(_replay);
            left.Add(header);

            var scroll = new ScrollView();
            scroll.AddToClassList("custom-canvas");
            left.Add(scroll);
            View = new OpenUIView { name = "answer", Library = Library, Components = Components, AnimateEntries = true };
            View.ActionTriggered += OnAction;
            scroll.Add(View);
            _log = Text("Actions raised by the answer appear here.", "custom-log");
            left.Add(_log);

            // Right: prompt and code
            var right = new ScrollView();
            right.AddToClassList("custom-right");
            Add(right);
            right.Add(Section("WHAT THE MODEL SEES",
                "Generated from the attributes and appended to the standard prompt (" + SystemPrompt.Length.ToString("N0") + " chars, byte-identical to react-ui for the standard part):"));
            right.Add(Code(PromptExcerpt(SystemPrompt, "ModelViewer", "Rating")));
            right.Add(Section("REGISTERED IN C#", "One Extend() call adds the schema, the prompt lines and the renderer:"));
            right.Add(CSharp(RegistrationCode));
            right.Add(Section("DECLARED WITH ATTRIBUTES", "TypedComponent<TArgs> maps props to fields; positional order comes from [Prop(index)]:"));
            right.Add(CSharp(
                "[OpenUIComponent(\"Rating\", \"Star rating...\")]\n" +
                "public sealed class Rating : TypedComponent<Rating.Args>\n" +
                "{\n" +
                "    public sealed class Args\n" +
                "    {\n" +
                "        [Prop(0, Required = true)] public string label;\n" +
                "        [Prop(1)] public double? value;\n" +
                "        [Prop(2)] public int? max;\n" +
                "        [Prop(3)] public ActionPlan onRate;\n" +
                "    }\n" +
                "    protected override VisualElement Create(RenderContext ctx) { ... }\n" +
                "    protected override void Update(Args a, RenderContext ctx) { ... }\n" +
                "}"));

            View.SetResponse(DemoProgram, false);
        }

        public Library Library { get; }
        public ComponentRegistry Components { get; }
        public string SystemPrompt { get; }
        public OpenUIView View { get; }

        /// <summary>Streams <see cref="DemoProgram"/> into the view, as a model answer would arrive.</summary>
        public async Task Replay(float speed = 1f)
        {
            _cts?.Cancel();
            var cts = new CancellationTokenSource();
            _cts = cts;
            _replay.SetEnabled(false);
            try
            {
                await View.Play(new ReplayStream(DemoProgram, charsPerChunk: 10, delayMs: 26) { Speed = speed }, cts.Token);
            }
            finally
            {
                if (_cts == cts) _cts = null;
                cts.Dispose();
                _replay.SetEnabled(true);
            }
        }

        /// <summary>The prompt lines that mention <paramref name="names"/> (signatures and the component list).</summary>
        public static string PromptExcerpt(string prompt, params string[] names)
        {
            var sb = new StringBuilder();
            foreach (var line in prompt.Split('\n'))
            {
                foreach (var n in names)
                {
                    if (line.StartsWith(n + "(", StringComparison.Ordinal))
                    {
                        sb.Append(line).Append('\n');
                        break;
                    }
                }
            }
            return sb.ToString().TrimEnd();
        }

        private void OnAction(ActionEvent e)
        {
            _actions++;
            _log.text = "ActionEvent #" + _actions + ": " + e.Type + "  →  “" + e.HumanFriendlyMessage + "”";
            _log.AddToClassList("custom-log--active");
        }

        private static VisualElement Section(string title, string body)
        {
            var box = new VisualElement();
            box.AddToClassList("custom-section");
            box.Add(Text(title, "custom-section__title"));
            box.Add(Text(body, "custom-section__body"));
            return box;
        }

        /// <summary>The library's own code surface: indentation kept, token colors, copy button.</summary>
        private static VisualElement CSharp(string code)
        {
            // Leading spaces as no-break spaces so the indentation survives text layout.
            var lines = code.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                int n = 0;
                while (n < lines[i].Length && lines[i][n] == ' ') n++;
                if (n > 0) lines[i] = new string('\u00A0', n) + lines[i].Substring(n);
            }
            // Hosted in an "oui-view" element: the code surface reads the OpenUI tokens defined there.
            var host = new VisualElement();
            host.AddToClassList("oui-view");
            host.AddToClassList("custom-code-host");
            host.Add(new CodeView { Language = "csharp", Code = string.Join("\n", lines) });
            return host;
        }

        private static VisualElement Code(string code)
        {
            var box = new VisualElement();
            box.AddToClassList("custom-code");
            var label = Text(code, "custom-code__text");
            label.selection.isSelectable = true;
            box.Add(label);
            return box;
        }

        private static Label Text(string text, string className)
        {
            var label = new Label(text);
            label.AddToClassList(className);
            return label;
        }
    }
}
