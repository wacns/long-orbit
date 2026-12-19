using System.Collections.Generic;
using Frontier.Core;
using UnityEngine;

namespace Frontier.Client
{
    /// <summary>Where a star stands for the player on the galaxy map.</summary>
    public enum StarState { Uncharted = 0, Charted = 1, Open = 2 }

    /// <summary>
    /// The galaxy map: every star of the sector as a small glowing body, jump lanes between them,
    /// and scouts flying jump expeditions. Open systems are bright, charted ones (reachable through
    /// a lane from an open system) are visible by name, and the rest are faint and nameless.
    /// Like the system view, this is presentation only; the rules live in Frontier.Core.
    /// </summary>
    public sealed partial class WorldView
    {
        private sealed class StarView
        {
            public StarNode Node;
            public Transform Root;
            public Transform Body;
            public Transform Glow;
            public Material BodyMat;
            public Material GlowMat;
            public StarState Shown = (StarState)(-1);
        }

        private sealed class LaneView
        {
            public int A, B;
            public LineRenderer Line;
            public int Shown = -1;
        }

        public const float GalaxyScale = 1f / 1000f;   // map units per milli-unit

        private Transform _galaxyRoot, _galaxySelection, _galaxyScout;
        private readonly List<StarView> _starViews = new List<StarView>();
        private readonly List<LaneView> _laneViews = new List<LaneView>();
        private readonly List<Transform> _jumpShips = new List<Transform>();
        private long _galaxySeed = long.MinValue;

        private static readonly string[] StarKindNames = { "Yellow star", "Orange dwarf", "Blue-white star", "Red dwarf" };

        public static string StarKindName(int kind)
        {
            return StarKindNames[Mathf.Clamp(kind, 0, StarKindNames.Length - 1)];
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
            if (_galaxyRoot != null) Destroy(_galaxyRoot.gameObject);
            _starViews.Clear();
            _laneViews.Clear();
            _jumpShips.Clear();

            var game = _app.Game;
            var map = game.Galaxy;
            _galaxySeed = game.State.UniverseSeed;
            _galaxyRoot = new GameObject("Galaxy").transform;
            _galaxyRoot.SetParent(transform, false);

            foreach (var lane in map.Lanes)
            {
                var lv = new LaneView { A = lane[0], B = lane[1] };
                lv.Line = NewLine("Lane " + lane[0] + "-" + lane[1], _galaxyRoot, 0.09f, Color.white, false);
                lv.Line.positionCount = 2;
                lv.Line.SetPosition(0, StarPosition(lane[0]));
                lv.Line.SetPosition(1, StarPosition(lane[1]));
                _laneViews.Add(lv);
            }

            foreach (var node in map.Stars)
            {
                var sv = new StarView { Node = node };
                sv.Root = new GameObject("Star " + node.Name).transform;
                sv.Root.SetParent(_galaxyRoot, false);
                sv.Root.localPosition = StarPosition(node.Index);
                sv.BodyMat = new Material(_app.PlanetMaterial);
                sv.Body = NewObject("Body", sv.Root, MeshFactory.SmoothSphere(3), sv.BodyMat).transform;
                sv.GlowMat = Additive(Color.white, 0.6f, 2.4f);
                sv.Glow = NewObject("Glow", sv.Root, MeshFactory.GlowQuad(), sv.GlowMat).transform;
                _starViews.Add(sv);
            }

            var selMat = Additive(new Color(0.37f, 0.94f, 0.9f, 1f), 1.6f, 0f);
            selMat.SetFloat("_Cull", 0f);
            _galaxySelection = NewObject("Selection", _galaxyRoot, MeshFactory.Ring(1.0f, 1.08f, Color.white, Color.white), selMat).transform;
            _galaxySelection.gameObject.SetActive(false);
        }

        private Transform JumpShip(int i)
        {
            while (_jumpShips.Count <= i)
            {
                var ship = NewObject("Jump scout", _galaxyRoot, MeshFactory.Ship(ShipRole.Scout), _shipMat).transform;
                ship.localScale = Vector3.one * 0.9f;
                _jumpShips.Add(ship);
            }
            return _jumpShips[i];
        }

        // ------------------------------------------------------------------ per-frame

