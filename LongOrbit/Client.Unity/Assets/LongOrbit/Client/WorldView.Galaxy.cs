using System.Collections.Generic;
using LongOrbit.Core;
using UnityEngine;

namespace LongOrbit.Client
{
    /// <summary>Where a star stands for the player on the galaxy map.</summary>
    public enum StarState { Uncharted = 0, Charted = 1, Open = 2 }

    /// <summary>
    /// The galaxy map: every star of the sector as a small glowing body, jump lanes between them,
    /// and scouts flying jump expeditions. Open systems are bright, charted ones (reachable through
    /// a lane from an open system) are visible by name, and the rest are faint and nameless.
    /// Star states differ by size and label text as well as colour; lanes to charted stars are dashed.
    /// Like the system view, this is presentation only; the rules live in LongOrbit.Core.
    ///
    /// The look comes from <see cref="GalaxyArt"/> when its shaders are there: star sprites with
    /// spikes, one lane mesh and a baked spiral disc under each sector. Without them the map keeps
    /// its plain look: a small sphere and a glow per star and a line renderer per lane.
    /// </summary>
    public sealed partial class WorldView
    {
        private sealed class StarView
        {
            public StarNode Node;
            public Transform Root;
            /// <summary>The star's body: a sphere in the plain look, an empty scaled to the core radius with sprites.</summary>
            public Transform Body;
            public Transform Glow;
            public Material BodyMat;
            public Material GlowMat;
            public StarState Shown = (StarState)(-1);
        }

        private sealed class LaneView
        {
            public int A, B;
            /// <summary>A sector gate lane: drawn thicker and violet.</summary>
            public bool Gate;
            /// <summary>The plain look's line; null when the lanes are drawn by GalaxyArt.</summary>
            public LineRenderer Line;
            public int Shown = -1;
            /// <summary>Short segments drawn instead of Line while the lane leads to a charted star; made on first use.</summary>
            public Transform Dashes;
            public readonly List<LineRenderer> DashLines = new List<LineRenderer>();
        }

        // Lanes from an open star to a charted one are dashed, so they differ from open-to-open lanes
        // by shape as well as by colour (amber against teal). Lengths are in map units.
        private const float LaneDash = 0.9f, LaneDashPeriod = 1.6f, LaneDashWidth = 1.3f;

        public const float GalaxyScale = 1f / 1000f;   // map units per milli-unit

        private Transform _galaxyRoot, _galaxySelection, _galaxyScout;
        /// <summary>v0.31.0, the Beacon era: one more ring on the home star's marker (the selection ring's mesh and material, a second ring).</summary>
        private Transform _galaxyHomeRing;
        private readonly List<StarView> _starViews = new List<StarView>();
        private readonly List<LaneView> _laneViews = new List<LaneView>();
        private readonly List<Transform> _jumpShips = new List<Transform>();
        private long _galaxySeed = long.MinValue;
        /// <summary>Sectors in the built view; the map grows when an exit star opens, and the view is rebuilt.</summary>
        private int _galaxySectors = -1;
        /// <summary>Distance from the map origin to the farthest star, in map units.</summary>
        private float _galaxyExtent = 22f;
        private StarState[] _starStates = new StarState[0];
        /// <summary>The drawn look of the built map; null for the plain look (spheres and line renderers).</summary>
        private GalaxyArt _galaxyArt;
        /// <summary>High contrast as the lanes were last styled for (GalaxyArt look).</summary>
        private bool _galaxyLaneContrast;

        // Star body radius by state (Uncharted, Charted, Open), in map units. Both looks use it, and the
        // selection and guidance rings are sized from it.
        private static readonly float[] GalaxyBodyRadius = { 0.42f, 0.72f, 0.95f };

        /// <summary>Number of star kinds with a name in the string table (star.kind.0 to star.kind.3).</summary>
        private const int StarKindCount = 4;

