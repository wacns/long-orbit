using System.Collections.Generic;
using LongOrbit.Core;
using UnityEngine;

namespace LongOrbit.Client
{
    public struct WorldLabel
    {
        public string Id;
        public Vector3 World;
        public string Title;
        public string Sub;
        public int Tone;      // 0 neutral, 1 action needed, 2 good, 3 muted
        public float Lift;    // extra panel-pixels above the anchor
    }

    /// <summary>
    /// The 3D diorama: one star system at a time, built from procedural meshes. Everything here is
    /// presentation. Positions of ships and worlds are illustrative; the economy never reads them.
    /// </summary>
    public sealed partial class WorldView : MonoBehaviour
    {
        private sealed class SiteView
        {
            public int Slot;
            public Transform Root;
            public Vector3 LocalDir;
            public float PadTop;           // distance of the flat pad top from the globe centre (unit globe)
            public MeshRenderer Model;     // built facility model (level 1+), null otherwise
            public bool Working;           // Model currently uses the pulsing working material
            public bool Orbital;           // a platform circling a gas giant (Root under BodyView.OrbitFrame), not a surface pad
            public bool HasPad;            // a slab stands here (a building, built or under construction): rovers drive over it
            public Transform Ring;         // the pulsing ring of an empty buildable site, or null
        }

        /// <summary>A colony rover shuttling along a great-circle arc between two built sites.</summary>
        private sealed class RoverView
        {
            public Transform Root;
            public Transform[] Headlights; // camera-facing sprites at the front
            public Vector3 From, To;       // unit directions in the globe frame, trimmed to the pad edges
            public Vector3 Axis;           // rotation axis of the From -> To arc
            public float TripSec;
            public long OffsetMs;
        }

        /// <summary>Expanding glow played at a site when a build or upgrade completes. Pooled.</summary>
        private sealed class PulseView
        {
            public Transform Root;
            public Material Mat;
            public long StartMs;
            public bool Active;
            public float Unit;             // size of one pulse radius in the parent's local units
        }

        /// <summary>A possible rover route between two entries of the built-site list.</summary>
        private struct RouteCandidate
        {
            public int A, B;
            public float Angle;
        }

        private const int TrackedSlots = 8;

        private sealed class BodyView
        {
            public BodyLayout Layout;
            public Transform Root;         // position on the orbit
            public Transform Globe;        // spins; sites are children
            public MeshFilter Filter;
            public Material Mat;
            public Material HaloMat;
            public BodyType ShownType = (BodyType)(-1);
            public float CityShown = -1f;  // city-light level on Mat; -1 forces a refresh
            public PlanetLook.TerraformLook TerraShown;   // terraformed look on Mat and HaloMat (WorldView.Terraform)
            public bool TerraKnown;        // false forces the terraformed look to be applied at once
            public string SiteSignature;
            public Vector3 ColonyDir;
            public bool Orbital;           // the colony here lives on orbital platforms (a gas giant)
            public Transform OrbitFrame;   // tilted, non-spinning frame the platforms circle in (unit globe scale), made on first use
            public readonly List<SiteView> Sites = new List<SiteView>();
            public readonly List<RoverView> Rovers = new List<RoverView>();
            // Hull renderers on this world (slabs, buildings, scaffolds, platforms, rovers) whose
            // property block is rewritten every frame (WorldView.Hardware), and the colony's paint.
            public readonly List<HullPart> Parts = new List<HullPart>();
            public Color PaintA, PaintB;
            public bool PaintKnown;
            // Dust aprons under the slabs, dimmed with the colony's daylight (WorldView.Hardware).
            public readonly List<Renderer> Aprons = new List<Renderer>();
            public float ApronDay = -1f;   // daylight the aprons were last coloured for; -1 forces it
            // This world's own copies of the site, working-glow and apron materials, with its paint,
            // ground light and daylight set on them: no property blocks, so the SRP Batcher keeps
            // every hull draw (WorldView.Hardware). Made on first use, destroyed on Rebuild.
            public Material HullMat, WorkMat, ApronMat;
            public bool SitesNear;         // sites at full detail (focused or the camera close), else far (WorldView.Hardware)

            // Facility state seen on the previous frame, per slot, to spot completed builds.
            public readonly int[] PrevLevel = new int[TrackedSlots];
            public readonly long[] PrevUpgradeEnd = new long[TrackedSlots];
            public readonly FacilityType[] PrevType = new FacilityType[TrackedSlots];
            public bool FacilitiesKnown;

            // Production flags are held for a few seconds so a one-tick dip does not flicker.
            public long ExtractUntilMs, RefineUntilMs, LabUntilMs, HarvestUntilMs;
        }

        private sealed class ShipView
        {
            public int ShipId;
            public Transform Root;
            public Vector3 LastPos;
            public LineRenderer Line;
            public TrailState Trail;
            public MeshRenderer Hull;
            public MeshFilter Filter;
            public ShipRole Role;
            public bool Far;               // drawn with the far-detail mesh (WorldView.Hardware)
            public Color PaintA, PaintB;   // this ship's paint (WorldView.Hardware)
            public Material Mat;           // this ship's own copy of the ship material, with its paint and ground light (WorldView.Hardware)
            public List<EngineFx> Engines;
            public float Speed;            // smoothed world units per second, for the plume length
            public bool Amber;             // the trail wears the Overdrive burn's colours (WorldView.Transients)
            public int LaneBucket = -1;    // the route line's width bucket drawn (WorldView.Growth, v0.31.0); 0 without a route
        }

        public const float StationOrbit = 2.5f;
        /// <summary>
        /// Site size in unit-globe units (v0.27.0: 0.3, was 0.42). With the close-up camera the
        /// buildings still read larger on screen than before, while the world reads as huge.
        /// </summary>
        public const float SiteScale = 0.3f;

        // Sizes and distances are illustrative, not to scale: worlds are drawn larger and orbits
        // pushed outward so everything stays readable and tappable on a phone.
        private static float ViewRadius(BodyLayout b) { return b.SizeMilli / 1000f * 1.25f; }
        private static float ViewOrbit(BodyLayout b) { return b.OrbitMilli / 1000f * 1.2f + 0.8f; }

        public readonly List<WorldLabel> Labels = new List<WorldLabel>();

        private GameApp _app;
        private Transform _root, _stars, _station, _sunGlow, _selection;
        // The station model follows the station level in three looks, with a scaffold while it upgrades.
        private MeshFilter _stationFilter;
        private GameObject _stationScaffold;
        private int _stationTier;
        private readonly List<BodyView> _bodies = new List<BodyView>();
        private readonly Dictionary<int, ShipView> _ships = new Dictionary<int, ShipView>();
        private int _builtSystem = -1;
        private long _builtSeed;
        private Material _lineMat, _shipMat, _siteMat, _siteWorkMat;
        /// <summary>Angle of the ring sites (slots 1-4) from the colony centre, and of the outer site (slot 5): the v0.26.0 layout (34 and 60 degrees) scaled with SiteScale.</summary>
        private const float RingSpread = 24f * Mathf.Deg2Rad, OuterSpread = 43f * Mathf.Deg2Rad;
        private Color _sunColor = Color.white;

        // Colony life: rovers, completion flashes and the working glow. Tunables are in one place.
        private const float RoverScale = 1.26f;         // rover size relative to SiteScale (rover mesh is 0.25 long); 1.8x the v0.26.0 0.7
        private const float RoverPark = 0.19f;          // radians from a site centre (unit globe) where rovers stop: just off the pad rim (0.15)
        private const float RoverPause = 1.0f;          // seconds parked at each end
        private const float RoverTripMin = 6f, RoverTripMax = 10f;
        private const float RoverTripShort = 0.07f, RoverTripLong = 0.36f;   // driven radians that get the shortest and longest trip times
        private const float RoverClearance = 0.2f;      // radians a route keeps from other buildings
        private const float PulseSeconds = 1.2f;
        private const float PulseStartRadius = 0.2f, PulseEndRadius = 0.85f;   // times SiteScale, unit globe
        private const float PulseIntensity = 2.4f;
        private const float WorkEmissionBase = 2.25f, WorkEmissionSwing = 0.55f, WorkPulseSeconds = 2.6f;
        private const long ProduceHoldMs = 3000;
        private float _workEmission = WorkEmissionBase;
        private static readonly int EmissionId = Shader.PropertyToID("_Emission");
        private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly Color PulseScience = new Color(0.37f, 0.94f, 0.9f, 1f);
        private static readonly Color PulseIndustry = new Color(1f, 0.68f, 0.24f, 1f);
        // Pad footprint in radians of the unit globe (Pad(): base radius 0.5, top 0.46, inner deck 0.34..0.30, times SiteScale).
        private static readonly float PadBaseCos = Mathf.Cos(0.5f * SiteScale + 0.005f), PadTopCos = Mathf.Cos(0.46f * SiteScale);
        private static readonly float DeckBaseCos = Mathf.Cos(0.34f * SiteScale), DeckTopCos = Mathf.Cos(0.30f * SiteScale);

