using System.Collections.Generic;
using UnityEngine;

namespace LongOrbit.Client
{
    /// <summary>
    /// Meshes and the one texture of the space look (v0.27.0): star-sprite meshes in the
    /// LongOrbit/StarSprite vertex layout, quads in the galaxy meshes' layouts for warming their
    /// shaders, and the engine trails' noise. Everything here is generated in code; nothing allocates per frame.
    ///
    /// STAR-SPRITE VERTEX LAYOUT (the contract with LongOrbitStarSprite.shader): 4 vertices per star,
    /// all carrying the star's centre, indices 0,1,2 0,2,3.
    ///   POSITION   float3  the sprite centre in object space
    ///   TEXCOORD0  float4  xy corner in {-1, +1}, z radius in world units, w spike count (0, 4 or 6)
    ///   TEXCOORD1  float4  x blackbody LUT u, y core intensity (HDR), z halo strength 0..1, w phase seed 0..1
    ///   COLOR      Color32 rgb tint multiplier (normally white), a brightness 0..1
    /// </summary>
    public static class SpaceMeshes
    {
        /// <summary>One star sprite before it is written into a mesh.</summary>
        public struct SpriteStar
        {
            public Vector3 Centre;
            public float Radius, Spikes, LutU, Core, Halo, Phase;
            public Color32 Tint;
        }

        // Hero stars: a handful of bright stars per sky, with spikes, on a sphere round the camera.
        public const int HeroMin = 8, HeroMax = 15;
        public const float HeroCoreMin = 2f, HeroCoreMax = 4f;          // HDR, the luminance budget's hero range
        public const float HeroRadiusMin = 3.2f, HeroRadiusMax = 8.5f;  // world units at HeroDistance (about 8-22 px on a 960 px screen)
        public const float HeroDistance = 400f;
        // Mid-depth points: one pixel each, between the system and the sky, for a little parallax.
        public const int MidCount = 420;
        public const float MidDistance = 120f;
        // Below 2: the shader keeps soft blobs for cores of 2 and up (heroes). About 0.4 of the first
        // tuning's 0.6-1.8, which was drawn with a core too thin to sample (_MinPixels 0.5): the
        // 1.5 px points now have about 2.7 times its area, so this keeps their energy.
        public const float MidCoreMin = 0.25f, MidCoreMax = 0.72f;

        private static readonly Vector2[] Corners = { new Vector2(-1f, -1f), new Vector2(1f, -1f), new Vector2(1f, 1f), new Vector2(-1f, 1f) };

        // Reused by FillSprites: a rebuild happens only when the sky seed changes, never per frame.
        private static readonly List<Vector3> Positions = new List<Vector3>();
        private static readonly List<Vector4> Uv0 = new List<Vector4>();
        private static readonly List<Vector4> Uv1 = new List<Vector4>();
        private static readonly List<Color32> Colors = new List<Color32>();
        private static readonly List<int> Indices = new List<int>();

        private static Mesh _warmSprite, _warmLane, _warmDisc;
        private static Texture2D _trailNoise;

        /// <summary>A new empty mesh for <see cref="FillSprites"/> to fill.</summary>
        public static Mesh NewSpriteMesh(string name)
        {
            var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            mesh.MarkDynamic();
            return mesh;
        }

        /// <summary>
        /// Writes <paramref name="stars"/> into <paramref name="mesh"/> in the star-sprite layout. The
        /// shader expands each sprite on screen, so the bounds are set to a sphere of
        /// <paramref name="boundsRadius"/> round the origin rather than computed from the centres.
        /// </summary>
        public static void FillSprites(Mesh mesh, List<SpriteStar> stars, float boundsRadius)
        {
            Positions.Clear(); Uv0.Clear(); Uv1.Clear(); Colors.Clear(); Indices.Clear();
            for (int s = 0; s < stars.Count; s++)
            {
                var star = stars[s];
                int b = Positions.Count;
                for (int k = 0; k < 4; k++)
                {
                    Positions.Add(star.Centre);
                    Uv0.Add(new Vector4(Corners[k].x, Corners[k].y, star.Radius, star.Spikes));
                    Uv1.Add(new Vector4(star.LutU, star.Core, star.Halo, star.Phase));
                    Colors.Add(star.Tint);
                }
                Indices.Add(b); Indices.Add(b + 1); Indices.Add(b + 2);
                Indices.Add(b); Indices.Add(b + 2); Indices.Add(b + 3);
            }
            mesh.Clear();
            mesh.indexFormat = Positions.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.SetVertices(Positions);
            mesh.SetUVs(0, Uv0);
            mesh.SetUVs(1, Uv1);
            mesh.SetColors(Colors);
            mesh.SetTriangles(Indices, 0, false);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * (boundsRadius * 2f));
        }

