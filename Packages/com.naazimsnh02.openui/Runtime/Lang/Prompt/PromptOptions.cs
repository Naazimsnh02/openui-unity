// Port of the option types of lang-core/src/parser/prompt.ts @ d347e54 (SystemPromptOptions, ToolSpec).
using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenUI.Lang
{
    /// <summary>
    /// Options for <see cref="Library.GenerateSystemPrompt"/> (prompt.md section 4.2); mirrors lang-core's
    /// <c>SystemPromptOptions</c>. Null means "not set", as <c>undefined</c> does in JavaScript.
    /// </summary>
    public sealed class PromptOptions
    {
        /// <summary>Replaces the default first paragraph of the prompt.</summary>
        public string Preamble;
        public List<string> AdditionalRules;
        /// <summary>General examples. Both these and <see cref="ToolExamples"/> are included when present.</summary>
        public List<string> Examples;
        public List<string> ToolExamples;

        /// <summary>
        /// Tools available to <c>Query()</c> and <c>Mutation()</c>: a name (<c>"list_orders"</c>, converts
        /// implicitly) or a full <see cref="ToolSpec"/> with input and output schemas.
        /// </summary>
        public List<ToolSpec> Tools;

        public bool EditMode;
        public bool InlineMode;
        /// <summary>Teaches Query, Mutation and @Run. Default: true when <see cref="Tools"/> is non-empty.</summary>
        public bool? ToolCalls;
        /// <summary>Teaches $variables, @Set, @Reset. Default: <see cref="ToolCalls"/>.</summary>
        public bool? Bindings;
        /// <summary>Lists the built-in functions. Default: true when tool calls or bindings are on.</summary>
        public bool? BuiltinFunctions;

        /// <summary>Emit OpenUI Cloud's managed <c>]]&gt;openui:config</c> block instead of a local prompt.</summary>
        public bool Cloud;

        /// <summary>Cloud only: extra prose appended after the config block.</summary>
        public string Instructions;

        public PromptOptions Clone()
        {
            var c = (PromptOptions)MemberwiseClone();
            c.AdditionalRules = AdditionalRules?.ToList();
            c.Examples = Examples?.ToList();
            c.ToolExamples = ToolExamples?.ToList();
            c.Tools = Tools?.ToList();
            return c;
        }

        /// <summary>
        /// Reads options written by JavaScript (<c>JSON.stringify(promptOptions)</c>), e.g. the
        /// generated <c>openui-prompt-options.json</c>. Unknown keys are ignored.
        /// </summary>
        public static PromptOptions FromJson(string json)
        {
            if (!(Json.Parse(json) is OuiObject o)) throw new ArgumentException("Prompt options must be a JSON object.");
            return FromObject(o);
        }

        public static PromptOptions FromObject(OuiObject o)
        {
            var p = new PromptOptions
            {
                Preamble = o["preamble"] as string,
                AdditionalRules = Strings(o["additionalRules"]),
                Examples = Strings(o["examples"]),
                ToolExamples = Strings(o["toolExamples"]),
                EditMode = o["editMode"] is bool e && e,
                InlineMode = o["inlineMode"] is bool i && i,
                ToolCalls = o["toolCalls"] as bool?,
                Bindings = o["bindings"] as bool?,
                BuiltinFunctions = o["builtinFunctions"] as bool?,
                Cloud = o["cloud"] is bool c && c,
                Instructions = o["instructions"] as string,
            };
            if (o["tools"] is OuiList tools)
            {
                p.Tools = new List<ToolSpec>();
                foreach (var t in tools)
                {
                    if (t is string name) p.Tools.Add(ToolSpec.Named(name));
                    else if (t is OuiObject spec) p.Tools.Add(ToolSpec.FromObject(spec));
                }
            }
            return p;
        }

        private static List<string> Strings(object value) =>
            value is OuiList list ? list.Select(x => x as string ?? Json.Stringify(x)).ToList() : null;
    }

    /// <summary>
    /// A tool the model may call through <c>Query()</c>/<c>Mutation()</c>, shaped like MCP's tool schema.
    /// A bare name prints as <c>- name</c>; a spec prints <c>- name(args) → output</c>.
    /// </summary>
    public sealed class ToolSpec
    {
        public string Name;
        public string Description;
        /// <summary>JSON Schema of the arguments (an object schema; property order is kept).</summary>
        public OuiObject InputSchema;
        /// <summary>JSON Schema of the result. Its shape becomes the "Default values for Query results" hint.</summary>
        public OuiObject OutputSchema;
        public OuiObject Annotations;

        /// <summary>True for a tool given by name only.</summary>
        public bool NameOnly { get; private set; }

        public static ToolSpec Named(string name) => new ToolSpec { Name = name, NameOnly = true };

        public static implicit operator ToolSpec(string name) => Named(name);

        public static ToolSpec FromObject(OuiObject o) => new ToolSpec
        {
            Name = o["name"] as string,
            Description = o["description"] as string,
            InputSchema = o["inputSchema"] as OuiObject,
            OutputSchema = o["outputSchema"] as OuiObject,
            Annotations = o["annotations"] as OuiObject,
        };
    }
}