        private readonly List<PulseView> _pulses = new List<PulseView>();
        private readonly List<SiteView> _builtSites = new List<SiteView>();
        private readonly List<RouteCandidate> _routes = new List<RouteCandidate>();
        private long _lastWorldMs;

        private static readonly Color[] StarColors =
        {
            new Color(1.00f, 0.83f, 0.42f), new Color(1.00f, 0.62f, 0.30f), new Color(0.75f, 0.88f, 1.00f), new Color(1.00f, 0.42f, 0.35f),
        };

        public void Init(GameApp app)
        {
            _app = app;
            _lineMat = new Material(app.AlphaMaterial);
            // Route lines fade out as they pass close to the camera, so they never cut across a close-up.
            _lineMat.SetVector("_DepthFade", new Vector4(1.2f, 3f, 0f, 0f));
            _shipMat = new Material(app.ToonMaterial);
            _shipMat.SetFloat("_Ambient", 0.45f);
            _shipMat.SetFloat("_RimStrength", 0.35f);
            _shipMat.SetFloat("_Emission", 2.2f);
            _siteMat = new Material(app.ToonMaterial);
            _siteMat.SetFloat("_Ambient", 0.5f);
            _siteMat.SetFloat("_RimStrength", 0.25f);
            _siteMat.SetFloat("_Emission", 2.0f);
            InitHullMaterials();   // WorldView.Hardware: the hull path, its tiling, windows and construction cut
            // Shared by every producing building; only its emission strength breathes over time.
            _siteWorkMat = new Material(_siteMat);
            ApplyHullProfile(true);

            _stars = BuildStarField();   // WorldView.Space
            InitSky();
            Rebuild();
        }

        // ------------------------------------------------------------------ construction helpers

        private GameObject NewObject(string name, Transform parent, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent != null ? parent : transform, false);
            if (mesh != null)
            {
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
            return go;
        }

        private Material Additive(Color tint, float intensity, float soft)
        {
            var m = new Material(_app.AdditiveMaterial);
            m.SetColor("_BaseColor", tint);
            m.SetFloat("_Intensity", intensity);
            m.SetFloat("_Soft", soft);
            return m;
        }

        private LineRenderer NewLine(string name, Transform parent, float width, Color color, bool loop)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = _lineMat;
            lr.useWorldSpace = true;
            lr.loop = loop;
            lr.widthMultiplier = width;
            lr.startColor = color; lr.endColor = color;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.numCapVertices = 0;
            lr.alignment = LineAlignment.View;
            return lr;
        }

        // ------------------------------------------------------------------ build

        public void Rebuild()
        {
            ReleaseOwnerMaterials();   // WorldView.Hardware: the per-world and per-ship hull materials
            if (_root != null) Destroy(_root.gameObject);
            _bodies.Clear();
            _ships.Clear();
            _station = null;
            _stationFilter = null;
            _stationScaffold = null;
            _stationTier = 0;
            // Pulse objects live under the globes and go with the old root; their materials do not.
            foreach (var p in _pulses) Destroy(p.Mat);
            _pulses.Clear();
            ResetTransientViews();     // WorldView.Transients: the Transient and the station ring went with the old root
            ResetGrowth();             // WorldView.Growth: the crate stacks and convoy blips went with the old root

            var game = _app.Game;
            // v0.31.0: startup, a load, a new game or another system: the era shown, with no animation.
            StopEraPullBack();
            EraDrawn = ShownEra(game);
            _builtSystem = _app.ViewSystem;
            _builtSeed = game.State.UniverseSeed;
            var system = game.GetSystem(_builtSystem);

            _root = new GameObject("System " + system.Layout.Name).transform;
            _root.SetParent(transform, false);

            Color starColor = StarColors[Mathf.Clamp(system.Layout.StarKind, 0, StarColors.Length - 1)];
            _sunColor = Color.Lerp(Color.white, starColor, 0.35f);

            BuildStar(starColor);   // WorldView.Space

            foreach (var layout in system.Layout.Bodies)
            {
                float radius = ViewOrbit(layout);
                BuildOrbitLine("Orbit " + layout.Name, 0.035f, new Color(0.65f, 0.72f, 1f, 0.16f), 96, radius);   // WorldView.Space

                var bv = new BodyView { Layout = layout };
                bv.Root = new GameObject("Body " + layout.Name).transform;
                bv.Root.SetParent(_root, false);
                bv.Mat = new Material(_app.PlanetMaterial);
                // Atmosphere halo: a slightly larger shell that does not spin with the globe.
                const float haloScale = 1.14f;
                bv.HaloMat = new Material(_app.AtmosphereMaterial) { renderQueue = 2995 };   // halos draw together, before the other transparents
                bv.HaloMat.SetFloat("_Edge", Mathf.Sqrt(1f - 1f / (haloScale * haloScale)));
                var halo = NewObject("Halo", bv.Root, MeshFactory.SmoothSphere(3), bv.HaloMat);
                halo.transform.localScale = Vector3.one * (ViewRadius(layout) * haloScale);
                var globe = NewObject("Globe", bv.Root, null, null);
                bv.Globe = globe.transform;
                bv.Globe.localScale = Vector3.one * (ViewRadius(layout));
                bv.Filter = globe.AddComponent<MeshFilter>();
                var mr = globe.AddComponent<MeshRenderer>();
                mr.sharedMaterial = bv.Mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

                // The colony sits in the northern mid-latitudes at a longitude taken from the visual seed.
                float lon = (layout.VisualSeed % 360) * Mathf.Deg2Rad;
                float lat = 24f * Mathf.Deg2Rad;
                bv.ColonyDir = new Vector3(Mathf.Cos(lat) * Mathf.Cos(lon), Mathf.Sin(lat), Mathf.Cos(lat) * Mathf.Sin(lon));

                BuildRing(bv, layout);   // WorldView.Planets
                _bodies.Add(bv);
            }

            if (_builtSystem == 0)
            {
                var stationMat = NewStationMaterial();   // WorldView.Hardware
                _stationTier = StationTierShown(game);
                var stationObject = NewObject("Station", _root, MeshFactory.Station(_stationTier), stationMat);
                _station = stationObject.transform;
                _stationFilter = stationObject.GetComponent<MeshFilter>();
                _station.localScale = Vector3.one * StationScaleNow();   // WorldView.Era: 0.42 x the era's scale
                _stationScaffold = NewObject("Scaffold", _station, MeshFactory.StationScaffold(), stationMat);
                _stationScaffold.SetActive(game.StationUpgrading());
                ApplyStationBlocks();   // WorldView.Hardware: the station's paint
                BuildOrbitLine("Orbit Station", 0.03f, new Color(0.35f, 0.95f, 0.9f, 0.14f), 64, StationOrbit);   // WorldView.Space
                BuildEraSky();   // WorldView.Space (v0.31.0): the traffic lanes the eras reveal
            }

            var selMat = Glow(Additive(new Color(0.37f, 0.94f, 0.9f, 1f), 1.6f, 0f));   // with the other glows (WorldView.Hardware)
            selMat.SetFloat("_Cull", 0f);
            _selection = NewObject("Selection", _root, MeshFactory.Ring(1.0f, 1.09f, Color.white, Color.white), selMat).transform;
            _selection.gameObject.SetActive(false);

            UpdateWorld(true);
            OnFocusChanged();
            _app.Rig.Snap();
        }

        // ------------------------------------------------------------------ positions

        private double SystemSeconds()
        {
            return (_app.NowMs - _app.Game.State.CreatedMs) / 1000.0;
        }

        private Vector3 OrbitPosition(BodyLayout b, double seconds)
        {
            double angle = (b.PhaseMilli / 1000.0 + seconds / b.OrbitPeriodSec) * System.Math.PI * 2.0;
            float r = ViewOrbit(b);
            return new Vector3((float)System.Math.Cos(angle) * r, 0, (float)System.Math.Sin(angle) * r);
        }

        private Vector3 StationPosition(double seconds)
        {
            double angle = seconds / 150.0 * System.Math.PI * 2.0;
            return new Vector3((float)System.Math.Cos(angle) * StationOrbit, 0.25f, (float)System.Math.Sin(angle) * StationOrbit);
        }

        private BodyView FindView(int bodyId)
        {
            foreach (var b in _bodies) if (b.Layout.Id == bodyId) return b;
            return null;
        }

