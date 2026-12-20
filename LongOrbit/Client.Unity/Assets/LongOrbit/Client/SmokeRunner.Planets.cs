using System;
using System.Collections;
using System.Collections.Generic;
using LongOrbit.Core;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace LongOrbit.Client
{
    /// <summary>
    /// v0.27.0 art, the planet look: six high-resolution shots (a rocky colony close-up, an ocean
    /// world across its terminator, a gas giant, a world half terraformed, the system view and a
    /// volcanic world) and the planet checks:
    ///  - with the bake shader in the build, the first colony entry gets its hero cube within 12
    ///    frames of the pick (PlanetBaker.LastHeroBakeFrames, and as seen from here: from the
    ///    frame the globe is the hero to the frame it shows the hero cube), and the globe is picked
    ///    within 1.2 s of entering (the camera's ease); without it the worlds keep _Baked 0;
    ///  - the worst frame of that entry is 100 ms or less;
    ///  - the art texture memory (detail arrays plus planet cubes) peaks at 64 MB or less here and at
    ///    40 MB or less as a mobile estimate (the arrays counted at 512 ASTC 5x5 with mips), and the
    ///    planets' own share stays within its line of the plan's budget: 2 hero cubes and 12
    ///    system-view cubes at this quality's sizes plus the detail arrays (2 MB, 0.5 MB at Low);
    ///  - with the bake shader every world of the system view is baked.
    /// Each shot leaves the Map tab, nothing selected and the usual camera of the home system.
    /// The same checks pass with -noart (only the detail layers are off).
    /// </summary>
    public sealed partial class SmokeRunner
    {
        private const long ArtWindowsBudgetBytes = 64L << 20, ArtMobileBudgetBytes = 40L << 20;
        private const float PlanetEntryWorstSeconds = 0.1f;
        private const int HeroBakeFrameLimit = 12;
        private const float HeroPickSeconds = 1.2f;
        private const int PlanetBudgetWorlds = 12;

        private long _planetPeakBytes, _planetPeakMobileBytes, _planetPeakCubeBytes;

        partial void AddPlanetShots(List<Func<IEnumerator>> shots)
        {
            shots.Add(PlanetShotColonyRocky);
            shots.Add(PlanetShotOceanTerminator);
            shots.Add(PlanetShotGasGiant);
            shots.Add(PlanetShotTerraformedMid);
            shots.Add(PlanetShotSystemView);
            shots.Add(PlanetShotVolcanic);
        }

        // ------------------------------------------------------------------ the shots

        /// <summary>A rocky colony close-up, its first entry measured: the hero bake and the worst frame.</summary>
        private IEnumerator PlanetShotColonyRocky()
        {
            string note = "";
            int body = PickWorld(BodyType.Rocky, true, true);
            if (body < 0) { body = PickWorld(BodyType.Rocky, true, false); note = "; no untouched rocky colony, so a terraformed one"; }
            if (body < 0) { body = BodyOfType(BodyType.Rocky); note = "; no rocky colony, so the home rocky world"; }
            yield return PlanetShowSystemOf(body);

            // A fresh hero bake, not one cached from the colony visits earlier in the run.
            PlanetBaker.ForgetHeroes();
            var globe = _app.World.BodyRenderer(body);
            _app.FocusBody(body);
            float worst = 0f, entered = Time.realtimeSinceStartup, pickSeconds = -1f;
            int frames = 0, readyFrame = -1, pickFrame = -1;
            for (float until = Time.realtimeSinceStartup + 2f; Time.realtimeSinceStartup < until; )
            {
                yield return null;
                frames++;
                worst = Mathf.Max(worst, Time.unscaledDeltaTime);
                if (pickFrame < 0 && globe != null && PlanetBaker.Hero == globe)
                {
                    pickFrame = frames;
                    pickSeconds = Time.realtimeSinceStartup - entered;
                }
                if (readyFrame < 0 && globe != null && PlanetBaker.HeroReady && PlanetBaker.Hero == globe) readyFrame = frames;
            }
            string where = G.BodyName(body);
            if (PlanetBaker.Available)
            {
                int bake = PlanetBaker.LastHeroBakeFrames;
                Check(readyFrame >= 0 && bake >= 0 && bake <= HeroBakeFrameLimit,
                      "the colony close-up of " + where + " shows its hero cube (" + PlanetBaker.HeroSize + " a face) within " + HeroBakeFrameLimit
                      + " frames of the pick (" + bake + " frames from the pick, ready " + readyFrame + " frames after entering" + note + ")");
                Check(pickFrame >= 0 && readyFrame >= pickFrame && readyFrame - pickFrame <= HeroBakeFrameLimit,
                      "seen from the scripted run, " + where + " shows its hero cube within " + HeroBakeFrameLimit + " frames of becoming the hero (picked "
                      + pickFrame + ", ready " + readyFrame + " frames after entering)");
                Check(pickSeconds >= 0f && pickSeconds <= HeroPickSeconds,
                      where + " is picked as the hero " + pickSeconds.ToString("0.00") + " s after entering its colony close-up (at most "
                      + HeroPickSeconds.ToString("0.0") + " s: the camera's ease)");
            }
            else
            {
                Check(PlanetBakedValue(body) == 0f,
                      "the planet bake shader is not in this build, so " + where + " keeps the procedural look (_Baked " + PlanetBakedValue(body) + note + ")");
            }
            Check(worst <= PlanetEntryWorstSeconds,
                  "the worst frame entering the colony close-up of " + where + " is " + Mathf.RoundToInt(worst * 1000f) + " ms (at most "
                  + Mathf.RoundToInt(PlanetEntryWorstSeconds * 1000f) + ", " + frames + " frames)");
            SampleArtBytes();
            yield return HiShot("colony_rocky");
            yield return PlanetLeaveShot();
        }

        /// <summary>An ocean world with the terminator across the middle of its disc: day, dusk and night side.</summary>
        private IEnumerator PlanetShotOceanTerminator()
        {
            int body = PickWorld(BodyType.Ocean, false, false);
            if (body < 0)
            {
                body = AnySurveyedWorld();
                Check(true, "no ocean world is surveyed in this seed's open systems: the terminator shot shows " + G.BodyName(body) + " instead");
            }
            yield return PlanetShowSystemOf(body);
            var state = G.FindBody(body);
            if (G.FindColonyOnBody(body) != null && !Game.IsOrbital(state))
            {
                // The colony close-up, turned so the sun is side on (the colony sheet stays as it is).
                _app.FocusBody(body);
                for (float until = Time.realtimeSinceStartup + 1.6f; Time.realtimeSinceStartup < until; )
                {
                    _app.Rig.Yaw = SunSideYaw(_app.World.BodyPosition(body), 90f) - _app.Rig.FrameYaw;
                    _app.Rig.Pitch = 8f;
                    yield return null;
                }
            }
            else
            {
                yield return PlanetFrameWorld(body, 3.4f, 90f, 10f, 1.6f);
            }
            SampleArtBytes();
            yield return HiShot("colony_ocean_terminator");
            yield return PlanetLeaveShot();
        }

        /// <summary>A gas giant framed close, three-quarters lit: bands, festoons and storms.</summary>
        private IEnumerator PlanetShotGasGiant()
        {
            int body = PickWorld(BodyType.GasGiant, false, false);
            if (body < 0)
            {
                body = AnySurveyedWorld();
                Check(true, "no gas giant is surveyed in this seed's open systems: the gas giant shot shows " + G.BodyName(body) + " instead");
            }
            yield return PlanetShowSystemOf(body);
            yield return PlanetFrameWorld(body, 3.2f, 55f, 14f, 1.6f);
            SampleArtBytes();
            yield return HiShot("gas_giant");
            yield return PlanetLeaveShot();
        }

        /// <summary>
        /// A colony world half terraformed (two of its four stages, test grants as in
        /// RunTerraforming): new seas or a thaw, before the life. Falls back to the fully terraformed
        /// world when no untouched colony can start.
        /// </summary>
        private IEnumerator PlanetShotTerraformedMid()
        {
            const int stagesWanted = 2;
            Colony colony = null;
            foreach (var type in new[] { BodyType.Desert, BodyType.Frozen, BodyType.Volcanic, BodyType.Rocky, BodyType.Ocean })
            {
                if (colony != null) break;
                int candidate = PickWorld(type, true, true);
                if (candidate >= 0 && Game.CanBeTerraformed(G.FindBody(candidate))) colony = G.FindColonyOnBody(candidate);
            }

            int body = -1;
            string why = null;
            if (colony == null) why = "no untouched colony world can be terraformed";
            else if (G.ActiveTerraform() != null) why = "another world is being terraformed";
            else
            {
                body = colony.BodyId;
                var bodyState = G.FindBody(body);
                while (colony.Tier < G.TerraformTierNeeded(bodyState))
                {
                    G.State.Credits += G.Config.TierCostCredits[colony.Tier + 1] * Units.Credits;
                    G.State.Station.Alloy += G.Config.TierCostAlloy[colony.Tier + 1] * Units.Alloy;
                    if (G.UpgradeTier(colony.Id, _app.NowMs) != Err.Ok) break;
                }
                for (int guard = 0; guard < stagesWanted && G.TerraformStagesDone(body) < stagesWanted; guard++)
                {
                    // Test grant: this stage's price.
                    int stage = G.TerraformStagesDone(body) + 1;
                    G.State.Credits += G.TerraformStageCredits(stage) * Units.Credits;
                    G.State.Station.Alloy = Math.Max(G.State.Station.Alloy, G.TerraformStageAlloy(stage) * Units.Alloy);
                    G.State.ResearchData += G.TerraformStageData(stage) * Units.Data;
                    var err = G.StartTerraform(colony.Id, _app.NowMs);
                    var active = G.ActiveTerraform();
                    if (err != Err.Ok || active == null) { why = "stage " + stage + " did not start (" + err + ")"; break; }
                    Advance(active.EndMs - _app.NowMs + 2000);
                }
                _app.StructureVersion++;
                if (why == null && G.TerraformStagesDone(body) != stagesWanted) why = "the stages did not finish";
            }

            if (why == null)
            {
                Check(true, G.BodyName(body) + " is terraformed " + G.TerraformStagesDone(body) + " of " + TerraformCatalog.StageCount + " stages for the half-terraformed shot");
            }
            else
            {
                int home = BodyOfType(BodyType.Rocky);
                Check(true, "half-terraformed shot: " + why + ", so it shows " + G.BodyName(home) + " (" + G.TerraformStagesDone(home) + " of "
                            + TerraformCatalog.StageCount + " stages)");
                body = home;
            }

            yield return PlanetShowSystemOf(body);
            _app.FocusBody(body);
            yield return new WaitForSecondsRealtime(1.5f);   // the camera eases in and the look blends
            SampleArtBytes();
            yield return HiShot("terraformed_mid");
            yield return PlanetLeaveShot();
        }

        /// <summary>The home system at the usual camera: every world on its small cube.</summary>
        private IEnumerator PlanetShotSystemView()
        {
            yield return PlanetLeaveShot();   // home system, Map tab, nothing selected, usual camera
            yield return new WaitForSecondsRealtime(0.6f);
            int total;
            int baked = _app.World.CountBakedWorlds(out total);
            if (PlanetBaker.Available)
                Check(total > 0 && baked == total, "every world of the system view shows its baked surface (" + baked + " of " + total + ", "
                      + PlanetBaker.SmallSize + " a face)");
            else
                Check(_app.World.CountBakedMaterials() == 0, "without the planet bake shader no world of the system view is baked ("
                      + _app.World.CountBakedMaterials() + " of " + total + " with _Baked)");
            SampleArtBytes();
            yield return HiShot("system_view");
        }

        /// <summary>A volcanic world framed close and mostly lit: lava seams and ash. Then the memory check over all six shots.</summary>
        private IEnumerator PlanetShotVolcanic()
        {
            int body = PickWorld(BodyType.Volcanic, false, false);
            if (body < 0)
            {
                body = AnySurveyedWorld();
                Check(true, "no volcanic world is surveyed in this seed's open systems: the volcanic shot shows " + G.BodyName(body) + " instead");
            }
            yield return PlanetShowSystemOf(body);
            yield return PlanetFrameWorld(body, 3.0f, 40f, 12f, 1.6f);
            SampleArtBytes();
            yield return HiShot("volcanic");
            yield return PlanetLeaveShot();

            long arrays = ArtCatalog.TextureBytes(), mobileArrays = MobileArrayBytes();
            Check(_planetPeakBytes <= ArtWindowsBudgetBytes,
                  "art texture memory peaked at " + Mb(_planetPeakBytes) + " MB over the planet shots (at most " + Mb(ArtWindowsBudgetBytes)
                  + "; detail arrays " + Mb(arrays) + ", planet cubes at most " + Mb(_planetPeakCubeBytes) + ")");
            Check(_planetPeakMobileBytes <= ArtMobileBudgetBytes,
                  "art texture memory as a mobile estimate peaked at " + Mb(_planetPeakMobileBytes) + " MB (at most " + Mb(ArtMobileBudgetBytes)
                  + "; detail arrays at " + (Settings.Quality == GraphicsQuality.Low ? 256 : 512) + " ASTC 5x5 " + Mb(mobileArrays) + ")");
            // The planets' own line of the plan's budget (the 40 MB above is the whole app's art).
            long cubeBudget = PlanetBaker.HeroCacheSize * PlanetBaker.CubeBytes(PlanetBaker.HeroSize)
                            + PlanetBudgetWorlds * PlanetBaker.CubeBytes(PlanetBaker.SmallSize);
            long arrayBudget = Settings.Quality == GraphicsQuality.Low ? 512L << 10 : 2L << 20;
            Check(_planetPeakCubeBytes <= cubeBudget,
                  "planet cube memory peaked at " + Mb(_planetPeakCubeBytes) + " MB (at most " + Mb(cubeBudget) + ": " + PlanetBaker.HeroCacheSize
                  + " hero cubes of " + PlanetBaker.HeroSize + " and " + PlanetBudgetWorlds + " of " + PlanetBaker.SmallSize + ")");
            Check(_planetPeakMobileBytes <= cubeBudget + arrayBudget,
                  "the planets' share of the mobile art memory (cubes plus detail arrays) peaked at " + Mb(_planetPeakMobileBytes) + " MB (at most "
                  + Mb(cubeBudget + arrayBudget) + ")");
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>
        /// A surveyed world of <paramref name="type"/> in an open system, or -1: one with a surface
        /// colony if <paramref name="colony"/>, one never terraformed if <paramref name="untouched"/>.
        /// Colonies, then the shown system, then the home system come first.
        /// </summary>
        private int PickWorld(BodyType type, bool colony, bool untouched)
        {
            int best = -1, bestScore = -1;
            foreach (var sys in G.State.Systems)
                foreach (var b in sys.Bodies)
                {
                    if (!b.Surveyed || b.Type != type) continue;
                    bool hasColony = G.FindColonyOnBody(b.Id) != null && !Game.IsOrbital(b);
                    if (colony && !hasColony) continue;
                    if (untouched && G.TerraformStagesDone(b.Id) > 0) continue;
                    int score = (hasColony ? 4 : 0) + (sys.Index == _app.ViewSystem ? 2 : 0) + (sys.Index == 0 ? 1 : 0);
                    if (score > bestScore) { best = b.Id; bestScore = score; }
                }
            return best;
        }

        /// <summary>Any surveyed world with a surface in the home system (else the home rocky world): the stand-in for a type this seed lacks.</summary>
        private int AnySurveyedWorld()
        {
            foreach (var sys in G.State.Systems)
            {
                if (sys.Index != 0) continue;
                foreach (var b in sys.Bodies) if (b.Surveyed && b.Type != BodyType.GasGiant) return b.Id;
            }
            return BodyOfType(BodyType.Rocky);
        }

        /// <summary>Shows the system of <paramref name="bodyId"/> on the Map tab with nothing selected (rebuilding it if another one was shown).</summary>
        private IEnumerator PlanetShowSystemOf(int bodyId)
        {
            int system = WorldGenerator.SystemOf(bodyId);
            _app.SetTab(Tab.Map);
            if (_app.FocusedBody >= 0) _app.BackToSystem();
            if (_app.ViewSystem != system)
            {
                _app.SwitchSystem(system);
                yield return new WaitForSecondsRealtime(1.0f);
            }
            _app.ClearSelection();
            yield return Frames(2);
        }

        /// <summary>Back to how every art shot leaves the view: the home system, Map tab, nothing selected, the usual camera.</summary>
        private IEnumerator PlanetLeaveShot()
        {
            if (_app.FocusedBody >= 0) _app.BackToSystem();
            if (_app.ViewSystem != 0) _app.SwitchSystem(0);
            _app.SetTab(Tab.Map);
            _app.ClearSelection();
            _app.World.OnFocusChanged();   // the usual system camera
            yield return new WaitForSecondsRealtime(0.8f);
        }

        /// <summary>
        /// Frames a world in the system view (no selection, so no sheet) at <paramref name="radii"/>
        /// of its radius, seen <paramref name="sunAngle"/> degrees round from the sun (0 full face lit,
        /// 90 the terminator down the middle), from <paramref name="pitch"/> degrees above its orbit.
        /// </summary>
        private IEnumerator PlanetFrameWorld(int bodyId, float radii, float sunAngle, float pitch, float seconds)
        {
            for (float until = Time.realtimeSinceStartup + seconds; Time.realtimeSinceStartup < until; )
            {
                Vector3 at = _app.World.BodyPosition(bodyId);
                _app.Rig.Target = new Vector3(at.x, 0f, at.z);
                _app.Rig.Distance = _app.World.BodyRadius(bodyId) * radii;   // closer than the zoom limit: a direct value is not clamped
                _app.Rig.Lift = 0f;
                _app.Rig.Pitch = pitch;
                _app.Rig.Yaw = SunSideYaw(at, sunAngle);
                yield return null;
            }
        }

        /// <summary>The camera yaw (CameraRig convention) that looks at a world at <paramref name="at"/> from <paramref name="sunAngle"/> degrees round from the star at the origin.</summary>
        private static float SunSideYaw(Vector3 at, float sunAngle)
        {
            Vector3 toSun = new Vector3(-at.x, 0f, -at.z);
            if (toSun.sqrMagnitude < 1e-4f) toSun = Vector3.forward;
            toSun.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, toSun);
            float a = sunAngle * Mathf.Deg2Rad;
            Vector3 toCamera = toSun * Mathf.Cos(a) + side * Mathf.Sin(a);
            return Mathf.Atan2(-toCamera.x, -toCamera.z) * Mathf.Rad2Deg;
        }

        private float PlanetBakedValue(int bodyId)
        {
            var m = _app.World.BodyMaterial(bodyId);
            return m != null && m.HasProperty("_Baked") ? m.GetFloat("_Baked") : 0f;
        }

        /// <summary>Keeps the peak art texture memory over the planet shots, here and as a mobile estimate.</summary>
        private void SampleArtBytes()
        {
            long cubes = PlanetBaker.TextureBytes();
            _planetPeakCubeBytes = Math.Max(_planetPeakCubeBytes, cubes);
            _planetPeakBytes = Math.Max(_planetPeakBytes, ArtCatalog.TextureBytes() + cubes);
            _planetPeakMobileBytes = Math.Max(_planetPeakMobileBytes, MobileArrayBytes() + cubes);
        }

        /// <summary>
        /// The detail arrays as a phone holds them: 512 ASTC 5x5 with every mip (256 at Low), each
        /// layer of both arrays. On a phone, the real figure. 0 while the layers are not loaded.
        /// </summary>
        private static long MobileArrayBytes()
        {
            if (!ArtCatalog.Ready) return 0;
            if (Application.isMobilePlatform) return ArtCatalog.TextureBytes();
            long layer = 0;
            for (int size = Settings.Quality == GraphicsQuality.Low ? 256 : 512; size >= 1; size >>= 1)
                layer += GraphicsFormatUtility.ComputeMipmapSize(size, size, GraphicsFormat.RGBA_ASTC5X5_UNorm);
            return layer * (ArtCatalog.TerrainLayers + ArtCatalog.HullLayers);
        }

        private static string Mb(long bytes) { return (bytes / 1048576.0).ToString("0.0"); }
    }
}
