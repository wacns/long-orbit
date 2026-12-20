using LongOrbit.Core;
using UnityEngine;

namespace LongOrbit.Client
{
    /// <summary>
    /// Visual polish layered on the system view and the galaxy map: the procedural nebula sky, the
    /// star's animated corona, engine trails and night-side city lights. All of it is presentation,
    /// all of it is generated (shaders and code, no textures), and none of it allocates per frame.
    /// Tunables are gathered at the top of this file.
    /// </summary>
    public sealed partial class WorldView
    {
        // ---- tunables
        private const float SkyRadius = 800f;              // inside the camera's 1200 far clip
        private const float SkyOctavesHigh = 4f, SkyOctavesLow = 2f;

        private const float StarRadius = 1.15f;            // the star sphere's scale in Rebuild (unit mesh)
        private const float CoronaSize = 5.6f;             // quad edge length; the rays fill the ring outside the limb
        private const float CoronaRayLength = 0.16f;       // in quad half-sizes
        private const float CoronaIntensity = 0.95f;
        private const float CoronaFlicker = 0.06f;
        private const float CoronaPhaseWrap = 10000f;      // seconds; the pattern jumps once per wrap

        // System-view trails (TrailRenderer): the length is kept roughly constant by deriving the
        // trail's lifetime from the ship's speed, so slow idle-game ships still show a trail.
        // Galaxy jump scouts crawl (minutes per lane), so theirs is a streak drawn along the known
        // flight path instead, full length at once. Lengths and widths in world units.
        private const float TrailLengthSystem = 0.9f, TrailLengthGalaxy = 1.8f;
        private const float TrailWidthScout = 0.085f, TrailWidthHauler = 0.12f, TrailWidthJump = 0.2f;
        private const float TrailLowLength = 0.55f, TrailLowWidth = 0.65f;   // Low quality multipliers
        private const float TrailMinTime = 0.25f, TrailMaxTime = 14f;
        private const int StreakPoints = 8;
        private const float TrailJump = 1.5f;              // a per-frame move longer than this is a jump, not flight
        private const float TrailIntensity = 1.4f;
        private static readonly Color TrailScout = new Color(0.37f, 0.94f, 0.9f, 1f);
        private static readonly Color TrailHauler = new Color(1f, 0.68f, 0.24f, 1f);

        private static readonly int PhaseId = Shader.PropertyToID("_Phase");
        private static readonly int OctavesId = Shader.PropertyToID("_Octaves");
        private static readonly int CityLightsId = Shader.PropertyToID("_CityLights");
        private static readonly int CityDirId = Shader.PropertyToID("_CityDir");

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

        // ------------------------------------------------------------------ sky

        /// <summary>Creates the sky sphere beside the star field. Without the sky material the old nebula quads stand in.</summary>
        private void InitSky()
        {
            if (_app.SkyMaterial == null) return;
            _skyMat = new Material(_app.SkyMaterial);
            var sky = NewObject("Sky", null, MeshFactory.SmoothSphere(2), _skyMat);
            _sky = sky.transform;
            _sky.localScale = Vector3.one * SkyRadius;
        }

        /// <summary>Keeps the sky centred on the camera, so only the view direction matters, and follows the seed and quality.</summary>
        private void UpdateSky(Camera cam)
        {
            if (_sky == null) return;
            _sky.position = cam.transform.position;
            long seed = _app.Game.State.UniverseSeed;
            if (!_skySeeded || seed != _skySeed)
            {
                _skySeeded = true;
                _skySeed = seed;
                ApplySkySeed(seed);
            }
            var quality = Settings.Quality;
            if (quality != _skyQuality)
            {
                _skyQuality = quality;
                _skyMat.SetFloat(OctavesId, quality == GraphicsQuality.Low ? SkyOctavesLow : SkyOctavesHigh);
            }
        }

        /// <summary>Lays the nebula out from the universe seed: noise offset, band tilt and the bright cores.</summary>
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

