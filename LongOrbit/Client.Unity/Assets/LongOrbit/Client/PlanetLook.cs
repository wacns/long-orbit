using LongOrbit.Core;
using UnityEngine;

namespace LongOrbit.Client
{
    /// <summary>
    /// The curated look of each world type: palette, surface pattern, clouds and atmosphere.
    /// Everything is a parameter of the LongOrbit/Planet shader, so no textures are needed.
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

        /// <summary>
        /// The atmosphere colour of one world: as <see cref="Atmosphere(BodyType)"/>, except that a
        /// gas giant follows its palette variant (tan, teal or rose).
        /// </summary>
        public static Color Atmosphere(BodyType type, long visualSeed)
        {
            if (type != BodyType.GasGiant) return Atmosphere(type);
            switch (GasGiantVariant(visualSeed))
            {
                case 1: return C("#a6e4ff");
                case 2: return C("#ffbfdc");
                default: return Atmosphere(type);
            }
        }

        /// <summary>
        /// Which of the three gas giant palettes a world wears: 0 tan and rust, 1 teal and blue,
        /// 2 rose and violet. Deterministic per world; the app icon's seed (4242) is tan.
        /// </summary>
        public static int GasGiantVariant(long visualSeed)
        {
            long v = (visualSeed / 17) % 3;
            return (int)(v < 0 ? v + 3 : v);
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

            // Defaults shared by every type: every surface feature off, so a material re-applied
            // after a survey (Unknown to its real type) never keeps the previous type's features.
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
            m.SetFloat("_Ambient", 0.12f);   // linear: about a third of the day brightness on screen, so city lights read
            m.SetFloat("_Wrap", 0.12f);      // small: a crisp but soft terminator
            m.SetFloat("_RimPower", 4f);     // kept to the limb, not washed over the disc
            m.SetColor("_RimColor", Atmosphere(type, visualSeed));
            m.SetFloat("_RimStrength", AtmosphereStrength(type));
            m.SetFloat("_Variation", 0.25f);
            m.SetVector("_Craters", new Vector4(0f, 5.5f, 0.3f, 0.2f));
            m.SetVector("_Cracks", new Vector4(0f, 3f, 0.02f, 0f));
            m.SetColor("_CrackColor", C("#ff7a1f"));
            m.SetVector("_Dunes", new Vector4(0f, 18f, 5f, 0f));
            m.SetColor("_ShallowColor", new Color(0.25f, 0.77f, 0.79f, 0f));
            m.SetFloat("_Gloss", 1f);
            m.SetFloat("_Turbulence", 0f);
            m.SetVector("_Storm", new Vector4(0f, -0.3f, 0.95f, 0f));
            m.SetFloat(TerraformId, 0f);   // untouched; ApplyTerraform moves it

            // Close-up cost per pixel, in noise evaluations (eight hashes each), is noted per type.
            switch (type)
            {
                case BodyType.Rocky:
                    // 6 noise + 2 crater cells. Two sizes of crater with bright rims and dark floors.
                    Palette(m, "#4b382f", "#8c6548", "#bb8f66", "#e6c79c", 0.40f, 0.53f, 0.66f, 0.012f, 2.3f);
                    m.SetFloat("_Variation", 0.35f);
                    m.SetVector("_Craters", new Vector4(1f, 5.5f, 0.32f, 0.22f));
                    break;
                case BodyType.Desert:
                    // 6 noise + 4 cloud + 2 crater cells. Dune fields in the sand seas, a few old craters.
                    Palette(m, "#b24d24", "#e4863a", "#f4b657", "#fde2a0", 0.36f, 0.52f, 0.70f, 0.022f, 1.7f);
                    m.SetFloat("_Banding", 0.35f);
                    m.SetFloat("_BandFreq", 11f);
                    m.SetColor("_CloudColor", C("#ffe9c2"));
                    m.SetVector("_Cloud", new Vector4(0.62f, 0.3f, 1.8f, 0.01f));
                    m.SetFloat("_Variation", 0.3f);
                    m.SetVector("_Dunes", new Vector4(1f, 18f, 5f, 0f));
                    m.SetVector("_Craters", new Vector4(0.55f, 4.5f, 0.22f, 0.14f));
                    break;
                case BodyType.Frozen:
                    // 6 noise + 4 cloud + 2 crevasse + 2 crater cells. Blue crevasses across the ice.
                    Palette(m, "#2f7fc0", "#86cdee", "#d3effb", "#ffffff", 0.38f, 0.50f, 0.63f, 0.015f, 2.4f);
                    m.SetFloat("_PoleStart", 0.72f);
                    m.SetFloat("_SeaLevel", 0.38f);
                    m.SetVector("_Cloud", new Vector4(0.60f, 0.35f, 2.4f, 0.012f));
                    m.SetVector("_Craters", new Vector4(0.55f, 5f, 0.18f, 0.12f));
                    m.SetVector("_Cracks", new Vector4(0.8f, 3.2f, 0.035f, 0f));
                    m.SetColor("_CrackColor", C("#3b84bd"));
                    break;
                case BodyType.Ocean:
                    // 6 noise + 4 cloud. Turquoise shallows and a surf line along the coasts.
                    Palette(m, "#0d3b85", "#1d74c9", "#46b060", "#8d7d55", 0.42f, 0.56f, 0.69f, 0.01f, 1.9f);
                    m.SetFloat("_PoleStart", 0.84f);
                    m.SetFloat("_SeaLevel", 0.56f);
                    m.SetVector("_Cloud", new Vector4(0.54f, 0.8f, 2.6f, 0.016f));
                    m.SetColor("_ShallowColor", new Color(0.24f, 0.74f, 0.80f, 0.045f));
                    m.SetFloat("_Gloss", 1.2f);
                    break;
                case BodyType.Volcanic:
                    // 6 noise + 4 cloud + 2 crack. Glowing cracks across the dark crust.
                    Palette(m, "#ffb238", "#e0421a", "#2b1f25", "#5e4344", 0.34f, 0.40f, 0.62f, 0.015f, 2.5f);
                    m.SetFloat("_EmitLevel", 0.40f);
                    m.SetFloat("_EmitStrength", 2.6f);
                    m.SetColor("_CloudColor", C("#3a2c30"));
                    m.SetVector("_Cloud", new Vector4(0.62f, 0.45f, 2.0f, 0.008f));
                    m.SetFloat("_Variation", 0.3f);
                    m.SetVector("_Cracks", new Vector4(1f, 2.8f, 0.022f, 1.8f));
                    m.SetColor("_CrackColor", C("#ff7a1f"));
                    break;
                case BodyType.GasGiant:
                    // 6 noise + 2 eddy. Turbulent bands round a storm oval, in one of three palettes.
                    switch (GasGiantVariant(visualSeed))
                    {
                        case 1:
                            Palette(m, "#1f4e6b", "#3d8ea6", "#9bd6d0", "#eaf7f2", 0.30f, 0.52f, 0.76f, 0.035f, 1.4f);
                            m.SetColor("_CrackColor", C("#173a5c"));
                            break;
                        case 2:
                            Palette(m, "#4e2a5c", "#9a4f7c", "#dc9fb2", "#f8e4ea", 0.30f, 0.52f, 0.76f, 0.035f, 1.4f);
                            m.SetColor("_CrackColor", C("#5e2466"));
                            break;
                        default:
                            Palette(m, "#8b4a36", "#cf8d58", "#efd2a2", "#f9eed6", 0.30f, 0.52f, 0.76f, 0.035f, 1.4f);
                            m.SetColor("_CrackColor", C("#b0472a"));
                            break;
                    }
                    m.SetFloat("_Banding", 0.9f);
                    m.SetFloat("_BandFreq", 13f);
                    m.SetFloat("_Variation", 0.3f);
                    m.SetFloat("_Turbulence", 1f);
                    m.SetVector("_Storm", StormCentre(visualSeed));
                    break;
                default:
                    // 6 noise + 4 cloud. Unsurveyed: muted, fogged over, deliberately giving nothing away.
                    Palette(m, "#2a3050", "#46507c", "#6670a2", "#98a1d2", 0.40f, 0.54f, 0.68f, 0.04f, 1.6f);
                    m.SetColor("_CloudColor", C("#aab3e6"));
                    m.SetVector("_Cloud", new Vector4(0.50f, 0.55f, 1.6f, 0.02f));
                    m.SetFloat("_Desaturate", 0.25f);
                    m.SetFloat("_Variation", 0.1f);
                    break;
            }
        }

