using System;
using System.Collections.Generic;

namespace NeonOutpost
{
    /// <summary>One thing the player (or the game) asks the quartermaster, with its recorded answer's slug.</summary>
    public sealed class QuartermasterRequest
    {
        public QuartermasterRequest(string slug, string title, string prompt, bool systemEvent, params string[] keywords)
        {
            Slug = slug;
            Title = title;
            Prompt = prompt;
            IsSystemEvent = systemEvent;
            Keywords = keywords ?? Array.Empty<string>();
        }

        public string Slug { get; }
        public string Title { get; }

        /// <summary>The user message sent to the model.</summary>
        public string Prompt { get; }

        /// <summary>True when the game, not the player, raises it (the red alert).</summary>
        public bool IsSystemEvent { get; }

        public IReadOnlyList<string> Keywords { get; }

        /// <summary>The short line shown in the comms box (the system event shows its headline only).</summary>
        public string Display => IsSystemEvent ? "[OUTPOST ALERT] Unidentified craft inbound" : Prompt;

        public static readonly QuartermasterRequest Briefing = new QuartermasterRequest("briefing", "Mission briefing",
            "Brief me on tonight's salvage run: the objective, threat level and weather, the crew on shift as a table, and tags for the key conditions.",
            false, "brief", "mission", "run", "objective", "crew", "weather");

        public static readonly QuartermasterRequest Loadout = new QuartermasterRequest("loadout", "Drone loadout",
            "Set up RAVEN-1's loadout as a form: hull paint (select), thrust (slider), floodlights and shield (switches) and cargo modules (checkboxes). Paint is required. Submitting should apply the loadout and launch the drone.",
            false, "loadout", "drone", "configure", "paint", "launch", "equip", "setup", "set up");

        public static readonly QuartermasterRequest Telemetry = new QuartermasterRequest("telemetry", "Live telemetry",
            "RAVEN-1 is airborne. Show a live telemetry dashboard that refreshes every second: altitude and speed over time as charts, plus battery, hull, signal and thruster temperature.",
            false, "telemetry", "altitude", "speed", "battery", "status", "dashboard", "flight");

        public static readonly QuartermasterRequest Alert = new QuartermasterRequest("alert", "Red alert",
            "[OUTPOST SYSTEM EVENT] Proximity alarm: an unidentified craft is inbound from the north ridge, range 4.2 km and closing fast. RAVEN-1 is still airborne. Alert the pilot with the threat details and give one-tap responses: raise the shield dome, and recall the drone.",
            true, "alert", "alarm", "threat", "shield", "hostile", "intruder");

        /// <summary>The demo's conversation, in order. Fixtures were recorded with this history.</summary>
        public static readonly IReadOnlyList<QuartermasterRequest> Script = new[] { Briefing, Loadout, Telemetry, Alert };

        /// <summary>The scripted request that best matches typed text (keyword score), or null.</summary>
        public static QuartermasterRequest Match(string text)
        {
            var q = (text ?? string.Empty).ToLowerInvariant();
            QuartermasterRequest best = null;
            int bestScore = 0;
            foreach (var r in Script)
            {
                int score = 0;
                foreach (var k in r.Keywords)
                    if (q.Contains(k)) score++;
                if (score > bestScore)
                {
                    best = r;
                    bestScore = score;
                }
            }
            return best;
        }
    }
}