        /// <summary>Adds the corona quad to a freshly built system. One material instance is reused across rebuilds.</summary>
        private void BuildCorona(Color starColor)
        {
            _corona = null;
            if (_app.CoronaMaterial == null) return;
            if (_coronaMat == null) _coronaMat = new Material(_app.CoronaMaterial);
            _coronaMat.SetColor("_BaseColor", starColor);
            _coronaMat.SetColor("_HotColor", Color.Lerp(starColor, Color.white, 0.7f));
            _coronaMat.SetFloat("_Inner", StarRadius / (CoronaSize * 0.5f));
            _coronaMat.SetFloat("_RayLength", CoronaRayLength);
            _coronaMat.SetFloat("_Intensity", CoronaIntensity);
            _coronaMat.SetFloat("_Flicker", CoronaFlicker);
            _coronaMat.SetFloat("_Seed", _builtSystem * 3.7f % 50f);
            _corona = NewObject("StarCorona", _root, MeshFactory.GlowQuad(), _coronaMat).transform;
            _corona.localScale = Vector3.one * CoronaSize;
        }

        /// <summary>Faces the corona to the camera and advances its animation; Reduced motion holds it still.</summary>
        private void UpdateCorona(Camera cam, bool show)
        {
            if (_corona == null) return;
            if (_corona.gameObject.activeSelf != show) _corona.gameObject.SetActive(show);
            if (!show) return;
            // Face the camera position (not just its rotation), so the limb ring stays matched to the
            // sphere's silhouette away from the screen centre.
            _corona.rotation = Quaternion.LookRotation(_corona.position - cam.transform.position, cam.transform.up);
            if (!Settings.ReducedMotion) _coronaPhase = (_coronaPhase + Time.unscaledDeltaTime) % CoronaPhaseWrap;
            _coronaMat.SetFloat(PhaseId, _coronaPhase);
        }

        // ------------------------------------------------------------------ engine trails

        /// <summary>An additive trail behind a ship's engines, off until the ship flies somewhere.</summary>
        /// <summary>Shared additive material, taper and colour ramps for every trail and streak; made once.</summary>
        private void EnsureTrailAssets()
        {
            if (_trailMat != null) return;
            _trailMat = new Material(_app.AdditiveMaterial);
            _trailMat.SetFloat("_Intensity", TrailIntensity);
            _trailMat.SetFloat("_Soft", 0f);
            _trailMat.SetFloat("_EdgeSoft", 1f);
            _trailTaper = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.15f));
            _scoutGradient = TrailGradient(TrailScout);
            _haulerGradient = TrailGradient(TrailHauler);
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
            tr.textureMode = LineTextureMode.Stretch;
            tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tr.receiveShadows = false;
            tr.generateLightingData = false;
            tr.autodestruct = false;
            tr.emitting = false;
            return new TrailState { Trail = tr, Width = width, Length = length };
        }

        private static Gradient TrailGradient(Color c)
        {
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.Lerp(c, Color.white, 0.35f), 0f), new GradientColorKey(c, 0.3f), new GradientColorKey(c, 1f) },
                new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0.45f, 0.4f), new GradientAlphaKey(0f, 1f) });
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
            float length = t.Length * (low ? TrailLowLength : 1f);
            tr.time = Mathf.Clamp(length / Mathf.Max(t.Speed, 0.01f), TrailMinTime, TrailMaxTime);
            tr.widthMultiplier = t.Width * (low ? TrailLowWidth : 1f);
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
            float want = colony == null ? 0f : colony.Tier >= 3 ? 1.0f : colony.Tier == 2 ? 0.8f : 0.6f;
            if (want == bv.CityShown) return;
            bv.CityShown = want;
            float spreadDeg = colony == null ? 20f : colony.Tier >= 3 ? 40f : colony.Tier == 2 ? 28f : 18f;
            Vector3 d = bv.ColonyDir;
            bv.Mat.SetVector(CityDirId, new Vector4(d.x, d.y, d.z, Mathf.Cos(spreadDeg * Mathf.Deg2Rad)));
            bv.Mat.SetFloat(CityLightsId, want);
        }
    }
}
