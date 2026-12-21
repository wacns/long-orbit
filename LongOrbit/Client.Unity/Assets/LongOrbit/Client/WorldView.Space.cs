using System;
using System.Collections.Generic;
using LongOrbit.Core;
using UnityEngine;

namespace LongOrbit.Client
{
    /// <summary>
    /// The space parts of the system view (v0.27.0 space art): the star field, the system's star
    /// with its glow and corona, and the orbit lines.
    ///
    ///  - Stars: 8-15 seeded hero stars per sky (LongOrbit/StarSprite billboards with an HDR core,
    ///    a blackbody halo and 4 or 6 spikes) re-seeded with the sky, plus on High a mid-depth layer
    ///    of one-pixel points that follows the camera at 0.95 for a little parallax. The fine stars
    ///    are drawn by the sky shader itself.
    ///  - The star: LongOrbit/Star (granulation, sunspots, limb darkening, an HDR core of 1.8-2.4
    ///    so the disc keeps its colour and bloom adds a modest glow), coloured by its temperature
    ///    (Blackbody) pulled part-way to its kind's palette colour, so a yellow star reads yellow.
    ///    Its soft glow is drawn by the corona quad (_Halo), not a quad of its own.
    ///  - Orbits: a comet tail, brightest just behind its world and fading round the loop; turned
    ///    each frame from UpdateSky (WorldView.Polish). The line shader fades them with view depth
    ///    (gone right by the camera, dimmer far away), so they need no property blocks and draw
    ///    together in a render queue of their own (one SetPass call for all of them).
    ///
    /// Every new shader is optional: without LongOrbit/StarSprite the old soft star field is drawn,
    /// without LongOrbit/Star the star uses the planet material as before.
    /// </summary>
    public sealed partial class WorldView
    {
        // ---- tunables (luminance budget: GameApp's LuminanceBudget)
        private const float SpaceSunCoreMin = 1.8f, SpaceSunCoreMax = 2.4f;   // HDR, the sun's 1.8..2.4 (x0.45 close up: SunResolved)
        private const float SpaceSunTint = 0.55f;                              // how far the blackbody colour is pulled to the kind's palette colour
        private const float SpaceSunGlow = 0.28f;                              // the corona's glow halo, at most ~0.3: bloom adds a little
        private const float SpaceSunGlowFallback = 0.8f;                       // today's glow, with the old sun
        private const float SpaceGranule = 18f;
        private const float SpaceOrbitBase = 0.08f, SpaceOrbitPeak = 0.35f;    // alpha round the loop and just behind the world
        private const float SpaceOrbitRefAlpha = 0.16f;                        // the alpha WorldView passes for a world's orbit
        private const float SpaceOrbitFadeNear = 25f, SpaceOrbitFadeFar = 80f, SpaceOrbitFarAlpha = 0.45f;   // view depth: full to 0.45
        // View depth at which an orbit line is gone and from which it is whole. A line 0.035 wide
        // is about 70 px on a 1920-high screen at depth 1 (the band that crossed the colony
        // close-up); the system view never comes nearer than about 6, the station view about 3.
        private const float SpaceOrbitNearHidden = 1.2f, SpaceOrbitNearFull = 3f;
        // Render queues that keep each kind of transparent space object together, so the
        // transparent pass does not switch shaders back and forth between them (each switch is a
        // SetPass call): the sky's star sprites first, then the orbit lines, then everything else
        // at 3000 (corona, atmospheres, glows), then the engine trails (WorldView.Polish).
        private const int SpaceStarQueue = 2980, SpaceOrbitQueue = 2990;
        private const float SpaceOrbitEdgeSoft = 0.02f;                        // LongOrbit/Unlit _EdgeSoft: crisp, one-pixel edge
        private const float SpaceHeroTwinkle = 0.03f;
        private const float SpaceMidFollow = 0.95f;
        private const int SpaceMidSeed = 7;
        private const int SpaceWarmSlot = 16;   // the warm-up grid row after the seam's and the other tracks' objects

