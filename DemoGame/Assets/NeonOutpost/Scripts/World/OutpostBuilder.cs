using UnityEngine;
using UnityEngine.Rendering;

namespace NeonOutpost
{
    /// <summary>
    /// Builds the night outpost from primitives and procedural meshes: apron and landing pad, the
    /// quartermaster's holo-terminal, a hangar, containers, fuel tanks, a comms tower, perimeter posts,
    /// mountains, lights, rain and dust. Everything is code, so the scene file stays a single bootstrap.
    /// </summary>
    public static class OutpostBuilder
    {
        public static readonly Vector3 PadCenter = new Vector3(3f, 0f, 4f);
        public static readonly Vector3 TerminalPosition = new Vector3(-7.6f, 0f, -2.6f);
        public const float TerminalYaw = 162f;
        public static readonly Vector3 DomeCenter = new Vector3(1f, 0f, 8f);
        public static readonly Vector3 MoonDirection = new Vector3(-0.35f, 0.32f, 0.88f);

        public static Outpost Build(Transform parent)
        {
            var o = new Outpost { Root = new GameObject("Outpost").transform };
            o.Root.SetParent(parent, false);

            Ground(o);
            Pad(o);
            Terminal(o);
            Hangar(o);
            Containers(o);
            FuelTanks(o);
            Tower(o);
            Perimeter(o);
            StreetLamps(o);
            Mountains(o);
            Beacons(o);
            Lighting(o);
            Weather(o);
            o.Shield = Shield.Create(o.Root, DomeCenter, 31f);
            return o;
        }

        // ── Helpers ────────────────────────────────────────────────────────────────────

        private static GameObject Box(string name, Transform parent, Vector3 pos, Vector3 size, Material m, float yaw = 0f, bool collider = true)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = m;
            if (!collider) Object.Destroy(go.GetComponent<Collider>());
            return go;
        }

