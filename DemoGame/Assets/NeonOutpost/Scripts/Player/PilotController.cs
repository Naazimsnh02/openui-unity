using UnityEngine;

namespace NeonOutpost
{
    /// <summary>
    /// First-person walking for play mode: WASD / arrows to move, hold the right mouse button to look,
    /// Shift to run. The mouse stays free otherwise so the HUD answers can be clicked.
    /// </summary>
    public sealed class PilotController : MonoBehaviour
    {
        private CharacterController _body;
        private Transform _camera;
        private float _yaw;
        private float _pitch;
        private float _fall;

        public bool InputEnabled = true;
        public static readonly Vector3 Start = new Vector3(-3.5f, 0f, -18f);
        public const float StartYaw = 8f;

        public static PilotController Create(Transform parent, Camera camera)
        {
            var go = new GameObject("Pilot");
            go.transform.SetParent(parent, false);
            go.transform.position = Start;
            var p = go.AddComponent<PilotController>();
            p._body = go.AddComponent<CharacterController>();
            p._body.height = 1.8f;
            p._body.radius = 0.35f;
            p._body.center = Vector3.up * 0.9f;
            p._body.stepOffset = 0.5f;
            p._camera = camera.transform;
            p._yaw = StartYaw;
            p._pitch = 4f;
            return p;
        }

        public void PlaceCamera()
        {
            _camera.position = transform.position + Vector3.up * 1.72f;
            _camera.rotation = Quaternion.Euler(_pitch, _yaw, 0f);
        }

        private void Update()
        {
            if (!InputEnabled) return;
            if (Input.GetMouseButton(1))
            {
                _yaw += Input.GetAxis("Mouse X") * 2.2f;
                _pitch = Mathf.Clamp(_pitch - Input.GetAxis("Mouse Y") * 2.2f, -70f, 70f);
            }
            var forward = Quaternion.Euler(0f, _yaw, 0f) * Vector3.forward;
            var right = Quaternion.Euler(0f, _yaw, 0f) * Vector3.right;
            var move = forward * Input.GetAxisRaw("Vertical") + right * Input.GetAxisRaw("Horizontal");
            if (move.sqrMagnitude > 1f) move.Normalize();
            float speed = Input.GetKey(KeyCode.LeftShift) ? 9f : 4.5f;
            _fall = _body.isGrounded ? -1f : _fall - 20f * Time.deltaTime;
            _body.Move((move * speed + Vector3.up * _fall) * Time.deltaTime);
        }

        private void LateUpdate()
        {
            if (InputEnabled) PlaceCamera();
        }
    }
}
