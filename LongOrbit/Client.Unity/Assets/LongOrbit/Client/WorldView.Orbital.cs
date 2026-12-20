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
        /// <summary>Radius of a surface site's selection and guidance rings, in site units (was 1, twice the pad's).</summary>
        private const float SiteRingRadius = 0.7f;

        /// <summary>Platform size in unit-globe units (surface pads use SiteScale).</summary>
        public const float PlatformScale = 0.4f;
        /// <summary>Seconds for one platform orbit.</summary>
        private const float PlatformPeriod = 150f;
        /// <summary>Tilt of the platform orbit: slight, and different from the ring tilt (18, 0, 9) so the two read apart.</summary>
        private static readonly Quaternion PlatformTilt = Quaternion.Euler(-6f, 0f, 8f);
        /// <summary>Close-up camera over an orbital colony: a fixed yaw, so the platforms are seen circling.</summary>
        private const float PlatformViewYaw = 24f;

        /// <summary>
        /// Camera pitch over the platforms: steep enough that the near platforms stand clear below
        /// the planet's disc and the far ones mostly clear above it, flat enough that the whole orbit
        /// fits the short band between the top HUD and the colony sheet without shrinking the planet
        /// to a dot. The wider orbit outside a ring needs a flatter look. The distance and lift come
        /// from the band (WorldView.Hardware FitView), so the near platforms always stay above the sheet.
        /// </summary>
        private static float PlatformViewPitch(BodyView bv) { return bv.Layout.HasRing ? 27f : 34f; }

        // Platform extents for the band fit, in planet radii: the tallest facility (a tier 3
        // Generator's mast, 1.3 platform units x PlatformScale), the hub under the deck, and the
        // radiator fins either side.
        private const float PlatformFitTop = 0.5f, PlatformFitBottom = 0.15f, PlatformFitSide = 0.42f;

        /// <summary>Points the orbital view keeps in the band (world space): the whole platform orbit, with each platform's height and width, at every phase.</summary>
        private void PlatformFitPoints(BodyView bv)
        {
            _fitPoints.Clear();
            float r = ViewRadius(bv.Layout), orbit = PlatformOrbit(bv);
            Vector3 centre = bv.Root.position;
            Vector3 up = PlatformTilt * Vector3.up;
            const int samples = 24;
            for (int k = 0; k < samples; k++)
            {
                float a = Mathf.PI * 2f * k / samples;
                Vector3 dir = PlatformTilt * new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 at = centre + dir * (orbit * r);
                _fitPoints.Add(at + up * (PlatformFitTop * r));
                _fitPoints.Add(at - up * (PlatformFitBottom * r));
                _fitPoints.Add(at + dir * (PlatformFitSide * r));
                _fitPoints.Add(at - dir * (PlatformFitSide * r));
            }
        }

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
                var deck = NewObject("Deck", site.Root, MeshFactory.OrbitalPlatform(locked, SiteFar(bv)), SiteMat(bv));
                bv.Parts.Add(new HullPart { Renderer = deck.GetComponent<MeshRenderer>() });   // paint and night windows (WorldView.Hardware)
                var f = game.FindFacility(colony, s);
                // The facility stands on the deck (top at y = 0.07, as on a surface slab), revealed
                // from the ground up while it is first built (WorldView.Hardware).
                if (f != null) AddSiteModel(bv, site, game, f);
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
        /// lies across, and a radius a little larger than the pad (a surface pad's base is 0.5 site
        /// units across, so <see cref="SiteRingRadius"/> clears it without dwarfing the building).
        /// <paramref name="lift"/> raises a surface ring off the globe.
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
            size = r * SiteScale * SiteRingRadius;
        }
    }
}
