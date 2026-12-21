using System.Collections.Generic;
using LongOrbit.Core;
using UnityEngine;

namespace LongOrbit.Client
{
    /// <summary>
    /// Feedback in the 3D view (v0.28.0 "Feel it"). Display only: nothing here writes the game state.
    ///
    /// Dockings. A hauler docks at the station when its drawn trip reaches the station end of its
    /// route: halfway round the trip for a route to the station (ToLoc 0), at the end of each trip
    /// for a route from it (FromLoc 0). Each frame counts the station visits each hauler has made
    /// since its route started, in whole milliseconds from the same clock and trip time the ship is
    /// drawn with (UpdateShips); one more than last frame is a docking. Every frame that does not
    /// follow the last one closely (the first after a load, a rebuild, a resume, a skip of time, a
    /// return from the galaxy map, or the clock going back) only re-reads the counts, so nothing
    /// bursts out after a pause. A docking with cargo plays the rising dock chime (AudioDirector.Dock)
    /// in every view; a delivery to the station also queues a pop for the HUD (Hud.Feel), which shows
    /// it in the system overview. The pop's amount is one trip's worth of what the economy moves:
    /// the route's last per-tick amount times the round trip in ticks, sold at the route's price when
    /// the station sells it (less what fills a reserve), so the pops of a minute add up to that
    /// minute's sales. A pickup at the station (a route from it) chimes but shows no pop: nothing
    /// was earned there.
    ///
    /// Survey reveal. When a world's survey comes in while the game runs (never on load, catch-up
    /// or Start over), the world fades in from dark over <see cref="FeelRevealSeconds"/>: a black
    /// shell over the globe clears and the atmosphere brightens. On Low quality only the atmosphere
    /// and a small settle of the globe's size; with Reduced motion nothing moves (the look is there
    /// at once). The reveal sound plays and the HUD shows the world's name plate.
    ///
    /// Fleet camera. On the Fleet tab in the system overview the camera frames the station's orbit
    /// and the worlds at both ends of every hauler route inside the band the HUD leaves free, from
    /// a low angle and as far out as that takes, so the ships are seen against the system and the
    /// star stays small. Leaving the tab puts the earlier framing back unless the player moved the
    /// camera (the zoom-out limit comes back either way).
    ///
    /// After a skip of time in a world's close-up the camera is placed at once (Snap): the world has
    /// moved along its orbit meanwhile, and easing there swept the view through the star (the
    /// v0.27 "Fleet running" screenshot).
    ///
    /// Breakpoint pulse (v0.29.1). When a facility reaches a breakpoint (GameApp.Announce), one
    /// ring pulse goes out from its site in that colony's close-up, or, in the system view, from the
    /// world where its routes pick up (only when a hauler route leaves that colony). It is the
    /// completion flash's pooled ring (WorldView.StartPulseAt: same mesh, same pooled additive
    /// glow, no new material), in gold and larger, so it reads apart from the plain completion
    /// flash that plays at the same site. None in Calm mode or with Reduced motion.
    ///
    /// Scripted runs: dockings, reveals and breakpoint pulses are off unless a check turns
    /// <see cref="FeelInSmoke"/> on, so the pinned screenshots stay as they were (breakpoint pulses
    /// are still counted).
    /// </summary>
    public sealed partial class WorldView
    {
        /// <summary>What a docking pop counts.</summary>
        public enum FeelKind { Credits, Ore, Alloy }

        /// <summary>A docking at the station, queued for the HUD's pop. Amount is internal units of its kind.</summary>
        public struct FeelDock
        {
            public long Amount;
            public FeelKind Kind;
        }

        /// <summary>Test hook: dockings and survey reveals are noticed in a scripted run only while this is on.</summary>
        public static bool FeelInSmoke;

