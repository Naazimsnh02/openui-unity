using UnityEngine;

namespace NeonOutpost
{
    /// <summary>Particle systems built in code. Seeds are fixed so captured runs are identical.</summary>
    public static class Fx
    {
        private static ParticleSystem Create(string name, Transform parent, Vector3 position, Material material, uint seed)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ps.useAutoRandomSeed = false;
            ps.randomSeed = seed;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            var main = ps.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            return ps;
        }

        /// <summary>Slow glowing motes drifting through the base.</summary>
        public static ParticleSystem Dust(Transform parent, Vector3 center, Vector3 size, Color color)
        {
            var ps = Create("Dust", parent, center, Mat.Additive(color), 11);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(6f, 10f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.25f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.09f);
            main.maxParticles = 1200;
            main.prewarm = true;
            main.loop = true;
            var e = ps.emission;
            e.rateOverTime = 110f;
            var s = ps.shape;
            s.shapeType = ParticleSystemShapeType.Box;
            s.scale = size;
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.25f;
            noise.frequency = 0.25f;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = FadeInOut(Color.white);
            ps.Play();
            return ps;
        }

        /// <summary>A light drizzle: stretched streaks that catch the neon.</summary>
        public static ParticleSystem Rain(Transform parent, Vector3 center, Vector3 size, Color color)
        {
            var ps = Create("Rain", parent, center, Mat.Additive(color, Mat.Streak), 23);
            var main = ps.main;
            main.startLifetime = 1.2f;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.04f);
            main.maxParticles = 6000;
            main.prewarm = true;
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(-1.2f, -0.8f);
            vel.y = new ParticleSystem.MinMaxCurve(-17f, -14f);
            vel.z = new ParticleSystem.MinMaxCurve(0.4f, 0.6f);
            var e = ps.emission;
            e.rateOverTime = 3200f;
            var s = ps.shape;
            s.shapeType = ParticleSystemShapeType.Box;
            s.scale = size;
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.045f;
            r.lengthScale = 1f;
            ps.Play();
            return ps;
        }

        /// <summary>Welding sparks that burst at random intervals (pair it with a flickering light).</summary>
        public static ParticleSystem Sparks(Transform parent, Vector3 position, Color color)
        {
            var ps = Create("Sparks", parent, position, Mat.Additive(color), 31);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2f, 6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.05f);
            main.gravityModifier = 1.2f;
            main.maxParticles = 600;
            var e = ps.emission;
            e.rateOverTime = 0f;
            e.SetBursts(new[]
            {
                new ParticleSystem.Burst(0f, 30, 60, 1, 0.45f),
                new ParticleSystem.Burst(0.2f, 10, 25, 1, 0.9f),
            });
            var s = ps.shape;
            s.shapeType = ParticleSystemShapeType.Cone;
            s.angle = 55f;
            s.radius = 0.02f;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = FadeOut(Color.white);
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.04f;
            var collision = ps.collision;
            collision.enabled = true;
            collision.type = ParticleSystemCollisionType.Planes;
            collision.AddPlane(null);
            collision.bounce = 0.35f;
            collision.dampen = 0.4f;
            ps.Play();
            return ps;
        }

        /// <summary>A thruster plume pointing down; enable emission to fire it.</summary>
        public static ParticleSystem Thruster(Transform parent, Vector3 position, Color color)
        {
            var ps = Create("Thruster", parent, position, Mat.Additive(color), 41);
            ps.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.32f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3.5f, 5.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.22f, 0.36f);
            main.maxParticles = 400;
            var e = ps.emission;
            e.rateOverTime = 0f;
            var s = ps.shape;
            s.shapeType = ParticleSystemShapeType.Cone;
            s.angle = 9f;
            s.radius = 0.12f;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 1, 1, 0.15f));
            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = FadeOut(Color.white);
            ps.Play();
            return ps;
        }

        /// <summary>A ring of dust kicked up from the pad (emit once with <see cref="ParticleSystem.Emit(int)"/>).</summary>
        public static ParticleSystem PadWash(Transform parent, Vector3 position, Color color)
        {
            var ps = Create("Pad wash", parent, position, Mat.Additive(color), 53);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3f, 7f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.6f, 1.4f);
            main.maxParticles = 800;
            var e = ps.emission;
            e.rateOverTime = 0f;
            var s = ps.shape;
            s.shapeType = ParticleSystemShapeType.Circle;
            s.radius = 0.8f;
            s.rotation = new Vector3(-90f, 0f, 0f);
            s.radiusThickness = 0f;
            var limit = ps.limitVelocityOverLifetime;
            limit.enabled = true;
            limit.dampen = 0.12f;
            limit.limit = 0.5f;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = FadeInOut(Color.white);
            ps.Play();
            return ps;
        }

        private static ParticleSystem.MinMaxGradient FadeOut(Color c)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(c, 0f), new GradientColorKey(c, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            return g;
        }

        private static ParticleSystem.MinMaxGradient FadeInOut(Color c)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(c, 0f), new GradientColorKey(c, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
            return g;
        }
    }
}
