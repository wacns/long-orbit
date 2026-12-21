using LongOrbit.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// Transients and Overdrive in the scene (v0.30.0): the live Transient crossing the home system,
    /// the hauler's detour to catch it, the station's Overdrive ring and amber hauler trails, and
    /// the hauler pad point the HUD's scene launch ring follows.
    ///
    /// - The Transient is one root under the system root: a camera-facing glow (MeshFactory.GlowQuad
    ///   with a per-kind additive material, drawn in GlowQueue with the other glows) and an engine
    ///   trail from the shared trail material with a per-kind colour ramp. No hull.
    /// - Its path is fitted to the view on the frame it is first seen: it enters at one side of the
    ///   band the HUD leaves free and leaves at the other, cast onto the plane of the orbits, so it is
    ///   on screen and tappable from its first frame. A later pan may move it off screen; the chip
    ///   still catches it. Reduced motion holds it still in the middle of its path.
    /// - Drawn only while a slot is live (not a cache offer), outside Calm mode, in the home
    ///   system's overview, and in a scripted run only when a check asks (<see cref="TransientsInSmoke"/>).
    /// - A catch: the catching hauler swings out to where the Transient was and back over the
    ///   flight (a cache, or a catch made unseen, flies to a point over the station). The Transient
    ///   waits there until the hauler has it.
    /// - Overdrive: hauler trails turn hot amber and longer, and a dashed amber ring turns round the
    ///   station (20 degrees a second; still with Reduced motion). Neither in Calm mode. The ring is
    ///   one shared additive material in GlowQueue, so at most one more SetPass, only during a burn.
    ///
    /// In scripted runs nothing here is drawn unless a check turns it on, so every pinned shot stays
    /// as it was.
    /// </summary>
    public sealed partial class WorldView
    {
        /// <summary>Set by a scripted check to draw Transients in a smoke run (they are hidden there otherwise).</summary>
        public static bool TransientsInSmoke;

        // ---- look (system units)
        private const float TransientGlowSize = 1.15f, TransientGoldenGlowSize = 1.6f;
        private const float TransientGlowIntensity = 1.8f, TransientGoldenIntensity = 2.4f, TransientGlowSoft = 2.2f;
        private const float TransientShimmerHz = 1.4f, TransientShimmer = 0.08f;
        private const float TransientTrailWidth = 0.32f, TransientTrailLength = 2.6f;
        private const float TransientLift = 0.4f, TransientArc = 0.3f;
        private const float TransientEdge = 0.12f;                        // viewport x where a path starts (or 1 - this)
        private const float TransientBandLow = 0.35f, TransientBandHigh = 0.60f;   // of the free band, from its top
        private const float TransientPickPixels = 56f;
        private const float CatchHoldUntil = 0.6f;                        // of the flight: the Transient waits for the hauler until then
        private const float CatchFallbackLift = 2f;                       // a cache or an unseen catch: the hauler swings to over the station
        // ---- Overdrive
        private const float OverdriveRingInner = 2.3f, OverdriveRingOuter = 2.55f;   // station-local units (the station is scaled 0.42)
        private const int OverdriveRingDashes = 12;
        private const float OverdriveRingDegreesPerSecond = 20f, OverdriveRingIntensity = 1.6f;
        private const float BurnTrailLength = 1.6f, BurnTrailWidth = 1.3f;

        /// <summary>Glow colours by kind (comet, pulsar, convoy, derelict, golden).</summary>
        private static readonly Color[] TransientColors =
        {
            new Color(0.45f, 0.95f, 1.00f, 1f),   // ice comet: teal
            new Color(0.72f, 0.50f, 1.00f, 1f),   // pulsar echo: violet
            new Color(0.45f, 1.00f, 0.55f, 1f),   // trade convoy: green
            new Color(0.72f, 0.80f, 0.90f, 1f),   // derelict: steel
            new Color(1.00f, 0.82f, 0.30f, 1f),   // golden derelict: gold
        };
        private static readonly Color OverdriveAmber = new Color(1f, 0.71f, 0.25f, 1f);

        private Transform _transientRoot, _transientGlow;
        private MeshRenderer _transientGlowRenderer;
        private TrailState _transientTrail;
        private readonly Material[] _transientMats = new Material[5];
        private readonly Gradient[] _transientGradients = new Gradient[5];
        private int _transientKindShown = -1;
        private long _transientPathSlot = -1;
        private Vector3 _transientFrom, _transientTo, _transientPos, _transientLastPos;
        private bool _transientShown;
        private long _transientSlotShown = -1;
        private float _transientPhase;

        // The catch in flight, as seen by the view.
        private long _catchSeenReturnMs;
        private Vector3 _catchPoint;
        private bool _catchHeld;
        private int _detourShip = -1;

        // Overdrive look.
        private Transform _odRing;
        private Material _odRingMat;
        private Gradient _burnGradient;
        private float _odRingAngle;
        private bool _amberShown;

        /// <summary>A live Transient is drawn in the scene.</summary>
        public bool TransientDrawn { get { return _transientShown && _transientRoot != null && _transientRoot.gameObject.activeInHierarchy; } }

        /// <summary>Where the drawn Transient is, in screen pixels (as HandleTap takes them); zero when none is drawn.</summary>
        public Vector2 TransientScreenPoint
        {
            get
            {
                if (!TransientDrawn || _app.Cam == null) return Vector2.zero;
                Vector3 sp = _app.Cam.WorldToScreenPoint(_transientPos);
                return sp.z > 0f ? new Vector2(sp.x, sp.y) : Vector2.zero;
            }
        }

        /// <summary>
        /// The band of the screen the Transients cross, in screen pixels (origin bottom-left): the band
        /// the HUD leaves free above the sheet, the whole width. Empty when none is drawn.
        /// </summary>
        public Rect TransientBand
        {
            get
            {
                if (!TransientDrawn) return new Rect(0f, 0f, 0f, 0f);
                Vector2 band = FreeBand();
                return new Rect(0f, Screen.height - band.y, Screen.width, band.y - band.x);
            }
        }

        /// <summary>The hauler that flew a catch detour on the last frame, or -1 for none.</summary>
        public int DetourShipId { get { return _detourShip; } }

        /// <summary>The station's Overdrive ring is drawn.</summary>
        public bool OverdriveLookOn { get { return _odRing != null && _odRing.gameObject.activeInHierarchy; } }

        /// <summary>The hauler trails are drawn in the Overdrive amber.</summary>
        public bool HaulerTrailsAmber { get { return _amberShown; } }

        /// <summary>The station in panel coordinates, for the verb dock's occlusion check; zero when it is not drawn.</summary>
        public Vector2 StationScreenPoint
        {
            get
            {
                var root = _app.Document != null ? _app.Document.rootVisualElement : null;
                if (!StationShown || _app.Cam == null || root == null || root.panel == null) return Vector2.zero;
                return RuntimePanelUtils.CameraTransformWorldToPanel(root.panel, _station.position, _app.Cam);
            }
        }

        /// <summary>
        /// The idle first hauler (or its pad) in the home-system overview: its point in screen pixels
        /// (origin bottom-left, as Camera.WorldToScreenPoint) and a hit radius in pixels. The drawn
        /// ship where there is one, else the station it waits at. False in any other view (a close-up,
        /// the galaxy map, another system), for any ship that is not a hauler, and behind the camera.
        /// </summary>
        public bool HaulerPadScreenPoint(int haulerId, out Vector2 p, out float radius)
        {
            p = Vector2.zero;
            radius = 0f;
            var cam = _app.Cam;
            if (cam == null || _app.GalaxyOpen || _app.FocusedBody >= 0 || _app.ViewSystem != 0 || _builtSystem != 0) return false;
            var ship = _app.Game.FindShip(haulerId);
            if (ship == null || ship.Role != ShipRole.Hauler) return false;
            Vector3 world;
            ShipView view;
            if (_ships.TryGetValue(haulerId, out view) && view.Root != null && view.Root.gameObject.activeInHierarchy) world = view.Root.position;
            else if (StationShown) world = _station.position;
            else return false;
            Vector3 sp = cam.WorldToScreenPoint(world);
            if (sp.z <= 0f) return false;
            p = new Vector2(sp.x, sp.y);
            radius = Mathf.Max(1f, PixelRadius(cam, world, 0.6f));
            return true;
        }

        // ------------------------------------------------------------------ build and rebuild

        /// <summary>Rebuild destroys the system root (at the end of the frame): forget the objects under it.</summary>
        private void ResetTransientViews()
        {
            _transientRoot = null;
            _transientGlow = null;
            _transientGlowRenderer = null;
            _transientTrail = null;
            _transientKindShown = -1;
            _transientPathSlot = -1;
            _transientShown = false;
            _transientSlotShown = -1;
            _odRing = null;
            _amberShown = false;
            _detourShip = -1;
        }

        private void EnsureTransientObjects()
        {
            if (_transientRoot != null && _transientRoot.parent == _root) return;
            _transientRoot = new GameObject("Transient").transform;
            _transientRoot.SetParent(_root, false);
            var glow = NewObject("Glow", _transientRoot, MeshFactory.GlowQuad(), TransientMaterial(0));
            _transientGlow = glow.transform;
            _transientGlowRenderer = glow.GetComponent<MeshRenderer>();
            _transientKindShown = -1;   // the kind's material and trail colours are set on the first frame it is drawn
            _transientTrail = NewTrail(_transientRoot, ShipRole.Scout, 0f, TransientTrailWidth, TransientTrailLength);
            _transientRoot.gameObject.SetActive(false);
        }

        /// <summary>The kind's glow material, made once and kept across rebuilds (index 0-4: comet to golden).</summary>
        private Material TransientMaterial(int index)
        {
            if (_transientMats[index] == null)
            {
                bool golden = index == 4;
                _transientMats[index] = Glow(Additive(TransientColors[index], golden ? TransientGoldenIntensity : TransientGlowIntensity, TransientGlowSoft));
                _transientMats[index].name = "Transient " + index;
            }
            return _transientMats[index];
        }

        private Gradient TransientGradient(int index)
        {
            if (_transientGradients[index] == null) _transientGradients[index] = TrailGradient(TransientColors[index]);
            return _transientGradients[index];
        }

        private static int KindIndex(TransientKind kind)
        {
            return Mathf.Clamp((int)kind - 1, 0, TransientColors.Length - 1);
        }

        // ------------------------------------------------------------------ per frame: the Transient

        /// <summary>
        /// Per frame in the system view, after the anomalies: places the live Transient, notes a new
        /// catch, and hides everything where it must not be drawn.
        /// </summary>
        private void UpdateTransient(Game game, double seconds)
        {
            EnsureTransientObjects();
            _detourShip = -1;   // set again by TransientDetour this frame
            long now = _app.NowMs;
            var cam = _app.Cam;
            NoteCatch(game);

            bool allowed = !Settings.CalmMode && _app.ViewSystem == 0 && _builtSystem == 0 && _app.FocusedBody < 0 && !_app.GalaxyOpen
                           && (!_app.SmokeMode || TransientsInSmoke) && cam != null;
            var info = game.CurrentTransient();
            bool show = false;
            int kind = 0;
            long owner = -1;
            Vector3 pos = _transientPos;
            if (allowed && info.Live && !info.FromCache && info.Kind != TransientKind.None)
            {
                if (_transientPathSlot != info.Slot) FitTransientPath(cam, game, info.Slot);
                float t = Settings.ReducedMotion ? 0.5f : Progress(info.AppearMs, info.LeaveMs, now);
                pos = Vector3.Lerp(_transientFrom, _transientTo, t) + Vector3.up * (TransientArc * Mathf.Sin(Mathf.PI * t));
                kind = KindIndex(info.Kind);
                owner = info.Slot;
                show = true;
            }
            else if (allowed && _catchHeld && game.CatchInFlight)
            {
                // Caught: it waits where it was until the hauler reaches it.
                var c = game.State.Catch;
                long flight = game.Config.CatchFlightSeconds * 1000L;
                if (Progress(c.ReturnMs - flight, c.ReturnMs, now) < CatchHoldUntil)
                {
                    pos = _catchPoint;
                    kind = KindIndex(c.Kind);
                    owner = c.Slot;
                    show = true;
                }
            }

            if (_transientRoot.gameObject.activeSelf != show) _transientRoot.gameObject.SetActive(show);
            Vector3 move = pos - _transientLastPos;
            if (!show)
            {
                TickTrail(_transientTrail, false, false, Vector3.zero, -1);
                _transientShown = false;
                _transientSlotShown = -1;
                return;
            }

            if (kind != _transientKindShown)
            {
                _transientKindShown = kind;
                _transientGlowRenderer.sharedMaterial = TransientMaterial(kind);
                _transientTrail.Trail.colorGradient = TransientGradient(kind);
            }
            _transientPos = pos;
            _transientRoot.position = pos;
            _transientGlow.rotation = cam.transform.rotation;
            // A soft shimmer on the glow; Reduced motion: steady.
            if (!Settings.ReducedMotion) _transientPhase = (_transientPhase + Time.unscaledDeltaTime * TransientShimmerHz) % 1f;
            float size = kind == 4 ? TransientGoldenGlowSize : TransientGlowSize;
            float shimmer = Settings.ReducedMotion ? 1f : 1f + TransientShimmer * Mathf.Sin(_transientPhase * Mathf.PI * 2f);
            _transientGlow.localScale = Vector3.one * (size * shimmer);
            // The trail only while it moves (held still under Reduced motion or while it waits for the hauler).
            bool moving = move.sqrMagnitude > 1e-8f && !Settings.ReducedMotion;
            TickTrail(_transientTrail, true, moving, move, (int)(owner & 0x3FFFFFFF));
            _transientLastPos = pos;
            _transientShown = true;
            _transientSlotShown = owner;
        }

        /// <summary>
        /// Fixes the path of slot <paramref name="slot"/> in world space from the camera now: entry at
        /// one side of the free band, exit at the other (the side from the slot's own hash), both at
        /// 35-60% down the band, cast onto the plane of the orbits and lifted a little.
        /// </summary>
        private void FitTransientPath(Camera cam, Game game, long slot)
        {
            _transientPathSlot = slot;
            ulong h = Rng.Hash(game.State.UniverseSeed, Game.TransientStream, slot, 2);
            bool fromRight = (h & 1UL) != 0;
            float y0 = Mathf.Lerp(TransientBandLow, TransientBandHigh, ((h >> 8) % 1000UL) / 999f);
            float y1 = Mathf.Lerp(TransientBandLow, TransientBandHigh, ((h >> 24) % 1000UL) / 999f);
            float e0 = fromRight ? 1f - TransientEdge : TransientEdge;
            _transientFrom = CastToPlane(cam, e0, BandViewportY(y0)) + Vector3.up * TransientLift;
            _transientTo = CastToPlane(cam, 1f - e0, BandViewportY(y1)) + Vector3.up * TransientLift;
            _transientLastPos = _transientFrom;
            if (_transientTrail != null) _transientTrail.Trail.Clear();
        }

        /// <summary>Viewport y (0 at the bottom) of a point <paramref name="fromTop"/> of the way down the free band.</summary>
        private float BandViewportY(float fromTop)
        {
            Vector2 band = FreeBand();
            float pixelsFromTop = Mathf.Lerp(band.x, band.y, fromTop);
            return 1f - pixelsFromTop / Mathf.Max(1f, Screen.height);
        }

        /// <summary>The band the HUD leaves free, in pixels from the top (top, bottom); the whole screen without a HUD.</summary>
        private Vector2 FreeBand()
        {
            Vector2 band = _app.Hud != null ? _app.Hud.FreeBandPixels() : new Vector2(0f, Screen.height);
            if (band.y - band.x < 1f) band = new Vector2(0f, Screen.height);
            return band;
        }

        /// <summary>Where a viewport point's ray meets the plane of the orbits (y = 0); along the view if it misses.</summary>
        private Vector3 CastToPlane(Camera cam, float vx, float vy)
        {
            Ray ray = cam.ViewportPointToRay(new Vector3(vx, vy, 0f));
            if (ray.direction.y < -1e-3f)
            {
                float t = -ray.origin.y / ray.direction.y;
                return ray.origin + ray.direction * t;
            }
            return ray.origin + ray.direction * Mathf.Max(10f, _app.Rig != null ? _app.Rig.Distance : 37f);
        }

        // ------------------------------------------------------------------ the catch

        /// <summary>
        /// On the first frame a catch is seen, fixes where its hauler flies: where the Transient was
        /// drawn, or over the station for a cache, a catch made where it was not drawn, or after a load.
        /// </summary>
        private void NoteCatch(Game game)
        {
            var c = game.State.Catch;
            long ret = c != null ? c.ReturnMs : 0;
            if (ret == _catchSeenReturnMs) return;
            _catchSeenReturnMs = ret;
            if (ret <= 0) { _catchHeld = false; return; }
            _catchHeld = !c.FromCache && _transientShown && _transientSlotShown == c.Slot;
            if (_catchHeld) _catchPoint = _transientPos;
            else _catchPoint = (_station != null ? _station.position : Vector3.zero) + Vector3.up * CatchFallbackLift;
        }

        /// <summary>
        /// A hauler's drawn position with its catch detour: the catching hauler swings from its route
        /// out to the catch point and back over the flight (sin of the flight's progress), without
        /// leaving its route. Every other ship keeps <paramref name="routePos"/>.
        /// </summary>
        private Vector3 TransientDetour(Ship ship, Vector3 routePos)
        {
            var game = _app.Game;
            var c = game.State.Catch;
            if (c == null || c.ReturnMs <= 0 || ship.Id != c.ShipId || _builtSystem != 0) return routePos;
            long flight = game.Config.CatchFlightSeconds * 1000L;
            float u = Progress(c.ReturnMs - flight, c.ReturnMs, _app.NowMs);
            if (u <= 0f || u >= 1f) return routePos;
            _detourShip = ship.Id;
            return Vector3.Lerp(routePos, _catchPoint, Mathf.Sin(Mathf.PI * u));
        }

        /// <summary>The drawn Transient if a tap lands within reach (at least 56 pixels). <paramref name="best"/> is the screen distance to beat.</summary>
        private bool PickTransient(Camera cam, Vector2 screen, float minPixels, ref float best)
        {
            if (!TransientDrawn || cam == null) return false;
            var info = _app.Game.CurrentTransient();
            if (!info.Live || info.FromCache) return false;   // a caught one waiting for its hauler is not caught twice
            float d = ScreenDistance(cam, _transientPos, screen);
            float reach = Mathf.Max(minPixels, TransientPickPixels);
            if (d >= reach || d >= best) return false;
            best = d;
            return true;
        }

        // ------------------------------------------------------------------ Overdrive

        /// <summary>
        /// Per frame after the ships: while Overdrive runs (outside Calm mode), hot amber hauler
        /// trails, longer and wider, and the turning ring round the station; both off otherwise.
        /// Each hauler's trail colour changes only when its own state differs, which covers the
        /// burn's start and end, a rebuilt system, new ships and Calm mode switched mid-burn.
        /// </summary>
        private void UpdateOverdriveLook(Game game)
        {
            bool on = game.OverdriveActive && !Settings.CalmMode && (!_app.SmokeMode || TransientsInSmoke);

            // The station ring.
            bool ring = on && _station != null;
            if (ring && (_odRing == null || _odRing.parent != _station))
            {
                if (_odRingMat == null)
                {
                    _odRingMat = Glow(Additive(OverdriveAmber, OverdriveRingIntensity, 0f));
                    _odRingMat.SetFloat("_Cull", 0f);
                    _odRingMat.name = "Overdrive ring";
                }
                _odRing = NewObject("Overdrive ring", _station, MeshFactory.DashedRing(OverdriveRingInner, OverdriveRingOuter, OverdriveRingDashes), _odRingMat).transform;
            }
            if (_odRing != null && _odRing.parent == _station)
            {
                if (_odRing.gameObject.activeSelf != ring) _odRing.gameObject.SetActive(ring);
                if (ring)
                {
                    if (!Settings.ReducedMotion) _odRingAngle = (_odRingAngle + OverdriveRingDegreesPerSecond * Time.unscaledDeltaTime) % 360f;
                    // Flat on the plane of the orbits, whatever the station's own tilt and spin.
                    _odRing.rotation = Quaternion.Euler(0f, _odRingAngle, 0f);
                }
            }

            // The hauler trails.
            EnsureTrailAssets();
            if (_burnGradient == null) _burnGradient = BurnGradient(OverdriveAmber);
            bool all = true, any = false;
            foreach (var kv in _ships)
            {
                var view = kv.Value;
                if (view.Role != ShipRole.Hauler || view.Trail == null) continue;
                any = true;
                if (view.Amber != on)
                {
                    view.Amber = on;
                    view.Trail.Trail.colorGradient = on ? _burnGradient : _haulerGradient;
                }
                if (!on) { all = false; continue; }
                // TickTrail sets the length and width each frame from the ship's own, for a shown ship only;
                // the burn draws them longer and wider. Only where TickTrail set them this frame, or the factors would compound.
                if (view.Trail.LastFrame != Time.frameCount || !view.Trail.Shown) continue;
                var tr = view.Trail.Trail;
                tr.time = Mathf.Min(tr.time * BurnTrailLength, TrailMaxTime);
                tr.widthMultiplier *= BurnTrailWidth;
            }
            _amberShown = on && any && all;
        }

        /// <summary>The burn's trail: white-hot for longer, then the Overdrive amber, held bright before it fades.</summary>
        private static Gradient BurnGradient(Color c)
        {
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.Lerp(Color.white, c, 0.6f), 0.3f), new GradientColorKey(c, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.85f, 0.5f), new GradientAlphaKey(0f, 1f) });
            return g;
        }
    }
}
