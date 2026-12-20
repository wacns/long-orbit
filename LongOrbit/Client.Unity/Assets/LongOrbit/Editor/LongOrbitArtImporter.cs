using UnityEditor;
using UnityEngine;

namespace LongOrbit.EditorTools
{
    /// <summary>
    /// Import rules for the shipped third-party art under Assets/LongOrbit/Art/Resources/LongOrbitArt
    /// (v0.27.0), by file name, so an import is the same on every machine whatever a .meta says:
    ///
    ///   *_nhc.png  packed detail layers (tools/pack_art.py): Default type, LINEAR (sRGB off), mipmaps,
    ///              Repeat, Trilinear, aniso 2, not readable, no streaming, ignores the global mip
    ///              limit (ArtCatalog builds the Low-quality arrays from mip 1 itself).
    ///              Android and iOS: 512, ASTC 5x5. Windows: 1024, BC7. Every layer of a set must
    ///              end up with the same size, format and mip count: the runtime arrays are built
    ///              with Graphics.CopyTexture.
    ///   *.ttf      dynamic fonts with the font data included.
    ///   *.txt, *.json  text assets (Unity's default).
    ///
    /// The committed .meta files already hold exactly these values, so this changes nothing on a
    /// normal import; it only puts them back if a .meta is lost or edited. Settings are written only
    /// where they differ.
    /// </summary>
    public sealed class LongOrbitArtImporter : AssetPostprocessor
    {
        public const string Root = "Assets/LongOrbit/Art/Resources/LongOrbitArt/";
        public const int MobileSize = 512, DesktopSize = 1024;

        private static bool Ours(string path)
        {
            return path.Replace('\\', '/').StartsWith(Root, System.StringComparison.Ordinal);
        }

        private void OnPreprocessTexture()
        {
            if (!Ours(assetPath) || !assetPath.EndsWith("_nhc.png", System.StringComparison.Ordinal)) return;
            var ti = (TextureImporter)assetImporter;
            if (ti.textureType != TextureImporterType.Default) ti.textureType = TextureImporterType.Default;
            if (ti.textureShape != TextureImporterShape.Texture2D) ti.textureShape = TextureImporterShape.Texture2D;
            if (ti.sRGBTexture) ti.sRGBTexture = false;
            if (!ti.mipmapEnabled) ti.mipmapEnabled = true;
            if (ti.alphaIsTransparency) ti.alphaIsTransparency = false;
            if (ti.alphaSource != TextureImporterAlphaSource.FromInput) ti.alphaSource = TextureImporterAlphaSource.FromInput;
            if (ti.wrapMode != TextureWrapMode.Repeat) ti.wrapMode = TextureWrapMode.Repeat;
            if (ti.filterMode != FilterMode.Trilinear) ti.filterMode = FilterMode.Trilinear;
            if (ti.anisoLevel != 2) ti.anisoLevel = 2;
            if (ti.isReadable) ti.isReadable = false;
            if (ti.streamingMipmaps) ti.streamingMipmaps = false;
            if (!ti.ignoreMipmapLimit) ti.ignoreMipmapLimit = true;
            if (ti.npotScale != TextureImporterNPOTScale.ToNearest) ti.npotScale = TextureImporterNPOTScale.ToNearest;

            Platform(ti, "Standalone", DesktopSize, TextureImporterFormat.BC7);
            Platform(ti, "Android", MobileSize, TextureImporterFormat.ASTC_5x5);
            Platform(ti, "iPhone", MobileSize, TextureImporterFormat.ASTC_5x5);
        }

        private static void Platform(TextureImporter ti, string target, int size, TextureImporterFormat format)
        {
            var s = ti.GetPlatformTextureSettings(target);
            if (s.overridden && s.maxTextureSize == size && s.format == format
                && s.textureCompression == TextureImporterCompression.Compressed && s.compressionQuality == 50) return;
            s.overridden = true;
            s.maxTextureSize = size;
            s.format = format;
            s.textureCompression = TextureImporterCompression.Compressed;
            s.compressionQuality = 50;   // Normal
            ti.SetPlatformTextureSettings(s);
        }

        private void OnPreprocessAsset()
        {
            if (!Ours(assetPath) || !assetPath.EndsWith(".ttf", System.StringComparison.Ordinal)) return;
            var fi = assetImporter as TrueTypeFontImporter;
            if (fi == null) return;
            if (fi.fontTextureCase != FontTextureCase.Dynamic) fi.fontTextureCase = FontTextureCase.Dynamic;
            if (!fi.includeFontData) fi.includeFontData = true;
        }
    }
}
