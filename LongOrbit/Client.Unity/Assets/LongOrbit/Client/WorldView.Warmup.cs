using System.Collections.Generic;
using LongOrbit.Core;
using UnityEngine;

namespace LongOrbit.Client
{
    /// <summary>
    /// Startup help for the loading screen (GameApp.Startup), so nothing hitches once it has gone:
    ///
    ///  - PrepareMeshes generates the procedural meshes the first view needs, a few at a time, before
    ///    the view is created. MeshFactory caches every mesh, so Init and Rebuild then only look them up.
    ///
    ///  - The warm-up puts one small instance of every kind of thing the game draws later but not in
    ///    its first frame (a ship with its engine trail, a building on its pad, a ring seen from both
    ///    sides, a completion pulse, a jump streak) in front of the real camera for a few frames while
    ///    the loading screen covers the view. A shader variant is compiled, and on Metal and Vulkan its
    ///    pipeline state is built, the first time it is drawn with a given vertex layout, blend state
    ///    and render target. Drawing through the game's own camera gets all of those exactly right,
    ///    which a shader variant collection or an off-screen camera cannot promise. The star system
    ///    itself goes on stage just before, so its shaders (planet, atmosphere, sky, corona) are
    ///    compiled under the loading screen too.
    ///
    ///  - HoldSystem lets the startup spread that over frames: first only the sky and the star field
    ///    are drawn, then the star system, then the warm-up objects. Each frame compiles its own share
    ///    and the progress bar moves in between, where one frame would otherwise pay for everything.
    /// </summary>
    public sealed partial class WorldView
    {
        /// <summary>Frames the warm-up objects are drawn for: the trail needs two frames of movement before it has anything to draw.</summary>
        public const int WarmupFrames = 4;

        private Transform _warmRoot, _warmTrailCarrier;
        private readonly List<Material> _warmMaterials = new List<Material>();
        private bool _systemHeld;

        /// <summary>
        /// Startup only. While held, the star system Init has built stays off stage and LateUpdate
        /// leaves the view alone (it would put the system straight back, see UpdateViewMode), so the
        /// frame drawn meanwhile shows the sky and the star field alone. Releasing puts the system on
        /// stage for the frame that follows. The startup holds it for one frame.
        /// </summary>
        public void HoldSystem(bool hold)
        {
            _systemHeld = hold;
            if (_root != null && _app != null) _root.gameObject.SetActive(!hold && !_app.GalaxyOpen);
        }

        /// <summary>
        /// Generates the meshes the first view of <paramref name="app"/>'s game will ask for, one batch per
        /// step, and yields the share done (0 to 1) after each. Call before the view exists; anything
        /// it misses is simply generated on first use, as before.
        /// </summary>
        public static IEnumerator<float> PrepareMeshes(GameApp app)
        {
            var game = app.Game;
            var system = game.GetSystem(app.ViewSystem);
            var bodies = system.Layout.Bodies;
            int total = bodies.Count + 5, done = 0;

            MeshFactory.StarField(7, app.SkyMaterial == null);
            yield return (float)++done / total;

            MeshFactory.SmoothSphere(2);   // sky
            MeshFactory.SmoothSphere(3);   // atmosphere shells
            MeshFactory.SmoothSphere(4);   // the star
            MeshFactory.GlowQuad();
            yield return (float)++done / total;

            foreach (var layout in bodies)
            {
                var state = game.FindBody(layout.Id);
                // The same choice UpdateWorld makes: an unsurveyed world is drawn as an unknown one.
                MeshFactory.Planet(state != null && state.Surveyed ? state.Type : BodyType.Unknown, layout.VisualSeed);
                yield return (float)++done / total;
            }

            if (app.ViewSystem == 0)
            {
                // v0.31.0: the tier the era shown draws, and the next one while the station
                // upgrades into it (an era level, or the next level look), so the pull-back never
                // bakes a mesh in the middle of the ceremony.
                MeshFactory.Station(StationTierFor(game, ShownEra(game), game.StationLevel()));
                int next = NextStationTier(game);
                if (next > 0) MeshFactory.Station(next);
                MeshFactory.StationScaffold();
            }
            yield return (float)++done / total;

            foreach (var ship in game.State.Ships)
            {
                MeshFactory.Ship(ship.Role);
                MeshFactory.Ship(ship.Role, true);   // the system view draws ships at far detail (WorldView.Hardware)
            }
            yield return (float)++done / total;

            // Colonies in view: pads, the buildings on them and what moves between them, at the far
            // detail the system view draws them with (WorldView.Hardware). A building going up shows
            // its tier 1 model; the rest of the hull meshes are made one per frame after Ready.
            MeshFactory.Pad(false, true);
            MeshFactory.Pad(true, true);
            foreach (var colony in game.State.Colonies)
            {
                if (WorldGenerator.SystemOf(colony.BodyId) != app.ViewSystem) continue;
                foreach (var f in colony.Facilities)
                {
                    MeshFactory.Facility(f.Type, f.Level == 0 ? 1 : MeshFactory.FacilityTier(f.Level), true);
                    // v0.31.0: the next look of a facility upgrading into one (Lv 15, 20 or 25 among them).
                    int next = NextFacilityTier(f);
                    if (next > 0) MeshFactory.Facility(f.Type, next, true);
                }
                MeshFactory.Rover(true);
            }
            yield return 1f;
        }