        /// <summary>Where a location is drawn in the current system, or a point at the edge if it is elsewhere.</summary>
        private Vector3 LocPosition(int loc, double seconds)
        {
            if (loc == 0) return _builtSystem == 0 ? StationPosition(seconds) : EdgePoint(0);
            var colony = _app.Game.FindColony(loc);
            if (colony == null) return Vector3.zero;
            var view = FindView(colony.BodyId);
            return view != null ? view.Root.position : EdgePoint(WorldGenerator.SystemOf(colony.BodyId));
        }

        /// <summary>Point at the edge of this system's view in the direction of another star system.</summary>
        private Vector3 EdgePoint(int otherSystem)
        {
            var stars = _app.Game.Galaxy.Stars;
            Vector3 dir = Vector3.zero;
            if (otherSystem >= 0 && otherSystem < stars.Count && _builtSystem >= 0 && _builtSystem < stars.Count)
            {
                var a = stars[_builtSystem];
                var b = stars[otherSystem];
                dir = new Vector3(b.X - a.X, 0f, b.Z - a.Z);
            }
            if (dir.sqrMagnitude < 1f) dir = new Vector3(Mathf.Cos(otherSystem * 2.4f + 0.6f), 0f, Mathf.Sin(otherSystem * 2.4f + 0.6f));
            return dir.normalized * 21f + Vector3.up * 3f;
        }

        public Vector3 BodyPosition(int bodyId)
        {
            var v = FindView(bodyId);
            return v != null ? v.Root.position : Vector3.zero;
        }

        /// <summary>World position of a building site, or the body centre if the site is not shown.</summary>
        public Vector3 SitePosition(int bodyId, int slot)
        {
            var v = FindView(bodyId);
            if (v == null) return Vector3.zero;
            foreach (var site in v.Sites)
                if (site.Slot == slot) return SiteAnchor(v, site);
            return v.Root.position;
        }

        public float BodyRadius(int bodyId)
        {
            var v = FindView(bodyId);
            return v != null ? ViewRadius(v.Layout) : 0.5f;
        }

        // ------------------------------------------------------------------ per-frame

        private void LateUpdate()
        {
            if (_app == null || _app.Game == null) return;
            if (_systemHeld) return;   // startup only, one frame: see HoldSystem
            PrebakeHullMeshes();       // WorldView.Hardware: one hull mesh per frame after Ready
            WarmNextLooks(_app.Game);  // WorldView.Warmup (v0.31.0): the next station and facility looks while they are built
            if (UpdateViewMode()) { StopEraPullBack(); UpdateGalaxy(); return; }
            if (_builtSystem != _app.ViewSystem || _builtSeed != _app.Game.State.UniverseSeed) Rebuild();
            else UpdateWorld(false);
        }

        private void UpdateWorld(bool force)
        {
            var game = _app.Game;
            var cam = _app.Cam;
            double seconds = SystemSeconds();
            Labels.Clear();
            FeelBeginFrame(force);   // WorldView.Feel: is this frame a close follow-on of the last?
            // The galaxy map moves the light, so set the system's star light every frame.
            Shader.SetGlobalVector("_LongOrbitSunPos", Vector4.zero);
            Shader.SetGlobalColor("_LongOrbitSunColor", _sunColor);

            _stars.position = cam.transform.position;
            UpdateSky(cam);
            _sunGlow.rotation = cam.transform.rotation;
            // In the planet close-up the camera can sit inside the glow billboard, so hide it there.
            bool glow = _app.FocusedBody < 0;
            if (_sunGlow.gameObject.activeSelf != glow) _sunGlow.gameObject.SetActive(glow);
            UpdateCorona(cam, glow);

            // A long gap since the last frame (resume, time skip, back from the galaxy map) would flash
            // every job that finished meanwhile at once, so such frames only re-read the state.
            long nowMs = _app.NowMs;
            // Reduced motion: no completion flashes (the state is still tracked).
            bool allowFlash = !force && !Settings.ReducedMotion && nowMs >= _lastWorldMs && nowMs - _lastWorldMs < 2000;
            _lastWorldMs = nowMs;
            double workPhase = (nowMs % (long)(WorkPulseSeconds * 1000f)) / (WorkPulseSeconds * 1000.0);
            float swing = Settings.ReducedMotion ? 0f : WorkEmissionSwing * Mathf.Sin((float)(workPhase * System.Math.PI * 2.0));   // reduced motion: steady glow
            _workEmission = WorkEmissionBase + swing;
            _siteWorkMat.SetFloat(EmissionId, _workEmission);   // each world's copy follows (WorldView.Hardware)
            ApplyHullProfile(false);   // WorldView.Hardware: follows the art and quality settings
            UpdateSiteRings();

            foreach (var bv in _bodies)
            {
                var state = game.FindBody(bv.Layout.Id);
                BodyType type = state != null && state.Surveyed ? state.Type : BodyType.Unknown;
                if (type != bv.ShownType || force)
                {
                    bool surveyed = !force && bv.ShownType == BodyType.Unknown && type != BodyType.Unknown;
                    bv.ShownType = type;
                    ApplyBodyLook(bv, type);   // WorldView.Planets
                    bv.SiteSignature = null;   // the surface height changes with the type, so re-seat the sites
                    bv.CityShown = -1f;        // Apply switched the city lights off
                    bv.TerraKnown = false;     // and reset the terraformed look
                    if (surveyed) FeelBodyRevealed(bv);   // WorldView.Feel: the survey reveal
                }
                UpdateTerraformLook(bv, game, state, allowFlash);   // WorldView.Terraform

                bv.Root.position = OrbitPosition(bv.Layout, seconds);
                float spin = (float)(seconds / (90.0 + bv.Layout.Slot * 25.0) * 360.0 % 360.0);
                bv.Globe.localRotation = Quaternion.Euler(0, -spin, 0);

                var colony = game.FindColonyOnBody(bv.Layout.Id);
                bv.Orbital = colony != null && Game.IsOrbital(state);
                // Platforms in orbit have no night-side cities to light.
                UpdateCityLights(bv, bv.Orbital ? null : colony);
                DetectCompletions(bv, game, colony, allowFlash, nowMs);
                UpdateSiteDetail(bv, cam);   // WorldView.Hardware: full or far detail for the sites
                UpdateSites(bv, game);
                PlacePlatforms(bv, seconds);
                UpdateColonyLife(bv, game, colony, nowMs);
                UpdateHullBlocks(bv, nowMs);   // WorldView.Hardware: paint, ground light, night windows, construction cut
                AddBodyLabels(bv, state, game);
            }
            UpdatePulses(nowMs);

            if (_station != null)
            {
                UpdateStationLook(game);
                _station.position = StationPosition(seconds);
                _station.rotation = Quaternion.Euler(12f, (float)(seconds * 9.0 % 360.0), 6f);
                // In a planet close-up the station may orbit between the camera and the world, where
                // it fills the foreground as a dark block: show it only when it is beyond the world's centre.
                bool stationShown = true;
                if (_app.FocusedBody >= 0 && _app.Cam != null)
                {
                    var focused = FindView(_app.FocusedBody);
                    if (focused != null)
                    {
                        Vector3 eye = _app.Cam.transform.position;
                        stationShown = Vector3.Distance(eye, _station.position) > Vector3.Distance(eye, focused.Root.position);
                    }
                }
                if (_station.gameObject.activeSelf != stationShown) _station.gameObject.SetActive(stationShown);
                if (_app.FocusedBody < 0)
                    Labels.Add(new WorldLabel { Id = "station", World = _station.position, Title = Strings.T("world.station"), Tone = 3, Lift = 46 });
            }
            UpdateMegaLandmarks(game, seconds, force);   // WorldView.Mega
            UpdateAnomalies(game, seconds, force);       // WorldView.Anomaly
            UpdateTransient(game, seconds);              // WorldView.Transients

            UpdateShips(game, seconds);
            UpdateOverdriveLook(game);                   // WorldView.Transients: amber trails and the station ring during a burn
            UpdateSelection(cam);
            UpdateGuideRing(cam);
            UpdateCamera(seconds);
            AdvanceEraPullBack();               // WorldView.Era (v0.31.0): after the camera update
            UpdateEraSky(seconds);              // WorldView.Space (v0.31.0): the traffic lanes
            UpdateGrowth(game, seconds);        // WorldView.Growth (v0.31.0): crate stacks, convoy blips
            FeelEndFrame();   // WorldView.Feel: snap after a skip in a close-up, the Fleet framing, reveals
            if (HideLabelsForShot) Labels.Clear();
        }

        /// <summary>
        /// Scripted checks only (v0.31.0, the growth captures): no world labels, so a capture of the
        /// scene compares the scene and not the names and figures over it.
        /// </summary>
        public bool HideLabelsForShot;

