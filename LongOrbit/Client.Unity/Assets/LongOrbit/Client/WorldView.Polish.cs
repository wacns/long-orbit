using System;
using LongOrbit.Core;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace LongOrbit.Client
{
    /// <summary>
    /// Visual polish layered on the system view and the galaxy map: the sky, the star's animated
    /// corona, engine trails and night-side city lights. All of it is presentation and generated
    /// (shaders and code, no textures), and none of it allocates per frame. Tunables are gathered
    /// at the top of this file.
    ///
    /// THE SKY (v0.27.0 space art). Every system has its own: a seed hashed from the universe seed
    /// and the system (the galaxy map has one of its own) lays out a nebula from one of 12
    /// astrophysical palettes, a Milky-Way band, bright cores and up to two distant galaxies. It is
    /// baked by Hidden/LongOrbit/SkyBake into a cube (CubeBake; 512 a face on High, 256 on Low,
    /// stored as HDR * 0.5 in an sRGB ARGB32 cube, so the dark sky keeps its 8-bit precision and
    /// a sample returns linear HDR * 0.5) bound as the global _LO_SkyCube, with _LO_SkyCubeReady 1, _LO_SkySeed
    /// (the seed as 0..1) and _LO_SkyTint (the cube's average, read back from mip 4). The first cube
    /// is baked whole while the loading screen is up; later ones (a jump, the galaxy map, a quality
    /// change) a face per frame into a second cube that replaces the first when done, so the sky
    /// is never missing. The sky sphere's shader samples the cube and draws its fine stars on top;
    /// without the bake shader, or if it fails, _LO_SkyCubeReady stays 0 and the sky shader draws
    /// today's procedural nebula from the universe seed, exactly as before.
    /// </summary>
    public sealed partial class WorldView
    {
        // ---- tunables
        private const float SkyRadius = 800f;              // inside the camera's 1200 far clip
        private const float SkyOctavesHigh = 4f, SkyOctavesLow = 2f;   // the procedural fallback sky
        private const int SkyCubeHigh = 512, SkyCubeLow = 256;          // baked cube, pixels a face
        private const float SkyBakeOctavesHigh = 8f, SkyBakeOctavesLow = 6f;

        private const float StarRadius = 1.15f;            // the star sphere's scale in Rebuild (unit mesh)
        // The corona quad's edge length: the old StarGlow quad's 7.5, as the corona now draws the
        // glow halo too. Its rays fill the ring just outside the limb.
        private const float CoronaSize = 7.5f;
        private const float CoronaRayWorld = 0.42f;        // streamer e-folding length, world units (0.45 before)
        // Below the bloom threshold (about 0.6 at the limb): the corona shows the star's colour
        // and structure and only the disc blooms (0.95 made a white ring that bloomed into a blob).
        private const float CoronaIntensity = 0.45f;
        private const float CoronaHotMix = 0.45f;          // limb colour: the star colour this far to white
        private const float CoronaFlicker = 0.06f;
        private const float CoronaArcWorld = 0.26f;        // prominence arch height, world units (0.34 before)
        private const float CoronaPhaseWrap = 10000f;      // seconds; the pattern jumps once per wrap

        // System-view trails (TrailRenderer): the length is kept roughly constant by deriving the
        // trail's lifetime from the ship's speed, so slow idle-game ships still show a trail.
        // Galaxy jump scouts crawl (minutes per lane), so theirs is a streak drawn along the known
        // flight path instead, full length at once. Lengths and widths in world units.
        private const float TrailLengthSystem = 0.9f, TrailLengthGalaxy = 1.8f;
        private const float TrailWidthScout = 0.085f, TrailWidthHauler = 0.12f, TrailWidthJump = 0.2f;
        private const float TrailLowLength = 0.55f, TrailLowWidth = 0.65f;   // Low quality multipliers
        private const float TrailMinTime = 0.25f, TrailMaxTime = 14f;
        // Close to the camera (the station view, a colony close-up) a trail as wide as in the
        // system view is a thick beam across the screen: from TrailViewDistance in, its width and
        // length shrink with the distance, to at most TrailViewMin. The line shader also fades it
        // out where it passes within TrailNearFull of the lens (gone at TrailNearHidden).
        private const float TrailViewDistance = 14f, TrailViewMin = 0.35f;
        private const float TrailNearHidden = 1f, TrailNearFull = 2.5f;
        private const int TrailQueue = 3010;               // after the other transparents: all trails in a row
        private const int StreakPoints = 8;
        private const float TrailJump = 1.5f;              // a per-frame move longer than this is a jump, not flight
        private const float TrailIntensity = 2.0f;         // engines 1.5..4 in the luminance budget: the white-hot head blooms
        private const float TrailTile = 0.25f;             // noise repeats once per 4 trail widths (LineTextureMode.Tile)
        private const float TrailScroll = 1.2f;            // noise scroll, uv per second (0 on Low and with Reduced motion)
        private static readonly Color TrailScout = new Color(0.37f, 0.94f, 0.9f, 1f);
        private static readonly Color TrailHauler = new Color(1f, 0.68f, 0.24f, 1f);

        private static readonly int PhaseId = Shader.PropertyToID("_Phase");
        private static readonly int OctavesId = Shader.PropertyToID("_Octaves");
        private static readonly int CityLightsId = Shader.PropertyToID("_CityLights");
        private static readonly int CityDirId = Shader.PropertyToID("_CityDir");
        private static readonly int SpaceSkyBandId = Shader.PropertyToID("_Band");
        private static readonly int SpaceSkyBandStrengthId = Shader.PropertyToID("_BandStrength");
        private static readonly int SpaceSkyHueAId = Shader.PropertyToID("_HueA");
        private static readonly int SpaceSkyHueBId = Shader.PropertyToID("_HueB");
        private static readonly int SpaceSkyDustColorId = Shader.PropertyToID("_DustColor");
        private static readonly int SpaceSkyDustKId = Shader.PropertyToID("_DustK");
        private static readonly int SpaceSkyNebulaId = Shader.PropertyToID("_Nebula");
        private static readonly int SpaceSkyCoreBoostId = Shader.PropertyToID("_CoreBoost");
        private static readonly int SpaceSkyCoreAId = Shader.PropertyToID("_CoreA");
        private static readonly int SpaceSkyCoreBId = Shader.PropertyToID("_CoreB");
        private static readonly int SpaceSkyGalaxyCountId = Shader.PropertyToID("_GalaxyCount");
        private static readonly int SpaceSkyGalaxyAId = Shader.PropertyToID("_GalaxyA");
        private static readonly int SpaceSkyGalaxyBId = Shader.PropertyToID("_GalaxyB");
        private static readonly int CoronaProminencesId = Shader.PropertyToID("_Prominences");
        private static readonly int CoronaArcHeightId = Shader.PropertyToID("_ArcHeight");
        private static readonly int TrailMainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int TrailScrollId = Shader.PropertyToID("_Scroll");
        private static readonly int TrailDepthFadeId = Shader.PropertyToID("_DepthFade");
        private static readonly int CoronaHaloId = Shader.PropertyToID("_Halo");

        /// <summary>
        /// The 12 sky palettes: two linear emission hues (normalised to a brightest channel of 1 when
        /// used; _Nebula sets the brightness) and a dust colour. H-alpha reds and pinks, OIII teals,
        /// reflection blues and mixes of them, as in narrow-band and true-colour nebula photographs.
        /// </summary>
        private static readonly Vector3[] SkyHueA =
        {
            new Vector3(1.00f, 0.10f, 0.16f), new Vector3(1.00f, 0.22f, 0.36f), new Vector3(0.10f, 0.85f, 0.90f), new Vector3(0.18f, 0.38f, 1.00f),
            new Vector3(1.00f, 0.14f, 0.20f), new Vector3(1.00f, 0.30f, 0.55f), new Vector3(0.60f, 0.20f, 1.00f), new Vector3(0.12f, 0.80f, 0.85f),
            new Vector3(1.00f, 0.48f, 0.16f), new Vector3(0.30f, 0.75f, 1.00f), new Vector3(1.00f, 0.15f, 0.70f), new Vector3(0.95f, 0.75f, 0.30f),
        };
        private static readonly Vector3[] SkyHueB =
        {
            new Vector3(1.00f, 0.35f, 0.50f), new Vector3(1.00f, 0.55f, 0.38f), new Vector3(0.20f, 1.00f, 0.75f), new Vector3(0.45f, 0.65f, 1.00f),
            new Vector3(0.12f, 0.80f, 0.90f), new Vector3(0.30f, 0.50f, 1.00f), new Vector3(0.25f, 0.45f, 1.00f), new Vector3(1.00f, 0.62f, 0.22f),
            new Vector3(1.00f, 0.18f, 0.14f), new Vector3(0.70f, 0.90f, 1.00f), new Vector3(0.10f, 0.75f, 0.85f), new Vector3(0.15f, 0.55f, 1.00f),
        };
        private static readonly Vector3[] SkyDust =
        {
            new Vector3(0.060f, 0.030f, 0.025f), new Vector3(0.050f, 0.030f, 0.030f), new Vector3(0.025f, 0.040f, 0.045f), new Vector3(0.030f, 0.035f, 0.050f),
            new Vector3(0.050f, 0.035f, 0.030f), new Vector3(0.045f, 0.030f, 0.040f), new Vector3(0.035f, 0.030f, 0.050f), new Vector3(0.050f, 0.040f, 0.030f),
            new Vector3(0.060f, 0.035f, 0.020f), new Vector3(0.030f, 0.040f, 0.050f), new Vector3(0.045f, 0.030f, 0.045f), new Vector3(0.050f, 0.040f, 0.030f),
        };

        /// <summary>Everything the bake shader needs for one sky, worked out from its seed.</summary>
        private struct SpaceSkyLook
        {
            public int Palette;
            public Vector4 Seed, Band, HueA, HueB, Dust, CoreA, CoreB, GalaxyA, GalaxyB;
            public float BandStrength, DustK, Octaves, Nebula, CoreBoost, GalaxyCount;
        }

        /// <summary>One engine trail and what it saw last frame, to spot jumps and reappearances.</summary>
        private sealed class TrailState
        {
            public TrailRenderer Trail;
            public float Width, Length, Speed;
            public bool Shown;
            public int Owner = int.MinValue;
            public int LastFrame = -10;
        }

        private Transform _sky, _corona;
        private Material _skyMat, _coronaMat, _trailMat;
        private bool _skySeeded;
        private long _skySeed;
        private GraphicsQuality _skyQuality = (GraphicsQuality)(-1);
        private float _coronaPhase;
        private Gradient _scoutGradient, _haulerGradient;
        private AnimationCurve _trailTaper;
        private readonly System.Collections.Generic.List<LineRenderer> _jumpStreaks = new System.Collections.Generic.List<LineRenderer>();
        private float _trailScrollShown = -1f;
        // The camera position for TickTrail (static, called per ship): set each frame in UpdateSky.
        private static Vector3 _trailCamPos;
        private static bool _trailCamKnown;

        // The baked sky: the cube on show (live) and the one being baked (pending, a face per frame).
        private bool _skyBakeOff;
        private long _skyLiveSeed, _skyPendingSeed;
        private bool _skyLiveGalaxy, _skyPendingGalaxy;
        private int _skyLiveSize, _skyPendingSize, _skyPendingFace = -1, _skyBakeFrame = -1;
        private SpaceSkyLook _skyPendingLook;
        private int _skyTintRequests, _skyTintAnswers;
        private bool _skyTintSrgb;
        private Action<AsyncGPUReadbackRequest> _skyTintCallback;
        private static float[] _skyDecodeSrgb, _skyDecodeLinear;

        // ------------------------------------------------------------------ sky

        /// <summary>
        /// Creates the sky sphere beside the star field and bakes the first sky cube, all six faces
        /// at once (this runs behind the loading screen, before the first frame of the view is drawn).
        /// Without the sky material the old nebula quads stand in; without the bake shader the sky
        /// draws its procedural nebula.
        /// </summary>
        private void InitSky()
        {
            Shader.SetGlobalFloat(SpaceResources.SkyCubeReadyId, 0f);
            Shader.SetGlobalVector(SpaceResources.SkyTintId, SpaceResources.DefaultSkyTint);
            if (_app.SkyMaterial != null)
            {
                _skyMat = new Material(_app.SkyMaterial);
                var sky = NewObject("Sky", null, MeshFactory.SmoothSphere(2), _skyMat);
                _sky = sky.transform;
                _sky.localScale = Vector3.one * SkyRadius;
            }

            var bake = SpaceShader("LongOrbitSkyBake", "Hidden/LongOrbit/SkyBake");
            if (bake == null) { _skyBakeOff = true; return; }
            try
            {
                var res = SpaceRes();
                res.SkyBakeMaterial = new Material(bake) { name = "Sky bake" };
                var quality = Settings.Quality;
                bool galaxy = _app.GalaxyOpen;
                StartSkyBake(SpaceSkySeed(galaxy), galaxy, quality);
                for (int face = 0; face < 6; face++) CubeBake.RenderFace(res.SkyPending, face, res.SkyBakeMaterial, 0);
                _skyPendingFace = 6;
                FinishSkyBake();
            }
            catch (Exception e) { FailSkyBake(e); }
        }

        /// <summary>
        /// Per frame from the system view and the galaxy map (WorldView and WorldView.Galaxy): keeps
        /// the sky centred on the camera, follows the quality setting, bakes the sky the player is
        /// looking at, keeps the hero stars on the same seed, and turns the orbit tails.
        /// </summary>
        private void UpdateSky(Camera cam)
        {
            if (_sky != null && cam != null) _sky.position = cam.transform.position;
            if (cam != null)
            {
                _trailCamPos = cam.transform.position;
                _trailCamKnown = true;
            }
            var quality = Settings.Quality;
            if (quality != _skyQuality)
            {
                _skyQuality = quality;
                if (_skyMat != null) _skyMat.SetFloat(OctavesId, quality == GraphicsQuality.Low ? SkyOctavesLow : SkyOctavesHigh);
                ApplySpaceStarQuality(quality);   // WorldView.Space
            }

            // Without a baked cube the sky shader draws today's nebula, laid out from the universe seed.
            if (_skyMat != null && !SkyCubeLive)
            {
                long seed = _app.Game.State.UniverseSeed;
                if (!_skySeeded || seed != _skySeed)
                {
                    _skySeeded = true;
                    _skySeed = seed;
                    ApplySkySeed(seed);
                }
            }

            TickSkyBake(quality);

            // The hero stars belong to the sky on show: the live cube's seed, or without a bake the wanted one.
            if (_spaceHeroMat != null)
            {
                bool galaxy = SkyCubeLive ? _skyLiveGalaxy : _app.GalaxyOpen;
                long heroSeed = SkyCubeLive ? _skyLiveSeed : SpaceSkySeed(galaxy);
                if (!_spaceHeroBuilt || heroSeed != _spaceHeroSeed) RebuildHeroStars(heroSeed, galaxy);   // WorldView.Space
            }

            UpdateTrailLook(quality);
            if (!_app.GalaxyOpen) UpdateSpaceOrbits(cam);   // WorldView.Space
        }

        /// <summary>True while a fully baked sky cube is bound.</summary>
        private bool SkyCubeLive { get { return _spaceRes != null && _spaceRes.SkyLive != null; } }

        /// <summary>The sky seed for what the player is looking at: this system, or the galaxy map.</summary>
        private long SpaceSkySeed(bool galaxy)
        {
            return SpaceSkySeedFor(_app.Game.State.UniverseSeed, _app.ViewSystem, galaxy);
        }

        /// <summary>hash(UniverseSeed, system), or a seed of the galaxy map's own.</summary>
        private static long SpaceSkySeedFor(long universe, int system, bool galaxy)
        {
            ulong x = (ulong)universe ^ (galaxy ? 0xD6E8FEB86659FD93UL : (ulong)(system + 1) * 0x9E3779B97F4A7C15UL);
            return (long)SpaceMix(x);
        }

        /// <summary>SplitMix64's finaliser: a well-spread 64-bit hash.</summary>
        private static ulong SpaceMix(ulong z)
        {
            z += 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        private static int SpaceSeedInt(long seed) { return (int)(seed ^ (seed >> 32)); }

        /// <summary>A sky seed as 0..1 (24 bits), the value of _LO_SkySeed.</summary>
        private static float SpaceSeed01(long seed) { return (float)(((ulong)seed >> 40) / 16777216.0); }

        private static int SpaceSkyPaletteOf(long skySeed) { return (int)(SpaceMix((ulong)skySeed ^ 0x632BE59BD9B4E019UL) % (ulong)SkyHueA.Length); }

        /// <summary>For the scripted checks: the _LO_SkySeed value bound once a system's (or the galaxy map's) sky is on show.</summary>
        public static float SpaceSkySeedValue(long universe, int system, bool galaxy)
        {
            return SpaceSeed01(SpaceSkySeedFor(universe, system, galaxy));
        }

        /// <summary>For the scripted checks: the first emission hue of a system's sky (linear, brightest channel 1).</summary>
        public static Vector3 SpaceSkyHue(long universe, int system)
        {
            Vector3 h = SkyHueA[SpaceSkyPaletteOf(SpaceSkySeedFor(universe, system, false))];
            return h / Mathf.Max(h.x, Mathf.Max(h.y, h.z));
        }

        /// <summary>The bake's settings for a sky seed. The galaxy map's sky is quieter, behind the galaxy disc.</summary>
        private static SpaceSkyLook SkyLookFor(long seed, bool galaxy, GraphicsQuality quality)
        {
            var rng = new System.Random(SpaceSeedInt(seed));
            var look = new SpaceSkyLook { Palette = SpaceSkyPaletteOf(seed) };
            look.Seed = new Vector4(Next(rng) * 60f, Next(rng) * 60f, Next(rng) * 60f, Mathf.Lerp(0.35f, 0.9f, Next(rng)));
            // The band is a great circle with a near-horizontal normal, so it always crosses the
            // lower half of the sky, which is where the camera looks.
            float a = Next(rng) * Mathf.PI * 2f;
            Vector3 band = new Vector3(Mathf.Cos(a), Mathf.Lerp(-0.3f, 0.3f, Next(rng)), Mathf.Sin(a)).normalized;
            look.Band = new Vector4(band.x, band.y, band.z, Mathf.Lerp(5f, 9f, Next(rng)));
            look.BandStrength = galaxy ? Mathf.Lerp(0.25f, 0.45f, Next(rng)) : Mathf.Lerp(0.4f, 1f, Next(rng));
            look.HueA = SpaceHueVector(SkyHueA[look.Palette]);
            look.HueB = SpaceHueVector(SkyHueB[look.Palette]);
            Vector3 dust = SkyDust[look.Palette];
            look.Dust = new Vector4(dust.x, dust.y, dust.z, 1f);
            look.DustK = Mathf.Lerp(2f, 3.2f, Next(rng));
            look.Octaves = quality == GraphicsQuality.Low ? SkyBakeOctavesLow : SkyBakeOctavesHigh;
            look.Nebula = galaxy ? Mathf.Lerp(0.5f, 0.6f, Next(rng)) : Mathf.Lerp(0.5f, 0.8f, Next(rng));
            look.CoreBoost = Mathf.Lerp(1.1f, 1.4f, Next(rng));
            look.CoreA = SkyCore(rng, 0.6f, 1f);
            look.CoreB = SkyCore(rng, 0.35f, 0.7f);
            look.GalaxyCount = rng.Next(0, 3);
            Vector4 ga = SkyCore(rng, 0f, 1f), gb = SkyCore(rng, 0f, 1f);
            look.GalaxyA = new Vector4(ga.x, ga.y, ga.z, Mathf.Lerp(0.03f, 0.08f, ga.w));
            look.GalaxyB = new Vector4(gb.x, gb.y, gb.z, Mathf.Lerp(0.03f, 0.07f, gb.w));
            return look;
        }

        /// <summary>A palette hue with its brightest channel at 1, as a linear vector (alpha 1).</summary>
        private static Vector4 SpaceHueVector(Vector3 h)
        {
            float m = Mathf.Max(h.x, Mathf.Max(h.y, h.z));
            return m > 0f ? new Vector4(h.x / m, h.y / m, h.z / m, 1f) : new Vector4(1f, 1f, 1f, 1f);
        }

        private static int SkyCubeSize(GraphicsQuality quality) { return quality == GraphicsQuality.Low ? SkyCubeLow : SkyCubeHigh; }

        /// <summary>
        /// One face of the pending cube per frame; restarts when what is wanted changes mid-bake,
        /// and drops the pending cube when the live one is wanted again. A failure turns the bake
        /// off and leaves the sky as it is.
        /// </summary>
        private void TickSkyBake(GraphicsQuality quality)
        {
            if (_spaceRes == null) return;
            // A device or context loss (an Android app resumed, a D3D reset) leaves a render texture
            // not created and its contents undefined: drop the cube, so the procedural sky shows and
            // (with the bake on) the sky bakes again over the next six frames.
            if (_spaceRes.SkyLive != null && !_spaceRes.SkyLive.IsCreated())
            {
                CubeBake.Release(_spaceRes.SkyLive);
                _spaceRes.SkyLive = null;
                _skySeeded = false;
                Shader.SetGlobalFloat(SpaceResources.SkyCubeReadyId, 0f);
            }
            if (_spaceRes.SkyPending != null && !_spaceRes.SkyPending.IsCreated()) _skyPendingFace = -1;   // restart the bake
            if (_skyBakeOff || _spaceRes.SkyBakeMaterial == null) return;
            // UpdateSky can run twice in a frame (a jump rebuilds the system, which updates it at once,
            // then LateUpdate does): still only one face a frame.
            if (Time.frameCount == _skyBakeFrame) return;
            _skyBakeFrame = Time.frameCount;
            try
            {
                bool galaxy = _app.GalaxyOpen;
                long want = SpaceSkySeed(galaxy);
                int size = SkyCubeSize(quality);
                var res = _spaceRes;
                if (res.SkyLive != null && _skyLiveSeed == want && _skyLiveSize == size)
                {
                    if (_skyPendingFace >= 0 || res.SkyPending != null) CancelSkyBake();
                    return;
                }
                if (_skyPendingFace < 0 || res.SkyPending == null || _skyPendingSeed != want || _skyPendingSize != size) StartSkyBake(want, galaxy, quality);
                CubeBake.RenderFace(res.SkyPending, _skyPendingFace, res.SkyBakeMaterial, 0);
                _skyPendingFace++;
                if (_skyPendingFace >= 6) FinishSkyBake();
            }
            catch (Exception e) { FailSkyBake(e); }
        }

        /// <summary>Sets up the pending cube (reused when the size matches) and the bake material for a seed.</summary>
        private void StartSkyBake(long seed, bool galaxy, GraphicsQuality quality)
        {
            var res = _spaceRes;
            int size = SkyCubeSize(quality);
            if (res.SkyPending != null && res.SkyPending.width != size)
            {
                CubeBake.Release(res.SkyPending);
                res.SkyPending = null;
            }
            if (res.SkyPending == null) res.SkyPending = NewSkyCube(size);
            _skyPendingSeed = seed;
            _skyPendingGalaxy = galaxy;
            _skyPendingSize = size;
            _skyPendingFace = 0;
            _skyPendingLook = SkyLookFor(seed, galaxy, quality);
            ApplyBakeLook(res.SkyBakeMaterial, _skyPendingLook);
        }

        /// <summary>The bake material's properties (all linear values, so SetVector rather than SetColor).</summary>
        private static void ApplyBakeLook(Material mat, SpaceSkyLook look)
        {
            mat.SetVector(SpaceSeedId, look.Seed);
            mat.SetVector(SpaceSkyBandId, look.Band);
            mat.SetFloat(SpaceSkyBandStrengthId, look.BandStrength);
            mat.SetVector(SpaceSkyHueAId, look.HueA);
            mat.SetVector(SpaceSkyHueBId, look.HueB);
            mat.SetVector(SpaceSkyDustColorId, look.Dust);
            mat.SetFloat(SpaceSkyDustKId, look.DustK);
            mat.SetFloat(OctavesId, look.Octaves);
            mat.SetFloat(SpaceSkyNebulaId, look.Nebula);
            mat.SetFloat(SpaceSkyCoreBoostId, look.CoreBoost);
            mat.SetVector(SpaceSkyCoreAId, look.CoreA);
            mat.SetVector(SpaceSkyCoreBId, look.CoreB);
            mat.SetFloat(SpaceSkyGalaxyCountId, look.GalaxyCount);
            mat.SetVector(SpaceSkyGalaxyAId, look.GalaxyA);
            mat.SetVector(SpaceSkyGalaxyBId, look.GalaxyB);
        }

        /// <summary>Builds the pending cube's mips, puts it on show in place of the live one, and frees the old one.</summary>
        private void FinishSkyBake()
        {
            var res = _spaceRes;
            CubeBake.Finish(res.SkyPending);
            var old = res.SkyLive;
            res.SkyLive = res.SkyPending;
            res.SkyPending = null;
            _skyLiveSeed = _skyPendingSeed;
            _skyLiveGalaxy = _skyPendingGalaxy;
            _skyLiveSize = _skyPendingSize;
            _skyPendingFace = -1;

            Shader.SetGlobalTexture(SpaceResources.SkyCubeId, res.SkyLive);
            Shader.SetGlobalFloat(SpaceResources.SkyCubeReadyId, 1f);
            Shader.SetGlobalFloat(SpaceResources.SkySeedId, SpaceSeed01(_skyLiveSeed));
            if (_skyMat != null)
            {
                // The sky shader's fine stars line up with the baked band, and differ per system.
                _skyMat.SetVector(SpaceSkyBandId, _skyPendingLook.Band);
                _skyMat.SetVector(SpaceSeedId, _skyPendingLook.Seed);
            }
            if (old != null) CubeBake.Release(old);
            RequestSkyTint(res.SkyLive);
        }

        /// <summary>Drops a bake that is no longer wanted.</summary>
        private void CancelSkyBake()
        {
            if (_spaceRes != null && _spaceRes.SkyPending != null)
            {
                CubeBake.Release(_spaceRes.SkyPending);
                _spaceRes.SkyPending = null;
            }
            _skyPendingFace = -1;
        }

        /// <summary>Turns the bake off after a failure. A live cube stays on show; without one the procedural sky does.</summary>
        private void FailSkyBake(Exception e)
        {
            Debug.LogWarning("[LongOrbit] the sky bake is off, the procedural sky stays: " + e.Message);
            _skyBakeOff = true;
            CancelSkyBake();
            if (!SkyCubeLive) Shader.SetGlobalFloat(SpaceResources.SkyCubeReadyId, 0f);
        }

        /// <summary>Asks the GPU for the cube's mip 4 (all six faces) to set _LO_SkyTint. Silent if unsupported.</summary>
        private void RequestSkyTint(RenderTexture cube)
        {
            _skyTintRequests++;
            if (cube == null || !SystemInfo.supportsAsyncGPUReadback) return;
            try
            {
                int mip = Mathf.Clamp(4, 0, Mathf.Max(0, cube.mipmapCount - 1));
                int w = Mathf.Max(1, cube.width >> mip);
                if (_skyTintCallback == null) _skyTintCallback = OnSkyTint;
                // The bytes as stored: sRGB-encoded in the sky cube, decoded in OnSkyTint.
                _skyTintSrgb = cube.sRGB;
                AsyncGPUReadback.Request(cube, mip, 0, w, 0, w, 0, 6, _skyTintSrgb ? GraphicsFormat.R8G8B8A8_SRGB : GraphicsFormat.R8G8B8A8_UNorm, _skyTintCallback);
            }
            catch (Exception) { /* keep the tint we have */ }
        }

        /// <summary>Averages the read-back faces (decoded from sRGB to linear first), decodes (x2) and binds the result as _LO_SkyTint. Only the newest request counts.</summary>
        private void OnSkyTint(AsyncGPUReadbackRequest request)
        {
            _skyTintAnswers++;
            if (this == null || request.hasError || _skyTintAnswers != _skyTintRequests) return;
            try
            {
                float[] decode = SkyByteDecode(_skyTintSrgb);
                double r = 0, g = 0, b = 0;
                long n = 0;
                for (int layer = 0; layer < request.layerCount; layer++)
                {
                    var data = request.GetData<byte>(layer);
                    for (int i = 0; i + 3 < data.Length; i += 4)
                    {
                        r += decode[data[i]]; g += decode[data[i + 1]]; b += decode[data[i + 2]];
                        n++;
                    }
                }
                if (n == 0) return;
                double k = 2.0 / n;   // stored as HDR * 0.5
                Shader.SetGlobalVector(SpaceResources.SkyTintId, new Vector4((float)(r * k), (float)(g * k), (float)(b * k), 1f));
            }
            catch (Exception) { /* keep the tint we have */ }
        }

        /// <summary>Byte (0..255) to linear 0..1: through the sRGB curve, or straight. Made once each.</summary>
        private static float[] SkyByteDecode(bool srgb)
        {
            float[] table = srgb ? _skyDecodeSrgb : _skyDecodeLinear;
            if (table != null) return table;
            table = new float[256];
            for (int i = 0; i < 256; i++) table[i] = srgb ? Mathf.GammaToLinearSpace(i / 255f) : i / 255f;
            if (srgb) _skyDecodeSrgb = table; else _skyDecodeLinear = table;
            return table;
        }

        /// <summary>
        /// The sky cube: as CubeBake.NewCube (ARGB32, trilinear, clamped, mips built by Finish) but
        /// sRGB, so the GPU encodes on write and decodes on sample (and builds the mips in linear).
        /// The deep-space blacks (about 0.002-0.006 stored) land on sRGB steps 7-18 instead of linear
        /// steps 0-2, so the sky does not band and its half-step dither stays invisible. Same 4 bytes a texel.
        /// </summary>
        private static RenderTexture NewSkyCube(int size)
        {
            var desc = new RenderTextureDescriptor(size, size, RenderTextureFormat.ARGB32, 0)
            {
                dimension = TextureDimension.Cube,
                useMipMap = true,
                autoGenerateMips = false,
                sRGB = true,
                msaaSamples = 1,
            };
            var cube = new RenderTexture(desc)
            {
                name = "Sky cube " + size,
                filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };
            cube.Create();
            return cube;
        }

        /// <summary>The procedural fallback sky (no baked cube): lays the nebula out from the universe seed, as before v0.27.0.</summary>
        private void ApplySkySeed(long seed)
        {
            var rng = new System.Random((int)(seed ^ (seed >> 32)));
            _skyMat.SetVector("_Seed", new Vector4(Next(rng) * 60f, Next(rng) * 60f, Next(rng) * 60f, Mathf.Lerp(0.3f, 0.7f, Next(rng))));
            // The band is a great circle with a near-horizontal normal, so it always crosses the
            // lower half of the sky, which is where the camera looks.
            float a = Next(rng) * Mathf.PI * 2f;
            Vector3 band = new Vector3(Mathf.Cos(a), Mathf.Lerp(-0.3f, 0.3f, Next(rng)), Mathf.Sin(a)).normalized;
            _skyMat.SetVector("_Band", new Vector4(band.x, band.y, band.z, Mathf.Lerp(5f, 9f, Next(rng))));
            _skyMat.SetVector("_CoreA", SkyCore(rng, 0.7f, 0.9f));
            _skyMat.SetVector("_CoreB", SkyCore(rng, 0.45f, 0.65f));
            _skyMat.SetVector("_CoreC", SkyCore(rng, 0.3f, 0.5f));
            // Tuned after the first on-screen check: the defaults left the nebula barely visible.
            // Still far below the planets and the bloom threshold.
            _skyMat.SetFloat("_Nebula", 1.8f);
            _skyMat.SetColor("_TealColor", new Color(0.045f, 0.20f, 0.24f, 1f));
            _skyMat.SetColor("_VioletColor", new Color(0.22f, 0.065f, 0.28f, 1f));
            _skyMat.SetColor("_CoreColor", new Color(0.26f, 0.21f, 0.32f, 1f));
        }

        /// <summary>A core direction below the horizon (y -0.8..-0.2, where the camera looks) and its strength.</summary>
        private static Vector4 SkyCore(System.Random rng, float minStrength, float maxStrength)
        {
            float az = Next(rng) * Mathf.PI * 2f;
            float y = Mathf.Lerp(-0.8f, -0.2f, Next(rng));
            float r = Mathf.Sqrt(1f - y * y);
            return new Vector4(Mathf.Cos(az) * r, y, Mathf.Sin(az) * r, Mathf.Lerp(minStrength, maxStrength, Next(rng)));
        }

        private static float Next(System.Random rng) { return (float)rng.NextDouble(); }

        // ------------------------------------------------------------------ star corona

        /// <summary>
        /// Adds the corona quad to a freshly built system. One material instance is reused across
        /// rebuilds. <paramref name="halo"/> is the star's soft glow drawn by the same quad (0: none,
        /// when a separate glow quad draws it).
        /// </summary>
        private void BuildCorona(Color starColor, float halo)
        {
            _corona = null;
            if (_app.CoronaMaterial == null) return;
            if (_coronaMat == null) _coronaMat = new Material(_app.CoronaMaterial);
            float half = CoronaSize * 0.5f;
            _coronaMat.SetColor("_BaseColor", starColor);
            _coronaMat.SetColor("_HotColor", Color.Lerp(starColor, Color.white, CoronaHotMix));
            _coronaMat.SetFloat("_Inner", StarRadius / half);
            _coronaMat.SetFloat("_RayLength", CoronaRayWorld / half);
            _coronaMat.SetFloat("_Intensity", CoronaIntensity);
            _coronaMat.SetFloat("_Flicker", CoronaFlicker);
            _coronaMat.SetFloat("_Seed", _builtSystem * 3.7f % 50f);
            _coronaMat.SetFloat(CoronaHaloId, halo);
            // 0-2 faint prominence arches, placed by the shader from _Seed; their count and height per system.
            var rng = new System.Random(SpaceSeedInt(SpaceSkySeedFor(_app.Game.State.UniverseSeed, _builtSystem, false)) ^ 0x1B873593);
            _coronaMat.SetFloat(CoronaProminencesId, rng.Next(3));
            _coronaMat.SetFloat(CoronaArcHeightId, CoronaArcWorld / half * Mathf.Lerp(0.8f, 1.25f, Next(rng)));
            _corona = NewObject("StarCorona", _root, MeshFactory.GlowQuad(), _coronaMat).transform;
            _corona.localScale = Vector3.one * CoronaSize;
        }

        /// <summary>Faces the corona to the camera and advances its and the star's animation; Reduced motion holds both still.</summary>
        private void UpdateCorona(Camera cam, bool show)
        {
            if (show && !Settings.ReducedMotion) _coronaPhase = (_coronaPhase + Time.unscaledDeltaTime) % CoronaPhaseWrap;
            if (_spaceStarMat != null) _spaceStarMat.SetFloat(PhaseId, _coronaPhase);
            if (_corona == null) return;
            if (_corona.gameObject.activeSelf != show) _corona.gameObject.SetActive(show);
            if (!show) return;
            // Face the camera position (not just its rotation), so the limb ring stays matched to the
            // sphere's silhouette away from the screen centre.
            _corona.rotation = Quaternion.LookRotation(_corona.position - cam.transform.position, cam.transform.up);
            _coronaMat.SetFloat(PhaseId, _coronaPhase);
        }

        // ------------------------------------------------------------------ engine trails

        /// <summary>
        /// Shared additive material, taper and colour ramps for every trail and streak; made once.
        /// The material gets a tiling noise texture that scrolls along the trail (LongOrbit/Unlit's
        /// _MainTex and _Scroll; without them the trail is plain, as before).
        /// </summary>
        private void EnsureTrailAssets()
        {
            if (_trailMat != null) return;
            _trailMat = new Material(_app.AdditiveMaterial) { renderQueue = TrailQueue };
            _trailMat.SetFloat("_Intensity", TrailIntensity);
            if (_trailMat.HasProperty(TrailDepthFadeId)) _trailMat.SetVector(TrailDepthFadeId, new Vector4(TrailNearHidden, TrailNearFull, 0f, 0f));
            _trailMat.SetFloat("_Soft", 0f);
            _trailMat.SetFloat("_EdgeSoft", 1f);
            if (_trailMat.HasProperty(TrailMainTexId))
            {
                _trailMat.SetTexture(TrailMainTexId, SpaceMeshes.TrailNoise());
                _trailMat.SetTextureScale(TrailMainTexId, new Vector2(TrailTile, 1f));
            }
            _trailScrollShown = -1f;
            UpdateTrailLook(Settings.Quality);
            _trailTaper = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f));
            _scoutGradient = TrailGradient(TrailScout);
            _haulerGradient = TrailGradient(TrailHauler);
        }

        /// <summary>The noise scrolls on High only, and never with Reduced motion.</summary>
        private void UpdateTrailLook(GraphicsQuality quality)
        {
            if (_trailMat == null) return;
            float scroll = quality == GraphicsQuality.Low || Settings.ReducedMotion ? 0f : TrailScroll;
            if (scroll == _trailScrollShown) return;
            _trailScrollShown = scroll;
            _trailMat.SetFloat(TrailScrollId, scroll);
        }

        private TrailState NewTrail(Transform ship, ShipRole role, float engineZ, float width, float length)
        {
            EnsureTrailAssets();
            var go = new GameObject("Trail");
            go.transform.SetParent(ship, false);
            go.transform.localPosition = new Vector3(0f, 0f, engineZ);
            var tr = go.AddComponent<TrailRenderer>();
            tr.sharedMaterial = _trailMat;
            tr.time = 1f;
            tr.minVertexDistance = 0.03f;
            tr.widthMultiplier = width;
            tr.widthCurve = _trailTaper;
            tr.colorGradient = role == ShipRole.Hauler ? _haulerGradient : _scoutGradient;
            tr.numCapVertices = 0;
            tr.numCornerVertices = 0;
            tr.alignment = LineAlignment.View;
            tr.textureMode = LineTextureMode.Tile;
            tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tr.receiveShadows = false;
            tr.generateLightingData = false;
            tr.autodestruct = false;
            tr.emitting = false;
            return new TrailState { Trail = tr, Width = width, Length = length };
        }

        /// <summary>White-hot at the engine, the engine colour behind it, fading to nothing.</summary>
        private static Gradient TrailGradient(Color c)
        {
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(c, 0.25f), new GradientColorKey(c, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.6f, 0.35f), new GradientAlphaKey(0f, 1f) });
            return g;
        }

        /// <summary>
        /// Per-frame trail upkeep. A trail is cleared whenever the ship's path is broken (it was hidden,
        /// skipped a frame, jumped, or the trail now belongs to another mission), so it never streaks
        /// across the system; it emits only while <paramref name="engines"/> is on.
        /// </summary>
        private static void TickTrail(TrailState t, bool visible, bool engines, Vector3 move, int owner)
        {
            if (t == null) return;
            int frame = Time.frameCount;
            float dist = move.magnitude;
            bool broken = t.LastFrame != frame - 1 || !t.Shown || owner != t.Owner || dist > TrailJump;
            t.LastFrame = frame;
            t.Shown = visible;
            t.Owner = owner;
            var tr = t.Trail;
            bool emit = visible && engines;
            if (visible && (broken || (emit && !tr.emitting))) tr.Clear();
            if (tr.emitting != emit) tr.emitting = emit;
            if (!visible) return;

            float dt = Time.unscaledDeltaTime;
            if (dt > 0f && dist <= TrailJump) t.Speed = broken ? dist / dt : Mathf.Lerp(t.Speed, dist / dt, 0.1f);
            bool low = Settings.Quality == GraphicsQuality.Low;
            // Narrower and shorter near the camera (see TrailViewDistance); 1 in the system view.
            float view = _trailCamKnown ? Mathf.Clamp(Vector3.Distance(tr.transform.position, _trailCamPos) / TrailViewDistance, TrailViewMin, 1f) : 1f;
            float length = t.Length * (low ? TrailLowLength : 1f) * view;
            tr.time = Mathf.Clamp(length / Mathf.Max(t.Speed, 0.01f), TrailMinTime, TrailMaxTime);
            tr.widthMultiplier = t.Width * (low ? TrailLowWidth : 1f) * view;
        }

        /// <summary>Trail for a system-view ship: from the engine block at the back of its mesh.</summary>
        private TrailState NewShipTrail(Transform ship, ShipRole role)
        {
            return role == ShipRole.Hauler
                ? NewTrail(ship, role, -0.6f, TrailWidthHauler, TrailLengthSystem)
                : NewTrail(ship, role, -0.45f, TrailWidthScout, TrailLengthSystem);
        }

        /// <summary>
        /// Streak for a new galaxy-map jump scout, kept in step with the ship pool. A child of the
        /// ship, so it hides with it; its points are in world space.
        /// </summary>
        private void AddJumpStreak(Transform ship)
        {
            EnsureTrailAssets();
            var lr = NewLine("Streak", ship, TrailWidthJump, Color.white, false);
            lr.sharedMaterial = _trailMat;
            lr.positionCount = StreakPoints;
            lr.widthCurve = _trailTaper;
            lr.colorGradient = _scoutGradient;
            lr.textureMode = LineTextureMode.Stretch;
            lr.numCornerVertices = 0;
            _jumpStreaks.Add(lr);
        }

        /// <summary>Where a travelling jump scout is at smoothed progress <paramref name="s"/> (0..1) from start to stop.</summary>
        private static Vector3 JumpPath(Vector3 start, Vector3 stop, float s)
        {
            return Vector3.Lerp(start, stop, s) + Vector3.up * Mathf.Sin(s * Mathf.PI) * 1.5f;
        }

        /// <summary>Where a jump scout that has arrived circles its star, at an orbit angle in radians.</summary>
        private static Vector3 JumpOrbit(Vector3 end, float angle)
        {
            return end + new Vector3(Mathf.Cos(angle) * 1.4f, 0.4f, Mathf.Sin(angle) * 1.4f);
        }

        /// <summary>Lays the streak back along the flight path from progress <paramref name="s"/>, ending at the start star.</summary>
        private void PlaceJumpStreak(int index, Vector3 start, Vector3 stop, float s)
        {
            if (index < 0 || index >= _jumpStreaks.Count) return;
            var lr = _jumpStreaks[index];
            bool low = Settings.Quality == GraphicsQuality.Low;
            float length = TrailLengthGalaxy * (low ? TrailLowLength : 1f);
            // The arc is a little longer than the chord; 1.15 keeps the streak close to its length.
            float ds = length / Mathf.Max(Vector3.Distance(start, stop) * 1.15f, 0.01f) / (StreakPoints - 1);
            for (int k = 0; k < StreakPoints; k++) lr.SetPosition(k, JumpPath(start, stop, Mathf.Max(0f, s - k * ds)));
            lr.widthMultiplier = TrailWidthJump * (low ? TrailLowWidth : 1f);
        }

        /// <summary>Lays the streak back along the arrival orbit from <paramref name="angle"/>.</summary>
        private void PlaceJumpOrbitStreak(int index, Vector3 end, float angle)
        {
            if (index < 0 || index >= _jumpStreaks.Count) return;
            var lr = _jumpStreaks[index];
            bool low = Settings.Quality == GraphicsQuality.Low;
            float length = TrailLengthGalaxy * (low ? TrailLowLength : 1f);
            float da = length / 1.4f / (StreakPoints - 1);
            for (int k = 0; k < StreakPoints; k++) lr.SetPosition(k, JumpOrbit(end, angle - k * da));
            lr.widthMultiplier = TrailWidthJump * (low ? TrailLowWidth : 1f);
        }

        // ------------------------------------------------------------------ city lights

        /// <summary>Night-side city lights on a world with a colony, wider and brighter with the colony tier.</summary>
        private static void UpdateCityLights(BodyView bv, Colony colony)
        {
            // Tuned after the first on-screen check: a new outpost is a small cluster, not a haze.
            float want = colony == null || colony.Tier <= 1 ? 0f : colony.Tier >= 3 ? 1.0f : 0.8f;   // an outpost has no city lights yet
            if (want == bv.CityShown) return;
            bv.CityShown = want;
            float spreadDeg = colony == null ? 20f : colony.Tier >= 3 ? 40f : colony.Tier == 2 ? 28f : 18f;
            Vector3 d = bv.ColonyDir;
            bv.Mat.SetVector(CityDirId, new Vector4(d.x, d.y, d.z, Mathf.Cos(spreadDeg * Mathf.Deg2Rad)));
            bv.Mat.SetFloat(CityLightsId, want);
        }
    }
}
