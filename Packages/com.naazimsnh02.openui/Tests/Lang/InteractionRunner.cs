// Port of lang-core/src/runtime/renderer/__tests__/conformance.interactions.test.ts @ d347e54:
// the interactions.json part of the conformance cases, run headlessly through OpenUISession with
// test renderers for Form, Input and Button (as react-lang's runner registers them).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace OpenUI.Lang.Tests
{
    public static class InteractionRunner
    {
        private sealed class Handlers
        {
            public readonly Dictionary<string, Func<Task>> Clicks = new Dictionary<string, Func<Task>>();
            public readonly Dictionary<string, Action<string>> Inputs = new Dictionary<string, Action<string>>();
        }

        /// <summary>
        /// Walk the evaluated tree as the test renderers render it: Form renders its children under
        /// its name, Input and Button register handlers by statement id, any other component renders
        /// all its props.
        /// </summary>
        private static Handlers HandlersOf(OpenUISession session, ElementNode root)
        {
            var handlers = new Handlers();
            void Visit(object value, string formName)
            {
                if (value is OuiList list)
                {
                    foreach (var item in list) Visit(item, formName);
                    return;
                }
                if (!(value is ElementNode node)) return;
                var p = node.Props;
                var id = node.StatementId;
                switch (node.TypeName)
                {
                    case "Form":
                        Visit(p["children"], p["name"] as string);
                        return;
                    case "Input":
                    {
                        // useStateField: a bound $variable takes the plain value, a form field its componentType
                        var name = p["name"] as string;
                        var field = session.Field(name, p["value"], null, formName);
                        if (id != null)
                            handlers.Inputs[id] = text =>
                            {
                                if (field.IsBound) field.SetValue(text);
                                else session.SetFieldValue(formName, "input", name, text);
                            };
                        return;
                    }
                    case "Button":
                        if (id != null)
                            handlers.Clicks[id] = () => session.TriggerAction(p["label"] as string, formName, p["action"]);
                        return;
                    default:
                        foreach (var kv in p) Visit(kv.Value, formName);
                        return;
                }
            }
            Visit(root, null);
            return handlers;
        }

        /// <summary>A JSON round trip, as the reference runner's <c>json()</c>.</summary>
        private static object Json1(object v) => v == null ? null : Json.Parse(Json.Stringify(v));

        private static bool Same(object a, object b) => Json.DeepEquals(Json1(a), Json1(b));

        private static string Str(object v) => Json.Stringify(v);

        public static OuiObject EventToData(ActionEvent e)
        {
            var o = new OuiObject
            {
                ["type"] = e.Type,
                ["params"] = e.Params,
                ["humanFriendlyMessage"] = e.HumanFriendlyMessage,
            };
            if (e.FormState != null) o["formState"] = e.FormState;
            if (e.FormName != null) o["formName"] = e.FormName;
            return o;
        }

        public static List<string> Run(string caseDir, Library library)
        {
            var program = File.ReadAllText(Path.Combine(caseDir, "input.oui"), Encoding.UTF8).Replace("\r\n", "\n");
            var spec = (OuiObject)Json.Parse(File.ReadAllText(Path.Combine(caseDir, "interactions.json"), Encoding.UTF8));
            return Run(program, spec, library);
        }

        public static List<string> Run(string program, OuiObject spec, Library library)
        {
            var steps = ((OuiList)spec["interactions"]).Cast<OuiObject>().ToList();
            var expected = (OuiObject)spec["expected"];

            var events = new List<OuiObject>();
            var toolCalls = new List<OuiObject>();
            var tools = new FunctionToolProvider();
            void SetTool(string name, object result)
            {
                tools.Register(name, args =>
                {
                    toolCalls.Add(new OuiObject { ["tool"] = name, ["args"] = Json1(args) });
                    return Task.FromResult(Json1(result));
                });
            }

            // Tool steps before the first user step apply before the program mounts.
            int i = 0;
            for (; i < steps.Count && steps[i].ContainsKey("tool"); i++) SetTool((string)steps[i]["tool"], steps[i]["result"]);

            var diffs = new List<string>();
            // No synchronization context: continuations run on the session's own queue, deterministically.
            var previous = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(null);
            var session = new OpenUISession(library, new SessionOptions { Tools = tools });
            try
            {
                session.ActionTriggered += e => events.Add(EventToData(e));
                session.SetResponse(program, false);
                for (; i < steps.Count; i++)
                {
                    var s = steps[i];
                    if (s.ContainsKey("tool"))
                    {
                        SetTool((string)s["tool"], s["result"]);
                        continue;
                    }
                    var handlers = HandlersOf(session, session.Root);
                    bool isType = s.ContainsKey("type");
                    string id, text = "";
                    if (isType)
                    {
                        var pair = (OuiList)s["type"];
                        id = (string)pair[0];
                        text = (string)pair[1];
                    }
                    else id = (string)s["click"];

                    if (isType && handlers.Inputs.TryGetValue(id, out var input)) input(text);
                    else if (!isType && handlers.Clicks.TryGetValue(id, out var click))
                    {
                        var task = click();
                        if (!task.IsCompleted) diffs.Add("step " + i + ": action did not settle");
                    }
                    else
                    {
                        diffs.Add("step " + i + ": nothing rendered for " + id);
                        break;
                    }
                }

                // Each expected event is compared on the keys it lists; null means absent or null.
                var want = (expected["events"] as OuiList ?? new OuiList()).Cast<OuiObject>().ToList();
                bool eventsOk = want.Count == events.Count &&
                                want.Select((w, k) => w.All(kv => Same(kv.Value, events[k][kv.Key]))).All(x => x);
                if (!eventsOk) diffs.Add("events: expected " + Str(new OuiList(want)) + ", got " + Str(new OuiList(events)));
                if (expected["state"] is OuiObject state)
                {
                    foreach (var kv in state)
                    {
                        var got = session.Store.Get(kv.Key);
                        if (!Same(kv.Value, got)) diffs.Add("state " + kv.Key + ": expected " + Str(kv.Value) + ", got " + Str(got));
                    }
                }
                // Consecutive identical calls count once.
                var calls = new OuiList(toolCalls.Where((c, k) => k == 0 || !Same(c, toolCalls[k - 1])));
                if (expected.ContainsKey("toolCalls") && !Same(expected["toolCalls"], calls))
                    diffs.Add("toolCalls: expected " + Str(expected["toolCalls"]) + ", got " + Str(calls));
                foreach (var e in session.Errors)
                    if (e.Source == OpenUIErrorSources.Runtime) diffs.Add("runtime error: " + e.Code + " " + e.Message);
            }
            finally
            {
                session.Dispose();
                SynchronizationContext.SetSynchronizationContext(previous);
            }
            return diffs;
        }
    }
}
