using LongOrbit.Core;
using UnityEngine;

namespace LongOrbit.Client
{
    /// <summary>
    /// Orbital platforms (v0.12.0): a colony on a gas giant has no surface pads. Its sites are
    /// ring-station platforms circling the planet on a tilted orbit, each carrying its facility.
    /// The orbit frame hangs off the body root, not the spinning globe, and the platforms' angle
    /// comes from the clock, so rebuilding the sites never makes them jump. Picking, labels, the
    /// selection ring and the guide ring all go through the Site* helpers here, which also serve
    /// surface sites.
    /// </summary>
    public sealed partial class WorldView
    {
        /// <summary>Platform size in unit-globe units (surface pads use SiteScale).</summary>
        public const float PlatformScale = 0.4f;
        /// <summary>Seconds for one platform orbit.</summary>
        private const float PlatformPeriod = 150f;
        /// <summary>Tilt of the platform orbit: slight, and different from the ring tilt (18, 0, 9) so the two read apart.</summary>
        private static readonly Quaternion PlatformTilt = Quaternion.Euler(-6f, 0f, 8f);
        /// <summary>Close-up camera over an orbital colony: a fixed yaw, so the platforms are seen circling.</summary>
        private const float PlatformViewYaw = 24f;
        /// <summary>
        /// Raises the planet further up the screen than a surface close-up (0.3): the near half of
        /// the orbit hangs below the planet and must clear the colony sheet (up to about 60% of a
        /// portrait screen, tab bar included).
        /// </summary>
        private const float PlatformViewLift = 0.32f;   // centres the planet between the contract card and the colony sheet

        /// <summary>
        /// Camera pitch over the platforms: steep enough that the far side of the orbit clears the
        /// planet's disc, flat enough that the near side stays above the colony sheet. The wider
        /// orbit outside a ring needs a flatter look.
        /// </summary>
        private static float PlatformViewPitch(BodyView bv) { return bv.Layout.HasRing ? 30f : 40f; }

        /// <summary>
        /// Camera distance in planet radii. A portrait screen with the 50 degree vertical field of
        /// view shows about 0.26 distance either side of the centre, which must hold the orbit and a
        /// platform: 9 radii for the plain orbit, about 12 outside a ring.
        /// </summary>
        private static float PlatformViewDistance(BodyView bv) { return Mathf.Max(9f, (PlatformOrbit(bv) + 0.55f) / 0.25f); }

        /// <summary>Orbit radius of the platforms in unit-globe units: just outside the halo, or outside the ring.</summary>
        private static float PlatformOrbit(BodyView bv) { return bv.Layout.HasRing ? 2.4f : 1.65f; }

        /// <summary>Builds one platform per orbital site, locked ones dimmed, each with its facility model.</summary>
        private void BuildPlatforms(BodyView bv, Game game, Colony colony, int count, int unlocked)
        {
            if (bv.OrbitFrame == null)
            {
                bv.OrbitFrame = new GameObject("Platform orbit").transform;
                bv.OrbitFrame.SetParent(bv.Root, false);
                bv.OrbitFrame.localRotation = PlatformTilt;
                bv.OrbitFrame.localScale = Vector3.one * ViewRadius(bv.Layout);
            }
            for (int s = 0; s < count; s++)
            {
                var site = new SiteView { Slot = s, Orbital = true, LocalDir = Vector3.forward };
                site.Root = new GameObject("Platform " + s).transform;
                site.Root.SetParent(bv.OrbitFrame, false);
                site.Root.localScale = Vector3.one * PlatformScale;

                bool locked = s >= unlocked;
                NewObject("Deck", site.Root, MeshFactory.OrbitalPlatform(locked), _siteMat);
                var f = game.FindFacility(colony, s);
                if (f != null)
                {
                    var model = NewObject("Model", site.Root, MeshFactory.Facility(f.Level == 0 ? FacilityType.None : f.Type, MeshFactory.FacilityTier(f.Level)), _siteMat);
                    model.transform.localPosition = new Vector3(0, 0.05f, 0);
                    model.transform.localScale = Vector3.one * 0.82f;
                    if (f.Level > 0 && f.UpgradeEndMs > 0)
                        NewObject("Scaffold", model.transform, MeshFactory.UpgradeScaffold(), _siteMat);
                    if (f.Level > 0) site.Model = model.GetComponent<MeshRenderer>();
                }
                bv.Sites.Add(site);
            }
            // No rovers: there is no ground to drive on.
        }