        private static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Material m, Quaternion? rot = null, bool collider = false)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot ?? Quaternion.identity;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = m;
            if (!collider) Object.Destroy(go.GetComponent<Collider>());
            return go;
        }

        private static GameObject MeshObject(string name, Transform parent, Mesh mesh, Material m, Vector3 pos, Quaternion? rot = null, Vector3? scale = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot ?? Quaternion.identity;
            go.transform.localScale = scale ?? Vector3.one;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = m;
            return go;
        }

        /// <summary>An emissive material registered to turn red during an alert.</summary>
        private static Material Neon(Outpost o, Color color, float intensity, Color? albedo = null)
        {
            var hdr = Palette.Hdr(color, intensity);
            var m = Mat.Emissive(albedo ?? color * 0.2f, hdr, 0.6f);
            o.Neons.Add(new Outpost.Neon { Material = m, Base = hdr });
            return m;
        }

        private static Light PointLight(Transform parent, Vector3 pos, Color color, float intensity, float range, Outpost o = null)
        {
            var go = new GameObject("Point light");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None;
            o?.AccentLights.Add(l);
            return l;
        }

        private static Light SpotLight(Transform parent, Vector3 pos, Vector3 target, Color color, float intensity, float range, float angle, bool shadows)
        {
            var go = new GameObject("Spot light");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.LookAt(parent.TransformPoint(target));
            var l = go.AddComponent<Light>();
            l.type = LightType.Spot;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.spotAngle = angle;
            l.innerSpotAngle = angle * 0.55f;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            l.shadowStrength = 0.85f;
            return l;
        }

        // ── Set pieces ─────────────────────────────────────────────────────────────────

        private static void Ground(Outpost o)
        {
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.SetParent(o.Root, false);
            ground.transform.localScale = new Vector3(60f, 1f, 60f);
            var m = Mat.Lit(new Color(0.55f, 0.55f, 0.6f), 0.86f);
            m.SetTexture("_BaseMap", Mat.GroundTexture());
            m.SetTextureScale("_BaseMap", new Vector2(80f, 80f));
            ground.GetComponent<Renderer>().sharedMaterial = m;

            // Apron: a slightly lighter, wet concrete slab under the pad and the terminal.
            var apron = Mat.Lit(new Color(0.16f, 0.17f, 0.21f), 0.9f);
            Box("Apron", o.Root, new Vector3(1f, 0.02f, 6f), new Vector3(42f, 0.04f, 36f), apron);

            // Taxi line from the pad to the hangar, dashed amber.
            var line = Neon(o, Palette.Amber, 1.6f);
            for (int i = 0; i < 7; i++)
                Box("Taxi dash", o.Root, new Vector3(3f, 0.045f, 11.5f + i * 1.8f), new Vector3(0.18f, 0.02f, 1.0f), line, 0f, false);
            // Edge lines of the apron, cyan.
            var edge = Neon(o, Palette.Cyan, 2.2f);
            Box("Apron edge W", o.Root, new Vector3(-20f, 0.045f, 6f), new Vector3(0.12f, 0.02f, 36f), edge, 0f, false);
            Box("Apron edge S", o.Root, new Vector3(1f, 0.045f, -12f), new Vector3(42f, 0.02f, 0.12f), edge, 0f, false);
        }

        private static void Pad(Outpost o)
        {
            var pad = new GameObject("Landing pad").transform;
            pad.SetParent(o.Root, false);
            pad.localPosition = PadCenter;
            o.PadCenter = PadCenter;
            o.PadTop = 0.42f;

            var steel = Mat.Lit(Palette.DarkSteel, 0.55f, 0.6f);
            var deck = Mat.Lit(new Color(0.2f, 0.21f, 0.26f), 0.7f, 0.3f);
            var baseGo = MeshObject("Pad base", pad, MeshFactory.Prism(8, 6.4f, 0.36f, 0.97f), steel, Vector3.zero);
            baseGo.AddComponent<MeshCollider>().convex = true;
            MeshObject("Pad deck", pad, MeshFactory.Prism(8, 5.5f, 0.42f), deck, Vector3.zero);
            MeshObject("Pad ring", pad, MeshFactory.Ring(5.55f, 5.8f, 0.06f, 64), Neon(o, Palette.Cyan, 4f), new Vector3(0f, 0.42f, 0f));
            MeshObject("Pad inner ring", pad, MeshFactory.Ring(2.6f, 2.7f, 0.04f, 48), Neon(o, Palette.Cyan, 1.6f), new Vector3(0f, 0.43f, 0f));

            // "H" marking.
            var mark = Neon(o, Palette.Amber, 1.3f, new Color(0.5f, 0.35f, 0.1f));
            Box("H left", pad, new Vector3(-0.9f, 0.43f, 0f), new Vector3(0.28f, 0.02f, 2.6f), mark, 0f, false);
            Box("H right", pad, new Vector3(0.9f, 0.43f, 0f), new Vector3(0.28f, 0.02f, 2.6f), mark, 0f, false);
            Box("H bar", pad, new Vector3(0f, 0.43f, 0f), new Vector3(1.8f, 0.02f, 0.28f), mark, 0f, false);

            // Rim lights that chase around the pad.
            for (int i = 0; i < 16; i++)
            {
                float a = i * Mathf.PI * 2f / 16f;
                var pos = new Vector3(Mathf.Cos(a) * 6.1f, 0.38f, Mathf.Sin(a) * 6.1f);
                var m = Mat.Emissive(Color.black, Palette.Hdr(Palette.Cyan, 6f));
                Prim(PrimitiveType.Cube, "Rim light", pad, pos, new Vector3(0.22f, 0.08f, 0.22f), m, Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f));
                o.Blinkers.Add(new Outpost.Blinker { Material = m, On = Palette.Hdr(Palette.Cyan, 6f), Period = 1.6f, Phase = i / 16f, Duty = 0.25f });
            }

            // Floodlight masts on the diagonals.
            var mast = Mat.Lit(Palette.Steel, 0.4f, 0.7f);
            for (int i = 0; i < 4; i++)
            {
                float a = (45f + i * 90f) * Mathf.Deg2Rad;
                var basePos = new Vector3(Mathf.Cos(a) * 9.5f, 0f, Mathf.Sin(a) * 9.5f);
                Prim(PrimitiveType.Cylinder, "Mast", pad, basePos + Vector3.up * 4.5f, new Vector3(0.22f, 4.5f, 0.22f), mast, null, true);
                var head = basePos + Vector3.up * 9.1f;
                var lampGo = Box("Mast lamp", pad, head, new Vector3(0.9f, 0.35f, 0.5f), Mat.Emissive(Color.black, Palette.Hdr(new Color(0.85f, 0.95f, 1f), 6f)), -a * Mathf.Rad2Deg + 90f, false);
                lampGo.transform.LookAt(pad.TransformPoint(Vector3.zero));
                var spot = SpotLight(pad, head - basePos.normalized * 0.3f, new Vector3(0f, 0f, 0f), new Color(0.78f, 0.9f, 1f), 120f, 30f, 46f, i < 2);
                o.AccentLights.Add(spot);
                var shaft = MeshObject("Light shaft", spot.transform, MeshFactory.Cone(4.5f, 13f, 28, 0.25f), Mat.LightShaft(new Color(0.5f, 0.7f, 1f, 0.05f)), Vector3.zero, Quaternion.Euler(-90f, 0f, 0f));
                shaft.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        private static void Terminal(Outpost o)
        {
            var t = new GameObject("Holo-terminal").transform;
            t.SetParent(o.Root, false);
            t.localPosition = TerminalPosition;
            t.localRotation = Quaternion.Euler(0f, TerminalYaw, 0f);

            var steel = Mat.Lit(Palette.DarkSteel, 0.6f, 0.75f);
            var trimSteel = Mat.Lit(Palette.Steel, 0.5f, 0.8f);
            MeshObject("Plinth", t, MeshFactory.Prism(6, 3.6f, 0.3f, 0.95f), steel, Vector3.zero).AddComponent<MeshCollider>().convex = true;
            MeshObject("Plinth ring", t, MeshFactory.Ring(3.35f, 3.5f, 0.04f, 6), Neon(o, Palette.Cyan, 3f), new Vector3(0f, 0.31f, 0f), Quaternion.Euler(0f, 30f, 0f));
            Box("Leg L", t, new Vector3(-2.0f, 1.25f, -0.15f), new Vector3(0.28f, 2.0f, 0.4f), trimSteel);
            Box("Leg R", t, new Vector3(2.0f, 1.25f, -0.15f), new Vector3(0.28f, 2.0f, 0.4f), trimSteel);
            Box("Bezel", t, new Vector3(0f, 3.45f, -0.12f), new Vector3(4.95f, 3.2f, 0.22f), steel);
            Box("Backpack", t, new Vector3(0f, 3.3f, -0.45f), new Vector3(3.6f, 2.4f, 0.5f), trimSteel);

            var edge = Neon(o, Palette.Cyan, 5f);
            Box("Edge top", t, new Vector3(0f, 5.06f, 0.02f), new Vector3(4.95f, 0.05f, 0.05f), edge, 0f, false);
            Box("Edge bottom", t, new Vector3(0f, 1.84f, 0.02f), new Vector3(4.95f, 0.05f, 0.05f), edge, 0f, false);
            Box("Edge left", t, new Vector3(-2.47f, 3.45f, 0.02f), new Vector3(0.05f, 3.2f, 0.05f), edge, 0f, false);
            Box("Edge right", t, new Vector3(2.47f, 3.45f, 0.02f), new Vector3(0.05f, 3.2f, 0.05f), edge, 0f, false);
            Box("Header bar", t, new Vector3(0f, 5.25f, -0.1f), new Vector3(2.2f, 0.12f, 0.14f), Neon(o, Palette.Magenta, 6f), 0f, false);

            var screen = new GameObject("Screen").transform;
            screen.SetParent(t, false);
            screen.localPosition = new Vector3(0f, 3.45f, 0.005f);
            o.TerminalScreen = screen;
            o.TerminalScreenSize = new Vector2(4.6f, 2.875f);

            // The quartermaster's projector and hologram, to the viewer's left of the screen.
            var proj = new Vector3(3.35f, 0f, 0.3f);
            MeshObject("Projector", t, MeshFactory.Prism(10, 0.75f, 0.5f, 0.85f), steel, proj + Vector3.up * 0.3f);
            MeshObject("Projector ring", t, MeshFactory.Ring(0.5f, 0.62f, 0.04f, 40), Neon(o, Palette.Cyan, 6f), proj + Vector3.up * 0.82f);
            var beam = MeshObject("Projector beam", t, MeshFactory.Cone(0.95f, 2.6f, 32, 0.45f), Mat.LightShaft(new Color(0.3f, 1.4f, 2f, 0.12f)), proj + Vector3.up * 0.82f, Quaternion.Euler(180f, 0f, 0f));
            beam.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            o.Hologram = QuartermasterHologram.Create(t, proj + Vector3.up * 2.35f).transform;
            PointLight(t, proj + Vector3.up * 1.6f, Palette.Cyan, 6f, 7f, o);
            PointLight(t, new Vector3(0f, 3.4f, 1.6f), new Color(0.4f, 0.85f, 1f), 9f, 9f, o);
        }

        private static void Hangar(Outpost o)
        {
            var h = new GameObject("Hangar").transform;
            h.SetParent(o.Root, false);
            h.localPosition = new Vector3(4f, 0f, 25f);
            var wall = Mat.Lit(new Color(0.11f, 0.12f, 0.16f), 0.35f, 0.4f);
            var panel = Mat.Lit(new Color(0.16f, 0.17f, 0.22f), 0.45f, 0.5f);
            Box("Back wall", h, new Vector3(0f, 6f, 7f), new Vector3(29f, 12f, 1f), wall);
            Box("Left wall", h, new Vector3(-14f, 6f, 0f), new Vector3(1f, 12f, 15f), wall);
            Box("Right wall", h, new Vector3(14f, 6f, 0f), new Vector3(1f, 12f, 15f), wall);
            Box("Roof", h, new Vector3(0f, 12.4f, 0f), new Vector3(30f, 0.8f, 15.5f), panel);
            Box("Header", h, new Vector3(0f, 11.0f, -7.3f), new Vector3(30f, 2.2f, 0.9f), panel);
            Box("Header neon", h, new Vector3(0f, 9.85f, -7.78f), new Vector3(28f, 0.09f, 0.09f), Neon(o, Palette.Magenta, 7f), 0f, false);
            Box("Roof neon", h, new Vector3(0f, 12.83f, -7.78f), new Vector3(30f, 0.07f, 0.07f), Neon(o, Palette.Cyan, 5f), 0f, false);
            for (int i = 0; i < 5; i++)
                Box("Chevron", h, new Vector3(-9f + i * 4.5f, 11.0f, -7.8f), new Vector3(1.4f, 0.5f, 0.05f), Neon(o, Palette.Amber, 2.2f), 0f, false);
            Box("Pillar L", h, new Vector3(-13.2f, 5f, -7.2f), new Vector3(0.9f, 10f, 0.9f), panel);
            Box("Pillar R", h, new Vector3(13.2f, 5f, -7.2f), new Vector3(0.9f, 10f, 0.9f), panel);
            Box("Pillar L neon", h, new Vector3(-12.72f, 5f, -7.66f), new Vector3(0.06f, 10f, 0.06f), Neon(o, Palette.Cyan, 4f), 0f, false);
            Box("Pillar R neon", h, new Vector3(12.72f, 5f, -7.66f), new Vector3(0.06f, 10f, 0.06f), Neon(o, Palette.Cyan, 4f), 0f, false);

            // Warm interior: ceiling panels and lights.
            var ceiling = Mat.Emissive(Color.black, Palette.Hdr(Palette.Warm, 3.2f));
            for (int i = 0; i < 3; i++)
            {
                Box("Ceiling panel", h, new Vector3(-8f + i * 8f, 11.9f, 0f), new Vector3(5f, 0.1f, 1.2f), ceiling, 0f, false);
                PointLight(h, new Vector3(-8f + i * 8f, 9.5f, 0f), Palette.Warm, 45f, 18f);
            }
            var crate = Mat.Lit(new Color(0.3f, 0.2f, 0.12f), 0.3f);
            var crate2 = Mat.Lit(new Color(0.12f, 0.22f, 0.26f), 0.35f);
            Box("Crate", h, new Vector3(-9f, 0.75f, 3.5f), new Vector3(2.4f, 1.5f, 1.6f), crate, 12f);
            Box("Crate", h, new Vector3(-9.3f, 2.05f, 3.4f), new Vector3(1.4f, 1.1f, 1.2f), crate2, -6f);
            Box("Crate", h, new Vector3(9f, 0.9f, 4f), new Vector3(3f, 1.8f, 2f), crate2, -4f);
            Box("Crate", h, new Vector3(6.2f, 0.6f, 4.6f), new Vector3(1.2f, 1.2f, 1.2f), crate, 20f);

            // A maintenance rig welding: sparks and a flickering light.
            var rig = Mat.Lit(new Color(0.35f, 0.3f, 0.12f), 0.4f, 0.6f);
            Box("Rig base", h, new Vector3(-3f, 0.6f, 3f), new Vector3(1.6f, 1.2f, 1.6f), rig);
            Box("Rig arm", h, new Vector3(-2.3f, 1.9f, 2.4f), new Vector3(0.25f, 1.8f, 0.25f), rig, 35f);
            Fx.Sparks(h, new Vector3(-1.8f, 2.6f, 2.0f), Palette.Hdr(new Color(1f, 0.55f, 0.2f), 6f));
            var weld = PointLight(h, new Vector3(-1.8f, 2.7f, 1.8f), new Color(1f, 0.65f, 0.35f), 6f, 9f);
            weld.gameObject.AddComponent<Flicker>().Base = 6f;
        }

        private static void Containers(Outpost o)
        {
            var c = new GameObject("Containers").transform;
            c.SetParent(o.Root, false);
            c.localPosition = new Vector3(18f, 0f, 3f);
            Color[] colors = { new Color(0.36f, 0.14f, 0.11f), new Color(0.1f, 0.27f, 0.3f), new Color(0.13f, 0.15f, 0.3f), new Color(0.35f, 0.25f, 0.08f) };
            Color[] stripes = { Palette.Cyan, Palette.Amber, Palette.Magenta, Palette.Cyan };
            int k = 0;
            for (int x = 0; x < 2; x++)
            for (int z = 0; z < 3; z++)
            for (int y = 0; y < 2; y++)
            {
                if (x == 1 && y == 1 && z != 1) continue;
                var pos = new Vector3(x * 3.2f, 1.3f + y * 2.62f, z * 6.4f);
                float yaw = 90f + ((k * 37) % 7 - 3);
                Box("Container", c, pos, new Vector3(6f, 2.6f, 2.5f), Mat.Lit(colors[k % colors.Length], 0.35f, 0.45f), yaw);
                if (k % 2 == 0)
                    Box("Stripe", c, pos + new Vector3(-1.27f, 0.9f, 0f), new Vector3(0.04f, 0.08f, 5.6f), Neon(o, stripes[k % stripes.Length], 4f), yaw - 90f, false);
                k++;
            }
            PointLight(c, new Vector3(-2.2f, 4f, 6f), Palette.Magenta, 18f, 12f, o);
        }

        private static void FuelTanks(Outpost o)
        {
            var f = new GameObject("Fuel tanks").transform;
            f.SetParent(o.Root, false);
            f.localPosition = new Vector3(-17f, 0f, 9f);
            var tank = Mat.Lit(new Color(0.55f, 0.56f, 0.6f), 0.6f, 0.8f);
            var band = Neon(o, Palette.Amber, 3f);
            for (int i = 0; i < 2; i++)
            {
                var p = new Vector3(i * 3.4f, 1.8f, 0f);
                Prim(PrimitiveType.Capsule, "Tank", f, p, new Vector3(2.6f, 4.2f, 2.6f), tank, Quaternion.Euler(90f, 0f, 0f), true);
                Prim(PrimitiveType.Cylinder, "Band", f, p, new Vector3(2.66f, 0.12f, 2.66f), band, Quaternion.Euler(90f, 0f, 0f));
                Box("Cradle", f, new Vector3(i * 3.4f, 0.4f, -2f), new Vector3(2.2f, 0.8f, 0.4f), Mat.Lit(Palette.Steel, 0.4f, 0.6f));
                Box("Cradle", f, new Vector3(i * 3.4f, 0.4f, 2f), new Vector3(2.2f, 0.8f, 0.4f), Mat.Lit(Palette.Steel, 0.4f, 0.6f));
            }
            PointLight(f, new Vector3(1.7f, 4.5f, -3f), Palette.Amber, 10f, 10f, o);
        }

        private static void Tower(Outpost o)
        {
            var t = new GameObject("Comms tower").transform;
            t.SetParent(o.Root, false);
            t.localPosition = new Vector3(-22f, 0f, 24f);
            var m = Mat.Lit(new Color(0.2f, 0.21f, 0.26f), 0.4f, 0.8f);
            const float height = 28f;
            for (int i = 0; i < 4; i++)
            {
                float a = (45f + i * 90f) * Mathf.Deg2Rad;
                var bottom = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 2.2f;
                var top = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 0.6f + Vector3.up * height;
                var leg = Prim(PrimitiveType.Cylinder, "Leg", t, (bottom + top) * 0.5f, new Vector3(0.18f, height * 0.5f, 0.18f), m);
                leg.transform.localRotation = Quaternion.FromToRotation(Vector3.up, top - bottom);
            }
            for (int k = 1; k < 7; k++)
            {
                float y = k * height / 7f;
                float r = Mathf.Lerp(2.2f, 0.6f, y / height) * 1.42f;
                Box("Brace", t, new Vector3(0, y, 0), new Vector3(r, 0.12f, r), m, 45f, false);
            }
            Prim(PrimitiveType.Cylinder, "Mast", t, new Vector3(0, height + 3f, 0), new Vector3(0.12f, 3f, 0.12f), m);
            var dish = Prim(PrimitiveType.Sphere, "Dish", t, new Vector3(0.9f, height - 2f, 0), new Vector3(2.2f, 2.2f, 0.5f), Mat.Lit(new Color(0.7f, 0.72f, 0.78f), 0.5f, 0.4f));
            dish.transform.localRotation = Quaternion.Euler(-25f, 70f, 0f);
            foreach (var y in new[] { height + 6f, height * 0.62f })
            {
                var red = Mat.Emissive(Color.black, Palette.Hdr(Palette.Alert, 14f));
                Prim(PrimitiveType.Sphere, "Aviation light", t, new Vector3(0, y, 0), Vector3.one * 0.45f, red);
                var l = PointLight(t, new Vector3(0, y, 0), Palette.Alert, 6f, 8f);
                o.Blinkers.Add(new Outpost.Blinker { Material = red, On = Palette.Hdr(Palette.Alert, 14f), Light = l, LightIntensity = 6f, Period = 1.8f, Phase = y * 0.01f, Duty = 0.3f });
            }
        }

        private static void Perimeter(Outpost o)
        {
            var p = new GameObject("Perimeter").transform;
            p.SetParent(o.Root, false);
            var post = Mat.Lit(Palette.Steel, 0.4f, 0.7f);
            var tip = Neon(o, Palette.Cyan, 7f);
            var center = new Vector3(2f, 0f, 8f);
            for (int i = 0; i < 56; i++)
            {
                float a = i * Mathf.PI * 2f / 56f;
                var pos = center + new Vector3(Mathf.Cos(a) * 40f, 0f, Mathf.Sin(a) * 40f);
                Box("Post", p, pos + Vector3.up * 0.8f, new Vector3(0.18f, 1.6f, 0.18f), post, 0f, false);
                Box("Post tip", p, pos + Vector3.up * 1.65f, new Vector3(0.2f, 0.1f, 0.2f), tip, 0f, false);
            }
        }

        private static void StreetLamps(Outpost o)
        {
            var s = new GameObject("Lamps").transform;
            s.SetParent(o.Root, false);
            var pole = Mat.Lit(Palette.Steel, 0.4f, 0.8f);
            (Vector3 pos, Color color)[] lamps =
            {
                (new Vector3(-16f, 0f, -7f), Palette.Magenta),
                (new Vector3(7f, 0f, -12f), Palette.Cyan),
                (new Vector3(10f, 0f, -9f), Palette.Magenta),
                (new Vector3(-14f, 0f, 2f), Palette.Cyan),
                (new Vector3(13f, 0f, 14f), Palette.Cyan),
                (new Vector3(-8f, 0f, 16f), Palette.Magenta),
            };
            foreach (var (pos, color) in lamps)
            {
                Box("Lamp pole", s, pos + Vector3.up * 1.6f, new Vector3(0.14f, 3.2f, 0.14f), pole);
                Box("Lamp tube", s, pos + Vector3.up * 2.4f + new Vector3(0f, 0f, -0.1f), new Vector3(0.1f, 1.4f, 0.1f), Neon(o, color, 8f), 0f, false);
                PointLight(s, pos + new Vector3(0f, 2.6f, -0.6f), color, 9f, 9f, o);
            }
        }

        private static void Mountains(Outpost o)
        {
            var near = Mat.Lit(new Color(0.05f, 0.045f, 0.08f), 0.1f);
            var far = Mat.Lit(new Color(0.035f, 0.03f, 0.06f), 0.05f);
            MeshObject("Mountains near", o.Root, MeshFactory.MountainRing(150f, 40f, 14f, 48f, 96, 3), near, new Vector3(0f, 0f, 10f));
            MeshObject("Mountains far", o.Root, MeshFactory.MountainRing(250f, 60f, 35f, 105f, 70, 9), far, new Vector3(0f, 0f, 10f));
        }

        /// <summary>Rotating red beacons, dark until an alert.</summary>
        private static void Beacons(Outpost o)
        {
            Vector3[] spots = { new Vector3(-8f, 13.6f, 17.6f), new Vector3(16f, 13.6f, 17.6f), new Vector3(-17f, 4.6f, 9f), new Vector3(20f, 5.8f, 9.4f) };
            var cap = Mat.Emissive(new Color(0.3f, 0.02f, 0.02f), Palette.Hdr(Palette.Alert, 0.5f));
            o.Neons.Add(new Outpost.Neon { Material = cap, Base = Palette.Hdr(Palette.Alert, 0.5f) });
            foreach (var pos in spots)
            {
                Prim(PrimitiveType.Cylinder, "Beacon cap", o.Root, pos, new Vector3(0.5f, 0.25f, 0.5f), cap);
                var pivot = new GameObject("Beacon").transform;
                pivot.SetParent(o.Root, false);
                pivot.localPosition = pos;
                var spot = new GameObject("Beacon light").AddComponent<Light>();
                spot.transform.SetParent(pivot, false);
                spot.transform.localRotation = Quaternion.Euler(18f, 0f, 0f);
                spot.type = LightType.Spot;
                spot.color = Palette.Alert;
                spot.range = 40f;
                spot.spotAngle = 38f;
                spot.innerSpotAngle = 20f;
                spot.intensity = 0f;
                o.Beacons.Add(pivot);
                o.BeaconLights.Add(spot);
            }
        }

        private static void Lighting(Outpost o)
        {
            var moon = new GameObject("Moonlight").AddComponent<Light>();
            moon.transform.SetParent(o.Root, false);
            moon.type = LightType.Directional;
            moon.transform.rotation = Quaternion.LookRotation(-MoonDirection.normalized + Vector3.down * 0.35f);
            moon.color = new Color(0.62f, 0.68f, 1f);
            moon.intensity = 0.55f;
            moon.shadows = LightShadows.Soft;
            moon.shadowStrength = 0.75f;
            o.MoonLight = moon;

            var probe = new GameObject("Reflection probe").AddComponent<ReflectionProbe>();
            probe.transform.SetParent(o.Root, false);
            probe.transform.localPosition = new Vector3(1f, 2.5f, 2f);
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
            probe.size = new Vector3(140f, 50f, 140f);
            probe.resolution = 256;
            probe.hdr = true;
            probe.intensity = 1.1f;
            probe.importance = 1;
            o.Probe = probe;
        }

        private static void Weather(Outpost o)
        {
            Fx.Rain(o.Root, new Vector3(0f, 16f, 2f), new Vector3(70f, 1f, 60f), new Color(0.55f, 0.7f, 1f, 0.22f));
            Fx.Dust(o.Root, new Vector3(0f, 2.5f, 6f), new Vector3(36f, 4f, 26f), Palette.Hdr(new Color(0.6f, 0.9f, 1f, 0.35f), 1.2f));
        }
    }

    /// <summary>A light that flickers like an arc welder.</summary>
    public sealed class Flicker : MonoBehaviour
    {
        public float Base = 5f;
        private Light _light;

        private void Awake() => _light = GetComponent<Light>();

        private void Update()
        {
            float t = Time.time;
            float n = Mathf.PerlinNoise(t * 18f, 0.3f);
            float gate = Mathf.PerlinNoise(t * 2.1f, 4.2f) > 0.45f ? 1f : 0.05f;
            _light.intensity = Base * gate * (0.4f + n * 1.2f);
        }
    }
}
