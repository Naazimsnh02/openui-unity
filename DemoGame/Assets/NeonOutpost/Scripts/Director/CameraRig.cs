using System;
using UnityEngine;

namespace NeonOutpost
{
    /// <summary>A camera pose: position, look-at target and vertical field of view.</summary>
    public struct Shot
    {
        public Vector3 Position;
        public Vector3 Target;
        public float Fov;

        public Shot(Vector3 position, Vector3 target, float fov = 48f)
        {
            Position = position;
            Target = target;
            Fov = fov;
        }

        public static Shot Lerp(Shot a, Shot b, float t) =>
            new Shot(Vector3.Lerp(a.Position, b.Position, t), Vector3.Lerp(a.Target, b.Target, t), Mathf.Lerp(a.Fov, b.Fov, t));
    }

    /// <summary>
    /// Drives the camera from "shots": functions of the time since the shot started. Cuts are instant;
    /// blends ease from the previous shot (still evaluated live) into the next one. A little handheld
    /// noise keeps static shots alive. Runs in LateUpdate, after the drone has moved.
    /// </summary>
    public sealed class CameraRig : MonoBehaviour
    {
        private Func<float, Shot> _shot;
        private Func<float, Shot> _previous;
        private float _start;
        private float _previousStart;
        private float _blendStart;
        private float _blendSeconds;

        public Camera Camera { get; private set; }
        public bool Active => _shot != null;
        public float Handheld = 1f;

        public static CameraRig Create(Camera camera)
        {
            var rig = camera.gameObject.AddComponent<CameraRig>();
            rig.Camera = camera;
            return rig;
        }

        public void Cut(Func<float, Shot> shot)
        {
            _shot = shot;
            _start = Time.time;
            _blendSeconds = 0f;
            Apply();
        }

        public void Blend(Func<float, Shot> shot, float seconds)
        {
            if (_shot == null)
            {
                Cut(shot);
                return;
            }
            _previous = _shot;
            _previousStart = _start;
            _shot = shot;
            _start = Time.time;
            _blendStart = Time.time;
            _blendSeconds = seconds;
        }

        public void Release() => _shot = null;

        private void LateUpdate()
        {
            if (_shot != null) Apply();
        }

        private void Apply()
        {
            float now = Time.time;
            var s = _shot(now - _start);
            if (_blendSeconds > 0f && _previous != null)
            {
                float k = Mathf.Clamp01((now - _blendStart) / _blendSeconds);
                k = k * k * (3f - 2f * k);
                s = Shot.Lerp(_previous(now - _previousStart), s, k);
                if (k >= 1f) _blendSeconds = 0f;
            }
            var noise = new Vector3(Mathf.PerlinNoise(now * 0.31f, 0.1f) - 0.5f, Mathf.PerlinNoise(now * 0.27f, 3.7f) - 0.5f, 0f) * 0.06f * Handheld;
            transform.position = s.Position;
            transform.rotation = Quaternion.LookRotation(s.Target - s.Position) * Quaternion.Euler(noise.y * 20f, noise.x * 20f, (Mathf.PerlinNoise(now * 0.2f, 7f) - 0.5f) * 0.6f * Handheld);
            Camera.fieldOfView = s.Fov;
        }

        // ── Shot library ───────────────────────────────────────────────────────────────

        public static Func<float, Shot> Static(Shot shot) => _ => shot;

        /// <summary>Moves from <paramref name="a"/> to <paramref name="b"/> over <paramref name="seconds"/> (eased), then holds.</summary>
        public static Func<float, Shot> Dolly(Shot a, Shot b, float seconds, bool ease = true) => t =>
        {
            float k = Mathf.Clamp01(t / seconds);
            if (ease) k = k * k * (3f - 2f * k);
            return Shot.Lerp(a, b, k);
        };

        /// <summary>Circles <paramref name="center"/> at <paramref name="degreesPerSecond"/>.</summary>
        public static Func<float, Shot> Orbit(Vector3 center, float radius, float height, float startDegrees, float degreesPerSecond, Vector3 lookOffset, float fov = 48f) => t =>
        {
            float a = (startDegrees + degreesPerSecond * t) * Mathf.Deg2Rad;
            var pos = center + new Vector3(Mathf.Sin(a) * radius, height, Mathf.Cos(a) * radius);
            return new Shot(pos, center + lookOffset, fov);
        };

        /// <summary>Chases <paramref name="target"/> from behind and above, looking slightly ahead.</summary>
        public static Func<float, Shot> Chase(Transform target, Vector3 offset, float lookAhead = 2f, float fov = 50f)
        {
            Vector3 smoothed = target.position;
            return t =>
            {
                var flatForward = Vector3.ProjectOnPlane(target.forward, Vector3.up).normalized;
                if (flatForward.sqrMagnitude < 0.01f) flatForward = Vector3.forward;
                var right = Vector3.Cross(Vector3.up, flatForward);
                var desired = target.position - flatForward * offset.z + Vector3.up * offset.y + right * offset.x;
                smoothed = Vector3.Lerp(smoothed, desired, 1f - Mathf.Exp(-Time.deltaTime * 2.5f));
                return new Shot(smoothed, target.position + flatForward * lookAhead, fov);
            };
        }

        /// <summary>Stays put and tracks <paramref name="target"/>.</summary>
        public static Func<float, Shot> Track(Vector3 position, Transform target, Vector3 lookOffset, float fov = 48f) =>
            _ => new Shot(position, target.position + lookOffset, fov);
    }
}
