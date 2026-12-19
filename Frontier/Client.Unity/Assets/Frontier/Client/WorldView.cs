using System.Collections.Generic;
using Frontier.Core;
using UnityEngine;

namespace Frontier.Client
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
        }

        private sealed class BodyView
        {
            public BodyLayout Layout;
            public Transform Root;         // position on the orbit
            public Transform Globe;        // spins; sites are children
            public MeshFilter Filter;
            public Material Mat;
            public Material HaloMat;
            public BodyType ShownType = (BodyType)(-1);
            public string SiteSignature;
            public Vector3 ColonyDir;
            public readonly List<SiteView> Sites = new List<SiteView>();
        }

        private sealed class ShipView
        {
            public int ShipId;
            public Transform Root;
            public Vector3 LastPos;
            public LineRenderer Line;
        }

        public const float StationOrbit = 2.5f;
        public const float SiteScale = 0.42f;

        // Sizes and distances are illustrative, not to scale: worlds are drawn larger and orbits
        // pushed outward so everything stays readable and tappable on a phone.
        private static float ViewRadius(BodyLayout b) { return b.SizeMilli / 1000f * 1.25f; }
        private static float ViewOrbit(BodyLayout b) { return b.OrbitMilli / 1000f * 1.2f + 0.8f; }

        public readonly List<WorldLabel> Labels = new List<WorldLabel>();

        private GameApp _app;
        private Transform _root, _stars, _station, _sunGlow, _selection;
        private readonly List<BodyView> _bodies = new List<BodyView>();
        private readonly Dictionary<int, ShipView> _ships = new Dictionary<int, ShipView>();
        private int _builtSystem = -1;
        private long _builtSeed;
        private Material _lineMat, _shipMat, _siteMat;
        private Color _sunColor = Color.white;

        private static readonly Color[] StarColors =
        {
            new Color(1.00f, 0.83f, 0.42f), new Color(1.00f, 0.62f, 0.30f), new Color(0.75f, 0.88f, 1.00f), new Color(1.00f, 0.42f, 0.35f),
        };

        public void Init(GameApp app)
        {
            _app = app;
            _lineMat = new Material(app.AlphaMaterial);
            _shipMat = new Material(app.ToonMaterial);
            _shipMat.SetFloat("_Ambient", 0.45f);
            _shipMat.SetFloat("_RimStrength", 0.35f);
            _shipMat.SetFloat("_Emission", 2.2f);
            _siteMat = new Material(app.ToonMaterial);
            _siteMat.SetFloat("_Ambient", 0.5f);
            _siteMat.SetFloat("_RimStrength", 0.25f);
            _siteMat.SetFloat("_Emission", 2.0f);

            var stars = NewObject("Stars", null, MeshFactory.StarField(7), Additive(Color.white, 1.4f, 2.5f));
            _stars = stars.transform;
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
            if (_root != null) Destroy(_root.gameObject);
            _bodies.Clear();
            _ships.Clear();
            _station = null;

            var game = _app.Game;
            _builtSystem = _app.ViewSystem;
            _builtSeed = game.State.UniverseSeed;
            var system = game.GetSystem(_builtSystem);

            _root = new GameObject("System " + system.Layout.Name).transform;
            _root.SetParent(transform, false);

            Color starColor = StarColors[Mathf.Clamp(system.Layout.StarKind, 0, StarColors.Length - 1)];
            _sunColor = Color.Lerp(Color.white, starColor, 0.35f);

            var sunMat = new Material(_app.PlanetMaterial);
            PlanetLook.ApplyStar(sunMat, starColor);
            var sun = NewObject("Star", _root, MeshFactory.SmoothSphere(4), sunMat);
            sun.transform.localScale = Vector3.one * 1.15f;
            _sunGlow = NewObject("StarGlow", _root, MeshFactory.GlowQuad(), Additive(starColor, 0.8f, 2.4f)).transform;
            _sunGlow.localScale = Vector3.one * 7.5f;

            foreach (var layout in system.Layout.Bodies)
            {
                float radius = ViewOrbit(layout);
                var orbit = NewLine("Orbit " + layout.Name, _root, 0.035f, new Color(0.65f, 0.72f, 1f, 0.16f), true);
                orbit.positionCount = 96;
                for (int i = 0; i < 96; i++)
                {
                    float a = Mathf.PI * 2f * i / 96f;
                    orbit.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, 0, Mathf.Sin(a) * radius));
                }

                var bv = new BodyView { Layout = layout };
                bv.Root = new GameObject("Body " + layout.Name).transform;
                bv.Root.SetParent(_root, false);
                bv.Mat = new Material(_app.PlanetMaterial);
                // Atmosphere halo: a slightly larger shell that does not spin with the globe.
                const float haloScale = 1.14f;
                bv.HaloMat = new Material(_app.AtmosphereMaterial);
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

                if (layout.HasRing)
                {
                    var ringMat = new Material(_app.AlphaMaterial);
                    ringMat.SetFloat("_Cull", 0f);
                    var ring = NewObject("Ring", bv.Root, MeshFactory.Ring(1.35f, 2.1f, new Color(0.95f, 0.85f, 0.65f, 0.55f), new Color(0.8f, 0.6f, 0.5f, 0.05f)), ringMat);
                    ring.transform.localScale = Vector3.one * (ViewRadius(layout));
                    ring.transform.localRotation = Quaternion.Euler(18f, 0, 9f);
                }
                _bodies.Add(bv);
            }

            if (_builtSystem == 0)
            {
                var stationMat = new Material(_shipMat);
                _station = NewObject("Station", _root, MeshFactory.Station(), stationMat).transform;
                _station.localScale = Vector3.one * 0.42f;
                var stationOrbit = NewLine("Orbit Station", _root, 0.03f, new Color(0.35f, 0.95f, 0.9f, 0.14f), true);
                stationOrbit.positionCount = 64;
                for (int i = 0; i < 64; i++)
                {
                    float a = Mathf.PI * 2f * i / 64f;
                    stationOrbit.SetPosition(i, new Vector3(Mathf.Cos(a) * StationOrbit, 0, Mathf.Sin(a) * StationOrbit));
                }
            }

            var selMat = Additive(new Color(0.37f, 0.94f, 0.9f, 1f), 1.6f, 0f);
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
                if (site.Slot == slot) return v.Root.position + v.Globe.rotation * site.LocalDir * ViewRadius(v.Layout) * 1.08f;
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
            if (UpdateViewMode()) { UpdateGalaxy(); return; }
            if (_builtSystem != _app.ViewSystem || _builtSeed != _app.Game.State.UniverseSeed) Rebuild();
            else UpdateWorld(false);
        }

        private void UpdateWorld(bool force)
        {
            var game = _app.Game;
            var cam = _app.Cam;
            double seconds = SystemSeconds();
            Labels.Clear();
            // The galaxy map moves the light, so set the system's star light every frame.
            Shader.SetGlobalVector("_FrontierSunPos", Vector4.zero);
            Shader.SetGlobalColor("_FrontierSunColor", _sunColor);

            _stars.position = cam.transform.position;
            _sunGlow.rotation = cam.transform.rotation;
            // In the planet close-up the camera can sit inside the glow billboard, so hide it there.
            bool glow = _app.FocusedBody < 0;
            if (_sunGlow.gameObject.activeSelf != glow) _sunGlow.gameObject.SetActive(glow);

            foreach (var bv in _bodies)
            {
                var state = game.FindBody(bv.Layout.Id);
                BodyType type = state != null && state.Surveyed ? state.Type : BodyType.Unknown;
                if (type != bv.ShownType || force)
                {
                    bv.ShownType = type;
                    bv.Filter.sharedMesh = MeshFactory.Planet(type, bv.Layout.VisualSeed);
                    PlanetLook.Apply(bv.Mat, type, bv.Layout.VisualSeed);
                    bv.HaloMat.SetColor("_BaseColor", PlanetLook.Atmosphere(type));
                    bv.HaloMat.SetFloat("_Intensity", PlanetLook.AtmosphereStrength(type));
                    bv.SiteSignature = null;   // the surface height changes with the type, so re-seat the sites
                }

                bv.Root.position = OrbitPosition(bv.Layout, seconds);
                float spin = (float)(seconds / (90.0 + bv.Layout.Slot * 25.0) * 360.0 % 360.0);
                bv.Globe.localRotation = Quaternion.Euler(0, -spin, 0);

                UpdateSites(bv, game);
                AddBodyLabels(bv, state, game);
            }

            if (_station != null)
            {
                _station.position = StationPosition(seconds);
                _station.rotation = Quaternion.Euler(12f, (float)(seconds * 9.0 % 360.0), 6f);
                if (_app.FocusedBody < 0)
                    Labels.Add(new WorldLabel { Id = "station", World = _station.position, Title = "Station", Tone = 3, Lift = 46 });
            }

            UpdateShips(game, seconds);
            UpdateSelection(cam);
            UpdateCamera(seconds);
        }

        private void UpdateSites(BodyView bv, Game game)
        {
            var colony = game.FindColonyOnBody(bv.Layout.Id);
            string signature = "";
            if (colony != null)
            {
                var body = game.FindBody(bv.Layout.Id);
                signature = colony.Tier + "/" + body.Slots;
                for (int s = 0; s < body.Slots; s++)
                {
                    var f = game.FindFacility(colony, s);
                    // Rebuild only when the type, visual tier or upgrading state of a site changes.
                    signature += f == null ? "|-" : "|" + (int)f.Type + (f.Level == 0 ? "c" : "b" + MeshFactory.FacilityTier(f.Level) + (f.UpgradeEndMs > 0 ? "u" : ""));
                }
            }
            if (signature == bv.SiteSignature) return;
            bv.SiteSignature = signature;

            foreach (var site in bv.Sites) Destroy(site.Root.gameObject);
            bv.Sites.Clear();
            if (colony == null) return;

            var state = game.FindBody(bv.Layout.Id);
            int unlocked = game.UnlockedSlots(colony);
            Vector3 c = bv.ColonyDir;
            Vector3 east = Vector3.Cross(Vector3.up, c).normalized;
            Vector3 north = Vector3.Cross(c, east).normalized;
            for (int s = 0; s < state.Slots; s++)
            {
                Vector3 dir = c;
                if (s > 0)
                {
                    float a = Mathf.PI * 0.5f * (s - 1) + Mathf.PI * 0.25f;
                    float spread = 34f * Mathf.Deg2Rad;
                    dir = (c * Mathf.Cos(spread) + (east * Mathf.Cos(a) + north * Mathf.Sin(a)) * Mathf.Sin(spread)).normalized;
                }
                var site = new SiteView { Slot = s, LocalDir = dir };
                site.Root = new GameObject("Site " + s).transform;
                site.Root.SetParent(bv.Globe, false);
                // Sit on the sculpted surface, sunk a touch so the pad meets uneven ground.
                site.Root.localPosition = dir * (MeshFactory.SurfaceRadius(bv.ShownType, bv.Layout.VisualSeed, dir) - 0.012f);
                site.Root.localRotation = Quaternion.FromToRotation(Vector3.up, dir);
                site.Root.localScale = Vector3.one * SiteScale;

                bool locked = s >= unlocked;
                NewObject("Pad", site.Root, MeshFactory.Pad(locked), _siteMat);
                var f = game.FindFacility(colony, s);
                if (f != null)
                {
                    var model = NewObject("Model", site.Root, MeshFactory.Facility(f.Level == 0 ? FacilityType.None : f.Type, MeshFactory.FacilityTier(f.Level)), _siteMat);
                    model.transform.localPosition = new Vector3(0, 0.05f, 0);
                    model.transform.localScale = Vector3.one * 0.82f;
                    // An upgrade in progress shows the current tier wrapped in scaffolding.
                    if (f.Level > 0 && f.UpgradeEndMs > 0)
                        NewObject("Scaffold", model.transform, MeshFactory.UpgradeScaffold(), _siteMat);
                }
                bv.Sites.Add(site);
            }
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
                if (mission != null && mission.State == MissionState.Traveling) { label.Sub = "Scout en route " + Format.Duration(mission.EndMs - _app.NowMs); label.Tone = 0; }
                else if (mission != null) { label.Sub = "Survey ready"; label.Tone = 1; }
                else if (state == null || !state.Surveyed) { label.Sub = "Unsurveyed"; label.Tone = 3; }
                else if (colony != null) { label.Sub = TierName(colony.Tier); label.Tone = 2; }
                else if (!state.Colonizable) { label.Sub = TypeName(state.Type); label.Tone = 3; }
                else { label.Sub = TypeName(state.Type) + " - open"; label.Tone = 0; }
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
                Vector3 worldDir = bv.Globe.rotation * site.LocalDir;
                if (Vector3.Dot(worldDir, toCam) < 0.15f) continue;
                var f = game.FindFacility(col, site.Slot);
                var label = new WorldLabel { Id = "site" + id + "_" + site.Slot, World = bv.Root.position + worldDir * radius * (1f + SiteScale * 1.45f), Lift = 6 };
                if (site.Slot >= unlocked) { label.Title = "Locked"; label.Tone = 3; }
                else if (f == null) { label.Title = "+ Build"; label.Tone = 1; }
                else if (f.Level == 0) { label.Title = "Building " + Format.Duration(f.UpgradeEndMs - _app.NowMs); label.Tone = 0; }
                else
                {
                    label.Title = game.Config.Facilities[f.Type].Name + " " + f.Level;
                    if (f.UpgradeEndMs > 0) { label.Sub = "Upgrading " + Format.Duration(f.UpgradeEndMs - _app.NowMs); }
                    label.Tone = site.Slot == _app.SelectedSlot ? 2 : 0;
                }
                Labels.Add(label);
            }
        }

        public static string TierName(int tier) { return tier == 1 ? "Outpost" : tier == 2 ? "Settlement" : "Colony"; }

        public static string TypeName(BodyType t)
        {
            switch (t)
            {
                case BodyType.Rocky: return "Rocky world";
                case BodyType.Desert: return "Desert world";
                case BodyType.Frozen: return "Frozen world";
                case BodyType.Ocean: return "Ocean world";
                case BodyType.Volcanic: return "Volcanic world";
                case BodyType.GasGiant: return "Gas giant";
                default: return "Unknown world";
            }
        }

        // ------------------------------------------------------------------ ships

        private ShipView GetShip(Ship ship)
        {
            ShipView view;
            if (_ships.TryGetValue(ship.Id, out view)) return view;
            view = new ShipView { ShipId = ship.Id };
            view.Root = NewObject("Ship " + ship.Id, _root, MeshFactory.Ship(ship.Role), _shipMat).transform;
            view.Root.localScale = Vector3.one * (ship.Role == ShipRole.Scout ? 0.46f : 0.52f);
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
            int haulerIndex = 0;
            foreach (var ship in game.State.Ships)
            {
                var view = GetShip(ship);
                Vector3 pos;
                bool visible = true;

                if (ship.Role == ShipRole.Scout)
                {
                    var mission = game.FindMissionByShip(ship.Id);
                    if (mission == null)
                    {
                        visible = _builtSystem == 0;
                        pos = StationPosition(seconds) + Circle(seconds / 14.0, 0.75f, 0.18f);
                    }
                    else if (mission.Kind == MissionKind.Jump)
                    {
                        // Leaving the home system on a jump: fly out towards that star, then vanish.
                        float p = Mathf.InverseLerp(mission.StartMs, mission.EndMs, _app.NowMs);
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
                            float p = Mathf.InverseLerp(mission.StartMs, mission.EndMs, _app.NowMs);
                            p = p * p * (3f - 2f * p);
                            Vector3 stop = end + (start - end).normalized * (r + 0.45f);
                            pos = Vector3.Lerp(start, stop, p) + Vector3.up * Mathf.Sin(p * Mathf.PI) * 1.2f;
                        }
                    }
                }
                else
                {
                    var route = game.FindRouteByShip(ship.Id);
                    if (route == null)
                    {
                        visible = _builtSystem == 0;
                        pos = StationPosition(seconds) + Circle(seconds / 18.0 + 0.3 + haulerIndex * 0.25, 1.0f + haulerIndex * 0.12f, -0.15f);
                        view.Line.enabled = false;
                    }
                    else
                    {
                        int trip = game.TravelSeconds(route.FromLoc, route.ToLoc);
                        double phase = ((_app.NowMs - route.StartedMs) / 1000.0 % trip) / trip;
                        float p = phase < 0.5 ? (float)(phase * 2.0) : (float)(2.0 - phase * 2.0);
                        p = p * p * (3f - 2f * p);
                        Vector3 from = LocPosition(route.FromLoc, seconds), to = LocPosition(route.ToLoc, seconds);
                        pos = Vector3.Lerp(from, to, p) + Vector3.up * (Mathf.Sin(p * Mathf.PI) * 0.9f + 0.3f);
                        Color c = route.Resource == Res.Ore ? new Color(1f, 0.68f, 0.2f, 0.5f) : new Color(0.55f, 0.8f, 1f, 0.5f);
                        view.Line.enabled = true;
                        view.Line.startColor = c;
                        view.Line.endColor = new Color(c.r, c.g, c.b, 0.12f);
                        view.Line.SetPosition(0, from);
                        view.Line.SetPosition(1, to);
                    }
                    haulerIndex++;
                }

                view.Root.gameObject.SetActive(visible);
                Vector3 move = pos - view.LastPos;
                if (move.sqrMagnitude > 1e-7f)
                    view.Root.rotation = Quaternion.Slerp(view.Root.rotation, Quaternion.LookRotation(move.normalized, Vector3.up), 0.25f);
                view.Root.position = pos;
                view.LastPos = pos;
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
            }
            else if (_app.SelectedSlot >= 0)
            {
                var view = FindView(_app.FocusedBody);
                if (view != null)
                    foreach (var site in view.Sites)
                        if (site.Slot == _app.SelectedSlot)
                        {
                            show = true;
                            float r = ViewRadius(view.Layout);
                            pos = view.Root.position + view.Globe.rotation * site.LocalDir * r * 1.03f;
                            size = r * SiteScale * 0.78f;
                            _selection.rotation = Quaternion.FromToRotation(Vector3.up, view.Globe.rotation * site.LocalDir);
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
                rig.MinDistance = 10f; rig.MaxDistance = 66f; rig.PanLimit = 13f;
                rig.MinPitch = 18f; rig.MaxPitch = 82f;
                rig.Distance = 37f; rig.Pitch = 46f; rig.Yaw = 20f;
                rig.Lift = 0.06f;
                return;
            }
            float r = ViewRadius(view.Layout);
            rig.AllowPan = false;
            rig.MinDistance = r * 3.2f; rig.MaxDistance = r * 11f;
            rig.MinPitch = -55f; rig.MaxPitch = 70f;
            rig.Distance = r * 6.8f;
            rig.Lift = 0.3f;   // the lower half of the screen belongs to the colony panel
            // Look straight at the colony site cluster, in the planet's own (spinning) frame.
            Vector3 d = view.ColonyDir;
            rig.Yaw = Mathf.Atan2(-d.x, -d.z) * Mathf.Rad2Deg;
            // Look across the surface rather than straight down, so buildings show their sides.
            rig.Pitch = Mathf.Asin(Mathf.Clamp(d.y, -1f, 1f)) * Mathf.Rad2Deg - 6f;
        }

        private void UpdateCamera(double seconds)
        {
            var view = FindView(_app.FocusedBody);
            if (view == null) return;
            _app.Rig.Target = view.Root.position;
            _app.Rig.FrameYaw = view.Globe.localRotation.eulerAngles.y;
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

            if (_app.FocusedBody >= 0)
            {
                var view = FindView(_app.FocusedBody);
                if (view == null) return;
                float r = ViewRadius(view.Layout);
                Vector3 toCam = (cam.transform.position - view.Root.position).normalized;
                foreach (var site in view.Sites)
                {
                    Vector3 dir = view.Globe.rotation * site.LocalDir;
                    if (Vector3.Dot(dir, toCam) < 0.1f) continue;
                    float d = ScreenDistance(cam, view.Root.position + dir * r * 1.08f, screen);
                    float reach = Mathf.Max(minPixels, PixelRadius(cam, view.Root.position + dir * r, r * SiteScale * 0.6f));
                    if (d < reach && d < best) { best = d; bestSlot = site.Slot; }
                }
                if (bestSlot >= 0) _app.SelectSlot(bestSlot);
                else if (_app.SelectedSlot >= 0) _app.ClearSelection();
                return;
            }

            foreach (var bv in _bodies)
            {
                float d = ScreenDistance(cam, bv.Root.position, screen);
                float reach = Mathf.Max(minPixels, PixelRadius(cam, bv.Root.position, ViewRadius(bv.Layout)) * 1.2f);
                if (d < reach && d < best) { best = d; bestBody = bv.Layout.Id; station = false; }
            }
            if (_station != null)
            {
                float d = ScreenDistance(cam, _station.position, screen);
                if (d < minPixels && d < best) { best = d; station = true; bestBody = -1; }
            }

            if (station) _app.SelectStation();
            else if (bestBody >= 0)
            {
                // A second tap on the selected colony world opens its close-up.
                if (_app.SelectedBody == bestBody && _app.Game.FindColonyOnBody(bestBody) != null) _app.FocusBody(bestBody);
                else _app.SelectBody(bestBody);
            }
            else if (_app.SelectedBody >= 0 || _app.StationSelected) _app.ClearSelection();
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
