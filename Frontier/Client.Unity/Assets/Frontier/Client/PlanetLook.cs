using Frontier.Core;
using UnityEngine;

namespace Frontier.Client
{
    /// <summary>
    /// The curated look of each world type: palette, surface pattern, clouds and atmosphere.
    /// Everything is a parameter of the Frontier/Planet shader, so no textures are needed.
    /// </summary>
    public static class PlanetLook
    {
        private static Color C(string hex)
        {
            Color c;
            ColorUtility.TryParseHtmlString(hex, out c);
            return c;
        }

        /// <summary>How bumpy the silhouette is, as a share of the radius.</summary>
        public static float Relief(BodyType type)
        {
            switch (type)
            {
                case BodyType.Rocky: return 0.035f;
                case BodyType.Volcanic: return 0.04f;
                case BodyType.Frozen: return 0.022f;
                case BodyType.Desert: return 0.018f;
                case BodyType.Unknown: return 0.02f;
                default: return 0f;
            }
        }

        public static Color Atmosphere(BodyType type)
        {
            switch (type)
            {
                case BodyType.Rocky: return C("#ffcfa0");
                case BodyType.Desert: return C("#ffb866");
                case BodyType.Frozen: return C("#8fe3ff");
                case BodyType.Ocean: return C("#5fb8ff");
                case BodyType.Volcanic: return C("#ff5a2a");
                case BodyType.GasGiant: return C("#ffd9a0");
                default: return C("#7f8cff");
            }
        }

        /// <summary>Halo brightness: thick atmospheres glow, airless rock barely does.</summary>
        public static float AtmosphereStrength(BodyType type)
        {
            switch (type)
            {
                case BodyType.Ocean: return 0.85f;
                case BodyType.GasGiant: return 0.75f;
                case BodyType.Frozen: return 0.6f;
                case BodyType.Desert: return 0.5f;
                case BodyType.Volcanic: return 0.6f;
                case BodyType.Rocky: return 0.22f;
                default: return 0.4f;
            }
        }

