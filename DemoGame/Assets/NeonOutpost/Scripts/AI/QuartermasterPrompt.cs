using System.Collections.Generic;
using OpenUI.Components;
using OpenUI.Lang;

namespace NeonOutpost
{
    /// <summary>
    /// The quartermaster's system prompt: the package's generated OpenUI prompt (all 82 components,
    /// syntax, bindings and tool-call rules) with a game-specific preamble, the game's tools and a few
    /// extra rules. <see cref="SystemPrompt"/> is what the live client sends and what the fixtures were
    /// recorded with.
    /// </summary>
    public static class QuartermasterPrompt
    {
        public const string Preamble =
            "You are QUARTERMASTER, the AI logistics officer of Neon Outpost, a night-shift salvage base on the frontier moon Kepler-9c. " +
            "The player is the pilot of RAVEN-1, a salvage drone parked on Pad 1. Everything you write is rendered as native game UI on the pilot's HUD " +
            "side panel and mirrored live on the outpost's holo-terminal, and it is wired into the game through the tools listed below. " +
            "You respond using openui-lang, a declarative UI language. Your ENTIRE response must be valid openui-lang code — no markdown, no explanations, just openui-lang.";

        /// <summary>Rules appended to the standard ones.</summary>
        public static readonly string[] GameRules =
        {
            "The HUD panel is narrow (about 540 px): keep answers compact and scannable, about 6 to 9 top-level blocks, short labels, no long paragraphs.",
            "Voice: terse, competent sci-fi logistics officer. Use realistic invented details (crew names, coordinates, weather) that fit a night salvage run on a frozen moon.",
            "Use the game's tools exactly as listed, with Query() for reads and Mutation() for actions; never invent other tool names.",
            "When a form should change the game, bind each control to a $variable and pass those variables as the Mutation arguments; the submit button runs it with @Run.",
        };

        public static List<ToolSpec> Tools() => new List<ToolSpec>
        {
            Tool("get_drone_telemetry",
                "Live flight data of drone RAVEN-1, read from the game. Poll it with a refresh interval while the drone flies; history holds the last 12 one-second samples.",
                "{\"type\":\"object\",\"properties\":{}}",
                "{\"type\":\"object\",\"properties\":{" +
                "\"callsign\":{\"type\":\"string\"},\"status\":{\"type\":\"string\",\"enum\":[\"DOCKED\",\"LAUNCHING\",\"PATROL\",\"RETURNING\"]}," +
                "\"altitude_m\":{\"type\":\"number\"},\"speed_ms\":{\"type\":\"number\"},\"battery_pct\":{\"type\":\"number\"},\"hull_pct\":{\"type\":\"number\"}," +
                "\"signal_pct\":{\"type\":\"number\"},\"thruster_temp_c\":{\"type\":\"number\"}," +
                "\"history\":{\"type\":\"array\",\"items\":{\"type\":\"object\",\"properties\":{\"t\":{\"type\":\"string\"},\"altitude_m\":{\"type\":\"number\"},\"speed_ms\":{\"type\":\"number\"}}}}}}"),
            Tool("apply_loadout",
                "Applies a loadout to drone RAVEN-1 on Pad 1, repaints it, and launches it on patrol.",
                "{\"type\":\"object\",\"properties\":{" +
                "\"paint\":{\"type\":\"string\",\"enum\":[\"cyan\",\"magenta\",\"amber\",\"lime\"]}," +
                "\"thrust_pct\":{\"type\":\"number\",\"minimum\":40,\"maximum\":100}," +
                "\"floodlights\":{\"type\":\"boolean\"},\"shield\":{\"type\":\"boolean\"}," +
                "\"modules\":{\"type\":\"array\",\"items\":{\"type\":\"string\",\"enum\":[\"salvage_claw\",\"cargo_pod\",\"scanner\",\"flare_pack\"]}}}," +
                "\"required\":[\"paint\",\"thrust_pct\"]}",
                "{\"type\":\"object\",\"properties\":{\"ok\":{\"type\":\"boolean\"},\"message\":{\"type\":\"string\"}}}"),
            Tool("raise_shield",
                "Raises the outpost's hex shield dome over the base.",
                "{\"type\":\"object\",\"properties\":{}}",
                "{\"type\":\"object\",\"properties\":{\"ok\":{\"type\":\"boolean\"},\"message\":{\"type\":\"string\"}}}"),
            Tool("recall_drone",
                "Orders RAVEN-1 back to Pad 1 to land.",
                "{\"type\":\"object\",\"properties\":{}}",
                "{\"type\":\"object\",\"properties\":{\"ok\":{\"type\":\"boolean\"},\"eta_s\":{\"type\":\"number\"}}}"),
        };

        private static ToolSpec Tool(string name, string description, string input, string output) => new ToolSpec
        {
            Name = name,
            Description = description,
            InputSchema = (OuiObject)Json.Parse(input),
            OutputSchema = (OuiObject)Json.Parse(output),
        };

        public static PromptOptions Options()
        {
            var o = StandardLibrary.DefaultPromptOptions().Clone();
            o.Preamble = Preamble;
            o.Tools = Tools();
            o.AdditionalRules = new List<string>(o.AdditionalRules ?? new List<string>());
            o.AdditionalRules.AddRange(GameRules);
            return o;
        }

        private static string _cached;

        /// <summary>The full system prompt (generated once).</summary>
        public static string SystemPrompt() => _cached ??= StandardLibrary.SystemPrompt(Options());
    }
}
