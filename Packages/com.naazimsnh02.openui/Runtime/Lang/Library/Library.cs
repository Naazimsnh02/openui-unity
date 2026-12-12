// Port of lang-core/src/library.ts @ d347e54 for a library loaded from its LibrarySpec JSON
// (prompt.md section 2). Prompt generation is in Prompt/PromptGenerator.cs, extend in Extend.cs.
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace OpenUI.Lang
{
    /// <summary>
    /// A component library (prompt.md section 2): components with their JSON Schemas, functions and
    /// custom actions. The standard library is loaded from the spec JSON generated from react-ui.
    /// </summary>
    public sealed class Library
    {
        private static readonly Regex BindingProp = new Regex(@"([A-Za-z0-9_]+)\??: \$binding<", RegexOptions.CultureInvariant);

        private OuiObject _spec;
        private Dictionary<string, object> _renderers = new Dictionary<string, object>();
        private string _defaultPrompt;
        private readonly Dictionary<string, HashSet<string>> _bindable = new Dictionary<string, HashSet<string>>();
        private readonly Dictionary<string, RuntimeFunction> _functions = new Dictionary<string, RuntimeFunction>();

        /// <summary>Root component name, e.g. "Stack".</summary>
        public string Root { get; private set; }

        /// <summary>The library JSON Schema (<c>library.toJSONSchema()</c>): $defs, properties, functions, actions.</summary>
        public OuiObject Schema { get; private set; }

        /// <summary>Compiled params of every component, function and action (compileSchema).</summary>
        public ParamMap ParamMap { get; private set; }

        /// <summary>Component names in spec order.</summary>
        public IReadOnlyList<string> ComponentNames { get; private set; }

        /// <summary>Library functions by name; implementations are registered with <see cref="RegisterFunction"/>.</summary>
        public IReadOnlyDictionary<string, RuntimeFunction> Functions => _functions;

        /// <summary>The schema's custom actions (each with <c>params</c>), or null.</summary>
        public OuiObject Actions => Schema["actions"] as OuiObject;

        /// <summary>The library id (<c>spec.id</c>), or null. A library made with <see cref="Extend"/> has none.</summary>
        public string Id => _spec["id"] as string;

        /// <summary>The LibrarySpec this library was built from. Do not modify it.</summary>
        internal OuiObject SpecObject => _spec;

        public static Library FromSpecJson(string json)
        {
            if (!(Json.Parse(json) is OuiObject spec)) throw new ArgumentException("A LibrarySpec must be a JSON object.");
            return FromSpec(spec, null);
        }

        internal static Library FromSpec(OuiObject spec, Dictionary<string, object> renderers)
        {
            var lib = new Library { _spec = spec };
            if (renderers != null) lib._renderers = renderers;
            lib.Root = spec["root"] as string;
            lib.Schema = spec["schema"] as OuiObject ?? new OuiObject();
            lib.ParamMap = Parser.CompileSchema(lib.Schema);

            var names = new List<string>();
            if (spec["components"] is OuiObject components)
            {
                foreach (var kv in components)
                {
                    names.Add(kv.Key);
                    var sig = (kv.Value as OuiObject)?["signature"] as string;
                    if (sig == null) continue;
                    var set = new HashSet<string>();
                    foreach (Match m in BindingProp.Matches(sig)) set.Add(m.Groups[1].Value);
                    if (set.Count > 0) lib._bindable[kv.Key] = set;
                }
            }
            else
            {
                foreach (var kv in lib.ParamMap.Components) names.Add(kv.Key);
            }
            lib.ComponentNames = names;

            if (lib.Schema["functions"] is OuiObject functions)
            {
                foreach (var kv in functions)
                {
                    var f = kv.Value as OuiObject ?? new OuiObject();
                    lib._functions[kv.Key] = new RuntimeFunction
                    {
                        Description = f["description"] as string,
                        Params = f["params"] as OuiObject ?? new OuiObject(),
                        Returns = f["returns"],
                    };
                }
            }
            return lib;
        }

        /// <summary>Supplies the implementation of a library function declared in the spec.</summary>
        public void RegisterFunction(string name, Func<OuiObject, object> fn)
        {
            if (!_functions.TryGetValue(name, out var def))
                throw new ArgumentException("The library declares no function \"" + name + "\".");
            def.Fn = fn;
        }

        public bool HasComponent(string name) => ParamMap.Components.ContainsKey(name);

        /// <summary>The prompt signature of a component, e.g. <c>Button(label: string, ...)</c>, or null.</summary>
        public string GetSignature(string component) =>
            ((_spec["components"] as OuiObject)?[component ?? ""] as OuiObject)?["signature"] as string;

        /// <summary>The description of a component, or null.</summary>
        public string GetDescription(string component) =>
            ((_spec["components"] as OuiObject)?[component ?? ""] as OuiObject)?["description"] as string;

        /// <summary>The renderer a component was added with (<see cref="ComponentDefinition.Renderer"/>), or null.</summary>
        public object GetRenderer(string component) =>
            component != null && _renderers.TryGetValue(component, out var r) ? r : null;

        /// <summary>Every component that carries a renderer (added through <see cref="Extend"/>).</summary>
        public IReadOnlyDictionary<string, object> Renderers => _renderers;

        internal ICollection<string> BindableProps(string component) =>
            _bindable.TryGetValue(component, out var set) ? set : null;

        /// <summary>True when the prop takes a <c>$binding</c> (its signature prints <c>$binding&lt;T&gt;</c>).</summary>
        public bool IsBindable(string component, string prop) =>
            component != null && prop != null && _bindable.TryGetValue(component, out var set) && set.Contains(prop);

        /// <summary>Derives a new library: add, override or remove components (prompt.md 2.8).</summary>
        public LibraryBuilder Extend() => new LibraryBuilder(this);

        public string ToSpecJson() => Json.Stringify(_spec, 2) + "\n";

        /// <summary>
        /// The system prompt for this library (prompt.md section 4), byte-identical to lang-core's
        /// <c>generateSystemPrompt({ library, promptOptions })</c>. With <see cref="PromptOptions.Cloud"/>,
        /// OpenUI Cloud's config block instead.
        /// </summary>
        public string GenerateSystemPrompt(PromptOptions options = null)
        {
            if (options == null) return _defaultPrompt ?? (_defaultPrompt = PromptGenerator.GenerateSystemPrompt(_spec));
            return PromptGenerator.GenerateSystemPrompt(_spec, options);
        }

        /// <summary>Structural problems of this library's spec (validateChatLibrary); empty when valid.</summary>
        public List<LibraryIssue> Validate() => ValidateLibrary.Validate(_spec);

        public IStreamParser CreateStreamParser() => new SafeStreamParser(Parser.CreateStreamParser(ParamMap, Root));

        /// <summary>Parses a complete program. Never throws: an internal failure reports parse-exception.</summary>
        public ParseResult Parse(string text)
        {
            try
            {
                return Parser.Parse(text, ParamMap, Root);
            }
            catch (Exception e)
            {
                return ParseException(e);
            }
        }

        /// <summary>An evaluation context with this library's functions and actions.</summary>
        public EvaluationContext CreateEvaluationContext(Func<string, object> getState, Func<string, object> resolveRef)
        {
            return new EvaluationContext
            {
                GetState = getState,
                ResolveRef = resolveRef,
                Functions = _functions,
                Actions = Actions,
            };
        }

        internal static ParseResult ParseException(Exception e)
        {
            var result = Parser.EmptyResult(false);
            result.Errors.Add(new ValidationError
            {
                Code = "parse-exception",
                Component = "",
                Path = "",
                Message = "The parser failed: " + e.Message,
            });
            return result;
        }

        private sealed class SafeStreamParser : IStreamParser
        {
            private readonly IStreamParser _inner;

            public SafeStreamParser(IStreamParser inner)
            {
                _inner = inner;
            }

            public ParseResult Push(string chunk, bool complete = false)
            {
                try { return _inner.Push(chunk, complete); }
                catch (Exception e) { return ParseException(e); }
            }

            public ParseResult Set(string fullText, bool complete = false)
            {
                try { return _inner.Set(fullText, complete); }
                catch (Exception e) { return ParseException(e); }
            }

            public ParseResult GetResult(bool complete = false)
            {
                try { return _inner.GetResult(complete); }
                catch (Exception e) { return ParseException(e); }
            }
        }
    }
}
