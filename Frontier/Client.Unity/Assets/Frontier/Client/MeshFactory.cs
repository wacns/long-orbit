using System.Collections.Generic;
using Frontier.Core;
using UnityEngine;

namespace Frontier.Client
{
    /// <summary>
    /// Builds flat-shaded meshes from code. Every face gets its own vertices, so lighting is
    /// faceted (the low-poly look) and colour comes from vertex colours rather than textures.
    /// For lit meshes the colour alpha is an emission mask, so it defaults to zero.
    /// </summary>
    public sealed class MeshBuilder
    {
        private readonly List<Vector3> _v = new List<Vector3>();
        private readonly List<Vector3> _n = new List<Vector3>();
        private readonly List<Color> _c = new List<Color>();
        private readonly List<Vector2> _uv = new List<Vector2>();
        private readonly List<int> _t = new List<int>();

        /// <summary>Adds a triangle wound so that its normal points along <paramref name="outward"/>.</summary>
        public void Tri(Vector3 a, Vector3 b, Vector3 c, Color col, Vector3 outward)
        {
            Vector3 normal = Vector3.Cross(b - a, c - a);
            if (Vector3.Dot(normal, outward) < 0f)
            {
                Vector3 tmp = b; b = c; c = tmp;
                normal = -normal;
            }
            normal.Normalize();
            int i = _v.Count;
            _v.Add(a); _v.Add(b); _v.Add(c);
            _n.Add(normal); _n.Add(normal); _n.Add(normal);
            _c.Add(col); _c.Add(col); _c.Add(col);
            _uv.Add(Vector2.zero); _uv.Add(Vector2.zero); _uv.Add(Vector2.zero);
            _t.Add(i); _t.Add(i + 1); _t.Add(i + 2);
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col, Vector3 outward)
        {
            Tri(a, b, c, col, outward);
            Tri(a, c, d, col, outward);
        }

        /// <summary>A quad with 0..1 UVs, visible from both sides when the material does not cull.</summary>
        public void UvQuad(Vector3 center, Vector3 right, Vector3 up, Color col)
        {
            int i = _v.Count;
            Vector3 normal = Vector3.Cross(up, right).normalized;
            _v.Add(center - right - up); _v.Add(center - right + up); _v.Add(center + right + up); _v.Add(center + right - up);
            _uv.Add(new Vector2(0, 0)); _uv.Add(new Vector2(0, 1)); _uv.Add(new Vector2(1, 1)); _uv.Add(new Vector2(1, 0));
            for (int k = 0; k < 4; k++) { _n.Add(normal); _c.Add(col); }
            _t.Add(i); _t.Add(i + 1); _t.Add(i + 2);
            _t.Add(i); _t.Add(i + 2); _t.Add(i + 3);
        }

        public void Box(Vector3 center, Vector3 size, Quaternion rot, Color col)
        {
            Vector3 h = size * 0.5f;
            var p = new Vector3[8];
            int k = 0;
            for (int x = -1; x <= 1; x += 2)
                for (int y = -1; y <= 1; y += 2)
                    for (int z = -1; z <= 1; z += 2)
                        p[k++] = center + rot * new Vector3(x * h.x, y * h.y, z * h.z);
            // index = (x>0 ? 4 : 0) + (y>0 ? 2 : 0) + (z>0 ? 1 : 0)
            Quad(p[0], p[1], p[3], p[2], col, rot * Vector3.left);
            Quad(p[4], p[5], p[7], p[6], col, rot * Vector3.right);
            Quad(p[0], p[1], p[5], p[4], col, rot * Vector3.down);
            Quad(p[2], p[3], p[7], p[6], col, rot * Vector3.up);
            Quad(p[0], p[2], p[6], p[4], col, rot * Vector3.back);
            Quad(p[1], p[3], p[7], p[5], col, rot * Vector3.forward);
        }

        public void Box(Vector3 center, Vector3 size, Color col) { Box(center, size, Quaternion.identity, col); }