        private static readonly int SpaceSeedId = Shader.PropertyToID("_Seed");
        private static readonly int SpaceGranuleId = Shader.PropertyToID("_Granule");
        private static readonly int SpaceLimbId = Shader.PropertyToID("_Limb");
        private static readonly int SpaceSizeScaleId = Shader.PropertyToID("_SizeScale");
        private static readonly int SpaceMinPixelsId = Shader.PropertyToID("_MinPixels");
        private static readonly int SpaceTwinkleId = Shader.PropertyToID("_Twinkle");
        private static readonly int SpaceSpikeLengthId = Shader.PropertyToID("_SpikeLength");
        private static readonly int SpaceCameraFollowId = Shader.PropertyToID("_CameraFollow");
        private static readonly int SpaceEdgeSoftId = Shader.PropertyToID("_EdgeSoft");
        private static readonly int SpaceDepthFadeId = Shader.PropertyToID("_DepthFade");
        private static readonly int SpaceFarAlphaId = Shader.PropertyToID("_FarAlpha");

        /// <summary>One orbit line and what it follows: the k-th world of the system, or the station (-1).</summary>
        private sealed class SpaceOrbitTail
        {
            public LineRenderer Line;
            public int Body;
            public float Radius;
        }

        private SpaceResources _spaceRes;
        private Material _spaceHeroMat, _spaceMidMat, _spaceStarMat, _spaceGlowMat, _spaceSunFallbackMat, _spaceOrbitMat;
        private GameObject _spaceMidObject;
        private readonly List<SpaceMeshes.SpriteStar> _spaceSprites = new List<SpaceMeshes.SpriteStar>();
        private long _spaceHeroSeed;
        private bool _spaceHeroBuilt;
        private readonly List<SpaceOrbitTail> _spaceOrbits = new List<SpaceOrbitTail>();
        private int _spaceOrbitBodies;

        /// <summary>A shader by its Resources name, else by its shader name; null when missing or unsupported here.</summary>
        private static Shader SpaceShader(string resourceName, string shaderName)
        {
            Shader shader = null;
            try
            {
                shader = Resources.Load<Shader>(resourceName);
                if (shader == null) shader = Shader.Find(shaderName);
            }
            catch (Exception) { shader = null; }
            return shader != null && shader.isSupported ? shader : null;
        }

        /// <summary>The holder of the run-time sky cubes and star meshes, on a child of this view (made once).</summary>
        private SpaceResources SpaceRes()
        {
            if (_spaceRes == null)
            {
                var go = new GameObject("Space resources");
                go.transform.SetParent(transform, false);
                _spaceRes = go.AddComponent<SpaceResources>();
            }
            return _spaceRes;
        }

        /// <summary>The background star field (Init, before InitSky). It follows the camera in UpdateWorld.</summary>
        private Transform BuildStarField()
        {
            Blackbody.Bind();   // the LUT the star shaders read, bound before anything draws
            var spriteShader = SpaceShader("LongOrbitStarSprite", "LongOrbit/StarSprite");
            if (spriteShader != null)
            {
                GameObject root = null;
                try
                {
                    var res = SpaceRes();
                    root = new GameObject("Stars");
                    root.transform.SetParent(transform, false);

                    _spaceHeroMat = new Material(spriteShader) { name = "Hero stars", renderQueue = SpaceStarQueue };
                    _spaceHeroMat.SetFloat(SpaceSizeScaleId, 1f);
                    _spaceHeroMat.SetFloat(SpaceMinPixelsId, 1.5f);
                    _spaceHeroMat.SetFloat(SpaceTwinkleId, SpaceHeroTwinkle);
                    _spaceHeroMat.SetFloat(SpaceSpikeLengthId, 1f);
                    _spaceHeroMat.SetFloat(IntensityId, 1f);
                    _spaceHeroMat.SetFloat(SpaceCameraFollowId, 1f);
                    res.HeroMesh = SpaceMeshes.NewSpriteMesh("Hero stars");
                    NewObject("Hero stars", root.transform, res.HeroMesh, _spaceHeroMat);
                    bool galaxy = _app.GalaxyOpen;
                    RebuildHeroStars(SpaceSkySeed(galaxy), galaxy);   // WorldView.Polish

                    // One-pixel points: no spikes, no halo. Held at the 1.5 px minimum like the hero
                    // and galaxy stars, so the core (sigma about 0.53 px) is sampled stably by the
                    // pixel centres as the layer drifts; a smaller one would flicker sub-pixel.
                    _spaceMidMat = new Material(spriteShader) { name = "Mid-depth stars", renderQueue = SpaceStarQueue };
                    _spaceMidMat.SetFloat(SpaceSizeScaleId, 1f);
                    _spaceMidMat.SetFloat(SpaceMinPixelsId, 1.5f);
                    _spaceMidMat.SetFloat(SpaceTwinkleId, SpaceHeroTwinkle);
                    _spaceMidMat.SetFloat(SpaceSpikeLengthId, 0f);
                    _spaceMidMat.SetFloat(IntensityId, 1f);
                    _spaceMidMat.SetFloat(SpaceCameraFollowId, SpaceMidFollow);
                    res.MidMesh = SpaceMeshes.NewSpriteMesh("Mid-depth stars");
                    SpaceMeshes.MidStars(_spaceSprites, SpaceMidSeed);
                    SpaceMeshes.FillSprites(res.MidMesh, _spaceSprites, SpaceMeshes.MidDistance + 20f);
                    _spaceMidObject = NewObject("Mid-depth stars", root.transform, res.MidMesh, _spaceMidMat);
                    _spaceMidObject.SetActive(Settings.Quality != GraphicsQuality.Low);   // High only
                    return root.transform;
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[LongOrbit] star sprites unavailable, drawing the old star field: " + e.Message);
                    if (root != null) Destroy(root);
                    _spaceHeroMat = null;
                    _spaceMidMat = null;
                    _spaceMidObject = null;
                    _spaceHeroBuilt = false;
                }
            }
            var stars = NewObject("Stars", null, MeshFactory.StarField(7, _app.SkyMaterial == null), Additive(Color.white, 1.4f, 2.5f));
            return stars.transform;
        }

