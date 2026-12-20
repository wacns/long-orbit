using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// The HUD's typefaces (SIL OFL 1.1, listed on the Credits screen): Chakra Petch SemiBold and
    /// Bold for display text (titles, numbers, buttons, tabs) and Noto Sans Regular and SemiBold
    /// for body text. The TTFs ship under Resources (ArtCatalog.Font*) and are loaded
    /// synchronously, because the loading screen paints with them before anything else exists.
    ///
    /// Each face becomes a runtime dynamic SDF FontAsset (sampling 90, padding 9, one 1024 x 1024
    /// A8 atlas, filled with glyphs as they are first drawn) and is applied inline as
    /// style.unityFontDefinition. No PanelTextSettings asset is involved, and the text generator
    /// stays what the HUD and loading screen set (TextGeneratorType.Standard).
    ///
    /// If a TTF is missing, <see cref="Loaded"/> is false and every Apply call does nothing, so
    /// Unity's default font stays. The faces are used with -noart too (ArtCatalog.Disabled only
    /// concerns the detail textures). They are released when the application quits and nowhere
    /// else (the loading screen can outlive the HUD on Retry); after a Release the next Apply
    /// creates them again.
    /// </summary>
    public static class HudFonts
    {
        private const int Display = 0, DisplayBold = 1, Body = 2, BodySemi = 3, Count = 4;
        private const int SamplingPointSize = 90, AtlasPadding = 9, AtlasSize = 1024;

        private static readonly string[] Paths = { ArtCatalog.FontDisplay, ArtCatalog.FontDisplayBold, ArtCatalog.FontBody, ArtCatalog.FontBodySemi };
        private static readonly FontAsset[] Assets = new FontAsset[Count];
        private static readonly FontDefinition[] Definitions = new FontDefinition[Count];
        private static bool _inited, _loaded;

        /// <summary>True when all four faces are ready; false means a TTF is missing and Unity's default font is used.</summary>
        public static bool Loaded
        {
            get
            {
                Init();
                return _loaded;
            }
        }

        /// <summary>Loads the four faces and creates their font assets. Idempotent; called by every Apply.</summary>
        public static void Init()
        {
            if (_inited) return;
            _inited = true;
            _loaded = false;
            Application.quitting -= Release;
            Application.quitting += Release;

            var fonts = new Font[Count];
            for (int i = 0; i < Count; i++)
            {
                fonts[i] = Resources.Load<Font>(Paths[i]);
                if (fonts[i] == null)
                {
                    Debug.LogWarning("HUD font " + Paths[i] + " is missing; the HUD uses Unity's default font.");
                    return;
                }
            }
            for (int i = 0; i < Count; i++)
            {
                FontAsset asset = null;
                try
                {
                    asset = FontAsset.CreateFontAsset(fonts[i], SamplingPointSize, AtlasPadding, GlyphRenderMode.SDFAA, AtlasSize, AtlasSize, AtlasPopulationMode.Dynamic, true);
                }
                catch (System.Exception e)
                {
                    Debug.LogWarning("HUD font " + Paths[i] + " could not be prepared (" + e.Message + "); the HUD uses Unity's default font.");
                }
                if (asset == null)
                {
                    DestroyAssets();
                    return;
                }
                asset.name = "LO_" + fonts[i].name;
                asset.hideFlags = HideFlags.DontSave;
                Assets[i] = asset;
                Definitions[i] = FontDefinition.FromSDFFont(asset);
            }
            _loaded = true;
        }

        /// <summary>Body text: Noto Sans Regular.</summary>
        public static void ApplyBody(VisualElement e) { Apply(e, Body); }

        /// <summary>Emphasised body text: Noto Sans SemiBold.</summary>
        public static void ApplyBodySemi(VisualElement e) { Apply(e, BodySemi); }

        /// <summary>Display text (titles, numbers, buttons, tabs): Chakra Petch SemiBold.</summary>
        public static void ApplyDisplay(VisualElement e) { Apply(e, Display); }

        /// <summary>Strong display text (the wordmark, big numbers): Chakra Petch Bold.</summary>
        public static void ApplyDisplayBold(VisualElement e) { Apply(e, DisplayBold); }

        private static void Apply(VisualElement e, int face)
        {
            if (e == null) return;
            Init();
            if (!_loaded || Assets[face] == null) return;
            e.style.unityFontDefinition = Definitions[face];
        }

        /// <summary>How many glyph atlases the four faces use now (4 at start, one each; more only if a face overflows its atlas).</summary>
        public static int AtlasCount()
        {
            int n = 0;
            for (int i = 0; i < Count; i++)
                if (Assets[i] != null) n += Mathf.Max(1, Assets[i].atlasTextureCount);
            return n;
        }

        /// <summary>Destroys the font assets (their atlases and materials too). The next Apply creates them again.</summary>
        public static void Release()
        {
            Application.quitting -= Release;
            DestroyAssets();
            _inited = false;
            _loaded = false;
        }

        private static void DestroyAssets()
        {
            for (int i = 0; i < Count; i++)
            {
                var asset = Assets[i];
                Assets[i] = null;
                Definitions[i] = default(FontDefinition);
                if (asset == null) continue;
                var atlases = asset.atlasTextures;
                if (atlases != null)
                    for (int t = 0; t < atlases.Length; t++) DestroyObject(atlases[t]);
                DestroyObject(asset.material);
                DestroyObject(asset);
            }
        }

        private static void DestroyObject(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }
    }
}