        /// <summary>Swaps the station model when its level reaches a new look, and shows the scaffold while it upgrades.</summary>
        /// <summary>Whether the station is drawn this frame (hidden in a close-up when it would sit in front of the world).</summary>
        private bool StationShown { get { return _station != null && _station.gameObject.activeSelf; } }

        private void UpdateStationLook(Game game)
        {
            int tier = StationTierShown(game);
            if (tier != _stationTier && _stationFilter != null)
            {
                _stationTier = tier;
                _stationFilter.sharedMesh = MeshFactory.Station(tier);
            }
            // v0.31.0: the era's scale (a transform only, no property block), with the swap's overshoot.
            float scale = StationScaleNow();
            if (_station != null && !Mathf.Approximately(_station.localScale.x, scale)) _station.localScale = Vector3.one * scale;
            bool upgrading = game.StationUpgrading();
            if (_stationScaffold != null && _stationScaffold.activeSelf != upgrading) _stationScaffold.SetActive(upgrading);
        }

        /// <summary>
        /// The station tier drawn: 5 in the Beacon era and 4 in the Citadel era (v0.31.0, from the era
        /// drawn, never the level), else its level's (1-3); a scripted art shot's tier (ShowStationTier) wins.
        /// </summary>
        private int StationTierShown(Game game)
        {
            if (_stationTierOverride > 0) return _stationTierOverride;
            int era = EraLook;
            return era >= 4 ? 5 : era >= 3 ? 4 : MeshFactory.StationTier(game.StationLevel());
        }

        /// <summary>World position of the command station, or zero when the home system is not shown.</summary>
        public Vector3 StationWorld()
        {
            return _station != null ? _station.position : Vector3.zero;
        }

        private void UpdateSites(BodyView bv, Game game)
        {
            var colony = game.FindColonyOnBody(bv.Layout.Id);
            string signature = "";
            if (colony != null)
            {
                var body = game.FindBody(bv.Layout.Id);
                // A terraformed world has one more site than it was generated with (v0.21.0).
                int count = bv.Orbital ? game.SiteCount(body) : game.ColonySites(colony);
                // Full detail on the focused world or close to the camera, far detail in the system view (WorldView.Hardware).
                signature = (bv.Orbital ? "o" : "") + (SiteFar(bv) ? "f" : "n") + colony.Tier + "/" + count;
                for (int s = 0; s < count; s++)
                {
                    var f = game.FindFacility(colony, s);
                    // Rebuild only when the type, visual tier or upgrading state of a site changes.
                    signature += f == null ? "|-" : "|" + (int)f.Type + (f.Level == 0 ? "c" : "b" + FacilityTierShown(f.Level) + (f.UpgradeEndMs > 0 ? "u" : ""));
                }
            }
            if (signature == bv.SiteSignature) return;
            bv.SiteSignature = signature;

            foreach (var site in bv.Sites) Destroy(site.Root.gameObject);
            bv.Sites.Clear();
            foreach (var rover in bv.Rovers) Destroy(rover.Root.gameObject);
            bv.Rovers.Clear();
            bv.Parts.Clear();
            bv.Aprons.Clear();
            bv.ApronDay = -1f;
            if (colony == null) { WriteSiteData(bv); return; }

            var state = game.FindBody(bv.Layout.Id);
            int unlocked = game.UnlockedSlots(colony);
            if (bv.Orbital)
            {
                BuildPlatforms(bv, game, colony, game.SiteCount(state), unlocked);
                WriteSiteData(bv);
                return;
            }
            int sites = game.ColonySites(colony);
            for (int s = 0; s < sites; s++)
            {
                Vector3 dir = SlotDir(bv.ColonyDir, s);
                var site = new SiteView { Slot = s, LocalDir = dir };
                site.Root = new GameObject("Site " + s).transform;
                site.Root.SetParent(bv.Globe, false);
                // Sit on the sculpted surface, sunk a touch so the pad meets uneven ground.
                site.Root.localPosition = dir * (MeshFactory.SurfaceRadius(bv.ShownType, bv.Layout.VisualSeed, dir) - 0.012f);
                site.PadTop = site.Root.localPosition.magnitude + 0.05f * SiteScale;
                site.Root.localRotation = Quaternion.FromToRotation(Vector3.up, dir);
                site.Root.localScale = Vector3.one * SiteScale;

                // WorldView.Hardware: survey stakes on a locked site, a slab and dust apron under a
                // building, a pulsing ring on an empty site; the building (or its construction) on top.
                var f = game.FindFacility(colony, s);
                AddSiteBase(bv, site, s >= unlocked, f != null);
                if (f != null) AddSiteModel(bv, site, game, f);
                bv.Sites.Add(site);
            }
            BuildRovers(bv, game, colony);
            WriteSiteData(bv);   // WorldView.Hardware: footprints for the planet's contact shadows
        }

        /// <summary>
        /// Direction of a building site in the globe frame: slot 0 at the colony centre, slots 1-4 in
        /// a ring round it, and slot 5 (the site a terraformed ocean world opens, v0.21.0) further out
        /// to the east, clear of the ring. A terraformed world of four sites opens slot 4, in the ring.
        /// The spreads shrank with SiteScale in v0.27.0, so the close-up camera, looking across the
        /// ground, sees every ring site above the horizon whichever way it faces.
        /// </summary>
        private static Vector3 SlotDir(Vector3 c, int s)
        {
            if (s <= 0) return c;
            Vector3 east = Vector3.Cross(Vector3.up, c).normalized;
            Vector3 north = Vector3.Cross(c, east).normalized;
            if (s >= 5)
            {
                float b = (s - 5) * Mathf.PI * 0.5f;
                return (c * Mathf.Cos(OuterSpread) + (east * Mathf.Cos(b) + north * Mathf.Sin(b)) * Mathf.Sin(OuterSpread)).normalized;
            }
            float a = Mathf.PI * 0.5f * (s - 1) + Mathf.PI * 0.25f;
            return (c * Mathf.Cos(RingSpread) + (east * Mathf.Cos(a) + north * Mathf.Sin(a)) * Mathf.Sin(RingSpread)).normalized;
        }

        // ------------------------------------------------------------------ colony life

        /// <summary>
        /// Starts a flash at every site whose build or upgrade finished since the last frame. The first
        /// look at a body (and any frame after a long gap) only records the state.
        /// </summary>
        private void DetectCompletions(BodyView bv, Game game, Colony colony, bool allowFlash, long nowMs)
        {
            bool allow = allowFlash && bv.FacilitiesKnown;
            for (int s = 0; s < TrackedSlots; s++)
            {
                var f = colony != null ? game.FindFacility(colony, s) : null;
                int level = f != null ? f.Level : -1;
                long end = f != null ? f.UpgradeEndMs : 0;
                FacilityType type = f != null ? f.Type : FacilityType.None;
                if (allow && f != null && bv.PrevLevel[s] >= 0 && bv.PrevType[s] == type
                    && (level > bv.PrevLevel[s] || (bv.PrevUpgradeEnd[s] > 0 && end == 0)))
                {
                    Color tint = type == FacilityType.Laboratory || type == FacilityType.Harvester ? PulseScience : PulseIndustry;
                    if (bv.Orbital) StartPlatformPulse(bv, s, tint, nowMs);
                    else StartPulse(bv, SlotDir(bv.ColonyDir, s), tint, nowMs);
                }
                bv.PrevLevel[s] = level;
                bv.PrevUpgradeEnd[s] = end;
                bv.PrevType[s] = type;
            }
            bv.FacilitiesKnown = true;
        }

        private void StartPulse(BodyView bv, Vector3 dir, Color color, long nowMs)
        {
            StartPulseAt(bv.Globe, dir * (MeshFactory.SurfaceRadius(bv.ShownType, bv.Layout.VisualSeed, dir) + 0.02f),
                         Quaternion.FromToRotation(Vector3.up, dir), SiteScale, color, nowMs);
        }

