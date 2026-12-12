// Port of lang-core/src/runtime/renderer/errors.ts @ d347e54 (render errors stay in the view's NodeTree)
using System.Collections.Generic;
using System.Text;

namespace OpenUI.Lang
{
    /// <summary>
    /// Collects a session's errors in upstream order (parser failure, parse-failed, validation,
    /// runtime, query and mutation) and reports a list only when it differs from the last one.
    /// While streaming the list is cleared, not reported.
    /// </summary>
    public sealed class ErrorReporter
    {
        private static readonly IReadOnlyList<OpenUIError> None = new List<OpenUIError>();
        private string _lastKey = "";

        public IReadOnlyList<OpenUIError> Current { get; private set; } = None;

        /// <summary>Returns true (and updates <see cref="Current"/>) when the list changed.</summary>
        public bool Report(bool isStreaming, string program, ParseResult result, Library library,
            OpenUIError parseError, IReadOnlyList<OpenUIError> runtimeErrors, IReadOnlyList<OpenUIError> queryErrors)
        {
            if (isStreaming)
            {
                // Clear stale errors so correction-loop consumers get a clean signal while the next answer streams.
                if (_lastKey == "") return false;
                _lastKey = "";
                Current = None;
                return true;
            }

            var errors = new List<OpenUIError>();
            if (parseError != null) errors.Add(parseError);

            // A missing or unusable entry is reported by the parser as no-root.
            if (!string.IsNullOrEmpty(program) && (result == null || result.StatementCount == 0) && parseError == null)
            {
                errors.Add(new OpenUIError
                {
                    Source = OpenUIErrorSources.Parser,
                    Code = "parse-failed",
                    Message = "Response could not be parsed as valid openui-lang",
                    Hint = "The entire response must be valid openui-lang code starting with root = " + (library?.Root ?? "Root") + "(...)",
                });
            }

            if (result != null && result.Errors.Count > 0)
                errors.AddRange(EnrichErrorsUtil.EnrichErrors(result.Errors, library?.Schema, library != null ? new List<string>(library.ComponentNames) : null));
            if (runtimeErrors != null) errors.AddRange(runtimeErrors);
            if (queryErrors != null) errors.AddRange(queryErrors);

            var key = ListKey(errors);
            if (key == _lastKey) return false;
            _lastKey = key;
            Current = errors.Count == 0 ? None : errors;
            return true;
        }

        public void Clear()
        {
            _lastKey = "";
            Current = None;
        }

        private static string ListKey(List<OpenUIError> errors)
        {
            if (errors.Count == 0) return "";
            var sb = new StringBuilder();
            foreach (var e in errors) sb.Append(Key(e)).Append('\n');
            return sb.ToString();
        }

        /// <summary>A string that differs whenever any field of the error differs.</summary>
        public static string Key(OpenUIError e)
        {
            if (e == null) return "null";
            return Json.Stringify(new OuiList
            {
                e.Source, e.Code, e.Message, e.StatementId, e.Component, e.Path, e.ToolName, e.Hint, e.IsWarning,
            });
        }
    }
}
