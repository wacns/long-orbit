using System;
using System.Collections;
using System.Collections.Generic;
using LongOrbit.Core;
using Unity.Profiling;
using UnityEngine;

namespace LongOrbit.Client
{
    /// <summary>
    /// v0.27.0 hardware art: the high-resolution shots of the station (tiers 1 and 3), a ship close
    /// up, a colony by day and by night, orbital platforms and a building going up, plus the
    /// hardware budgets: triangles per mesh, triangles and SetPass calls in the system, colony and
    /// station views. Every shot leaves the Map tab, nothing selected and the usual system camera.
    /// Test grants (credits for a construction) are fine: the run is in memory.
    /// </summary>
    public sealed partial class SmokeRunner
    {
        private const int StationTriangleBudget = 6000, FacilityTriangleBudget = 1500, ShipTriangleBudget = 1200;
        private const long SceneTriangleBudget = 60000, SetPassBudget = 40;

        partial void AddHardwareShots(List<Func<IEnumerator>> shots)
        {
            shots.Add(CheckHardwareMeshes);
            shots.Add(ShootStationTiers);
            shots.Add(ShootShipCloseup);
            shots.Add(ShootColonyDayAndNight);
            shots.Add(ShootOrbitalPlatforms);
            shots.Add(ShootConstruction);
        }

        // ------------------------------------------------------------------ budgets

        /// <summary>
        /// Every station, facility and ship mesh is within its triangle budget. One mesh per frame:
        /// each new mesh bakes its occlusion, so building them all at once would be one long frame
        /// in the run's worst-frame figure.
        /// </summary>
        private IEnumerator CheckHardwareMeshes()
        {
            int station = 0, facility = 0, ship = 0;
            string stationWorst = "", facilityWorst = "", shipWorst = "";
            for (int tier = 1; tier <= 3; tier++)
            {
                int n = MeshTriangles(MeshFactory.Station(tier));
                if (n > station) { station = n; stationWorst = "tier " + tier; }
                yield return null;
            }
            foreach (FacilityType type in Enum.GetValues(typeof(FacilityType)))
                for (int tier = 1; tier <= 3; tier++)
                {
                    int n = MeshTriangles(MeshFactory.Facility(type, tier));
                    if (n > facility) { facility = n; facilityWorst = type + " tier " + tier; }
                    yield return null;
                }
            foreach (ShipRole role in Enum.GetValues(typeof(ShipRole)))
            {
                int n = MeshTriangles(MeshFactory.Ship(role));
                if (n > ship) { ship = n; shipWorst = role.ToString(); }
                yield return null;
            }
            Check(station > 0 && station <= StationTriangleBudget, "every station look is within " + StationTriangleBudget + " triangles (largest " + station + ", " + stationWorst + ")");
            Check(facility > 0 && facility <= FacilityTriangleBudget, "every building is within " + FacilityTriangleBudget + " triangles (largest " + facility + ", " + facilityWorst + ")");
            Check(ship > 0 && ship <= ShipTriangleBudget, "every ship is within " + ShipTriangleBudget + " triangles (largest " + ship + ", " + shipWorst + ")");
            yield break;
        }

        private static int MeshTriangles(Mesh mesh)
        {
            if (mesh == null) return 0;
            long indices = 0;
            for (int i = 0; i < mesh.subMeshCount; i++) indices += mesh.GetIndexCount(i);
            return (int)(indices / 3);
        }

        /// <summary>
        /// Triangles and SetPass calls drawn in the current view, from the render counters. Where a
        /// counter is not available in this build the check says so ("unmeasured"); triangles then
        /// fall back to the meshes of every visible renderer.
        /// </summary>
        private IEnumerator CheckSceneBudget(string where)
        {
            var triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            var setPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            try
            {
                yield return Frames(4);
                long tris = triangles.Valid ? triangles.LastValue : 0;
                if (tris > 0)
                    Check(tris <= SceneTriangleBudget, "the " + where + " draws at most " + SceneTriangleBudget + " triangles (" + tris + ")");
                else
                {
                    long counted = VisibleTriangles();
                    Check(counted <= SceneTriangleBudget, "the " + where + " draws at most " + SceneTriangleBudget + " triangles (render counter unmeasured; "
                          + counted + " counted from the visible meshes)");
                }
                long passes = setPass.Valid ? setPass.LastValue : 0;
                if (passes > 0) Check(passes <= SetPassBudget, "the " + where + " needs at most " + SetPassBudget + " SetPass calls (" + passes + ")");
                else Check(true, "SetPass calls in the " + where + " unmeasured: the render counter is not available in this build");
            }
            finally
            {
                triangles.Dispose();
                setPass.Dispose();
            }
        }