        /// <summary>Shows the galaxy or the current system, whichever the player is looking at.</summary>
        private bool UpdateViewMode()
        {
            bool galaxy = _app.GalaxyOpen;
            if (galaxy && (_galaxyRoot == null || _galaxySeed != _app.Game.State.UniverseSeed)) BuildGalaxy();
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
            Shader.SetGlobalVector("_FrontierSunPos", new Vector4(0f, 30f, 0f, 0f));
            Shader.SetGlobalColor("_FrontierSunColor", Color.white);

            var states = new StarState[_starViews.Count];
            for (int i = 0; i < _starViews.Count; i++) states[i] = StateOf(game, i);

            foreach (var sv in _starViews)
            {
                int index = sv.Node.Index;
                StarState state = states[index];
                if (state != sv.Shown)
                {
                    sv.Shown = state;
                    Color color = StarColors[Mathf.Clamp(sv.Node.StarKind, 0, StarColors.Length - 1)];
                    Color shown = state == StarState.Uncharted ? Color.Lerp(color, new Color(0.45f, 0.48f, 0.62f), 0.65f) : color;
                    PlanetLook.ApplyStar(sv.BodyMat, shown);
                    sv.BodyMat.SetFloat("_SelfLit", state == StarState.Open ? 1.7f : state == StarState.Charted ? 1.25f : 0.7f);
                    float size = state == StarState.Open ? 0.95f : state == StarState.Charted ? 0.72f : 0.42f;
                    sv.Body.localScale = Vector3.one * size;
                    sv.GlowMat.SetColor("_BaseColor", shown);
                    sv.GlowMat.SetFloat("_Intensity", state == StarState.Open ? 0.75f : state == StarState.Charted ? 0.45f : 0.16f);
                    sv.Glow.localScale = Vector3.one * (state == StarState.Open ? 6.5f : state == StarState.Charted ? 4.2f : 2.4f);
                }
                sv.Glow.rotation = cam.transform.rotation;
                sv.Body.localRotation = Quaternion.Euler(0f, Time.time * 6f % 360f, 0f);
                AddStarLabel(game, sv, state);
            }

            foreach (var lv in _laneViews)
            {
                StarState a = states[lv.A], b = states[lv.B];
                int kind = a == StarState.Open && b == StarState.Open ? 2
                    : (a == StarState.Open || b == StarState.Open) ? 1 : 0;
                if (kind == lv.Shown) continue;
                lv.Shown = kind;
                Color c = kind == 2 ? new Color(0.37f, 0.94f, 0.9f, 0.55f)
                    : kind == 1 ? new Color(1f, 0.75f, 0.3f, 0.5f)
                    : new Color(0.7f, 0.75f, 1f, 0.07f);
                lv.Line.startColor = c;
                lv.Line.endColor = c;
                lv.Line.widthMultiplier = kind == 0 ? 0.05f : 0.1f;
            }

            UpdateJumpShips(game);
            UpdateGalaxySelection(cam);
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
                label.Sub = index == 0 ? "Home" : colonies > 0 ? colonies + (colonies == 1 ? " colony" : " colonies") : "Explored";
                label.Tone = 2;
            }
            else
            {
                var mission = game.FindMissionForSystem(index);
                if (mission != null && mission.State == MissionState.Traveling) { label.Sub = "Scout jumping " + Format.Duration(mission.EndMs - _app.NowMs); label.Tone = 0; }
                else if (mission != null) { label.Sub = "Jump complete"; label.Tone = 1; }
                else if (!game.IsResearched(GameConfig.ResearchJumpDrive)) { label.Sub = "Needs Jump Drive"; label.Tone = 3; }
                else { label.Sub = "Reachable"; label.Tone = 1; }
            }
            Labels.Add(label);
        }

        private void UpdateJumpShips(Game game)
        {
            int used = 0;
            foreach (var mission in game.State.Missions)
            {
                if (mission.Kind != MissionKind.Jump) continue;
                int from = NearestOpenNeighbour(game, mission.TargetSystem);
                Vector3 start = StarPosition(from), end = StarPosition(mission.TargetSystem);
                Vector3 pos;
                if (mission.State == MissionState.Traveling)
                {
                    float p = Mathf.InverseLerp(mission.StartMs, mission.EndMs, _app.NowMs);
                    p = p * p * (3f - 2f * p);
                    Vector3 stop = end + (start - end).normalized * 1.3f;
                    pos = Vector3.Lerp(start, stop, p) + Vector3.up * Mathf.Sin(p * Mathf.PI) * 1.5f;
                }
                else
                {
                    double turns = _app.NowMs / 9000.0;
                    pos = end + new Vector3((float)System.Math.Cos(turns * 6.283) * 1.4f, 0.4f, (float)System.Math.Sin(turns * 6.283) * 1.4f);
                }
                var ship = JumpShip(used++);
                ship.gameObject.SetActive(true);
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
            rig.MinDistance = 18f; rig.MaxDistance = 120f; rig.PanLimit = 26f;
            rig.MinPitch = 30f; rig.MaxPitch = 85f;
            rig.Distance = 74f; rig.Pitch = 62f; rig.Yaw = 0f;
            rig.Lift = 0.12f;
            Vector3 focus = StarPosition(_app.SelectedStar >= 0 ? _app.SelectedStar : _app.ViewSystem);
            rig.Target = new Vector3(focus.x, 0f, focus.z) * 0.5f;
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
