using System.Collections.Generic;
using LongOrbit.Core;
using UnityEngine;

namespace LongOrbit.Client
{
    /// <summary>
    /// v0.31.0 (Audit 9): the empire looks bigger as it grows, in the system view.
    ///
    ///  - Crate stacks: one stack beside the command station (its cargo pad, under it) and one on
    ///    every surface colony's ground, between its ring sites. Each stack is one combined static
    ///    mesh (MeshFactory.CrateStack) with one crate per tenth of the storage it stands for (the
    ///    fuller of ore and alloy), drawn in the hull material its owner already uses (the station's,
    ///    the world's site material), so no material, property block or SetPass call is added. Empty
    ///    storage draws nothing; the mesh is swapped only when the bucket changes.
    ///  - Lane width follows throughput: each hauler's route line is 0.6x to 2.0x its old width in
    ///    five buckets by its lane's share of the busiest lane's cargo rate (Game.RouteRate in whole
    ///    units, summed over the haulers on the same pick-up, drop-off and cargo), set only when the
    ///    bucket changes.
    ///  - Many ships: beyond <see cref="ShipsDrawnMax"/> haulers in a system, the rest are not drawn
    ///    (by ship id, the first ones keep their place); their lane takes the next width bucket and a
    ///    convoy blip (an engine-flare sprite) runs along it every <see cref="ConvoyBlipSeconds"/>
    ///    (standing at mid-lane with Reduced motion).
    /// The drill and vent loops are in the Toon shader (LongOrbitToon.hlsl, MeshBuilder.Motion).
    /// Presentation only: reads the game, never writes it.
    /// </summary>
    public sealed partial class WorldView
    {
        /// <summary>Haulers drawn one by one in a system; the rest travel as a convoy on their lane.</summary>
        public const int ShipsDrawnMax = 30;

        /// <summary>A convoy blip crosses its lane once in this many seconds.</summary>
        public const float ConvoyBlipSeconds = 2f;

        /// <summary>Width buckets of a route line, from the quietest lane to the busiest.</summary>
        public const int LaneBuckets = 5;

        /// <summary>A route line's width before v0.31.0 (bucket-free), in world units.</summary>
        private const float RouteLineWidth = 0.045f;

        /// <summary>How often the lane buckets are worked out again when nothing else changed (cargo rates move with breakpoints and research).</summary>
        private const float LanePlanSeconds = 1f;

        // Crate stacks: under the station (world units, at era scale 1) and on a colony's ground.
        private const float StationCrateDrop = 0.75f;
        private const float ColonyCrateScale = 0.82f;

        private sealed class CrateView
        {
            public Transform Root;
            public MeshFilter Filter;
            public MeshRenderer Renderer;
            public int Bucket = -1;
            public bool Far;
            public BodyType Type;
        }

        private sealed class LanePlan
        {
            public int FromLoc, ToLoc;
            public Res Resource;
            public double Rate;   // cargo moved, whole units per second (ore and alloy alike)
            public int Bucket;
            public bool Convoy;
            public Transform Blip;
            public int LineShip;   // the first hauler on the lane: its line stays drawn for the convoy
        }

        private CrateView _stationCrates;
        private readonly Dictionary<int, CrateView> _colonyCrates = new Dictionary<int, CrateView>();
        private readonly List<LanePlan> _lanes = new List<LanePlan>();
        private readonly HashSet<int> _shipsHidden = new HashSet<int>();
        private readonly Dictionary<int, LanePlan> _laneOfShip = new Dictionary<int, LanePlan>();
        private float _lanePlanAt = -1000f;
        private long _lanePlanRevision = -1;
        private int _lanePlanRoutes = -1, _lanePlanShips = -1;

        /// <summary>For the scripted checks: haulers not drawn one by one in this system (beyond <see cref="ShipsDrawnMax"/>).</summary>
        public int ShipsInConvoy { get { return _shipsHidden.Count; } }

        /// <summary>For the scripted checks: the crate bucket drawn at the station (0 empty to 10), -1 before it exists.</summary>
        public int StationCrateBucket { get { return _stationCrates != null ? _stationCrates.Bucket : -1; } }

        /// <summary>For the scripted checks: the crate bucket drawn on a colony's world (0 to 10), -1 when none is drawn.</summary>
        public int ColonyCrateBucket(int bodyId)
        {
            CrateView view;
            return _colonyCrates.TryGetValue(bodyId, out view) ? view.Bucket : -1;
        }