        public static void Apply(Material m, BodyType type, long visualSeed)
        {
            // Spread the seed over a noise-space offset so every world of a type looks different.
            float sx = (visualSeed % 977) * 0.137f, sy = (visualSeed / 977 % 983) * 0.113f, sz = (visualSeed / 960391 % 991) * 0.151f;
            m.SetVector("_Seed", new Vector4(sx, sy, sz, 0));

            // Defaults shared by every type.
            m.SetFloat("_Banding", 0f);
            m.SetFloat("_BandFreq", 9f);
            m.SetFloat("_PoleStart", 1.01f);
            m.SetColor("_PoleColor", Color.white);
            m.SetFloat("_EmitLevel", 0f);
            m.SetFloat("_EmitStrength", 0f);
            m.SetFloat("_SeaLevel", 0f);
            m.SetColor("_CloudColor", Color.white);
            m.SetVector("_Cloud", new Vector4(0.6f, 0f, 2.2f, 0.012f));
            m.SetFloat("_Desaturate", 0f);
            m.SetFloat("_SelfLit", 0f);
            m.SetFloat("_Terminator", 0.6f);
            m.SetFloat("_CityLights", 0f);   // WorldView turns these on for worlds with a colony
            m.SetFloat("_Ambient", 0.24f);
            m.SetFloat("_RimPower", 3.2f);
            m.SetColor("_RimColor", Atmosphere(type));
            m.SetFloat("_RimStrength", AtmosphereStrength(type));

            switch (type)
            {
                case BodyType.Rocky:
                    Palette(m, "#4b382f", "#8c6548", "#bb8f66", "#e6c79c", 0.40f, 0.53f, 0.66f, 0.025f, 2.3f);
                    break;
                case BodyType.Desert:
                    Palette(m, "#b24d24", "#e4863a", "#f4b657", "#fde2a0", 0.36f, 0.52f, 0.70f, 0.05f, 1.7f);
                    m.SetFloat("_Banding", 0.45f);
                    m.SetFloat("_BandFreq", 11f);
                    m.SetColor("_CloudColor", C("#ffe9c2"));
                    m.SetVector("_Cloud", new Vector4(0.62f, 0.3f, 1.8f, 0.01f));
                    break;
                case BodyType.Frozen:
                    Palette(m, "#2f7fc0", "#86cdee", "#d3effb", "#ffffff", 0.38f, 0.50f, 0.63f, 0.03f, 2.4f);
                    m.SetFloat("_PoleStart", 0.72f);
                    m.SetFloat("_SeaLevel", 0.38f);
                    m.SetVector("_Cloud", new Vector4(0.60f, 0.35f, 2.4f, 0.012f));
                    break;
                case BodyType.Ocean:
                    Palette(m, "#0d3b85", "#1d74c9", "#46b060", "#8d7d55", 0.42f, 0.56f, 0.69f, 0.012f, 1.9f);
                    m.SetFloat("_PoleStart", 0.84f);
                    m.SetFloat("_SeaLevel", 0.56f);
                    m.SetVector("_Cloud", new Vector4(0.54f, 0.8f, 2.6f, 0.016f));
                    break;
                case BodyType.Volcanic:
                    Palette(m, "#ffb238", "#e0421a", "#2b1f25", "#5e4344", 0.34f, 0.40f, 0.62f, 0.02f, 2.5f);
                    m.SetFloat("_EmitLevel", 0.40f);
                    m.SetFloat("_EmitStrength", 2.6f);
                    m.SetColor("_CloudColor", C("#3a2c30"));
                    m.SetVector("_Cloud", new Vector4(0.62f, 0.45f, 2.0f, 0.008f));
                    break;
                case BodyType.GasGiant:
                    Palette(m, "#8b4a36", "#cf8d58", "#efd2a2", "#f9eed6", 0.30f, 0.52f, 0.76f, 0.07f, 1.4f);
                    m.SetFloat("_Banding", 0.9f);
                    m.SetFloat("_BandFreq", 13f);
                    break;
                default:
                    // Unsurveyed: muted, fogged over, deliberately giving nothing away.
                    Palette(m, "#2a3050", "#46507c", "#6670a2", "#98a1d2", 0.40f, 0.54f, 0.68f, 0.04f, 1.6f);
                    m.SetColor("_CloudColor", C("#aab3e6"));
                    m.SetVector("_Cloud", new Vector4(0.50f, 0.55f, 1.6f, 0.02f));
                    m.SetFloat("_Desaturate", 0.25f);
                    break;
            }
        }

        public static void ApplyStar(Material m, Color starColor)
        {
            m.SetVector("_Seed", new Vector4(3.1f, 7.7f, 1.3f, 0));
            Color deep = Color.Lerp(starColor, new Color(1f, 0.35f, 0.05f), 0.55f);
            Color hot = Color.Lerp(starColor, Color.white, 0.75f);
            m.SetColor("_ColA", deep);
            m.SetColor("_ColB", Color.Lerp(deep, starColor, 0.6f));
            m.SetColor("_ColC", starColor);
            m.SetColor("_ColD", hot);
            m.SetVector("_Steps", new Vector4(0.36f, 0.50f, 0.64f, 0.06f));
            m.SetFloat("_Scale", 3.2f);
            m.SetFloat("_Banding", 0f);
            m.SetFloat("_PoleStart", 1.01f);
            m.SetFloat("_EmitLevel", 0f);
            m.SetFloat("_SeaLevel", 0f);
            m.SetVector("_Cloud", new Vector4(0.6f, 0f, 2f, 0f));
            m.SetFloat("_RimStrength", 0f);
            m.SetFloat("_Desaturate", 0f);
            m.SetFloat("_SelfLit", 1.7f);
            m.SetFloat("_Terminator", 0f);
            m.SetFloat("_CityLights", 0f);
        }

        private static void Palette(Material m, string a, string b, string c, string d, float t0, float t1, float t2, float softness, float scale)
        {
            m.SetColor("_ColA", C(a));
            m.SetColor("_ColB", C(b));
            m.SetColor("_ColC", C(c));
            m.SetColor("_ColD", C(d));
            m.SetVector("_Steps", new Vector4(t0, t1, t2, softness));
            m.SetFloat("_Scale", scale);
        }
    }
}