        /// <summary>
        /// A gas giant's storm oval: object-space direction (it turns with the globe) and size.
        /// Mostly in the southern mid-latitudes, now and then in the north.
        /// </summary>
        private static Vector4 StormCentre(long visualSeed)
        {
            float lon = (visualSeed / 7 % 360) * Mathf.Deg2Rad;
            float lat = -Mathf.Lerp(0.22f, 0.42f, (visualSeed / 2531 % 100) / 100f);   // radians, south
            if (visualSeed / 89 % 4 == 0) lat = -lat * 0.8f;                              // one in four: north
            Vector3 d = new Vector3(Mathf.Cos(lat) * Mathf.Cos(lon), Mathf.Sin(lat), Mathf.Cos(lat) * Mathf.Sin(lon));
            float size = Mathf.Lerp(0.12f, 0.18f, (visualSeed / 613 % 100) / 100f);
            return new Vector4(d.x, d.y, d.z, size);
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
            // No planet surface features on a star (dim galaxy stars still show 30% of that path).
            m.SetFloat("_Variation", 0f);
            m.SetVector("_Craters", new Vector4(0f, 5.5f, 0.3f, 0.2f));
            m.SetVector("_Cracks", new Vector4(0f, 3f, 0.02f, 0f));
            m.SetVector("_Dunes", new Vector4(0f, 18f, 5f, 0f));
            m.SetColor("_ShallowColor", new Color(0.25f, 0.77f, 0.79f, 0f));
            m.SetFloat("_Gloss", 0f);
            m.SetFloat("_Turbulence", 0f);
            m.SetVector("_Storm", new Vector4(0f, -0.3f, 0.95f, 0f));
            m.SetFloat(TerraformId, 0f);
        }