        /// <summary>Triangles of every mesh renderer some camera sees this frame.</summary>
        private static long VisibleTriangles()
        {
            long total = 0;
            foreach (var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (r == null || !r.enabled || !r.isVisible || !r.gameObject.activeInHierarchy) continue;
                var filter = r.GetComponent<MeshFilter>();
                if (filter != null) total += MeshTriangles(filter.sharedMesh);
            }
            return total;
        }

        // ------------------------------------------------------------------ shots

        /// <summary>Back to the home system's usual camera: the Map tab, nothing selected.</summary>
        private IEnumerator ResetArtView()
        {
            if (_app.FocusedBody >= 0) _app.BackToSystem();
            if (_app.ViewSystem != 0) _app.SwitchSystem(0);
            _app.World.ShowStationTier(0);
            _app.SetTab(Tab.Map);
            _app.ClearSelection();
            _app.World.OnFocusChanged();
            yield return Frames(3);
        }

        /// <summary>
        /// The system view's budgets (the home system on its usual camera, every colony's sites at
        /// far detail), then the station at tiers 1 and 3, lit three-quarters on by the star, and
        /// the station view's budgets at tier 3.
        /// </summary>
        private IEnumerator ShootStationTiers()
        {
            yield return ResetArtView();
            yield return CheckSceneBudget("system view");
            if (_app.World.StationWorld() == Vector3.zero)
            {
                Check(false, "the station is drawn in the home system for its art shots");
                yield break;
            }
            // The landmarks round the star are photographed in their own shots; here they would only
            // crowd the station's foreground, whichever side the camera takes.
            _app.World.HideLandmarksForShot = true;
            yield return null;
            foreach (int tier in new[] { 1, 3 })
            {
                _app.World.ShowStationTier(tier);
                yield return null;
                // The side of the station the camera stands on: the star 55 degrees to one side
                // behind the camera if that view is clear, else the first clear one of a few more
                // (the landmarks round the star must not fill the foreground; the station's orbit
                // brings it past them).
                int blocked;
                float offset = StationShotOffset(out blocked);
                Check(blocked == 0, "the station art shot (tier " + tier + ") has no landmark in its foreground (camera "
                      + Mathf.RoundToInt(180f - Mathf.Abs(offset)) + " degrees from the star, " + blocked + " landmark vertices in front)");
                for (float until = Time.realtimeSinceStartup + 1.4f; Time.realtimeSinceStartup < until; )
                {
                    Vector3 at = _app.World.StationWorld();
                    // Closer than the system view's zoom limit: Zoom() clamps, a direct value does not.
                    _app.Rig.Target = at;
                    _app.Rig.Distance = StationShotDistance;
                    _app.Rig.Pitch = StationShotPitch;
                    _app.Rig.Yaw = Mathf.Atan2(-at.x, -at.z) * Mathf.Rad2Deg + offset;
                    _app.Rig.Lift = StationShotLift;
                    yield return null;
                }
                if (tier == 3) yield return CheckSceneBudget("station view");
                yield return HiShot("station_t" + tier);
            }
            _app.World.HideLandmarksForShot = false;
            yield return ResetArtView();
        }

        private const float StationShotDistance = 3.2f, StationShotPitch = 24f, StationShotLift = 0.12f;
        /// <summary>
        /// Camera yaws for the station shots, relative to the station-to-star bearing: 125 puts the
        /// star 55 degrees to one side behind the camera (a three-quarter key light); the rest, both
        /// sides, light it more from the side.
        /// </summary>
        private static readonly float[] StationShotOffsets = { 125f, -125f, 110f, -110f, 140f, -140f, 98f, -98f };

