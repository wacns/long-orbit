using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using LongOrbit.Core;
using UnityEngine;

namespace LongOrbit.Client
{
    /// <summary>
    /// v0.27.0 space art in the full run (part of the art section, SmokeRunner.Art):
    ///
    ///  - art_sky_system0 and art_sky_system1: the home system, then another opened system whose
    ///    sky palette differs most. Checks that the sky was baked again for the second system
    ///    (_LO_SkySeed changed and _LO_SkyCubeReady is 1) and that the two frames' sky colours differ.
    ///  - art_sun_closeup: the star from close by.
    ///  - art_galaxy and art_galaxy_zoomed_out: the galaxy map, with a sky of its own.
    ///  - GPU frame times (FrameTimingManager, median and p95) in the system view, a colony close-up,
    ///    the galaxy map and at the station. With a baseline file (Logs/gpu_baseline.json, the same
    ///    format as smoke_space.json) a median above 1.3x the baseline fails; without one, or when
    ///    the platform reports no GPU times, the numbers are only recorded.
    ///  - Mean luminance of the system view against v0.26.0 (hard-coded below): logged against the
    ///    10% aim, and a hard check only beyond 25%, so the exposure can be tuned. The galaxy map's is
    ///    recorded only (its disc and its -0.3 EV change it on purpose).
    ///
    /// The numbers go into the check messages (smoke_result.json) and into smoke_space.json. Every
    /// shot ends on the Map tab of the home system with nothing selected and the usual camera.
    /// </summary>
    public sealed partial class SmokeRunner
    {
        // Mean luma (Rec.709 weights on the 8-bit sRGB values) of the band between the HUD's top cards
        // and its bottom sheet, 22% to 70% down the screen, in v0.26.0's 26b_megaproject_system.png
        // (the home system with its megaproject landmarks, as the art section finds it; 13_system_late,
        // before the landmarks, gives 0.1658) and 12b_galaxy_late.png (the galaxy map late in the run).
        private const float SpaceLumaSystemV026 = 0.1739f, SpaceLumaGalaxyV026 = 0.1302f;
        private const float SpaceBandTop = 0.22f, SpaceBandBottom = 0.70f;
        private const float SpaceLumaAim = 0.10f, SpaceLumaLimit = 0.25f;
        // Two skies count as different when the band's median colour differs by 4/255 in a channel,
        // or its mean by 0.035 (the worlds alone moved the mean by up to 0.024 between v0.26.0 systems).
        private const float SpaceSkyMedianDiff = 4f / 255f, SpaceSkyMeanDiff = 0.035f;
        private const float SpaceGpuLimit = 1.3f;
        private const int SpaceGpuWarmFrames = 20, SpaceGpuFrames = 90;
        private const float SpaceSkyTimeout = 4f;

        private static readonly int SpaceSkyReadyId = Shader.PropertyToID("_LO_SkyCubeReady");
        private static readonly int SpaceSkySeedId = Shader.PropertyToID("_LO_SkySeed");
        private static readonly int SpaceSkyTintId = Shader.PropertyToID("_LO_SkyTint");

        /// <summary>smoke_space.json; also the format of the optional Logs/gpu_baseline.json.</summary>
        [Serializable]
        private sealed class SpaceReport
        {
            public string gpuTiming = "unavailable";
            public float systemMedian = -1f, systemP95 = -1f;
            public float colonyMedian = -1f, colonyP95 = -1f;
            public float galaxyMedian = -1f, galaxyP95 = -1f;
            public float stationMedian = -1f, stationP95 = -1f;
            public bool skyBake;
            public int skyCubeSize;
            public float skySeedSystem0 = -1f, skySeedSystem1 = -1f, skySeedGalaxy = -1f;
            public int skySystem1 = -1;
            public string skyMeanSystem0 = "", skyMeanSystem1 = "", skyTintSystem0 = "", skyTintSystem1 = "";
            public float lumaSystem = -1f, lumaSystemV026 = SpaceLumaSystemV026;
            public float lumaGalaxy = -1f, lumaGalaxyV026 = SpaceLumaGalaxyV026;
        }

        /// <summary>The colour statistics of the screen band between the HUD's cards (sRGB, 0..1).</summary>
        private struct SpaceBand
        {
            public bool Ok;
            public Vector3 Mean, Median;
            public float Luma;
        }

        private SpaceReport _space;
        private SpaceBand _spaceBand;
        private bool _spaceSkyOk;
        private readonly FrameTiming[] _spaceTiming = new FrameTiming[1];
        private readonly List<float> _spaceGpu = new List<float>();