        /// <summary>
        /// Starts a pulse under <paramref name="parent"/> at a local position and rotation. The pulse
        /// object is pooled and only reparented, so the parent must outlive it: a globe or an orbit
        /// frame, never a site (sites are rebuilt when a build completes).
        /// </summary>
        private void StartPulseAt(Transform parent, Vector3 localPos, Quaternion localRot, float unit, Color color, long nowMs)
        {
            PulseView pulse = null;
            foreach (var p in _pulses) if (!p.Active) { pulse = p; break; }
            if (pulse == null)
            {
                var mat = Glow(Additive(color, 0f, 0f));   // with the other glows (WorldView.Hardware)
                mat.SetFloat("_Cull", 0f);
                pulse = new PulseView { Mat = mat };
                pulse.Root = NewObject("Pulse", parent, MeshFactory.Shockwave(), mat).transform;
                _pulses.Add(pulse);
            }
            pulse.Root.SetParent(parent, false);
            pulse.Root.localPosition = localPos;
            pulse.Root.localRotation = localRot;
            pulse.Unit = unit;
            pulse.Root.localScale = Vector3.one * (unit * PulseStartRadius);
            pulse.Mat.SetColor(BaseColorId, color);
            pulse.Mat.SetFloat(IntensityId, 0f);
            pulse.StartMs = nowMs;
            pulse.Active = true;
            pulse.Root.gameObject.SetActive(true);
        }

        private void UpdatePulses(long nowMs)
        {
            foreach (var p in _pulses)
            {
                if (!p.Active) continue;
                float t = (nowMs - p.StartMs) / (PulseSeconds * 1000f);
                if (t < 0f || t >= 1f)
                {
                    p.Active = false;
                    p.Root.gameObject.SetActive(false);
                    continue;
                }
                float k = 1f - t;
                float grow = 1f - k * k * k;   // fast out, easing to a stop
                p.Root.localScale = Vector3.one * (p.Unit * Mathf.Lerp(PulseStartRadius, PulseEndRadius, grow));
                // A quick flare over the first tenth, then a smooth fade.
                p.Mat.SetFloat(IntensityId, PulseIntensity * Mathf.Clamp01(t * 10f) * k * k);
            }
        }

        /// <summary>
        /// Adds rovers for the current set of sites: one per two built facilities, at most three, each on
        /// a route between two built sites that does not cross another building.
        /// </summary>
        private void BuildRovers(BodyView bv, Game game, Colony colony)
        {
            _builtSites.Clear();
            foreach (var site in bv.Sites)
            {
                var f = game.FindFacility(colony, site.Slot);
                if (f != null && f.Level >= 1) _builtSites.Add(site);
            }
            int want = Mathf.Min(3, _builtSites.Count / 2);
            if (want == 0) return;

            _routes.Clear();
            for (int i = 0; i < _builtSites.Count; i++)
                for (int j = i + 1; j < _builtSites.Count; j++)
                {
                    Vector3 a = _builtSites[i].LocalDir, b = _builtSites[j].LocalDir;
                    if (RouteBlocked(bv, game, colony, a, b, _builtSites[i].Slot, _builtSites[j].Slot)) continue;
                    _routes.Add(new RouteCandidate { A = i, B = j, Angle = Vector3.Angle(a, b) * Mathf.Deg2Rad });
                }
            if (_routes.Count == 0) return;

            // Spread rovers over as many sites as possible, longer routes first, never two on one route.
            // This runs only when the sites are rebuilt, so the small arrays are fine.
            var siteUses = new int[_builtSites.Count];
            var routeUsed = new bool[_routes.Count];
            for (int r = 0; r < want; r++)
            {
                int best = -1, bestScore = int.MaxValue;
                for (int k = 0; k < _routes.Count; k++)
                {
                    if (routeUsed[k]) continue;
                    var c = _routes[k];
                    int score = siteUses[c.A] + siteUses[c.B];
                    if (score < bestScore || (score == bestScore && c.Angle > _routes[best].Angle)) { best = k; bestScore = score; }
                }
                if (best < 0) break;
                var route = _routes[best];
                routeUsed[best] = true;
                siteUses[route.A]++; siteUses[route.B]++;
                AddRover(bv, colony, r, _builtSites[route.A].LocalDir, _builtSites[route.B].LocalDir, route.Angle);
            }
        }

        /// <summary>True if the arc from a to b passes over a building other than its two ends.</summary>
        private static bool RouteBlocked(BodyView bv, Game game, Colony colony, Vector3 a, Vector3 b, int slotA, int slotB)
        {
            float clear = Mathf.Cos(RoverClearance);
            foreach (var other in bv.Sites)
            {
                if (other.Slot == slotA || other.Slot == slotB || game.FindFacility(colony, other.Slot) == null) continue;
                for (int k = 1; k < 8; k++)
                    if (Vector3.Dot(Vector3.Slerp(a, b, k / 8f), other.LocalDir) > clear) return true;
            }
            return false;
        }

        private void AddRover(BodyView bv, Colony colony, int index, Vector3 a, Vector3 b, float angle)
        {
            // Stop at the pad edges rather than inside the buildings; very close sites keep a short drive.
            float park = Mathf.Min(RoverPark, angle * 0.4f);
            float trim = park / Mathf.Max(angle, 1e-4f);
            var rv = new RoverView
            {
                From = Vector3.Slerp(a, b, trim).normalized,
                To = Vector3.Slerp(a, b, 1f - trim).normalized,
                Axis = Vector3.Cross(a, b).normalized,
                TripSec = Mathf.Lerp(RoverTripMin, RoverTripMax, Mathf.InverseLerp(RoverTripShort, RoverTripLong, angle - 2f * park)),
            };
            long period = (long)((rv.TripSec + RoverPause) * 2000f);
            rv.OffsetMs = ((long)colony.Id * 7919L + index * 3371L + index * period / 3) % period;
            rv.Root = NewObject("Rover " + index, bv.Globe, MeshFactory.Rover(SiteFar(bv)), SiteMat(bv)).transform;
            rv.Root.localScale = Vector3.one * (SiteScale * RoverScale);
            rv.Headlights = AddHeadlights(rv.Root, HeadlightMat());   // WorldView.Hardware
            bv.Parts.Add(new HullPart { Renderer = rv.Root.GetComponent<MeshRenderer>() });
            bv.Rovers.Add(rv);
        }

        /// <summary>Per-frame: working glow on producing buildings and rover positions.</summary>
        private void UpdateColonyLife(BodyView bv, Game game, Colony colony, long nowMs)
        {
            if (colony == null || bv.Sites.Count == 0) return;
            var cp = game.Plan != null ? game.Plan.FindColony(colony.Id) : null;
            if (cp != null)
            {
                if (cp.LastExtract > 0) bv.ExtractUntilMs = nowMs + ProduceHoldMs;
                if (cp.LastRefineOut > 0) bv.RefineUntilMs = nowMs + ProduceHoldMs;
                if (cp.LabRate > 0) bv.LabUntilMs = nowMs + ProduceHoldMs;
                if (cp.HarvestRate > 0) bv.HarvestUntilMs = nowMs + ProduceHoldMs;
            }
            bool extracting = nowMs < bv.ExtractUntilMs, refining = nowMs < bv.RefineUntilMs, researching = nowMs < bv.LabUntilMs;
            bool harvesting = nowMs < bv.HarvestUntilMs;
            bool producing = extracting || refining || researching || harvesting;

            foreach (var site in bv.Sites)
            {
                if (site.Model == null) continue;
                var f = game.FindFacility(colony, site.Slot);
                bool working = false;
                if (f != null)
                    switch (f.Type)
                    {
                        case FacilityType.Extractor: working = extracting; break;
                        case FacilityType.Refinery: working = refining; break;
                        case FacilityType.Laboratory: working = researching; break;
                        case FacilityType.Harvester: working = harvesting; break;
                        default: working = producing; break;   // generators and depots serve the whole colony
                    }
                if (working == site.Working) continue;
                site.Working = working;
                site.Model.sharedMaterial = working ? SiteWorkMat(bv) : SiteMat(bv);
            }

            // Reduced motion: rovers stay parked.
            foreach (var rv in bv.Rovers) PlaceRover(bv, rv, producing && !Settings.ReducedMotion, nowMs);
        }

