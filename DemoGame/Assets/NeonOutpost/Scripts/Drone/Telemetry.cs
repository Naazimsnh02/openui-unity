using System;
using System.Collections.Generic;
using OpenUI.Lang;
using UnityEngine;

namespace NeonOutpost
{
    /// <summary>Live flight data of the drone, sampled into a short history for charts.</summary>
    public sealed class Telemetry
    {
        public const int HistoryLength = 12;
        public const float SampleSeconds = 1f;

        public string Callsign = "RAVEN-1";
        public string Status = "DOCKED";
        public float AltitudeM;
        public float SpeedMs;
        public float BatteryPct = 98f;
        public float HullPct = 100f;
        public float SignalPct = 96f;
        public float ThrusterTempC = 21f;

        private readonly Queue<(float time, float alt, float speed)> _history = new Queue<(float, float, float)>();
        private float _nextSample;

        public void Sample(float time)
        {
            if (time < _nextSample) return;
            _nextSample = time + SampleSeconds;
            _history.Enqueue((time, AltitudeM, SpeedMs));
            while (_history.Count > HistoryLength) _history.Dequeue();
        }

        /// <summary>The result of the <c>get_drone_telemetry</c> tool.</summary>
        public OuiObject ToResult()
        {
            var history = new OuiList();
            foreach (var (time, alt, speed) in _history)
            {
                history.Add(new OuiObject
                {
                    ["t"] = "T+" + Mathf.FloorToInt(time) + "s",
                    ["altitude_m"] = Round(alt),
                    ["speed_ms"] = Round(speed),
                });
            }
            return new OuiObject
            {
                ["callsign"] = Callsign,
                ["status"] = Status,
                ["altitude_m"] = Round(AltitudeM),
                ["speed_ms"] = Round(SpeedMs),
                ["battery_pct"] = Round(BatteryPct),
                ["hull_pct"] = Round(HullPct),
                ["signal_pct"] = Round(SignalPct),
                ["thruster_temp_c"] = Round(ThrusterTempC),
                ["history"] = history,
            };
        }

        private static double Round(float v) => Math.Round(v, 1);
    }
}