        partial void AddSpaceShots(List<Func<IEnumerator>> shots)
        {
            _space = new SpaceReport();
            shots.Add(SpaceSkyShots);
            shots.Add(SpaceSunShot);
            shots.Add(SpaceGalaxyShots);
            shots.Add(SpaceGpuTimes);
            shots.Add(SpaceWriteReport);
        }

        /// <summary>The Map tab of the home system, nothing selected, the usual camera.</summary>
        private IEnumerator SpaceHome()
        {
            if (_app.GalaxyOpen) _app.CloseGalaxy();
            if (_app.FocusedBody >= 0) _app.BackToSystem();
            if (_app.ViewSystem != 0) _app.SwitchSystem(0);
            _app.SetTab(Tab.Map);
            _app.ClearSelection();
            _app.World.OnFocusChanged();
            yield return Frames(2);
        }

        private static bool SpaceBakeShipped()
        {
            return Resources.Load<Shader>("LongOrbitSkyBake") != null;
        }

        /// <summary>Waits until a sky cube is bound whose seed passes <paramref name="seedOk"/>; sets _spaceSkyOk.</summary>
        private IEnumerator SpaceWaitSky(Func<float, bool> seedOk)
        {
            float until = Time.realtimeSinceStartup + SpaceSkyTimeout;
            while (true)
            {
                if (Shader.GetGlobalFloat(SpaceSkyReadyId) > 0.5f && seedOk(Shader.GetGlobalFloat(SpaceSkySeedId)))
                {
                    _spaceSkyOk = true;
                    yield break;
                }
                if (Time.realtimeSinceStartup > until)
                {
                    _spaceSkyOk = false;
                    yield break;
                }
                yield return null;
            }
        }

        /// <summary>Captures the frame (as MeasureText does) and measures the band between the HUD's cards into _spaceBand.</summary>
        private IEnumerator SpaceMeasureBand()
        {
            yield return new WaitForEndOfFrame();
            _spaceBand = new SpaceBand();
            Texture2D frame = ScreenCapture.CaptureScreenshotAsTexture();
            if (frame == null) yield break;
            int w = frame.width, h = frame.height;
            // Texture rows run from the bottom: 22%..70% from the top is rows 30%..78% from the bottom.
            int y0 = Mathf.Clamp(Mathf.RoundToInt(h * (1f - SpaceBandBottom)), 0, h), y1 = Mathf.Clamp(Mathf.RoundToInt(h * (1f - SpaceBandTop)), 0, h);
            Color32[] pixels = frame.GetPixels32();
            var hr = new int[256];
            var hg = new int[256];
            var hb = new int[256];
            double sr = 0, sg = 0, sb = 0;
            long n = 0;
            for (int y = y0; y < y1; y++)
                for (int x = 0; x < w; x++)
                {
                    Color32 c = pixels[y * w + x];
                    sr += c.r; sg += c.g; sb += c.b;
                    hr[c.r]++; hg[c.g]++; hb[c.b]++;
                    n++;
                }
            Destroy(frame);
            if (n == 0) yield break;
            var mean = new Vector3((float)(sr / n / 255.0), (float)(sg / n / 255.0), (float)(sb / n / 255.0));
            _spaceBand = new SpaceBand
            {
                Ok = true,
                Mean = mean,
                Median = new Vector3(SpaceMedian(hr, n), SpaceMedian(hg, n), SpaceMedian(hb, n)),
                Luma = 0.2126f * mean.x + 0.7152f * mean.y + 0.0722f * mean.z,
            };
        }

        private static float SpaceMedian(int[] histogram, long count)
        {
            long half = (count + 1) / 2, seen = 0;
            for (int v = 0; v < 256; v++)
            {
                seen += histogram[v];
                if (seen >= half) return v / 255f;
            }
            return 1f;
        }

        private static string SpaceRgb(Vector3 c)
        {
            return c.x.ToString("0.000", CultureInfo.InvariantCulture) + " " + c.y.ToString("0.000", CultureInfo.InvariantCulture) + " " + c.z.ToString("0.000", CultureInfo.InvariantCulture);
        }

        private static string SpaceNum(float v, string format = "0.000") { return v.ToString(format, CultureInfo.InvariantCulture); }

        /// <summary>The opened system (not home) whose sky palette differs most from home's, or -1.</summary>
        private int SpaceOtherSystem()
        {
            long universe = G.State.UniverseSeed;
            Vector3 home = WorldView.SpaceSkyHue(universe, 0);
            int best = -1;
            float bestDiff = -1f;
            foreach (var sys in G.State.Systems)
            {
                if (sys.Index == 0 || !G.IsSystemUnlocked(sys.Index)) continue;
                float d = (WorldView.SpaceSkyHue(universe, sys.Index) - home).sqrMagnitude;
                if (d > bestDiff) { bestDiff = d; best = sys.Index; }
            }
            return best;
        }