        /// <summary>
        /// Positions a rover from the clock alone: parked at From, drive to To, park (turning round),
        /// drive back, park (turning round). An idle colony leaves its rovers parked at From.
        /// </summary>
        private void PlaceRover(BodyView bv, RoverView rv, bool moving, long nowMs)
        {
            Vector3 p = rv.From;
            float heading = 1f;    // +1 faces To along the arc, -1 faces From
            float turn = -1f;      // while parked: 0..1 progress of a turn on the spot from -heading to heading
            if (moving)
            {
                float trip = rv.TripSec, pause = RoverPause;
                long period = (long)((trip + pause) * 2000f);
                float t = (float)((nowMs + rv.OffsetMs) % period) / 1000f;
                if (t < pause) { turn = t / pause; }
                else if (t < pause + trip) { p = Vector3.Slerp(rv.From, rv.To, Smooth((t - pause) / trip)); }
                else if (t < pause * 2f + trip) { p = rv.To; heading = -1f; turn = (t - pause - trip) / pause; }
                else { p = Vector3.Slerp(rv.To, rv.From, Smooth((t - pause * 2f - trip) / trip)); heading = -1f; }
                p.Normalize();
            }

            Vector3 forward = Vector3.Cross(rv.Axis, p) * heading;
            Quaternion look = Quaternion.LookRotation(forward, p);
            if (turn >= 0f) look = Quaternion.AngleAxis(180f * Smooth(turn), p) * Quaternion.LookRotation(-forward, p);

            // Sample the ground under the nose and the tail and pitch the body between them, so the
            // rover noses up onto a pad edge (or over a bump) instead of sinking into it.
            Vector3 along = look * Vector3.forward * (0.1f * SiteScale * RoverScale);
            Vector3 nd = (p + along).normalized, td = (p - along).normalized;
            Vector3 nose = nd * GroundRadius(bv, nd), tail = td * GroundRadius(bv, td);
            Vector3 mid = (nose + tail) * 0.5f;
            rv.Root.localPosition = p * Mathf.Max(GroundRadius(bv, p), Vector3.Dot(mid, p));
            Vector3 body = nose - tail;
            rv.Root.localRotation = body.sqrMagnitude > 1e-10f ? Quaternion.LookRotation(body, look * Vector3.up) : look;
            if (rv.Headlights != null && _app.Cam != null)
                foreach (var light in rv.Headlights) light.rotation = _app.Cam.transform.rotation;
        }

        /// <summary>Distance from the globe centre to the drivable ground along a unit direction: terrain or pad top.</summary>
        private static float GroundRadius(BodyView bv, Vector3 dir)
        {
            float ground = MeshFactory.SurfaceRadius(bv.ShownType, bv.Layout.VisualSeed, dir) - 0.003f;
            float best = ground;
            foreach (var site in bv.Sites)
            {
                if (!site.HasPad) continue;   // an empty or locked site has no slab to drive over
                float d = Vector3.Dot(dir, site.LocalDir);
                if (d <= PadBaseCos) continue;
                // The pad top is a plane tangent to the globe, so it stands higher above the ground
                // towards its rim; the bevel and the inner deck edge are ramped.
                float top = Mathf.Lerp(ground, Mathf.Max(ground, site.PadTop / d), Mathf.InverseLerp(PadBaseCos, PadTopCos, d));
                if (d > DeckBaseCos) top += 0.02f * SiteScale * Mathf.InverseLerp(DeckBaseCos, DeckTopCos, d) / d;
                if (top > best) best = top;
            }
            return best;
        }

        private static float Smooth(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }

        private void AddBodyLabels(BodyView bv, BodyState state, Game game)
        {
            int id = bv.Layout.Id;
            float radius = ViewRadius(bv.Layout);
            bool focused = _app.FocusedBody == id;

            if (_app.FocusedBody < 0)
            {
                var label = new WorldLabel { Id = "body" + id, World = bv.Root.position + Vector3.up * radius * 1.15f, Title = bv.Layout.Name, Lift = 34 };
                var mission = game.FindMissionForBody(id);
                var colony = game.FindColonyOnBody(id);
                if (mission != null && mission.State == MissionState.Traveling) { label.Sub = Strings.F("world.scout_en_route", Format.Duration(mission.EndMs - _app.NowMs)); label.Tone = 0; }
                else if (mission != null) { label.Sub = Strings.T("world.survey_ready"); label.Tone = 1; }
                else if (state == null || !state.Surveyed) { label.Sub = Strings.T("body.unsurveyed"); label.Tone = 3; }
                else if (colony != null)
                {
                    var terraform = game.ActiveTerraform();
                    label.Sub = terraform != null && terraform.BodyId == id ? Strings.F("world.terraforming", TierName(colony.Tier)) : TierName(colony.Tier);
                    label.Tone = 2;
                }
                else if (!game.CanSettle(state)) { label.Sub = TypeName(state.Type); label.Tone = 3; }
                else { label.Sub = Strings.F("world.type_open", TypeName(state.Type)); label.Tone = 0; }
                Labels.Add(label);
                return;
            }

            if (!focused) return;
            var col = game.FindColonyOnBody(id);
            if (col == null) return;
            Vector3 toCam = (_app.Cam.transform.position - bv.Root.position).normalized;
            int unlocked = game.UnlockedSlots(col);
            foreach (var site in bv.Sites)
            {
                if (!SiteVisible(bv, site, toCam, 0.15f)) continue;
                var f = game.FindFacility(col, site.Slot);
                var label = new WorldLabel { Id = "site" + id + "_" + site.Slot, World = SiteLabelPoint(bv, site), Lift = 6 };
                if (site.Slot >= unlocked) { label.Title = Strings.T("world.site.locked"); label.Tone = 3; }
                else if (f == null) { label.Title = Strings.T("world.site.build"); label.Tone = 1; }
                else if (f.Level == 0) { label.Title = Strings.F("world.site.building", Format.Duration(f.UpgradeEndMs - _app.NowMs)); label.Tone = 0; }
                else
                {
                    label.Title = Strings.F("world.site.facility", SiteFacilityName(game, f), f.Level);
                    if (f.UpgradeEndMs > 0) { label.Sub = Strings.F("world.site.upgrading", Format.Duration(f.UpgradeEndMs - _app.NowMs)); }
                    label.Tone = site.Slot == _app.SelectedSlot ? 2 : 0;
                }
                Labels.Add(label);
            }
        }

        /// <summary>
        /// The name on a built site's label (v0.29.1): the highest breakpoint the facility has
        /// reached ("Twin Drills", so the label reads "Twin Drills Lv 6"), else its type's name.
        /// </summary>
        public static string SiteFacilityName(Game game, Facility f)
        {
            int reached = 0;
            var breakpoints = game != null && game.Config != null ? game.Config.FacilityBreakpoints : null;
            if (breakpoints != null && f != null)
                foreach (int b in breakpoints)
                    if (b <= f.Level && b > reached && game.IsFacilityBreakpoint(f.Type, b)) reached = b;
            if (f == null) return "";
            return reached > 0 ? Strings.BreakpointName(f.Type, reached) : Strings.FacilityName(f.Type);
        }

        public static string TierName(int tier) { return Strings.T("tier." + TierKey(tier)); }

        /// <summary>"1" (outpost), "2" (settlement) or "3" (colony, also for anything past the last tier).</summary>
        public static string TierKey(int tier) { return tier == 1 ? "1" : tier == 2 ? "2" : "3"; }

        public static string TypeName(BodyType t)
        {
            switch (t)
            {
                case BodyType.Rocky: return Strings.T("body.type.rocky");
                case BodyType.Desert: return Strings.T("body.type.desert");
                case BodyType.Frozen: return Strings.T("body.type.frozen");
                case BodyType.Ocean: return Strings.T("body.type.ocean");
                case BodyType.Volcanic: return Strings.T("body.type.volcanic");
                case BodyType.GasGiant: return Strings.T("body.type.gasgiant");
                default: return Strings.T("body.type.unknown");
            }
        }

        // ------------------------------------------------------------------ ships

        private ShipView GetShip(Ship ship)
        {
            ShipView view;
            if (_ships.TryGetValue(ship.Id, out view)) return view;
            view = new ShipView { ShipId = ship.Id };
            // Its own copy of the ship material (WorldView.Hardware: paint and ground light on it, no block).
            view.Mat = new Material(_shipMat) { name = "Ship " + ship.Id };
            view.Root = NewObject("Ship " + ship.Id, _root, MeshFactory.Ship(ship.Role), view.Mat).transform;
            view.Root.localScale = Vector3.one * (ship.Role == ShipRole.Scout ? 0.46f : ship.Role == ShipRole.Research ? 0.5f : 0.52f);
            view.Trail = NewShipTrail(view.Root, ship.Role);
            // WorldView.Hardware: this ship's paint and its engine flares, streaks and plumes.
            view.Hull = view.Root.GetComponent<MeshRenderer>();
            view.Filter = view.Root.GetComponent<MeshFilter>();
            view.Role = ship.Role;
            ShipPaint(ship.Id, out view.PaintA, out view.PaintB);
            int role = (int)ship.Role;
            view.Engines = AddEngines(view.Root, ship.Role, FlareMat(role), StreakMat(role), PlumeMat(role));
            if (ship.Role == ShipRole.Hauler)
            {
                view.Line = NewLine("Route " + ship.Id, _root, 0.045f, Color.white, false);
                view.Line.positionCount = 2;
            }
            _ships[ship.Id] = view;
            return view;
        }

