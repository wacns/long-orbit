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
    ///
    /// v0.31.0 (the last section below): the station at tiers 4 and 5, facility tiers 4-6 on a
    /// full colony, the system view's budgets at era 4, the planets' tap targets at the widest
    /// camera, the new sounds, and the growth captures (minutes 1, 10, 30 and 60). Every one of them
    /// forces the look it needs and puts back the look of the era the game has shown (ResetArtView).
    /// They never touch the HUD's era ceremony (Hud.HoldEraCeremony).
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
            // v0.31.0 (below): on the late game first, then the throwaway games (the late game is put back after).
            shots.Add(CheckEraSceneBudget);
            shots.Add(CheckEraSounds);
            shots.Add(ShootFacilityTiers);
            shots.Add(CheckGrowthPieces);
            shots.Add(ShootGrowth);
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
            // v0.31.0: station tiers 4 and 5 and facility tiers 4-6 too.
            for (int tier = 1; tier <= MeshFactory.StationTierMax; tier++)
            {
                int n = MeshTriangles(MeshFactory.Station(tier));
                if (n > station) { station = n; stationWorst = "tier " + tier; }
                yield return null;
            }
            foreach (FacilityType type in Enum.GetValues(typeof(FacilityType)))
                for (int tier = 1; tier <= MeshFactory.FacilityTierMax; tier++)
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

        /// <summary>
        /// Back to the home system's usual camera: the Map tab, nothing selected, the station and the
        /// facilities at their own tiers and (v0.31.0) the look of the era the game has shown.
        /// </summary>
        private IEnumerator ResetArtView()
        {
            if (_app.FocusedBody >= 0) _app.BackToSystem();
            if (_app.ViewSystem != 0) _app.SwitchSystem(0);
            _app.World.ShowStationTier(0);
            _app.World.ShowFacilityTier(0);
            _app.World.ApplyEraNow(Mathf.Max(1, G.State.EraShown), false);
            _app.SetTab(Tab.Map);
            _app.ClearSelection();
            _app.World.OnFocusChanged();
            yield return Frames(3);
        }

        /// <summary>
        /// The system view's budgets (the home system on its usual camera, every colony's sites at
        /// far detail), then the station at tiers 1 and 3, lit three-quarters on by the star, and
        /// the station view's budgets at tier 3. v0.31.0: and at tiers 4 and 5 (the Citadel and
        /// Beacon eras, drawn at their era's scale), each from further back by the era's station
        /// scale so tier 5's mast is not cropped, with the station view's budgets at each.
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
            foreach (int tier in new[] { 1, 3, 4, 5 })
            {
                // The era whose scale the tier is drawn at: tiers 1-3 at era 1 (the pinned look), 4 the Citadel's, 5 the Beacon's.
                int era = tier >= 5 ? 4 : tier >= 4 ? 3 : 1;
                _app.World.ApplyEraNow(era, false);
                _app.World.ShowStationTier(tier);
                float distance = StationShotDistance * WorldView.EraStationScale(era);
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
                    _app.Rig.Distance = distance;
                    _app.Rig.Pitch = StationShotPitch;
                    _app.Rig.Yaw = Mathf.Atan2(-at.x, -at.z) * Mathf.Rad2Deg + offset;
                    _app.Rig.Lift = StationShotLift;
                    yield return null;
                }
                if (tier == 3) yield return CheckSceneBudget("station view");
                if (tier >= 4)
                {
                    Check(_app.World.StationTierDrawn == tier, "the station is drawn at tier " + tier + " for its shot (" + _app.World.StationTierDrawn + ")");
                    yield return CheckSceneBudget("station view, tier " + tier);
                }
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

        // ------------------------------------------------------------------ v0.31.0: eras, tiers and growth

        private static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;

        /// <summary>
        /// The system view at era 4 (the widest home framing, camera x1.40, station tier 5, the
        /// traffic lanes) with every building at tier 6: its SetPass calls and triangles, the planets'
        /// tap targets there, and the Beacon ring on the galaxy map. With the era look off (the seam
        /// fallback) the same budgets are measured on the one look.
        /// </summary>
        private IEnumerator CheckEraSceneBudget()
        {
            yield return ResetArtView();
            bool look = WorldView.EraLookSupported;
            float scale = WorldView.EraCameraScale(look ? 4 : 1);
            _app.World.ApplyEraNow(4, false);
            _app.World.ShowFacilityTier(MeshFactory.FacilityTierMax);
            _app.World.OnFocusChanged();
            _app.Rig.Snap();
            yield return Frames(3);
            Check(Mathf.Abs(_app.Rig.Distance - WorldView.HomeDistance * scale) < 0.01f && Mathf.Abs(_app.Rig.MaxDistance - WorldView.HomeMaxDistance * scale) < 0.01f,
                  "the era 4 home framing is 37 x " + scale.ToString("0.00", Inv) + " (" + _app.Rig.Distance.ToString("0.00", Inv) + ")");
            if (look)
            {
                Vector2 lanes = _app.World.EraLaneAlphas;
                Check(_app.World.StationTierDrawn == 5 && Mathf.Abs(_app.World.StationScaleDrawn - WorldView.StationBaseScale * WorldView.EraStationScale(4)) < 0.001f,
                      "at era 4 the station is drawn at tier 5 and scale 0.42 x 1.30 (tier " + _app.World.StationTierDrawn + ", scale "
                      + _app.World.StationScaleDrawn.ToString("0.000", Inv) + ")");
                Check(Mathf.Abs(lanes.x - 0.18f) < 0.001f && Mathf.Abs(lanes.y - 0.22f) < 0.001f,
                      "at era 4 both traffic lanes are drawn (alpha " + lanes.x.ToString("0.00", Inv) + " and " + lanes.y.ToString("0.00", Inv) + ")");
            }
            yield return CheckSceneBudget("system view, era 4");
            yield return PlanetTapTargetsStayAtLeast44Points();
            yield return HiShot("system_era4");

            // The Beacon ring on the home star (galaxy map), drawn from era 4 only.
            _app.OpenGalaxy();
            yield return Frames(4);
            Check(_app.World.GalaxyHomeRingShown == look, "the galaxy map " + (look ? "rings" : "does not ring") + " the home star at era 4 (era look "
                  + (look ? "on" : "off") + ")");
            _app.World.ApplyEraNow(1, false);
            yield return Frames(2);
            Check(!_app.World.GalaxyHomeRingShown, "the galaxy map has no home ring at era 1");
            _app.CloseGalaxy();
            yield return Frames(2);
            yield return ResetArtView();
        }

        /// <summary>
        /// PlanetTapTargetsStayAtLeast44Points (v0.31.0): in the system view as it stands (called at the
        /// widest era framing), every world on screen has a tap target at least 44 points across
        /// (points as on a 375-point-wide portrait phone), and a tap 22 points from its centre, on the
        /// side away from its nearest neighbour, picks it through the ScreenDistance hit test.
        /// </summary>
        private IEnumerator PlanetTapTargetsStayAtLeast44Points()
        {
            var cam = _app.Cam;
            float perPixel = WorldView.TapPointsPerPixel();
            var ids = new List<int>();
            var centres = new List<Vector2>();
            foreach (var b in G.GetSystem(0).Layout.Bodies)
            {
                Vector3 sp = cam.WorldToScreenPoint(_app.World.BodyPosition(b.Id));
                if (sp.z <= 0f || sp.x < 0f || sp.x > Screen.width || sp.y < 0f || sp.y > Screen.height) continue;
                ids.Add(b.Id);
                centres.Add(new Vector2(sp.x, sp.y));
            }
            int small = 0, picked = 0;
            float smallest = float.MaxValue;
            string missed = "";
            for (int i = 0; i < ids.Count; i++)
            {
                float points = 2f * _app.World.BodyTapReachPixels(ids[i]) * perPixel;
                smallest = Mathf.Min(smallest, points);
                if (points < WorldView.TapMinPoints) small++;
                // The direction (of eight) furthest from every other world's centre.
                Vector2 bestDir = Vector2.right;
                float bestRoom = -1f;
                for (int k = 0; k < 8; k++)
                {
                    float a = Mathf.PI * 0.25f * k;
                    var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    float room = float.MaxValue;
                    for (int j = 0; j < ids.Count; j++)
                        if (j != i) room = Mathf.Min(room, Vector2.Distance(centres[i] + dir * 20f, centres[j]));
                    if (room > bestRoom) { bestRoom = room; bestDir = dir; }
                }
                Vector2 tap = centres[i] + bestDir * (WorldView.TapMinPoints * 0.5f / perPixel - 1f);
                if (_app.World.BodyAtScreen(tap) == ids[i]) picked++;
                else missed += (missed.Length > 0 ? ", " : "") + G.BodyName(ids[i]);
            }
            Check(ids.Count > 0 && small == 0, "every world in the widest system view has a tap target of at least 44 points (" + ids.Count + " worlds, smallest "
                  + (ids.Count > 0 ? smallest.ToString("0", Inv) : "-") + " points)");
            Check(ids.Count > 0 && picked == ids.Count, "a tap 22 points from a world's centre picks it in the widest system view (" + picked + " of " + ids.Count
                  + (missed.Length > 0 ? "; missed " + missed : "") + ")");
            yield break;
        }

        /// <summary>The v0.31.0 sounds exist: the ladder bells (one clip per docking step), the era swell and the era pad loop.</summary>
        private IEnumerator CheckEraSounds()
        {
            var ladder = SoundBank.Get(Sfx.Ladder);
            var era = SoundBank.Get(Sfx.Era);
            var pad = SoundBank.EraPad;
            Check(ladder != null && ladder.samples > 0 && era != null && era.samples > 0 && pad != null && pad.samples > 0,
                  "the ladder bells, the era swell and the era pad were synthesised (" + (ladder != null) + ", " + (era != null) + ", " + (pad != null) + ")");
            if (ladder != null && era != null && pad != null)
                Check(Mathf.Abs(ladder.length - 0.35f) < 0.01f && Mathf.Abs(era.length - 2.4f) < 0.01f && Mathf.Abs(pad.length - SoundSynth.EraPadSeconds) < 0.01f,
                      "the ladder bells last 0.35 s, the era swell 2.4 s and the era pad loop 24 s (" + ladder.length.ToString("0.00", Inv) + ", "
                      + era.length.ToString("0.00", Inv) + ", " + pad.length.ToString("0.00", Inv) + ")");
            var low = SoundBank.LadderStep(0);
            var high = SoundBank.LadderStep(SoundBank.DockSteps - 1);
            Check(low != null && high != null && low != high, "the ladder bells follow the docking chime's step (a clip per step)");
            Check(string.IsNullOrEmpty(SoundBank.MissingClips()), "no sound clip is missing after the build (" + SoundBank.MissingClips() + ")");
            // Only the HUD sets the era (AudioDirector.SetEra); here the pad's level is only read.
            Check(AudioDirector.Era > 1 || AudioDirector.EraPadTarget == 0f, "the era pad is silent in the Outpost era (era " + AudioDirector.Era + ", target "
                  + AudioDirector.EraPadTarget.ToString("0.000", Inv) + ")");
            yield break;
        }

        // ------------------------------------------------------------------ throwaway games

        /// <summary>
        /// A fixed-seed game whose state <paramref name="setup"/> writes directly (test grants: worlds
        /// surveyed, colonies and buildings placed, ships and routes given), then wrapped again with
        /// Game.FromState so its plan is rebuilt. Settled up to now; never advanced (time is the
        /// app's, and the late game is put back afterwards).
        /// </summary>
        private Game ThrowawayGame(long seed, Action<Game> setup)
        {
            var config = GameConfig.CreateDefault();
            var fresh = Game.NewGame(config, seed, _app.NowMs);
            setup(fresh);
            var state = fresh.State;
            state.LaunchPending = false;
            state.AutopilotAtMs = 0;
            state.LastSettledMs = _app.NowMs;
            // No story card or introduction over the shot.
            for (int id = Story.Arrival; id <= Story.Away; id++) fresh.MarkStory(id);
            return Game.FromState(config, state);
        }

        /// <summary>Test grant: the world surveyed, its traits read as a survey reads them.</summary>
        private static void RevealBody(Game g, int bodyId)
        {
            var body = g.FindBody(bodyId);
            if (body == null || body.Surveyed) return;
            var traits = g.GetSystem(WorldGenerator.SystemOf(bodyId)).Traits[WorldGenerator.SlotOf(bodyId) - 1];
            body.Surveyed = true;
            body.GenVersion = g.Config.GenVersion;
            body.Type = traits.Type;
            body.Colonizable = traits.Colonizable;
            body.OreRichness = traits.OreRichness;
            body.Solar = traits.Solar;
            body.RefineBonus = traits.RefineBonus;
            body.LabBonus = traits.LabBonus;
            body.PowerUpkeep = traits.PowerUpkeep;
            body.Slots = traits.Slots;
        }

        /// <summary>Test grant: a star system open, as a jump opens it.</summary>
        private static void OpenSystem(Game g, int index)
        {
            if (g.IsSystemUnlocked(index)) return;
            var sys = new SystemState { Index = index, GenVersion = g.Config.GenVersion };
            foreach (var b in g.GetSystem(index).Layout.Bodies) sys.Bodies.Add(new BodyState { Id = b.Id });
            g.State.Systems.Add(sys);
        }

        /// <summary>Test grant: a colony on a world with its buildings (types and levels by slot) and its stock.</summary>
        private static Colony PlaceColony(Game g, int bodyId, int tier, FacilityType[] types, int[] levels, long ore, long alloy)
        {
            OpenSystem(g, WorldGenerator.SystemOf(bodyId));
            RevealBody(g, bodyId);
            var colony = new Colony { Id = g.State.NextId++, BodyId = bodyId, Tier = tier };
            colony.Inv.Ore = ore;
            colony.Inv.Alloy = alloy;
            for (int s = 0; s < types.Length; s++) colony.Facilities.Add(new Facility { Slot = s, Type = types[s], Level = levels[s] });
            g.State.Colonies.Add(colony);
            return colony;
        }

        /// <summary>Puts the late game back after a throwaway one, with no welcome-back summary over the next shots.</summary>
        private IEnumerator PutBackGame(Game original)
        {
            _app.World.HideLabelsForShot = false;
            if (G != original) _app.AdoptForCheck(original);
            _app.OfflineReport = null;
            yield return Frames(2);
        }

        // ------------------------------------------------------------------ facility tiers 4-6

        /// <summary>
        /// Facility tiers 4-6 (v0.31.0) on a full colony of five buildings (a throwaway game: the home
        /// world with the most building sites, its colony at the top tier, five buildings), in the
        /// colony close-up by day: at each tier no two models stand over each other, and the tier 6
        /// look is shot (38h_facility_tier6) with the colony view's budgets.
        /// </summary>
        private IEnumerator ShootFacilityTiers()
        {
            yield return ResetArtView();
            var original = G;
            int body = -1, sites = 0;
            var game = ThrowawayGame(2026, g =>
            {
                foreach (var layout in g.GetSystem(0).Layout.Bodies)
                {
                    var traits = g.GetSystem(0).Traits[WorldGenerator.SlotOf(layout.Id) - 1];
                    if (!traits.Colonizable || traits.Type == BodyType.GasGiant) continue;
                    if (traits.Slots > sites) { sites = traits.Slots; body = layout.Id; }
                }
                if (body < 0) return;
                var types = new[] { FacilityType.Generator, FacilityType.Extractor, FacilityType.Refinery, FacilityType.Laboratory, FacilityType.Depot };
                int built = Mathf.Min(5, sites);
                var used = new FacilityType[built];
                var levels = new int[built];
                for (int s = 0; s < built; s++) { used[s] = types[s]; levels[s] = 10; }
                PlaceColony(g, body, g.Config.MaxTier, used, levels, 0, 0);
            });
            if (game == null || body < 0)
            {
                Check(false, "a throwaway game with a full surface colony for the facility tier shot");
                yield break;
            }
            try
            {
                _app.AdoptForCheck(game);
                _app.OfflineReport = null;
                _app.SetTab(Tab.Map);
                yield return Frames(3);
                var colony = G.FindColonyOnBody(body);
                Check(colony != null && colony.Facilities.Count == Mathf.Min(5, sites) && G.UnlockedSlots(colony) >= colony.Facilities.Count,
                      "the facility tier shot has a full colony of " + Mathf.Min(5, sites) + " buildings on " + G.BodyName(body) + " (" + sites + " sites)");
                _app.FocusBody(body);
                yield return new WaitForSecondsRealtime(1.3f);
                // Daylight on the colony by the throwaway game's clock (its CreatedMs), never the app's.
                long created = G.State.CreatedMs;
                for (int step = 0; step < 60 && _app.World.SunAtColony(body) < 0.55f; step++)
                {
                    created -= 5000;
                    G.State.CreatedMs = created;
                    yield return null;
                }
                foreach (int tier in new[] { 4, 5, 6 })
                {
                    _app.World.ShowFacilityTier(tier);
                    yield return Frames(3);
                    string detail;
                    bool clear = _app.World.SiteFootprintsClear(body, out detail);
                    Check(clear, "facility tier " + tier + ": no two buildings of the full colony overlap (" + detail + ")");
                }
                yield return new WaitForSecondsRealtime(0.5f);
                if (colony != null) CheckSitesFramed(body, colony);
                yield return CheckSceneBudget("colony close-up, facility tier 6");
                yield return Shot("38h_facility_tier6");
                yield return HiShot("facility_tier6");
            }
            finally
            {
                _app.World.ShowFacilityTier(0);
            }
            yield return PutBackGame(original);
            yield return ResetArtView();
        }

        // ------------------------------------------------------------------ growth (Audit 9)

        /// <summary>
        /// One colony of the opening player's state (OpeningTrace's player, PacingSim.RunOpening, seed
        /// 2026, engaged): its world, colony tier, buildings by slot and levels, and stock.
        /// </summary>
        private sealed class GrowthColony
        {
            public int Body, Tier;
            public FacilityType[] Types;
            public int[] Levels;
            public long Ore, Alloy;
        }

        /// <summary>One hauler: its level and the colony (index in the state's list) it carries from to the station, with which cargo.</summary>
        private struct GrowthHauler
        {
            public int Level, From;
            public Res Cargo;
            public GrowthHauler(int level, int from, Res cargo) { Level = level; From = from; Cargo = cargo; }
        }

        private sealed class GrowthState
        {
            public int Minute, StationLevel, Contract, Scouts;
            public bool StationUpgrading;
            public long StationAlloy;
            public GrowthColony[] Colonies;
            public GrowthHauler[] Haulers;
        }

        private const FacilityType Gen = FacilityType.Generator, Ext = FacilityType.Extractor, Ref = FacilityType.Refinery, Lab = FacilityType.Laboratory;

        /// <summary>
        /// The opening player's empire at minutes 1, 10, 30 and 60, read once from a dotnet run of
        /// the OpeningTrace player (the test project's PacingSim.RunOpening, seed 2026, engaged, the
        /// rules of the v0.31.0 interface commit) and written here, since the Unity client cannot use
        /// the test project. Stock in internal units. Buildings still being upgraded are drawn at the
        /// level they have; the station upgrading at minute 30 keeps its scaffold. Worlds 50 and 52
        /// are in the next star system: their haulers fly to the edge of the home view, as in the game.
        /// </summary>
        private static readonly GrowthState[] GrowthStates =
        {
            new GrowthState
            {
                Minute = 1, StationLevel = 1, Contract = 3, Scouts = 1, StationAlloy = 0,
                Colonies = new[]
                {
                    new GrowthColony { Body = 1, Tier = 1, Types = new[] { Gen, Ext, Ref }, Levels = new[] { 1, 2, 1 }, Ore = 643, Alloy = 9_451_000 },
                },
                Haulers = new[] { new GrowthHauler(2, 0, Res.Ore) },
            },
            new GrowthState
            {
                Minute = 10, StationLevel = 1, Contract = 8, Scouts = 1, StationAlloy = 100_000_000,
                Colonies = new[]
                {
                    new GrowthColony { Body = 1, Tier = 2, Types = new[] { Gen, Ext, Ref, Ref }, Levels = new[] { 5, 5, 1, 1 }, Ore = 375_091, Alloy = 680_000 },
                    new GrowthColony { Body = 3, Tier = 2, Types = new[] { Gen, Lab, Lab, Lab }, Levels = new[] { 5, 2, 2, 1 }, Ore = 0, Alloy = 0 },
                },
                Haulers = new[] { new GrowthHauler(4, 0, Res.Ore), new GrowthHauler(2, 0, Res.Alloy) },
            },
            new GrowthState
            {
                Minute = 30, StationLevel = 4, StationUpgrading = true, Contract = 14, Scouts = 2, StationAlloy = 240_001_032,
                Colonies = new[]
                {
                    new GrowthColony { Body = 1, Tier = 2, Types = new[] { Gen, Ext, Ref, Ref }, Levels = new[] { 5, 5, 5, 4 }, Ore = 2_014_584, Alloy = 2_103_000 },
                    new GrowthColony { Body = 3, Tier = 2, Types = new[] { Gen, Lab, Lab, Lab }, Levels = new[] { 5, 2, 2, 1 }, Ore = 0, Alloy = 0 },
                    new GrowthColony { Body = 2, Tier = 2, Types = new[] { Gen, Ext, Ref, Ref }, Levels = new[] { 5, 5, 4, 3 }, Ore = 337_807, Alloy = 1_237_500 },
                    new GrowthColony { Body = 50, Tier = 2, Types = new[] { Gen, Ext, Ref, Ref }, Levels = new[] { 4, 5, 3, 4 }, Ore = 410_413, Alloy = 1_237_500 },
                    new GrowthColony { Body = 52, Tier = 2, Types = new[] { Gen, Ext, Ref, Ref }, Levels = new[] { 5, 1, 3, 3 }, Ore = 37_791, Alloy = 26_122_468 },
                },
                Haulers = new[] { new GrowthHauler(4, 2, Res.Alloy), new GrowthHauler(2, 0, Res.Alloy), new GrowthHauler(4, 3, Res.Alloy), new GrowthHauler(5, 4, Res.Alloy) },
            },
            new GrowthState
            {
                Minute = 60, StationLevel = 6, Contract = 33, Scouts = 3, StationAlloy = 713_818_500,
                Colonies = new[]
                {
                    new GrowthColony { Body = 1, Tier = 2, Types = new[] { Gen, Ext, Ref, Ref }, Levels = new[] { 5, 6, 7, 7 }, Ore = 1_636_275, Alloy = 2_994_500 },
                    new GrowthColony { Body = 3, Tier = 2, Types = new[] { Gen, Lab, Lab, Lab }, Levels = new[] { 5, 7, 7, 6 }, Ore = 0, Alloy = 0 },
                    new GrowthColony { Body = 2, Tier = 2, Types = new[] { Gen, Ext, Ref, Ref }, Levels = new[] { 5, 7, 5, 5 }, Ore = 0, Alloy = 1_761_500 },
                    new GrowthColony { Body = 50, Tier = 2, Types = new[] { Gen, Ext, Ref, Ref }, Levels = new[] { 5, 7, 5, 5 }, Ore = 0, Alloy = 2_465_500 },
                    new GrowthColony { Body = 52, Tier = 2, Types = new[] { Gen, Ext, Ref, Ref }, Levels = new[] { 7, 7, 5, 5 }, Ore = 474_488, Alloy = 3_233_000 },
                },
                Haulers = new[]
                {
                    new GrowthHauler(4, 2, Res.Alloy), new GrowthHauler(2, 0, Res.Alloy), new GrowthHauler(4, 3, Res.Alloy),
                    new GrowthHauler(8, 4, Res.Alloy), new GrowthHauler(8, 4, Res.Ore),
                },
            },
        };

        private static readonly string[] GrowthShots = { "38j_growth_m01", "38k_growth_m10", "38l_growth_m30", "38m_growth_m60" };

        /// <summary>The smallest mean absolute pixel difference between consecutive growth captures in the station-and-pads crop.</summary>
        public const float GrowthMinDifference = 0.03f;

        /// <summary>The throwaway game of a growth state (seed 2026, the trace's universe).</summary>
        private Game GrowthGame(GrowthState gs)
        {
            return ThrowawayGame(2026, g =>
            {
                var st = g.State;
                st.StationLevel = gs.StationLevel;
                st.StationUpgradeEndMs = gs.StationUpgrading ? _app.NowMs + 3_600_000 : 0;
                st.Station.Alloy = gs.StationAlloy;
                st.ContractIndex = gs.Contract;
                // The era the player has seen by then (the Harbour era at station 6, minute 60).
                st.EraShown = Game.StationEra(g.Config, gs.StationLevel);
                var colonies = new List<Colony>();
                foreach (var c in gs.Colonies) colonies.Add(PlaceColony(g, c.Body, c.Tier, c.Types, c.Levels, c.Ore, c.Alloy));
                for (int k = 1; k < gs.Scouts; k++) st.Ships.Add(new Ship { Id = st.NextId++, Role = ShipRole.Scout });
                bool first = true;
                foreach (var h in gs.Haulers)
                {
                    Ship ship = null;
                    if (first) foreach (var s in st.Ships) if (ship == null && s.Role == ShipRole.Hauler) ship = s;   // the starting hauler
                    if (ship == null) { ship = new Ship { Id = st.NextId++, Role = ShipRole.Hauler }; st.Ships.Add(ship); }
                    first = false;
                    ship.Level = h.Level;
                    st.Routes.Add(new Route { Id = st.NextId++, ShipId = ship.Id, FromLoc = colonies[h.From].Id, ToLoc = 0, Resource = h.Cargo, StartedMs = _app.NowMs });
                }
            });
        }

        /// <summary>
        /// Holds a throwaway game's scene still: the system clock at <paramref name="systemMs"/> (its
        /// CreatedMs) and each route a fixed share into its trip, so captures differ only by what the
        /// state draws. The throwaway game only; the app's clock is never moved.
        /// </summary>
        private void PinGrowthClock(long systemMs)
        {
            long now = _app.NowMs;
            G.State.CreatedMs = now - systemMs;
            for (int i = 0; i < G.State.Routes.Count; i++) G.State.Routes[i].StartedMs = now - 7_000L * (i + 1);
        }

        /// <summary>The fixed overview camera of the growth captures: the era 1 home framing, snapped.</summary>
        private void FrameGrowthCamera()
        {
            var rig = _app.Rig;
            rig.Target = Vector3.zero;
            rig.FrameYaw = 0f;
            rig.Distance = WorldView.HomeDistance;
            rig.Pitch = 46f;
            rig.Yaw = 20f;
            rig.Lift = 0.06f;
            rig.Snap();
        }

        /// <summary>
        /// Growth captures (v0.31.0, Audit 9): the opening player's empire at minutes 1, 10, 30 and 60
        /// (GrowthStates, one throwaway game each), each in the system overview from the same camera
        /// at the same system time, labels hidden. Between consecutive captures the mean absolute
        /// pixel difference inside the station-and-pads crop (the station with its cargo pad and the
        /// pads of every home colony facing the camera, inside the band the HUD leaves free) must be
        /// at least 3%; each capture keeps to the SetPass and triangle budgets. Shots 38j-38m. The late
        /// game is put back afterwards.
        /// </summary>
        private IEnumerator ShootGrowth()
        {
            yield return ResetArtView();
            var original = G;
            var captures = new Color32[GrowthStates.Length][];
            var masks = new bool[GrowthStates.Length][];
            long systemMs = 0;
            // v0.31.0 review: the shader's own motion (drill cabs turning, vents breathing, _Time.y x
            // _LO_MotionScale) is not on the game clock, so it is frozen for the captures: only what the
            // empire has built may differ between them. Put back in the finally block.
            Shader.SetGlobalFloat(ArtCatalog.MotionScaleId, 0f);
            try
            {
                // The system time: the one (of 60, every 30 s) at which the minute 60 empire shows the
                // most colony pads to the camera inside the free band, with the station there too.
                _app.AdoptForCheck(GrowthGame(GrowthStates[GrowthStates.Length - 1]));
                _app.OfflineReport = null;
                _app.World.HideLabelsForShot = true;
                _app.SetTab(Tab.Map);
                _app.ClearSelection();
                _app.World.OnFocusChanged();
                FrameGrowthCamera();
                yield return Frames(2);
                int bestScore = -1;
                for (long t = 30_000; t <= 1_800_000; t += 30_000)
                {
                    PinGrowthClock(t);
                    yield return null;
                    FrameGrowthCamera();
                    int score = GrowthPadsShown();
                    if (score > bestScore) { bestScore = score; systemMs = t; }
                }

                for (int i = 0; i < GrowthStates.Length; i++)
                {
                    var gs = GrowthStates[i];
                    _app.AdoptForCheck(GrowthGame(gs));
                    _app.OfflineReport = null;
                    _app.SetTab(Tab.Map);
                    _app.ClearSelection();
                    _app.World.OnFocusChanged();
                    for (int f = 0; f < 10; f++)
                    {
                        PinGrowthClock(systemMs);
                        FrameGrowthCamera();
                        yield return null;
                    }
                    PinGrowthClock(systemMs);
                    yield return new WaitForEndOfFrame();
                    var frame = ScreenCapture.CaptureScreenshotAsTexture();
                    if (frame != null)
                    {
                        captures[i] = frame.GetPixels32();
                        masks[i] = GrowthCrop(frame.width, frame.height);
                        Destroy(frame);
                    }
                    Check(!_app.Hud.OverlayOpen, "growth minute " + gs.Minute + ": nothing covers the system view");
                    yield return Shot(GrowthShots[i]);
                    yield return CheckSceneBudget("system view, growth minute " + gs.Minute);
                }
            }
            finally
            {
                _app.World.HideLabelsForShot = false;
                Shader.SetGlobalFloat(ArtCatalog.MotionScaleId, Settings.ReducedMotion ? 0f : 1f);
            }
            yield return PutBackGame(original);

            for (int i = 1; i < GrowthStates.Length; i++)
            {
                string pair = "minute " + GrowthStates[i - 1].Minute + " to " + GrowthStates[i].Minute;
                if (captures[i - 1] == null || captures[i] == null || masks[i] == null)
                {
                    Check(false, "growth " + pair + ": both captures were taken");
                    continue;
                }
                int pixels;
                double difference = MeanAbsoluteDifference(captures[i - 1], captures[i], masks[i], out pixels);
                Check(pixels > 0 && difference >= GrowthMinDifference, "the empire looks bigger from " + pair + ": mean pixel difference "
                      + (difference * 100.0).ToString("0.0", Inv) + "% (at least " + (GrowthMinDifference * 100f).ToString("0", Inv) + "%) over "
                      + pixels + " pixels of the station-and-pads crop (system time " + (systemMs / 1000) + " s)");
            }
            yield return ResetArtView();
        }

        /// <summary>The station (in the band) counts 2, and each home colony whose centre pad faces the camera inside the band counts 1.</summary>
        private int GrowthPadsShown()
        {
            var cam = _app.Cam;
            Vector2 band = _app.Hud.FreeBandPixels();
            int score = InBand(cam, _app.World.StationWorld(), band) ? 2 : 0;
            foreach (var c in G.State.Colonies)
            {
                if (WorldGenerator.SystemOf(c.BodyId) != 0) continue;
                Vector3 pad = _app.World.SitePosition(c.BodyId, 0), centre = _app.World.BodyPosition(c.BodyId);
                if (Vector3.Dot((pad - centre).normalized, (cam.transform.position - pad).normalized) > 0.25f && InBand(cam, pad, band)) score++;
            }
            return score;
        }

        private static bool InBand(Camera cam, Vector3 world, Vector2 band)
        {
            Vector3 p = cam.WorldToScreenPoint(world);
            float fromTop = Screen.height - p.y;
            return p.z > 0f && p.x >= 0f && p.x <= Screen.width && fromTop >= band.x && fromTop <= band.y;
        }

        /// <summary>
        /// The station-and-pads crop of the frame now, on a capture of <paramref name="width"/> x
        /// <paramref name="height"/>: a square round the station (its cargo pad and the ships that
        /// hold by it, 1.4 world units) and one round each home colony's ring of pads facing the
        /// camera (0.6 of its world's radius from its centre pad), cut to the HUD's free band.
        /// </summary>
        private bool[] GrowthCrop(int width, int height)
        {
            var cam = _app.Cam;
            var mask = new bool[width * height];
            float sx = width / (float)Screen.width, sy = height / (float)Screen.height;
            Vector2 band = _app.Hud.FreeBandPixels();
            int yLow = Mathf.Clamp(Mathf.RoundToInt((Screen.height - band.y) * sy), 0, height);
            int yHigh = Mathf.Clamp(Mathf.RoundToInt((Screen.height - band.x) * sy), 0, height);
            if (_app.World.StationWorld() != Vector3.zero) AddCropSquare(mask, width, height, cam, _app.World.StationWorld(), 1.4f, sx, sy, yLow, yHigh);
            foreach (var c in G.State.Colonies)
            {
                if (WorldGenerator.SystemOf(c.BodyId) != 0) continue;
                Vector3 pad = _app.World.SitePosition(c.BodyId, 0), centre = _app.World.BodyPosition(c.BodyId);
                if (Vector3.Dot((pad - centre).normalized, (cam.transform.position - pad).normalized) <= 0f) continue;
                AddCropSquare(mask, width, height, cam, pad, _app.World.BodyRadius(c.BodyId) * 0.6f, sx, sy, yLow, yHigh);
            }
            return mask;
        }

        private static void AddCropSquare(bool[] mask, int width, int height, Camera cam, Vector3 world, float radius, float sx, float sy, int yLow, int yHigh)
        {
            Vector3 c = cam.WorldToScreenPoint(world);
            if (c.z <= 0f) return;
            Vector3 e = cam.WorldToScreenPoint(world + cam.transform.right * radius);
            float half = Vector2.Distance(new Vector2(c.x, c.y), new Vector2(e.x, e.y));
            int x0 = Mathf.Clamp(Mathf.FloorToInt((c.x - half) * sx), 0, width), x1 = Mathf.Clamp(Mathf.CeilToInt((c.x + half) * sx), 0, width);
            int y0 = Mathf.Clamp(Mathf.FloorToInt((c.y - half) * sy), yLow, yHigh), y1 = Mathf.Clamp(Mathf.CeilToInt((c.y + half) * sy), yLow, yHigh);
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++) mask[y * width + x] = true;
        }

        /// <summary>Mean absolute difference (0 to 1, over red, green and blue) of two captures inside a mask; <paramref name="pixels"/> the mask's size.</summary>
        private static double MeanAbsoluteDifference(Color32[] a, Color32[] b, bool[] mask, out int pixels)
        {
            pixels = 0;
            if (a.Length != b.Length || a.Length != mask.Length) return 0;
            long sum = 0;
            for (int i = 0; i < a.Length; i++)
            {
                if (!mask[i]) continue;
                pixels++;
                sum += Math.Abs(a[i].r - b[i].r) + Math.Abs(a[i].g - b[i].g) + Math.Abs(a[i].b - b[i].b);
            }
            return pixels > 0 ? sum / (3.0 * 255.0 * pixels) : 0;
        }
    

        /// <summary>
        /// The growth pieces one by one (v0.31.0, Audit 9), on a throwaway game: the crate buckets
        /// drawn at the station and on a colony follow their stock, the busiest lane is the widest,
        /// 34 haulers draw 30 and send the rest as a convoy (one bucket wider, with its blip), and the
        /// Extractor and Refinery meshes carry the motion codes the Toon shader animates.
        /// </summary>
        private IEnumerator CheckGrowthPieces()
        {
            yield return ResetArtView();
            var original = G;
            int colonyBody = 1;
            var game = ThrowawayGame(2026, g =>
            {
                var st = g.State;
                st.ContractIndex = 33;
                st.Station.Alloy = g.StationCap(Res.Alloy, 1) * 45 / 100;   // 45%: 5 crates
                var a = PlaceColony(g, colonyBody, 2, new[] { Gen, Ext, Ref, Ref }, new[] { 5, 7, 7, 7 }, 0, 0);
                var b = PlaceColony(g, 2, 2, new[] { Gen, Ext, Ref, Ref }, new[] { 5, 5, 5, 5 }, 0, 0);
                // 34 haulers: 30 on the first world's alloy lane (top level), 4 on the second world's ore lane.
                Ship first = null;
                foreach (var s in st.Ships) if (first == null && s.Role == ShipRole.Hauler) first = s;
                for (int k = 0; k < 34; k++)
                {
                    var ship = k == 0 ? first : new Ship { Id = st.NextId++, Role = ShipRole.Hauler };
                    if (k > 0) st.Ships.Add(ship);
                    ship.Level = k < 30 ? 8 : 1;
                    st.Routes.Add(new Route { Id = st.NextId++, ShipId = ship.Id, FromLoc = k < 30 ? a.Id : b.Id, ToLoc = 0, Resource = k < 30 ? Res.Alloy : Res.Ore, StartedMs = _app.NowMs });
                }
            });
            if (game == null)
            {
                Check(false, "a throwaway game for the growth pieces");
                yield break;
            }
            _app.AdoptForCheck(game);
            _app.OfflineReport = null;
            _app.SetTab(Tab.Map);
            _app.ClearSelection();
            _app.World.OnFocusChanged();
            yield return Frames(4);
            // A colony's stock comes after the plan exists (its caps), at 85% of its ore: 9 crates.
            var colony = G.FindColonyOnBody(colonyBody);
            if (colony != null) colony.Inv.Ore = G.LocCap(colony.Id, Res.Ore) * 85 / 100;
            yield return Frames(3);
            var inv = G.LocInventory(0);
            int stationWant = WorldView.CrateBucket(inv.Ore, G.LocCap(0, Res.Ore), inv.Alloy, G.LocCap(0, Res.Alloy));
            Check(stationWant == 5 && _app.World.StationCrateBucket == stationWant, "the station's cargo pad holds 5 crates at 45% alloy (drawn "
                  + _app.World.StationCrateBucket + ")");
            int colonyBucket = _app.World.ColonyCrateBucket(colonyBody);
            Check(colony != null && colonyBucket == 9, "a colony 85% full of ore stacks 9 crates (drawn " + colonyBucket + ")");
            Check(WorldView.CrateBucket(0, 100, 0, 100) == 0 && WorldView.CrateBucket(1, 1000, 0, 100) == 1 && WorldView.CrateBucket(1000, 1000, 0, 100) == 10,
                  "crate buckets: empty storage draws none, a first crate for any stock, ten when full");

            int convoy = _app.World.ShipsInConvoy;
            Check(convoy == 34 - WorldView.ShipsDrawnMax, "with 34 haulers in the system, " + WorldView.ShipsDrawnMax + " are drawn and the rest travel as a convoy ("
                  + convoy + " in convoy)");
            int busy = -1, quiet = -1;
            foreach (var r in G.State.Routes)
            {
                if (r.Resource == Res.Alloy && busy < 0) busy = _app.World.LaneBucketOf(r.ShipId);
                if (r.Resource == Res.Ore && quiet < 0) quiet = _app.World.LaneBucketOf(r.ShipId);
            }
            // The quiet lane's own bucket is 1 (a few level-1 haulers against thirty at level 8); its convoy takes it to 2.
            Check(busy == WorldView.LaneBuckets && quiet == 2, "the busiest lane is the widest (bucket " + busy + " of " + WorldView.LaneBuckets
                  + ") and the convoy's quiet lane one bucket up from the narrowest (bucket " + quiet + ")");
            Check(Mathf.Approximately(WorldView.LaneWidthScale(1), 0.6f) && Mathf.Approximately(WorldView.LaneWidthScale(WorldView.LaneBuckets), 2.0f),
                  "lane widths run from 0.6x to 2.0x");
            yield return HiShot("growth_convoy");

            var uv = new List<Vector4>();
            int spin = 0, breathe = 0, still = 0;
            MeshFactory.Facility(FacilityType.Extractor, 3).GetUVs(0, uv);
            foreach (var v in uv) { if (v.w > 0.5f && v.w < 1.5f) spin++; else if (v.w > 1.5f) breathe++; }
            MeshFactory.Facility(FacilityType.Refinery, 3).GetUVs(0, uv);
            int refineryVents = 0;
            foreach (var v in uv) if (v.w > 1.5f) refineryVents++;
            MeshFactory.Facility(FacilityType.Generator, 3).GetUVs(0, uv);
            foreach (var v in uv) if (v.w > 0.5f) still++;
            Check(spin > 0 && breathe > 0 && refineryVents > 0 && still == 0, "the Extractor's top drive turns and its grille breathes, the Refinery's vents breathe, the Generator is still ("
                  + spin + ", " + breathe + ", " + refineryVents + " and " + still + " moving vertices)");

            yield return PutBackGame(original);
            yield return ResetArtView();
        }
    }
}
