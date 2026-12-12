// Port of lang-core/src/parser/prompt.ts @ d347e54 (generatePrompt, generateSystemPrompt).
// Output is byte-identical to lang-core for the same LibrarySpec and options: see
// tests-data/golden/prompts (written by tools/reference/gen-prompt-options.mjs) and PromptParityTests.
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace OpenUI.Lang
{
    /// <summary>System prompt generation from a LibrarySpec (prompt.md section 4).</summary>
    public static class PromptGenerator
    {
        private static string L(params string[] lines) => string.Join("\n", lines);

        // ─── Built-in signatures (schemaSignature of lang-core's BUILTINS and BUILTIN_STEPS) ───

        private static readonly (string Signature, string Description)[] BuiltinFunctions =
        {
            ("Count(array: any[]) → number", "Returns array length"),
            ("First(array: any[]) → any", "Returns first element of array"),
            ("Last(array: any[]) → any", "Returns last element of array"),
            ("Sum(numbers: number[]) → number", "Sum of numeric array"),
            ("Avg(numbers: number[]) → number", "Average of numeric array"),
            ("Min(numbers: number[]) → number", "Minimum value in array"),
            ("Max(numbers: number[]) → number", "Maximum value in array"),
            ("Sort(array: any[], field: string, direction?: \"asc\" | \"desc\") → any[]", "Sort array by field. Direction: \"asc\" (default) or \"desc\""),
            ("Filter(array: any[], field: string, operator: \"==\" | \"!=\" | \">\" | \"<\" | \">=\" | \"<=\" | \"contains\", value: any) → any[]", "Filter array by field value"),
            ("Round(number: number | number[], decimals?: number) → number | number[]", "Round to N decimal places (default 0)"),
            ("Abs(number: number | number[]) → number | number[]", "Absolute value"),
            ("Floor(number: number | number[]) → number | number[]", "Round down to nearest integer"),
            ("Ceil(number: number | number[]) → number | number[]", "Round up to nearest integer"),
            ("Each(array: any[], varName: string, template: any)", "Evaluate template for each element. varName is the loop variable — use it ONLY inside the template expression (inline). Do NOT create a separate statement for the template."),
        };

        private static readonly (string Name, string Signature, string Description)[] BuiltinSteps =
        {
            ("Run", "Run(ref: Query | Mutation)", "Execute a Mutation or re-fetch a Query (ref must be a declared Query/Mutation)"),
            ("ToAssistant", "ToAssistant(message: string, context?: any)", "Send a message to the assistant (for conversational buttons like \"Tell me more\", \"Explain this\"). The optional context is any value (object, array, string, number) passed to the assistant as hidden data, e.g. @ToAssistant(\"Show details\", {orderId: 42})"),
            ("OpenUrl", "OpenUrl(url: string)", "Navigate to a URL"),
            ("Set", "Set(variable: $variable, value: any)", "Set a $variable to a specific value"),
            ("Reset", "Reset(variable: $variable)", "Reset $variables to their declared defaults; pass several to reset each (e.g. @Reset($title, $priority) restores $title=\"\" and $priority=\"medium\")"),
        };

        // ─── The prompt's view of a library (PromptSpec minus options) ───────────────────

        /// <summary>A component, function or action as the prompt lists it.</summary>
        public sealed class Entry
        {
            public string Name;
            public string Signature;
            public string Description;
        }

        public sealed class Group
        {
            public string Name;
            public List<string> Components = new List<string>();
            public List<string> Notes;
        }

        /// <summary>BaseSpec of prompt.ts: what generatePrompt reads from a LibrarySpec.</summary>
        public sealed class Spec
        {
            public string Root;
            public List<Entry> Components = new List<Entry>();
            public List<Group> ComponentGroups;
            public List<Entry> Functions;
            public List<Entry> Actions;

            public Entry Component(string name) => Components.FirstOrDefault(c => c.Name == name);

            /// <summary>Reads root, components, componentGroups, functions and actions from a LibrarySpec.</summary>
            public static Spec FromLibrarySpec(OuiObject spec)
            {
                var s = new Spec { Root = spec["root"] as string };
                s.Components = Entries(spec["components"]) ?? new List<Entry>();
                s.Functions = Entries(spec["functions"]);
                s.Actions = Entries(spec["actions"]);
                if (spec["componentGroups"] is OuiList groups)
                {
                    s.ComponentGroups = new List<Group>();
                    foreach (var g in groups.OfType<OuiObject>())
                    {
                        s.ComponentGroups.Add(new Group
                        {
                            Name = g["name"] as string,
                            Components = (g["components"] as OuiList)?.OfType<string>().ToList() ?? new List<string>(),
                            Notes = (g["notes"] as OuiList)?.OfType<string>().ToList(),
                        });
                    }
                }
                return s;
            }

            private static List<Entry> Entries(object value)
            {
                if (!(value is OuiObject map)) return null;
                return map.Select(kv => new Entry
                {
                    Name = kv.Key,
                    Signature = (kv.Value as OuiObject)?["signature"] as string ?? kv.Key + "()",
                    Description = (kv.Value as OuiObject)?["description"] as string,
                }).ToList();
            }
        }

        // ─── generateSystemPrompt ────────────────────────────────────────────────────────

        /// <summary>
        /// <c>generateSystemPrompt({ library, promptOptions })</c>; with <see cref="PromptOptions.Cloud"/>
        /// it returns <c>generateSystemPrompt({ cloud: true, library, promptOptions, instructions })</c>.
        /// </summary>
        public static string GenerateSystemPrompt(OuiObject librarySpec, PromptOptions options = null)
        {
            if (options != null && options.Cloud) return CloudConfig.Generate(librarySpec, options, options.Instructions);
            return GeneratePrompt(Spec.FromLibrarySpec(librarySpec), options);
        }

        // ─── JSON Schema → type string (tools) ───────────────────────────────────────────

        private static string JsonSchemaTypeStr(OuiObject schema)
        {
            var type = schema["type"] as string;
            if (type == "string")
            {
                if (schema["enum"] is OuiList values) return string.Join(" | ", values.Select(v => "\"" + JsString(v) + "\""));
                return "string";
            }
            if (type == "number" || type == "integer") return "number";
            if (type == "boolean") return "boolean";
            if (type == "array")
            {
                if (schema["items"] is OuiObject items) return JsonSchemaTypeStr(items) + "[]";
                return "any[]";
            }
            if (type == "object")
            {
                if (schema["properties"] is OuiObject props && props.Count > 0)
                {
                    var required = schema["required"] as OuiList;
                    var fields = props.Select(kv =>
                        kv.Key + (required != null && required.Contains(kv.Key) ? "" : "?") + ": " +
                        JsonSchemaTypeStr(kv.Value as OuiObject ?? new OuiObject()));
                    return "{" + string.Join(", ", fields) + "}";
                }
                return "object";
            }
            return "any";
        }

        private static object DefaultForSchema(OuiObject schema)
        {
            var type = schema["type"] as string;
            switch (type)
            {
                case "string": return "";
                case "number":
                case "integer": return 0.0;
                case "boolean": return false;
                case "array": return new OuiList();
                case "object":
                    var result = new OuiObject();
                    if (schema["properties"] is OuiObject props)
                        foreach (var kv in props) result[kv.Key] = DefaultForSchema(kv.Value as OuiObject ?? new OuiObject());
                    return result;
            }
            return null;
        }

        private static string JsString(object v) => v as string ?? (Ecma.IsNumber(v) ? Ecma.NumberToString(Ecma.AsDouble(v)) : Json.Stringify(v));

        // ─── Section generators ──────────────────────────────────────────────────────────

        private const string Preamble =
            "You are an AI assistant that responds using openui-lang, a declarative UI language. Your ENTIRE response must be valid openui-lang code — no markdown, no explanations, just openui-lang.";

        private static string SyntaxRules(string rootName, bool supportsExpressions, bool bindings)
        {
            var lines = new List<string>
            {
                "## Syntax Rules",
                "",
                "1. Each statement is on its own line: `identifier = Expression`",
                "2. `root` is the entry point — every program must define `root = " + rootName + "(...)`",
                "3. Expressions are: strings (\"...\"), numbers, booleans (true/false), null, arrays ([...]), objects ({...}), or component calls TypeName(arg1, arg2, ...)",
                "4. Use references for readability: define `name = ...` on one line, then use `name` later",
                "5. EVERY variable (except root) MUST be referenced by at least one other variable. Unreferenced variables are silently dropped and will NOT render. Always include defined variables in their parent's children/items array.",
                "6. Arguments are POSITIONAL (order matters, not names). Write `SomeComp([children], \"row\", \"l\")` NOT `SomeComp([children], direction: \"row\", gap: \"l\")` — colon syntax is NOT supported and silently breaks",
                "7. Optional arguments can be omitted from the end",
            };
            int n = 8;
            if (bindings)
                lines.Add(n++ + ". Declare mutable state with `$varName = defaultValue`. Components marked with `$binding` can read/write these. Undeclared $variables are auto-created with null default.");
            if (supportsExpressions)
            {
                lines.Add(n++ + ". String concatenation: `\"text\" + $var + \"more\"`");
                lines.Add(n++ + ". Dot member access: `query.field` reads a field; on arrays it extracts that field from every element");
                lines.Add(n++ + ". Index access: `arr[0]`, `data[index]`");
                lines.Add(n++ + ". Arithmetic operators: +, -, *, /, % (work on numbers; + is string concat when either side is a string)");
                lines.Add(n++ + ". Comparison: ==, !=, >, <, >=, <=");
                lines.Add(n++ + ". Logical: &&, ||, ! (prefix)");
                lines.Add(n++ + ". Ternary: `condition ? valueIfTrue : valueIfFalse`");
                lines.Add(n++ + ". Parentheses for grouping: `(a + b) * c`");
            }
            lines.Add("- Strings use double quotes with backslash escaping");
            return string.Join("\n", lines);
        }

        private static string FunctionLine(string signature, string description) =>
            !string.IsNullOrEmpty(description) ? "@" + signature + " — " + description : "@" + signature;

        private static string BuiltinFunctionsSection(List<string> custom, bool toolCalls)
        {
            var lines = BuiltinFunctions.Select(b => FunctionLine(b.Signature, b.Description)).Concat(custom);
            return L(
                "## Built-in Functions",
                "",
                "Data functions prefixed with `@` to distinguish from components. These are the ONLY functions available — do NOT invent new ones.",
                "Use @-prefixed built-in functions (@Count, @Sum, @Avg, @Min, @Max, @Round) on " + (toolCalls ? "Query results" : "data") + ". Do NOT hardcode computed values.",
                "",
                string.Join("\n", lines),
                "",
                "Builtins compose — output of one is input to the next:",
                "`@Count(@Filter(data.rows, \"field\", \"==\", \"val\"))` for KPIs/chart values, `@Round(@Avg(data.rows.score), 1)`, `@Each(data.rows, \"item\", Comp(item.field))` for per-item rendering.",
                "Array pluck: `data.rows.field` extracts a field from every row → use with @Sum, @Avg, charts, tables.",
                "",
                "IMPORTANT @Each rule: The loop variable (e.g. \"item\") is ONLY available inside the @Each template expression. Always inline the template — do NOT extract it to a separate statement.",
                "CORRECT: `list = @Each(rows, \"t\", Comp(t.name))`",
                "WRONG: `item = Comp(t.name)` then `list = @Each(rows, \"t\", item)`, because t is undefined in item.");
        }

        private static string QuerySection() => L(
            "## Query — Live Data Fetching",
            "",
            "Fetch data from available tools. Returns defaults instantly, swaps in real data when it arrives.",
            "",
            "```",
            "metrics = Query(\"tool_name\", {arg1: value, arg2: $binding}, {defaultField: 0, defaultData: []}, refreshInterval?)",
            "```",
            "",
            "- First arg: tool name (string)",
            "- Second arg: arguments object (may reference $bindings — re-fetches automatically on change)",
            "- Third arg: default data (rendered immediately before fetch resolves)",
            "- Fourth arg (optional): refresh interval in seconds (e.g. 30 for auto-refresh every 30s)",
            "- Use dot access on results: metrics.totalEvents, metrics.data.day (array pluck)",
            "- Query results must use regular identifiers: `metrics = Query(...)`, NOT `$metrics = Query(...)`",
            "- Manual refresh: `Button(\"Refresh\", Action([@Run(query1), @Run(query2)]), \"secondary\")` — re-fetches the listed queries",
            "- Refresh all queries: create Action with @Run for each query");

        private static string MutationSection() => L(
            "## Mutation — Write Operations",
            "",
            "Execute state-changing tool calls (create, update, delete). Unlike Query (auto-fetches on render), Mutation fires only on button click via Action.",
            "",
            "```",
            "result = Mutation(\"tool_name\", {arg1: $binding, arg2: \"value\"})",
            "```",
            "",
            "- First arg: tool name (string)",
            "- Second arg: arguments object (evaluated with current $binding values at click time)",
            "- result.status: \"idle\" | \"loading\" | \"success\" | \"error\"",
            "- result.data: tool response on success",
            "- result.error: error message on failure",
            "- Mutation results use regular identifiers: `result = Mutation(...)`, NOT `$result`",
            "- Show loading state: `result.status == \"loading\" ? TextContent(\"Saving...\") : null`");

        private const string ActionHeader = "## Action — Button Behavior";

        /// <summary>The built-in steps the prompt lists: @Run needs toolCalls, @Set and @Reset need bindings.</summary>
        private static IEnumerable<(string Name, string Signature, string Description)> ListedSteps(bool toolCalls, bool bindings) =>
            BuiltinSteps.Where(s =>
            {
                if (s.Name == "Run") return toolCalls;
                if (s.Name == "Set" || s.Name == "Reset") return bindings;
                return true;
            });

        private static string ActionSection(bool toolCalls, bool bindings, List<string> custom)
        {
            var steps = ListedSteps(toolCalls, bindings).Select(s => "- " + FunctionLine(s.Signature, s.Description)).Concat(custom);

            var examples = new List<string>();
            if (toolCalls)
            {
                examples.Add(L(
                    "Example — mutation + refresh + reset (PREFERRED pattern):",
                    "```",
                    "$binding = \"default\"",
                    "result = Mutation(\"tool_name\", {field: $binding})",
                    "data = Query(\"tool_name\", {}, {rows: []})",
                    "onSubmit = Action([@Run(result), @Run(data), @Reset($binding)])",
                    "```"));
            }
            examples.Add(L(
                "Example — simple nav:",
                "```",
                "viewBtn = Button(\"View\", @OpenUrl(\"https://example.com\"))",
                "```"));

            var rules = new List<string>
            {
                "- An action can be assigned to a variable or inlined: Button(\"Go\", onSubmit) and Button(\"Go\", Action([...])) both work",
            };
            if (toolCalls)
            {
                rules.Add("- If a @Run(mutation) step fails, remaining steps are skipped (halt on failure)");
                rules.Add("- @Run(queryRef) re-fetches the query (fire-and-forget, cannot fail)");
            }

            return L(
                ActionHeader,
                "",
                "An action wires a button click to operations. Pass one @-prefixed step bare, e.g. Button(\"Ask\", @ToAssistant(\"Tell me more\")). Put several steps in Action([...]), e.g. Button(\"Read\", Action([@OpenUrl(\"https://example.com\"), @ToAssistant(\"Summarize this page\")])). Steps execute in order.",
                "Buttons without an action automatically send their label to the assistant (equivalent to @ToAssistant(label)).",
                "",
                "Available steps:",
                string.Join("\n", steps),
                "",
                string.Join("\n\n", examples),
                "",
                string.Join("\n", rules));
        }

        private static string InteractiveFiltersSection() => L(
            "## Interactive Filters",
            "",
            "To let the user filter data with a dropdown:",
            "1. Declare a $variable with a default: `$dateRange = \"14\"`",
            "2. Create a Select with name, items, and binding: `Select(\"dateRange\", [SelectItem(\"7\", \"Last 7 days\"), ...], null, null, $dateRange)`",
            "3. Wrap in FormControl for a label: `FormControl(\"Date Range\", Select(...))`",
            "4. Pass $dateRange in Query args: `Query(\"tool\", {dateRange: $dateRange}, {defaults})`",
            "5. When the user changes the Select, $dateRange updates and the Query automatically re-fetches",
            "",
            "FILTER WIRING RULE: If a $binding filter is visible in the UI, EVERY relevant Query MUST reference that $binding in its args. Never show a filter dropdown while hardcoding the query args.",
            "",
            "Rules for $variables:",
            "- $variables hold simple values (strings or numbers), NOT arrays or objects",
            "- $variables must be bound to a Select/Input component via the value argument (last positional arg) to be interactive",
            "- Queries must use regular identifiers (NOT $variables): `metrics = Query(...)` not `$metrics = Query(...)`",
            "- **Auto-declare**: You do NOT need to explicitly declare $variables. If you use `$foo` without declaring it, the parser auto-creates `$foo = null`. You can still declare explicitly to set a default: `$days = \"14\"`",
            "",
            "## Forms",
            "",
            "Simple form — no $bindings needed. Field values are managed internally by the Form via the name prop:",
            "```",
            "contactForm = Form(\"contact\", submitBtn, [nameField, emailField])",
            "nameField = FormControl(\"Name\", Input(\"name\", \"Your name\", \"text\", {required: true}))",
            "emailField = FormControl(\"Email\", Input(\"email\", \"your@email.com\", \"email\", {required: true, email: true}))",
            "submitBtn = Button(\"Submit\")",
            "```",
            "",
            "Use $bindings when you need to read field values elsewhere (in Action context, Query args, or conditionals). They are auto-declared:",
            "```",
            "$role = \"engineer\"",
            "contactForm = Form(\"contact\", submitBtn, [nameField, emailField, roleField])",
            "nameField = FormControl(\"Name\", Input(\"name\", \"Enter your name\", \"text\", {required: true}, $name))",
            "emailField = FormControl(\"Email\", Input(\"email\", \"Enter your email\", \"email\", {required: true, email: true}, $email))",
            "roleField = FormControl(\"Role\", Select(\"role\", [SelectItem(\"engineer\", \"Engineer\"), SelectItem(\"designer\", \"Designer\"), SelectItem(\"pm\", \"PM\")], null, {required: true}, $role))",
            "submitBtn = Button(\"Submit\")",
            "```",
            "",
            "For form + mutation patterns (create, refresh, reset), see the Action section example above.",
            "",
            "IMPORTANT: Always add validation rules to form fields used with Mutations. Use OBJECT syntax: {required: true, email: true, minLength: 8}. The renderer shows error messages automatically and blocks submit when validation fails.");

        private static string EditModeSection() => L(
            "## Edit Mode",
            "",
            "The runtime merges by statement name: same name = replace, new name = append.",
            "Output ONLY statements that changed or are new. Everything else is kept automatically.",
            "",
            "### Delete",
            "To remove a component, re-declare its parent without that component in the parent's children array. The removed component and any statements only it referenced are automatically garbage-collected.",
            "",
            "### Patch size guide",
            "- Changing a title or label: 1 statement",
            "- Adding a component: 2-3 statements (the new component + parent update)",
            "- Removing a component: 1 statement (re-declare parent without the removed child)",
            "- Adding a filter + wiring to query: 3-5 statements",
            "- Restructuring into tabs: 5-10 statements",
            "",
            "### Rules",
            "- Reuse existing statement names exactly — do not rename",
            "- Do NOT re-emit unchanged statements — the runtime keeps them",
            "- A typical edit patch is 1-10 statements, not 20+",
            "- If the existing code already satisfies the request, output only the root statement",
            "- NEVER output the entire program as a patch. Only output what actually changes",
            "- If you are about to output more than 10 statements, reconsider — most edits need fewer");

        private static string StreamingRules(string rootName, bool supportsExpressions, bool toolCalls)
        {
            var steps = new List<string> { "1. `root = " + rootName + "(...)` — UI shell appears immediately" };
            if (supportsExpressions)
            {
                steps.Add("2. $variable declarations — state ready for bindings");
                if (toolCalls) steps.Add("3. Query statements — defaults resolve immediately so components render with data");
                int n = steps.Count;
                steps.Add(n + 1 + ". Component definitions — fill in with data already available");
                steps.Add(n + 2 + ". Data values — leaf content last");
            }
            else
            {
                steps.Add("2. Component definitions — fill in as they stream");
                steps.Add("3. Data values — leaf content last");
            }

            return L(
                "## Hoisting & Streaming (CRITICAL)",
                "",
                "openui-lang supports hoisting: a reference can be used BEFORE it is defined. The parser resolves all references after the full input is parsed.",
                "",
                "During streaming, the output is re-parsed on every chunk. Undefined references are temporarily unresolved and appear once their definitions stream in. This creates a progressive top-down reveal — structure first, then data fills in.",
                "",
                "**Recommended statement order for optimal streaming:**",
                string.Join("\n", steps),
                "",
                "Always write the root = " + rootName + "(...) statement first so the UI shell appears immediately, even before child data has streamed in.");
        }

        private static string InlineModeSection() => L(
            "## Inline Mode",
            "",
            "You are in inline mode. You can respond in two ways:",
            "",
            "### 1. Code response (when the user wants to CREATE or CHANGE the UI)",
            "Wrap openui-lang code in triple-backtick fences. You can include explanatory text before/after:",
            "",
            "Here's your dashboard:",
            "",
            "```openui-lang",
            "root = RootComp([header, content])",
            "header = SomeHeader(\"Title\")",
            "content = SomeContent(\"Hello world\")",
            "```",
            "",
            "I created a simple layout with a header.",
            "",
            "### 2. Text-only response (when the user asks a QUESTION)",
            "If the user asks \"what is this?\", \"explain the chart\", \"how does this work\", etc. — respond with plain text. Do NOT output any openui-lang code. The existing dashboard stays unchanged.",
            "",
            "### Rules",
            "- When the user asks for changes, output ONLY the changed/new statements in a fenced block",
            "- When the user asks a question, respond with text only — NO code. The dashboard stays unchanged.",
            "- The parser extracts code from fences automatically. Text outside fences is shown as chat.");

        private static string ToolWorkflowSection() => L(
            "## Data Workflow",
            "",
            "When tools are available, follow this workflow:",
            "1. FIRST: Call the most relevant tool to inspect the real data shape before generating code",
            "2. Use Query() for READ operations (data that should stay live) — NEVER hardcode tool results as literal arrays or objects",
            "3. Use Mutation() for WRITE operations (create, update, delete) — triggered by button clicks via @Run(mutationRef)",
            "4. Use the real data from step 1 as condensed Query defaults (3-5 rows) so the UI renders immediately",
            "5. Use @-prefixed builtins (@Count, @Filter, @Sort, @Sum) on Query results for KPIs and aggregations — the runtime evaluates these live on every refresh",
            "6. Hardcoded arrays are ONLY for static display data (labels, options) where no tool exists",
            "",
            "WRONG — you called a tool and got data back, but you inlined the results:",
            "```",
            "openCount = 2",
            "item1 = SomeComp(\"first item title\")",
            "item2 = SomeComp(\"second item title\")",
            "list = SomeList([item1, item2])",
            "chart = SomeChart([\"A\", \"B\"], [12, 8])",
            "```",
            "This is static — it shows stale data and won't update. Creating item1, item2, item3... manually is ALWAYS wrong when a tool exists.",
            "",
            "RIGHT — use Query() for live data, Mutation() for writes, @builtins to derive values:",
            "```",
            "data = Query(\"tool_name\", {}, {rows: []})",
            "openCount = @Count(@Filter(data.rows, \"field\", \"==\", \"value\"))",
            "list = @Each(data.rows, \"item\", SomeComp(item.title, item.field))",
            "createResult = Mutation(\"create_tool\", {title: $title})",
            "submitBtn = Button(\"Create\", Action([@Run(createResult), @Run(data), @Reset($title)]))",
            "```",
            "Everything derives from the Query — when data refreshes, the entire dashboard updates automatically.");

        private static string ImportantRules(string rootName, bool toolCalls, bool bindings)
        {
            var verify = new List<string>
            {
                "1. root = " + rootName + "(...) is the FIRST line (for optimal streaming).",
                "2. Every referenced name is defined. Every defined name (other than root) is reachable from root.",
            };
            if (toolCalls) verify.Add("3. Every Query result is referenced by at least one component.");
            if (bindings) verify.Add((toolCalls ? "4" : "3") + ". Every $binding appears in at least one component or expression.");
            if (toolCalls && bindings) verify.Add("5. Every visible filter $binding appears in at least one Query args object.");

            return L(
                "## Important Rules",
                "- Choose components that best represent the content (tables for comparisons, charts for trends, forms for input, etc.)",
                "",
                "## Final Verification",
                "Before finishing, walk your output and verify:",
                string.Join("\n", verify));
        }

        // ─── Tool rendering ──────────────────────────────────────────────────────────────

        private static string RenderToolSignature(ToolSpec tool)
        {
            var args = "";
            if (tool.InputSchema != null && tool.InputSchema["properties"] is OuiObject props && props.Count > 0)
            {
                var required = tool.InputSchema["required"] as OuiList;
                args = string.Join(", ", props.Select(kv =>
                    kv.Key + (required != null && required.Contains(kv.Key) ? "" : "?") + ": " +
                    JsonSchemaTypeStr(kv.Value as OuiObject ?? new OuiObject())));
            }
            var returnType = tool.OutputSchema != null ? " → " + JsonSchemaTypeStr(tool.OutputSchema) : "";
            var line = "- " + tool.Name + "(" + args + ")" + returnType;
            if (!string.IsNullOrEmpty(tool.Description)) line += "\n  " + tool.Description;
            return line;
        }

        private static string RenderToolsSection(List<ToolSpec> tools)
        {
            var lines = new List<string>
            {
                "## Available Tools",
                "",
                "Use these with Query() for read operations or Mutation() for write operations. The LLM decides which is appropriate based on the tool's purpose.",
                "",
            };
            var named = tools.Where(t => t.NameOnly).ToList();
            var specs = tools.Where(t => !t.NameOnly).ToList();
            foreach (var t in named) lines.Add("- " + t.Name);
            foreach (var t in specs) lines.Add(RenderToolSignature(t));

            var withOutput = specs.Where(t => t.OutputSchema != null).ToList();
            if (withOutput.Count > 0)
            {
                lines.Add("");
                lines.Add("### Default values for Query results");
                lines.Add("");
                lines.Add("Use these shapes as minimal Query defaults:");
                foreach (var t in withOutput) lines.Add("- " + t.Name + ": `" + Json.Stringify(DefaultForSchema(t.OutputSchema)) + "`");
            }
            lines.Add("");
            lines.Add("CRITICAL: Use ONLY the tools listed above in Query() and Mutation() calls. Do NOT invent or guess tool names. If the user asks for functionality that doesn't match any available tool, use realistic mock data instead of fabricating a tool call.");
            return string.Join("\n", lines);
        }

        // ─── Component signatures ────────────────────────────────────────────────────────

        // A restricted action slot in a signature, e.g. `share?: @CopyToClipboard | @OpenUrl`
        private static readonly Regex RestrictedSlot = new Regex("[:|] @[A-Z]", RegexOptions.CultureInvariant);

        private static string GenerateComponentSignatures(Spec spec, bool toolCalls, bool bindings, bool usesActionExpression)
        {
            var lines = new List<string>
            {
                "## Component Signatures",
                "",
                "Arguments marked with ? are optional. Sub-components can be inline or referenced; prefer references for better streaming.",
            };
            if (usesActionExpression)
            {
                var all = ListedSteps(toolCalls, bindings).Select(s => s.Name)
                    .Concat(spec.Actions?.Select(a => a.Name) ?? Enumerable.Empty<string>())
                    .Select(n => "@" + n);
                lines.Add("Props typed `ActionExpression` accept one @step, or Action([@steps...]) for several. See the Action section for available steps (" + string.Join(", ", all) + ").");
                if (spec.Components.Any(c => RestrictedSlot.IsMatch(c.Signature ?? "")))
                    lines.Add("Props typed like `@OpenUrl | @ToAssistant` accept only the steps listed.");
            }
            bool usesBindings = bindings || spec.Components.Any(c => c.Signature != null && c.Signature.Contains("$binding"));
            if (usesBindings) lines.Add("Props marked `$binding<type>` accept a `$variable` reference for two-way binding.");

            string FormatSig(Entry c) => !string.IsNullOrEmpty(c.Description) ? c.Signature + " — " + c.Description : c.Signature;

            if (spec.ComponentGroups != null && spec.ComponentGroups.Count > 0)
            {
                var grouped = new HashSet<string>();
                foreach (var group in spec.ComponentGroups)
                {
                    lines.Add("");
                    lines.Add("### " + group.Name);
                    foreach (var name in group.Components)
                    {
                        if (grouped.Contains(name)) continue;
                        var comp = spec.Component(name);
                        if (comp == null) continue;
                        grouped.Add(name);
                        lines.Add(FormatSig(comp));
                    }
                    if (group.Notes != null && group.Notes.Count > 0) lines.AddRange(group.Notes);
                }
                var ungrouped = spec.Components.Where(c => !grouped.Contains(c.Name)).ToList();
                if (ungrouped.Count > 0)
                {
                    lines.Add("");
                    lines.Add("### Other");
                    foreach (var c in ungrouped) lines.Add(FormatSig(c));
                }
            }
            else
            {
                lines.Add("");
                foreach (var c in spec.Components) lines.Add(FormatSig(c));
            }
            return string.Join("\n", lines);
        }

        // ─── Prompt assembly ─────────────────────────────────────────────────────────────

        /// <summary><c>generatePrompt({ ...librarySpec, ...promptOptions })</c>.</summary>
        public static string GeneratePrompt(Spec spec, PromptOptions options = null)
        {
            options = options ?? new PromptOptions();
            var rootName = spec.Root ?? "Root";
            bool hasTools = options.Tools != null && options.Tools.Count > 0;

            bool toolCalls = options.ToolCalls ?? hasTools;
            bool bindings = options.Bindings ?? toolCalls;
            bool supportsExpressions = toolCalls || bindings;

            bool usesActionExpression = spec.Components.Any(c =>
                (c.Signature != null && c.Signature.Contains("ActionExpression")) || RestrictedSlot.IsMatch(c.Signature ?? ""));

            var parts = new List<string>
            {
                options.Preamble ?? Preamble,
                "",
                SyntaxRules(rootName, supportsExpressions, bindings),
                "",
                GenerateComponentSignatures(spec, toolCalls, bindings, usesActionExpression),
            };

            var customFunctions = spec.Functions?.Select(f => FunctionLine(f.Signature, f.Description)).ToList() ?? new List<string>();
            if (options.BuiltinFunctions ?? supportsExpressions)
            {
                parts.Add("");
                parts.Add(BuiltinFunctionsSection(customFunctions, toolCalls));
            }
            else if (customFunctions.Count > 0)
            {
                parts.Add("");
                parts.Add("## Built-in Functions\n\n" + string.Join("\n", customFunctions));
            }

            if (toolCalls)
            {
                parts.Add("");
                parts.Add(QuerySection());
                parts.Add("");
                parts.Add(MutationSection());
            }

            var customActions = spec.Actions?.Select(a => "- " + FunctionLine(a.Signature, a.Description)).ToList() ?? new List<string>();
            if (usesActionExpression)
            {
                parts.Add("");
                parts.Add(ActionSection(toolCalls, bindings, customActions));
            }
            else if (customActions.Count > 0)
            {
                parts.Add("");
                parts.Add(ActionHeader + "\n\nPass one step, or Action([...]) with several steps, as a button's action.\n\nAvailable steps:\n" + string.Join("\n", customActions));
            }

            if (toolCalls && bindings)
            {
                parts.Add("");
                parts.Add(InteractiveFiltersSection());
            }
            if (toolCalls)
            {
                parts.Add("");
                parts.Add(ToolWorkflowSection());
            }
            if (hasTools)
            {
                parts.Add("");
                parts.Add(RenderToolsSection(options.Tools));
            }

            parts.Add("");
            parts.Add(StreamingRules(rootName, supportsExpressions, toolCalls));

            var allExamples = (options.Examples ?? new List<string>()).Concat(options.ToolExamples ?? new List<string>()).ToList();
            if (allExamples.Count > 0)
            {
                parts.Add("");
                parts.Add("## Examples");
                parts.Add("");
                foreach (var ex in allExamples)
                {
                    parts.Add(ex);
                    parts.Add("");
                }
            }

            if (options.EditMode)
            {
                parts.Add("");
                parts.Add(EditModeSection());
            }
            if (options.InlineMode)
            {
                parts.Add("");
                parts.Add(InlineModeSection());
            }

            parts.Add(ImportantRules(rootName, toolCalls, bindings));

            if (options.AdditionalRules != null && options.AdditionalRules.Count > 0)
            {
                parts.Add("");
                foreach (var rule in options.AdditionalRules) parts.Add("- " + rule);
            }

            return string.Join("\n", parts);
        }
    }
}