        private void UpdateShips(Game game, double seconds)
        {
            PlanLanes(game);   // WorldView.Growth (v0.31.0): lane widths, and the haulers past the drawn limit
            int haulerIndex = 0, vesselIndex = 0;
            foreach (var ship in game.State.Ships)
            {
                var view = GetShip(ship);
                Vector3 pos;
                bool visible = true;
                bool engines = true;   // trail on; off while parked at the station

                if (ship.Role == ShipRole.Scout)
                {
                    var mission = game.FindMissionByShip(ship.Id);
                    if (mission == null)
                    {
                        visible = _builtSystem == 0;
                        engines = false;
                        pos = StationPosition(seconds) + Circle(seconds / 14.0, 0.75f, 0.18f);
                    }
                    else if (mission.Kind == MissionKind.Jump)
                    {
                        // Leaving the home system on a jump: fly out towards that star, then vanish.
                        float p = Progress(mission.StartMs, mission.EndMs, _app.NowMs);
                        visible = _builtSystem == 0 && mission.State == MissionState.Traveling && p < 0.35f;
                        Vector3 start = StationPosition(seconds);
                        pos = Vector3.Lerp(start, EdgePoint(mission.TargetSystem), Mathf.Clamp01(p / 0.35f));
                    }
                    else
                    {
                        int targetSystem = WorldGenerator.SystemOf(mission.TargetBodyId);
                        Vector3 start = _builtSystem == 0 ? StationPosition(seconds) : EdgePoint(0);
                        var target = FindView(mission.TargetBodyId);
                        Vector3 end = target != null ? target.Root.position : EdgePoint(targetSystem);
                        float r = target != null ? ViewRadius(target.Layout) : 0.5f;
                        if (mission.State == MissionState.Arrived)
                        {
                            pos = end + Circle(seconds / 9.0, r + 0.45f, 0.2f);
                            visible = target != null;
                        }
                        else
                        {
                            float p = Progress(mission.StartMs, mission.EndMs, _app.NowMs);
                            p = p * p * (3f - 2f * p);
                            Vector3 stop = end + (start - end).normalized * (r + 0.45f);
                            pos = Vector3.Lerp(start, stop, p) + Vector3.up * Mathf.Sin(p * Mathf.PI) * 1.2f;
                        }
                    }
                }
                else if (ship.Role == ShipRole.Research)
                {
                    visible = ResearchVesselPosition(game, ship, seconds, vesselIndex, out pos, out engines);   // WorldView.Anomaly
                    vesselIndex++;
                }
                else
                {
                    var route = game.FindRouteByShip(ship.Id);
                    if (route == null)
                    {
                        visible = _builtSystem == 0;
                        engines = false;
                        pos = StationPosition(seconds) + Circle(seconds / 18.0 + 0.3 + haulerIndex * 0.25, 1.0f + haulerIndex * 0.12f, -0.15f);
                        view.Line.enabled = false;
                    }
                    else
                    {
                        int trip = game.TravelSeconds(route.FromLoc, route.ToLoc);
                        FeelTrackDock(ship, route, trip);   // WorldView.Feel: dockings at the station
                        double phase = ((_app.NowMs - route.StartedMs) / 1000.0 % trip) / trip;
                        float p = phase < 0.5 ? (float)(phase * 2.0) : (float)(2.0 - phase * 2.0);
                        p = p * p * (3f - 2f * p);
                        Vector3 from = LocPosition(route.FromLoc, seconds), to = LocPosition(route.ToLoc, seconds);
                        pos = Vector3.Lerp(from, to, p) + Vector3.up * (Mathf.Sin(p * Mathf.PI) * 0.9f + 0.3f);
                        Color c = route.Resource == Res.Ore ? new Color(1f, 0.68f, 0.2f, 0.5f) : new Color(0.55f, 0.8f, 1f, 0.5f);
                        // Route lines belong to the system overview: in a planet close-up the line
                        // from the station runs past the camera and reads as a beam across the view.
                        view.Line.enabled = _app.FocusedBody < 0;
                        view.Line.startColor = c;
                        view.Line.endColor = new Color(c.r, c.g, c.b, 0.12f);
                        view.Line.SetPosition(0, from);
                        view.Line.SetPosition(1, to);
                    }
                    ApplyLaneWidth(view);   // WorldView.Growth (v0.31.0): the lane's width bucket
                    // WorldView.Growth (v0.31.0): past the drawn limit a hauler travels as its lane's convoy.
                    if (ShipInConvoy(ship.Id))
                    {
                        visible = false;
                        if (route != null && !LaneLineOwner(ship.Id)) view.Line.enabled = false;
                    }
                    // WorldView.Transients: the hauler sent to catch a Transient swings out to it and back.
                    pos = TransientDetour(ship, pos);
                    if (_detourShip == ship.Id) { visible = true; engines = true; }
                    haulerIndex++;
                }

                // In a planet close-up a ship between the camera and the world fills the foreground
                // (with its engine glow): show ships only beside or beyond the world.
                if (visible && _app.FocusedBody >= 0 && _app.Cam != null)
                {
                    var focused = FindView(_app.FocusedBody);
                    if (focused != null)
                    {
                        Vector3 eye = _app.Cam.transform.position;
                        visible = Vector3.Distance(eye, pos) > Vector3.Distance(eye, focused.Root.position) - ViewRadius(focused.Layout) * 0.5f;
                    }
                }
                view.Root.gameObject.SetActive(visible);
                Vector3 move = pos - view.LastPos;
                if (move.sqrMagnitude > 1e-7f)
                    view.Root.rotation = Quaternion.Slerp(view.Root.rotation, Quaternion.LookRotation(move.normalized, Vector3.up), 0.25f);
                view.Root.position = pos;
                view.LastPos = pos;
                TickTrail(view.Trail, visible, engines, move, ship.Id);
                TickEngines(view, visible && engines, move, _app.Cam);   // WorldView.Hardware
                if (visible) UpdateShipDetail(view, _app.Cam);          // WorldView.Hardware
                if (visible) UpdateShipBlock(view);
            }
        }

        private static Vector3 Circle(double turns, float radius, float height)
        {
            double a = turns * System.Math.PI * 2.0;
            return new Vector3((float)System.Math.Cos(a) * radius, height, (float)System.Math.Sin(a) * radius);
        }

        // ------------------------------------------------------------------ selection and camera

        private void UpdateSelection(Camera cam)
        {
            bool show = false;
            Vector3 pos = Vector3.zero;
            float size = 1f;
            if (_app.FocusedBody < 0)
            {
                var view = FindView(_app.SelectedBody);
                if (view != null) { show = true; pos = view.Root.position; size = ViewRadius(view.Layout) * 1.55f; }
                else if (_app.StationSelected && _station != null) { show = true; pos = _station.position; size = 0.75f; }
                else if (AnomalySelection(out pos, out size)) show = true;
            }
            else if (_app.SelectedSlot >= 0)
            {
                var view = FindView(_app.FocusedBody);
                if (view != null)
                    foreach (var site in view.Sites)
                        if (site.Slot == _app.SelectedSlot)
                        {
                            show = true;
                            Vector3 up;
                            SiteRing(view, site, 1.03f, out pos, out up, out size);
                            size *= 0.78f;
                            _selection.rotation = Quaternion.FromToRotation(Vector3.up, up);
                        }
            }
            _selection.gameObject.SetActive(show);
            if (!show) return;
            _selection.position = pos;
            _selection.localScale = Vector3.one * size;
            if (_app.FocusedBody < 0) _selection.rotation = Quaternion.FromToRotation(Vector3.up, (cam.transform.position - pos).normalized);
        }

        /// <summary>Re-aims the camera when entering or leaving the planet close-up.</summary>
        public void OnFocusChanged()
        {
            // Every framing but the colony close-up uses the rig's world-up angles (the galaxy map,
            // the introduction and the scripted shots write them directly).
            _app.Rig.Surface = false;
            _surfaceBody = -1;
            StopEraPullBack();    // WorldView.Era (v0.31.0): a view change ends a pull-back in its end state
            FeelFocusChanged();   // WorldView.Feel: the Fleet framing starts again from this one
            if (_app.GalaxyOpen)
            {
                UpdateViewMode();
                SetGalaxyCamera();
                return;
            }
            var rig = _app.Rig;
            var view = FindView(_app.FocusedBody);
            if (view == null)
            {
                rig.AllowPan = true;
                rig.FrameYaw = 0f;
                rig.Target = Vector3.zero;
                // v0.31.0: the home framing widens with the era drawn (x1.00-1.40, WorldView.Era); the near limit stays.
                float s = EraCameraScale(EraLook);
                rig.MinDistance = 10f; rig.MaxDistance = HomeMaxDistance * s; rig.PanLimit = HomePanLimit * s;
                rig.MinPitch = 18f; rig.MaxPitch = 82f;
                rig.Distance = HomeDistance * s; rig.Pitch = 46f; rig.Yaw = 20f;
                rig.Lift = 0.06f;
                return;
            }
            float r = ViewRadius(view.Layout);
            rig.AllowPan = false;
            rig.MinDistance = r * 3.2f; rig.MaxDistance = r * 11f;
            rig.MinPitch = -55f; rig.MaxPitch = 70f;
            rig.Distance = r * 6.8f;
            rig.Lift = 0.3f;   // the lower half of the screen belongs to the colony panel
            if (Game.IsOrbital(_app.Game.FindBody(view.Layout.Id)))
            {
                // Orbital platforms: a fixed view looking down across the tilted orbit, which does
                // not turn with the planet (see UpdateCamera), so the platforms are seen circling.
                // Distance and lift fit the whole orbit into the band the HUD leaves free
                // (WorldView.Hardware BeginFit), so the near platforms clear the colony sheet.
                rig.Target = view.Root.position;
                rig.FrameYaw = 0f;
                rig.Yaw = PlatformViewYaw;
                rig.Pitch = PlatformViewPitch(view);
                BeginFit(view);
                return;
            }
            // The colony close-up (WorldView.Hardware): a three-quarter view down at the cap of the
            // globe that holds the sites, fitted to the free band, turning with the planet; pinching
            // out reaches the whole globe.
            FrameSurface(view);
        }