        /// <summary>Re-seeds the hero stars for a sky (system or galaxy map): placed round the view that sky opens on.</summary>
        private void RebuildHeroStars(long skySeed, bool galaxy)
        {
            if (_spaceRes == null || _spaceRes.HeroMesh == null) return;
            _spaceHeroSeed = skySeed;
            _spaceHeroBuilt = true;
            // The camera's opening views: the system at pitch 46, yaw 20; the galaxy map at pitch 62, yaw 0.
            Vector3 view = galaxy ? Quaternion.Euler(62f, 0f, 0f) * Vector3.forward : Quaternion.Euler(46f, 20f, 0f) * Vector3.forward;
            SpaceMeshes.HeroStars(_spaceSprites, skySeed, view);
            SpaceMeshes.FillSprites(_spaceRes.HeroMesh, _spaceSprites, SpaceMeshes.HeroDistance + 60f);
        }

        /// <summary>Shows the mid-depth layer on High only.</summary>
        private void ApplySpaceStarQuality(GraphicsQuality quality)
        {
            if (_spaceMidObject != null) _spaceMidObject.SetActive(quality != GraphicsQuality.Low);
        }

        /// <summary>The system's star, its glow billboard and its corona, under the system root (Rebuild).</summary>
        private void BuildStar(Color starColor)
        {
            _spaceOrbits.Clear();
            _spaceOrbitBodies = 0;

            // The star's temperature: its kind's, with a jitter seeded by the system.
            var rng = new System.Random(SpaceSeedInt(SpaceSkySeedFor(_app.Game.State.UniverseSeed, _builtSystem, false)) ^ 0x2545F491);
            int kind = _app.Game.GetSystem(_builtSystem).Layout.StarKind;
            // Linear, max channel 1. A 5800 K blackbody is nearly white (1, 0.88, 0.83), which
            // ACES turns into a white blob; pulled part-way to the kind's palette colour (the one
            // the HUD names: yellow, orange, blue-white, red) the disc reads as that kind of star.
            Color blackbody = SpaceSunColour(Blackbody.ForKind(kind, (float)rng.NextDouble()), starColor);

            Material sunMat = null;
            var starShader = SpaceShader("LongOrbitStar", "LongOrbit/Star");
            if (starShader != null)
            {
                try
                {
                    if (_spaceStarMat == null || _spaceStarMat.shader != starShader) _spaceStarMat = new Material(starShader) { name = "Star" };
                    ApplySunLook(_spaceStarMat, blackbody, rng);
                    sunMat = _spaceStarMat;
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[LongOrbit] star shader unavailable, drawing the old star: " + e.Message);
                    sunMat = null;
                }
            }
            bool hdrSun = sunMat != null;
            if (!hdrSun)
            {
                if (_spaceSunFallbackMat != null) Destroy(_spaceSunFallbackMat);
                _spaceSunFallbackMat = new Material(_app.PlanetMaterial);
                PlanetLook.ApplyStar(_spaceSunFallbackMat, starColor);
                sunMat = _spaceSunFallbackMat;
            }
            var sun = NewObject("Star", _root, MeshFactory.SmoothSphere(4), sunMat);
            sun.transform.localScale = Vector3.one * StarRadius;

            // Additive() and BuildCorona set colours with SetColor, which reads them as sRGB in this
            // linear project: the star colour (linear) goes in as its gamma value.
            Color shown = hdrSun ? blackbody.gamma : starColor;
            if (_spaceGlowMat != null) Destroy(_spaceGlowMat);
            _spaceGlowMat = null;
            // With the star shader and a corona, the corona quad draws the glow too (_Halo): the
            // "StarGlow" object stays (WorldView turns and hides it) but has nothing to draw.
            bool foldGlow = hdrSun && _app.CoronaMaterial != null;
            if (foldGlow)
                _sunGlow = NewObject("StarGlow", _root, null, null).transform;
            else
            {
                _spaceGlowMat = Additive(shown, hdrSun ? SpaceSunGlow : SpaceSunGlowFallback, 2.4f);
                _sunGlow = NewObject("StarGlow", _root, MeshFactory.GlowQuad(), _spaceGlowMat).transform;
                _sunGlow.localScale = Vector3.one * 7.5f;
            }
            BuildCorona(shown, foldGlow ? SpaceSunGlow : 0f);   // WorldView.Polish
        }