        /// <summary>A frame later than this after the last one is a gap: nothing is announced, only re-read.</summary>
        private const long FeelGapMs = 1500;
        public const float FeelRevealSeconds = 1.2f;
        private const float FeelRevealLowSeconds = 0.6f;
        private const float FeelRevealShell = 1.08f;      // shell radius over the globe's, clear of its mountains
        // A low angle: the band the Fleet sheet leaves is short and wide only in world terms, so a
        // flatter view fits a whole system's routes at a far smaller distance than a top-down one.
        private const float FeelFleetPitch = 34f;
        private const float FeelFleetMinDistance = 14f, FeelFleetMaxDistance = 120f;
        private const int FeelQueueMax = 16;
        /// <summary>The breakpoint pulse is this much larger than a completion flash at the same site.</summary>
        private const float BreakpointPulseScale = 1.8f;
        /// <summary>In the system view the ring round the pick-up world spans this many times the world's radius at its widest.</summary>
        private const float BreakpointPulseWorldSpan = 2.1f;
        private static readonly Color BreakpointPulseColor = new Color(1f, 0.85f, 0.42f, 1f);

        private sealed class FeelTrack
        {
            public int RouteId = -1;
            public long StartedMs;
            public int FromLoc, ToLoc;
            public long Visits;
        }

        private sealed class FeelRevealView
        {
            public BodyView Body;
            public Transform Shell;
            public Material Mat;
            public float Start, Seconds;
            public float HaloBase;
        }

        private readonly Dictionary<int, FeelTrack> _feelTracks = new Dictionary<int, FeelTrack>();
        private readonly Queue<FeelDock> _feelDocks = new Queue<FeelDock>();
        private readonly Queue<int> _feelReveals = new Queue<int>();
        private readonly List<FeelRevealView> _feelRevealViews = new List<FeelRevealView>();
        private readonly List<Vector3> _feelFitPoints = new List<Vector3>();
        private static Mesh _feelShellMesh;
        private long _feelLastMs = long.MinValue;
        private bool _feelContinuous, _feelJumped;

        // The Fleet framing: on, moved by the player, the framing it replaced, and what it last wrote.
        private bool _feelFleetOn, _feelFleetMoved;
        private Vector3 _feelSavedTarget, _feelWroteTarget;
        private float _feelSavedYaw, _feelSavedPitch, _feelSavedDistance, _feelSavedLift, _feelSavedMaxDistance;
        private float _feelWroteYaw, _feelWrotePitch, _feelWroteDistance;

        /// <summary>Dockings noticed since the app started. Used by the scripted smoke run.</summary>
        public int FeelDockCount { get; private set; }

        /// <summary>Survey reveals started since the app started. Used by the scripted smoke run.</summary>
        public int FeelRevealCount { get; private set; }

        /// <summary>
        /// Breakpoint pulses asked for outside Calm mode and Reduced motion since the app started,
        /// whether or not the site was in view (and also in a scripted run, where nothing is drawn
        /// unless FeelInSmoke is on). Used by the scripted smoke run.
        /// </summary>
        public int BreakpointPulseCount { get; private set; }

        /// <summary>True while the Fleet tab's framing is applied and the player has not moved the camera.</summary>
        public bool FeelFleetFramed { get { return _feelFleetOn && !_feelFleetMoved; } }

        /// <summary>Whether dockings and reveals are noticed now (always, except in a scripted run that has not asked for them).</summary>
        private bool FeelLive { get { return !_app.SmokeMode || FeelInSmoke; } }

        /// <summary>The next docking for the HUD's pops, oldest first.</summary>
        public bool TakeFeelDock(out FeelDock dock)
        {
            if (_feelDocks.Count > 0) { dock = _feelDocks.Dequeue(); return true; }
            dock = default(FeelDock);
            return false;
        }

        /// <summary>The next world whose survey reveal started, for the HUD's name plate.</summary>
        public bool TakeFeelReveal(out int bodyId)
        {
            if (_feelReveals.Count > 0) { bodyId = _feelReveals.Dequeue(); return true; }
            bodyId = -1;
            return false;
        }

