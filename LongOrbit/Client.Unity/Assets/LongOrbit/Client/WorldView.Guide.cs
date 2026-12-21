using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// The guidance ring: a gold additive ring that breathes around the world, building site or
    /// star the guide wants tapped next (see Guide and Hud.Guide). It hangs off WorldView's own
    /// transform, so it survives system rebuilds and serves the system view and the galaxy map.
    /// </summary>
    public sealed partial class WorldView
    {
        private static readonly Color GuideGold = new Color(1f, 0.84f, 0.42f, 1f);
        private const float GuideBreathSeconds = 1.3f;

        /// <summary>Set by the HUD: the guide's world target, or null.</summary>
        public GuideTarget GuideFocus;

        private Transform _guideRing;
        private Material _guideMat;

        /// <summary>True while the guidance ring is drawn.</summary>
        public bool GuideShown { get { return _guideRing != null && _guideRing.gameObject.activeSelf; } }

        /// <summary>
        /// Where the guidance ring is drawn, in panel coordinates (as VisualElement.worldBound), and
        /// its radius there; false while it is not drawn or is behind the camera. The coach marks
        /// (Hud.Verbs) keep their card off it, and the scripted checks pick there.
        /// </summary>
        public bool GuideRingPanel(out Vector2 centre, out float radius)
        {
            centre = Vector2.zero;
            radius = 0f;
            var root = _app.Document != null ? _app.Document.rootVisualElement : null;
            var cam = _app.Cam;
            if (!GuideShown || cam == null || root == null || root.panel == null) return false;
            Vector3 pos = _guideRing.position;
            if (cam.WorldToScreenPoint(pos).z <= 0f) return false;
            centre = RuntimePanelUtils.CameraTransformWorldToPanel(root.panel, pos, cam);
            // The ring's outer edge, beside its centre as the camera sees it.
            float worldRadius = _guideRing.localScale.x * 1.08f;
            Vector2 edge = RuntimePanelUtils.CameraTransformWorldToPanel(root.panel, pos + cam.transform.right * worldRadius, cam);
            radius = (edge - centre).magnitude;
            return !float.IsNaN(radius);
        }

        /// <summary>Places the ring for this frame. Called at the end of the system and galaxy updates.</summary>
        private void UpdateGuideRing(Camera cam)
        {
            Vector3 pos, normal;
            float size;
            if (!GuideRingPlace(cam, out pos, out normal, out size))
            {
                if (_guideRing != null && _guideRing.gameObject.activeSelf) _guideRing.gameObject.SetActive(false);
                return;
            }
            if (_guideRing == null)
            {
                _guideMat = Additive(GuideGold, 1.6f, 0f);
                _guideMat.SetFloat("_Cull", 0f);
                _guideRing = NewObject("Guide ring", transform, MeshFactory.Ring(1.0f, 1.08f, Color.white, Color.white), _guideMat).transform;
            }
            if (!_guideRing.gameObject.activeSelf) _guideRing.gameObject.SetActive(true);

            // Reduced motion: a steady ring at mid brightness.
            float wave = Settings.ReducedMotion ? 0.5f : 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * Mathf.PI * 2f / GuideBreathSeconds);
            _guideRing.position = pos;
            _guideRing.rotation = Quaternion.FromToRotation(Vector3.up, normal);
            _guideRing.localScale = Vector3.one * size * (1f + 0.14f * wave);
            _guideMat.SetFloat(IntensityId, 0.9f + 1.4f * wave);
        }

        private bool GuideRingPlace(Camera cam, out Vector3 pos, out Vector3 normal, out float size)
        {
            pos = Vector3.zero;
            normal = Vector3.up;
            size = 1f;
            var target = GuideFocus;
            if (target == null) return false;

            if (_app.GalaxyOpen)
            {
                if (target.Kind != GuideKind.Star || target.Id < 0 || target.Id >= _starViews.Count) return false;
                var sv = _starViews[target.Id];
                pos = sv.Root.position;
                size = sv.Body.localScale.x * 2.1f + 0.7f;
                normal = (cam.transform.position - pos).normalized;
                return true;
            }

            if (target.Kind == GuideKind.Body && _app.FocusedBody < 0)
            {
                var view = FindView(target.Id);
                if (view == null) return false;
                pos = view.Root.position;
                size = ViewRadius(view.Layout) * 1.9f;
                normal = (cam.transform.position - pos).normalized;
                return true;
            }

            if (target.Kind == GuideKind.Site && _app.FocusedBody == target.Id)
            {
                var view = FindView(target.Id);
                if (view == null) return false;
                Vector3 toCam = (cam.transform.position - view.Root.position).normalized;
                foreach (var site in view.Sites)
                {
                    if (site.Slot != target.Slot) continue;
                    if (!SiteVisible(view, site, toCam, 0.1f)) return false;   // on the far side of the planet
                    SiteRing(view, site, 1.04f, out pos, out normal, out size);
                    return true;
                }
            }
            return false;
        }
    }
}