        /// <summary>A cylinder, cone or tapered tower between two points.</summary>
        public void Frustum(Vector3 from, Vector3 to, float r0, float r1, int sides, Color col)
        {
            Vector3 axis = (to - from).normalized;
            Vector3 side = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 fwd = Vector3.Cross(axis, side);
            for (int i = 0; i < sides; i++)
            {
                float a0 = Mathf.PI * 2f * i / sides, a1 = Mathf.PI * 2f * (i + 1) / sides;
                Vector3 d0 = side * Mathf.Cos(a0) + fwd * Mathf.Sin(a0);
                Vector3 d1 = side * Mathf.Cos(a1) + fwd * Mathf.Sin(a1);
                Vector3 outward = (d0 + d1).normalized;
                Vector3 b0 = from + d0 * r0, b1 = from + d1 * r0, t0 = to + d0 * r1, t1 = to + d1 * r1;
                if (r1 > 0.0001f) Quad(b0, b1, t1, t0, col, outward);
                else Tri(b0, b1, to, col, outward);
                if (r0 > 0.0001f) Tri(from, b0, b1, col, -axis);
                if (r1 > 0.0001f) Tri(to, t0, t1, col, axis);
            }
        }

        public void Dome(Vector3 center, float radius, int sides, int rings, Color col)
        {
            for (int r = 0; r < rings; r++)
            {
                float e0 = Mathf.PI * 0.5f * r / rings, e1 = Mathf.PI * 0.5f * (r + 1) / rings;
                for (int i = 0; i < sides; i++)
                {
                    float a0 = Mathf.PI * 2f * i / sides, a1 = Mathf.PI * 2f * (i + 1) / sides;
                    Vector3 p00 = Sph(a0, e0), p10 = Sph(a1, e0), p01 = Sph(a0, e1), p11 = Sph(a1, e1);
                    Vector3 outward = (p00 + p10 + p01 + p11).normalized;
                    if (r == rings - 1) Tri(center + p00 * radius, center + p10 * radius, center + Vector3.up * radius, col, outward);
                    else Quad(center + p00 * radius, center + p10 * radius, center + p11 * radius, center + p01 * radius, col, outward);
                }
            }
        }

        private static Vector3 Sph(float azimuth, float elevation)
        {
            return new Vector3(Mathf.Cos(azimuth) * Mathf.Cos(elevation), Mathf.Sin(elevation), Mathf.Sin(azimuth) * Mathf.Cos(elevation));
        }

