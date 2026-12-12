// Port of lang-core/src/parser/validate-library.ts @ d347e54 (validateChatLibrary).
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace OpenUI.Lang
{
    /// <summary>One structural problem in a LibrarySpec.</summary>
    public sealed class LibraryIssue
    {
        /// <summary>invalid-shape, root-not-found, unresolved-ref, unknown-group-component or invalid-required.</summary>
        public string Code;
        public string Message;
        /// <summary>e.g. "$defs/Card/properties/children/items".</summary>
        public string Path;

        public override string ToString() => Code + ": " + Message;
    }

    /// <summary>Structural validation of a LibrarySpec: every issue in one pass (empty = valid).</summary>
    public static class ValidateLibrary
    {
        private static readonly Regex RefPattern = new Regex(@"^#/\$defs/(.+)$", RegexOptions.CultureInvariant);

        public static List<LibraryIssue> Validate(OuiObject library)
        {
            var issues = new List<LibraryIssue>();
            if (library == null)
            {
                issues.Add(new LibraryIssue { Code = "invalid-shape", Message = "chatLibrary must be an object." });
                return issues;
            }

            var hasRoot = library.TryGetValue("root", out var root);
            if (hasRoot && root != null && !(root is string rs && rs.Length > 0))
            {
                issues.Add(new LibraryIssue
                {
                    Code = "invalid-shape", Path = "root",
                    Message = "chatLibrary.root, when present, must be a non-empty string.",
                });
            }

            if (!(library["schema"] is OuiObject schema))
            {
                issues.Add(new LibraryIssue
                {
                    Code = "invalid-shape", Path = "schema",
                    Message = "chatLibrary.schema must be an object with a $defs map of component schemas.",
                });
                return issues;
            }

            if (!(schema["$defs"] is OuiObject defs) || defs.Count == 0)
            {
                issues.Add(new LibraryIssue
                {
                    Code = "invalid-shape", Path = "schema/$defs",
                    Message = "chatLibrary.schema.$defs must be a non-empty object keyed by component name.",
                });
                return issues;
            }

            var defNames = new HashSet<string>(defs.Keys);
            if (root is string r && r.Length > 0 && !defNames.Contains(r))
            {
                issues.Add(new LibraryIssue
                {
                    Code = "root-not-found", Path = "root",
                    Message = "Root component \"" + r + "\" was not found in schema.$defs. Available components: " + string.Join(", ", defs.Keys) + ".",
                });
            }

            foreach (var kv in defs)
            {
                var defPath = "$defs/" + kv.Key;
                if (!(kv.Value is OuiObject def))
                {
                    issues.Add(new LibraryIssue { Code = "invalid-shape", Path = defPath, Message = defPath + " must be an object component schema." });
                    continue;
                }
                var hasProps = def.TryGetValue("properties", out var properties);
                if (hasProps && properties != null && !(properties is OuiObject))
                {
                    issues.Add(new LibraryIssue
                    {
                        Code = "invalid-shape", Path = defPath + "/properties",
                        Message = defPath + "/properties must be an object.",
                    });
                }

                if (def.TryGetValue("required", out var required) && required != null)
                {
                    if (!(required is OuiList list) || list.Any(x => !(x is string)))
                    {
                        issues.Add(new LibraryIssue
                        {
                            Code = "invalid-required", Path = defPath + "/required",
                            Message = defPath + "/required must be an array of property names.",
                        });
                    }
                    else
                    {
                        var keys = new HashSet<string>((properties as OuiObject)?.Keys ?? new List<string>());
                        foreach (string name in list)
                        {
                            if (keys.Contains(name)) continue;
                            issues.Add(new LibraryIssue
                            {
                                Code = "invalid-required", Path = defPath + "/required",
                                Message = defPath + " lists required property \"" + name + "\" that is not in properties.",
                            });
                        }
                    }
                }

                CollectRefIssues(properties, defPath + "/properties", defNames, issues);
            }

            if (library["componentGroups"] is OuiList groups)
            {
                foreach (var g in groups)
                {
                    if (!(g is OuiObject group) || !(group["name"] is string groupName) || !(group["components"] is OuiList comps))
                    {
                        issues.Add(new LibraryIssue
                        {
                            Code = "invalid-shape", Path = "componentGroups",
                            Message = "Each componentGroups entry must be {name: string, components: string[], notes?: string[]}.",
                        });
                        continue;
                    }
                    foreach (var c in comps)
                    {
                        if (c is string cs && defNames.Contains(cs)) continue;
                        issues.Add(new LibraryIssue
                        {
                            Code = "unknown-group-component", Path = "componentGroups",
                            Message = "Component group \"" + groupName + "\" references unknown component \"" + Ecma.ToJsString(c) + "\".",
                        });
                    }
                }
            }
            return issues;
        }

        private static void CollectRefIssues(object node, string path, HashSet<string> defNames, List<LibraryIssue> issues)
        {
            if (node is OuiList list)
            {
                for (int i = 0; i < list.Count; i++) CollectRefIssues(list[i], path + "/" + i, defNames, issues);
                return;
            }
            if (!(node is OuiObject obj)) return;
            if (obj["$ref"] is string reference)
            {
                var m = RefPattern.Match(reference);
                if (!m.Success || !defNames.Contains(m.Groups[1].Value))
                {
                    issues.Add(new LibraryIssue
                    {
                        Code = "unresolved-ref", Path = path,
                        Message = "Unresolvable $ref \"" + reference + "\" at " + path + " — refs must be \"#/$defs/<name>\" pointing at a component in $defs.",
                    });
                }
            }
            foreach (var kv in obj)
            {
                if (kv.Key == "$ref") continue;
                CollectRefIssues(kv.Value, path + "/" + kv.Key, defNames, issues);
            }
        }
    }
}