        // ------------------------------------------------------------------ the shots

        /// <summary>art_sky_system0 and art_sky_system1: a sky per system, baked again on the jump.</summary>
        private IEnumerator SpaceSkyShots()
        {
            yield return SpaceHome();
            bool bake = SpaceBakeShipped();
            _space.skyBake = bake;
            _space.skyCubeSize = Settings.Quality == GraphicsQuality.Low ? 256 : 512;
            long universe = G.State.UniverseSeed;
            float seed0 = WorldView.SpaceSkySeedValue(universe, 0, false);
            if (bake)
            {
                yield return SpaceWaitSky(s => s == seed0);
                Check(_spaceSkyOk, "the home system's sky cube is baked and bound (_LO_SkyCubeReady " + SpaceNum(Shader.GetGlobalFloat(SpaceSkyReadyId), "0")
                      + ", _LO_SkySeed " + SpaceNum(Shader.GetGlobalFloat(SpaceSkySeedId), "0.00000") + ", expected " + SpaceNum(seed0, "0.00000") + ")");
            }
            yield return new WaitForSecondsRealtime(0.6f);
            _space.skySeedSystem0 = seed0;
            _space.skyTintSystem0 = SpaceRgb((Vector3)Shader.GetGlobalVector(SpaceSkyTintId));
            yield return SpaceMeasureBand();
            var home = _spaceBand;
            yield return HiShot("sky_system0");
            if (home.Ok)
            {
                _space.skyMeanSystem0 = SpaceRgb(home.Mean);
                _space.lumaSystem = home.Luma;
                SpaceCheckLuma("the system view", home.Luma, SpaceLumaSystemV026);
            }
            else Check(false, "the system view's frame could be captured for the luminance check");

            int other = SpaceOtherSystem();
            _space.skySystem1 = other;
            if (other < 0)
            {
                Check(false, "another opened system to compare skies with");
                yield return SpaceHome();
                yield break;
            }
            _app.SwitchSystem(other);
            _app.SetTab(Tab.Map);
            _app.ClearSelection();
            float seed1 = WorldView.SpaceSkySeedValue(universe, other, false);
            if (bake)
            {
                yield return SpaceWaitSky(s => s == seed1);
                Check(_spaceSkyOk && seed1 != seed0, "the sky was baked again for system " + other + " (_LO_SkySeed " + SpaceNum(seed0, "0.00000") + " -> "
                      + SpaceNum(Shader.GetGlobalFloat(SpaceSkySeedId), "0.00000") + ", expected " + SpaceNum(seed1, "0.00000")
                      + ", ready " + SpaceNum(Shader.GetGlobalFloat(SpaceSkyReadyId), "0") + ")");
            }
            yield return new WaitForSecondsRealtime(1.0f);
            _space.skySeedSystem1 = Shader.GetGlobalFloat(SpaceSkySeedId);
            _space.skyTintSystem1 = SpaceRgb((Vector3)Shader.GetGlobalVector(SpaceSkyTintId));
            yield return SpaceMeasureBand();
            var away = _spaceBand;
            yield return HiShot("sky_system1");
            if (away.Ok) _space.skyMeanSystem1 = SpaceRgb(away.Mean);

            if (!bake)
                Check(true, "per-system skies not compared: the sky bake shader (LongOrbitSkyBake) is not in this build, the procedural sky is drawn");
            else if (!home.Ok || !away.Ok)
                Check(false, "both systems' frames could be captured to compare their skies");
            else
            {
                Vector3 dm = away.Median - home.Median;
                float median = Mathf.Max(Mathf.Abs(dm.x), Mathf.Max(Mathf.Abs(dm.y), Mathf.Abs(dm.z)));
                float mean = (away.Mean - home.Mean).magnitude;
                Check(median >= SpaceSkyMedianDiff || mean >= SpaceSkyMeanDiff,
                      "the skies of system 0 and system " + other + " differ (median " + SpaceRgb(home.Median) + " vs " + SpaceRgb(away.Median)
                      + ", mean " + SpaceRgb(home.Mean) + " vs " + SpaceRgb(away.Mean) + "; need a median channel 4/255 apart or the means 0.035 apart)");
            }

            yield return SpaceHome();
            if (bake)
            {
                yield return SpaceWaitSky(s => s == seed0);
                Check(_spaceSkyOk, "back home, the home system's sky is baked again");
            }
        }