        /// <summary>
        /// How far through [start, end] the time <paramref name="now"/> is, 0 to 1. Times are epoch
        /// milliseconds (about 1.8e12): taking them through floats, as Mathf.InverseLerp does, leaves
        /// steps of about two minutes, so work out the difference in longs first.
        /// </summary>
        public static float Progress(long startMs, long endMs, long nowMs)
        {
            if (endMs <= startMs) return nowMs >= endMs ? 1f : 0f;
            return Mathf.Clamp01((float)((double)(nowMs - startMs) / (endMs - startMs)));
        }

        private void UpdateCamera(double seconds)
        {
            var view = FindView(_app.FocusedBody);
            if (view == null) return;
            // The colony close-up follows its own target and the HUD's free band (WorldView.Hardware);
            // nothing here touches the rig outside a focused world.
            if (_app.Rig.Surface && _surfaceBody == view.Layout.Id && !view.Orbital)
            {
                UpdateSurfaceCamera(view);
                return;
            }
            _app.Rig.Target = view.Root.position;
            // The surface turns with the globe; orbital platforms circle in a frame that does not spin.
            _app.Rig.FrameYaw = view.Orbital ? 0f : view.Globe.localRotation.eulerAngles.y;
            // The platforms' view keeps to the HUD's free band (WorldView.Hardware).
            if (view.Orbital) FollowBand(view);
        }

        // ------------------------------------------------------------------ picking

        /// <summary>Handles a tap at a screen position (pixels, origin bottom-left).</summary>
        public void HandleTap(Vector2 screen)
        {
            if (_app.GalaxyOpen) { HandleGalaxyTap(screen); return; }
            var cam = _app.Cam;
            float best = float.MaxValue;
            int bestBody = -1, bestSlot = -1;
            bool station = false;
            float minPixels = Mathf.Max(44f, Screen.width * 0.06f);

            // WorldView.Transients: a live Transient within reach wins over worlds and the station.
            float transientBest = float.MaxValue;
            if (_app.FocusedBody < 0 && PickTransient(cam, screen, minPixels, ref transientBest))
            {
                _app.Run(_app.Game.CatchTransient(_app.NowMs), Sfx.Launch);
                return;
            }

            if (_app.FocusedBody >= 0)
            {
                var view = FindView(_app.FocusedBody);
                if (view == null) return;
                float r = ViewRadius(view.Layout);
                Vector3 toCam = (cam.transform.position - view.Root.position).normalized;
                foreach (var site in view.Sites)
                {
                    if (!SiteVisible(view, site, toCam, 0.1f)) continue;
                    Vector3 anchor = SiteAnchor(view, site);
                    float d = ScreenDistance(cam, anchor, screen);
                    float reach = Mathf.Max(minPixels, PixelRadius(cam, anchor, r * (site.Orbital ? PlatformScale : SiteScale) * 0.6f));
                    if (d < reach && d < best) { best = d; bestSlot = site.Slot; }
                }
                if (bestSlot >= 0) _app.SelectSlot(bestSlot);
                else if (_app.SelectedSlot >= 0) _app.ClearSelection();
                return;
            }

            foreach (var bv in _bodies)
            {
                float d = ScreenDistance(cam, bv.Root.position, screen);
                float reach = BodyTapReach(cam, bv, minPixels);
                if (d < reach && d < best) { best = d; bestBody = bv.Layout.Id; station = false; }
            }
            if (_station != null)
            {
                float d = ScreenDistance(cam, _station.position, screen);
                if (d < minPixels && d < best) { best = d; station = true; bestBody = -1; }
            }
            int anomaly = PickAnomaly(cam, screen, minPixels, ref best);   // WorldView.Anomaly
            if (anomaly >= 0) { station = false; bestBody = -1; }

            if (anomaly >= 0) _app.SelectAnomaly(anomaly);
            else if (station) _app.SelectStation();
            else if (bestBody >= 0)
            {
                // A second tap on the selected colony world opens its close-up.
                if (_app.SelectedBody == bestBody && _app.Game.FindColonyOnBody(bestBody) != null) _app.FocusBody(bestBody);
                else _app.SelectBody(bestBody);
            }
            else if (_app.SelectedBody >= 0 || _app.StationSelected || _app.SelectedAnomaly >= 0) _app.ClearSelection();
        }

        /// <summary>
        /// How far from a world's centre (screen pixels) a tap still picks it in the system view: the
        /// world's drawn radius x1.2, never under <paramref name="minPixels"/>. v0.31.0: should that
        /// floor ever come to under 44 points across (points as on a 375-point-wide portrait phone)
        /// it grows with the era's camera scale, so a wider era never shrinks a target below that.
        /// </summary>
        private float BodyTapReach(Camera cam, BodyView bv, float minPixels)
        {
            float floor = minPixels;
            if (2f * floor * TapPointsPerPixel() < TapMinPoints) floor *= EraCameraScale(EraLook);
            return Mathf.Max(floor, PixelRadius(cam, bv.Root.position, ViewRadius(bv.Layout)) * 1.2f);
        }

        /// <summary>The smallest tap target, in points (v0.31.0; Apple's and Google's 44 / 48 guidance, the smaller).</summary>
        public const float TapMinPoints = 44f;

        /// <summary>Points per screen pixel on a portrait phone 375 points wide (the reference the tap checks use).</summary>
        public static float TapPointsPerPixel() { return 375f / Mathf.Max(1, Mathf.Min(Screen.width, Screen.height)); }

        /// <summary>
        /// For the scripted checks (v0.31.0): the tap reach of a world in the system view in screen
        /// pixels, as <see cref="HandleTap"/> measures it, or 0 when it is not drawn here.
        /// </summary>
        public float BodyTapReachPixels(int bodyId)
        {
            var bv = FindView(bodyId);
            if (bv == null || _app.Cam == null || _app.FocusedBody >= 0) return 0f;
            return BodyTapReach(_app.Cam, bv, Mathf.Max(44f, Screen.width * 0.06f));
        }

        /// <summary>
        /// For the scripted checks (v0.31.0): the world a tap at <paramref name="screen"/> would pick in
        /// the system view, through the same ScreenDistance hit test as <see cref="HandleTap"/> (worlds
        /// only, no side effects), or -1.
        /// </summary>
        public int BodyAtScreen(Vector2 screen)
        {
            var cam = _app.Cam;
            if (cam == null || _app.FocusedBody >= 0 || _app.GalaxyOpen) return -1;
            float minPixels = Mathf.Max(44f, Screen.width * 0.06f), best = float.MaxValue;
            int bestBody = -1;
            foreach (var bv in _bodies)
            {
                float d = ScreenDistance(cam, bv.Root.position, screen);
                if (d < BodyTapReach(cam, bv, minPixels) && d < best) { best = d; bestBody = bv.Layout.Id; }
            }
            return bestBody;
        }

        private static float ScreenDistance(Camera cam, Vector3 world, Vector2 screen)
        {
            Vector3 sp = cam.WorldToScreenPoint(world);
            if (sp.z <= 0) return float.MaxValue;
            return Vector2.Distance(new Vector2(sp.x, sp.y), screen);
        }

        private static float PixelRadius(Camera cam, Vector3 world, float radius)
        {
            Vector3 a = cam.WorldToScreenPoint(world);
            Vector3 b = cam.WorldToScreenPoint(world + cam.transform.right * radius);
            return Vector2.Distance(a, b);
        }
    }
}
