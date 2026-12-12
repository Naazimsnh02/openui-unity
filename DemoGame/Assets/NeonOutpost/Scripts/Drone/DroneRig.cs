using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonOutpost
{
    /// <summary>
    /// RAVEN-1, the salvage drone on Pad 1: built from primitives, flown by a small state machine
    /// (docked, spool-up, lift-off, patrol, return, landing) and restyled by its loadout: hull paint,
    /// light strips, floodlights, a shield bubble and cargo modules. It also produces the telemetry
    /// that the <c>get_drone_telemetry</c> tool returns.
    /// </summary>
    public sealed class DroneRig : MonoBehaviour
    {
        public enum FlightState { Docked, Spooling, Launching, Patrol, Returning, Landing }

        private const float RestHeight = 0.36f;
        private const float HoverHeight = 7.5f;

        private Vector3 _pad;
        private float _padTop;
        private Vector3 _target;
        private Vector3 _velocity;
        private float _stateTime;
        private float _patrolTime;
        private float _rotor;     // 0..1 rotor speed
        private float _rotorAngle;
        private float _thrustVisual;
        private float _bank;

        private Material _paint;
        private readonly List<Material> _neon = new List<Material>();
        private Material _rotorDisc;
        private readonly List<Transform> _rotors = new List<Transform>();
        private readonly List<ParticleSystem> _thrusters = new List<ParticleSystem>();
        private ParticleSystem _wash;
        private Light _belly;
        private readonly List<Light> _flood = new List<Light>();
        private readonly List<GameObject> _floodShafts = new List<GameObject>();
        private GameObject _bubble;
        private Material _bubbleMat;
        private readonly Dictionary<string, GameObject> _modules = new Dictionary<string, GameObject>();
        private Material _navRed, _navGreen;
        private Transform _body;
        private Transform _scanner;

        public FlightState State { get; private set; } = FlightState.Docked;
        public DroneLoadout Loadout { get; private set; } = new DroneLoadout();
        public Telemetry Telemetry { get; } = new Telemetry();
        public Vector3 Velocity => _velocity;
        public bool Airborne => State != FlightState.Docked;

        /// <summary>Where the patrol loop is centred (above the apron).</summary>
        public Vector3 PatrolCenter = new Vector3(0f, 11f, 12f);

        public static DroneRig Create(Transform parent, Vector3 padCenter, float padTop)
        {
            var go = new GameObject("RAVEN-1 drone");
            go.transform.SetParent(parent, false);
            var d = go.AddComponent<DroneRig>();
            d._pad = padCenter;
            d._padTop = padTop;
            d.transform.position = d.RestPoint;
            d._target = d.RestPoint;
            d.transform.rotation = Quaternion.Euler(0f, 200f, 0f);
            d.Build();
            d.Apply(d.Loadout);
            return d;
        }

        private Vector3 RestPoint => _pad + Vector3.up * (_padTop + RestHeight);

        // ── Construction ───────────────────────────────────────────────────────────────

        private void Build()
        {
            _body = new GameObject("Body").transform;
            _body.SetParent(transform, false);
            _paint = Mat.Lit(new Color(0.2f, 0.22f, 0.27f), 0.7f, 0.55f);
            var dark = Mat.Lit(new Color(0.06f, 0.065f, 0.08f), 0.6f, 0.8f);
            var glass = Mat.Lit(new Color(0.02f, 0.02f, 0.03f), 0.95f, 0.2f);

            Part(PrimitiveType.Sphere, "Hull", new Vector3(0f, 0f, 0f), new Vector3(1.35f, 0.42f, 1.7f), _paint);
            Part(PrimitiveType.Sphere, "Canopy", new Vector3(0f, 0.17f, 0.1f), new Vector3(0.72f, 0.3f, 0.95f), glass);
            Part(PrimitiveType.Cube, "Spine", new Vector3(0f, 0.05f, -0.75f), new Vector3(0.3f, 0.14f, 0.6f), dark);
            var strip = NeonPart(new Vector3(0f, 0.0f, 0f), "Hull strip", MeshFactory.Ring(1f, 1.05f, 0.05f, 48), new Vector3(0.68f, 1f, 0.86f));
            var eye = Part(PrimitiveType.Sphere, "Sensor", new Vector3(0f, 0.02f, 0.84f), new Vector3(0.22f, 0.12f, 0.1f), null);
            _neon.Add(eye.GetComponent<Renderer>().sharedMaterial = Mat.Emissive(Color.black, Color.black));
            _ = strip;

            _rotorDisc = Mat.Additive(new Color(0.8f, 0.9f, 1f, 0.07f));
            for (int i = 0; i < 4; i++)
            {
                float a = (45f + i * 90f) * Mathf.Deg2Rad;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                var hub = dir * 1.05f;
                var arm = Part(PrimitiveType.Cube, "Arm", dir * 0.55f, new Vector3(0.14f, 0.1f, 0.95f), dark);
                arm.transform.localRotation = Quaternion.LookRotation(dir);
                MeshPart("Guard", MeshFactory.Ring(0.5f, 0.6f, 0.13f, 40), dark, hub + Vector3.up * 0.04f);
                NeonPart(hub + Vector3.up * 0.11f, "Guard light", MeshFactory.Ring(0.5f, 0.56f, 0.02f, 40), Vector3.one);
                var rotor = new GameObject("Rotor").transform;
                rotor.SetParent(_body, false);
                rotor.localPosition = hub + Vector3.up * 0.06f;
                for (int b = 0; b < 2; b++)
                {
                    var blade = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    Destroy(blade.GetComponent<Collider>());
                    blade.transform.SetParent(rotor, false);
                    blade.transform.localScale = new Vector3(0.92f, 0.015f, 0.07f);
                    blade.transform.localRotation = Quaternion.Euler(0f, b * 90f, 0f);
                    blade.GetComponent<Renderer>().sharedMaterial = dark;
                }
                var disc = MeshPart("Rotor blur", MeshFactory.Ring(0.05f, 0.48f, 0.005f, 40), _rotorDisc, hub + Vector3.up * 0.06f);
                disc.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                _rotors.Add(rotor);
                _thrusters.Add(Fx.Thruster(_body, hub + Vector3.down * 0.05f, Color.white));
            }

            // Nav lights.
            _navRed = Mat.Emissive(Color.black, Palette.Hdr(Palette.Alert, 10f));
            _navGreen = Mat.Emissive(Color.black, Palette.Hdr(Palette.Lime, 10f));
            Part(PrimitiveType.Sphere, "Nav red", new Vector3(-1.5f, 0.04f, 0.4f), Vector3.one * 0.09f, _navRed);
            Part(PrimitiveType.Sphere, "Nav green", new Vector3(1.5f, 0.04f, 0.4f), Vector3.one * 0.09f, _navGreen);

            // Belly light down onto the pad.
            _belly = new GameObject("Belly light").AddComponent<Light>();
            _belly.transform.SetParent(_body, false);
            _belly.transform.localPosition = Vector3.down * 0.25f;
            _belly.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            _belly.type = LightType.Spot;
            _belly.spotAngle = 95f;
            _belly.range = 14f;
            _belly.intensity = 14f;

            // Floodlights (off by default).
            foreach (var x in new[] { -0.35f, 0.35f })
            {
                var l = new GameObject("Floodlight").AddComponent<Light>();
                l.transform.SetParent(_body, false);
                l.transform.localPosition = new Vector3(x, -0.08f, 0.85f);
                l.transform.localRotation = Quaternion.Euler(32f, x * 12f, 0f);
                l.type = LightType.Spot;
                l.color = new Color(0.92f, 0.96f, 1f);
                l.spotAngle = 34f;
                l.innerSpotAngle = 18f;
                l.range = 40f;
                l.intensity = 90f;
                l.shadows = LightShadows.None;
                _flood.Add(l);
                var shaft = new GameObject("Flood shaft");
                shaft.transform.SetParent(l.transform, false);
                shaft.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                shaft.AddComponent<MeshFilter>().sharedMesh = MeshFactory.Cone(3.2f, 14f, 24, 0.08f);
                var sr = shaft.AddComponent<MeshRenderer>();
                sr.sharedMaterial = Mat.LightShaft(new Color(0.7f, 0.85f, 1f, 0.07f));
                sr.shadowCastingMode = ShadowCastingMode.Off;
                _floodShafts.Add(shaft);
            }

            // Shield bubble.
            _bubbleMat = Mat.Holo(Palette.Hdr(Palette.Cyan, 2f), 3f, 0.01f);
            _bubbleMat.SetFloat("_HexScale", 3f);
            _bubbleMat.SetFloat("_HexStrength", 0.35f);
            _bubble = Part(PrimitiveType.Sphere, "Shield bubble", Vector3.zero, new Vector3(3.4f, 1.6f, 3.4f), _bubbleMat);
            _bubble.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;

            // Cargo modules under the hull.
            var mod = Mat.Lit(new Color(0.35f, 0.33f, 0.3f), 0.5f, 0.7f);
            var claw = new GameObject("salvage_claw").transform;
            claw.SetParent(_body, false);
            foreach (var x in new[] { -0.18f, 0.18f })
            {
                var c = Part(PrimitiveType.Cube, "Claw", new Vector3(x, -0.36f, 0.3f), new Vector3(0.06f, 0.4f, 0.06f), mod);
                c.transform.SetParent(claw, true);
                c.transform.localRotation = Quaternion.Euler(0f, 0f, x > 0 ? -18f : 18f);
            }
            _modules["salvage_claw"] = claw.gameObject;
            _modules["cargo_pod"] = Part(PrimitiveType.Cube, "cargo_pod", new Vector3(0f, -0.3f, -0.25f), new Vector3(0.6f, 0.28f, 0.55f), mod);
            _scanner = Part(PrimitiveType.Cylinder, "scanner", new Vector3(0f, -0.28f, 0.55f), new Vector3(0.3f, 0.05f, 0.3f), Mat.Emissive(Color.black, Palette.Hdr(Palette.Lime, 4f))).transform;
            _modules["scanner"] = _scanner.gameObject;
            var flares = new GameObject("flare_pack").transform;
            flares.SetParent(_body, false);
            foreach (var x in new[] { -0.62f, 0.62f })
                Part(PrimitiveType.Cylinder, "Flare tube", new Vector3(x, -0.12f, -0.2f), new Vector3(0.12f, 0.22f, 0.12f), Mat.Emissive(new Color(0.4f, 0.1f, 0.05f), Palette.Hdr(Palette.Amber, 2f))).transform.SetParent(flares, true);
            _modules["flare_pack"] = flares.gameObject;

            _wash = Fx.PadWash(transform.parent, _pad + Vector3.up * (_padTop + 0.1f), new Color(0.6f, 0.65f, 0.8f, 0.16f));
        }

        private GameObject Part(PrimitiveType type, string name, Vector3 pos, Vector3 scale, Material m)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(_body, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            if (m != null) go.GetComponent<Renderer>().sharedMaterial = m;
            return go;
        }

        private GameObject MeshPart(string name, Mesh mesh, Material m, Vector3 pos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_body, false);
            go.transform.localPosition = pos;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = m;
            return go;
        }

        private GameObject NeonPart(Vector3 pos, string name, Mesh mesh, Vector3 scale)
        {
            var m = Mat.Emissive(Color.black, Color.black);
            _neon.Add(m);
            var go = MeshPart(name, mesh, m, pos);
            go.transform.localScale = scale;
            return go;
        }

        // ── Loadout and orders ─────────────────────────────────────────────────────────

        /// <summary>Restyles the drone: paint, light color, floodlights, shield bubble and modules.</summary>
        public void Apply(DroneLoadout loadout)
        {
            Loadout = loadout ?? new DroneLoadout();
            var color = Palette.Named(Loadout.Paint);
            _paint.SetColor("_BaseColor", Color.Lerp(new Color(0.16f, 0.17f, 0.21f), color, 0.55f));
            foreach (var m in _neon) Mat.SetEmission(m, Palette.Hdr(color, 6f));
            _belly.color = Color.Lerp(Color.white, color, 0.6f);
            foreach (var t in _thrusters) t.GetComponent<ParticleSystemRenderer>().sharedMaterial.SetColor("_Color", Palette.Hdr(color, 5f));
            foreach (var l in _flood) l.enabled = Loadout.Floodlights;
            foreach (var s in _floodShafts) s.SetActive(Loadout.Floodlights);
            _bubble.SetActive(Loadout.Shield);
            _bubbleMat.SetColor("_Color", Palette.Hdr(color, 2f));
            foreach (var kv in _modules) kv.Value.SetActive(Loadout.Modules.Contains(kv.Key));
        }

        public void Launch()
        {
            if (State != FlightState.Docked && State != FlightState.Landing) return;
            SetState(FlightState.Spooling);
            _wash.Emit(160);
        }

        public void Recall()
        {
            if (State == FlightState.Docked || State == FlightState.Landing) return;
            SetState(FlightState.Returning);
        }

        private void SetState(FlightState s)
        {
            State = s;
            _stateTime = 0f;
        }

        // ── Flight ─────────────────────────────────────────────────────────────────────

        private Vector3 PatrolPoint(float t)
        {
            float speed = Mathf.Lerp(0.12f, 0.24f, Loadout.ThrustPct / 100f);
            float w = t * speed;
            return PatrolCenter + new Vector3(Mathf.Sin(w) * 17f, Mathf.Sin(t * 0.45f) * 1.6f + (Loadout.ThrustPct - 60f) * 0.04f, Mathf.Sin(w * 2f) * 9f);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _stateTime += dt;
            float rotorTarget = 0f;
            float smooth = 0.9f;

            switch (State)
            {
                case FlightState.Docked:
                    _target = RestPoint;
                    break;
                case FlightState.Spooling:
                    rotorTarget = 1f;
                    _target = RestPoint + Vector3.up * Mathf.SmoothStep(0f, 0.25f, _stateTime / 1.2f);
                    if (_stateTime > 1.2f) SetState(FlightState.Launching);
                    break;
                case FlightState.Launching:
                    rotorTarget = 1f;
                    smooth = 0.5f;
                    _target = RestPoint + Vector3.up * Mathf.SmoothStep(0.25f, HoverHeight, _stateTime / 2.6f);
                    if (_stateTime > 2.6f)
                    {
                        SetState(FlightState.Patrol);
                        _patrolTime = 0f;
                    }
                    break;
                case FlightState.Patrol:
                    rotorTarget = 1f;
                    _patrolTime += dt;
                    var hover = RestPoint + Vector3.up * HoverHeight;
                    _target = Vector3.Lerp(hover, PatrolPoint(_patrolTime), Mathf.SmoothStep(0f, 1f, _patrolTime / 3.5f));
                    smooth = 1.1f;
                    break;
                case FlightState.Returning:
                    rotorTarget = 1f;
                    _target = RestPoint + Vector3.up * HoverHeight;
                    smooth = 1.3f;
                    if ((transform.position - _target).sqrMagnitude < 0.6f) SetState(FlightState.Landing);
                    break;
                case FlightState.Landing:
                    rotorTarget = 1f;
                    _target = RestPoint + Vector3.up * Mathf.SmoothStep(HoverHeight, 0f, _stateTime / 3f);
                    smooth = 0.4f;
                    if (_stateTime > 3.4f)
                    {
                        SetState(FlightState.Docked);
                        _wash.Emit(60);
                    }
                    break;
            }

            var pos = Vector3.SmoothDamp(transform.position, _target, ref _velocity, smooth, 30f, dt);
            if (Airborne && State != FlightState.Spooling)
                pos += new Vector3(Mathf.PerlinNoise(Time.time * 0.7f, 1f) - 0.5f, Mathf.PerlinNoise(Time.time * 0.9f, 5f) - 0.5f, 0f) * 0.02f;
            transform.position = pos;

            // Face the direction of travel and bank into turns.
            var flat = new Vector3(_velocity.x, 0f, _velocity.z);
            if (flat.sqrMagnitude > 0.5f)
            {
                var want = Quaternion.LookRotation(flat);
                float yaw = Mathf.MoveTowardsAngle(transform.eulerAngles.y, want.eulerAngles.y, 90f * dt);
                float turn = Mathf.DeltaAngle(transform.eulerAngles.y, want.eulerAngles.y);
                _bank = Mathf.Lerp(_bank, Mathf.Clamp(-turn * 0.6f, -24f, 24f), dt * 2f);
                float pitch = Mathf.Clamp(flat.magnitude * 1.4f, 0f, 14f);
                transform.rotation = Quaternion.Euler(pitch, yaw, _bank);
            }
            else
            {
                _bank = Mathf.Lerp(_bank, 0f, dt * 2f);
                var e = transform.eulerAngles;
                transform.rotation = Quaternion.Euler(Mathf.LerpAngle(e.x, 0f, dt * 2f), e.y, _bank);
            }

            // Rotors, thrusters and lights.
            _rotor = Mathf.MoveTowards(_rotor, rotorTarget, dt / (rotorTarget > _rotor ? 0.9f : 2.5f));
            _rotorAngle += _rotor * 2200f * dt;
            for (int i = 0; i < _rotors.Count; i++)
                _rotors[i].localRotation = Quaternion.Euler(0f, (i % 2 == 0 ? 1f : -1f) * _rotorAngle + i * 20f, 0f);
            _rotorDisc.SetColor("_Color", new Color(0.8f, 0.9f, 1f, 0.09f * _rotor));
            float climb = Mathf.Clamp01(_velocity.y * 0.25f);
            _thrustVisual = Mathf.Lerp(_thrustVisual, _rotor * (0.45f + climb * 0.55f) * Mathf.Lerp(0.7f, 1.3f, Loadout.ThrustPct / 100f), dt * 4f);
            foreach (var t in _thrusters)
            {
                var e = t.emission;
                e.rateOverTime = _thrustVisual * 140f;
            }
            if (_scanner != null) _scanner.localRotation = Quaternion.Euler(0f, Time.time * 120f, 0f);
            bool blink = Mathf.Repeat(Time.time, 1.2f) < 0.12f;
            _navRed.SetColor("_EmissionColor", Palette.Hdr(Palette.Alert, blink ? 14f : 1.5f));
            _navGreen.SetColor("_EmissionColor", Palette.Hdr(Palette.Lime, blink ? 14f : 1.5f));
            _belly.intensity = 6f + _rotor * 16f;

            UpdateTelemetry(dt);
        }

        private void UpdateTelemetry(float dt)
        {
            var t = Telemetry;
            t.Status = State == FlightState.Docked ? "DOCKED" : State == FlightState.Patrol ? "PATROL" :
                State == FlightState.Returning || State == FlightState.Landing ? "RETURNING" : "LAUNCHING";
            t.AltitudeM = Mathf.Max(0f, transform.position.y - (_padTop + RestHeight));
            t.SpeedMs = _velocity.magnitude;
            float drain = _rotor * (0.22f + Loadout.ThrustPct * 0.002f + (Loadout.Shield ? 0.06f : 0f) + (Loadout.Floodlights ? 0.03f : 0f));
            t.BatteryPct = Mathf.Max(0f, t.BatteryPct - drain * dt);
            float heat = 21f + _rotor * (38f + Loadout.ThrustPct * 0.35f) + _velocity.magnitude * 0.6f;
            t.ThrusterTempC = Mathf.Lerp(t.ThrusterTempC, heat, dt * 0.5f);
            float distance = Vector3.Distance(transform.position, new Vector3(-22f, 28f, 24f));
            t.SignalPct = Mathf.Clamp(100f - distance * 0.35f + (Mathf.PerlinNoise(Time.time * 0.3f, 2f) - 0.5f) * 6f, 40f, 99f);
            t.Sample(Time.time);
        }
    }
}