        /// <summary>art_sun_closeup: the star from close by, then the usual camera.</summary>
        private IEnumerator SpaceSunShot()
        {
            yield return SpaceHome();
            var rig = _app.Rig;
            for (float until = Time.realtimeSinceStartup + 1.4f; Time.realtimeSinceStartup < until; )
            {
                // Closer than the system view's zoom limit (Zoom() clamps, a direct value does not);
                // OnFocusChanged in SpaceHome puts the usual camera back.
                rig.Target = Vector3.zero;
                rig.Distance = 7f;
                rig.Pitch = 28f;
                rig.Lift = 0f;
                yield return null;
            }
            yield return HiShot("sun_closeup");
            yield return SpaceHome();
        }

        /// <summary>art_galaxy and art_galaxy_zoomed_out: the galaxy map with its own sky, then home again.</summary>
        private IEnumerator SpaceGalaxyShots()
        {
            yield return SpaceHome();
            bool bake = SpaceBakeShipped();
            long universe = G.State.UniverseSeed;
            float seedHome = WorldView.SpaceSkySeedValue(universe, 0, false), seedGalaxy = WorldView.SpaceSkySeedValue(universe, 0, true);
            _app.OpenGalaxy();
            yield return new WaitForSecondsRealtime(1.5f);
            if (bake)
            {
                yield return SpaceWaitSky(s => s == seedGalaxy);
                Check(_spaceSkyOk && seedGalaxy != seedHome, "the galaxy map has a sky of its own (_LO_SkySeed " + SpaceNum(Shader.GetGlobalFloat(SpaceSkySeedId), "0.00000")
                      + ", expected " + SpaceNum(seedGalaxy, "0.00000") + ", home " + SpaceNum(seedHome, "0.00000") + ")");
            }
            _space.skySeedGalaxy = Shader.GetGlobalFloat(SpaceSkySeedId);
            yield return SpaceMeasureBand();
            var band = _spaceBand;
            yield return HiShot("galaxy");
            if (band.Ok)
            {
                // Recorded only: the galaxy disc and the map's -0.3 EV move it away from v0.26.0 by design.
                _space.lumaGalaxy = band.Luma;
                float off = band.Luma / SpaceLumaGalaxyV026 - 1f;
                Check(true, "mean luminance of the galaxy map " + SpaceNum(band.Luma) + " against v0.26.0's " + SpaceNum(SpaceLumaGalaxyV026)
                      + " (" + SpaceNum(off * 100f, "+0;-0") + "%; the galaxy disc and the map's -0.3 EV change it on purpose), recorded only");
            }
            else Check(false, "the galaxy map's frame could be captured for the luminance check");
            _app.Rig.Zoom(1.6f);
            yield return new WaitForSecondsRealtime(1.0f);
            yield return HiShot("galaxy_zoomed_out");
            yield return SpaceHome();
            if (bake)
            {
                yield return SpaceWaitSky(s => s == seedHome);
                Check(_spaceSkyOk, "back from the galaxy map, the home system's sky is baked again");
            }
        }

        /// <summary>
        /// The 10% aim is reported; only a miss beyond 25% fails. With the miss, an estimate of the
        /// exposure change (GameApp.PostExposure) that would close it: the band's values are sRGB,
        /// about a 2.2 power of linear light.
        /// </summary>
        private void SpaceCheckLuma(string view, float luma, float v026)
        {
            float off = v026 > 0f ? luma / v026 - 1f : 0f;
            string aim = Mathf.Abs(off) <= SpaceLumaAim
                ? "within the 10% aim"
                : "outside the 10% aim: postExposure about " + (luma > 0f ? SpaceNum(2.2f * Mathf.Log(v026 / luma, 2f), "+0.00;-0.00") : "?") + " EV would match";
            Check(Mathf.Abs(off) <= SpaceLumaLimit,
                  "mean luminance of " + view + " " + SpaceNum(luma) + " against v0.26.0's " + SpaceNum(v026) + " (" + SpaceNum(off * 100f, "+0;-0") + "%, "
                  + aim + "; fails beyond 25%)");
        }

        // ------------------------------------------------------------------ GPU frame times