        public static string StarKindName(int kind)
        {
            return Strings.T("star.kind." + Mathf.Clamp(kind, 0, StarKindCount - 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        public static StarState StateOf(Game game, int index)
        {
            if (game.IsSystemUnlocked(index)) return StarState.Open;
            foreach (int n in game.Galaxy.Neighbours(index))
                if (game.IsSystemUnlocked(n)) return StarState.Charted;
            return StarState.Uncharted;
        }

        public Vector3 StarPosition(int index)
        {
            var stars = _app.Game.Galaxy.Stars;
            if (index < 0 || index >= stars.Count) return Vector3.zero;
            var s = stars[index];
            return new Vector3(s.X, s.Y, s.Z) * GalaxyScale;
        }

        // ------------------------------------------------------------------ build

        private void BuildGalaxy()
        {
            if (_galaxyArt != null) _galaxyArt.Release();   // now, not at the end of the frame
            _galaxyArt = null;
            if (_galaxyRoot != null) Destroy(_galaxyRoot.gameObject);
            _starViews.Clear();
            _laneViews.Clear();
            _jumpShips.Clear();
            _jumpStreaks.Clear();

            var game = _app.Game;
            var map = game.Galaxy;
            _galaxySeed = game.State.UniverseSeed;
            _galaxySectors = map.SectorCount;
            _galaxyRoot = new GameObject("Galaxy").transform;
            _galaxyRoot.SetParent(transform, false);
            _galaxyArt = GalaxyArt.Create(_galaxyRoot);
            if (_galaxyArt != null) _galaxyArt.Build(map, _galaxySeed, GalaxyScale);
            _galaxyLaneContrast = Settings.HighContrast;

            foreach (var lane in map.Lanes)
            {
                bool gate = map.IsGateLane(lane[0], lane[1]);
                var lv = new LaneView { A = lane[0], B = lane[1], Gate = gate };
                if (_galaxyArt == null)
                {
                    lv.Line = NewLine((gate ? "Gate " : "Lane ") + lane[0] + "-" + lane[1], _galaxyRoot, 0.09f, Color.white, false);
                    lv.Line.positionCount = 2;
                    lv.Line.SetPosition(0, StarPosition(lane[0]));
                    lv.Line.SetPosition(1, StarPosition(lane[1]));
                }
                _laneViews.Add(lv);
            }

            _galaxyExtent = 22f;
            foreach (var node in map.Stars)
                _galaxyExtent = Mathf.Max(_galaxyExtent, new Vector2(node.X, node.Z).magnitude * GalaxyScale);
            ApplyGalaxyLimits();

            foreach (var node in map.Stars)
            {
                var sv = new StarView { Node = node };
                sv.Root = new GameObject("Star " + node.Name).transform;
                sv.Root.SetParent(_galaxyRoot, false);
                sv.Root.localPosition = StarPosition(node.Index);
                if (_galaxyArt != null)
                {
                    // Drawn by the sprite mesh; the empty body only carries the core radius.
                    sv.Body = NewObject("Body", sv.Root, null, null).transform;
                }
                else
                {
                    sv.BodyMat = new Material(_app.PlanetMaterial);
                    sv.Body = NewObject("Body", sv.Root, MeshFactory.SmoothSphere(3), sv.BodyMat).transform;
                    sv.GlowMat = Additive(Color.white, 0.6f, 2.4f);
                    sv.Glow = NewObject("Glow", sv.Root, MeshFactory.GlowQuad(), sv.GlowMat).transform;
                }
                _starViews.Add(sv);
            }

            var selMat = Additive(new Color(0.37f, 0.94f, 0.9f, 1f), 1.6f, 0f);
            selMat.SetFloat("_Cull", 0f);
            _galaxySelection = NewObject("Selection", _galaxyRoot, MeshFactory.Ring(1.0f, 1.08f, Color.white, Color.white), selMat).transform;
            _galaxySelection.gameObject.SetActive(false);
            // v0.31.0: the Beacon era's ring round the home star, in the same material (no SetPass call of its own).
            _galaxyHomeRing = NewObject("Home beacon ring", _galaxyRoot, MeshFactory.Ring(1.0f, 1.05f, Color.white, Color.white), selMat).transform;
            _galaxyHomeRing.gameObject.SetActive(false);
        }

        /// <summary>For the scripted checks: true while the galaxy map draws the Beacon era's ring on the home star.</summary>
        public bool GalaxyHomeRingShown { get { return _galaxyHomeRing != null && _galaxyHomeRing.gameObject.activeInHierarchy; } }

        /// <summary>The Beacon era's ring on the home star (v0.31.0): from era 4 drawn, round the home star's marker, facing the camera.</summary>
        private void UpdateGalaxyHomeRing(Camera cam)
        {
            if (_galaxyHomeRing == null) return;
            bool show = EraLook >= 4 && _starViews.Count > 0;
            if (_galaxyHomeRing.gameObject.activeSelf != show) _galaxyHomeRing.gameObject.SetActive(show);
            if (!show) return;
            StarView home = _starViews[0];
            foreach (var sv in _starViews) if (sv.Node.Index == 0) home = sv;
            _galaxyHomeRing.position = home.Root.position;
            // Outside the selection ring (body x 1.6 + 0.4), so both read when home is selected.
            _galaxyHomeRing.localScale = Vector3.one * (home.Body.localScale.x * 2.3f + 0.7f);
            _galaxyHomeRing.rotation = Quaternion.FromToRotation(Vector3.up, (cam.transform.position - home.Root.position).normalized);
        }

        private Transform JumpShip(int i)
        {
            while (_jumpShips.Count <= i)
            {
                var ship = NewObject("Jump scout", _galaxyRoot, MeshFactory.Ship(ShipRole.Scout), _shipMat).transform;
                ship.localScale = Vector3.one * 0.9f;
                _jumpShips.Add(ship);
                AddJumpStreak(ship);
            }
            return _jumpShips[i];
        }

        // ------------------------------------------------------------------ per-frame

        /// <summary>Shows the galaxy or the current system, whichever the player is looking at.</summary>
        private bool UpdateViewMode()
        {
            bool galaxy = _app.GalaxyOpen;
            if (galaxy && (_galaxyRoot == null || _galaxySeed != _app.Game.State.UniverseSeed || _galaxySectors != _app.Game.Galaxy.SectorCount)) BuildGalaxy();
            if (_root != null && _root.gameObject.activeSelf == galaxy) _root.gameObject.SetActive(!galaxy);
            if (_galaxyRoot != null && _galaxyRoot.gameObject.activeSelf != galaxy) _galaxyRoot.gameObject.SetActive(galaxy);
            return galaxy;
        }

        private void UpdateGalaxy()
        {
            var game = _app.Game;
            var cam = _app.Cam;
            Labels.Clear();
            _stars.position = cam.transform.position;
            UpdateSky(cam);
            Shader.SetGlobalVector("_LongOrbitSunPos", new Vector4(0f, 30f, 0f, 0f));
            Shader.SetGlobalColor("_LongOrbitSunColor", Color.white);

            var states = StarStates(game);

            foreach (var sv in _starViews)
            {
                int index = sv.Node.Index;
                StarState state = states[index];
                if (state != sv.Shown)
                {
                    sv.Shown = state;
                    float size = GalaxyBodyRadius[Mathf.Clamp((int)state, 0, GalaxyBodyRadius.Length - 1)];
                    sv.Body.localScale = Vector3.one * size;
                    if (_galaxyArt != null) _galaxyArt.SetStar(index, state);
                    else
                    {
                        Color color = StarColors[Mathf.Clamp(sv.Node.StarKind, 0, StarColors.Length - 1)];
                        Color shown = state == StarState.Uncharted ? Color.Lerp(color, new Color(0.45f, 0.48f, 0.62f), 0.65f) : color;
                        PlanetLook.ApplyStar(sv.BodyMat, shown);
                        sv.BodyMat.SetFloat("_SelfLit", state == StarState.Open ? 1.7f : state == StarState.Charted ? 1.25f : 0.7f);
                        sv.GlowMat.SetColor("_BaseColor", shown);
                        sv.GlowMat.SetFloat("_Intensity", state == StarState.Open ? 0.75f : state == StarState.Charted ? 0.45f : 0.16f);
                        sv.Glow.localScale = Vector3.one * (state == StarState.Open ? 6.5f : state == StarState.Charted ? 4.2f : 2.4f);
                    }
                }
                if (sv.Glow != null)
                {
                    sv.Glow.rotation = cam.transform.rotation;
                    sv.Body.localRotation = Quaternion.Euler(0f, Time.time * 6f % 360f, 0f);
                }
                AddStarLabel(game, sv, state);
            }

            if (_galaxyArt != null && _galaxyLaneContrast != Settings.HighContrast)
            {
                // Restyle every lane for the new contrast setting.
                _galaxyLaneContrast = Settings.HighContrast;
                foreach (var lv in _laneViews) lv.Shown = -1;
            }
            for (int li = 0; li < _laneViews.Count; li++)
            {
                var lv = _laneViews[li];
                StarState a = states[lv.A], b = states[lv.B];
                int kind = a == StarState.Open && b == StarState.Open ? 2
                    : (a == StarState.Open || b == StarState.Open) ? 1 : 0;
                if (kind == lv.Shown) continue;
                lv.Shown = kind;
                if (_galaxyArt != null)
                {
                    _galaxyArt.SetLane(li, kind, lv.Gate, _galaxyLaneContrast);
                    continue;
                }
                Color c;
                if (lv.Gate)
                {
                    // Sector gates are violet and heavier than any lane, crossed or not.
                    c = kind == 2 ? new Color(0.72f, 0.5f, 1f, 0.75f)
                        : kind == 1 ? new Color(0.78f, 0.45f, 1f, 0.6f)
                        : new Color(0.7f, 0.5f, 1f, 0.25f);
                    lv.Line.widthMultiplier = kind == 0 ? 0.14f : 0.24f;
                }
                else
                {
                    c = kind == 2 ? new Color(0.37f, 0.94f, 0.9f, 0.55f)
                        : kind == 1 ? new Color(1f, 0.75f, 0.3f, 0.5f)
                        : new Color(0.7f, 0.75f, 1f, 0.07f);
                    lv.Line.widthMultiplier = kind == 0 ? 0.05f : 0.1f;
                }
                lv.Line.startColor = c;
                lv.Line.endColor = c;
                ShowLaneDashes(lv, kind == 1, c);
            }

            if (_galaxyArt != null)
            {
                // The camera's actual distance (Rig.Distance is the target it eases towards).
                if (_app.Rig != null) _galaxyArt.SetZoom(Vector3.Distance(cam.transform.position, _app.Rig.Target));
                _galaxyArt.Tick(game);
            }
            AddSectorLabels(game);
            UpdateJumpShips(game);
            UpdateGalaxySelection(cam);
            UpdateGalaxyHomeRing(cam);   // v0.31.0
            UpdateGuideRing(cam);
        }

        /// <summary>
        /// Shows a lane as dashes (true) or as its solid line. Runs only when the lane's state changes;
        /// the dash segments are built the first time a lane needs them and kept.
        /// </summary>
        private void ShowLaneDashes(LaneView lv, bool dashed, Color color)
        {
            if (lv.Line == null) return;
            lv.Line.enabled = !dashed;
            if (dashed && lv.Dashes == null)
            {
                lv.Dashes = new GameObject("Dashes").transform;
                lv.Dashes.SetParent(lv.Line.transform, false);
                Vector3 a = StarPosition(lv.A), b = StarPosition(lv.B);
                int count = Mathf.Max(3, Mathf.RoundToInt(Vector3.Distance(a, b) / LaneDashPeriod));
                float share = Mathf.Clamp01(LaneDash / LaneDashPeriod);
                for (int i = 0; i < count; i++)
                {
                    float t0 = (i + (1f - share) * 0.5f) / count, t1 = t0 + share / count;
                    var dash = NewLine("Dash", lv.Dashes, 0.1f, color, false);
                    dash.positionCount = 2;
                    dash.SetPosition(0, Vector3.Lerp(a, b, t0));
                    dash.SetPosition(1, Vector3.Lerp(a, b, t1));
                    lv.DashLines.Add(dash);
                }
            }
            if (lv.Dashes == null) return;
            if (lv.Dashes.gameObject.activeSelf != dashed) lv.Dashes.gameObject.SetActive(dashed);
            if (!dashed) return;
            foreach (var dash in lv.DashLines)
            {
                dash.startColor = color;
                dash.endColor = color;
                dash.widthMultiplier = lv.Line.widthMultiplier * LaneDashWidth;
            }
        }

        /// <summary>
        /// Open, charted or uncharted for every star, in one pass over the lanes. Same result as
        /// StateOf for each star, but the cost per frame grows with the map, not with its square.
        /// </summary>
        private StarState[] StarStates(Game game)
        {
            int n = _starViews.Count;
            if (_starStates.Length != n) _starStates = new StarState[n];
            for (int i = 0; i < n; i++) _starStates[i] = StarState.Uncharted;
            foreach (var s in game.State.Systems)
                if (s.Index >= 0 && s.Index < n) _starStates[s.Index] = StarState.Open;
            foreach (var lv in _laneViews)
            {
                if (_starStates[lv.A] == StarState.Open && _starStates[lv.B] == StarState.Uncharted) _starStates[lv.B] = StarState.Charted;
                else if (_starStates[lv.B] == StarState.Open && _starStates[lv.A] == StarState.Uncharted) _starStates[lv.A] = StarState.Charted;
            }
            return _starStates;
        }

        /// <summary>"Sector 2", "Sector 3", ... under each later sector's entry star, and "Sector 1" at home once there are several.</summary>
        private void AddSectorLabels(Game game)
        {
            var map = game.Galaxy;
            if (map.SectorCount < 2) return;
            for (int s = 0; s < map.SectorCount && s < _galaxySectors; s++)
            {
                int entry = map.Sectors[s].EntryStar;
                if (entry < 0 || entry >= _starViews.Count) continue;
                // A negative lift puts the label below the star, clear of the star's own name.
                Labels.Add(new WorldLabel { Id = "sector" + s, World = _starViews[entry].Root.position, Title = Strings.F("world.sector", s + 1), Tone = 3, Lift = -78 });
            }
        }

        private void AddStarLabel(Game game, StarView sv, StarState state)
        {
            int index = sv.Node.Index;
            if (state == StarState.Uncharted) return;
            var label = new WorldLabel { Id = "star" + index, World = sv.Root.position + Vector3.up * 1.1f, Title = sv.Node.Name, Lift = 30 };
            if (state == StarState.Open)
            {
                int colonies = 0;
                foreach (var c in game.State.Colonies) if (WorldGenerator.SystemOf(c.BodyId) == index) colonies++;
                label.Sub = index == 0 ? Strings.T("world.star.home") : colonies > 0 ? Strings.F(colonies == 1 ? "world.star.colony_one" : "world.star.colony_many", colonies) : Strings.T("world.star.explored");
                label.Tone = 2;
            }
            else
            {
                var mission = game.FindMissionForSystem(index);
                if (mission != null && mission.State == MissionState.Traveling) { label.Sub = Strings.F("world.star.jumping", Format.Duration(mission.EndMs - _app.NowMs)); label.Tone = 0; }
                else if (mission != null) { label.Sub = Strings.T("world.star.jump_complete"); label.Tone = 1; }
                else if (!game.IsResearched(GameConfig.ResearchJumpDrive)) { label.Sub = Strings.T("world.star.needs_jump_drive"); label.Tone = 3; }
                else if (IsGateTarget(game, index) && !game.HasSectorGates()) { label.Sub = Strings.T("world.star.needs_gate"); label.Tone = 3; }
                else if (IsGateTarget(game, index)) { label.Sub = Strings.T("world.star.gate"); label.Tone = 1; }
                else { label.Sub = Strings.T("world.star.reachable"); label.Tone = 1; }
            }
            Labels.Add(label);
        }

        /// <summary>Game.IsGateJump, skipped for stars that cannot be a gate's arrival end (only a later sector's entry star can).</summary>
        private static bool IsGateTarget(Game game, int index)
        {
            int size = GalaxyGenerator.SectorSize;
            return index >= size && index % size == 0 && game.IsGateJump(index);
        }

        private void UpdateJumpShips(Game game)
        {
            int used = 0;
            foreach (var mission in game.State.Missions)
            {
                if (mission.Kind != MissionKind.Jump) continue;
                int from = NearestOpenNeighbour(game, mission.TargetSystem);
                Vector3 start = StarPosition(from), end = StarPosition(mission.TargetSystem);
                var ship = JumpShip(used);
                ship.gameObject.SetActive(true);
                Vector3 pos;
                if (mission.State == MissionState.Traveling)
                {
                    float p = Progress(mission.StartMs, mission.EndMs, _app.NowMs);
                    p = p * p * (3f - 2f * p);
                    Vector3 stop = end + (start - end).normalized * 1.3f;
                    pos = JumpPath(start, stop, p);
                    PlaceJumpStreak(used, start, stop, p);
                }
                else
                {
                    float angle = (float)(_app.NowMs % 9000L) / 9000f * Mathf.PI * 2f;
                    pos = JumpOrbit(end, angle);
                    PlaceJumpOrbitStreak(used, end, angle);
                }
                used++;
                Vector3 move = pos - ship.position;
                if (move.sqrMagnitude > 1e-7f) ship.rotation = Quaternion.Slerp(ship.rotation, Quaternion.LookRotation(move.normalized, Vector3.up), 0.25f);
                ship.position = pos;
            }
            for (int i = used; i < _jumpShips.Count; i++) _jumpShips[i].gameObject.SetActive(false);
        }

        private static int NearestOpenNeighbour(Game game, int index)
        {
            int best = 0;
            long bestLength = long.MaxValue;
            foreach (int n in game.Galaxy.Neighbours(index))
            {
                if (!game.IsSystemUnlocked(n)) continue;
                long length = game.Galaxy.LaneLengthMilli(n, index);
                if (length < bestLength) { bestLength = length; best = n; }
            }
            return best;
        }

        private void UpdateGalaxySelection(Camera cam)
        {
            int selected = _app.SelectedStar;
            bool show = selected >= 0 && selected < _starViews.Count;
            _galaxySelection.gameObject.SetActive(show);
            if (!show) return;
            var sv = _starViews[selected];
            _galaxySelection.position = sv.Root.position;
            _galaxySelection.localScale = Vector3.one * (sv.Body.localScale.x * 1.6f + 0.4f);
            _galaxySelection.rotation = Quaternion.FromToRotation(Vector3.up, (cam.transform.position - sv.Root.position).normalized);
        }

        // ------------------------------------------------------------------ camera and picking

        private void SetGalaxyCamera()
        {
            var rig = _app.Rig;
            rig.AllowPan = true;
            rig.FrameYaw = 0f;
            rig.MinPitch = 30f; rig.MaxPitch = 85f;
            rig.Distance = 74f; rig.Pitch = 62f; rig.Yaw = 0f;
            rig.Lift = 0.12f;
            ApplyGalaxyLimits();
            Vector3 focus = StarPosition(_app.SelectedStar >= 0 ? _app.SelectedStar : _app.ViewSystem);
            if (_galaxySectors > 1)
            {
                // Several sectors: centre on the chosen star, wherever it is along the chain.
                rig.Target = new Vector3(focus.x, 0f, focus.z);
            }
            else
            {
                // The home sector alone: halfway to the chosen star keeps the whole disc in view.
                rig.Target = new Vector3(focus.x, 0f, focus.z) * 0.5f;
            }
        }

        /// <summary>
        /// Zoom and pan limits that cover every generated sector. The rig clamps panning to a disc
        /// around the origin, so the limit is the farthest star plus a margin. The home sector alone
        /// keeps the original limits.
        /// </summary>
        private void ApplyGalaxyLimits()
        {
            var rig = _app.Rig;
            rig.MinDistance = 18f;
            rig.MaxDistance = Mathf.Max(120f, _galaxyExtent * 1.6f + 40f);
            rig.PanLimit = Mathf.Max(26f, _galaxyExtent + 4f);
            if (rig.Distance > rig.MaxDistance) rig.Distance = rig.MaxDistance;
        }

        private void HandleGalaxyTap(Vector2 screen)
        {
            var cam = _app.Cam;
            float best = float.MaxValue;
            int bestStar = -1;
            float minPixels = Mathf.Max(48f, Screen.width * 0.07f);
            foreach (var sv in _starViews)
            {
                float d = ScreenDistance(cam, sv.Root.position, screen);
                if (d < minPixels && d < best) { best = d; bestStar = sv.Node.Index; }
            }
            if (bestStar >= 0)
            {
                // A second tap on an open system goes into it.
                if (_app.SelectedStar == bestStar && _app.Game.IsSystemUnlocked(bestStar)) _app.OpenSystem(bestStar);
                else _app.SelectStar(bestStar);
            }
            else if (_app.SelectedStar >= 0) _app.SelectStar(-1);
        }

        /// <summary>Screen-space point where a star is drawn, for scripted taps.</summary>
        public Vector3 GalaxyStarWorld(int index) { return StarPosition(index); }
    }
}