        /// <summary>The first station shot yaw offset with no landmark vertex in front of the station, or the one with the fewest.</summary>
        private float StationShotOffset(out int blocked)
        {
            Vector3 at = _app.World.StationWorld();
            var cam = _app.Cam;
            float tanHalf = Mathf.Tan((cam != null ? cam.fieldOfView : 50f) * 0.5f * Mathf.Deg2Rad);
            float aspect = cam != null && cam.aspect > 0.01f ? cam.aspect : 0.5625f;
            float best = StationShotOffsets[0];
            blocked = int.MaxValue;
            foreach (float offset in StationShotOffsets)
            {
                // The camera as CameraRig.Apply places it (system framing: no frame yaw).
                Quaternion rot = Quaternion.Euler(StationShotPitch, Mathf.Atan2(-at.x, -at.z) * Mathf.Rad2Deg + offset, 0f);
                Vector3 eye = at - rot * Vector3.forward * StationShotDistance - rot * Vector3.up * (StationShotDistance * tanHalf * StationShotLift);
                // In front: nearer than the station's near side (it reaches about 0.5 from its centre).
                int n = _app.World.LandmarkVerticesInFront(eye, rot, StationShotDistance - 0.4f, tanHalf, aspect);
                if (n < blocked) { blocked = n; best = offset; }
                if (n == 0) break;
            }
            return best;
        }

        /// <summary>A hauler on its route (engines firing) seen from behind and to the side.</summary>
        private IEnumerator ShootShipCloseup()
        {
            yield return ResetArtView();
            int pick = -1;
            foreach (var s in G.State.Ships)
                if (pick < 0 && s.Role == ShipRole.Hauler && G.FindRouteByShip(s.Id) != null) pick = s.Id;
            Vector3 at, forward;
            if (pick < 0)
                foreach (var s in G.State.Ships)
                    if (pick < 0 && _app.World.ShipWorld(s.Id, out at, out forward)) pick = s.Id;
            if (pick < 0)
            {
                Check(true, "ship close-up skipped: no ship is shown in the home system");
                yield break;
            }
            bool seen = false;
            for (float until = Time.realtimeSinceStartup + 1.5f; Time.realtimeSinceStartup < until; )
            {
                if (_app.World.ShipWorld(pick, out at, out forward))
                {
                    seen = true;
                    _app.Rig.Target = at;
                    _app.Rig.Distance = 1.5f;
                    _app.Rig.Pitch = 16f;
                    _app.Rig.Yaw = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg + 35f;   // behind the ship, a little to its side
                    _app.Rig.Lift = 0.1f;
                }
                yield return null;
            }
            Check(seen, "ship " + pick + " is drawn for its close-up");
            yield return HiShot("ship_closeup");
            yield return ResetArtView();
        }

        /// <summary>A colony close-up with the sun high, then on the night side; the colony view's budgets.</summary>
        private IEnumerator ShootColonyDayAndNight()
        {
            yield return ResetArtView();
            int body = BodyOfType(BodyType.Rocky);
            var colony = body >= 0 ? G.FindColonyOnBody(body) : null;
            if (colony == null || G.IsOrbitalColony(colony))
            {
                Check(false, "the home rocky world has a colony for the close-up art shots");
                yield break;
            }
            _app.FocusBody(body);
            yield return new WaitForSecondsRealtime(1.3f);
            yield return SpinColony(body, true);
            yield return new WaitForSecondsRealtime(0.5f);
            CheckSitesFramed(body, colony);
            yield return CheckSceneBudget("colony close-up");
            yield return HiShot("colony_day");
            yield return SpinColony(body, false);
            yield return new WaitForSecondsRealtime(0.5f);
            yield return HiShot("colony_night");
            yield return ResetArtView();
        }

        /// <summary>The close-up frames the colony: every ring site is in front of the camera and on screen.</summary>
        private void CheckSitesFramed(int body, Colony colony)
        {
            int ring = Mathf.Min(5, G.ColonySites(colony)), inside = 0;
            for (int s = 0; s < ring; s++)
            {
                Vector3 p = _app.Cam.WorldToScreenPoint(_app.World.SitePosition(body, s));
                if (p.z > 0f && p.x >= 0f && p.x <= Screen.width && p.y >= 0f && p.y <= Screen.height) inside++;
            }
            Check(inside == ring, "the colony close-up shows every ring site on screen (" + inside + " of " + ring + ")");

            // Tune 1: the close-up is fitted to the band the HUD leaves free, so every site (its
            // anchor, just above the pad) sits between the top HUD and the colony sheet.
            Vector2 band = _app.Hud.FreeBandPixels();
            int count = G.ColonySites(colony), inBand = 0;
            float highest = float.MaxValue, lowest = float.MinValue;
            for (int s = 0; s < count; s++)
            {
                Vector3 p = _app.Cam.WorldToScreenPoint(_app.World.SitePosition(body, s));
                float fromTop = Screen.height - p.y;
                highest = Mathf.Min(highest, fromTop);
                lowest = Mathf.Max(lowest, fromTop);
                if (p.z > 0f && p.x >= 0f && p.x <= Screen.width && fromTop >= band.x && fromTop <= band.y) inBand++;
            }
            Check(inBand == count, "the colony close-up keeps every site in the free band (" + inBand + " of " + count + ", sites at "
                  + Mathf.RoundToInt(highest) + "-" + Mathf.RoundToInt(lowest) + " px from the top, band " + Mathf.RoundToInt(band.x) + "-"
                  + Mathf.RoundToInt(band.y) + " of " + Screen.height + ")");
        }

