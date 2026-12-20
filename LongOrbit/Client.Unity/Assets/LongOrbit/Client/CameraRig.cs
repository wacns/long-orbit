using UnityEngine;

namespace LongOrbit.Client
{
    /// <summary>
    /// Orbit camera with pan and zoom. Rotation is limited (pitch clamp) so the view never flips,
    /// as the spec asks. The same rig serves the star-system diorama and the planet close-up.
    /// </summary>
    public sealed class CameraRig : MonoBehaviour
    {
        public Camera Cam;

        public Vector3 Target;
        public float Yaw = 20f;
        public float Pitch = 48f;
        public float Distance = 30f;
        /// <summary>Extra yaw added by the focused planet's spin, so the camera turns with the globe.</summary>
        public float FrameYaw;

        public float MinDistance = 9f, MaxDistance = 46f;
        public float MinPitch = 18f, MaxPitch = 82f;
        public float PanLimit = 9f;
        /// <summary>Raises the target on screen by this share of the half-height (room for the bottom panel).</summary>
        public float Lift;
        public bool AllowPan = true;

        private Vector3 _target;
        private float _yaw, _pitch, _distance, _lift;
        private bool _snapped;

        public void Snap()
        {
            _target = Target; _yaw = Yaw; _pitch = Pitch; _distance = Distance; _lift = Lift;
            _snapped = true;
            Apply();
        }

        public void Orbit(Vector2 deltaPixels)
        {
            float k = 180f / Mathf.Max(320f, Screen.width);
            Yaw += deltaPixels.x * k;
            Pitch = Mathf.Clamp(Pitch + deltaPixels.y * k, MinPitch, MaxPitch);
        }

        public void Pan(Vector2 deltaPixels)
        {
            if (!AllowPan) return;
            float worldPerPixel = 2f * Distance * Mathf.Tan(Cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1, Screen.height);
            Quaternion flat = Quaternion.Euler(0, Yaw + FrameYaw, 0);
            Target -= flat * new Vector3(deltaPixels.x, 0, -deltaPixels.y) * worldPerPixel;
            Vector3 planar = new Vector3(Target.x, 0, Target.z);
            if (planar.magnitude > PanLimit) planar = planar.normalized * PanLimit;
            Target = new Vector3(planar.x, 0, planar.z);
        }

        public void Zoom(float factor)
        {
            Distance = Mathf.Clamp(Distance * factor, MinDistance, MaxDistance);
        }

        private void LateUpdate()
        {
            if (!_snapped) { Snap(); return; }
            // Reduced motion: jump straight to the new view instead of easing.
            float t = Settings.ReducedMotion ? 1f : 1f - Mathf.Exp(-10f * Time.unscaledDeltaTime);
            _target = Vector3.Lerp(_target, Target, t);
            _yaw = Mathf.LerpAngle(_yaw, Yaw, t);
            _pitch = Mathf.Lerp(_pitch, Pitch, t);
            _distance = Mathf.Lerp(_distance, Distance, t);
            _lift = Mathf.Lerp(_lift, Lift, t);
            Apply();
        }

        private void Apply()
        {
            Quaternion rot = Quaternion.Euler(_pitch, _yaw + FrameYaw, 0);
            float drop = _distance * Mathf.Tan(Cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * _lift;
            Cam.transform.SetPositionAndRotation(_target - rot * Vector3.forward * _distance - rot * Vector3.up * drop, rot);
        }
    }
}
