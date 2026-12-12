// Port of lang-core/src/parser/enrich-errors.ts @ d347e54
using System.Collections.Generic;

namespace OpenUI.Lang
{
    public static class EnrichErrorsUtil
    {
        /// <summary>Build a signature hint like "Header(title*, subtitle, icon)" from a JSON schema.</summary>
        private static string BuildSignatureHint(string componentName, OuiObject schema)
        {
            if (!(schema?["properties"] is OuiObject props)) return null;
            var required = new HashSet<string>();
            if (schema["required"] is OuiList req)
                foreach (var r in req)
                    if (r is string s) required.Add(s);
            var parts = new List<string>();
            foreach (var kv in props) parts.Add(required.Contains(kv.Key) ? kv.Key + "*" : kv.Key);
            return "Signature: " + componentName + "(" + string.Join(", ", parts) + ") — * marks required";
        }

        /// <summary>Convert parser ValidationErrors into OpenUIErrors with hints.</summary>
        public static List<OpenUIError> EnrichErrors(List<ValidationError> validationErrors, OuiObject schema, IList<string> componentNames)
        {
            var result = new List<OpenUIError>();
            var defs = schema?["$defs"] as OuiObject;
            foreach (var ve in validationErrors)
            {
                var error = new OpenUIError
                {
                    Source = OpenUIErrorSources.Parser,
                    Code = ve.Code,
                    Message = ve.Message,
                    Component = ve.Component,
                    Path = string.IsNullOrEmpty(ve.Path) ? null : ve.Path,
                    StatementId = ve.StatementId,
                    IsWarning = ve.IsWarning,
                };
                if (ve.Code == "unknown-component" && componentNames != null && componentNames.Count > 0)
                    error.Hint = "Available components: " + string.Join(", ", componentNames);
                else if (ve.Code == "missing-required" || ve.Code == "null-required")
                    error.Hint = BuildSignatureHint(ve.Component, defs?[ve.Component ?? ""] as OuiObject);
                else if (ve.Code == "inline-reserved")
                    error.Hint = "Declare as a top-level statement: myVar = " + ve.Component + "(...)";
                result.Add(error);
            }
            return result;
        }
    }
}
