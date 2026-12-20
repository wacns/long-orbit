using UnityEngine;

namespace LongOrbit.Client
{
    /// <summary>
    /// Star colours from temperature (v0.27.0 space art). A Planck spectrum is integrated against a
    /// fit of the CIE 1931 colour-matching functions (Wyman, Sloan and Shirley 2013), converted to
    /// linear sRGB (D65) and normalised so its brightest channel is 1: a 5800 K sun comes out
    /// warm white, a 3200 K red dwarf orange, an 11000 K star blue-white.
    ///
    /// The same colours, as a 256x1 linear RGBA32 lookup texture, are bound once as the global
    /// <c>_LO_BlackbodyLut</c> (bilinear, clamped) for the star shaders, indexed by
    /// <see cref="LutU"/>. The galaxy map copies the temperature table and the u formula as
    /// literals; this class is the system view's.
    /// </summary>
    public static class Blackbody
    {
        public static readonly int LutId = Shader.PropertyToID("_LO_BlackbodyLut");

        /// <summary>The LUT spans 1600 K to 40000 K on a log scale.</summary>
        public const float MinKelvin = 1600f, MaxKelvin = 40000f;
        public const int LutWidth = 256;

        /// <summary>Core StarKind: 0 yellow, 1 orange, 2 blue-white, 3 red.</summary>
        private static readonly float[] KindKelvin = { 5800f, 4400f, 11000f, 3200f };

        /// <summary>Seeded spread of a star's temperature around its kind's value.</summary>
        public const float JitterMin = 0.94f, JitterMax = 1.06f;

        private static Texture2D _lut;

        /// <summary>The temperature of a star of a kind, with a seeded jitter in 0..1 (0.94 to 1.06 times the kind's value).</summary>
        public static float KelvinForKind(int starKind, float jitter01)
        {
            float k = KindKelvin[Mathf.Clamp(starKind, 0, KindKelvin.Length - 1)];
            return k * Mathf.Lerp(JitterMin, JitterMax, Mathf.Clamp01(jitter01));
        }

        /// <summary>Linear colour (max channel 1, alpha 1) of a star of a kind with a seeded jitter in 0..1.</summary>
        public static Color ForKind(int starKind, float jitter01)
        {
            return Colour(KelvinForKind(starKind, jitter01));
        }

        /// <summary>Where a temperature sits in the LUT: saturate((log10 T - log10 1600) / (log10 40000 - log10 1600)).</summary>
        public static float LutU(float kelvin)
        {
            float lo = Mathf.Log10(MinKelvin), hi = Mathf.Log10(MaxKelvin);
            return Mathf.Clamp01((Mathf.Log10(Mathf.Max(kelvin, 1f)) - lo) / (hi - lo));
        }

        /// <summary>The temperature at a LUT coordinate (the inverse of <see cref="LutU"/>).</summary>
        public static float KelvinAt(float u)
        {
            float lo = Mathf.Log10(MinKelvin), hi = Mathf.Log10(MaxKelvin);
            return Mathf.Pow(10f, lo + Mathf.Clamp01(u) * (hi - lo));
        }

        /// <summary>
        /// Linear sRGB colour of a black body at <paramref name="kelvin"/>, normalised so the brightest
        /// channel is 1 (alpha 1). Out-of-gamut negatives are clipped to 0.
        /// </summary>
        public static Color Colour(float kelvin)
        {
            double t = Mathf.Clamp(kelvin, 500f, 100000f);
            double x = 0, y = 0, z = 0;
            // 380..780 nm in 5 nm steps: plenty for a smooth colour.
            for (int nm = 380; nm <= 780; nm += 5)
            {
                double l = nm;
                double lm = l * 1e-9;
                // Planck's law up to a constant factor (normalised away below): 1 / (l^5 (e^(c2/(l T)) - 1)).
                double planck = 1.0 / (lm * lm * lm * lm * lm * (System.Math.Exp(1.438776877e-2 / (lm * t)) - 1.0));
                x += planck * (1.056 * Lobe(l, 599.8, 37.9, 31.0) + 0.362 * Lobe(l, 442.0, 16.0, 26.7) - 0.065 * Lobe(l, 501.1, 20.4, 26.2));
                y += planck * (0.821 * Lobe(l, 568.8, 46.9, 40.5) + 0.286 * Lobe(l, 530.9, 16.3, 31.1));
                z += planck * (1.217 * Lobe(l, 437.0, 11.8, 36.0) + 0.681 * Lobe(l, 459.0, 26.0, 13.8));
            }
            double r = 3.2406 * x - 1.5372 * y - 0.4986 * z;
            double g = -0.9689 * x + 1.8758 * y + 0.0415 * z;
            double b = 0.0557 * x - 0.2040 * y + 1.0570 * z;
            r = System.Math.Max(r, 0.0); g = System.Math.Max(g, 0.0); b = System.Math.Max(b, 0.0);
            double max = System.Math.Max(r, System.Math.Max(g, b));
            if (max <= 0.0) return Color.white;
            return new Color((float)(r / max), (float)(g / max), (float)(b / max), 1f);
        }

        /// <summary>One piecewise Gaussian lobe of the colour-matching fit.</summary>
        private static double Lobe(double l, double mu, double sigmaLow, double sigmaHigh)
        {
            double d = (l - mu) / (l < mu ? sigmaLow : sigmaHigh);
            return System.Math.Exp(-0.5 * d * d);
        }

        /// <summary>
        /// Builds the 256x1 LUT on first use and binds it as the global <c>_LO_BlackbodyLut</c>. Safe to
        /// call again (a destroyed texture is rebuilt). Texel i holds the colour at u = (i + 0.5) / 256,
        /// the coordinate a bilinear sample hits exactly.
        /// </summary>
        public static Texture2D Bind()
        {
            if (_lut == null)
            {
                _lut = new Texture2D(LutWidth, 1, TextureFormat.RGBA32, false, true)
                {
                    name = "LongOrbit Blackbody LUT",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.DontSave,
                };
                var pixels = new Color32[LutWidth];
                for (int i = 0; i < LutWidth; i++)
                {
                    Color c = Colour(KelvinAt((i + 0.5f) / LutWidth));
                    pixels[i] = new Color32(ToByte(c.r), ToByte(c.g), ToByte(c.b), 255);
                }
                _lut.SetPixels32(pixels);
                _lut.Apply(false, true);   // no CPU copy is needed afterwards
            }
            Shader.SetGlobalTexture(LutId, _lut);
            return _lut;
        }

        private static byte ToByte(float v) { return (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255f), 0, 255); }
    }
}
