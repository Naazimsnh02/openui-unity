// Port of lang-core/src/runtime/toolProvider.ts and renderer/tools.ts @ d347e54 (MCP transport left out)
using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace OpenUI.Lang
{
    /// <summary>Thrown by a tool provider that has no handler for a tool; the session reports <c>tool-not-found</c>.</summary>
    public sealed class ToolNotFoundException : Exception
    {
        public ToolNotFoundException(string toolName, IReadOnlyList<string> availableTools = null)
            : base("[openui] No handler for tool \"" + toolName + "\". Available: " +
                   (availableTools != null && availableTools.Count > 0 ? string.Join(", ", availableTools) : "(none)"))
        {
            ToolName = toolName;
            AvailableTools = availableTools ?? Array.Empty<string>();
        }

        public string ToolName { get; }
        public IReadOnlyList<string> AvailableTools { get; }
    }

    /// <summary>A tool that reported an error in its result (an MCP <c>isError</c> envelope); the session reports <c>mcp-error</c>.</summary>
    public sealed class ToolResultException : Exception
    {
        public ToolResultException(string toolErrorText) : base(toolErrorText)
        {
            ToolErrorText = toolErrorText;
        }

        public string ToolErrorText { get; }
    }

    /// <summary>A function map of tools: <c>name -> async (args) => result</c>.</summary>
    public sealed class FunctionToolProvider : IToolProvider
    {
        private readonly Dictionary<string, Func<OuiObject, CancellationToken, Task<object>>> _tools =
            new Dictionary<string, Func<OuiObject, CancellationToken, Task<object>>>(StringComparer.Ordinal);
        private readonly List<string> _order = new List<string>();

        /// <summary>Asked for tools this map has no handler for; null reports tool-not-found.</summary>
        public IToolProvider Fallback { get; set; }

        public int Count => _tools.Count;

        public FunctionToolProvider Register(string name, Func<OuiObject, CancellationToken, Task<object>> tool)
        {
            if (string.IsNullOrEmpty(name)) throw new ArgumentException("Tool name is required.", nameof(name));
            if (tool == null) throw new ArgumentNullException(nameof(tool));
            if (!_tools.ContainsKey(name)) _order.Add(name);
            _tools[name] = tool;
            return this;
        }

        public FunctionToolProvider Register(string name, Func<OuiObject, Task<object>> tool)
        {
            if (tool == null) throw new ArgumentNullException(nameof(tool));
            return Register(name, (args, _) => tool(args));
        }

        public bool Remove(string name)
        {
            _order.Remove(name);
            return _tools.Remove(name);
        }

        public bool Has(string name) => name != null && _tools.ContainsKey(name);

        public Task<object> CallAsync(string tool, OuiObject args, CancellationToken ct)
        {
            if (tool != null && _tools.TryGetValue(tool, out var fn)) return fn(args ?? new OuiObject(), ct);
            if (Fallback != null) return Fallback.CallAsync(tool, args, ct);
            return Task.FromException<object>(new ToolNotFoundException(tool, _order.ToArray()));
        }
    }

    /// <summary>Converts host values into the OpenUI value model (see Parsing/Types.cs).</summary>
    public static class ValueModel
    {
        /// <summary>
        /// Numbers become double, dictionaries OuiObject, other enumerables OuiList. Values already in
        /// the model are returned as is. Anything else becomes its string form.
        /// </summary>
        public static object FromHost(object value)
        {
            switch (value)
            {
                case null: return null;
                case string _:
                case bool _:
                case double _:
                case OuiObject _:
                case OuiList _:
                case ElementNode _:
                case ActionPlan _:
                case StateBinding _:
                    return value;
                case float f: return (double)f;
                case int i: return (double)i;
                case long l: return (double)l;
                case short s: return (double)s;
                case byte b: return (double)b;
                case uint ui: return (double)ui;
                case ulong ul: return (double)ul;
                case decimal m: return (double)m;
                case char c: return c.ToString();
                case Enum e: return e.ToString();
                case IDictionary<string, object> dict:
                {
                    var o = new OuiObject();
                    foreach (var kv in dict) o[kv.Key] = FromHost(kv.Value);
                    return o;
                }
                case IDictionary legacy:
                {
                    var o = new OuiObject();
                    foreach (DictionaryEntry kv in legacy) o[Convert.ToString(kv.Key, System.Globalization.CultureInfo.InvariantCulture)] = FromHost(kv.Value);
                    return o;
                }
                case IEnumerable seq:
                {
                    var list = new OuiList();
                    foreach (var item in seq) list.Add(FromHost(item));
                    return list;
                }
                default:
                    return Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture);
            }
        }
    }
}
