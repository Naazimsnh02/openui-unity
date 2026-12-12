// Port of lang-core/src/extend.ts @ d347e54 (extendDefinition) and the definition-time checks of
// createLibrary in lang-core/src/library.ts. Upstream rewires zod schema objects; a LibrarySpec
// refers to components by name ($ref), so here the same verbs edit the JSON Schema: a slotted-in
// component is appended to its slot's anyOf, a removed one is dropped from every union, and every
// component whose schema changed gets its signature rebuilt (Signature.cs). $defs are re-emitted
// in zod's order (depth-first, first use). The result matches lang-core's library.extend() output:
// see tests-data/golden/prompts/extended.* and ExtendTests.
using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenUI.Lang
{
    /// <summary>
    /// A component for <see cref="LibraryBuilder"/>: name, description, props schema and an opaque
    /// renderer (a <c>Func&lt;OpenUIComponent&gt;</c> in Unity; the language core never looks at it).
    /// </summary>
    public sealed class ComponentDefinition
    {
        public string Name;
        public string Description;

        /// <summary>
        /// The props as a JSON Schema object: <c>{"type":"object","properties":{...},"required":[...]}</c>.
        /// Property order is the positional order (prompt.md 2.3).
        /// </summary>
        public OuiObject Props;

        /// <summary>Props that take a <c>$binding</c>; their signature prints <c>$binding&lt;T&gt;</c>.</summary>
        public ICollection<string> Bindable;

        /// <summary>Opaque renderer stored on the library; see <see cref="Library.GetRenderer"/>.</summary>
        public object Renderer;

        /// <summary>
        /// A component from its props schema JSON. <paramref name="schemaJson"/> is an object schema, or just
        /// its <c>properties</c> map (then every prop is optional unless listed in <paramref name="required"/>).
        /// </summary>
        public static ComponentDefinition FromJson(string name, string schemaJson, string description = null,
            object renderer = null, IEnumerable<string> bindable = null, IEnumerable<string> required = null)
        {
            if (!(Json.Parse(schemaJson) is OuiObject schema)) throw new ArgumentException("The props schema of \"" + name + "\" must be a JSON object.");
            if (!schema.ContainsKey("properties") && !schema.ContainsKey("type"))
                schema = new OuiObject { ["type"] = "object", ["properties"] = schema };
            if (required != null)
                schema["required"] = new OuiList(required.Cast<object>());
            return new ComponentDefinition
            {
                Name = name,
                Description = description ?? schema["description"] as string,
                Props = schema,
                Bindable = bindable?.ToList(),
                Renderer = renderer,
            };
        }
    }

    /// <summary>A custom function for <see cref="LibraryBuilder.AddFunction"/> (prompt.md 2.5).</summary>
    public sealed class FunctionDefinition
    {
        public string Name;
        public string Description;
        /// <summary>JSON Schema object of the params; key order is the positional order.</summary>
        public OuiObject Params;
        /// <summary>JSON Schema of the result, or null.</summary>
        public OuiObject Returns;
        public Func<OuiObject, object> Fn;
    }

    /// <summary>A custom action for <see cref="LibraryBuilder.AddAction"/>; the host receives it in <c>ActionTriggered</c>.</summary>
    public sealed class ActionDefinition
    {
        public string Name;
        public string Description;
        public OuiObject Params;
    }

    /// <summary>
    /// Derives a new library from a base (<c>library.extend</c>, prompt.md 2.8). The base is never modified.
    /// <code>
    /// var lib = StandardLibrary.Create().Extend()
    ///     .Add("ModelViewer", schemaJson, "Shows a 3D model", slots: new[] { "Card" })
    ///     .Remove("ImageGallery")
    ///     .Build();
    /// </code>
    /// </summary>
    public sealed class LibraryBuilder
    {
        private readonly Library _base;
        private readonly List<(ComponentDefinition Def, string[] Slots)> _add = new List<(ComponentDefinition, string[])>();
        private readonly List<ComponentDefinition> _override = new List<ComponentDefinition>();
        private readonly List<string> _remove = new List<string>();
        private readonly List<FunctionDefinition> _functions = new List<FunctionDefinition>();
        private readonly List<ActionDefinition> _actions = new List<ActionDefinition>();

        internal LibraryBuilder(Library baseLibrary)
        {
            _base = baseLibrary;
        }

        /// <summary>
        /// Adds a component. With <paramref name="slots"/> (<c>"Parent.prop"</c>, or <c>"Parent"</c> when the
        /// parent has one content slot) it also joins those props' component unions.
        /// </summary>
        public LibraryBuilder Add(ComponentDefinition component, params string[] slots)
        {
            if (component == null) throw new ArgumentNullException(nameof(component));
            _add.Add((component, slots != null && slots.Length > 0 ? slots : (slots == null ? null : Array.Empty<string>())));
            return this;
        }

        /// <summary>Adds a component from its props schema JSON (see <see cref="ComponentDefinition.FromJson"/>).</summary>
        public LibraryBuilder Add(string name, string schemaJson, string description = null, object renderer = null,
            string[] slots = null, IEnumerable<string> bindable = null)
        {
            _add.Add((ComponentDefinition.FromJson(name, schemaJson, description, renderer, bindable), slots));
            return this;
        }

        /// <summary>Replaces a component (schema, description and renderer) by name; every parent refers to the new one.</summary>
        public LibraryBuilder Override(ComponentDefinition component)
        {
            _override.Add(component ?? throw new ArgumentNullException(nameof(component)));
            return this;
        }

        public LibraryBuilder Override(string name, string schemaJson, string description = null, object renderer = null,
            IEnumerable<string> bindable = null) =>
            Override(ComponentDefinition.FromJson(name, schemaJson, description, renderer, bindable));

        /// <summary>Drops components from the list, every union and componentGroups.</summary>
        public LibraryBuilder Remove(params string[] names)
        {
            _remove.AddRange(names);
            return this;
        }

        /// <summary>Adds a custom function, called as <c>@Name(...)</c> (prompt.md 2.5).</summary>
        public LibraryBuilder AddFunction(FunctionDefinition function)
        {
            _functions.Add(function ?? throw new ArgumentNullException(nameof(function)));
            return this;
        }

        public LibraryBuilder AddFunction(string name, string description, string paramsJson, string returnsJson,
            Func<OuiObject, object> fn) =>
            AddFunction(new FunctionDefinition
            {
                Name = name,
                Description = description,
                Params = ParseObject(paramsJson, name),
                Returns = returnsJson == null ? null : ParseObject(returnsJson, name),
                Fn = fn,
            });

        /// <summary>Adds a custom action step, used as <c>@Name(...)</c> in action props (prompt.md 2.5).</summary>
        public LibraryBuilder AddAction(ActionDefinition action)
        {
            _actions.Add(action ?? throw new ArgumentNullException(nameof(action)));
            return this;
        }

        public LibraryBuilder AddAction(string name, string description, string paramsJson) =>
            AddAction(new ActionDefinition { Name = name, Description = description, Params = ParseObject(paramsJson, name) });

        private static OuiObject ParseObject(string json, string name) =>
            Json.Parse(json) as OuiObject ?? throw new ArgumentException("The schema of \"" + name + "\" must be a JSON object.");

        /// <summary>Builds the new library. Throws <see cref="InvalidOperationException"/> with an <c>[extend]</c> message on a bad verb.</summary>
        public Library Build() => ExtendLibrary.Apply(_base, _add, _override, _remove, _functions, _actions);
    }

    internal static class ExtendLibrary
    {
        private const string RefPrefix = "#/$defs/";
        private const string SchemaUri = "https://json-schema.org/draft/2020-12/schema";

        private static readonly string[] Reserved = { "Query", "Mutation", "Action" };

        // JSON of lang-core's ACTION_DEFS (z.toJSONSchema of action(), steps.OpenUrl.ref, steps.ToAssistant.ref)
        private const string OpenUrlJson =
            "{\"type\":\"object\",\"properties\":{\"type\":{\"type\":\"string\",\"const\":\"open_url\"},\"url\":{\"type\":\"string\"}},\"required\":[\"type\",\"url\"],\"additionalProperties\":false}";
        private const string ToAssistantJson =
            "{\"type\":\"object\",\"properties\":{\"type\":{\"type\":\"string\",\"const\":\"continue_conversation\"},\"context\":{\"type\":\"string\"}},\"required\":[\"type\"],\"additionalProperties\":false}";
        private const string ActionExpressionJson =
            "{\"anyOf\":[" + OpenUrlJson + "," + ToAssistantJson +
            ",{\"type\":\"object\",\"properties\":{\"type\":{\"type\":\"string\"},\"params\":{\"type\":\"object\",\"propertyNames\":{\"type\":\"string\"},\"additionalProperties\":{}}},\"required\":[\"type\"],\"additionalProperties\":false}]}";

        private sealed class Comp
        {
            public string Name;
            public OuiObject Def;
            public string Description;
            public string Signature; // null: rebuild from Def
            public ICollection<string> Bindable;
            public object Renderer;
        }

        private static InvalidOperationException Fail(string message) => new InvalidOperationException("[extend] " + message);

        public static Library Apply(Library baseLib, List<(ComponentDefinition Def, string[] Slots)> add,
            List<ComponentDefinition> overrides, List<string> remove, List<FunctionDefinition> functions,
            List<ActionDefinition> actions)
        {
            var spec = baseLib.SpecObject;
            var baseSchema = spec["schema"] as OuiObject ?? new OuiObject();
            var baseDefs = baseSchema["$defs"] as OuiObject ?? new OuiObject();
            var baseComponents = spec["components"] as OuiObject ?? new OuiObject();

            // ─── applyComponentVerbs ───
            var byName = new OrderedMap<Comp>();
            foreach (var name in baseLib.ComponentNames)
            {
                var entry = baseComponents[name] as OuiObject;
                byName[name] = new Comp
                {
                    Name = name,
                    Def = Clone(baseDefs[name]) as OuiObject ?? new OuiObject { ["type"] = "object", ["properties"] = new OuiObject() },
                    Description = entry?["description"] as string,
                    Signature = entry?["signature"] as string,
                    Bindable = baseLib.BindableProps(name),
                    Renderer = baseLib.GetRenderer(name),
                };
            }
            var nameOf = new HashSet<string>(byName.Keys);
            var slotRequests = new OrderedMap<string[]>();
            var touched = new HashSet<string>();

            void Put(ComponentDefinition d)
            {
                CheckComponentName(d.Name);
                byName[d.Name] = FromDefinition(d);
                nameOf.Add(d.Name);
                touched.Add(d.Name);
            }

            foreach (var (def, slots) in add)
            {
                if (byName.ContainsKey(def.Name)) throw Fail("Component \"" + def.Name + "\" already exists. Use override.");
                if (slots != null && slots.Length == 0) throw Fail("\"slots\" for \"" + def.Name + "\" is empty. Omit it to only list it.");
                Put(def);
                if (slots != null) slotRequests[def.Name] = slots;
            }
            var overridden = new HashSet<string>();
            foreach (var def in overrides)
            {
                if (!byName.ContainsKey(def.Name)) throw Fail("Cannot override \"" + def.Name + "\": not in the library. Use add.");
                if (!overridden.Add(def.Name)) throw Fail("Component \"" + def.Name + "\" is overridden twice.");
                Put(def);
            }
            var removed = new HashSet<string>();
            foreach (var name in remove)
            {
                if (!removed.Add(name)) continue;
                if (touched.Contains(name)) throw Fail("Cannot remove \"" + name + "\": it is added or overridden in the same call.");
                if (!byName.Remove(name)) throw Fail("Cannot remove \"" + name + "\": not in the library.");
                if (name == baseLib.Root) throw Fail("Cannot remove \"" + name + "\": it is the library root.");
            }

            // ─── findContentSlots, placeInSlots ───
            var contentSlots = new List<string>();
            foreach (var comp in byName.Select(kv => kv.Value))
                if (comp.Def["properties"] is OuiObject props)
                    foreach (var kv in props)
                        if (SlotUnion(kv.Value, nameOf) != null) contentSlots.Add(comp.Name + "." + kv.Key);

            var placements = new OrderedMap<List<string>>();
            foreach (var kv in slotRequests)
            {
                foreach (var slot in kv.Value)
                {
                    var path = ResolveSlot(slot, kv.Key, contentSlots, byName);
                    if (!placements.TryGetValue(path, out var placed)) placements[path] = placed = new List<string>();
                    if (!placed.Contains(kv.Key)) placed.Add(kv.Key);
                }
            }

            // ─── rebuildComponents ───
            foreach (var comp in byName.Select(kv => kv.Value))
            {
                if (!(comp.Def["properties"] is OuiObject props)) continue;
                bool changed = false;
                foreach (var prop in props.Keys.ToList())
                {
                    var path = comp.Name + "." + prop;
                    var union = SlotUnion(props[prop], nameOf);
                    placements.TryGetValue(path, out var added);
                    changed |= Rebind(props[prop], path, union, added, nameOf, removed);
                }
                if (changed) comp.Signature = null;
            }

            // ─── functions and actions (createLibrary's claim) ───
            var claimed = new HashSet<string>(byName.Keys);
            var baseFunctions = baseSchema["functions"] as OuiObject ?? new OuiObject();
            var baseActions = baseSchema["actions"] as OuiObject ?? new OuiObject();
            var functionSchemas = new OuiObject();
            var actionSchemas = new OuiObject();
            foreach (var kv in baseFunctions) { claimed.Add(kv.Key); functionSchemas[kv.Key] = Clone(kv.Value); }
            foreach (var kv in baseActions) { claimed.Add(kv.Key); actionSchemas[kv.Key] = Clone(kv.Value); }

            void Claim(string kind, string name)
            {
                if (string.IsNullOrEmpty(name) || !char.IsUpper(name[0]))
                    throw Fail(kind + " \"" + name + "\" must start with an uppercase letter.");
                if (Builtins.IsBuiltin(name) || Builtins.IsReservedCall(name) || !claimed.Add(name))
                    throw Fail(kind + " \"" + name + "\" collides with a built-in, component, function, or action of the same name. Rename it.");
            }
            foreach (var f in functions)
            {
                Claim("Function", f.Name);
                var fs = new OuiObject { ["description"] = f.Description, ["params"] = CallParams(f.Params) };
                if (f.Returns != null) fs["returns"] = Clone(f.Returns);
                functionSchemas[f.Name] = fs;
            }
            foreach (var a in actions)
            {
                Claim("Action", a.Name);
                actionSchemas[a.Name] = new OuiObject { ["description"] = a.Description, ["params"] = CallParams(a.Params) };
            }

            var actionNames = new HashSet<string>(actionSchemas.Keys) { "OpenUrl", "ToAssistant" };

            // ─── the new LibrarySpec ───
            var components = new OuiObject();
            foreach (var comp in byName.Select(kv => kv.Value))
            {
                var signature = comp.Signature ?? Signature.ForComponent(comp.Name, comp.Def, comp.Bindable, actionNames);
                var entry = new OuiObject { ["signature"] = signature };
                if (comp.Description != null) entry["description"] = comp.Description;
                components[comp.Name] = entry;
            }

            var result = new OuiObject();
            if (spec["root"] is string root) result["root"] = root;
            result["components"] = components;
            if (spec["componentGroups"] is OuiList groups)
            {
                var kept = new OuiList();
                foreach (var g in groups.OfType<OuiObject>())
                {
                    var copy = (OuiObject)Clone(g);
                    if (copy["components"] is OuiList names)
                    {
                        var left = new OuiList(names.Where(n => !(n is string s && removed.Contains(s))));
                        if (left.Count == 0) continue;
                        copy["components"] = left;
                    }
                    kept.Add(copy);
                }
                result["componentGroups"] = kept;
            }
            var functionSpecs = new OuiObject();
            foreach (var kv in functionSchemas)
            {
                var f = (OuiObject)kv.Value;
                functionSpecs[kv.Key] = CallSpec(Signature.ForCall(kv.Key, f["params"] as OuiObject, f["returns"], actionNames), f["description"] as string);
            }
            var actionSpecs = new OuiObject();
            foreach (var kv in actionSchemas)
            {
                var a = (OuiObject)kv.Value;
                actionSpecs[kv.Key] = CallSpec(Signature.ForCall(kv.Key, a["params"] as OuiObject, null, actionNames), a["description"] as string);
            }
            if (functionSpecs.Count > 0) result["functions"] = functionSpecs;
            if (actionSpecs.Count > 0) result["actions"] = actionSpecs;

            // schema: zod's combined object, $defs in depth-first first-use order
            var properties = new OuiObject();
            var required = new OuiList();
            foreach (var name in byName.Keys)
            {
                properties[name] = new OuiObject { ["$ref"] = RefPrefix + name };
                required.Add(name);
            }
            var defsByName = new Dictionary<string, object>();
            foreach (var kv in baseDefs) defsByName[kv.Key] = kv.Value;
            foreach (var kv in actionSchemas)
                if (!defsByName.ContainsKey(kv.Key)) defsByName[kv.Key] = ActionDef(kv.Key, ((OuiObject)kv.Value)["params"]);
            if (!defsByName.ContainsKey("ActionExpression")) defsByName["ActionExpression"] = Json.Parse(ActionExpressionJson);
            if (!defsByName.ContainsKey("OpenUrl")) defsByName["OpenUrl"] = Json.Parse(OpenUrlJson);
            if (!defsByName.ContainsKey("ToAssistant")) defsByName["ToAssistant"] = Json.Parse(ToAssistantJson);
            foreach (var comp in byName.Select(kv => kv.Value)) defsByName[comp.Name] = comp.Def;
            foreach (var name in removed) if (!byName.ContainsKey(name)) defsByName.Remove(name);

            var defs = new OuiObject();
            var seen = new HashSet<string>();
            void Walk(object node)
            {
                if (node is OuiList list)
                {
                    foreach (var item in list) Walk(item);
                    return;
                }
                if (!(node is OuiObject obj)) return;
                if (obj["$ref"] is string reference && reference.StartsWith(RefPrefix, StringComparison.Ordinal))
                {
                    var name = reference.Substring(RefPrefix.Length);
                    if (seen.Add(name) && defsByName.TryGetValue(name, out var def))
                    {
                        defs[name] = Clone(def);
                        Walk(def);
                    }
                    return;
                }
                foreach (var kv in obj) Walk(kv.Value);
            }
            Walk(properties);

            var schema = new OuiObject
            {
                ["$schema"] = baseSchema["$schema"] as string ?? SchemaUri,
                ["type"] = "object",
                ["properties"] = properties,
                ["required"] = required,
                ["additionalProperties"] = false,
                ["$defs"] = defs,
            };
            if (functionSchemas.Count > 0) schema["functions"] = functionSchemas;
            if (actionSchemas.Count > 0) schema["actions"] = actionSchemas;
            result["schema"] = schema;

            var renderers = new Dictionary<string, object>();
            foreach (var comp in byName.Select(kv => kv.Value))
                if (comp.Renderer != null) renderers[comp.Name] = comp.Renderer;

            var library = Library.FromSpec(result, renderers);
            foreach (var kv in baseLib.Functions)
                if (kv.Value.Fn != null && library.Functions.ContainsKey(kv.Key)) library.RegisterFunction(kv.Key, kv.Value.Fn);
            foreach (var f in functions)
                if (f.Fn != null) library.RegisterFunction(f.Name, f.Fn);
            return library;
        }

        private static void CheckComponentName(string name)
        {
            if (string.IsNullOrEmpty(name) || !char.IsUpper(name[0]) || !name.All(c => char.IsLetterOrDigit(c) || c == '_'))
                throw Fail("Component name \"" + name + "\" must start with an uppercase letter and contain only letters, digits and _.");
            if (Reserved.Contains(name) || Builtins.IsBuiltin(name))
                throw Fail("Component \"" + name + "\" uses a reserved or built-in name. Rename it.");
        }

        private static Comp FromDefinition(ComponentDefinition d)
        {
            var src = d.Props ?? new OuiObject();
            var def = new OuiObject
            {
                ["type"] = "object",
                ["properties"] = Clone(src["properties"] as OuiObject ?? new OuiObject()),
            };
            if (src["required"] is OuiList req && req.Count > 0) def["required"] = Clone(req);
            def["additionalProperties"] = src.ContainsKey("additionalProperties") ? Clone(src["additionalProperties"]) : false;
            foreach (var kv in src)
                if (!def.ContainsKey(kv.Key) && kv.Key != "description" && kv.Key != "$schema") def[kv.Key] = Clone(kv.Value);
            var description = d.Description ?? src["description"] as string;
            if (description != null) def["description"] = description;
            return new Comp
            {
                Name = d.Name,
                Def = def,
                Description = description,
                Signature = null,
                Bindable = d.Bindable,
                Renderer = d.Renderer,
            };
        }

        private static OuiObject CallParams(OuiObject p)
        {
            var copy = (OuiObject)Clone(p ?? new OuiObject { ["type"] = "object", ["properties"] = new OuiObject() });
            copy.Remove("$schema");
            return copy;
        }

        private static OuiObject CallSpec(string signature, string description)
        {
            var o = new OuiObject { ["signature"] = signature };
            if (description != null) o["description"] = description;
            return o;
        }

        // defineAction's ref: {type: literal(name), params}
        private static OuiObject ActionDef(string name, object parameters) => new OuiObject
        {
            ["type"] = "object",
            ["properties"] = new OuiObject
            {
                ["type"] = new OuiObject { ["type"] = "string", ["const"] = name },
                ["params"] = Clone(parameters),
            },
            ["required"] = new OuiList { "type", "params" },
            ["additionalProperties"] = false,
        };

        private static string RefName(object node) =>
            node is OuiObject o && o["$ref"] is string r && r.StartsWith(RefPrefix, StringComparison.Ordinal) ? r.Substring(RefPrefix.Length) : null;

        // children: z.array(z.union([Text.ref, Image.ref])) -> that union
        private static OuiObject SlotUnion(object schema, HashSet<string> nameOf)
        {
            if (!(schema is OuiObject node)) return null;
            node = Signature.UnwrapNullable(node);
            if (node["type"] as string == "array") return SlotUnion(node["items"], nameOf);
            var options = Signature.UnionOptions(node);
            return options != null && options.Any(o => RefName(o) is string n && nameOf.Contains(n)) ? node : null;
        }

        private static string ResolveSlot(string slot, string name, List<string> slots, OrderedMap<Comp> byName)
        {
            if (slots.Contains(slot)) return slot;
            var parent = slot.Split('.')[0];
            var candidates = slots.Where(s => s.StartsWith(parent + ".", StringComparison.Ordinal)).ToList();
            if (slot.IndexOf('.') < 0 && candidates.Count == 1) return candidates[0];
            var what = "Slot \"" + slot + "\" for \"" + name + "\"";
            if (!byName.ContainsKey(parent)) throw Fail(what + ": \"" + parent + "\" is not in the library.");
            if (candidates.Count == 0)
                throw Fail(what + ": \"" + parent + "\" has no content slot. A content slot is a prop whose type is a union of components, or an optional or array of such a union; a single component type (z.array(A.ref), A.ref.optional()) is not one. Declare the prop as a union, such as z.array(z.union([A.ref, B.ref])).");
            throw Fail(what + " must be one content slot. Candidates: " + string.Join(", ", candidates) + ".");
        }

        // z.array(z.union([Text, Frame])) with Frame removed -> z.array(z.union([Text])); edits in place
        private static bool Rebind(object node, string path, OuiObject slotUnion, List<string> added,
            HashSet<string> nameOf, HashSet<string> removed)
        {
            bool changed = false;
            if (node is OuiList list)
            {
                foreach (var item in list) changed |= Rebind(item, path, slotUnion, added, nameOf, removed);
                return changed;
            }
            if (!(node is OuiObject obj)) return false;

            var refName = RefName(obj);
            if (refName != null)
            {
                if (nameOf.Contains(refName) && removed.Contains(refName))
                    throw Fail("Cannot remove \"" + refName + "\": it is the only type allowed in " + path + ".");
                return false;
            }

            var options = Signature.UnionOptions(obj);
            bool holdsComponents = options != null && options.Any(o => RefName(o) is string n && nameOf.Contains(n));
            foreach (var key in obj.Keys.ToList())
            {
                if (holdsComponents && (key == "anyOf" || key == "oneOf")) continue;
                changed |= Rebind(obj[key], path, slotUnion, added, nameOf, removed);
            }
            if (holdsComponents)
            {
                var kept = new OuiList();
                foreach (var o in options)
                {
                    var n = RefName(o);
                    if (n != null && removed.Contains(n)) continue;
                    if (n == null) changed |= Rebind(o, path, slotUnion, added, nameOf, removed);
                    kept.Add(o);
                }
                var extra = ReferenceEquals(obj, slotUnion) && added != null
                    ? added.Where(a => !kept.Any(k => RefName(k) == a)).ToList()
                    : new List<string>();
                if (kept.Count == 0 && extra.Count == 0)
                    throw Fail("Cannot remove \"" + RefName(options[0]) + "\": it is the only type allowed in " + path + ".");
                foreach (var a in extra) kept.Add(new OuiObject { ["$ref"] = RefPrefix + a });
                if (kept.Count != options.Count || extra.Count > 0)
                {
                    obj[obj.ContainsKey("anyOf") ? "anyOf" : "oneOf"] = kept;
                    changed = true;
                }
            }
            return changed;
        }

        /// <summary>Deep copy of a JSON value.</summary>
        internal static object Clone(object value)
        {
            switch (value)
            {
                case OuiObject o:
                    var copy = new OuiObject();
                    foreach (var kv in o) copy[kv.Key] = Clone(kv.Value);
                    return copy;
                case OuiList l:
                    return new OuiList(l.Select(Clone));
                default:
                    return value;
            }
        }
    }
}
