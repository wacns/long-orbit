using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace LongOrbit.Client
{
    /// <summary>
    /// THE ART CONTRACT (v0.27.0). The third-party detail textures and fonts (CC0 and SIL OFL 1.1,
    /// listed on the Credits screen) are loaded from Resources by path, never by serialized
    /// reference, so Release builds that skip Setup still get them.
    ///
    /// Shader globals (outside every per-material buffer):
    ///   _LO_ArtReady    1 once the detail arrays below are bound, else 0. Every consumer keeps
    ///                   today's procedural look while it is 0 (it is 0 until the "art" startup
    ///                   step finishes, with -noart on the command line, and when loading failed).
    ///   _LO_Quality     0 Low, 1 High (the Graphics quality setting).
    ///   _LO_MotionScale 0 with Reduced motion, else 1: multiply every new animation by it.
    ///   _LO_TerrainArr  Texture2DArray, layers TerrainRock..TerrainBasalt. Linear RGBA:
    ///                   RG = detail normal xy (OpenGL +Y, 0.5 bias; z = sqrt(1 - x^2 - y^2)),
    ///                   B = tone (mean 0.5), A = cavity (dark in crevices).
    ///   _LO_HullArr     Texture2DArray, layers HullPanels..HullSolar. RG = normal xy, B = tone, A = roughness.
    /// Sample both with an inline sampler (sampler_LinearRepeat); never UnpackNormal them.
    ///
    /// Loaded by the "art" startup step (GameApp.Startup); see LoadAsync. -noart forces the fallback.
    /// </summary>
    public static class ArtCatalog
    {
        // ------------------------------------------------------------------ layers

        public const int TerrainRock = 0, TerrainCracked = 1, TerrainDunes = 2, TerrainSnow = 3, TerrainRegolith = 4, TerrainBasalt = 5;
        public const int TerrainLayers = 6;
        public const int HullPanels = 0, HullPlating = 1, HullSolar = 2;
        public const int HullLayers = 3;

        // ------------------------------------------------------------------ Resources paths

        public const string FontDisplay = "LongOrbitArt/Fonts/ChakraPetch-SemiBold";
        public const string FontDisplayBold = "LongOrbitArt/Fonts/ChakraPetch-Bold";
        public const string FontBody = "LongOrbitArt/Fonts/NotoSans-Regular";
        public const string FontBodySemi = "LongOrbitArt/Fonts/NotoSans-SemiBold";
        /// <summary>The credits list (TextAsset, JSON) the Credits screen shows.</summary>
        public const string Credits = "LongOrbitArt/credits";

        /// <summary>The terrain detail layers, in layer order.</summary>
        public static readonly string[] TerrainPaths =
        {
            "LongOrbitArt/Terrain/terrain_0_rock_nhc", "LongOrbitArt/Terrain/terrain_1_cracked_nhc", "LongOrbitArt/Terrain/terrain_2_dunes_nhc",
            "LongOrbitArt/Terrain/terrain_3_snow_nhc", "LongOrbitArt/Terrain/terrain_4_regolith_nhc", "LongOrbitArt/Terrain/terrain_5_basalt_nhc",
        };

        /// <summary>The hull detail layers, in layer order.</summary>
        public static readonly string[] HullPaths =
        {
            "LongOrbitArt/Hull/hull_0_panels_nhc", "LongOrbitArt/Hull/hull_1_plating_nhc", "LongOrbitArt/Hull/hull_2_solar_nhc",
        };

        // ------------------------------------------------------------------ shader globals

        public static readonly int ArtReadyId = Shader.PropertyToID("_LO_ArtReady");
        public static readonly int QualityId = Shader.PropertyToID("_LO_Quality");
        public static readonly int MotionScaleId = Shader.PropertyToID("_LO_MotionScale");
        public static readonly int TerrainArrId = Shader.PropertyToID("_LO_TerrainArr");
        public static readonly int HullArrId = Shader.PropertyToID("_LO_HullArr");

        // ------------------------------------------------------------------ state

        /// <summary>True once Terrain and Hull are loaded and bound (_LO_ArtReady 1).</summary>
        public static bool Ready { get; private set; }

        /// <summary>The terrain detail array, or null while not Ready.</summary>
        public static Texture2DArray Terrain { get; private set; }

        /// <summary>The hull detail array, or null while not Ready.</summary>
        public static Texture2DArray Hull { get; private set; }

        /// <summary>Raised once when the art becomes Ready (never if it does not).</summary>
        public static event Action Loaded;

        /// <summary>Share of LoadAsync done, 0 to 1, for the loading bar.</summary>
        public static float Progress { get; private set; }

        /// <summary>Why the art is not in use (-noart, a missing file, no copy support), or null.</summary>
        public static string FallbackReason { get; private set; }

        /// <summary>True when -noart is on the command line: the procedural look only, for comparisons.</summary>
        public static bool Disabled
        {
            get
            {
                if (_disabled < 0) _disabled = Array.IndexOf(Environment.GetCommandLineArgs(), "-noart") >= 0 ? 1 : 0;
                return _disabled == 1;
            }
        }

        private static int _disabled = -1;
        private static bool _subscribed;
        /// <summary>The arrays as built start at this source mip: 1 at Low quality (half size), else 0.</summary>
        private static int _builtSkip;

        /// <summary>
        /// The "art" startup step. Driven by hand (MoveNext, one frame per yield): every detail
        /// layer is requested with Resources.LoadAsync, the step waits a frame at a time until all
        /// have arrived, then copies them into the two arrays on the GPU and binds them. Never throws
        /// and never logs an error: on any failure the game keeps its procedural look
        /// (_LO_ArtReady 0). Safe to run again (the startup's Retry).
        /// </summary>
        public static IEnumerator LoadAsync()
        {
            Init();
            Progress = 0f;
            if (Ready && Terrain != null && Hull != null)
            {
                Progress = 1f;
                yield break;
            }
            Ready = false;
            if (Disabled)
            {
                Fallback("-noart on the command line");
                yield break;
            }
            if (!CopySupported())
            {
                Fallback("this GPU cannot copy textures into an array (" + SystemInfo.copyTextureSupport + ")");
                yield break;
            }

            int terrainCount = TerrainPaths.Length, total = terrainCount + HullPaths.Length;
            var requests = new ResourceRequest[total];
            // Bigger, longer upload slices while loading; the old values are back at the end of the step.
            int buffer0 = QualitySettings.asyncUploadBufferSize, slice0 = QualitySettings.asyncUploadTimeSlice;
            QualitySettings.asyncUploadBufferSize = Mathf.Max(buffer0, 32);
            QualitySettings.asyncUploadTimeSlice = Mathf.Max(slice0, 4);
            for (int i = 0; i < total; i++)
                requests[i] = Resources.LoadAsync<Texture2D>(i < terrainCount ? TerrainPaths[i] : HullPaths[i - terrainCount]);

            while (true)
            {
                int done = 0;
                foreach (var r in requests) if (r == null || r.isDone) done++;
                Progress = 0.9f * done / total;
                if (done == total) break;
                yield return null;
            }
            QualitySettings.asyncUploadBufferSize = buffer0;
            QualitySettings.asyncUploadTimeSlice = slice0;

            var terrain = new Texture2D[terrainCount];
            var hull = new Texture2D[HullPaths.Length];
            for (int i = 0; i < total; i++)
            {
                var tex = requests[i] != null ? requests[i].asset as Texture2D : null;
                if (i < terrainCount) terrain[i] = tex;
                else hull[i - terrainCount] = tex;
            }
            BuildAndBind(terrain, hull);
            Progress = 1f;
        }

        /// <summary>Sets the globals at once and follows the settings from then on. Safe to call again.</summary>
        public static void Init()
        {
            if (!Ready) Shader.SetGlobalFloat(ArtReadyId, 0f);
            ApplyQuality();
            if (!_subscribed)
            {
                Settings.Changed += ApplyQuality;
                _subscribed = true;
            }
        }

        /// <summary>
        /// Applies the Graphics quality and Reduced motion settings to the art: _LO_Quality,
        /// _LO_MotionScale and, on Low, a global texture mip limit of 1 (half-size textures). The
        /// detail layers ignore that limit (their import settings say so, because Graphics.CopyTexture
        /// needs their full mip chain); instead the arrays are rebuilt from mip 1 at Low, here,
        /// when the setting changes while the game runs.
        /// </summary>
        public static void ApplyQuality()
        {
            bool low = Settings.Quality == GraphicsQuality.Low;
            Shader.SetGlobalFloat(QualityId, low ? 0f : 1f);
            Shader.SetGlobalFloat(MotionScaleId, Settings.ReducedMotion ? 0f : 1f);
            int limit = low ? 1 : 0;
            if (QualitySettings.globalTextureMipmapLimit != limit) QualitySettings.globalTextureMipmapLimit = limit;
            if (Ready && _builtSkip != SkipFor(low)) Reload();
        }

        /// <summary>GPU memory of the two arrays in bytes, worked out from their size, format and mips (0 while not Ready).</summary>
        public static long TextureBytes() { return ArrayBytes(Terrain) + ArrayBytes(Hull); }

        private static long ArrayBytes(Texture2DArray array)
        {
            if (array == null) return 0;
            long bytes = 0;
            for (int mip = 0; mip < array.mipmapCount; mip++)
                bytes += GraphicsFormatUtility.ComputeMipmapSize(Mathf.Max(1, array.width >> mip), Mathf.Max(1, array.height >> mip), array.graphicsFormat);
            return bytes * array.depth;
        }

        // ------------------------------------------------------------------ building the arrays

        private static bool CopySupported()
        {
            var support = SystemInfo.copyTextureSupport;
            return (support & CopyTextureSupport.Basic) != 0 && (support & CopyTextureSupport.DifferentTypes) != 0;
        }

        private static int SkipFor(bool low) { return low ? 1 : 0; }

        /// <summary>The quality change while running: the layers again, synchronously (nine small textures).</summary>
        private static void Reload()
        {
            var terrain = new Texture2D[TerrainPaths.Length];
            var hull = new Texture2D[HullPaths.Length];
            for (int i = 0; i < terrain.Length; i++) terrain[i] = Resources.Load<Texture2D>(TerrainPaths[i]);
            for (int i = 0; i < hull.Length; i++) hull[i] = Resources.Load<Texture2D>(HullPaths[i]);
            BuildAndBind(terrain, hull);
        }

        /// <summary>Builds both arrays from the loaded layers and binds them, or falls back. Unloads the layers either way.</summary>
        private static void BuildAndBind(Texture2D[] terrain, Texture2D[] hull)
        {
            int skip = SkipFor(Settings.Quality == GraphicsQuality.Low);
            Texture2DArray newTerrain = null, newHull = null;
            string failure = null;
            try
            {
                newTerrain = BuildArray("LongOrbit terrain detail", terrain, skip, out failure);
                if (newTerrain != null) newHull = BuildArray("LongOrbit hull detail", hull, skip, out failure);
            }
            catch (Exception e)
            {
                failure = e.GetType().Name + ": " + e.Message;
            }
            foreach (var t in terrain) if (t != null) Resources.UnloadAsset(t);
            foreach (var t in hull) if (t != null) Resources.UnloadAsset(t);

            if (newTerrain == null || newHull == null)
            {
                Destroy(newTerrain);
                Destroy(newHull);
                // A failed rebuild after a quality change keeps the arrays already bound.
                if (!Ready) Fallback(failure ?? "the detail layers could not be built");
                return;
            }

            Destroy(Terrain);
            Destroy(Hull);
            Terrain = newTerrain;
            Hull = newHull;
            _builtSkip = skip;
            Shader.SetGlobalTexture(TerrainArrId, Terrain);
            Shader.SetGlobalTexture(HullArrId, Hull);
            Shader.SetGlobalFloat(ArtReadyId, 1f);
            FallbackReason = null;
            if (Ready) return;   // a rebuild: Loaded was raised the first time
            Ready = true;
            Debug.Log("[LongOrbit] art: " + TerrainLayers + " terrain and " + HullLayers + " hull detail layers, "
                      + Terrain.width + " px " + Terrain.format + ", " + (TextureBytes() / 1024) + " KB");
            try { if (Loaded != null) Loaded(); }
            catch (Exception e) { Debug.LogException(e); }
        }

        /// <summary>
        /// A Texture2DArray holding every layer from source mip <paramref name="skip"/> down, copied on
        /// the GPU; null (with the reason) if a layer is missing or the layers differ in size, format
        /// or mips.
        /// </summary>
        private static Texture2DArray BuildArray(string name, Texture2D[] layers, int skip, out string failure)
        {
            failure = null;
            for (int i = 0; i < layers.Length; i++)
            {
                if (layers[i] == null) { failure = name + ": layer " + i + " is missing"; return null; }
                var a = layers[0];
                var b = layers[i];
                if (b.width != a.width || b.height != a.height || b.format != a.format || b.mipmapCount != a.mipmapCount)
                {
                    failure = name + ": layer " + i + " is " + b.width + "x" + b.height + " " + b.format + " with " + b.mipmapCount
                              + " mips, layer 0 is " + a.width + "x" + a.height + " " + a.format + " with " + a.mipmapCount;
                    return null;
                }
            }
            var first = layers[0];
            if (first.mipmapCount <= skip) skip = 0;
            int mips = first.mipmapCount - skip;
            int width = Mathf.Max(1, first.width >> skip), height = Mathf.Max(1, first.height >> skip);
            var array = new Texture2DArray(width, height, layers.Length, first.format, mips, true, true)
            {
                name = name,
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 2,
            };
            // Drop the CPU copy first (an upload of nothing); the GPU copies below are the content.
            array.Apply(false, true);
            for (int layer = 0; layer < layers.Length; layer++)
                for (int mip = 0; mip < mips; mip++)
                    Graphics.CopyTexture(layers[layer], 0, mip + skip, array, layer, mip);
            return array;
        }

        private static void Fallback(string reason)
        {
            FallbackReason = reason;
            Shader.SetGlobalFloat(ArtReadyId, 0f);
            Progress = 1f;
            // A warning, never an error: the scripted runs fail on logged errors, and this is a supported look.
            if (reason.StartsWith("-noart", StringComparison.Ordinal)) Debug.Log("[LongOrbit] art: " + reason + "; procedural look only");
            else Debug.LogWarning("[LongOrbit] art: " + reason + "; keeping the procedural look");
        }

        private static void Destroy(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(o);
            else UnityEngine.Object.DestroyImmediate(o);
        }
    }
}