        public void Annulus(float inner, float outer, int segments, Color innerCol, Color outerCol)
        {
            for (int i = 0; i < segments; i++)
            {
                float a0 = Mathf.PI * 2f * i / segments, a1 = Mathf.PI * 2f * (i + 1) / segments;
                Vector3 d0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)), d1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
                int k = _v.Count;
                _v.Add(d0 * inner); _v.Add(d1 * inner); _v.Add(d1 * outer); _v.Add(d0 * outer);
                _c.Add(innerCol); _c.Add(innerCol); _c.Add(outerCol); _c.Add(outerCol);
                for (int j = 0; j < 4; j++) { _n.Add(Vector3.up); _uv.Add(Vector2.zero); }
                _t.Add(k); _t.Add(k + 2); _t.Add(k + 1);
                _t.Add(k); _t.Add(k + 3); _t.Add(k + 2);
            }
        }

        public Mesh ToMesh(string name)
        {
            var m = new Mesh { name = name };
            if (_v.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(_v);
            m.SetNormals(_n);
            m.SetColors(_c);
            m.SetUVs(0, _uv);
            m.SetTriangles(_t, 0);
            m.RecalculateBounds();
            return m;
        }
    }

    public static class MeshFactory
    {
        private static readonly Dictionary<string, Mesh> Cache = new Dictionary<string, Mesh>();

        /// <summary>Lit colour: alpha is the emission mask, so it is zero unless asked for.</summary>
        public static Color Lit(float r, float g, float b, float emission = 0f) { return new Color(r, g, b, emission); }

        public static Color Hex(string hex, float alpha = 0f)
        {
            Color c;
            ColorUtility.TryParseHtmlString(hex, out c);
            c.a = alpha;
            return c;
        }

        // ------------------------------------------------------------------ noise

        private static float Hash(int x, int y, int z, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + z * 2147483647 + seed * 1274126177);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / (float)0x1000000;
            }
        }

        private static float Noise(Vector3 p, int seed)
        {
            int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y), z = Mathf.FloorToInt(p.z);
            float fx = p.x - x, fy = p.y - y, fz = p.z - z;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy); fz = fz * fz * (3 - 2 * fz);
            float a = Mathf.Lerp(Hash(x, y, z, seed), Hash(x + 1, y, z, seed), fx);
            float b = Mathf.Lerp(Hash(x, y + 1, z, seed), Hash(x + 1, y + 1, z, seed), fx);
            float c = Mathf.Lerp(Hash(x, y, z + 1, seed), Hash(x + 1, y, z + 1, seed), fx);
            float d = Mathf.Lerp(Hash(x, y + 1, z + 1, seed), Hash(x + 1, y + 1, z + 1, seed), fx);
            return Mathf.Lerp(Mathf.Lerp(a, b, fy), Mathf.Lerp(c, d, fy), fz);
        }

        private static float Fbm(Vector3 p, int seed, int octaves)
        {
            float sum = 0, amp = 0.5f, norm = 0;
            for (int i = 0; i < octaves; i++)
            {
                sum += Noise(p, seed + i * 31) * amp;
                norm += amp;
                p *= 2.03f;
                amp *= 0.5f;
            }
            return sum / norm;
        }

        // ------------------------------------------------------------------ icosphere

        private static void Icosphere(int subdivisions, out List<Vector3> verts, out List<int> tris)
        {
            float t = (1f + Mathf.Sqrt(5f)) / 2f;
            verts = new List<Vector3>
            {
                new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
                new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
                new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
            };
            for (int i = 0; i < verts.Count; i++) verts[i] = verts[i].normalized;
            tris = new List<int>
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
            };
            for (int s = 0; s < subdivisions; s++)
            {
                var cache = new Dictionary<long, int>();
                var next = new List<int>(tris.Count * 4);
                for (int i = 0; i < tris.Count; i += 3)
                {
                    int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                    int ab = Mid(a, b, verts, cache), bc = Mid(b, c, verts, cache), ca = Mid(c, a, verts, cache);
                    next.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                tris = next;
            }
        }

        private static int Mid(int a, int b, List<Vector3> verts, Dictionary<long, int> cache)
        {
            long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
            int idx;
            if (cache.TryGetValue(key, out idx)) return idx;
            verts.Add(((verts[a] + verts[b]) * 0.5f).normalized);
            idx = verts.Count - 1;
            cache[key] = idx;
            return idx;
        }

        // ------------------------------------------------------------------ planets

        /// <summary>A unit-radius world. Shape and palette follow the body type; detail follows the seed.</summary>
        public static Mesh Planet(BodyType type, long visualSeed)
        {
            string key = "planet:" + type + ":" + visualSeed;
            Mesh cached;
            if (Cache.TryGetValue(key, out cached)) return cached;

            int seed = unchecked((int)(visualSeed ^ (visualSeed >> 32)));
            List<Vector3> verts;
            List<int> tris;
            Icosphere(type == BodyType.GasGiant ? 3 : 3, out verts, out tris);

            float relief = 0f, scale = 1.6f;
            switch (type)
            {
                case BodyType.Rocky: relief = 0.10f; scale = 1.9f; break;
                case BodyType.Desert: relief = 0.05f; scale = 1.4f; break;
                case BodyType.Frozen: relief = 0.06f; scale = 2.2f; break;
                case BodyType.Ocean: relief = 0.07f; scale = 1.5f; break;
                case BodyType.Volcanic: relief = 0.12f; scale = 2.1f; break;
                case BodyType.Unknown: relief = 0.04f; scale = 1.5f; break;
            }

            var heights = new float[verts.Count];
            var displaced = new Vector3[verts.Count];
            for (int i = 0; i < verts.Count; i++)
            {
                float h = Fbm(verts[i] * scale + Vector3.one * 7.3f, seed, 4);
                if (type == BodyType.Ocean) h = Mathf.Max(h, 0.5f);   // flat sea level
                heights[i] = h;
                displaced[i] = verts[i] * (1f + (h - 0.5f) * 2f * relief);
            }

            var mb = new MeshBuilder();
            for (int i = 0; i < tris.Count; i += 3)
            {
                int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                Vector3 dir = ((verts[a] + verts[b] + verts[c]) / 3f).normalized;
                float h = (heights[a] + heights[b] + heights[c]) / 3f;
                // A little per-facet brightness variation is what makes flat shading read as low-poly.
                Color col = PlanetColor(type, dir, h, seed);
                float jitter = 0.88f + 0.24f * Hash(i, a, b, seed);
                col = new Color(col.r * jitter, col.g * jitter, col.b * jitter, col.a);
                mb.Tri(displaced[a], displaced[b], displaced[c], col, dir);
            }
            var mesh = mb.ToMesh(key);
            Cache[key] = mesh;
            return mesh;
        }

        private static Color PlanetColor(BodyType type, Vector3 dir, float h, int seed)
        {
            float lat = Mathf.Abs(dir.y);
            float detail = Noise(dir * 6.5f, seed + 99);
            switch (type)
            {
                case BodyType.Rocky:
                {
                    Color low = Hex("#54433d"), mid = Hex("#8d705c"), high = Hex("#c2a283");
                    Color c = h < 0.5f ? Color.Lerp(low, mid, h * 2f) : Color.Lerp(mid, high, (h - 0.5f) * 2f);
                    return Color.Lerp(c, Hex("#3b302d"), detail > 0.7f ? 0.65f : 0f);
                }
                case BodyType.Desert:
                {
                    float band = Mathf.Sin(dir.y * 9f + detail * 3f) * 0.5f + 0.5f;
                    Color c = Color.Lerp(Hex("#e8a85a"), Hex("#f6d08a"), band);
                    return Color.Lerp(c, Hex("#b9653a"), h > 0.6f ? 0.55f : 0f);
                }
                case BodyType.Frozen:
                {
                    Color c = Color.Lerp(Hex("#9fd4ee"), Hex("#f4fbff"), Mathf.Clamp01(h * 1.4f - 0.1f));
                    if (detail > 0.74f) c = Hex("#4fb6d8", 0.15f);   // glowing blue fissures
                    return c;
                }
                case BodyType.Ocean:
                {
                    if (lat > 0.86f) return Hex("#f2f8ff");
                    if (h <= 0.5f) return Color.Lerp(Hex("#1b5fa8"), Hex("#2f8fd6"), detail);
                    if (h < 0.535f) return Hex("#e9d9a0");
                    return Color.Lerp(Hex("#4fae5a"), Hex("#2f7d46"), Mathf.Clamp01((h - 0.535f) * 8f));
                }
                case BodyType.Volcanic:
                {
                    if (h < 0.42f) return Hex("#ff7a1a", 1f);          // lava seas glow
                    if (h < 0.46f) return Hex("#c8401a", 0.5f);
                    return Color.Lerp(Hex("#3a2a2e"), Hex("#6a4b4a"), Mathf.Clamp01((h - 0.46f) * 3f));
                }
                case BodyType.GasGiant:
                {
                    float band = Mathf.Sin(dir.y * 14f + Noise(dir * 2.2f, seed) * 2.5f) * 0.5f + 0.5f;
                    Color c = Color.Lerp(Hex("#c98a5a"), Hex("#f2d9a8"), band);
                    return Color.Lerp(c, Hex("#8f5a7a"), Mathf.Clamp01(lat * 1.2f - 0.5f));
                }
                default:
                    return Color.Lerp(Hex("#59618c"), Hex("#8b93bd"), h);
            }
        }

        /// <summary>Rim (atmosphere) colour for a body type.</summary>
        public static Color RimColor(BodyType type)
        {
            switch (type)
            {
                case BodyType.Rocky: return Hex("#ffd9b0", 1f);
                case BodyType.Desert: return Hex("#ffc27a", 1f);
                case BodyType.Frozen: return Hex("#9be7ff", 1f);
                case BodyType.Ocean: return Hex("#6fc3ff", 1f);
                case BodyType.Volcanic: return Hex("#ff6a3a", 1f);
                case BodyType.GasGiant: return Hex("#ffe0b0", 1f);
                default: return Hex("#8f9bff", 1f);
            }
        }

        // ------------------------------------------------------------------ props

        private static Mesh Cached(string key, System.Func<MeshBuilder, MeshBuilder> build)
        {
            Mesh m;
            if (Cache.TryGetValue(key, out m)) return m;
            m = build(new MeshBuilder()).ToMesh(key);
            Cache[key] = m;
            return m;
        }

        public static Mesh Sphere(int subdivisions, Color col)
        {
            return Cached("sphere:" + subdivisions + ":" + col, mb =>
            {
                List<Vector3> verts; List<int> tris;
                Icosphere(subdivisions, out verts, out tris);
                for (int i = 0; i < tris.Count; i += 3)
                {
                    Vector3 a = verts[tris[i]], b = verts[tris[i + 1]], c = verts[tris[i + 2]];
                    mb.Tri(a, b, c, col, a + b + c);
                }
                return mb;
            });
        }

        /// <summary>Faceted star: opaque unlit, with two-tone facets so it reads as a 3D body.</summary>
        public static Mesh Star()
        {
            return Cached("star", mb =>
            {
                List<Vector3> verts; List<int> tris;
                Icosphere(2, out verts, out tris);
                for (int i = 0; i < tris.Count; i += 3)
                {
                    Vector3 a = verts[tris[i]], b = verts[tris[i + 1]], c = verts[tris[i + 2]];
                    float shade = 0.78f + 0.22f * Hash(i, tris[i], tris[i + 1], 5);
                    mb.Tri(a, b, c, new Color(shade, shade, shade, 1f), a + b + c);
                }
                return mb;
            });
        }

        public static Mesh GlowQuad()
        {
            return Cached("glowquad", mb => { mb.UvQuad(Vector3.zero, Vector3.right * 0.5f, Vector3.up * 0.5f, Color.white); return mb; });
        }

        public static Mesh Ring(float inner, float outer, Color innerCol, Color outerCol)
        {
            return Cached("ring:" + inner + ":" + outer + ":" + innerCol + outerCol, mb => { mb.Annulus(inner, outer, 48, innerCol, outerCol); return mb; });
        }

        /// <summary>Distant stars and a few soft nebula patches, as one mesh that follows the camera.</summary>
        public static Mesh StarField(int seed)
        {
            return Cached("stars:" + seed, mb =>
            {
                var rng = new System.Random(seed);
                const float radius = 400f;
                for (int i = 0; i < 9; i++)
                {
                    Vector3 dir = RandomDir(rng);
                    Vector3 right = Vector3.Cross(dir, Vector3.up).normalized, up = Vector3.Cross(right, dir);
                    float size = 150f + (float)rng.NextDouble() * 170f;
                    Color tint = i % 3 == 0 ? new Color(0.25f, 0.55f, 0.75f, 0.10f) : i % 3 == 1 ? new Color(0.50f, 0.30f, 0.80f, 0.11f) : new Color(0.75f, 0.30f, 0.55f, 0.07f);
                    mb.UvQuad(dir * radius, right * size, up * size, tint);
                }
                for (int i = 0; i < 700; i++)
                {
                    Vector3 dir = RandomDir(rng);
                    Vector3 right = Vector3.Cross(dir, Vector3.up).normalized, up = Vector3.Cross(right, dir);
                    float roll = (float)rng.NextDouble();
                    float size = 0.9f + roll * roll * 3.2f;
                    float bright = 0.35f + (float)rng.NextDouble() * 0.65f;
                    Color tint = roll > 0.85f ? new Color(1f, 0.85f, 0.65f, bright) : roll > 0.7f ? new Color(0.7f, 0.85f, 1f, bright) : new Color(0.95f, 0.96f, 1f, bright);
                    mb.UvQuad(dir * radius, right * size, up * size, tint);
                }
                return mb;
            });
        }

        private static Vector3 RandomDir(System.Random rng)
        {
            float z = (float)rng.NextDouble() * 2f - 1f;
            float a = (float)rng.NextDouble() * Mathf.PI * 2f;
            float r = Mathf.Sqrt(1f - z * z);
            return new Vector3(r * Mathf.Cos(a), z, r * Mathf.Sin(a));
        }

        // Shared palette for built things: white hulls, amber for industry, cyan for science.
        private static readonly Color Hull = Hex("#e8ecf5");
        private static readonly Color HullDark = Hex("#8a93ad");
        private static readonly Color Steel = Hex("#56607c");
        private static readonly Color Amber = Hex("#f5a524");
        private static readonly Color AmberGlow = Hex("#ffb640", 1f);
        private static readonly Color Cyan = Hex("#35d0c8");
        private static readonly Color CyanGlow = Hex("#5ff0e6", 1f);
        private static readonly Color Panel = Hex("#2b5fd0");
        private static readonly Color PanelGlow = Hex("#4a86ff", 0.25f);

        /// <summary>Building miniature about one unit wide with its base on y = 0.</summary>
        public static Mesh Facility(FacilityType type)
        {
            return Cached("facility:" + type, mb =>
            {
                switch (type)
                {
                    case FacilityType.Generator:
                        mb.Box(new Vector3(0, 0.06f, 0), new Vector3(0.9f, 0.12f, 0.9f), Steel);
                        mb.Frustum(new Vector3(0, 0.12f, 0), new Vector3(0, 0.55f, 0), 0.07f, 0.05f, 6, Hull);
                        for (int i = -1; i <= 1; i++)
                        {
                            var tilt = Quaternion.Euler(-28f, 0, 0);
                            mb.Box(new Vector3(i * 0.31f, 0.62f, 0), new Vector3(0.27f, 0.03f, 0.75f), tilt, PanelGlow);
                            mb.Box(new Vector3(i * 0.31f, 0.60f, 0), new Vector3(0.29f, 0.02f, 0.79f), tilt, HullDark);
                        }
                        break;
                    case FacilityType.Extractor:
                        mb.Box(new Vector3(0, 0.08f, 0), new Vector3(0.85f, 0.16f, 0.85f), Steel);
                        mb.Frustum(new Vector3(0, 0.16f, 0), new Vector3(0, 1.05f, 0), 0.30f, 0.09f, 4, Amber);
                        mb.Box(new Vector3(0, 1.10f, 0), new Vector3(0.26f, 0.12f, 0.26f), Hull);
                        mb.Frustum(new Vector3(0, 1.16f, 0), new Vector3(0, 1.32f, 0), 0.04f, 0.0f, 5, AmberGlow);
                        mb.Box(new Vector3(0.34f, 0.26f, 0.2f), new Vector3(0.22f, 0.2f, 0.3f), HullDark);
                        break;
                    case FacilityType.Refinery:
                        mb.Box(new Vector3(0, 0.07f, 0), new Vector3(0.95f, 0.14f, 0.8f), Steel);
                        mb.Frustum(new Vector3(-0.22f, 0.14f, 0.05f), new Vector3(-0.22f, 0.70f, 0.05f), 0.22f, 0.22f, 8, Hull);
                        mb.Frustum(new Vector3(0.20f, 0.14f, -0.12f), new Vector3(0.20f, 0.52f, -0.12f), 0.17f, 0.17f, 8, HullDark);
                        mb.Frustum(new Vector3(0.28f, 0.14f, 0.24f), new Vector3(0.28f, 1.05f, 0.24f), 0.08f, 0.06f, 6, Amber);
                        mb.Frustum(new Vector3(0.28f, 1.05f, 0.24f), new Vector3(0.28f, 1.12f, 0.24f), 0.07f, 0.07f, 6, AmberGlow);
                        mb.Box(new Vector3(-0.22f, 0.73f, 0.05f), new Vector3(0.3f, 0.05f, 0.3f), Amber);
                        break;
                    case FacilityType.Laboratory:
                        mb.Frustum(new Vector3(0, 0, 0), new Vector3(0, 0.22f, 0), 0.46f, 0.42f, 8, Hull);
                        mb.Dome(new Vector3(0, 0.22f, 0), 0.38f, 8, 3, CyanGlow * new Color(1, 1, 1, 0.45f));
                        mb.Frustum(new Vector3(0.30f, 0.2f, -0.28f), new Vector3(0.30f, 0.95f, -0.28f), 0.025f, 0.015f, 5, HullDark);
                        mb.Frustum(new Vector3(0.30f, 0.95f, -0.28f), new Vector3(0.30f, 1.03f, -0.28f), 0.05f, 0.0f, 5, CyanGlow);
                        break;
                    case FacilityType.Depot:
                        mb.Box(new Vector3(0, 0.05f, 0), new Vector3(0.95f, 0.1f, 0.95f), Steel);
                        mb.Box(new Vector3(-0.2f, 0.30f, -0.18f), new Vector3(0.42f, 0.40f, 0.42f), Amber);
                        mb.Box(new Vector3(0.24f, 0.26f, -0.2f), new Vector3(0.36f, 0.32f, 0.36f), Hull);
                        mb.Box(new Vector3(0.02f, 0.24f, 0.26f), new Vector3(0.5f, 0.28f, 0.34f), HullDark);
                        mb.Box(new Vector3(-0.2f, 0.62f, -0.18f), new Vector3(0.3f, 0.22f, 0.3f), Hull);
                        break;
                    default:
                        // Construction site: a pad with scaffolding corner posts and a warning light.
                        mb.Box(new Vector3(0, 0.04f, 0), new Vector3(0.9f, 0.08f, 0.9f), Steel);
                        for (int x = -1; x <= 1; x += 2)
                            for (int z = -1; z <= 1; z += 2)
                                mb.Frustum(new Vector3(x * 0.34f, 0.08f, z * 0.34f), new Vector3(x * 0.34f, 0.6f, z * 0.34f), 0.035f, 0.035f, 4, Amber);
                        mb.Box(new Vector3(0, 0.6f, 0.34f), new Vector3(0.74f, 0.05f, 0.05f), Amber);
                        mb.Box(new Vector3(0, 0.6f, -0.34f), new Vector3(0.74f, 0.05f, 0.05f), Amber);
                        mb.Box(new Vector3(0, 0.2f, 0), new Vector3(0.3f, 0.24f, 0.3f), AmberGlow * new Color(1, 1, 1, 0.6f));
                        break;
                }
                return mb;
            });
        }

        /// <summary>Hexagonal landing pad that marks a facility site.</summary>
        public static Mesh Pad(bool locked)
        {
            return Cached("pad:" + locked, mb =>
            {
                Color top = locked ? Hex("#3a4060") : Hex("#3fd6c9", 0.55f);
                mb.Frustum(Vector3.zero, new Vector3(0, 0.05f, 0), 0.5f, 0.46f, 6, Steel);
                mb.Frustum(new Vector3(0, 0.05f, 0), new Vector3(0, 0.07f, 0), 0.34f, 0.30f, 6, top);
                return mb;
            });
        }

        public static Mesh Station()
        {
            return Cached("station", mb =>
            {
                mb.Frustum(new Vector3(0, -0.45f, 0), new Vector3(0, 0.45f, 0), 0.22f, 0.22f, 8, Hull);
                mb.Frustum(new Vector3(0, 0.45f, 0), new Vector3(0, 0.75f, 0), 0.22f, 0.06f, 8, HullDark);
                mb.Frustum(new Vector3(0, -0.45f, 0), new Vector3(0, -0.7f, 0), 0.22f, 0.10f, 8, HullDark);
                mb.Frustum(new Vector3(0, 0.75f, 0), new Vector3(0, 1.05f, 0), 0.02f, 0.02f, 4, CyanGlow);
                // Habitat ring made of 12 box segments plus four spokes.
                for (int i = 0; i < 12; i++)
                {
                    float a = Mathf.PI * 2f * i / 12f;
                    var pos = new Vector3(Mathf.Cos(a) * 0.8f, 0, Mathf.Sin(a) * 0.8f);
                    var rot = Quaternion.Euler(0, -a * Mathf.Rad2Deg, 0);
                    mb.Box(pos, new Vector3(0.16f, 0.16f, 0.44f), rot, i % 3 == 0 ? CyanGlow * new Color(1, 1, 1, 0.5f) : Hull);
                }
                for (int i = 0; i < 4; i++)
                {
                    float a = Mathf.PI * 0.5f * i;
                    var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    mb.Frustum(dir * 0.2f, dir * 0.74f, 0.035f, 0.035f, 4, HullDark);
                }
                mb.Box(new Vector3(0, -0.15f, 0.72f), new Vector3(0.5f, 0.02f, 0.9f), Quaternion.Euler(0, 0, 18f), PanelGlow);
                mb.Box(new Vector3(0, -0.15f, -0.72f), new Vector3(0.5f, 0.02f, 0.9f), Quaternion.Euler(0, 0, -18f), PanelGlow);
                return mb;
            });
        }

        /// <summary>Ship meshes point along +Z.</summary>
        public static Mesh Ship(ShipRole role)
        {
            return Cached("ship:" + role, mb =>
            {
                if (role == ShipRole.Scout)
                {
                    mb.Frustum(new Vector3(0, 0, -0.35f), new Vector3(0, 0, 0.25f), 0.16f, 0.12f, 6, Hull);
                    mb.Frustum(new Vector3(0, 0, 0.25f), new Vector3(0, 0, 0.72f), 0.12f, 0.0f, 6, Hull);
                    mb.Box(new Vector3(0, 0.09f, 0.18f), new Vector3(0.12f, 0.07f, 0.24f), CyanGlow * new Color(1, 1, 1, 0.6f));
                    mb.Box(new Vector3(0.30f, -0.02f, -0.18f), new Vector3(0.42f, 0.03f, 0.30f), Quaternion.Euler(0, -18f, -8f), Cyan);
                    mb.Box(new Vector3(-0.30f, -0.02f, -0.18f), new Vector3(0.42f, 0.03f, 0.30f), Quaternion.Euler(0, 18f, 8f), Cyan);
                    mb.Frustum(new Vector3(0, 0, -0.35f), new Vector3(0, 0, -0.45f), 0.12f, 0.09f, 6, CyanGlow);
                }
                else
                {
                    mb.Box(new Vector3(0, 0, 0.42f), new Vector3(0.30f, 0.24f, 0.30f), Hull);
                    mb.Box(new Vector3(0, 0.06f, 0.6f), new Vector3(0.2f, 0.08f, 0.1f), CyanGlow * new Color(1, 1, 1, 0.5f));
                    mb.Box(new Vector3(0, 0, 0), new Vector3(0.14f, 0.14f, 0.62f), HullDark);
                    for (int i = 0; i < 3; i++)
                    {
                        float z = 0.2f - i * 0.22f;
                        mb.Box(new Vector3(0.19f, 0, z), new Vector3(0.22f, 0.26f, 0.19f), Amber);
                        mb.Box(new Vector3(-0.19f, 0, z), new Vector3(0.22f, 0.26f, 0.19f), i == 1 ? Hull : Amber);
                    }
                    mb.Box(new Vector3(0, 0, -0.42f), new Vector3(0.36f, 0.28f, 0.2f), Steel);
                    mb.Frustum(new Vector3(0.1f, 0, -0.52f), new Vector3(0.1f, 0, -0.6f), 0.07f, 0.05f, 6, AmberGlow);
                    mb.Frustum(new Vector3(-0.1f, 0, -0.52f), new Vector3(-0.1f, 0, -0.6f), 0.07f, 0.05f, 6, AmberGlow);
                }
                return mb;
            });
        }
    }
}