        // ------------------------------------------------------------------ terraforming (v0.21.0)

        private static readonly int TerraformId = Shader.PropertyToID("_Terraform");
        private static readonly int TerraColorId = Shader.PropertyToID("_TerraColor");

        /// <summary>The habitable sky a thickened atmosphere turns towards: halo, rim and terminator.</summary>
        private static readonly Color HabitableSky = new Color(0.49f, 0.77f, 1f);

        /// <summary>
        /// How far a world's terraforming has come, per attribute, 0 to 1: the share of that
        /// attribute's stages done (TerraformCatalog). On a world with no atmosphere stage the air
        /// follows the whole project, so every terraformed world ends with a thicker, bluer sky.
        /// </summary>
        public struct TerraformLook
        {
            public float Air, Water, Heat, Life;

            public bool Any { get { return Air > 0f || Water > 0f || Heat > 0f || Life > 0f; } }

            /// <summary>The look of a world of this type with this many stages done. Deterministic.</summary>
            public static TerraformLook Of(BodyType type, int stagesDone)
            {
                var look = new TerraformLook();
                if (stagesDone <= 0 || !TerraformCatalog.Terraformable(type)) return look;
                look.Air = Share(type, TerraformAttribute.Atmosphere, stagesDone);
                if (TerraformCatalog.StepsOf(type, TerraformAttribute.Atmosphere) == 0)
                    look.Air = Mathf.Clamp01((float)stagesDone / TerraformCatalog.StageCount);
                look.Water = Share(type, TerraformAttribute.Water, stagesDone);
                look.Heat = Share(type, TerraformAttribute.Temperature, stagesDone);
                look.Life = Share(type, TerraformAttribute.Biosphere, stagesDone);
                return look;
            }

            private static float Share(BodyType type, TerraformAttribute a, int done)
            {
                int steps = TerraformCatalog.StepsOf(type, a);
                return steps > 0 ? Mathf.Clamp01((float)TerraformCatalog.StepsDone(type, a, done) / steps) : 0f;
            }

            /// <summary>Moves every channel towards <paramref name="target"/> by at most <paramref name="step"/>.</summary>
            public static TerraformLook Towards(TerraformLook from, TerraformLook target, float step)
            {
                return new TerraformLook
                {
                    Air = Mathf.MoveTowards(from.Air, target.Air, step),
                    Water = Mathf.MoveTowards(from.Water, target.Water, step),
                    Heat = Mathf.MoveTowards(from.Heat, target.Heat, step),
                    Life = Mathf.MoveTowards(from.Life, target.Life, step),
                };
            }

            public bool Same(TerraformLook o)
            {
                return Mathf.Approximately(Air, o.Air) && Mathf.Approximately(Water, o.Water)
                    && Mathf.Approximately(Heat, o.Heat) && Mathf.Approximately(Life, o.Life);
            }
        }

