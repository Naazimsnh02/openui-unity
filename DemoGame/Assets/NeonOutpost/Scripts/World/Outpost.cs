using System.Collections.Generic;
using UnityEngine;

namespace NeonOutpost
{
    /// <summary>
    /// The built set and the handles gameplay needs: where the pad and terminal are, the neon that turns
    /// red during an alert, the alert beacons and the shield dome.
    /// </summary>
    public sealed class Outpost
    {
        public Transform Root;
        public Vector3 PadCenter;
        public float PadTop;
        public Transform TerminalScreen;   // the quad's parent: +Z faces the viewer
        public Vector2 TerminalScreenSize; // metres
        public Transform Hologram;
        public Light MoonLight;
        public ReflectionProbe Probe;
        public Shield Shield;
        public readonly List<Neon> Neons = new List<Neon>();
        public readonly List<Light> AccentLights = new List<Light>();
        public readonly List<Transform> Beacons = new List<Transform>();
        public readonly List<Light> BeaconLights = new List<Light>();
        public readonly List<Blinker> Blinkers = new List<Blinker>();

        /// <summary>An emissive material that follows the alert color.</summary>
        public sealed class Neon
        {
            public Material Material;
            public Color Base; // HDR
        }

        /// <summary>A light or emissive object that blinks on a fixed period.</summary>
        public sealed class Blinker
        {
            public Material Material;
            public Color On;
            public Light Light;
            public float LightIntensity;
            public float Period = 1.4f;
            public float Phase;
            public float Duty = 0.18f;
        }
    }
}