        /// <summary>True while the warm-up objects exist.</summary>
        public bool WarmingUp { get { return _warmRoot != null; } }

        // ------------------------------------------------------------------ next looks (v0.31.0)

        /// <summary>The station tier drawn for an era and level: 5 in era 4, 4 in era 3, else the level's (WorldView.StationTierShown).</summary>
        private static int StationTierFor(Game game, int era, int level)
        {
            return era >= 4 ? 5 : era >= 3 ? 4 : MeshFactory.StationTier(level);
        }

        /// <summary>
        /// The station tier the upgrade under way will bring (the era of its target level, one of
        /// GameConfig.StationEraLevels, or the target level's own look), when it differs from the
        /// one drawn now; else 0.
        /// </summary>
        private static int NextStationTier(Game game)
        {
            if (!game.StationUpgrading()) return 0;
            int target = game.StationLevel() + 1;
            int era = Mathf.Max(ShownEra(game), Game.StationEra(game.Config, target));
            int now = StationTierFor(game, ShownEra(game), game.StationLevel());
            int next = StationTierFor(game, era, target);
            return next != now ? next : 0;
        }

        /// <summary>
        /// The facility tier the levels under way (the one being built and any queued behind it)
        /// will reach, when it differs from the current look (Lv 4, 7, 15, 20 and 25); else 0. Read
        /// from the tier rule itself, not from the rules' breakpoints.
        /// </summary>
        private static int NextFacilityTier(Facility f)
        {
            if (f.Level <= 0 || f.UpgradeEndMs <= 0) return 0;
            int now = MeshFactory.FacilityTier(f.Level);
            int top = f.Level + 1 + Mathf.Clamp(f.QueuedLevels, 0, 64);
            for (int level = f.Level + 1; level <= top; level++)
            {
                int tier = MeshFactory.FacilityTier(level);
                if (tier != now) return tier;
            }
            return 0;
        }

        private float _nextLooksAt;
        private int _nextLooksCursor;

        /// <summary>
        /// While the game runs: bakes, at most one mesh a frame and a pass a second, the next look of
        /// the station (an upgrade into an era level) and of every facility in view upgrading into a
        /// new tier, near and far detail, so the swap at the end of the job (or of the pull-back)
        /// finds it cached. MeshFactory caches every mesh, so a look already made costs a lookup.
        /// </summary>
        private void WarmNextLooks(Game game)
        {
            if (_app == null || !_app.Ready || WarmingUp) return;
            float now = Time.unscaledTime;
            if (now < _nextLooksAt) return;
            int index = 0;
            if (_builtSystem == 0)
            {
                int station = NextStationTier(game);
                if (station > 0 && index++ == _nextLooksCursor) { MeshFactory.Station(station); _nextLooksCursor++; return; }
            }
            foreach (var colony in game.State.Colonies)
            {
                if (WorldGenerator.SystemOf(colony.BodyId) != _builtSystem) continue;
                foreach (var f in colony.Facilities)
                {
                    int next = NextFacilityTier(f);
                    if (next <= 0) continue;
                    if (index++ == _nextLooksCursor) { MeshFactory.Facility(f.Type, next, true); _nextLooksCursor++; return; }
                    if (index++ == _nextLooksCursor) { MeshFactory.Facility(f.Type, next, false); _nextLooksCursor++; return; }
                }
            }
            // Every next look is made: look again in a second.
            _nextLooksCursor = 0;
            _nextLooksAt = now + 1f;
        }

