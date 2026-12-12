// Port of lang-core/src/parser/cloud-config.ts @ d347e54.
using System;
using System.Linq;

namespace OpenUI.Lang
{
    /// <summary>
    /// OpenUI Cloud's managed config block: <c>generateSystemPrompt({ cloud: true, library, promptOptions, instructions })</c>.
    /// The Gateway assembles the prompt server-side from this block.
    /// </summary>
    public static class CloudConfig
    {
        /// <summary>Request-direction config block header. The trailing newline is part of the wire contract.</summary>
        public const string Marker = "]]>openui:config\n";

        /// <summary>Wire pin for Cloud's built-in chat library, used when no library is given.</summary>
        public const string ChatLibraryVersion = "0.1.0";

        /// <summary>
        /// The config block for <paramref name="librarySpec"/> (null: Cloud's built-in library). Only
        /// <c>examples</c>, <c>preamble</c> and <c>additionalRules</c> of the options reach the wire.
        /// Throws when the library fails <see cref="ValidateLibrary.Validate"/>.
        /// </summary>
        public static string Generate(OuiObject librarySpec, PromptOptions options = null, string instructions = null)
        {
            OuiObject config;
            var picked = PickCloudPromptOptions(options);
            if (librarySpec != null)
            {
                var issues = ValidateLibrary.Validate(librarySpec);
                if (issues.Count > 0)
                    throw new InvalidOperationException("[generateSystemPrompt] Invalid library: " + string.Join(" ", issues.Select(i => i.Message)));
                var chatLibrary = new OuiObject();
                foreach (var kv in librarySpec)
                    if (kv.Key != "components") chatLibrary[kv.Key] = kv.Value;
                config = new OuiObject { ["chatLibrary"] = chatLibrary };
                if (picked != null) config["systemPromptOptions"] = picked;
            }
            else
            {
                if (picked != null)
                    throw new InvalidOperationException("[generateSystemPrompt] promptOptions requires a library — the built-in library ignores it.");
                config = new OuiObject { ["libraryVersion"] = ChatLibraryVersion };
            }

            var block = Marker + Json.Stringify(config);
            return !string.IsNullOrEmpty(instructions) ? block + "\n" + instructions : block;
        }

        private static OuiObject PickCloudPromptOptions(PromptOptions options)
        {
            if (options == null) return null;
            var picked = new OuiObject();
            if (options.Examples != null) picked["examples"] = new OuiList(options.Examples);
            if (!string.IsNullOrEmpty(options.Preamble)) picked["preamble"] = options.Preamble;
            if (options.AdditionalRules != null) picked["additionalRules"] = new OuiList(options.AdditionalRules);
            return picked.Count > 0 ? picked : null;
        }
    }
}