        /// <summary>Median and p95 GPU frame time in four views; see the class summary for when it fails.</summary>
        private IEnumerator SpaceGpuTimes()
        {
            var baseline = SpaceBaseline();
            bool any = false;

            // The system view.
            yield return SpaceHome();
            yield return new WaitForSecondsRealtime(1.0f);
            yield return SpaceMeasureGpu();
            any |= SpaceGpuResult("system", ref _space.systemMedian, ref _space.systemP95, baseline != null ? baseline.systemMedian : -1f);

            // A colony close-up in the home system.
            int colonyBody = -1;
            foreach (var colony in G.State.Colonies)
                if (WorldGenerator.SystemOf(colony.BodyId) == 0) { colonyBody = colony.BodyId; break; }
            if (colonyBody >= 0)
            {
                _app.FocusBody(colonyBody);
                yield return new WaitForSecondsRealtime(1.3f);
                yield return SpaceMeasureGpu();
                any |= SpaceGpuResult("colony", ref _space.colonyMedian, ref _space.colonyP95, baseline != null ? baseline.colonyMedian : -1f);
                yield return SpaceHome();
            }
            else Check(false, "a colony in the home system to time the close-up");

            // The galaxy map.
            _app.OpenGalaxy();
            yield return new WaitForSecondsRealtime(1.5f);
            yield return SpaceMeasureGpu();
            any |= SpaceGpuResult("galaxy", ref _space.galaxyMedian, ref _space.galaxyP95, baseline != null ? baseline.galaxyMedian : -1f);
            yield return SpaceHome();

            // The station, framed as the station shots frame it.
            for (float until = Time.realtimeSinceStartup + 1.2f; Time.realtimeSinceStartup < until; )
            {
                Vector3 at = _app.World.StationWorld();
                _app.Rig.Target = new Vector3(at.x, 0f, at.z);
                _app.Rig.Distance = 5f;
                _app.Rig.Lift = 0f;
                yield return null;
            }
            yield return SpaceMeasureGpu();
            any |= SpaceGpuResult("station", ref _space.stationMedian, ref _space.stationP95, baseline != null ? baseline.stationMedian : -1f);
            _space.gpuTiming = any ? "available" : "unavailable";
            yield return SpaceHome();
        }

        /// <summary>Logs/gpu_baseline.json beside the output folder, or null when there is none (or it cannot be read).</summary>
        private SpaceReport SpaceBaseline()
        {
            try
            {
                string logs = Path.GetDirectoryName(Path.GetFullPath(OutputDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                string path = logs != null ? Path.Combine(logs, "gpu_baseline.json") : null;
                if (path == null || !File.Exists(path)) return null;
                return JsonUtility.FromJson<SpaceReport>(File.ReadAllText(path));
            }
            catch (Exception) { return null; }
        }

        private IEnumerator SpaceMeasureGpu()
        {
            _spaceGpu.Clear();
            for (int i = 0; i < SpaceGpuWarmFrames; i++)
            {
                FrameTimingManager.CaptureFrameTimings();
                yield return null;
            }
            for (int i = 0; i < SpaceGpuFrames; i++)
            {
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, _spaceTiming) > 0)
                {
                    double gpu = _spaceTiming[0].gpuFrameTime;
                    if (gpu > 0.0) _spaceGpu.Add((float)gpu);
                }
                yield return null;
            }
        }

        /// <summary>Records one view's GPU times, and checks them against the baseline's median if there is one. True if any were reported.</summary>
        private bool SpaceGpuResult(string view, ref float median, ref float p95, float baseMedian)
        {
            if (_spaceGpu.Count < 10)
            {
                Check(true, "GPU frame time in the " + view + " view: unavailable (FrameTimingManager reported " + _spaceGpu.Count + " frames), recorded only");
                return false;
            }
            _spaceGpu.Sort();
            median = _spaceGpu[_spaceGpu.Count / 2];
            p95 = _spaceGpu[Mathf.Min(_spaceGpu.Count - 1, Mathf.CeilToInt(_spaceGpu.Count * 0.95f) - 1)];
            string numbers = "GPU frame time in the " + view + " view: median " + SpaceNum(median, "0.00") + " ms, p95 " + SpaceNum(p95, "0.00") + " ms (" + _spaceGpu.Count + " frames)";
            if (baseMedian > 0f)
                Check(median <= baseMedian * SpaceGpuLimit, numbers + " against the baseline's median " + SpaceNum(baseMedian, "0.00") + " ms (limit 1.3x)");
            else
                Check(true, numbers + "; no baseline (Logs/gpu_baseline.json), recorded only");
            return true;
        }

        private IEnumerator SpaceWriteReport()
        {
            try
            {
                File.WriteAllText(Path.Combine(OutputDir, "smoke_space.json"), JsonUtility.ToJson(_space, true));
            }
            catch (Exception e)
            {
                Check(false, "smoke_space.json could be written (" + e.Message + ")");
            }
            yield return SpaceHome();
        }
    }
}