        /// <summary>For the scripted checks: the width bucket (1-5) of a hauler's route line, 0 when it has none.</summary>
        public int LaneBucketOf(int shipId)
        {
            LanePlan lane;
            return _laneOfShip.TryGetValue(shipId, out lane) ? lane.Bucket : 0;
        }

        /// <summary>The objects went with the old root (Rebuild); start again.</summary>
        private void ResetGrowth()
        {
            _eraSky = null;   // WorldView.Space: the era lanes went with the old root too (built again in the home system)
            _stationCrates = null;
            _colonyCrates.Clear();
            _lanes.Clear();
            _shipsHidden.Clear();
            _laneOfShip.Clear();
            _lanePlanAt = -1000f;
            _lanePlanRevision = -1;
        }

        /// <summary>
        /// The crate bucket of a stock: 0 when empty, else one crate per started tenth of the fuller
        /// of ore and alloy (1 to 10).
        /// </summary>
        public static int CrateBucket(long ore, long oreCap, long alloy, long alloyCap)
        {
            if (ore <= 0 && alloy <= 0) return 0;
            double fill = 0;
            if (oreCap > 0) fill = System.Math.Max(fill, (double)ore / oreCap);
            if (alloyCap > 0) fill = System.Math.Max(fill, (double)alloy / alloyCap);
            return Mathf.Clamp((int)System.Math.Ceiling(fill * MeshFactory.CrateStackMax - 1e-9), 1, MeshFactory.CrateStackMax);
        }

        /// <summary>The width of a route line in bucket <paramref name="bucket"/> (1-5) relative to before: 0.6, 0.95, 1.3, 1.65, 2.0.</summary>
        public static float LaneWidthScale(int bucket)
        {
            int b = Mathf.Clamp(bucket, 1, LaneBuckets);
            return 0.6f + (2.0f - 0.6f) * (b - 1) / (LaneBuckets - 1);
        }

        /// <summary>The bucket (1-5) of a lane carrying <paramref name="rate"/> when the busiest carries <paramref name="busiest"/>.</summary>
        public static int LaneBucket(double rate, double busiest)
        {
            if (busiest <= 0 || rate <= 0) return 1;
            return Mathf.Clamp((int)System.Math.Ceiling(rate / busiest * LaneBuckets - 1e-9), 1, LaneBuckets);
        }

        // ------------------------------------------------------------------ per frame

        private void UpdateGrowth(Game game, double seconds)
        {
            UpdateStationCrates(game);
            foreach (var bv in _bodies) UpdateColonyCrates(bv, game);
            UpdateConvoyBlips(seconds);
        }

        private void UpdateStationCrates(Game game)
        {
            if (_station == null) return;
            if (_stationCrates == null)
            {
                var mr = _station.GetComponent<MeshRenderer>();
                _stationCrates = NewCrates("Station crates", _root, mr != null ? mr.sharedMaterial : _shipMat);
            }
            var inv = game.LocInventory(0);
            int bucket = CrateBucket(inv.Ore, game.LocCap(0, Res.Ore), inv.Alloy, game.LocCap(0, Res.Alloy));
            SetCrates(_stationCrates, bucket, false);
            bool shown = bucket > 0 && StationShown;
            if (_stationCrates.Root.gameObject.activeSelf != shown) _stationCrates.Root.gameObject.SetActive(shown);
            if (!shown) return;
            // A cargo pad under the station, level and not turning with it; it grows with the era's scale.
            float scale = StationScaleNow();
            _stationCrates.Root.position = _station.position + Vector3.down * (StationCrateDrop * scale / StationBaseScale);
            _stationCrates.Root.rotation = Quaternion.Euler(0f, 20f, 0f);
            _stationCrates.Root.localScale = Vector3.one * scale;
        }