        /// <summary>
        /// 8 to 15 hero stars for one sky seed, on a sphere of <see cref="HeroDistance"/> round the
        /// camera. About two thirds sit within ~30 degrees of <paramref name="viewDir"/> (the view the
        /// camera opens on), so most skies show several; the rest anywhere below the horizon or,
        /// a few, above it. A power law gives most of them small cores and a rare one a big glare.
        /// </summary>
        public static void HeroStars(List<SpriteStar> into, long seed, Vector3 viewDir)
        {
            into.Clear();
            var rng = new System.Random((int)(seed ^ (seed >> 32)) ^ 0x5bd1e995);
            int count = HeroMin + rng.Next(HeroMax - HeroMin + 1);
            viewDir = viewDir.sqrMagnitude > 1e-6f ? viewDir.normalized : Vector3.down;
            Vector3 side = Vector3.Cross(viewDir, Vector3.up);
            if (side.sqrMagnitude < 1e-4f) side = Vector3.right;
            side.Normalize();
            Vector3 up = Vector3.Cross(side, viewDir).normalized;
            for (int i = 0; i < count; i++)
            {
                Vector3 dir;
                double pick = rng.NextDouble();
                if (pick < 0.66)
                {
                    // Inside the opening view: an ellipse about 15 degrees across and 26 up and down,
                    // the portrait frame of the 50-degree (vertical) camera.
                    float a = (float)(rng.NextDouble() * System.Math.PI * 2.0);
                    float r = Mathf.Sqrt((float)rng.NextDouble()) * 0.48f;
                    dir = (viewDir + side * (Mathf.Cos(a) * r * 0.55f) + up * (Mathf.Sin(a) * r)).normalized;
                }
                else
                {
                    dir = RandomDir(rng);
                    if (pick < 0.9 && dir.y > 0f) dir.y = -dir.y;   // most of the rest below the horizon, where the camera looks
                }
                float m = Mathf.Pow((float)rng.NextDouble(), 2.2f);   // 0 faint .. 1 brilliant, mostly faint
                float kelvin = RandomKelvin(rng);
                into.Add(new SpriteStar
                {
                    Centre = dir * HeroDistance,
                    Radius = Mathf.Lerp(HeroRadiusMin, HeroRadiusMax, m),
                    Spikes = rng.NextDouble() < 0.3 ? 6f : 4f,
                    LutU = Blackbody.LutU(kelvin),
                    Core = Mathf.Lerp(HeroCoreMin, HeroCoreMax, m),
                    Halo = Mathf.Lerp(0.25f, 0.7f, m),
                    Phase = (float)rng.NextDouble(),
                    Tint = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Mathf.Lerp(0.75f, 1f, m) * 255f)),
                });
            }
        }

        /// <summary>
        /// The mid-depth layer: <see cref="MidCount"/> one-pixel points (no spikes, no halo) on a
        /// sphere of <see cref="MidDistance"/>. Always the same pattern; it only drifts a little
        /// against the sky when the camera moves.
        /// </summary>
        public static void MidStars(List<SpriteStar> into, int seed)
        {
            into.Clear();
            var rng = new System.Random(seed);
            for (int i = 0; i < MidCount; i++)
            {
                float m = Mathf.Pow((float)rng.NextDouble(), 3f);
                into.Add(new SpriteStar
                {
                    Centre = RandomDir(rng) * MidDistance,
                    Radius = 0.05f,   // below a pixel: the shader's _MinPixels (1.5) sets the size
                    Spikes = 0f,
                    LutU = Blackbody.LutU(RandomKelvin(rng)),
                    Core = Mathf.Lerp(MidCoreMin, MidCoreMax, m),
                    Halo = 0f,
                    Phase = (float)rng.NextDouble(),
                    Tint = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Mathf.Lerp(0.45f, 1f, m) * 255f)),
                });
            }
        }

        /// <summary>A temperature drawn from a rough field-star mix: mostly K and G, some F/A and M, a few hot B stars.</summary>
        public static float RandomKelvin(System.Random rng)
        {
            double p = rng.NextDouble(), t = rng.NextDouble();
            if (p < 0.15) return Mathf.Lerp(2900f, 3700f, (float)t);    // M
            if (p < 0.42) return Mathf.Lerp(3900f, 5200f, (float)t);    // K
            if (p < 0.68) return Mathf.Lerp(5300f, 6000f, (float)t);    // G
            if (p < 0.88) return Mathf.Lerp(6200f, 9500f, (float)t);    // F, A
            return Mathf.Lerp(10000f, 26000f, (float)(t * t));          // B
        }

        private static Vector3 RandomDir(System.Random rng)
        {
            float z = (float)rng.NextDouble() * 2f - 1f;
            float a = (float)rng.NextDouble() * Mathf.PI * 2f;
            float r = Mathf.Sqrt(Mathf.Max(0f, 1f - z * z));
            return new Vector3(r * Mathf.Cos(a), z, r * Mathf.Sin(a));
        }

        /// <summary>One hero-like sprite at the origin (radius 0.6, 4 spikes), for the warm-up. Made once.</summary>
        public static Mesh WarmSprite()
        {
            if (_warmSprite != null) return _warmSprite;
            _warmSprite = NewSpriteMesh("Warm-up star sprite");
            var one = new List<SpriteStar>
            {
                new SpriteStar { Centre = Vector3.zero, Radius = 0.6f, Spikes = 4f, LutU = Blackbody.LutU(5800f), Core = 3f, Halo = 0.5f, Phase = 0.3f, Tint = new Color32(255, 255, 255, 255) },
            };
            FillSprites(_warmSprite, one, 4f);
            return _warmSprite;
        }

        private static readonly Vector3[] WarmCorners =
        {
            new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f),
        };

        /// <summary>
        /// A unit quad in GalaxyArt's lane layout (positions, uv0 and uv1 float4, Color32; no normals),
        /// so the warm-up builds the very pipeline state the lanes use. Colours are transparent black:
        /// the premultiplied lane draws nothing. Made once.
        /// </summary>
        public static Mesh WarmLane()
        {
            if (_warmLane != null) return _warmLane;
            _warmLane = new Mesh { name = "Warm-up lane", hideFlags = HideFlags.DontSave };
            _warmLane.SetVertices(new List<Vector3>(WarmCorners));
            _warmLane.SetUVs(0, new List<Vector4> { new Vector4(0.5f, 0.5f, 0f, -1f), new Vector4(0.5f, 0.5f, 0f, 1f), new Vector4(-0.5f, -0.5f, 0f, -2f), new Vector4(-0.5f, -0.5f, 0f, 2f) });
            _warmLane.SetUVs(1, new List<Vector4> { Vector4.zero, Vector4.zero, Vector4.zero, Vector4.zero });
            _warmLane.SetColors(new List<Color32> { new Color32(0, 0, 0, 0), new Color32(0, 0, 0, 0), new Color32(0, 0, 0, 0), new Color32(0, 0, 0, 0) });
            _warmLane.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
            _warmLane.RecalculateBounds();
            return _warmLane;
        }

        /// <summary>A unit quad in GalaxyArt's disc layout (positions and a float2 uv0 only), for the warm-up. Made once.</summary>
        public static Mesh WarmDisc()
        {
            if (_warmDisc != null) return _warmDisc;
            _warmDisc = new Mesh { name = "Warm-up disc", hideFlags = HideFlags.DontSave };
            _warmDisc.SetVertices(new List<Vector3>(WarmCorners));
            _warmDisc.SetUVs(0, new List<Vector2> { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) });
            _warmDisc.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
            _warmDisc.RecalculateBounds();
            return _warmDisc;
        }

        /// <summary>
        /// The engine trails' 256x32 noise (rgb white, alpha the noise), tileable along x: long
        /// streaks that flicker along the trail and a brighter middle across it. Wraps in x, clamps
        /// in y; linear; made once.
        /// </summary>
        public static Texture2D TrailNoise()
        {
            if (_trailNoise != null) return _trailNoise;
            const int w = 256, h = 32;
            _trailNoise = new Texture2D(w, h, TextureFormat.RGBA32, false, true)
            {
                name = "LongOrbit trail noise",
                wrapModeU = TextureWrapMode.Repeat,
                wrapModeV = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave,
            };
            var rng = new System.Random(911);
            // Periodic value noise along x (period w): three octaves of random lattice values.
            var lattice = new float[3][];
            int[] cells = { 8, 16, 32 };
            for (int o = 0; o < 3; o++)
            {
                lattice[o] = new float[cells[o] * 4];   // 4 independent rows, blended across y
                for (int i = 0; i < lattice[o].Length; i++) lattice[o][i] = (float)rng.NextDouble();
            }
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                float v = (y + 0.5f) / h;                       // 0..1 across the trail
                float across = 1f - Mathf.Abs(v * 2f - 1f);     // 0 at the edges, 1 in the middle
                float rowF = v * 3f;
                int row0 = Mathf.Min(2, (int)rowF);
                float rowT = Mathf.SmoothStep(0f, 1f, rowF - row0);
                for (int x = 0; x < w; x++)
                {
                    float n = 0f, amp = 0.55f, norm = 0f;
                    for (int o = 0; o < 3; o++)
                    {
                        int c = cells[o];
                        float fx = (float)x / w * c;
                        int i0 = (int)fx % c, i1 = (i0 + 1) % c;
                        float t = Mathf.SmoothStep(0f, 1f, fx - (int)fx);
                        float a = Mathf.Lerp(lattice[o][row0 * c + i0], lattice[o][row0 * c + i1], t);
                        float b = Mathf.Lerp(lattice[o][(row0 + 1) * c + i0], lattice[o][(row0 + 1) * c + i1], t);
                        n += Mathf.Lerp(a, b, rowT) * amp;
                        norm += amp;
                        amp *= 0.5f;
                    }
                    n /= norm;
                    float value = Mathf.Clamp01(0.5f + 0.5f * n) * Mathf.Lerp(0.8f, 1f, across);
                    pixels[y * w + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(value * 255f));
                }
            }
            _trailNoise.SetPixels32(pixels);
            _trailNoise.Apply(false, true);
            return _trailNoise;
        }
    }
}
