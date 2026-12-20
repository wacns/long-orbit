using System.Collections.Generic;
using LongOrbit.Core;
using UnityEngine;

namespace LongOrbit.Client
{
    /// <summary>
    /// The curated look of each world type: palette, surface pattern, clouds and atmosphere.
    /// Everything is a parameter of the LongOrbit/Planet shader. Apply alone gives the procedural
    /// look (the app icon, stars, worlds before their bake); Bind (v0.27.0) adds the baked look of
    /// a world in the game: its surface cube (PlanetBaker), biome LUT and close-range detail.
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
                case BodyType.Volcanic: return 0.028f;   // tune1: 0.04 read as a lumpy potato in close-up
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
            ApplyTerraformProcedural(m, halo, type, visualSeed, t);
            // The baked look (v0.27.0) of a bound world follows too: its biome colours and
            // temperature. Never a re-bake: the cube holds only the shape.
            ReassertBind(m, type, visualSeed, t);
        }

        /// <summary>ApplyTerraform as it was before the baked look: the shared material properties only.</summary>
        private static void ApplyTerraformProcedural(Material m, Material halo, BodyType type, long visualSeed, TerraformLook t)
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

        // ------------------------------------------------------------------ the baked look (v0.27.0)
        //
        // A bound world (Bind) is drawn by the frame shader from its baked cube (PlanetBaker): height,
        // moisture, features and clouds come from the cube, colour from a per-world biome LUT built
        // here, close-range grain from the CC0 terrain layers (ArtCatalog). Bind sets only properties
        // the procedural path never reads, so with _Baked 0 (nothing baked) the look is unchanged.
        // Apply never touches them, nor _Baked, _PlanetCube, _PlanetCubeSize, _SiteData or _SiteCount.

        private static readonly int BakeModeId = Shader.PropertyToID("_BakeMode");
        private static readonly int ReliefStrengthId = Shader.PropertyToID("_ReliefStrength");
        private static readonly int AirlessId = Shader.PropertyToID("_Airless");
        private static readonly int GlintRoughnessId = Shader.PropertyToID("_GlintRoughness");
        private static readonly int LutTempId = Shader.PropertyToID("_LutTemp");
        private static readonly int DetailLayersId = Shader.PropertyToID("_DetailLayers");
        private static readonly int DetailFrameId = Shader.PropertyToID("_DetailFrame");
        private static readonly int GasWindId = Shader.PropertyToID("_GasWind");
        private static readonly int BiomeLutId = Shader.PropertyToID("_BiomeLut");
        private static readonly int BlackbodyLutId = Shader.PropertyToID("_BlackbodyLut");
        private static readonly int SeaLevelId = Shader.PropertyToID("_SeaLevel");

        /// <summary>Biome LUT size of a world with a surface: height (x) by temperature (y). A gas giant's is LutWidth x 1.</summary>
        public const int LutWidth = 256, LutHeight = 16;

        /// <summary>What Bind recorded about one frame material.</summary>
        private sealed class BoundLook
        {
            public Renderer Renderer;
            public bool HadRenderer;
            public BodyType Type;
            public long Seed;
            public Texture2D Lut;
            public int LutKey = int.MinValue;   // quantised terraform look the LUT was built for
        }

        private static readonly Dictionary<Material, BoundLook> Bound = new Dictionary<Material, BoundLook>();
        private static readonly List<Material> DeadScratch = new List<Material>();
        private static readonly Color32[] TerrainPixels = new Color32[LutWidth * LutHeight];
        private static readonly Color32[] GasPixels = new Color32[LutWidth];
        private static Texture2D _blackbody;

        /// <summary>
        /// Gives a world's frame material the baked look of its type and seed: the per-world frame
        /// properties, its biome LUT and the shared lava ramp, then the baked cube (PlanetBaker.Bind).
        /// Call after <see cref="Apply"/> (ApplyBodyLook); ApplyTerraform keeps it in step from then on.
        /// The same key again rebuilds nothing but the properties.
        /// </summary>
        public static void Bind(Renderer r, Material m, BodyType type, long visualSeed)
        {
            if (m == null) return;
            BoundLook b;
            if (!Bound.TryGetValue(m, out b))
            {
                b = new BoundLook();
                Bound[m] = b;
            }
            if (b.Type != type || b.Seed != visualSeed) b.LutKey = int.MinValue;
            b.Renderer = r;
            b.HadRenderer = r != null;
            b.Type = type;
            b.Seed = visualSeed;
            WriteBindProperties(m, b, default(TerraformLook));
            PlanetBaker.Bind(r, m, type, visualSeed);
        }

        /// <summary>ApplyTerraform's last step: a bound material gets its terraformed LUT and temperature (never a re-bake).</summary>
        private static void ReassertBind(Material m, BodyType type, long visualSeed, TerraformLook t)
        {
            BoundLook b;
            if (m == null || !Bound.TryGetValue(m, out b) || b.Type != type || b.Seed != visualSeed) return;
            WriteBindProperties(m, b, t);
        }

        /// <summary>Every property Bind owns, for the terraformed look <paramref name="t"/> (untouched: default).</summary>
        private static void WriteBindProperties(Material m, BoundLook b, TerraformLook t)
        {
            BodyType type = b.Type;
            long seed = b.Seed;
            m.SetFloat(BakeModeId, type == BodyType.GasGiant ? 1f : 0f);
            m.SetFloat(ReliefStrengthId, ReliefStrength(type));
            // Lommel-Seeliger: half on rocky worlds (tune1: in full it flattened their relief; it
            // fades out as terraforming brings air), in full on the fogged unknown ones.
            m.SetFloat(AirlessId, type == BodyType.Rocky ? 0.5f * (1f - Mathf.Clamp01(t.Air)) : type == BodyType.Unknown ? 1f : 0f);
            m.SetFloat(GlintRoughnessId, Mathf.Lerp(0.08f, 0.16f, Hash01(seed, 11)));
            Vector4 lutTemp = BaseLutTemp(type, seed);
            lutTemp.x += HeatShift(type) * t.Heat;

            // The shore. The baked height is equalised (the share of the surface below a height is
            // that height), so on a world that terraforming floods (rocky, desert) the baked sea is
            // the water's share of its final sea: it grows from nothing, where the procedural shore
            // (Sea) starts at most of its final level. Quantised to 1/128 and given to the frame
            // shader (_LutTemp.w) and the LUT alike, so the water mask and the sea colours always
            // agree. Every other world keeps _SeaLevel (_LutTemp.w < 0).
            float seaShare = BakedSeaShare(type);
            int seaKey = 0;
            float sea;
            if (seaShare > 0f)
            {
                int q = Mathf.RoundToInt(seaShare * Mathf.Clamp01(t.Water) * 128f);
                sea = q / 128f;
                lutTemp.w = sea;
                seaKey = q + 1;
            }
            else
            {
                sea = m.HasProperty(SeaLevelId) ? m.GetFloat(SeaLevelId) : 0f;
                lutTemp.w = -1f;
            }
            m.SetVector(LutTempId, lutTemp);
            m.SetVector(DetailLayersId, DetailLayers(type, seed));
            m.SetVector(DetailFrameId, DetailFrame(seed));
            m.SetVector(GasWindId, GasWind(type, seed));
            m.SetTexture(BlackbodyLutId, BlackbodyLut());

            // The LUT follows the terraformed look in 1/32 steps per channel (and the baked shore in
            // its 1/128 steps), so a 3-second blend uploads it up to about 80 times.
            int key = Quantise(t.Water) | Quantise(t.Heat) << 6 | Quantise(t.Life) << 12 | seaKey << 18;
            if (b.Lut == null || key != b.LutKey)
            {
                b.Lut = BuildLut(b.Lut, type, seed, t, sea);
                b.LutKey = key;
            }
            m.SetTexture(BiomeLutId, b.Lut);
        }

        private static int Quantise(float v) { return Mathf.Clamp(Mathf.RoundToInt(v * 32f), 0, 32); }

        /// <summary>The share of a baked world's surface that is sea once its water stage is done (as Sea's level in ApplyTerraform); 0 where terraforming brings no sea.</summary>
        private static float BakedSeaShare(BodyType type)
        {
            return type == BodyType.Rocky ? 0.40f : type == BodyType.Desert ? 0.36f : 0f;
        }

        /// <summary>Destroys the LUTs of materials (or globes) that are gone. PlanetBaker calls it every frame.</summary>
        internal static void PruneLuts()
        {
            if (Bound.Count == 0) return;
            DeadScratch.Clear();
            foreach (var kv in Bound)
                if (kv.Key == null || (kv.Value.HadRenderer && kv.Value.Renderer == null)) DeadScratch.Add(kv.Key);
            foreach (var m in DeadScratch)
            {
                DestroyTexture(Bound[m].Lut);
                Bound.Remove(m);
            }
            DeadScratch.Clear();
        }

        private static void DestroyTexture(Texture t)
        {
            if (t == null) return;
            if (Application.isPlaying) Object.Destroy(t);
            else Object.DestroyImmediate(t);
        }

        // ------------------------------------------------------------------ per-world frame properties

        /// <summary>
        /// Strength of the baked height normal (1 = 0.03 radius per unit of baked height). tune1: at 1
        /// a 0.1 rad crater tilted the light by only about 5 degrees, so the rocky colony ground read
        /// flat; rocky worlds now take 2, the others a little more than before. Gas giants none.
        /// </summary>
        private static float ReliefStrength(BodyType type)
        {
            switch (type)
            {
                case BodyType.Rocky: return 2f;
                case BodyType.Volcanic: return 1.4f;
                case BodyType.Desert: return 0.6f;   // the terrace risers would outline every step
                case BodyType.Ocean: return 1.3f;   // land only (the frame shader masks the sea)
                case BodyType.Frozen: return 1f;
                case BodyType.GasGiant: return 0f;
                default: return 0.6f;
            }
        }

        /// <summary>
        /// _LutTemp: temperature = saturate(x + (1 - |latitude|) * y + (moisture - 0.5) * z). Frozen
        /// worlds are cold to the equator, desert and volcanic ones hot, each a little off by seed.
        /// </summary>
        private static Vector4 BaseLutTemp(BodyType type, long seed)
        {
            float j = (Hash01(seed, 21) - 0.5f) * 0.1f;
            switch (type)
            {
                case BodyType.Rocky: return new Vector4(0.10f + j, 0.80f, 0.15f, 0f);
                case BodyType.Desert: return new Vector4(0.32f + j, 0.65f, 0.12f, 0f);
                case BodyType.Frozen: return new Vector4(-0.10f + j, 0.45f, 0.10f, 0f);
                case BodyType.Ocean: return new Vector4(0.05f + j, 0.85f, 0.15f, 0f);
                case BodyType.Volcanic: return new Vector4(0.35f + j, 0.60f, 0.10f, 0f);
                case BodyType.GasGiant: return new Vector4(0f, 1f, 0.15f, 0f);
                default: return new Vector4(0.10f + j, 0.70f, 0.15f, 0f);
            }
        }

        /// <summary>How far the Heat channel of terraforming moves the temperature: a frozen world warms, a volcanic one cools.</summary>
        private static float HeatShift(BodyType type)
        {
            switch (type)
            {
                case BodyType.Frozen: return 0.45f;
                case BodyType.Volcanic: return -0.35f;
                case BodyType.Ocean: return 0.12f;
                default: return 0.1f;
            }
        }

        /// <summary>
        /// _DetailLayers: the two terrain layers (ArtCatalog.Terrain*), a seeded tiling of 10 to 24
        /// repeats per unit of direction and the strength. A tile then spans about 17 to 40 px on a
        /// phone's hero globe, so the layers are read near mip 5 and their own rock, dune and snow
        /// features still show (finer tilings average them to flat).
        /// </summary>
        private static Vector4 DetailLayers(BodyType type, long seed)
        {
            float tiling = Mathf.Lerp(10f, 24f, Hash01(seed, 13));
            switch (type)
            {
                case BodyType.Rocky: return new Vector4(ArtCatalog.TerrainRock, ArtCatalog.TerrainRegolith, tiling, 0.85f);
                case BodyType.Desert: return new Vector4(ArtCatalog.TerrainDunes, ArtCatalog.TerrainCracked, tiling, 0.7f);
                case BodyType.Frozen: return new Vector4(ArtCatalog.TerrainSnow, ArtCatalog.TerrainRock, tiling, 0.7f);
                case BodyType.Volcanic: return new Vector4(ArtCatalog.TerrainBasalt, ArtCatalog.TerrainCracked, tiling, 0.85f);
                case BodyType.Ocean: return new Vector4(ArtCatalog.TerrainRock, ArtCatalog.TerrainDunes, tiling, 0.6f);
                case BodyType.GasGiant: return new Vector4(ArtCatalog.TerrainRock, ArtCatalog.TerrainRegolith, tiling, 0f);
                default: return new Vector4(ArtCatalog.TerrainRegolith, ArtCatalog.TerrainRock, tiling, 0.5f);
            }
        }

        /// <summary>_DetailFrame: a seeded rotation (uniform over all rotations) of the detail projection, as a quaternion xyzw.</summary>
        private static Vector4 DetailFrame(long seed)
        {
            float u1 = Hash01(seed, 14), u2 = Hash01(seed, 15) * Mathf.PI * 2f, u3 = Hash01(seed, 16) * Mathf.PI * 2f;
            float a = Mathf.Sqrt(1f - u1), b = Mathf.Sqrt(u1);
            return new Vector4(a * Mathf.Sin(u2), a * Mathf.Cos(u2), b * Mathf.Sin(u3), b * Mathf.Cos(u3));
        }

        /// <summary>
        /// _GasWind of a gas giant: equatorial drift in rad/s (one in four turns the other way), the
        /// shear between the jets in rad/s (30 to 80% of the drift, so the jets slide past each other
        /// slowly: the frame shader loops it over 0.03 rad, one loop every 4 to 25 s) and their
        /// frequency in latitude. Zero for every other world.
        /// </summary>
        private static Vector4 GasWind(BodyType type, long seed)
        {
            if (type != BodyType.GasGiant) return Vector4.zero;
            float speed = Mathf.Lerp(0.004f, 0.01f, Hash01(seed, 17)) * (Hash01(seed, 18) < 0.25f ? -1f : 1f);
            float shear = Mathf.Abs(speed) * Mathf.Lerp(0.3f, 0.8f, Hash01(seed, 19));
            return new Vector4(speed, shear, Mathf.Lerp(5f, 11f, Hash01(seed, 20)), 0f);
        }

        /// <summary>A hash of the seed and a salt in [0, 1): every seeded choice of the baked look. Deterministic everywhere.</summary>
        private static float Hash01(long seed, int salt)
        {
            unchecked
            {
                ulong z = (ulong)seed * 0x9E3779B97F4A7C15UL + (ulong)salt * 0xBF58476D1CE4E5B9UL + 0x94D049BB133111EBUL;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                z ^= z >> 31;
                return (z >> 40) / 16777216f;
            }
        }

        // ------------------------------------------------------------------ the biome LUT

        /// <summary>Builds (or refills) a world's biome LUT. Colours are written as gamma values into an sRGB texture, like material colours.</summary>
        private static Texture2D BuildLut(Texture2D lut, BodyType type, long seed, TerraformLook t, float sea)
        {
            bool gas = type == BodyType.GasGiant;
            int height = gas ? 1 : LutHeight;
            if (lut == null || lut.width != LutWidth || lut.height != height)
            {
                DestroyTexture(lut);
                lut = new Texture2D(LutWidth, height, TextureFormat.RGBA32, false, false)
                {
                    name = "BiomeLut " + type,
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                    hideFlags = HideFlags.DontSave,
                };
            }
            if (gas)
            {
                FillGasLut(GasPixels, seed);
                lut.SetPixels32(GasPixels);
            }
            else
            {
                FillTerrainLut(TerrainPixels, type, seed, t, sea);
                lut.SetPixels32(TerrainPixels);
            }
            lut.Apply(false, false);
            return lut;
        }

        /// <summary>
        /// Seeded anchors along 0..1 (8 to 16, the ends included): positions jittered about an even
        /// spread, colours sampled from <paramref name="ramp"/> with an HSV jitter, all shifted by
        /// one seeded hue, saturation and value per world.
        /// </summary>
        private static void Anchors(Color[] ramp, long seed, int salt, float hueShift, float satScale, float valScale, out float[] pos, out Color[] col)
        {
            int n = 8 + Mathf.Min(8, (int)(Hash01(seed, salt) * 9f));
            pos = new float[n];
            col = new Color[n];
            for (int i = 0; i < n; i++)
            {
                pos[i] = i == 0 ? 0f : i == n - 1 ? 1f : Mathf.Clamp01((i + (Hash01(seed, salt + 1 + i) - 0.5f) * 0.7f) / (n - 1));
                Color c = SampleRamp(ramp, pos[i]);
                float h, s, v;
                Color.RGBToHSV(c, out h, out s, out v);
                // Per-anchor jitter kept small (tune1): wider, it put contour stripes of alternating
                // value across the land (the half-terraformed desert read as a heat map).
                h = Mathf.Repeat(h + hueShift + (Hash01(seed, salt + 40 + i) - 0.5f) * 0.03f, 1f);
                s = Mathf.Clamp01(s * satScale * Mathf.Lerp(0.93f, 1.07f, Hash01(seed, salt + 80 + i)));
                v = Mathf.Clamp01(v * valScale * Mathf.Lerp(0.95f, 1.05f, Hash01(seed, salt + 120 + i)));
                col[i] = Color.HSVToRGB(h, s, v);
            }
            System.Array.Sort(pos, col);
        }

        /// <summary>Smooth (C1) interpolation through anchors: no hard steps anywhere.</summary>
        private static Color SampleAnchors(float[] pos, Color[] col, float x)
        {
            if (x <= pos[0]) return col[0];
            for (int i = 1; i < pos.Length; i++)
            {
                if (x > pos[i]) continue;
                float span = pos[i] - pos[i - 1];
                float k = span > 1e-5f ? (x - pos[i - 1]) / span : 1f;
                return Color.Lerp(col[i - 1], col[i], k * k * (3f - 2f * k));
            }
            return col[col.Length - 1];
        }

        /// <summary>Piecewise-linear sample of a colour ramp at <paramref name="x"/> in 0..1.</summary>
        private static Color SampleRamp(Color[] ramp, float x)
        {
            float f = Mathf.Clamp01(x) * (ramp.Length - 1);
            int i = Mathf.Min((int)f, ramp.Length - 2);
            return Color.Lerp(ramp[i], ramp[i + 1], f - i);
        }

        private static Color[] Ramp(params string[] hex)
        {
            var ramp = new Color[hex.Length];
            for (int i = 0; i < hex.Length; i++) ramp[i] = C(hex[i]);
            return ramp;
        }

        /// <summary>The bare ground of a type from lowland to highland (gamma), after its procedural palette.</summary>
        private static Color[] AridRamp(BodyType type, long seed)
        {
            switch (type)
            {
                case BodyType.Rocky:
                    // Rust and tan worlds, now and then a grey, airless-moon one. tune1: the low end
                    // lifted (the first build's colony ground read as near-black grey).
                    return Hash01(seed, 30) < 0.35f
                        ? Ramp("#55524f", "#736e69", "#948e86", "#b3ada3", "#d2ccc2")
                        : Ramp("#604739", "#7f5944", "#9c7052", "#c0946b", "#e4c69d");
                // tune1: a little less saturated, so the highlands are sand, not yellow paint.
                case BodyType.Desert: return Ramp("#94472a", "#ad5631", "#d68646", "#e8b06e", "#f6dcaa");
                case BodyType.Frozen: return Ramp("#8fbfdc", "#b6dcef", "#d3effb", "#eef8fd", "#ffffff");
                case BodyType.Ocean: return Ramp("#6f6447", "#8d7d55", "#9c8a66", "#8a8478", "#b9b4aa");
                case BodyType.Volcanic: return Ramp("#1c1518", "#2b1f25", "#3d2c30", "#5e4344", "#6d5a4a");
                default: return Ramp("#2a3050", "#46507c", "#6670a2", "#98a1d2");
            }
        }

        /// <summary>Water from the shore (shallow) through mid depth to the deep, by type (gamma).</summary>
        private static void WaterColours(BodyType type, out Color shallow, out Color mid, out Color deep)
        {
            switch (type)
            {
                case BodyType.Ocean: shallow = new Color(0.24f, 0.74f, 0.80f); mid = C("#155a9e"); deep = C("#0b2f6e"); break;
                case BodyType.Rocky: shallow = C("#3aa3b0"); mid = C("#1f5f9e"); deep = C("#0f3566"); break;
                case BodyType.Desert: shallow = C("#47b3b5"); mid = C("#1e6aa0"); deep = C("#12406f"); break;
                case BodyType.Frozen: shallow = C("#7cc0dc"); mid = C("#2a6ea8"); deep = C("#163f6e"); break;
                default: shallow = C("#4f6f80"); mid = C("#2d4560"); deep = C("#1b2a40"); break;
            }
        }

        /// <summary>
        /// The 256x16 LUT of a world with a surface. x is the baked height (equalised, so x is also
        /// the share of the surface below it): below the sea level it is water, shallow at the shore
        /// to deep; above it the ground from lowland to highland. y is the temperature, polar (0) to
        /// equatorial (1). Moisture (an ocean world's own, plus terraformed life) tilts the ground from
        /// the bare (arid) anchors towards vegetation, which follows the temperature: tundra, forest,
        /// temperate green, steppe. Thawed ice, cooled lava, frost and damp shores follow the
        /// temperature and terraforming too.
        /// </summary>
        private static void FillTerrainLut(Color32[] pixels, BodyType type, long seed, TerraformLook t, float sea)
        {
            float hueShift = (Hash01(seed, 3) - 0.5f) * 0.07f;
            float satScale = Mathf.Lerp(0.82f, 1.18f, Hash01(seed, 4));
            float valScale = Mathf.Lerp(0.92f, 1.08f, Hash01(seed, 5));
            float[] pos;
            Color[] arid;
            Anchors(AridRamp(type, seed), seed, 1000, hueShift, satScale, valScale, out pos, out arid);

            // Vegetation, slightly different on every world.
            float vegHue = (Hash01(seed, 6) - 0.5f) * 0.06f;
            Color tundra = Shift(C("#7f8667"), vegHue), forest = Shift(C("#2f6b34"), vegHue);
            Color temperate = Shift(C(type == BodyType.Ocean ? "#3f9a52" : type == BodyType.Desert ? "#6f9a3c" : "#4f9442"), vegHue);
            Color steppe = Shift(C("#a59a5a"), vegHue);
            Color thaw = C("#7d9a78"), thawHigh = C("#a9b9a4"), cooled = C("#4a4440"), cooledHigh = C("#3e3634");
            Color frost = new Color(0.86f, 0.89f, 0.93f), sand = C("#c9b47e"), seaIce = C("#d9ecf5");

            float moisture = type == BodyType.Ocean ? Mathf.Lerp(0.55f, 0.95f, Hash01(seed, 9)) : 0f;
            float lifeGain = type == BodyType.Rocky ? 0.75f : type == BodyType.Desert ? 0.6f : type == BodyType.Frozen ? 0.6f
                           : type == BodyType.Volcanic ? 0.55f : type == BodyType.Ocean ? 0.3f : 0f;
            moisture = Mathf.Clamp01(moisture + t.Life * lifeGain);
            bool beaches = type == BodyType.Ocean || t.Water > 0f;

            Color shallow, mid, deep;
            WaterColours(type, out shallow, out mid, out deep);
            float waterHue = (Hash01(seed, 8) - 0.5f) * 0.05f;
            shallow = Shift(shallow, waterHue);
            mid = Shift(mid, waterHue);
            deep = Shift(deep, waterHue);

            for (int y = 0; y < LutHeight; y++)
            {
                float temp = y / (float)(LutHeight - 1);
                for (int x = 0; x < LutWidth; x++)
                {
                    float h = (x + 0.5f) / LutWidth;
                    Color c;
                    if (h < sea)
                    {
                        float depth = (sea - h) / Mathf.Max(sea, 1e-3f);
                        // A narrow shelf (the first 6% of the depth), then the open sea darkens to the deep.
                        c = depth < 0.06f ? Color.Lerp(shallow, mid, Smooth(0f, 0.06f, depth)) : Color.Lerp(mid, deep, Smooth(0.06f, 0.45f, depth));
                        c = Color.Lerp(c, Color.Lerp(c, new Color(0.45f, 0.5f, 0.56f), 0.5f), 0.3f * Smooth(0.3f, 0f, temp));
                        if (type == BodyType.Frozen) c = Color.Lerp(c, seaIce, Smooth(0.3f, 0.1f, temp));   // a frozen sea until it warms
                    }
                    else
                    {
                        float u = sea < 1f ? (h - sea) / (1f - sea) : 1f;   // land elevation, 0 at the shore
                        c = SampleAnchors(pos, arid, u);
                        if (type == BodyType.Frozen) c = Color.Lerp(c, Color.Lerp(thaw, thawHigh, u), Smooth(0.35f, 0.65f, temp));
                        else if (type == BodyType.Volcanic) c = Color.Lerp(c, Color.Lerp(cooled, cooledHigh, u), Smooth(0.5f, 0.2f, temp));
                        else
                        {
                            c = Color.Lerp(c, Color.Lerp(c, frost, 0.6f), 0.45f * Smooth(0.22f, 0f, temp));
                            c = Color.Lerp(c, new Color(c.r * 1.06f, c.g * 0.96f, c.b * 0.86f), 0.6f * Smooth(0.8f, 1f, temp));
                        }
                        // Damp ground along new shores.
                        c *= 1f - 0.15f * t.Water * (1f - Smooth(0f, 0.35f, u));

                        if (moisture > 0f)
                        {
                            Color veg = Color.Lerp(tundra, forest, Smooth(0.25f, 0.45f, temp));
                            veg = Color.Lerp(veg, temperate, Smooth(0.55f, 0.72f, temp));
                            veg = Color.Lerp(veg, steppe, Smooth(0.8f, 0.95f, temp));
                            float lush = moisture * Smooth(0.06f, 0.2f, temp) * (1f - Smooth(0.55f, 0.88f, u));
                            c = Color.Lerp(c, veg, lush);
                        }
                        if (beaches) c = Color.Lerp(c, sand, 0.55f * (1f - Smooth(0f, 0.035f, u)) * Smooth(0.1f, 0.3f, temp));
                    }
                    c.a = 1f;
                    pixels[y * LutWidth + x] = c;
                }

                // The shore: the colour would step from water to ground between two texels, which a
                // hero globe shows as a hard, crawling coastline. Blended over ShoreTexels each side
                // instead (about a pixel there); the frame shader's water mask is antialiased itself.
                if (sea > 0f && sea < 1f)
                {
                    int row = y * LutWidth;
                    int xa = Mathf.Clamp(Mathf.FloorToInt((sea * LutWidth - 0.5f) - ShoreTexels), 0, LutWidth - 1);
                    int xb = Mathf.Clamp(Mathf.CeilToInt((sea * LutWidth - 0.5f) + ShoreTexels), 0, LutWidth - 1);
                    Color32 ca = pixels[row + xa], cb = pixels[row + xb];
                    for (int x = xa + 1; x < xb; x++) pixels[row + x] = Color32.Lerp(ca, cb, (x - xa) / (float)(xb - xa));
                }
            }
        }

        /// <summary>LUT texels each side of the shore over which water blends into ground.</summary>
        private const int ShoreTexels = 3;

        /// <summary>
        /// The 256x1 band LUT of a gas giant: x is the baked band value, dark belts (low) to pale
        /// zones (high). tune1: the ramp is monotonic in lightness, so a smooth change of band value
        /// (band edges, streaks, mip blending) stays a smooth change of shade; the old LUT put 8 to
        /// 16 anchors of random lightness along x, which drew marbled contours across every edge.
        /// The family follows the world's palette variant (the halo's colour, see Atmosphere); each
        /// world gets its own hue offset, a slow hue drift from belts to zones, saturation, contrast
        /// and one narrow accent belt colour.
        /// </summary>
        private static void FillGasLut(Color32[] pixels, long seed)
        {
            Color[] ramp;
            switch (GasGiantVariant(seed))
            {
                case 1: ramp = Ramp("#143a52", "#1f4e6b", "#3d8ea6", "#9bd6d0", "#eaf7f2"); break;
                case 2: ramp = Ramp("#3a1e46", "#4e2a5c", "#9a4f7c", "#dc9fb2", "#f8e4ea"); break;
                default: ramp = Ramp("#5e3022", "#8b4a36", "#c07f52", "#e3c296", "#f7ead2"); break;
            }
            float hueShift = (Hash01(seed, 31) - 0.5f) * 0.10f;
            float satScale = Mathf.Lerp(0.75f, 1.05f, Hash01(seed, 32));
            float contrast = Mathf.Lerp(0.8f, 1.1f, Hash01(seed, 33));
            float accentHue = (Hash01(seed, 34) - 0.5f) * 0.12f;
            float accentPos = Mathf.Lerp(0.15f, 0.55f, Hash01(seed, 35));
            float drift = (Hash01(seed, 36) - 0.5f) * 0.06f;
            for (int x = 0; x < LutWidth; x++)
            {
                float t = (x + 0.5f) / LutWidth;
                Color c = SampleRamp(ramp, Mathf.Clamp01(0.5f + (t - 0.5f) * contrast));
                float h, s, b;
                Color.RGBToHSV(c, out h, out s, out b);
                float k = (t - accentPos) / 0.07f;
                float accent = Mathf.Exp(-k * k);
                h += hueShift + drift * (t - 0.5f) + accentHue * accent;
                s = Mathf.Clamp01(s * satScale * (1f + 0.25f * accent));
                c = Color.HSVToRGB(Mathf.Repeat(h, 1f), s, b);
                c.a = 1f;
                pixels[x] = c;
            }
        }

        private static Color Shift(Color c, float hue)
        {
            float h, s, v;
            Color.RGBToHSV(c, out h, out s, out v);
            return Color.HSVToRGB(Mathf.Repeat(h + hue, 1f), s, v);
        }

        private static float Smooth(float a, float b, float x)
        {
            float k = Mathf.Clamp01((x - a) / (b - a));
            return k * k * (3f - 2f * k);
        }

        // ------------------------------------------------------------------ the lava ramp

        /// <summary>
        /// The shared 256x1 lava ramp (sRGB): x is the heat a volcanic world's bake writes (0 cold
        /// crust, 1 a molten seam), the colour that of a black body from 1000 K to 1800 K and the
        /// brightness rising with it (black below x = 0.25). The frame multiplies it by _EmitStrength.
        /// </summary>
        public static Texture2D BlackbodyLut()
        {
            if (_blackbody != null) return _blackbody;
            _blackbody = new Texture2D(LutWidth, 1, TextureFormat.RGBA32, false, false)
            {
                name = "BlackbodyLut",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave,
            };
            var pixels = new Color32[LutWidth];
            for (int i = 0; i < LutWidth; i++)
            {
                float x = i / (float)(LutWidth - 1);
                float kelvin = Mathf.Lerp(1000f, 1800f, x);
                Color chroma = BlackbodyChroma(kelvin);
                float glow = Mathf.Pow(Mathf.Clamp01((x - 0.25f) / 0.75f), 1.3f) * Mathf.Pow(kelvin / 1800f, 4f);
                pixels[i] = new Color(Mathf.LinearToGammaSpace(chroma.r * glow), Mathf.LinearToGammaSpace(chroma.g * glow),
                                      Mathf.LinearToGammaSpace(chroma.b * glow), 1f);
            }
            _blackbody.SetPixels32(pixels);
            _blackbody.Apply(false, false);
            return _blackbody;
        }

        /// <summary>
        /// Linear sRGB colour of a black body at <paramref name="kelvin"/>, brightest channel 1: Planck's
        /// law over 380-780 nm weighed by the CIE 1931 observer (the analytic fit of Wyman, Sloan and
        /// Shirley 2013), then XYZ to linear sRGB, out-of-gamut parts clipped.
        /// </summary>
        private static Color BlackbodyChroma(float kelvin)
        {
            double X = 0, Y = 0, Z = 0;
            for (int nm = 380; nm <= 780; nm += 5)
            {
                double l = nm;
                double planck = 1.0 / (System.Math.Pow(l * 1e-3, 5.0) * (System.Math.Exp(1.4388e7 / (l * kelvin)) - 1.0));
                X += planck * (1.056 * Lobe(l, 599.8, 37.9, 31.0) + 0.362 * Lobe(l, 442.0, 16.0, 26.7) - 0.065 * Lobe(l, 501.1, 20.4, 26.2));
                Y += planck * (0.821 * Lobe(l, 568.8, 46.9, 40.5) + 0.286 * Lobe(l, 530.9, 16.3, 31.1));
                Z += planck * (1.217 * Lobe(l, 437.0, 11.8, 36.0) + 0.681 * Lobe(l, 459.0, 26.0, 13.8));
            }
            double r = 3.2406 * X - 1.5372 * Y - 0.4986 * Z;
            double g = -0.9689 * X + 1.8758 * Y + 0.0415 * Z;
            double b = 0.0557 * X - 0.2040 * Y + 1.0570 * Z;
            r = System.Math.Max(r, 0.0); g = System.Math.Max(g, 0.0); b = System.Math.Max(b, 0.0);
            double max = System.Math.Max(r, System.Math.Max(g, b));
            if (max <= 0.0) return Color.black;
            return new Color((float)(r / max), (float)(g / max), (float)(b / max), 1f);
        }

        private static double Lobe(double x, double mu, double below, double above)
        {
            double s = x < mu ? below : above;
            double d = (x - mu) / s;
            return System.Math.Exp(-0.5 * d * d);
        }
    }
}