        private void UpdateColonyCrates(BodyView bv, Game game)
        {
            var colony = game.FindColonyOnBody(bv.Layout.Id);
            CrateView view;
            _colonyCrates.TryGetValue(bv.Layout.Id, out view);
            if (colony == null || bv.Orbital)
            {
                if (view != null) view.Root.gameObject.SetActive(false);
                return;
            }
            if (view == null)
            {
                view = NewCrates("Crates", bv.Globe, SiteMat(bv));
                _colonyCrates[bv.Layout.Id] = view;
            }
            if (view.Type != bv.ShownType || view.Bucket < 0)
            {
                // On the ground between ring sites 1 and 2 (north of the centre), clear of the pads.
                view.Type = bv.ShownType;
                Vector3 dir = CrateDir(bv.ColonyDir);
                view.Root.localPosition = dir * (MeshFactory.SurfaceRadius(bv.ShownType, bv.Layout.VisualSeed, dir) - 0.006f);
                view.Root.localRotation = Quaternion.FromToRotation(Vector3.up, dir);
                view.Root.localScale = Vector3.one * (SiteScale * ColonyCrateScale);
            }
            int bucket = CrateBucket(colony.Inv.Ore, game.LocCap(colony.Id, Res.Ore), colony.Inv.Alloy, game.LocCap(colony.Id, Res.Alloy));
            SetCrates(view, bucket, SiteFar(bv));
            bool shown = bucket > 0;
            if (view.Root.gameObject.activeSelf != shown) view.Root.gameObject.SetActive(shown);
        }

        /// <summary>The ground between ring sites 1 and 2: north of the colony centre at the ring's spread.</summary>
        private static Vector3 CrateDir(Vector3 c)
        {
            Vector3 east = Vector3.Cross(Vector3.up, c).normalized;
            Vector3 north = Vector3.Cross(c, east).normalized;
            return (c * Mathf.Cos(RingSpread) + north * Mathf.Sin(RingSpread)).normalized;
        }

        private CrateView NewCrates(string name, Transform parent, Material mat)
        {
            var go = NewObject(name, parent, MeshFactory.CrateStack(1, true), mat);
            go.SetActive(false);
            return new CrateView { Root = go.transform, Filter = go.GetComponent<MeshFilter>(), Renderer = go.GetComponent<MeshRenderer>() };
        }

        /// <summary>Puts the stack of <paramref name="bucket"/> crates on, only when the bucket or the detail changed.</summary>
        private static void SetCrates(CrateView view, int bucket, bool far)
        {
            if (view.Bucket == bucket && view.Far == far) return;
            view.Bucket = bucket;
            view.Far = far;
            if (bucket > 0) view.Filter.sharedMesh = MeshFactory.CrateStack(bucket, far);
        }

        // ------------------------------------------------------------------ lanes and convoys

        /// <summary>
        /// Works out the lanes of the built system (the haulers' routes grouped by pick-up, drop-off
        /// and cargo), their cargo rates and width buckets, and which haulers are beyond the drawn
        /// limit. Again when a command changed the game, the routes or ships changed, or each second.
        /// </summary>
        private void PlanLanes(Game game)
        {
            float now = Time.unscaledTime;
            var state = game.State;
            if (state.Revision == _lanePlanRevision && state.Routes.Count == _lanePlanRoutes && state.Ships.Count == _lanePlanShips
                && now - _lanePlanAt < LanePlanSeconds) return;
            _lanePlanAt = now;
            _lanePlanRevision = state.Revision;
            _lanePlanRoutes = state.Routes.Count;
            _lanePlanShips = state.Ships.Count;

            var old = new List<LanePlan>(_lanes);
            _lanes.Clear();
            _laneOfShip.Clear();
            _shipsHidden.Clear();
            int drawn = 0;
            foreach (var ship in state.Ships)
            {
                if (ship.Role != ShipRole.Hauler) continue;
                var route = game.FindRouteByShip(ship.Id);
                bool here = route != null ? RouteInView(game, route) : _builtSystem == 0;
                if (!here) continue;
                LanePlan lane = null;
                if (route != null)
                {
                    foreach (var l in _lanes)
                        if (l.FromLoc == route.FromLoc && l.ToLoc == route.ToLoc && l.Resource == route.Resource) lane = l;
                    if (lane == null)
                    {
                        lane = new LanePlan { FromLoc = route.FromLoc, ToLoc = route.ToLoc, Resource = route.Resource, LineShip = ship.Id };
                        // Keep the blip object of a lane that was already there.
                        foreach (var l in old)
                            if (l.Blip != null && l.FromLoc == lane.FromLoc && l.ToLoc == lane.ToLoc && l.Resource == lane.Resource) { lane.Blip = l.Blip; l.Blip = null; }
                        _lanes.Add(lane);
                    }
                    // Whole units a second (RouteRate is in internal units, alloy 1000x finer than ore), so lanes of either cargo compare.
                    try { lane.Rate += (double)game.RouteRate(ship.Level, route.Resource, route.FromLoc, route.ToLoc) / Units.Scale(route.Resource); }
                    catch (System.OverflowException) { lane.Rate += 1e12; }
                    catch (System.DivideByZeroException) { }
                    _laneOfShip[ship.Id] = lane;
                }
                if (drawn < ShipsDrawnMax) drawn++;
                else
                {
                    _shipsHidden.Add(ship.Id);
                    if (lane != null) lane.Convoy = true;
                }
            }
            foreach (var l in old) if (l.Blip != null) Destroy(l.Blip.gameObject);
            double busiest = 0;
            foreach (var l in _lanes) busiest = System.Math.Max(busiest, l.Rate);
            foreach (var l in _lanes)
            {
                l.Bucket = LaneBucket(l.Rate, busiest);
                // A convoy's lane carries more than its drawn ships show: one bucket wider.
                if (l.Convoy) l.Bucket = Mathf.Min(LaneBuckets, l.Bucket + 1);
            }
        }

