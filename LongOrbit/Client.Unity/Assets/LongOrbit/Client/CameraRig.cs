using UnityEngine;

namespace LongOrbit.Client
{
    /// <summary>
    /// Orbit camera with pan and zoom. Rotation is limited (pitch clamp) so the view never flips,
    /// as the spec asks. The same rig serves the star-system diorama and the planet close-up.
    ///
    /// Surface framing (v0.27.0, the colony close-up): with <see cref="Surface"/> on, Yaw and Pitch
    /// are measured in <see cref="SurfaceFrame"/>, a frame whose up is the colony's surface normal,
    /// so the camera looks across the ground at a fixed angle wherever the colony sits on its
    /// globe. Pinching out past <see cref="SurfaceDistance"/> blends towards the whole-globe view:
    /// at <see cref="MaxDistance"/> the camera looks down the normal at <see cref="GlobeCentre"/>.
    /// Switching the framing on or off hands the view over smoothly from where it was.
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

        /// <summary>Surface framing on: Yaw and Pitch are in <see cref="SurfaceFrame"/> (see the class summary).</summary>
        public bool Surface;
        /// <summary>World rotation of the surface frame: its up is the surface normal at the target. Written every frame.</summary>
        public Quaternion SurfaceFrame = Quaternion.identity;
        /// <summary>World centre of the globe the surface framing pulls back to.</summary>
        public Vector3 GlobeCentre;
        /// <summary>The close-up distance: up to here the view is the surface framing; beyond it, it blends to the globe.</summary>
        public float SurfaceDistance = 1f;
        /// <summary>Pitch in the surface frame at the whole-globe end of the pinch (90 looks straight down the normal).</summary>
        public float GlobePitch = 80f;

        private Vector3 _target;
        private float _yaw, _pitch, _distance, _lift;
        private bool _snapped;
        // Hand-over between framings: the rotation the view had when the framing switched, and how
        // much of it is still mixed in (1 at the switch, easing to 0).
        private bool _surfaceShown;
        private Quaternion _fromRot = Quaternion.identity;
        private float _handoff;

        /// <summary>0 in the surface close-up, 1 at the whole-globe end of the pinch; 0 when the surface framing is off.</summary>
        public float SurfaceBlend { get { return Surface ? Blend(_distance) : 0f; } }

        public void Snap()
        {
            _target = Target; _yaw = Yaw; _pitch = Pitch; _distance = Distance; _lift = Lift;
            _snapped = true;
            _surfaceShown = Surface;
            _handoff = 0f;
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
            if (Surface != _surfaceShown)
            {
                // The framing switched: Yaw and Pitch now mean angles in another frame, so easing the
                // numbers would swing the view. Take the new angles at once and blend the rotation
                // over from the one on screen instead.
                _surfaceShown = Surface;
                _fromRot = Cam.transform.rotation;
                _handoff = 1f;
                _yaw = Yaw;
                _pitch = Pitch;
            }
            _target = Vector3.Lerp(_target, Target, t);
            _yaw = Mathf.LerpAngle(_yaw, Yaw, t);
            _pitch = Mathf.Lerp(_pitch, Pitch, t);
            _distance = Mathf.Lerp(_distance, Distance, t);
            _lift = Mathf.Lerp(_lift, Lift, t);
            _handoff = Mathf.Lerp(_handoff, 0f, t);
            if (_handoff < 0.001f) _handoff = 0f;
            Apply();
        }

        /// <summary>Share of the way from the surface close-up to the whole-globe view at a distance, smoothed.</summary>
        private float Blend(float distance)
        {
            if (MaxDistance <= SurfaceDistance) return 0f;
            float s = Mathf.Clamp01((distance - SurfaceDistance) / (MaxDistance - SurfaceDistance));
            return s * s * (3f - 2f * s);
        }

        private void Apply()
        {
            Quaternion rot;
            Vector3 target = _target;
            if (Surface)
            {
                float s = Blend(_distance);
                rot = SurfaceFrame * Quaternion.Euler(Mathf.Lerp(_pitch, GlobePitch, s), _yaw, 0f);
                target = Vector3.Lerp(_target, GlobeCentre, s);
            }
            else rot = Quaternion.Euler(_pitch, _yaw + FrameYaw, 0);
            if (_handoff > 0f) rot = Quaternion.Slerp(rot, _fromRot, _handoff);
            float drop = _distance * Mathf.Tan(Cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * _lift;
            Cam.transform.SetPositionAndRotation(target - rot * Vector3.forward * _distance - rot * Vector3.up * drop, rot);
        }
    }
}