        /// <summary>
        /// Creates the warm-up objects in front of the camera. They are made by the same helpers as
        /// the real ones (NewObject, NewLine, NewShipTrail, Additive), so they share their renderer
        /// settings. Call after Init; call <see cref="TickWarmup"/> once per frame and
        /// <see cref="EndWarmup"/> after <see cref="WarmupFrames"/> frames.
        /// </summary>
        public void BeginWarmup()
        {
            if (_warmRoot != null || _app == null || _app.Cam == null) return;
            var cam = _app.Cam.transform;
            _warmRoot = new GameObject("Warm-up").transform;
            _warmRoot.SetParent(transform, false);
            // Small and straight ahead: inside the view whatever the aspect ratio, and gone again
            // before the loading screen that covers it starts to fade.
            _warmRoot.SetPositionAndRotation(cam.position + cam.forward * 9f, cam.rotation);
            _warmRoot.localScale = Vector3.one * 0.2f;
            int slot = 0;

            // Toon, opaque: a ship, a pad with a building, a producing building.
            Place(NewObject("Ship", _warmRoot, MeshFactory.Ship(ShipRole.Hauler), _shipMat).transform, slot++);
            Place(NewObject("Pad", _warmRoot, MeshFactory.Pad(false), _siteMat).transform, slot++);
            Place(NewObject("Building", _warmRoot, MeshFactory.Facility(FacilityType.Generator), _siteWorkMat).transform, slot++);

            // Unlit, alpha-blended, both faces: a planet's ring (not every home system has one).
            var ringMat = new Material(_app.AlphaMaterial);
            ringMat.SetFloat("_Cull", 0f);
            _warmMaterials.Add(ringMat);
            Place(NewObject("Ring", _warmRoot, MeshFactory.Ring(1.35f, 2.1f, new Color(0.95f, 0.85f, 0.65f, 0.55f), new Color(0.8f, 0.6f, 0.5f, 0.05f)), ringMat).transform, slot++);

            // Unlit, additive, both faces: the selection and guidance rings, and a completion pulse.
            var selMat = Additive(new Color(0.37f, 0.94f, 0.9f, 1f), 1.6f, 0f);
            selMat.SetFloat("_Cull", 0f);
            _warmMaterials.Add(selMat);
            Place(NewObject("Selection", _warmRoot, MeshFactory.Ring(1.0f, 1.09f, Color.white, Color.white), selMat).transform, slot++);
            var pulseMat = Additive(PulseScience, PulseIntensity, 0f);
            pulseMat.SetFloat("_Cull", 0f);
            _warmMaterials.Add(pulseMat);
            Place(NewObject("Pulse", _warmRoot, MeshFactory.Shockwave(), pulseMat).transform, slot++);
            var glowMat = Additive(Color.white, 0.6f, 2.4f);
            _warmMaterials.Add(glowMat);
            Place(NewObject("Glow", _warmRoot, MeshFactory.GlowQuad(), glowMat).transform, slot++);

            // An engine trail: it draws nothing until its carrier has moved, which TickWarmup does.
            _warmTrailCarrier = new GameObject("Trail carrier").transform;
            _warmTrailCarrier.SetParent(_warmRoot, false);
            Place(_warmTrailCarrier, slot++);
            var trail = NewShipTrail(_warmTrailCarrier, ShipRole.Scout);
            trail.Trail.time = 2f;
            trail.Trail.emitting = true;

            // A jump streak and a route line: line renderers with the trail and the line material.
            // (Not AddJumpStreak: that one keeps its streaks in step with the galaxy map's ship pool.)
            var streak = NewLine("Streak", _warmRoot, TrailWidthJump, Color.white, false);
            streak.sharedMaterial = _trailMat;
            streak.widthCurve = _trailTaper;
            streak.colorGradient = _scoutGradient;
            streak.textureMode = LineTextureMode.Stretch;
            streak.numCornerVertices = 0;
            LayLine(streak, slot++);
            LayLine(NewLine("Route", _warmRoot, 0.045f, Color.white, false), slot++);

            // The art tracks' own warm-up objects (WorldView.Planets, .Space, .Hardware). Anything they
            // make goes under the warm-up root, and any material they make into the list, so
            // EndWarmup removes both. Without an implementation these calls compile away.
            WarmPlanets(_warmRoot, _warmMaterials);
            WarmSpace(_warmRoot, _warmMaterials);
            WarmHardware(_warmRoot, _warmMaterials);
        }

        /// <summary>Warm-up objects for the planet look (implemented in WorldView.Planets).</summary>
        partial void WarmPlanets(Transform root, List<Material> mats);

        /// <summary>Warm-up objects for the sky, stars and galaxy look (implemented in WorldView.Space).</summary>
        partial void WarmSpace(Transform root, List<Material> mats);

        /// <summary>Warm-up objects for ships, the station and buildings (implemented in WorldView.Hardware).</summary>
        partial void WarmHardware(Transform root, List<Material> mats);

        /// <summary>Puts a warm-up object in its own place on a small grid facing the camera.</summary>
        private static void Place(Transform t, int slot)
        {
            t.localPosition = new Vector3((slot % 4 - 1.5f) * 2.2f, (slot / 4 - 1f) * 2.2f, 0f);
            t.localScale = Vector3.one * 0.6f;
        }

        /// <summary>A short line in world space at a warm-up grid place.</summary>
        private void LayLine(LineRenderer line, int slot)
        {
            Vector3 centre = _warmRoot.TransformPoint(new Vector3((slot % 4 - 1.5f) * 2.2f, (slot / 4 - 1f) * 2.2f, 0f));
            Vector3 along = _warmRoot.right * 0.15f;
            line.positionCount = 3;
            line.SetPosition(0, centre - along);
            line.SetPosition(1, centre + _warmRoot.up * 0.05f);
            line.SetPosition(2, centre + along);
        }

        /// <summary>Once per warm-up frame: moves the trail's carrier so the trail has a length to draw.</summary>
        public void TickWarmup()
        {
            if (_warmTrailCarrier != null) _warmTrailCarrier.position += _warmRoot.right * 0.12f;
        }

        /// <summary>Removes the warm-up objects and the materials made for them.</summary>
        public void EndWarmup()
        {
            if (_warmRoot != null) Destroy(_warmRoot.gameObject);
            _warmRoot = null;
            _warmTrailCarrier = null;
            foreach (var m in _warmMaterials) Destroy(m);
            _warmMaterials.Clear();
        }
    }
}