        /// <summary>True while a world's reveal is still fading in. Used by the scripted smoke run.</summary>
        public bool FeelRevealActive(int bodyId)
        {
            foreach (var r in _feelRevealViews) if (r.Body != null && r.Body.Layout.Id == bodyId) return true;
            return false;
        }

        // ------------------------------------------------------------------ frame hooks (UpdateWorld)

        /// <summary>First thing in UpdateWorld: is this frame a close follow-on of the last one?</summary>
        private void FeelBeginFrame(bool force)
        {
            long now = _app.NowMs;
            bool known = _feelLastMs != long.MinValue;
            bool gap = !known || now < _feelLastMs || now - _feelLastMs > FeelGapMs;
            _feelContinuous = !force && !gap;
            _feelJumped = !force && known && gap;
            _feelLastMs = now;
        }

        /// <summary>Last thing in UpdateWorld, after the camera: the close-up's snap after a skip, the Fleet framing and the reveals.</summary>
        private void FeelEndFrame()
        {
            // A world's close-up after a skip of time: its world has moved along the orbit, and the
            // rig's easing would sweep the view through the star on the way. Place it at once.
            if (_feelJumped && _app.FocusedBody >= 0 && !_app.GalaxyOpen) _app.Rig.Snap();
            FeelFleetCamera();
            FeelUpdateReveals();
        }

        /// <summary>Called by OnFocusChanged: the framing it sets is the new normal one, and the Fleet framing starts again from it.</summary>
        private void FeelFocusChanged()
        {
            _feelFleetOn = false;
            _feelFleetMoved = false;
        }

        // ------------------------------------------------------------------ dockings

        /// <summary>Per hauler on a route, from UpdateShips, with the trip time it is drawn with.</summary>
        private void FeelTrackDock(Ship ship, Route route, int tripSeconds)
        {
            bool toStation = route.ToLoc == 0, fromStation = route.FromLoc == 0;
            if (tripSeconds <= 0 || (!toStation && !fromStation)) return;
            long tripMs = tripSeconds * 1000L;
            long elapsed = _app.NowMs - route.StartedMs;
            // Station visits so far: at half a trip, then every trip, for a route to the station; at
            // the end of every trip for a route from it (the start is a departure, not a visit).
            long visits = elapsed < 0 ? -1 : toStation ? (elapsed + tripMs / 2) / tripMs : elapsed / tripMs;

            FeelTrack t;
            if (!_feelTracks.TryGetValue(ship.Id, out t)) { t = new FeelTrack(); _feelTracks[ship.Id] = t; }
            bool same = t.RouteId == route.Id && t.StartedMs == route.StartedMs && t.FromLoc == route.FromLoc && t.ToLoc == route.ToLoc;
            long before = t.Visits;
            t.RouteId = route.Id;
            t.StartedMs = route.StartedMs;
            t.FromLoc = route.FromLoc;
            t.ToLoc = route.ToLoc;
            t.Visits = visits;
            // Exactly one more visit on a follow-on frame of the same route is a docking; anything
            // else (a new route, a gap, a skip of several trips) is only re-read.
            if (!same || !_feelContinuous || !FeelLive || visits != before + 1) return;
            FeelDocked(ship, route, toStation);
        }

        private void FeelDocked(Ship ship, Route route, bool toStation)
        {
            var plan = _app.Game.Plan;
            var rp = plan != null ? plan.FindRouteByShip(ship.Id) : null;
            if (rp == null || rp.LastMoved <= 0) return;   // an empty hold docks in silence
            FeelDockCount++;
            AudioDirector.Dock();
            if (!toStation || _builtSystem != 0) return;   // a pickup earns nothing; no station drawn elsewhere

            FeelDock dock;
            if (!FeelTripValue(rp, out dock)) return;
            while (_feelDocks.Count >= FeelQueueMax) _feelDocks.Dequeue();
            _feelDocks.Enqueue(dock);
        }