        /// <summary>Moves the platforms along their orbit for this moment. Evenly spaced, decks level with the orbit, fronts facing the planet.</summary>
        private void PlacePlatforms(BodyView bv, double seconds)
        {
            if (!bv.Orbital || bv.Sites.Count == 0) return;
            float radius = PlatformOrbit(bv);
            int count = bv.Sites.Count;
            double turn = seconds / PlatformPeriod % 1.0;
            foreach (var site in bv.Sites)
            {
                if (!site.Orbital) continue;
                double a = (turn + (double)site.Slot / count) * System.Math.PI * 2.0;
                var dir = new Vector3((float)System.Math.Cos(a), 0f, (float)System.Math.Sin(a));
                site.LocalDir = dir;
                site.Root.localPosition = dir * radius;
                // Facilities face +Z: the harvester's intake points down at the gas.
                site.Root.localRotation = Quaternion.LookRotation(-dir, Vector3.up);
            }
        }

        /// <summary>The completion flash at a platform. It goes under the orbit frame (which lasts), not the platform (rebuilt on completion).</summary>
        private void StartPlatformPulse(BodyView bv, int slot, Color color, long nowMs)
        {
            if (bv.OrbitFrame == null) return;
            foreach (var site in bv.Sites)
            {
                if (site.Slot != slot || !site.Orbital) continue;
                Vector3 local = site.Root.localPosition + site.Root.localRotation * (Vector3.up * (0.09f * PlatformScale));
                StartPulseAt(bv.OrbitFrame, local, site.Root.localRotation, PlatformScale, color, nowMs);
                return;
            }
        }

        // ------------------------------------------------------------------ site geometry (surface and orbit)

        /// <summary>World point a tap on the site aims at: just above the pad, or on the platform deck.</summary>
        private Vector3 SiteAnchor(BodyView bv, SiteView site)
        {
            if (site.Orbital) return site.Root.position + site.Root.up * (ViewRadius(bv.Layout) * PlatformScale * 0.1f);
            return bv.Root.position + bv.Globe.rotation * site.LocalDir * ViewRadius(bv.Layout) * 1.08f;
        }

        /// <summary>
        /// True when the site faces the camera. A surface site must be on the near hemisphere
        /// (<paramref name="minDot"/> is the cosine limit); a platform only has to be clear of the
        /// planet's disc, since it floats above the limb.
        /// </summary>
        private bool SiteVisible(BodyView bv, SiteView site, Vector3 toCam, float minDot)
        {
            if (!site.Orbital) return Vector3.Dot(bv.Globe.rotation * site.LocalDir, toCam) >= minDot;
            Vector3 p = site.Root.position - bv.Root.position;
            float along = Vector3.Dot(p, toCam);
            if (along >= 0f) return true;
            return (p - toCam * along).magnitude > ViewRadius(bv.Layout) * 1.02f;
        }

        /// <summary>Where a site's label hangs: above the building.</summary>
        private Vector3 SiteLabelPoint(BodyView bv, SiteView site)
        {
            float r = ViewRadius(bv.Layout);
            if (site.Orbital) return site.Root.position + site.Root.up * (r * PlatformScale * 1.45f);
            return bv.Root.position + bv.Globe.rotation * site.LocalDir * r * (1f + SiteScale * 1.45f);
        }

        /// <summary>
        /// Placement of a flat ring round a site (selection, guidance): its centre, the normal it
        /// lies across, and a radius as big as the pad. <paramref name="lift"/> raises a surface ring off the globe.
        /// </summary>
        private void SiteRing(BodyView bv, SiteView site, float lift, out Vector3 pos, out Vector3 up, out float size)
        {
            float r = ViewRadius(bv.Layout);
            if (site.Orbital)
            {
                up = site.Root.up;
                pos = site.Root.position + up * (r * PlatformScale * 0.09f);
                size = r * PlatformScale;
                return;
            }
            up = bv.Globe.rotation * site.LocalDir;
            pos = bv.Root.position + up * r * lift;
            size = r * SiteScale;
        }
    }
}