        /// <summary>
        /// The star's display colour (linear, max channel 1): its blackbody colour pulled
        /// <see cref="SpaceSunTint"/> of the way to its kind's palette colour (gamma, as WorldView's
        /// StarColors are written).
        /// </summary>
        private static Color SpaceSunColour(Color blackbody, Color kindGamma)
        {
            Color c = Color.Lerp(blackbody, kindGamma.linear, SpaceSunTint);
            float m = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
            return m > 0f ? new Color(c.r / m, c.g / m, c.b / m, 1f) : Color.white;
        }

        /// <summary>The LongOrbit/Star properties for this system's star.</summary>
        private void ApplySunLook(Material mat, Color blackbody, System.Random rng)
        {
            // Linear values: SetVector, not SetColor (which would gamma-decode them).
            mat.SetVector(BaseColorId, new Vector4(blackbody.r, blackbody.g, blackbody.b, 1f));
            mat.SetFloat(IntensityId, Mathf.Lerp(SpaceSunCoreMin, SpaceSunCoreMax, (float)rng.NextDouble()));
            mat.SetVector(SpaceSeedId, new Vector4((float)rng.NextDouble() * 50f, (float)rng.NextDouble() * 50f, (float)rng.NextDouble() * 50f, rng.Next(0, 5)));
            mat.SetFloat(SpaceGranuleId, SpaceGranule * Mathf.Lerp(0.85f, 1.15f, (float)rng.NextDouble()));
            mat.SetVector(SpaceLimbId, new Vector4(0.6f, 0.2f, 0f, 0f));
            mat.SetFloat(PhaseId, _coronaPhase);
        }

