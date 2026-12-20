using System.Collections.Generic;
using LongOrbit.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace LongOrbit.Client
{
    /// <summary>
    /// The galaxy map's drawn look (WorldView.Galaxy), when its three shaders are there:
    ///
    ///  - every star as one camera-facing sprite in ONE mesh (LongOrbit/StarSprite): a hot core, a
    ///    halo tinted by the star's blackbody colour and diffraction spikes. The state is shape-coded:
    ///    open stars are the biggest with 6 spikes, charted ones have 4, uncharted ones none and are dim;
    ///  - every jump lane in ONE mesh (LongOrbit/Lane): open lanes solid with travelling pulses,
    ///    lanes to charted stars dashed, the rest faint, and sector gates a braided double strand;
    ///  - under the stars, a spiral galaxy disc per sector (LongOrbit/GalaxyDisc), baked once per seed
    ///    into a RenderTexture and brightened where the player has explored (a 64x64 mask).
    ///
    /// It lives on the galaxy root, so destroying the map (a rebuild or a teardown) frees the render
    /// texture, the mask, the meshes and the materials. With any shader missing or unsupported,
    /// <see cref="Create"/> returns null and the map keeps its spheres and line renderers.
    /// Nothing here allocates per frame: vertex data is changed in place and uploaded only on change.
    /// </summary>
    public sealed class GalaxyArt : MonoBehaviour
    {
        // ---- shaders (Shaders/Resources)
        private const string SpriteShaderName = "LongOrbitStarSprite";
        private const string DiscShaderName = "LongOrbitGalaxyDisc";
        private const string LaneShaderName = "LongOrbitLane";

        // ---- star colour: temperature by StarKind (yellow, orange, blue-white, red) times a seeded
        // jitter, as u on the global blackbody LUT (_LO_BlackbodyLut, bound by the system view).
        private static readonly float[] KindKelvin = { 5800f, 4400f, 11000f, 3200f };
        private const float KelvinJitterMin = 0.94f, KelvinJitterMax = 1.06f;
        private const float LutMinKelvin = 1600f, LutMaxKelvin = 40000f;

        // ---- star sprites, indexed by StarState (Uncharted, Charted, Open). Radius in map units is the
        // whole sprite (halo and spikes); the core is a small part of it. Core intensity is linear HDR.
        private static readonly float[] SpriteRadius = { 1.3f, 2.2f, 3.0f };
        private static readonly float[] SpriteCore = { 2f, 3.5f, 5f };
        private static readonly float[] SpriteHalo = { 0.35f, 0.7f, 1f };
        private static readonly float[] SpriteSpikes = { 0f, 4f, 6f };
        private static readonly Color32[] SpriteTint =
        {
            new Color32(200, 210, 240, 140), new Color32(255, 255, 255, 235), new Color32(255, 255, 255, 255),
        };
        private const float SpriteMinPixels = 1.5f, SpriteTwinkle = 0.03f;
        private const float StarBoundsPad = 12f;   // sprites grow to their pixel minimum when far away
        // The sprites keep about their screen size while zooming: _SizeScale = camera distance / the
        // map's opening distance, within these limits (so a zoom-in does not fill the screen with halos).
        private const float SpriteZoomReference = 74f, SpriteZoomMin = 0.35f, SpriteZoomMax = 1.5f;

        // ---- lanes: half widths in map units, colours (sRGB as the HUD's accents, alpha = opacity; SetLane
        // converts them to linear for the mesh) and patterns
        private const float LaneHalfFaint = 0.025f, LaneHalfCharted = 0.06f, LaneHalfOpen = 0.05f;
        private const float GateHalfFaint = 0.07f, GateHalf = 0.12f;
        private const float PatternFaint = 0f, PatternDashed = 1f, PatternOpen = 2f, PatternGate = 3f;
        private static readonly Color LaneOpen = new Color(0.37f, 0.94f, 0.9f, 0.55f);
        private static readonly Color LaneCharted = new Color(1f, 0.75f, 0.3f, 0.5f);
        private static readonly Color LaneFaint = new Color(0.7f, 0.75f, 1f, 0.07f);
        private static readonly Color GateOpen = new Color(0.72f, 0.5f, 1f, 0.75f);
        private static readonly Color GateCharted = new Color(0.78f, 0.45f, 1f, 0.6f);
        private static readonly Color GateFaint = new Color(0.7f, 0.5f, 1f, 0.25f);
        private const float FaintAlphaContrast = 0.2f, AlphaContrastGain = 1.3f;   // High contrast
        private const float LaneIntensity = 1.8f, LaneDashPeriod = 1.6f, LaneDashDuty = 0.56f;
        private const float LanePulsePeriod = 3.2f, LanePulseSpeed = 1.2f, GateBraidPeriod = 1.4f;

        // ---- galaxy disc: one quad per sector, under the lowest star (stars sit within +-1.5 of the plane
        // and within 22 of their sector centre; the baked disc fades out before the quad's edge).
        private const float DiscY = -2.4f, DiscHalf = 32f;
        private const float DiscBrightness = 0.6f, DiscUnexplored = 0.6f;   // shown at 0.36..0.6
        private const int DiscSizeHigh = 1024, DiscSizeLowMobile = 512;
        private const float DiscOctavesHigh = 7f, DiscOctavesLow = 5f;
        private const int DiscBakePass = 1;
        private const int DiscQueue = 2900, LaneQueue = 2950;   // before the star sprites
        private const int MaskSize = 64;
        private const float MaskRadius = 7f;   // explored glow around an open star, in map units

        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int MaskTexId = Shader.PropertyToID("_MaskTex");
        private static readonly int MaskRectId = Shader.PropertyToID("_MaskRect");
        private static readonly int OctavesId = Shader.PropertyToID("_Octaves");
        private static readonly int SizeScaleId = Shader.PropertyToID("_SizeScale");

        private static readonly float[] CornerX = { -1f, 1f, 1f, -1f };
        private static readonly float[] CornerY = { -1f, -1f, 1f, 1f };

        private Shader _spriteShader, _discShader, _laneShader;
        private Material _spriteMat, _discMat, _laneMat;
        private Mesh _starMesh, _laneMesh, _discMesh;
        private RenderTexture _disc;
        private Texture2D _mask;
        private bool _maskSingle;
        private readonly List<GameObject> _renderers = new List<GameObject>();

        private List<Vector4> _starUv0, _starUv1, _laneUv1;
        private List<Color32> _starColors, _laneColors;
        private bool _starsDirty, _lanesDirty;

        private Vector3[] _starPos = new Vector3[0];
        private float[] _laneLength = new float[0];
        private Vector4 _maskRect;
        private byte[] _maskBytes;
        private readonly float[] _maskValues = new float[MaskSize * MaskSize];
        private int _maskOpen = -1;

        private int _discSize;
        private float _spriteScale = 1f;
        private GraphicsQuality _discQuality = (GraphicsQuality)(-1);
        private long _seed;

        /// <summary>
        /// The galaxy look on <paramref name="root"/>, or null when any of its shaders is missing or not
        /// supported here (the caller then keeps the plain look).
        /// </summary>
        public static GalaxyArt Create(Transform root)
        {
            var sprite = LoadShader(SpriteShaderName);
            var disc = LoadShader(DiscShaderName);
            var lane = LoadShader(LaneShaderName);
            if (sprite == null || disc == null || lane == null || root == null) return null;
            var art = root.gameObject.AddComponent<GalaxyArt>();
            art._spriteShader = sprite;
            art._discShader = disc;
            art._laneShader = lane;
            return art;
        }

        private static Shader LoadShader(string name)
        {
            var shader = Resources.Load<Shader>(name);
            return shader != null && shader.isSupported ? shader : null;
        }

        /// <summary>Stars (all hidden until <see cref="SetStar"/>), lanes (faint until <see cref="SetLane"/>) and the discs.</summary>
        public void Build(GalaxyMap map, long seed, float scale)
        {
            Release();
            _seed = seed;
            BuildStars(map, scale);
            BuildLanes(map);
            BuildDiscs(map, scale);
        }

        // ------------------------------------------------------------------ stars

        private void BuildStars(GalaxyMap map, float scale)
        {
            int n = map.Stars.Count;
            _starPos = new Vector3[n];
            var verts = new Vector3[n * 4];
            var tris = new int[n * 6];
            _starUv0 = new List<Vector4>(n * 4);
            _starUv1 = new List<Vector4>(n * 4);
            _starColors = new List<Color32>(n * 4);
            Vector3 min = Vector3.zero, max = Vector3.zero;
            for (int i = 0; i < n; i++)
            {
                var s = map.Stars[i];
                Vector3 p = new Vector3(s.X, s.Y, s.Z) * scale;
                _starPos[i] = p;
                if (i == 0) { min = p; max = p; } else { min = Vector3.Min(min, p); max = Vector3.Max(max, p); }
                float lut = LutU(KindKelvin[Mathf.Clamp(s.StarKind, 0, KindKelvin.Length - 1)] * Mathf.Lerp(KelvinJitterMin, KelvinJitterMax, Hash01(_seed, i, 11)));
                float phase = Hash01(_seed, i, 12);
                for (int c = 0; c < 4; c++)
                {
                    verts[i * 4 + c] = p;
                    _starUv0.Add(new Vector4(CornerX[c], CornerY[c], 0f, 0f));
                    _starUv1.Add(new Vector4(lut, 0f, 0f, phase));
                    _starColors.Add(new Color32(0, 0, 0, 0));
                }
                tris[i * 6 + 0] = i * 4 + 0; tris[i * 6 + 1] = i * 4 + 1; tris[i * 6 + 2] = i * 4 + 2;
                tris[i * 6 + 3] = i * 4 + 0; tris[i * 6 + 4] = i * 4 + 2; tris[i * 6 + 5] = i * 4 + 3;
            }
            _starMesh = new Mesh { name = "Galaxy star sprites" };
            if (verts.Length > 65000) _starMesh.indexFormat = IndexFormat.UInt32;
            _starMesh.MarkDynamic();
            _starMesh.SetVertices(verts);
            _starMesh.SetUVs(0, _starUv0);
            _starMesh.SetUVs(1, _starUv1);
            _starMesh.SetColors(_starColors);
            _starMesh.SetTriangles(tris, 0, false);
            // Every corner sits at its star's centre (the shader spreads it), so the bounds are set by hand.
            var bounds = new Bounds();
            bounds.SetMinMax(min - Vector3.one * StarBoundsPad, max + Vector3.one * StarBoundsPad);
            _starMesh.bounds = bounds;

            _spriteMat = new Material(_spriteShader) { name = "Galaxy star sprites" };
            _spriteMat.SetFloat("_SizeScale", _spriteScale);
            _spriteMat.SetFloat("_MinPixels", SpriteMinPixels);
            _spriteMat.SetFloat("_Twinkle", SpriteTwinkle);
            _spriteMat.SetFloat("_SpikeLength", 1f);
            _spriteMat.SetFloat("_Intensity", 1f);
            _spriteMat.SetFloat("_CameraFollow", 1f);
            NewRenderer("Star sprites", _starMesh, _spriteMat);
        }

        /// <summary>Restyles one star for its state; uploaded with the next <see cref="Tick"/>.</summary>
        public void SetStar(int index, StarState state)
        {
            if (_starUv0 == null || index < 0 || index * 4 + 3 >= _starUv0.Count) return;
            int s = Mathf.Clamp((int)state, 0, SpriteRadius.Length - 1);
            for (int c = 0; c < 4; c++)
            {
                int v = index * 4 + c;
                Vector4 a = _starUv0[v];
                a.z = SpriteRadius[s];
                a.w = SpriteSpikes[s];
                _starUv0[v] = a;
                Vector4 b = _starUv1[v];
                b.y = SpriteCore[s];
                b.z = SpriteHalo[s];
                _starUv1[v] = b;
                _starColors[v] = SpriteTint[s];
            }
            _starsDirty = true;
        }

        /// <summary>
        /// Per galaxy frame: scales the star sprites with the camera's distance, so a star keeps about
        /// its screen size (and its core stays a point) as the player zooms. Sets the material only on change.
        /// </summary>
        public void SetZoom(float cameraDistance)
        {
            float scale = Mathf.Clamp(cameraDistance / SpriteZoomReference, SpriteZoomMin, SpriteZoomMax);
            if (Mathf.Abs(scale - _spriteScale) < 0.005f) return;
            _spriteScale = scale;
            if (_spriteMat != null) _spriteMat.SetFloat(SizeScaleId, scale);
        }

        // ------------------------------------------------------------------ lanes

        private void BuildLanes(GalaxyMap map)
        {
            int n = map.Lanes.Count;
            _laneLength = new float[n];
            var verts = new Vector3[n * 4];
            var uv0 = new List<Vector4>(n * 4);
            var tris = new int[n * 6];
            _laneUv1 = new List<Vector4>(n * 4);
            _laneColors = new List<Color32>(n * 4);
            Vector3 min = Vector3.zero, max = Vector3.zero;
            for (int i = 0; i < n; i++)
            {
                int ia = map.Lanes[i][0], ib = map.Lanes[i][1];
                Vector3 a = StarAt(ia), b = StarAt(ib);
                float length = Vector3.Distance(a, b);
                _laneLength[i] = length;
                float phase = Hash01(_seed, i, 21);
                if (i == 0) { min = Vector3.Min(a, b); max = Vector3.Max(a, b); }
                else { min = Vector3.Min(min, Vector3.Min(a, b)); max = Vector3.Max(max, Vector3.Max(a, b)); }
                // TEXCOORD0: xyz the other end, w = side (-1/+1) at the lane's start, side x 2 at its end,
                // so the shader can keep the start-to-end direction (and the sides) the same at both ends.
                verts[i * 4 + 0] = a; uv0.Add(new Vector4(b.x, b.y, b.z, -1f));
                verts[i * 4 + 1] = a; uv0.Add(new Vector4(b.x, b.y, b.z, 1f));
                verts[i * 4 + 2] = b; uv0.Add(new Vector4(a.x, a.y, a.z, -2f));
                verts[i * 4 + 3] = b; uv0.Add(new Vector4(a.x, a.y, a.z, 2f));
                for (int c = 0; c < 4; c++)
                {
                    _laneUv1.Add(new Vector4(c < 2 ? 0f : length, LaneHalfFaint, PatternFaint, phase));
                    _laneColors.Add(new Color32(0, 0, 0, 0));
                }
                tris[i * 6 + 0] = i * 4 + 0; tris[i * 6 + 1] = i * 4 + 1; tris[i * 6 + 2] = i * 4 + 2;
                tris[i * 6 + 3] = i * 4 + 1; tris[i * 6 + 4] = i * 4 + 3; tris[i * 6 + 5] = i * 4 + 2;
            }
            _laneMesh = new Mesh { name = "Galaxy lanes" };
            if (verts.Length > 65000) _laneMesh.indexFormat = IndexFormat.UInt32;
            _laneMesh.MarkDynamic();
            _laneMesh.SetVertices(verts);
            _laneMesh.SetUVs(0, uv0);
            _laneMesh.SetUVs(1, _laneUv1);
            _laneMesh.SetColors(_laneColors);
            _laneMesh.SetTriangles(tris, 0, false);
            var bounds = new Bounds();
            bounds.SetMinMax(min - Vector3.one * 2f, max + Vector3.one * 2f);
            _laneMesh.bounds = bounds;

            _laneMat = new Material(_laneShader) { name = "Galaxy lanes", renderQueue = LaneQueue };
            _laneMat.SetFloat("_Intensity", LaneIntensity);
            _laneMat.SetFloat("_DashPeriod", LaneDashPeriod);
            _laneMat.SetFloat("_DashDuty", LaneDashDuty);
            _laneMat.SetFloat("_PulsePeriod", LanePulsePeriod);
            _laneMat.SetFloat("_PulseSpeed", LanePulseSpeed);
            _laneMat.SetFloat("_BraidPeriod", GateBraidPeriod);
            NewRenderer("Lanes", _laneMesh, _laneMat);
        }

        private Vector3 StarAt(int index) { return index >= 0 && index < _starPos.Length ? _starPos[index] : Vector3.zero; }

        /// <summary>
        /// Restyles lane <paramref name="index"/> (in GalaxyMap.Lanes order). Kind: 2 both ends open,
        /// 1 one end open (dashed), 0 neither. Uploaded with the next <see cref="Tick"/>.
        /// </summary>
        public void SetLane(int index, int kind, bool gate, bool highContrast)
        {
            if (_laneUv1 == null || index < 0 || index * 4 + 3 >= _laneUv1.Count) return;
            Color c;
            float half, pattern;
            if (gate)
            {
                c = kind == 2 ? GateOpen : kind == 1 ? GateCharted : GateFaint;
                half = kind == 0 ? GateHalfFaint : GateHalf;
                pattern = PatternGate;
            }
            else
            {
                c = kind == 2 ? LaneOpen : kind == 1 ? LaneCharted : LaneFaint;
                half = kind == 2 ? LaneHalfOpen : kind == 1 ? LaneHalfCharted : LaneHalfFaint;
                pattern = kind == 2 ? PatternOpen : kind == 1 ? PatternDashed : PatternFaint;
            }
            if (highContrast) c.a = kind == 0 && !gate ? Mathf.Max(c.a, FaintAlphaContrast) : Mathf.Min(1f, c.a * AlphaContrastGain);
            // The colours are the old LineRenderer's sRGB values; mesh vertex colours reach the shader
            // unconverted and LongOrbit/Lane reads them as linear, so convert here (alpha stays as is).
            Color lin = c.linear;
            lin.a = c.a;
            Color32 c32 = lin;
            for (int k = 0; k < 4; k++)
            {
                int v = index * 4 + k;
                Vector4 u = _laneUv1[v];
                u.y = half;
                u.z = pattern;
                _laneUv1[v] = u;
                _laneColors[v] = c32;
            }
            _lanesDirty = true;
        }

        // ------------------------------------------------------------------ galaxy disc

        private void BuildDiscs(GalaxyMap map, float scale)
        {
            int n = Mathf.Max(1, map.SectorCount);
            var verts = new Vector3[n * 4];
            var uvs = new Vector2[n * 4];
            var tris = new int[n * 6];
            Vector2 min = Vector2.zero, max = Vector2.zero;
            for (int s = 0; s < n; s++)
            {
                Vector2 centre = s < map.SectorCount ? new Vector2(map.Sectors[s].CenterX, map.Sectors[s].CenterZ) * scale : Vector2.zero;
                // The same baked disc for every sector, turned and mirrored by the sector so neighbours differ.
                float turn = Hash01(_seed, s, 31) * Mathf.PI * 2f;
                float mirror = Hash01(_seed, s, 32) < 0.5f ? -1f : 1f;
                float cos = Mathf.Cos(turn), sin = Mathf.Sin(turn);
                for (int c = 0; c < 4; c++)
                {
                    float x = CornerX[c], y = CornerY[c];
                    verts[s * 4 + c] = new Vector3(centre.x + x * DiscHalf, DiscY, centre.y + y * DiscHalf);
                    float ux = x * mirror;
                    uvs[s * 4 + c] = new Vector2(0.5f + 0.5f * (ux * cos - y * sin), 0.5f + 0.5f * (ux * sin + y * cos));
                }
                tris[s * 6 + 0] = s * 4 + 0; tris[s * 6 + 1] = s * 4 + 2; tris[s * 6 + 2] = s * 4 + 1;
                tris[s * 6 + 3] = s * 4 + 0; tris[s * 6 + 4] = s * 4 + 3; tris[s * 6 + 5] = s * 4 + 2;
                Vector2 lo = centre - Vector2.one * DiscHalf, hi = centre + Vector2.one * DiscHalf;
                if (s == 0) { min = lo; max = hi; } else { min = Vector2.Min(min, lo); max = Vector2.Max(max, hi); }
            }
            _discMesh = new Mesh { name = "Galaxy discs" };
            _discMesh.SetVertices(verts);
            _discMesh.SetUVs(0, uvs);
            _discMesh.SetTriangles(tris, 0, true);

            // The explored mask covers a square around every disc.
            float size = Mathf.Max(max.x - min.x, max.y - min.y, 1f);
            _maskRect = new Vector4(min.x, min.y, 1f / size, 1f / size);
            _maskSingle = SystemInfo.SupportsTextureFormat(TextureFormat.R8);
            _mask = new Texture2D(MaskSize, MaskSize, _maskSingle ? TextureFormat.R8 : TextureFormat.RGBA32, false, true)
            {
                name = "Galaxy explored mask", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp,
            };
            _maskBytes = new byte[MaskSize * MaskSize * (_maskSingle ? 1 : 4)];
            _maskOpen = -1;

            _discMat = new Material(_discShader) { name = "Galaxy disc", renderQueue = DiscQueue };
            SetDiscLook();
            _discMat.SetTexture(MaskTexId, _mask);
            _discMat.SetVector(MaskRectId, _maskRect);
            _discMat.SetFloat("_Brightness", DiscBrightness);
            _discMat.SetFloat("_MaskFloor", DiscUnexplored);
            NewRenderer("Galaxy disc", _discMesh, _discMat);
        }

        /// <summary>The disc's shape and colours from the seed: 2-4 arms, their pitch, the dust and the hues.</summary>
        private void SetDiscLook()
        {
            long seed = _seed;
            _discMat.SetVector("_Seed", new Vector4(Hash01(seed, 0, 41) * 60f, Hash01(seed, 0, 42) * 60f, Hash01(seed, 0, 43) * 60f, Hash01(seed, 0, 44) * Mathf.PI * 2f));
            _discMat.SetFloat("_Arms", 2f + Mathf.Floor(Hash01(seed, 0, 45) * 2.999f));
            _discMat.SetFloat("_Pitch", Mathf.Lerp(0.22f, 0.42f, Hash01(seed, 0, 46)));
            // SetVector, not SetColor: these are linear already and must not be converted from sRGB.
            _discMat.SetVector("_ArmColor", Vector4.Lerp(new Vector4(0.55f, 0.68f, 1f, 1f), new Vector4(0.78f, 0.82f, 1f, 1f), Hash01(seed, 0, 47)));
            _discMat.SetVector("_CoreColor", Vector4.Lerp(new Vector4(1f, 0.78f, 0.52f, 1f), new Vector4(1f, 0.88f, 0.7f, 1f), Hash01(seed, 0, 48)));
            _discMat.SetVector("_KnotColor", Vector4.Lerp(new Vector4(1f, 0.4f, 0.66f, 1f), new Vector4(1f, 0.5f, 0.6f, 1f), Hash01(seed, 0, 49)));
            _discMat.SetFloat("_DustK", Mathf.Lerp(2f, 3f, Hash01(seed, 0, 50)));
        }

        /// <summary>
        /// Bakes the disc into its render texture: 1024 square, 512 on a phone at Low quality, linear
        /// ARGB32 with mips. Runs once per seed, again when the quality changes or the texture was lost.
        /// </summary>
        private void BakeDisc()
        {
            var quality = Settings.Quality;
            int size = Application.isMobilePlatform && quality == GraphicsQuality.Low ? DiscSizeLowMobile : DiscSizeHigh;
            if (_disc != null && _disc.width != size) ReleaseDisc();
            if (_disc == null)
            {
                var desc = new RenderTextureDescriptor(size, size, RenderTextureFormat.ARGB32, 0)
                {
                    sRGB = false, useMipMap = true, autoGenerateMips = true, msaaSamples = 1,
                };
                _disc = new RenderTexture(desc)
                {
                    name = "Galaxy disc", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 0,
                };
            }
            if (!_disc.IsCreated()) _disc.Create();
            _discMat.SetFloat(OctavesId, quality == GraphicsQuality.Low ? DiscOctavesLow : DiscOctavesHigh);
            var active = RenderTexture.active;
            Graphics.Blit(null, _disc, _discMat, DiscBakePass);
            RenderTexture.active = active;
            // Blit hands its source (none) to _MainTex; the display pass reads the bake from there.
            _discMat.SetTexture(MainTexId, _disc);
            _discSize = size;
            _discQuality = quality;
        }

        /// <summary>Paints the explored mask: bright around each open system, dark elsewhere.</summary>
        private void PaintMask(Game game)
        {
            System.Array.Clear(_maskValues, 0, _maskValues.Length);
            float texel = 1f / (_maskRect.z * MaskSize);   // map units per texel
            int reach = Mathf.CeilToInt(MaskRadius * 2.2f / texel);
            foreach (var system in game.State.Systems)
            {
                if (system.Index < 0 || system.Index >= _starPos.Length) continue;
                Vector3 p = _starPos[system.Index];
                int cx = Mathf.FloorToInt((p.x - _maskRect.x) * _maskRect.z * MaskSize);
                int cy = Mathf.FloorToInt((p.z - _maskRect.y) * _maskRect.w * MaskSize);
                for (int y = Mathf.Max(0, cy - reach); y <= Mathf.Min(MaskSize - 1, cy + reach); y++)
                {
                    float wz = _maskRect.y + (y + 0.5f) * texel;
                    for (int x = Mathf.Max(0, cx - reach); x <= Mathf.Min(MaskSize - 1, cx + reach); x++)
                    {
                        float wx = _maskRect.x + (x + 0.5f) * texel;
                        float dx = (wx - p.x) / MaskRadius, dz = (wz - p.z) / MaskRadius;
                        float v = Mathf.Exp(-(dx * dx + dz * dz));
                        int i = y * MaskSize + x;
                        if (v > _maskValues[i]) _maskValues[i] = v;
                    }
                }
            }
            int stride = _maskSingle ? 1 : 4;
            for (int i = 0; i < _maskValues.Length; i++)
            {
                byte b = (byte)Mathf.Clamp(Mathf.RoundToInt(_maskValues[i] * 255f), 0, 255);
                for (int k = 0; k < stride; k++) _maskBytes[i * stride + k] = b;
            }
            _mask.LoadRawTextureData(_maskBytes);
            _mask.Apply(false, false);
        }

        // ------------------------------------------------------------------ per frame

        /// <summary>
        /// Once per galaxy frame, after the Set calls: uploads changed vertex data, repaints the mask
        /// when systems opened, and (re)bakes the disc when it is missing, lost or of the wrong quality.
        /// </summary>
        public void Tick(Game game)
        {
            if (_starsDirty && _starMesh != null)
            {
                _starsDirty = false;
                _starMesh.SetUVs(0, _starUv0);
                _starMesh.SetUVs(1, _starUv1);
                _starMesh.SetColors(_starColors);
            }
            if (_lanesDirty && _laneMesh != null)
            {
                _lanesDirty = false;
                _laneMesh.SetUVs(1, _laneUv1);
                _laneMesh.SetColors(_laneColors);
            }
            if (_discMat == null) return;
            if (_disc == null || !_disc.IsCreated() || _discQuality != Settings.Quality) BakeDisc();
            int open = game.State.Systems.Count;
            if (open != _maskOpen)
            {
                _maskOpen = open;
                PaintMask(game);
            }
        }

        // ------------------------------------------------------------------ helpers and clean-up

        private void NewRenderer(string name, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            _renderers.Add(go);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        /// <summary>GPU memory held for the disc and the mask, in bytes (the render texture with its mips).</summary>
        public long TextureBytes()
        {
            long bytes = 0;
            if (_disc != null) bytes += (long)_disc.width * _disc.height * 4L * 4L / 3L;
            if (_mask != null) bytes += (long)MaskSize * MaskSize * (_maskSingle ? 1 : 4);
            return bytes;
        }

        /// <summary>The baked disc size in texels (0 before the first bake).</summary>
        public int DiscSize { get { return _discSize; } }

        private void ReleaseDisc()
        {
            if (_disc == null) return;
            if (_discMat != null) _discMat.SetTexture(MainTexId, null);
            _disc.Release();
            Destroy(_disc);
            _disc = null;
            _discSize = 0;
        }

        /// <summary>Frees the render texture, the mask, the meshes and the materials. Safe to call twice.</summary>
        public void Release()
        {
            ReleaseDisc();
            DestroyAsset(ref _mask);
            DestroyAsset(ref _starMesh);
            DestroyAsset(ref _laneMesh);
            DestroyAsset(ref _discMesh);
            DestroyAsset(ref _spriteMat);
            DestroyAsset(ref _laneMat);
            DestroyAsset(ref _discMat);
            foreach (var go in _renderers) if (go != null) Destroy(go);
            _renderers.Clear();
            _starUv0 = _starUv1 = _laneUv1 = null;
            _starColors = _laneColors = null;
            _discQuality = (GraphicsQuality)(-1);
            _maskOpen = -1;
        }

        private static void DestroyAsset<T>(ref T asset) where T : Object
        {
            if (asset != null) Destroy(asset);
            asset = null;
        }

        private void OnDestroy() { Release(); }

        // ------------------------------------------------------------------ numbers

        /// <summary>u on the blackbody LUT for a temperature in kelvin (log scale, 1600 K to 40000 K).</summary>
        private static float LutU(float kelvin)
        {
            return Mathf.Clamp01((Mathf.Log10(kelvin) - Mathf.Log10(LutMinKelvin)) / (Mathf.Log10(LutMaxKelvin) - Mathf.Log10(LutMinKelvin)));
        }

        /// <summary>A stable 0..1 value from the universe seed, an index and a salt.</summary>
        private static float Hash01(long seed, int index, int salt)
        {
            unchecked
            {
                ulong h = (ulong)seed * 0x9E3779B97F4A7C15UL;
                h ^= (ulong)(uint)index * 0xC2B2AE3D27D4EB4FUL;
                h ^= (ulong)(uint)salt * 0x165667B19E3779F9UL;
                h ^= h >> 33; h *= 0xFF51AFD7ED558CCDUL;
                h ^= h >> 33; h *= 0xC4CEB9FE1A85EC53UL;
                h ^= h >> 33;
                return (h >> 40) / 16777216f;
            }
        }
    }
}