        /// <summary>
        /// One trip's worth of a route into the station: the last per-tick amount times the round trip
        /// in ticks, in credits when the station sells it (less what still fills the reserve), else in
        /// the resource. Matches the economy's own sum over the trip while the flow is steady.
        /// </summary>
        public static bool FeelTripValue(RoutePlan rp, long stationStock, out FeelDock dock)
        {
            dock = default(FeelDock);
            if (rp == null || rp.LastMoved <= 0 || rp.RoundTripSeconds <= 0) return false;
            long ticks = rp.RoundTripSeconds * 1000L / Units.TickMs;
            long moved = rp.LastMoved * ticks;
            FeelKind res = rp.Resource == Res.Alloy ? FeelKind.Alloy : FeelKind.Ore;
            if (rp.Sold)
            {
                long room = rp.Reserve > 0 ? System.Math.Max(0L, rp.Reserve - stationStock) : 0L;
                long sold = System.Math.Max(0L, moved - room);
                if (sold > 0)
                {
                    dock.Amount = sold * rp.Price;
                    dock.Kind = FeelKind.Credits;
                    return true;
                }
            }
            dock.Amount = moved;
            dock.Kind = res;
            return true;
        }

        private bool FeelTripValue(RoutePlan rp, out FeelDock dock)
        {
            var station = _app.Game.State.Station;
            return FeelTripValue(rp, station != null ? station.Get(rp.Resource) : 0L, out dock);
        }

        // ------------------------------------------------------------------ breakpoint pulse

        /// <summary>
        /// A facility reached a breakpoint (GameApp.Announce, through BreakpointSites): one gold ring
        /// pulse at its site in that colony's close-up, or round its world in the system view when a
        /// hauler route picks up there. Nothing elsewhere (galaxy map, another world's close-up,
        /// another system), and nothing in Calm mode or with Reduced motion.
        /// </summary>
        public void PulseBreakpoint(int colonyId, int slot)
        {
            if (_app == null || _app.Game == null) return;
            if (Settings.CalmMode || Settings.ReducedMotion) return;
            BreakpointPulseCount++;
            if (!FeelLive || _app.GalaxyOpen) return;
            var game = _app.Game;
            var colony = game.FindColony(colonyId);
            var bv = colony != null ? FindView(colony.BodyId) : null;
            if (bv == null) return;   // not in the system on screen
            long now = _app.NowMs;
            if (_app.FocusedBody == colony.BodyId)
            {
                if (bv.Orbital) StartPlatformPulse(bv, slot, BreakpointPulseColor, now);
                else
                {
                    Vector3 dir = SlotDir(bv.ColonyDir, slot);
                    StartPulseAt(bv.Globe, dir * (MeshFactory.SurfaceRadius(bv.ShownType, bv.Layout.VisualSeed, dir) + 0.02f),
                                 Quaternion.FromToRotation(Vector3.up, dir), SiteScale * BreakpointPulseScale, BreakpointPulseColor, now);
                }
                return;
            }
            if (_app.FocusedBody >= 0) return;
            bool pickup = false;
            foreach (var route in game.State.Routes) if (route.FromLoc == colonyId) { pickup = true; break; }
            if (!pickup) return;
            // A flat ring on the orbital plane round the world, under its root (which lasts until a rebuild).
            StartPulseAt(bv.Root, Vector3.zero, Quaternion.identity, ViewRadius(bv.Layout) * BreakpointPulseWorldSpan / PulseEndRadius, BreakpointPulseColor, now);
        }

        // ------------------------------------------------------------------ survey reveal

