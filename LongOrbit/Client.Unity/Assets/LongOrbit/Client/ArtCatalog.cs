using System;
using System.Collections;
using UnityEngine;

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
    /// This seam version is a stub: it sets the globals and reports not ready.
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
#pragma warning disable 0067   // the stub never loads
        public static event Action Loaded;
#pragma warning restore 0067

        /// <summary>Share of LoadAsync done, 0 to 1, for the loading bar.</summary>
        public static float Progress { get; private set; }

        private static bool _subscribed;

        /// <summary>
        /// The "art" startup step. Driven by hand (MoveNext, one frame per yield). Never throws and
        /// never logs an error: on any failure the game keeps its procedural look.
        /// </summary>
        public static IEnumerator LoadAsync()
        {
            Init();
            Progress = 1f;
            yield break;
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
        /// _LO_MotionScale and, on Low, a global texture mip limit of 1 (half-size textures).
        /// </summary>
        public static void ApplyQuality()
        {
            bool low = Settings.Quality == GraphicsQuality.Low;
            Shader.SetGlobalFloat(QualityId, low ? 0f : 1f);
            Shader.SetGlobalFloat(MotionScaleId, Settings.ReducedMotion ? 0f : 1f);
            int limit = low ? 1 : 0;
            if (QualitySettings.globalTextureMipmapLimit != limit) QualitySettings.globalTextureMipmapLimit = limit;
        }
    }
}