        /// <summary>
        /// The look of a world partway or fully terraformed: the type's own look (Apply), moved
        /// towards a habitable one. The halo thickens and turns sky blue with the air; seas rise
        /// in the lowlands of rocky and desert worlds with the water; the ice recedes on a frozen
        /// world and the lava dims on a volcanic one with the temperature; vegetation spreads with
        /// life (the shader's _Terraform). Everything here is a material property, so the cost per
        /// pixel stays that of the type (plus a few operations for the vegetation). Applying an
        /// untouched look gives exactly Apply's. Turns the city lights off, like Apply.
        /// </summary>
        public static void ApplyTerraform(Material m, Material halo, BodyType type, long visualSeed, TerraformLook t)
        {
            Apply(m, type, visualSeed);
            Color atmosphere = Atmosphere(type, visualSeed);
            float strength = AtmosphereStrength(type);
            if (halo != null)
            {
                halo.SetColor("_BaseColor", Color.Lerp(atmosphere, HabitableSky, t.Air));
                halo.SetFloat("_Intensity", Mathf.Lerp(strength, Mathf.Max(strength, 0.95f), t.Air));
                halo.SetFloat("_Falloff", Mathf.Lerp(2f, 1.35f, t.Air));   // a lower falloff is a thicker shell
            }
            if (!t.Any) return;

            m.SetColor("_RimColor", Color.Lerp(atmosphere, HabitableSky, t.Air));
            m.SetFloat("_RimStrength", Mathf.Lerp(strength, Mathf.Max(strength, 0.8f), t.Air));
            // More, whiter cloud as the air thickens (and the ash clears over a cooled volcanic world).
            Vector4 cloud = m.GetVector("_Cloud");
            cloud.y = Mathf.Lerp(cloud.y, Mathf.Max(cloud.y, 0.5f), t.Air);
            m.SetVector("_Cloud", cloud);
            m.SetColor("_CloudColor", Color.Lerp(m.GetColor("_CloudColor"), Color.white, Mathf.Max(t.Air, t.Heat)));
            m.SetFloat(TerraformId, t.Life);
            m.SetColor(TerraColorId, C(type == BodyType.Ocean ? "#3f9a52" : type == BodyType.Desert ? "#6f9a3c" : "#4f9442"));

            switch (type)
            {
                case BodyType.Rocky:
                    // Seas fill the lowest step (the palette gives the sea its colour), with shallows.
                    Sea(m, 0.40f, "#154a86", t.Water);
                    Blend(m, "_ColB", "#6f6a4c", t.Life * 0.5f);
                    m.SetVector("_Craters", new Vector4(Mathf.Lerp(1f, 0.45f, Mathf.Max(t.Water, t.Life)), 5.5f, 0.32f, 0.22f));
                    break;
                case BodyType.Desert:
                    Sea(m, 0.36f, "#164c84", t.Water);
                    Blend(m, "_ColB", "#b98a4e", t.Life * 0.5f);
                    m.SetFloat("_Banding", Mathf.Lerp(0.35f, 0.12f, t.Water));
                    m.SetVector("_Dunes", new Vector4(Mathf.Lerp(1f, 0.25f, Mathf.Max(t.Water, t.Life)), 18f, 5f, 0f));
                    break;
                case BodyType.Frozen:
                    // The caps shrink towards the poles and the pale ice thaws to tundra.
                    m.SetFloat("_PoleStart", Mathf.Lerp(0.72f, 0.93f, t.Heat));
                    Blend(m, "_ColB", "#7d9a78", t.Heat * 0.85f);
                    Blend(m, "_ColC", "#a9b9a4", t.Heat * 0.6f);
                    m.SetVector("_Cracks", new Vector4(Mathf.Lerp(0.8f, 0.15f, t.Heat), 3.2f, 0.035f, 0f));
                    Blend(m, "_ColA", "#1a5aa0", t.Water);
                    m.SetColor("_ShallowColor", new Color(0.24f, 0.74f, 0.80f, 0.035f * t.Water));
                    break;
                case BodyType.Volcanic:
                    // The lava cools to dark basalt and its glow dies away.
                    m.SetFloat("_EmitStrength", Mathf.Lerp(2.6f, 0.2f, t.Heat));
                    Blend(m, "_ColA", "#4a4440", t.Heat);
                    Blend(m, "_ColB", "#3e3634", t.Heat);
                    m.SetVector("_Cracks", new Vector4(1f, 2.8f, 0.022f, Mathf.Lerp(1.8f, 0.15f, t.Heat)));
                    Blend(m, "_CrackColor", "#4a3530", t.Heat);
                    break;
                case BodyType.Ocean:
                    m.SetFloat("_PoleStart", Mathf.Lerp(0.84f, 0.95f, t.Heat));
                    Blend(m, "_ColD", "#5f8a4a", t.Life);
                    break;
            }
        }

        /// <summary>
        /// Fills the lowest palette step with sea, its shoreline rising to <paramref name="level"/>
        /// (the step's own top) as the water comes in: a partly watered world has smaller seas, not
        /// shallower ones. The sea takes the step's colour, so the step turns <paramref name="deep"/>
        /// (in the first quarter of the blend, so it never shows as a muddy half-colour).
        /// </summary>
        private static void Sea(Material m, float level, string deep, float water)
        {
            if (water <= 0f) return;
            float shore = Mathf.Lerp(level - 0.1f, level, water);
            m.SetFloat("_SeaLevel", shore);
            Vector4 steps = m.GetVector("_Steps");
            steps.x = shore;
            m.SetVector("_Steps", steps);
            float k = Mathf.Clamp01(water * 4f);
            Blend(m, "_ColA", deep, k);
            m.SetColor("_ShallowColor", new Color(0.24f, 0.74f, 0.80f, 0.035f * k));
        }

        private static void Blend(Material m, string property, string target, float k)
        {
            if (k <= 0f) return;
            m.SetColor(property, Color.Lerp(m.GetColor(property), C(target), Mathf.Clamp01(k)));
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