        /// <summary>From UpdateWorld, right after a world's look changed from unsurveyed to its type.</summary>
        private void FeelBodyRevealed(BodyView bv)
        {
            if (!_feelContinuous || !FeelLive) return;
            FeelRevealCount++;
            while (_feelReveals.Count >= FeelQueueMax) _feelReveals.Dequeue();
            _feelReveals.Enqueue(bv.Layout.Id);
            AudioDirector.Fx(Sfx.Reveal);
            if (Settings.ReducedMotion) return;   // the look is simply there

            bool low = Settings.Quality == GraphicsQuality.Low;
            var view = new FeelRevealView
            {
                Body = bv,
                Start = Time.unscaledTime,
                Seconds = low ? FeelRevealLowSeconds : FeelRevealSeconds,
                HaloBase = -1f,   // read at the end of the frame, once the terraformed look has been applied too
            };
            if (!low)
            {
                // A black shell over the globe, cleared over the reveal (alpha material: premultiplied, no depth write).
                view.Mat = new Material(_app.AlphaMaterial) { name = "Reveal " + bv.Layout.Name, renderQueue = 3001 };
                view.Mat.SetColor(BaseColorId, new Color(0f, 0f, 0f, 1f));
                view.Mat.SetFloat(IntensityId, 1f);
                view.Mat.SetFloat("_Cull", 2f);   // back faces off: the far side would darken the rim twice
                view.Shell = NewObject("Reveal", bv.Root, FeelShellMesh(), view.Mat).transform;
                view.Shell.localScale = Vector3.one * (ViewRadius(bv.Layout) * FeelRevealShell);
            }
            // One reveal per world at a time: a new one replaces the old.
            for (int i = _feelRevealViews.Count - 1; i >= 0; i--)
                if (_feelRevealViews[i].Body == bv) FeelEndReveal(i);
            _feelRevealViews.Add(view);   // FeelEndFrame, later this frame, draws it dark
        }

        private void FeelUpdateReveals()
        {
            for (int i = _feelRevealViews.Count - 1; i >= 0; i--)
            {
                var v = _feelRevealViews[i];
                // Gone with a rebuild (the shell lives under the old root): only the material is left to free.
                bool gone = v.Body == null || v.Body.Globe == null || (v.Mat != null && v.Shell == null) || !_bodies.Contains(v.Body);
                float t = (Time.unscaledTime - v.Start) / Mathf.Max(0.05f, v.Seconds);
                if (gone || t >= 1f || Settings.ReducedMotion) { FeelEndReveal(i); continue; }
                FeelApplyReveal(v, t);
            }
        }

        /// <summary>The reveal's look at <paramref name="t"/> (0 dark, 1 done).</summary>
        private void FeelApplyReveal(FeelRevealView v, float t)
        {
            float u = Smooth(t);
            if (v.HaloBase < 0f) v.HaloBase = v.Body.HaloMat != null ? v.Body.HaloMat.GetFloat(IntensityId) : 0f;
            if (v.Mat != null) v.Mat.SetColor(BaseColorId, new Color(0f, 0f, 0f, 1f - u));
            if (v.Body.HaloMat != null) v.Body.HaloMat.SetFloat(IntensityId, v.HaloBase * u);
            if (v.Mat == null && v.Body.Globe != null)   // Low quality: a small settle of the globe's size instead of the shell
                v.Body.Globe.localScale = Vector3.one * (ViewRadius(v.Body.Layout) * Mathf.Lerp(0.9f, 1f, u));
        }

        private void FeelEndReveal(int index)
        {
            var v = _feelRevealViews[index];
            _feelRevealViews.RemoveAt(index);
            if (v.Body != null && _bodies.Contains(v.Body))
            {
                if (v.Body.HaloMat != null && v.HaloBase >= 0f) v.Body.HaloMat.SetFloat(IntensityId, v.HaloBase);
                if (v.Body.Globe != null) v.Body.Globe.localScale = Vector3.one * ViewRadius(v.Body.Layout);
            }
            if (v.Shell != null) Destroy(v.Shell.gameObject);
            if (v.Mat != null) Destroy(v.Mat);
        }

        /// <summary>The smooth sphere with white vertex colours (the unlit shader multiplies by them).</summary>
        private static Mesh FeelShellMesh()
        {
            if (_feelShellMesh != null) return _feelShellMesh;
            var src = MeshFactory.SmoothSphere(3);
            var mesh = Instantiate(src);
            mesh.name = "reveal-shell";
            var colors = new Color[mesh.vertexCount];
            for (int i = 0; i < colors.Length; i++) colors[i] = Color.white;
            mesh.colors = colors;
            _feelShellMesh = mesh;
            return mesh;
        }