        /// <summary>Lets the world turn (game time, 2 s steps, at most one day) until the colony has the sun high, or is deep in the night.</summary>
        private IEnumerator SpinColony(int body, bool day)
        {
            for (int step = 0; step < 160; step++)
            {
                float sun = _app.World.SunAtColony(body);
                if (day ? sun >= 0.55f : sun <= -0.4f) break;
                Advance(2000);
                yield return null;
            }
        }

        /// <summary>The orbital colony of this run, if it has one, framed as its colony view frames it.</summary>
        private IEnumerator ShootOrbitalPlatforms()
        {
            yield return ResetArtView();
            Colony orbital = null;
            foreach (var c in G.State.Colonies) if (orbital == null && G.IsOrbitalColony(c)) orbital = c;
            if (orbital == null)
            {
                Check(true, "orbital platform art shot skipped: this run has no colony on a gas giant");
                yield break;
            }
            int system = WorldGenerator.SystemOf(orbital.BodyId);
            if (system != _app.ViewSystem) _app.SwitchSystem(system);
            _app.SetTab(Tab.Map);
            yield return Frames(3);
            _app.FocusBody(orbital.BodyId);
            yield return new WaitForSecondsRealtime(1.4f);
            yield return HiShot("orbital_platforms");
            yield return ResetArtView();
        }

        /// <summary>A building going up on a free site of a surface colony, about halfway, in daylight.</summary>
        private IEnumerator ShootConstruction()
        {
            yield return ResetArtView();
            Colony target = null;
            int slot = -1;
            int rocky = BodyOfType(BodyType.Rocky);
            var candidates = new List<Colony>();
            foreach (var c in G.State.Colonies) if (c.BodyId == rocky) candidates.Add(c);
            foreach (var c in G.State.Colonies) if (c.BodyId != rocky) candidates.Add(c);
            foreach (var c in candidates)
            {
                if (target != null || G.IsOrbitalColony(c)) continue;
                for (int s = 0; s < G.UnlockedSlots(c) && slot < 0; s++)
                    if (G.FindFacility(c, s) == null) slot = s;
                if (slot >= 0) target = c;
            }
            if (target == null)
            {
                Check(true, "construction art shot skipped: no surface colony of this run has a free building site");
                yield break;
            }
            int system = WorldGenerator.SystemOf(target.BodyId);
            if (system != _app.ViewSystem) _app.SwitchSystem(system);
            _app.SetTab(Tab.Map);
            yield return Frames(3);
            _app.FocusBody(target.BodyId);
            yield return new WaitForSecondsRealtime(1.0f);
            yield return SpinColony(target.BodyId, true);

            // Test grant: the price of the building (scripted run only, in-memory game).
            G.State.Credits += 1_000_000L * Units.Credits;
            G.State.Station.Alloy = System.Math.Max(G.State.Station.Alloy, 1500 * Units.Alloy);
            bool started = false;
            foreach (var type in new[] { FacilityType.Generator, FacilityType.Extractor, FacilityType.Laboratory, FacilityType.Refinery, FacilityType.Depot })
                if (!started && G.Build(target.Id, slot, type, _app.NowMs) == Err.Ok) started = true;
            Check(started, "a building can be started on free site " + (slot + 1) + " of " + G.BodyName(target.BodyId) + " for the construction shot");
            _app.StructureVersion++;
            var f = G.FindFacility(target, slot);
            if (started && f != null && f.UpgradeEndMs > _app.NowMs) Advance((f.UpgradeEndMs - _app.NowMs) / 2);
            yield return new WaitForSecondsRealtime(0.6f);
            if (started) Check(f != null && f.Level == 0 && f.UpgradeEndMs > _app.NowMs, "the building is still going up for the shot");
            yield return HiShot("construction");
            yield return ResetArtView();
        }
    }
}
