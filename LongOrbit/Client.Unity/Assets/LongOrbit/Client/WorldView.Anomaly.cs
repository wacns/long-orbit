using System.Collections.Generic;
using LongOrbit.Core;
using UnityEngine;

namespace LongOrbit.Client
{
    /// <summary>
    /// Anomalies in the system view (v0.19.0): every anomaly a scout survey has found in the shown
    /// system gets a small marker (MeshFactory.Anomaly) with a soft halo in its kind's colour. A
    /// marker sits just outside the orbit of the world it is near and above the plane of the
    /// orbits, so no world ever passes through it. Markers turn slowly (a derelict tumbles, a lens
    /// ring spins; Reduced motion holds them still), carry a world label with their status, and
    /// are picked by screen distance like worlds. Research vessels fly out to the anomaly they
    /// analyse, circle it while they work and fly back when done.
    /// </summary>
    public sealed partial class WorldView
    {
        private sealed class AnomalyView
        {
            public int Id;
            public AnomalyKind Kind;
            public Transform Root;     // the marker's place (does not turn)
            public Transform Model;    // the turning model
            public Transform Halo;     // camera-facing glow
            public Vector3 Axis;       // the model's turning axis
        }

        // ---- placement (system units)
        private const float AnomalyOrbitGap = 1.14f;   // outside the world's orbit: half the step between orbits
        private const float AnomalyLift = 1.1f;        // above the plane of the orbits
        private const float AnomalyScale = 0.62f;
        private const float AnomalyHaloScale = 2.1f;
        private const float AnomalyTurnSeconds = 40f;  // one turn of a marker
        private const float VesselHover = 0.6f;        // radius a working vessel circles its anomaly at
        private const long VesselFlightMs = 90_000;    // the flight out and back (presentation only)

        private readonly List<AnomalyView> _anomalyViews = new List<AnomalyView>();
        private Material _anomalyMat;
        private long _anomalySignature = -1;

        /// <summary>Per frame in the system view: markers for the found anomalies, their turning, labels and halos.</summary>
        private void UpdateAnomalies(Game game, double seconds, bool force)
        {
            if (force)
            {
                // A rebuilt system destroyed the old root (deferred to the end of the frame), and the markers with it.
                foreach (var v in _anomalyViews) if (v.Root != null) Destroy(v.Root.gameObject);
                _anomalyViews.Clear();
                _anomalySignature = -1;
            }
            // Only a survey (or a started analysis) can show a new anomaly: look again only then.
            long signature = game.State.Stats.AnomaliesFound * 100_000 + (game.State.Anomalies != null ? game.State.Anomalies.Count : 0);
            if (signature != _anomalySignature)
            {
                _anomalySignature = signature;
                SyncAnomalyViews(game, game.RevealedAnomalies(_builtSystem));
            }

            bool overview = _app.FocusedBody < 0;
            var cam = _app.Cam;
            float turn = Settings.ReducedMotion ? 0f : (float)(seconds / AnomalyTurnSeconds * 360.0 % 360.0);
            foreach (var v in _anomalyViews)
            {
                if (v.Root.gameObject.activeSelf != overview) v.Root.gameObject.SetActive(overview);
                if (!overview) continue;
                v.Model.localRotation = Quaternion.AngleAxis(turn, v.Axis);
                v.Halo.rotation = cam.transform.rotation;
                var a = game.FindAnomaly(v.Id);
                if (a != null) Labels.Add(AnomalyLabel(game, a, v.Root.position));
            }

            // A newly selected anomaly (tapped, or opened from the Discoveries card in another system)
            // is brought to the middle of the view once, so it is not left under the banner or the drawer.
            if (!overview || _app.SelectedAnomaly == _framedAnomaly) return;
            if (_app.SelectedAnomaly < 0) { _framedAnomaly = -1; return; }
            var selected = FindAnomalyView(_app.SelectedAnomaly);
            if (selected == null) return;   // its system is still being built: try next frame
            _framedAnomaly = _app.SelectedAnomaly;
            Vector3 at = selected.Root.position;
            _app.Rig.Target = new Vector3(at.x, 0f, at.z);
        }

        private int _framedAnomaly = -1;