        // ------------------------------------------------------------------ Fleet camera

        private void FeelFleetCamera()
        {
            var rig = _app.Rig;
            var hud = _app.Hud;
            bool want = _app.Tab == Tab.Fleet && !_app.GalaxyOpen && _app.FocusedBody < 0 && !rig.Surface
                        && (hud == null || !hud.IntroOpen) && FeelFleetPoints() > 0;
            if (!want)
            {
                if (_feelFleetOn) FeelFleetEnd();
                return;
            }
            if (!_feelFleetOn)
            {
                _feelFleetOn = true;
                _feelFleetMoved = false;
                _feelSavedTarget = rig.Target; _feelSavedYaw = rig.Yaw; _feelSavedPitch = rig.Pitch;
                _feelSavedDistance = rig.Distance; _feelSavedLift = rig.Lift; _feelSavedMaxDistance = rig.MaxDistance;
                rig.Pitch = Mathf.Clamp(FeelFleetPitch, rig.MinPitch, rig.MaxPitch);
            }
            else if (!_feelFleetMoved && (rig.Target != _feelWroteTarget || rig.Yaw != _feelWroteYaw || rig.Pitch != _feelWrotePitch || rig.Distance != _feelWroteDistance))
            {
                _feelFleetMoved = true;   // the player turned, panned or zoomed: the view is theirs now
            }
            if (_feelFleetMoved) return;

            // The centre of what is framed, on the orbital plane, then the distance and lift that fit it in the band.
            Vector3 min = _feelFitPoints[0], max = _feelFitPoints[0];
            foreach (var p in _feelFitPoints) { min = Vector3.Min(min, p); max = Vector3.Max(max, p); }
            Vector3 target = new Vector3((min.x + max.x) * 0.5f, 0f, (min.z + max.z) * 0.5f);
            Quaternion rot = Quaternion.Euler(rig.Pitch, rig.Yaw + rig.FrameYaw, 0f);
            float top, bottom, lift;
            BandNdc(out top, out bottom);
            float d = FitToBand(target, rot, _feelFitPoints, Mathf.Max(rig.Distance, FeelFleetMinDistance), top, bottom, out lift);
            if (float.IsNaN(d) || float.IsInfinity(d)) d = rig.Distance;
            rig.Target = target;
            // Routes to the outer worlds may need more room than the usual zoom-out allows: the limit
            // follows the framing while it lasts (and comes back with the earlier framing).
            d = Mathf.Clamp(d, Mathf.Max(FeelFleetMinDistance, rig.MinDistance), FeelFleetMaxDistance);
            rig.MaxDistance = Mathf.Max(_feelSavedMaxDistance, d);
            rig.Distance = d;
            rig.Lift = Mathf.Clamp(lift, -0.4f, 0.9f);
            _feelWroteTarget = rig.Target; _feelWroteYaw = rig.Yaw; _feelWrotePitch = rig.Pitch; _feelWroteDistance = rig.Distance;
        }

        /// <summary>Leaving the Fleet framing: the earlier framing comes back, unless the player moved the camera meanwhile.</summary>
        private void FeelFleetEnd()
        {
            _feelFleetOn = false;
            var rig = _app.Rig;
            if (_app.FocusedBody >= 0 || _app.GalaxyOpen || rig.Surface) return;   // the new framing set its own limits
            rig.MaxDistance = _feelSavedMaxDistance;
            if (rig.Distance > rig.MaxDistance) rig.Distance = rig.MaxDistance;
            if (_feelFleetMoved) return;
            rig.Target = _feelSavedTarget; rig.Yaw = _feelSavedYaw; rig.Pitch = _feelSavedPitch;
            rig.Distance = _feelSavedDistance; rig.Lift = _feelSavedLift;
        }