        /// <summary>True when a route has an end in the built system (its line and ship are drawn here).</summary>
        private bool RouteInView(Game game, Route route)
        {
            return LocInView(game, route.FromLoc) || LocInView(game, route.ToLoc);
        }

        private bool LocInView(Game game, int loc)
        {
            if (loc == 0) return _builtSystem == 0;
            var colony = game.FindColony(loc);
            return colony != null && WorldGenerator.SystemOf(colony.BodyId) == _builtSystem;
        }

        /// <summary>True when this hauler is beyond the drawn limit (UpdateShips hides it).</summary>
        private bool ShipInConvoy(int shipId) { return _shipsHidden.Contains(shipId); }

        /// <summary>True when this hauler's route line draws its lane (the lane's first hauler), so a lane of hidden ships keeps one line.</summary>
        private bool LaneLineOwner(int shipId)
        {
            LanePlan lane;
            return _laneOfShip.TryGetValue(shipId, out lane) && lane.LineShip == shipId;
        }

        /// <summary>Sets a hauler's route line to its lane's width bucket (only when the bucket changed).</summary>
        private void ApplyLaneWidth(ShipView view)
        {
            if (view.Line == null) return;
            LanePlan lane;
            int bucket = _laneOfShip.TryGetValue(view.ShipId, out lane) ? lane.Bucket : 0;
            if (bucket == view.LaneBucket) return;
            view.LaneBucket = bucket;
            view.Line.widthMultiplier = RouteLineWidth * (bucket > 0 ? LaneWidthScale(bucket) : 1f);
        }

        /// <summary>
        /// The convoy blips: an engine-flare sprite (the hauler flare material, already drawn) that
        /// crosses each convoy lane every 2 s on the haulers' arc, facing the camera; at mid-lane with
        /// Reduced motion; hidden in a close-up.
        /// </summary>
        private void UpdateConvoyBlips(double seconds)
        {
            var cam = _app.Cam;
            bool overview = _app.FocusedBody < 0;
            float phase = Settings.ReducedMotion ? 0.5f : (float)(Time.unscaledTime / ConvoyBlipSeconds % 1.0);
            foreach (var lane in _lanes)
            {
                if (!lane.Convoy)
                {
                    if (lane.Blip != null && lane.Blip.gameObject.activeSelf) lane.Blip.gameObject.SetActive(false);
                    continue;
                }
                if (lane.Blip == null)
                {
                    lane.Blip = NewObject("Convoy", _root, MeshFactory.GlowQuad(), FlareMat((int)ShipRole.Hauler)).transform;
                    lane.Blip.localScale = Vector3.one * 0.42f;
                }
                if (lane.Blip.gameObject.activeSelf != overview) lane.Blip.gameObject.SetActive(overview);
                if (!overview) continue;
                Vector3 from = LocPosition(lane.FromLoc, seconds), to = LocPosition(lane.ToLoc, seconds);
                float p = phase * phase * (3f - 2f * phase);
                lane.Blip.position = Vector3.Lerp(from, to, p) + Vector3.up * (Mathf.Sin(p * Mathf.PI) * 0.9f + 0.3f);
                if (cam != null) lane.Blip.rotation = cam.transform.rotation;
            }
        }
    }
}