        /// <summary>Adds and removes markers to match the found anomalies of the shown system.</summary>
        private void SyncAnomalyViews(Game game, List<AnomalySpec> found)
        {
            for (int i = _anomalyViews.Count - 1; i >= 0; i--)
            {
                bool keep = false;
                foreach (var a in found) if (a.Id == _anomalyViews[i].Id) keep = true;
                if (keep) continue;
                if (_anomalyViews[i].Root != null) Destroy(_anomalyViews[i].Root.gameObject);
                _anomalyViews.RemoveAt(i);
            }
            if (_anomalyMat == null)
            {
                _anomalyMat = new Material(_app.ToonMaterial);
                _anomalyMat.SetFloat("_Ambient", 0.55f);
                _anomalyMat.SetFloat("_RimStrength", 0.45f);
                _anomalyMat.SetFloat("_Emission", 2.4f);
            }
            foreach (var a in found)
            {
                if (FindAnomalyView(a.Id) != null) continue;
                var root = new GameObject("Anomaly " + a.Id).transform;
                root.SetParent(_root, false);
                root.position = AnomalyPlace(game, a);
                var model = NewObject("Model", root, MeshFactory.Anomaly(a.Kind), _anomalyMat).transform;
                model.localScale = Vector3.one * AnomalyScale;
                var glow = MeshFactory.AnomalyGlow(a.Kind);
                var halo = NewObject("Halo", root, MeshFactory.GlowQuad(), Additive(glow, 0.55f, 2.2f)).transform;
                halo.localScale = Vector3.one * AnomalyHaloScale;
                // The axis comes from the id, so each marker turns its own way.
                float tilt = (a.AngleMilli % 7) * 9f;
                Vector3 axis = Quaternion.Euler(tilt, a.AngleMilli * 0.36f, 0f) * Vector3.up;
                _anomalyViews.Add(new AnomalyView { Id = a.Id, Kind = a.Kind, Root = root, Model = model, Halo = halo, Axis = axis });
            }
        }

        private AnomalyView FindAnomalyView(int id)
        {
            foreach (var v in _anomalyViews) if (v.Id == id) return v;
            return null;
        }

        /// <summary>Where an anomaly's marker sits: just outside its world's orbit, at its own angle, above the plane.</summary>
        private Vector3 AnomalyPlace(Game game, AnomalySpec a)
        {
            var body = game.GetBodyLayout(a.BodyId);
            float radius = (body != null ? ViewOrbit(body) : 6f) + AnomalyOrbitGap;
            float angle = a.AngleMilli / 1000f * Mathf.PI * 2f;
            return new Vector3(Mathf.Cos(angle) * radius, AnomalyLift, Mathf.Sin(angle) * radius);
        }

        /// <summary>The world label over a marker: its kind and its status (action needed once results are ready).</summary>
        private WorldLabel AnomalyLabel(Game game, AnomalySpec a, Vector3 at)
        {
            var label = new WorldLabel { Id = "anomaly" + a.Id, World = at + Vector3.up * 0.55f, Title = Strings.AnomalyKindName(a.Kind), Lift = 18 };
            var st = game.FindAnomalyState(a.Id);
            var status = st != null ? st.Status : AnomalyStatus.Found;
            switch (status)
            {
                case AnomalyStatus.Analysing: label.Sub = Strings.F("world.anomaly.analysing", Format.Duration(st.EndMs - _app.NowMs)); label.Tone = 0; break;
                case AnomalyStatus.Ready: label.Sub = Strings.T("world.anomaly.ready"); label.Tone = 1; break;
                case AnomalyStatus.Resolved: label.Sub = Strings.T("world.anomaly.done"); label.Tone = 3; break;
                default: label.Sub = Strings.T("world.anomaly.found"); label.Tone = 0; break;
            }
            if (_app.SelectedAnomaly == a.Id && label.Tone != 1) label.Tone = 2;
            return label;
        }

        /// <summary>The marker nearest a tap within reach, or -1. <paramref name="best"/> is the screen distance to beat.</summary>
        private int PickAnomaly(Camera cam, Vector2 screen, float minPixels, ref float best)
        {
            int picked = -1;
            foreach (var v in _anomalyViews)
            {
                if (!v.Root.gameObject.activeInHierarchy) continue;
                float d = ScreenDistance(cam, v.Root.position, screen);
                float reach = Mathf.Max(minPixels, PixelRadius(cam, v.Root.position, AnomalyScale * 0.7f));
                if (d < reach && d < best) { best = d; picked = v.Id; }
            }
            return picked;
        }