        /// <summary>
        /// A circular orbit line of <paramref name="points"/> points around the star, under the system
        /// root (Rebuild). Drawn as a comet tail: point 0 sits at the world and the loop runs backwards
        /// from it, so the static alpha gradient (peak at the start) trails the world once UpdateSky
        /// turns the line to the world's angle.
        /// </summary>
        private LineRenderer BuildOrbitLine(string name, float width, Color color, int points, float radius)
        {
            var orbit = NewLine(name, _root, width, color, true);
            orbit.useWorldSpace = false;   // the line turns with its transform
            var mat = SpaceOrbitMaterial();
            if (mat != null) orbit.sharedMaterial = mat;
            orbit.positionCount = points;
            for (int i = 0; i < points; i++)
            {
                float a = -Mathf.PI * 2f * i / (float)points;
                orbit.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, 0, Mathf.Sin(a) * radius));
            }
            orbit.colorGradient = SpaceOrbitGradient(color);
            bool station = name == "Orbit Station";
            _spaceOrbits.Add(new SpaceOrbitTail { Line = orbit, Body = station ? -1 : _spaceOrbitBodies++, Radius = radius });
            return orbit;
        }

        /// <summary>
        /// The orbit lines' own copy of the line material, in a render queue of its own (all the
        /// lines draw one after another). With the new LongOrbit/Unlit (it has _Scroll) its
        /// _EdgeSoft turns on the analytic edge anti-aliasing; the old shader would only thin the
        /// lines, so there it stays off. A small value (not 1, the soft triangle profile) keeps the
        /// line crisp: full alpha inside, a one-pixel coverage edge. _DepthFade hides a line where
        /// it passes by the camera and dims it far away (per vertex, so no property blocks).
        /// </summary>
        private Material SpaceOrbitMaterial()
        {
            if (_spaceOrbitMat != null) return _spaceOrbitMat;
            if (_app.AlphaMaterial == null) return null;
            _spaceOrbitMat = new Material(_app.AlphaMaterial) { name = "Orbit lines", renderQueue = SpaceOrbitQueue };
            if (_spaceOrbitMat.HasProperty("_Scroll")) _spaceOrbitMat.SetFloat(SpaceEdgeSoftId, SpaceOrbitEdgeSoft);
            if (_spaceOrbitMat.HasProperty(SpaceDepthFadeId))
            {
                _spaceOrbitMat.SetVector(SpaceDepthFadeId, new Vector4(SpaceOrbitNearHidden, SpaceOrbitNearFull, SpaceOrbitFadeNear, SpaceOrbitFadeFar));
                _spaceOrbitMat.SetFloat(SpaceFarAlphaId, SpaceOrbitFarAlpha);
            }
            return _spaceOrbitMat;
        }

        /// <summary>The comet tail: base 0.08 round the loop, rising to 0.35 just behind the world (scaled by the colour's alpha).</summary>
        private static Gradient SpaceOrbitGradient(Color color)
        {
            float k = color.a / SpaceOrbitRefAlpha;
            float peak = SpaceOrbitPeak * k, mid = Mathf.Lerp(SpaceOrbitBase, SpaceOrbitPeak, 0.4f) * k, low = Mathf.Lerp(SpaceOrbitBase, SpaceOrbitPeak, 0.12f) * k, base0 = SpaceOrbitBase * k;
            var c = new Color(color.r, color.g, color.b, 1f);
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(c, 0f), new GradientColorKey(c, 1f) },
                new[] { new GradientAlphaKey(peak, 0f), new GradientAlphaKey(mid, 0.05f), new GradientAlphaKey(low, 0.16f), new GradientAlphaKey(base0, 0.35f), new GradientAlphaKey(base0, 1f) });
            return g;
        }

        /// <summary>
        /// Per frame from UpdateSky in the system view: turns each orbit so its tail trails its world
        /// (or the station). The fades with distance are the line shader's (_DepthFade). No allocation.
        /// </summary>
        private void UpdateSpaceOrbits(Camera cam)
        {
            if (_spaceOrbits.Count == 0 || cam == null) return;
            double seconds = SystemSeconds();
            for (int i = 0; i < _spaceOrbits.Count; i++)
            {
                var tail = _spaceOrbits[i];
                if (tail.Line == null) continue;
                // In a planet close-up the camera sits near the orbit plane, where an orbit ring
                // seen edge-on reads as a beam across the view: the rings belong to the overview.
                bool overview = _app.FocusedBody < 0;
                if (tail.Line.enabled != overview) tail.Line.enabled = overview;
                if (!overview) continue;
                Vector3 p;
                if (tail.Body >= 0)
                {
                    if (tail.Body >= _bodies.Count) continue;
                    p = OrbitPosition(_bodies[tail.Body].Layout, seconds);
                }
                else
                {
                    if (_station == null) continue;
                    p = StationPosition(seconds);
                }
                // Euler y = -angle takes the line's local angle 0 to the world's angle.
                float deg = Mathf.Atan2(p.z, p.x) * Mathf.Rad2Deg;
                tail.Line.transform.localRotation = Quaternion.Euler(0f, -deg, 0f);
            }
        }

        // ------------------------------------------------------------------ warm-up

        /// <summary>
        /// The space look's warm-up objects, in front of the camera under the loading screen: a star
        /// sphere, a star sprite (the real sprite layout), and a quad each with the galaxy map's lane
        /// and disc shaders, each in its real mesh's vertex layout (a pipeline state is per layout). Whatever is missing is skipped. Their materials go into
        /// <paramref name="mats"/>, so EndWarmup removes them; the meshes are shared and kept.
        /// The sky and the star field are not here: they are drawn in the first held frame.
        /// </summary>
        partial void WarmSpace(Transform root, List<Material> mats)
        {
            try
            {
                int slot = SpaceWarmSlot;
                var star = SpaceShader("LongOrbitStar", "LongOrbit/Star");
                if (star != null)
                {
                    var m = new Material(star);
                    mats.Add(m);
                    ApplySunLook(m, Blackbody.ForKind(0, 0.5f), new System.Random(1));
                    Place(NewObject("Star", root, MeshFactory.SmoothSphere(4), m).transform, slot++);
                }
                var sprite = SpaceShader("LongOrbitStarSprite", "LongOrbit/StarSprite");
                if (sprite != null)
                {
                    var m = new Material(sprite);
                    mats.Add(m);
                    Place(NewObject("Star sprite", root, SpaceMeshes.WarmSprite(), m).transform, slot++);
                }
                var lane = SpaceShader("LongOrbitLane", "LongOrbit/Lane");
                if (lane != null)
                {
                    var m = new Material(lane);
                    mats.Add(m);
                    Place(NewObject("Lane", root, SpaceMeshes.WarmLane(), m).transform, slot++);
                }
                var disc = SpaceShader("LongOrbitGalaxyDisc", "LongOrbit/GalaxyDisc");
                if (disc != null)
                {
                    var m = new Material(disc);
                    mats.Add(m);
                    Place(NewObject("Galaxy disc", root, SpaceMeshes.WarmDisc(), m).transform, slot++);
                    // Pass 1 ("Bake") is never drawn by URP, only blitted when the galaxy map first
                    // opens; one blit into a tiny target here compiles it under the loading screen.
                    if (m.passCount > 1)
                    {
                        var rt = RenderTexture.GetTemporary(8, 8, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
                        var active = RenderTexture.active;
                        Graphics.Blit(null, rt, m, 1);
                        RenderTexture.active = active;
                        RenderTexture.ReleaseTemporary(rt);
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[LongOrbit] space warm-up skipped: " + e.Message);
            }
        }

        // ------------------------------------------------------------------ era sky (v0.31.0)
        //
        // The traffic lanes the eras reveal (WorldView.Era): rings round the star drawn with NewLine
        // and the orbit lines' own material (SpaceOrbitMaterial), not BuildOrbitLine, so they are not
        // comet tails and add no SetPass call. They lie outside the era-1 home framing, so the wider
        // camera of the new era is what brings them into view.
        //   era 2 (Harbour): a dashed lane at 1.6x the station's orbit, alpha 0.18
        //   era 3 (Citadel): a second, solid lane at 2.2x, alpha 0.22, with three hauler silhouettes
        //                    on it (the far hauler mesh in the shared ship material)
        // Era 4's beacon is part of the station's tier 5 mesh, and its ring is on the galaxy map.
        // Each fades in through its line alpha or its scale during a pull-back (EraElementAlpha).

        private const float EraLaneHarbour = 1.6f, EraLaneCitadel = 2.2f;
        private const float EraLaneHarbourAlpha = 0.18f, EraLaneCitadelAlpha = 0.22f;
        private const int EraLaneDashes = 28, EraLanePoints = 96;
        private const float EraLaneWidth = 0.03f, EraLaneHeight = 0.25f;
        /// <summary>Seconds a lane silhouette takes round the Citadel lane.</summary>
        private const double EraLaneLapSeconds = 260.0;
        private static readonly Color EraLaneColor = new Color(0.35f, 0.95f, 0.9f, 1f);

        private Transform _eraSky;
        private readonly List<LineRenderer> _eraHarbourDashes = new List<LineRenderer>();
        private LineRenderer _eraCitadelLane;
        private readonly Transform[] _eraLaneShips = new Transform[3];
        private float _eraHarbourShown = -1f, _eraCitadelShown = -1f;

        /// <summary>For the scripted checks: the alpha the Harbour lane and the Citadel lane are drawn at now (0 hidden).</summary>
        public Vector2 EraLaneAlphas { get { return new Vector2(Mathf.Max(0f, _eraHarbourShown), Mathf.Max(0f, _eraCitadelShown)); } }

        /// <summary>Builds the era lanes under the system root (Rebuild, home system only); they start hidden.</summary>
        private void BuildEraSky()
        {
            _eraHarbourDashes.Clear();
            _eraHarbourShown = -1f;
            _eraCitadelShown = -1f;
            _eraSky = new GameObject("Era lanes").transform;
            _eraSky.SetParent(_root, false);
            var mat = SpaceOrbitMaterial();

            float r2 = StationOrbit * EraLaneHarbour;
            for (int d = 0; d < EraLaneDashes; d++)
            {
                var dash = NewLine("Harbour lane", _eraSky, EraLaneWidth, EraLaneColor, false);
                dash.useWorldSpace = false;
                if (mat != null) dash.sharedMaterial = mat;
                const int points = 4;
                dash.positionCount = points;
                float a0 = Mathf.PI * 2f * d / EraLaneDashes, span = Mathf.PI * 2f / EraLaneDashes * 0.55f;
                for (int i = 0; i < points; i++)
                {
                    float a = a0 + span * i / (points - 1);
                    dash.SetPosition(i, new Vector3(Mathf.Cos(a) * r2, EraLaneHeight, Mathf.Sin(a) * r2));
                }
                _eraHarbourDashes.Add(dash);
            }

            float r3 = StationOrbit * EraLaneCitadel;
            _eraCitadelLane = NewLine("Citadel lane", _eraSky, EraLaneWidth * 1.15f, EraLaneColor, true);
            _eraCitadelLane.useWorldSpace = false;
            if (mat != null) _eraCitadelLane.sharedMaterial = mat;
            _eraCitadelLane.positionCount = EraLanePoints;
            for (int i = 0; i < EraLanePoints; i++)
            {
                float a = Mathf.PI * 2f * i / EraLanePoints;
                _eraCitadelLane.SetPosition(i, new Vector3(Mathf.Cos(a) * r3, EraLaneHeight, Mathf.Sin(a) * r3));
            }
            for (int k = 0; k < _eraLaneShips.Length; k++)
                _eraLaneShips[k] = NewObject("Lane hauler", _eraSky, MeshFactory.Ship(ShipRole.Hauler, true), _shipMat).transform;
            UpdateEraSky(SystemSeconds());
        }

        /// <summary>Per frame in the system view: each lane's alpha (or the silhouettes' scale) from the era drawn, the silhouettes' places.</summary>
        private void UpdateEraSky(double seconds)
        {
            if (_eraSky == null) return;
            bool overview = _app.FocusedBody < 0;
            float harbour = overview ? EraElementAlpha(2) * EraLaneHarbourAlpha : 0f;
            float citadel = overview ? EraElementAlpha(3) : 0f;
            if (harbour != _eraHarbourShown)
            {
                _eraHarbourShown = harbour;
                var c = new Color(EraLaneColor.r, EraLaneColor.g, EraLaneColor.b, harbour);
                foreach (var dash in _eraHarbourDashes)
                {
                    dash.enabled = harbour > 0f;
                    dash.startColor = c;
                    dash.endColor = c;
                }
            }
            float citadelAlpha = citadel * EraLaneCitadelAlpha;
            if (citadelAlpha != _eraCitadelShown)
            {
                _eraCitadelShown = citadelAlpha;
                var c = new Color(EraLaneColor.r, EraLaneColor.g, EraLaneColor.b, citadelAlpha);
                _eraCitadelLane.enabled = citadelAlpha > 0f;
                _eraCitadelLane.startColor = c;
                _eraCitadelLane.endColor = c;
            }
            float r3 = StationOrbit * EraLaneCitadel;
            for (int k = 0; k < _eraLaneShips.Length; k++)
            {
                var ship = _eraLaneShips[k];
                bool shown = citadel > 0f;
                if (ship.gameObject.activeSelf != shown) ship.gameObject.SetActive(shown);
                if (!shown) continue;
                double turns = seconds / EraLaneLapSeconds + k / 3.0;
                float a = (float)((turns - System.Math.Floor(turns)) * System.Math.PI * 2.0);
                var p = new Vector3(Mathf.Cos(a) * r3, EraLaneHeight, Mathf.Sin(a) * r3);
                ship.position = p;
                ship.rotation = Quaternion.LookRotation(new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a)), Vector3.up);
                ship.localScale = Vector3.one * (0.52f * citadel);
            }
        }
    }
}