        /// <summary>
        /// The points the Fleet framing keeps in view: the star, the station's whole orbit, and every
        /// world at an end of a hauler route that is drawn in this system. Returns how many there are
        /// beyond the star (none: nothing to frame here).
        /// </summary>
        private int FeelFleetPoints()
        {
            _feelFitPoints.Clear();
            int extra = 0;
            const float star = 1.15f;   // WorldView.Polish StarRadius
            _feelFitPoints.Add(new Vector3(star, 0f, 0f));
            _feelFitPoints.Add(new Vector3(-star, 0f, 0f));
            _feelFitPoints.Add(new Vector3(0f, 0f, star));
            _feelFitPoints.Add(new Vector3(0f, 0f, -star));
            if (_station != null)
            {
                for (int k = 0; k < 8; k++)
                {
                    float a = k * Mathf.PI * 0.25f;
                    _feelFitPoints.Add(new Vector3(Mathf.Cos(a) * StationOrbit, 0.25f, Mathf.Sin(a) * StationOrbit));
                }
                extra += 8;
            }
            var game = _app.Game;
            foreach (var route in game.State.Routes)
            {
                for (int end = 0; end < 2; end++)
                {
                    int loc = end == 0 ? route.FromLoc : route.ToLoc;
                    if (loc == 0) continue;
                    var colony = game.FindColony(loc);
                    var view = colony != null ? FindView(colony.BodyId) : null;
                    if (view == null) continue;
                    Vector3 c = view.Root.position;
                    float r = ViewRadius(view.Layout) * 1.3f;
                    _feelFitPoints.Add(c + new Vector3(r, 0f, 0f));
                    _feelFitPoints.Add(c - new Vector3(r, 0f, 0f));
                    _feelFitPoints.Add(c + new Vector3(0f, r, 0f));
                    _feelFitPoints.Add(c + new Vector3(0f, 0f, r));
                    _feelFitPoints.Add(c - new Vector3(0f, 0f, r));
                    extra += 5;
                }
            }
            return extra;
        }

        // ------------------------------------------------------------------ smoke helpers

        /// <summary>
        /// Test hook for the scripted run: milliseconds from now until the next station visit of a
        /// hauler's route (a delivery for a route to the station), or -1 if it has none.
        /// </summary>
        public long FeelMsToNextDock(int shipId)
        {
            var route = _app.Game.FindRouteByShip(shipId);
            if (route == null || (route.ToLoc != 0 && route.FromLoc != 0)) return -1;
            int trip = _app.Game.TravelSeconds(route.FromLoc, route.ToLoc);
            if (trip <= 0) return -1;
            long tripMs = trip * 1000L;
            long elapsed = System.Math.Max(0L, _app.NowMs - route.StartedMs);
            long offset = route.ToLoc == 0 ? tripMs / 2 : 0;
            long since = ((elapsed - offset) % tripMs + tripMs) % tripMs;
            long until = tripMs - since;
            return until == 0 ? tripMs : until;
        }

        /// <summary>Share of the screen height the star's disc spans in the system view (0 when it is behind the camera). Used by the scripted smoke run.</summary>
        public float FeelStarScreenShare()
        {
            var cam = _app.Cam;
            if (cam == null || _app.GalaxyOpen) return 0f;
            Vector3 toStar = -cam.transform.position;
            float dist = toStar.magnitude;
            if (dist <= 1.15f) return 1f;   // inside it
            if (Vector3.Dot(toStar, cam.transform.forward) <= 0f)
            {
                // Behind the camera: only its limb can reach into view, and not at this distance.
                return 0f;
            }
            // Angular radius against the vertical field of view.
            float angular = Mathf.Asin(Mathf.Clamp01(1.15f / dist)) * Mathf.Rad2Deg;
            return Mathf.Clamp01(2f * angular / Mathf.Max(1f, cam.fieldOfView));
        }
    }
}