        /// <summary>The selection ring round the selected anomaly's marker, if it is shown. Returns true when it placed the ring.</summary>
        private bool AnomalySelection(out Vector3 pos, out float size)
        {
            pos = Vector3.zero;
            size = 1f;
            var v = FindAnomalyView(_app.SelectedAnomaly);
            if (v == null || !v.Root.gameObject.activeInHierarchy) return false;
            pos = v.Root.position;
            size = AnomalyScale * 1.25f;
            return true;
        }

        // ------------------------------------------------------------------ research vessels

        /// <summary>
        /// Where a research vessel is drawn: out to its anomaly over the first part of the analysis,
        /// circling it while it works, back to the station for a moment after, otherwise parked by
        /// the station. Returns false when it is not in the shown system.
        /// </summary>
        private bool ResearchVesselPosition(Game game, Ship ship, double seconds, int index, out Vector3 pos, out bool engines)
        {
            long now = _app.NowMs;
            engines = true;
            Vector3 home = _builtSystem == 0 ? StationPosition(seconds) : EdgePoint(0);
            var job = game.VesselJob(ship.Id);
            if (job != null)
            {
                Vector3 site = AnomalyWorld(game, job.Id);
                if (AnomalyGenerator.SystemOf(job.Id) != _builtSystem)
                {
                    // Working in another system: seen leaving the home system, then gone.
                    float pOut = Progress(job.StartMs, job.StartMs + VesselFlightMs, now);
                    pos = Vector3.Lerp(home, EdgePoint(AnomalyGenerator.SystemOf(job.Id)), pOut);
                    return _builtSystem == 0 && pOut < 1f;
                }
                long flight = System.Math.Min(VesselFlightMs, (job.EndMs - job.StartMs) / 4);
                Vector3 hover = site + Circle(seconds / 12.0 + index * 0.5, VesselHover, 0.15f);
                if (now < job.StartMs + flight)
                {
                    float p = Progress(job.StartMs, job.StartMs + flight, now);
                    p = p * p * (3f - 2f * p);
                    pos = Vector3.Lerp(home, hover, p) + Vector3.up * Mathf.Sin(p * Mathf.PI) * 1.2f;
                }
                else pos = hover;
                return true;
            }
            // Just finished: the flight home.
            AnomalyState last = null;
            foreach (var st in game.State.Anomalies)
                if (st.ShipId == ship.Id && st.Status != AnomalyStatus.Analysing && now >= st.EndMs && now < st.EndMs + VesselFlightMs && (last == null || st.EndMs > last.EndMs)) last = st;
            if (last != null && AnomalyGenerator.SystemOf(last.Id) == _builtSystem)
            {
                float p = Progress(last.EndMs, last.EndMs + VesselFlightMs, now);
                p = p * p * (3f - 2f * p);
                pos = Vector3.Lerp(AnomalyWorld(game, last.Id), home, p) + Vector3.up * Mathf.Sin(p * Mathf.PI) * 1.2f;
                return true;
            }
            // Parked by the station.
            engines = false;
            pos = StationPosition(seconds) + Circle(seconds / 16.0 + 0.6 + index * 0.4, 0.9f + index * 0.15f, 0.3f);
            return _builtSystem == 0;
        }

        /// <summary>Where an anomaly's marker is (or would be) in the shown system.</summary>
        private Vector3 AnomalyWorld(Game game, int id)
        {
            var v = FindAnomalyView(id);
            if (v != null) return v.Root.position;
            var a = game.FindAnomaly(id);
            return a != null ? AnomalyPlace(game, a) : Vector3.zero;
        }

        /// <summary>World position of an anomaly's marker, or zero when it is not shown. Used by the scripted smoke run.</summary>
        public Vector3 AnomalyPosition(int id)
        {
            var v = FindAnomalyView(id);
            return v != null ? v.Root.position : Vector3.zero;
        }

        /// <summary>Anomaly markers in the shown system. Used by the scripted smoke run.</summary>
        public int AnomalyMarkerCount() { return _anomalyViews.Count; }

        /// <summary>Research vessels drawn in the shown system right now. Used by the scripted smoke run.</summary>
        public int ResearchVesselsShown()
        {
            int n = 0;
            foreach (var kv in _ships)
            {
                var ship = _app.Game.FindShip(kv.Key);
                if (ship != null && ship.Role == ShipRole.Research && kv.Value.Root.gameObject.activeSelf) n++;
            }
            return n;
        }
    }
}
