using System.Collections.Generic;
using LongOrbit.Core;
using UnityEngine;

namespace LongOrbit.Client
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

        private static int SeedOf(long visualSeed) { return unchecked((int)(visualSeed ^ (visualSeed >> 32))); }

        /// <summary>Distance of the surface from the centre along a direction, for a unit-radius world.</summary>
        public static float SurfaceRadius(BodyType type, long visualSeed, Vector3 dir)
        {
            float relief = PlanetLook.Relief(type);
            if (relief <= 0f) return 1f;
            float h = Fbm(dir * 1.7f + Vector3.one * 7.3f, SeedOf(visualSeed), 3);
            return 1f + (h - 0.5f) * 2f * relief;
        }

        /// <summary>
        /// A smooth unit-radius world with a gently sculpted silhouette. Surface colour and detail
        /// come from the LongOrbit/Planet shader, so one mesh per type and seed is enough.
        /// </summary>
        public static Mesh Planet(BodyType type, long visualSeed)
        {
            string key = "planet:" + type + ":" + visualSeed;
            Mesh cached;
            if (Cache.TryGetValue(key, out cached)) return cached;

            List<Vector3> verts;
            List<int> tris;
            Icosphere(4, out verts, out tris);
            for (int i = 0; i < verts.Count; i++) verts[i] = verts[i] * SurfaceRadius(type, visualSeed, verts[i]);

            var mesh = new Mesh { name = key };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            FaceOutward(mesh);
            Cache[key] = mesh;
            return mesh;
        }

        /// <summary>Smooth sphere for stars and atmosphere shells.</summary>
        public static Mesh SmoothSphere(int subdivisions)
        {
            string key = "smooth:" + subdivisions;
            Mesh cached;
            if (Cache.TryGetValue(key, out cached)) return cached;
            List<Vector3> verts;
            List<int> tris;
            Icosphere(subdivisions, out verts, out tris);
            var mesh = new Mesh { name = key };
            mesh.SetVertices(verts);
            mesh.SetNormals(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            FaceOutward(mesh);
            Cache[key] = mesh;
            return mesh;
        }

        /// <summary>Flips the winding if the triangles of a centred, convex-ish mesh face inward.</summary>
        private static void FaceOutward(Mesh mesh)
        {
            var v = mesh.vertices;
            var t = mesh.triangles;
            Vector3 a = v[t[0]], b = v[t[1]], c = v[t[2]];
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), a + b + c) >= 0f) return;
            for (int i = 0; i < t.Length; i += 3) { int tmp = t[i + 1]; t[i + 1] = t[i + 2]; t[i + 2] = tmp; }
            mesh.triangles = t;
            mesh.RecalculateNormals();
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

        public static Mesh GlowQuad()
        {
            return Cached("glowquad", mb => { mb.UvQuad(Vector3.zero, Vector3.right * 0.5f, Vector3.up * 0.5f, Color.white); return mb; });
        }

        public static Mesh Ring(float inner, float outer, Color innerCol, Color outerCol)
        {
            return Cached("ring:" + inner + ":" + outer + ":" + innerCol + outerCol, mb => { mb.Annulus(inner, outer, 48, innerCol, outerCol); return mb; });
        }

        /// <summary>
        /// Distant stars as one mesh that follows the camera. With <paramref name="nebulae"/> it also
        /// gets a few soft nebula patches: the fallback when the procedural sky (LongOrbit/Sky) is missing.
        /// </summary>
        public static Mesh StarField(int seed, bool nebulae)
        {
            return Cached("stars:" + seed + ":" + nebulae, mb =>
            {
                var rng = new System.Random(seed);
                const float radius = 400f;
                for (int i = 0; i < (nebulae ? 9 : 0); i++)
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
        // Hotter, paler accents for the top tier: beacons and light strips that read at a glance.
        private static readonly Color AmberBright = Hex("#ffd27a", 1f);
        private static readonly Color CyanBright = Hex("#a6fff6", 1f);

        /// <summary>Same colour with a different emission mask.</summary>
        private static Color Glow(Color c, float emission) { c.a = emission; return c; }

        /// <summary>A thin square strut between two points.</summary>
        private static void Beam(MeshBuilder mb, Vector3 a, Vector3 b, float radius, Color col)
        {
            mb.Frustum(a, b, radius, radius, 4, col);
        }

        /// <summary>
        /// Visual tier of a facility: 1 for levels 1-3, 2 for levels 4-6, 3 for levels 7 and up.
        /// Level 0 (first construction) shows the construction site instead.
        /// </summary>
        public static int FacilityTier(int level)
        {
            return level >= 7 ? 3 : level >= 4 ? 2 : 1;
        }

        /// <summary>Tier 1 model; kept for callers that do not know the level.</summary>
        public static Mesh Facility(FacilityType type) { return Facility(type, 1); }

        /// <summary>
        /// Building miniature about one unit wide with its base on y = 0. Each tier keeps the
        /// footprint and silhouette of the one before and adds parts and lights on top of it.
        /// </summary>
        public static Mesh Facility(FacilityType type, int tier)
        {
            tier = Mathf.Clamp(tier, 1, 3);
            switch (type)
            {
                case FacilityType.Generator:
                case FacilityType.Extractor:
                case FacilityType.Refinery:
                case FacilityType.Laboratory:
                case FacilityType.Depot:
                case FacilityType.Harvester:
                    break;
                default:
                    tier = 1;   // the construction site has one look
                    break;
            }
            return Cached("facility:" + type + ":" + tier, mb =>
            {
                switch (type)
                {
                    case FacilityType.Generator: BuildGenerator(mb, tier); break;
                    case FacilityType.Extractor: BuildExtractor(mb, tier); break;
                    case FacilityType.Refinery: BuildRefinery(mb, tier); break;
                    case FacilityType.Laboratory: BuildLaboratory(mb, tier); break;
                    case FacilityType.Depot: BuildDepot(mb, tier); break;
                    case FacilityType.Harvester: BuildHarvester(mb, tier); break;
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

        // Each builder draws tier 1 (the original miniature), then adds the tier 2 and tier 3 parts.
        // Light strips get a stronger emission mask at tier 3, and tier 3 beacons use the paler,
        // hotter accent colours so the top tier stands out even when the building is a few pixels.

        private static void BuildGenerator(MeshBuilder mb, int tier)
        {
            var tilt = Quaternion.Euler(-28f, 0, 0);
            Color panel = Glow(PanelGlow, tier == 1 ? 0.25f : tier == 2 ? 0.32f : 0.4f);
            Color strip = Glow(AmberGlow, tier == 2 ? 0.75f : 1f);

            // Tier 1: steel slab, mast and a row of three tilted solar panels.
            mb.Box(new Vector3(0, 0.06f, 0), new Vector3(0.9f, 0.12f, 0.9f), Steel);
            mb.Frustum(new Vector3(0, 0.12f, 0), new Vector3(0, tier == 1 ? 0.55f : 0.95f, 0), 0.07f, 0.05f, 6, Hull);
            for (int i = -1; i <= 1; i++)
            {
                mb.Box(new Vector3(i * 0.31f, 0.62f, 0), new Vector3(0.27f, 0.03f, 0.75f), tilt, panel);
                mb.Box(new Vector3(i * 0.31f, 0.60f, 0), new Vector3(0.29f, 0.02f, 0.79f), tilt, HullDark);
            }
            if (tier < 2) return;

            // Tier 2: battery banks with charge strips under the array, and a second, higher row of
            // panels on the extended mast (two panels, three at tier 3).
            for (int s = -1; s <= 1; s += 2)
            {
                mb.Box(new Vector3(0, 0.20f, s * 0.36f), new Vector3(0.64f, 0.16f, 0.12f), HullDark);
                mb.Box(new Vector3(0, 0.22f, s * 0.423f), new Vector3(0.52f, 0.035f, 0.012f), strip);
            }
            mb.Box(new Vector3(0, 0.955f, 0), new Vector3(tier == 2 ? 0.6f : 0.9f, 0.04f, 0.04f), HullDark);
            int upper = tier == 2 ? 2 : 3;
            for (int i = 0; i < upper; i++)
            {
                float x = upper == 2 ? (i - 0.5f) * 0.31f : (i - 1) * 0.31f;
                mb.Box(new Vector3(x, 0.99f, -0.04f), new Vector3(0.27f, 0.03f, 0.5f), tilt, panel);
                mb.Box(new Vector3(x, 0.97f, -0.04f), new Vector3(0.29f, 0.02f, 0.54f), tilt, HullDark);
            }
            if (tier < 3) return;

            // Tier 3: a transmitter mast with a beacon in the back corner, a transformer collar on
            // the main mast and lit trim round the slab.
            Beam(mb, new Vector3(0.40f, 0.12f, 0.40f), new Vector3(0.40f, 1.42f, 0.40f), 0.02f, HullDark);
            mb.Box(new Vector3(0.40f, 1.05f, 0.40f), new Vector3(0.09f, 0.03f, 0.09f), Steel);
            mb.Frustum(new Vector3(0.40f, 1.42f, 0.40f), new Vector3(0.40f, 1.52f, 0.40f), 0.05f, 0f, 6, AmberBright);
            mb.Frustum(new Vector3(0, 0.12f, 0), new Vector3(0, 0.32f, 0), 0.13f, 0.12f, 6, Steel);
            mb.Frustum(new Vector3(0, 0.24f, 0), new Vector3(0, 0.27f, 0), 0.135f, 0.135f, 6, strip);
            for (int s = -1; s <= 1; s += 2)
            {
                mb.Box(new Vector3(0, 0.125f, s * 0.435f), new Vector3(0.62f, 0.014f, 0.025f), strip);
                mb.Box(new Vector3(s * 0.435f, 0.125f, 0), new Vector3(0.025f, 0.014f, 0.62f), strip);
            }
        }

        private static void BuildExtractor(MeshBuilder mb, int tier)
        {
            float top = tier == 1 ? 1.05f : tier == 2 ? 1.17f : 1.28f;
            Color strip = Glow(AmberGlow, tier == 2 ? 0.75f : 1f);

            // Tier 1: slab, tapered amber drill tower, cab, beacon and a side unit. The tower grows
            // taller with each tier.
            mb.Box(new Vector3(0, 0.08f, 0), new Vector3(0.85f, 0.16f, 0.85f), Steel);
            mb.Frustum(new Vector3(0, 0.16f, 0), new Vector3(0, top, 0), 0.30f, 0.09f, 4, Amber);
            mb.Box(new Vector3(0, top + 0.05f, 0), new Vector3(0.26f, 0.12f, 0.26f), Hull);
            mb.Frustum(new Vector3(0, top + 0.11f, 0), new Vector3(0, top + 0.27f, 0), 0.04f, 0.0f, 5, tier == 3 ? AmberBright : AmberGlow);
            mb.Box(new Vector3(0.34f, 0.26f, 0.2f), new Vector3(0.22f, 0.2f, 0.3f), HullDark);
            if (tier < 2) return;

            // Tier 2: lit window band on the cab, a drive collar on the tower, and an ore hopper
            // fed by a conveyor. The tower is a diamond (corners on the X and Z axes), so the
            // collar uses the same four sides and the hopper sits between two corners.
            mb.Box(new Vector3(0, top + 0.05f, 0), new Vector3(0.28f, 0.03f, 0.28f), strip);
            const float collarY = 0.55f;
            float collarR = Mathf.Lerp(0.30f, 0.09f, (collarY - 0.16f) / (top - 0.16f));
            mb.Frustum(new Vector3(0, collarY, 0), new Vector3(0, collarY + 0.08f, 0), collarR + 0.04f, collarR + 0.03f, 4, HullDark);
            mb.Frustum(new Vector3(-0.30f, 0.16f, -0.28f), new Vector3(-0.30f, 0.40f, -0.28f), 0.06f, 0.12f, 6, Hull);
            Beam(mb, new Vector3(-0.15f, 0.22f, -0.14f), new Vector3(-0.28f, 0.44f, -0.26f), 0.028f, HullDark);
            if (tier < 3) return;

            // Tier 3: an A-frame of bracing legs on the two free corners, a bright lit ring high on
            // the tower, floodlights on the cab, and a lit strip and warning light on the side unit.
            Beam(mb, new Vector3(0.36f, 0.16f, -0.36f), new Vector3(0.07f, 0.85f, -0.07f), 0.035f, Steel);
            Beam(mb, new Vector3(-0.36f, 0.16f, 0.36f), new Vector3(-0.07f, 0.85f, 0.07f), 0.035f, Steel);
            const float ringY = 0.92f;
            float ringR = Mathf.Lerp(0.30f, 0.09f, (ringY - 0.16f) / (top - 0.16f));
            mb.Frustum(new Vector3(0, ringY, 0), new Vector3(0, ringY + 0.05f, 0), ringR + 0.03f, ringR + 0.025f, 4, AmberBright);
            for (int x = -1; x <= 1; x += 2)
                mb.Box(new Vector3(x * 0.15f, top + 0.12f, 0.15f), new Vector3(0.05f, 0.035f, 0.035f), AmberBright);
            mb.Box(new Vector3(0.34f, 0.38f, 0.2f), new Vector3(0.06f, 0.04f, 0.06f), AmberBright);
            mb.Box(new Vector3(0.451f, 0.28f, 0.2f), new Vector3(0.012f, 0.04f, 0.24f), strip);
        }

        private static void BuildRefinery(MeshBuilder mb, int tier)
        {
            float tankTop = tier == 3 ? 0.86f : 0.70f;
            Color strip = Glow(AmberGlow, tier == 2 ? 0.75f : 1f);

            // Tier 1: slab, main tank (taller at tier 3), second tank and a flare stack.
            mb.Box(new Vector3(0, 0.07f, 0), new Vector3(0.95f, 0.14f, 0.8f), Steel);
            mb.Frustum(new Vector3(-0.22f, 0.14f, 0.05f), new Vector3(-0.22f, tankTop, 0.05f), 0.22f, 0.22f, 8, Hull);
            mb.Frustum(new Vector3(0.20f, 0.14f, -0.12f), new Vector3(0.20f, 0.52f, -0.12f), 0.17f, 0.17f, 8, HullDark);
            mb.Frustum(new Vector3(0.28f, 0.14f, 0.24f), new Vector3(0.28f, 1.05f, 0.24f), 0.08f, 0.06f, 6, Amber);
            mb.Frustum(new Vector3(0.28f, 1.05f, 0.24f), new Vector3(0.28f, 1.12f, 0.24f), 0.07f, 0.07f, 6, tier == 3 ? AmberBright : AmberGlow);
            mb.Box(new Vector3(-0.22f, tankTop + 0.03f, 0.05f), new Vector3(0.3f, 0.05f, 0.3f), Amber);
            if (tier < 2) return;

            // Tier 2: a lit band round the main tank, a transfer pipe over the top of the second
            // tank, and a horizontal storage tank along the front.
            mb.Frustum(new Vector3(-0.22f, 0.46f, 0.05f), new Vector3(-0.22f, 0.49f, 0.05f), 0.228f, 0.228f, 8, strip);
            mb.Frustum(new Vector3(0.20f, 0.50f, -0.12f), new Vector3(0.20f, 0.66f, -0.12f), 0.025f, 0.025f, 6, Amber);
            mb.Frustum(new Vector3(0.20f, 0.66f, -0.12f), new Vector3(-0.10f, 0.66f, 0.0f), 0.025f, 0.025f, 6, Amber);
            mb.Frustum(new Vector3(-0.42f, 0.23f, -0.30f), new Vector3(-0.06f, 0.23f, -0.30f), 0.085f, 0.085f, 8, Amber);
            mb.Box(new Vector3(-0.24f, 0.23f, -0.30f), new Vector3(0.04f, 0.18f, 0.18f), Steel);
            if (tier < 3) return;

            // Tier 3: a second, taller flare stack, a catwalk ring on the taller main tank, a domed
            // cap and a lit band on the second tank.
            mb.Frustum(new Vector3(0.04f, 0.14f, 0.31f), new Vector3(0.04f, 1.25f, 0.31f), 0.06f, 0.045f, 6, Amber);
            mb.Frustum(new Vector3(0.04f, 1.25f, 0.31f), new Vector3(0.04f, 1.31f, 0.31f), 0.055f, 0.055f, 6, AmberBright);
            mb.Frustum(new Vector3(-0.22f, 0.60f, 0.05f), new Vector3(-0.22f, 0.62f, 0.05f), 0.27f, 0.27f, 8, HullDark);
            mb.Dome(new Vector3(0.20f, 0.52f, -0.12f), 0.17f, 8, 2, HullDark);
            mb.Frustum(new Vector3(0.20f, 0.36f, -0.12f), new Vector3(0.20f, 0.39f, -0.12f), 0.176f, 0.176f, 8, strip);
        }

        private static void BuildLaboratory(MeshBuilder mb, int tier)
        {
            Color strip = Glow(CyanGlow, tier == 2 ? 0.8f : 1f);

            // Tier 1: round base, glowing dome (brighter each tier) and an antenna.
            mb.Frustum(new Vector3(0, 0, 0), new Vector3(0, 0.22f, 0), 0.46f, 0.42f, 8, Hull);
            mb.Dome(new Vector3(0, 0.22f, 0), 0.38f, 8, 3, Glow(CyanGlow, tier == 1 ? 0.45f : tier == 2 ? 0.55f : 0.65f));
            mb.Frustum(new Vector3(0.30f, 0.2f, -0.28f), new Vector3(0.30f, 0.95f, -0.28f), 0.025f, 0.015f, 5, HullDark);
            mb.Frustum(new Vector3(0.30f, 0.95f, -0.28f), new Vector3(0.30f, 1.03f, -0.28f), 0.05f, 0.0f, 5, tier == 3 ? CyanBright : CyanGlow);
            if (tier < 2) return;

            // Tier 2: a lit band round the base and a dish on a short mast at the rim.
            mb.Frustum(new Vector3(0, 0.12f, 0), new Vector3(0, 0.15f, 0), 0.444f, 0.441f, 8, strip);
            var dishPos = new Vector3(-0.30f, 0.58f, 0.27f);
            Vector3 aim = new Vector3(-0.45f, 0.8f, 0.4f).normalized;
            Beam(mb, new Vector3(-0.30f, 0.2f, 0.27f), dishPos, 0.02f, HullDark);
            mb.Frustum(dishPos, dishPos + aim * 0.06f, 0.03f, 0.15f, 8, Hull);
            Beam(mb, dishPos + aim * 0.06f, dishPos + aim * 0.16f, 0.01f, HullDark);
            mb.Frustum(dishPos + aim * 0.16f, dishPos + aim * 0.2f, 0.025f, 0f, 4, strip);
            if (tier < 3) return;

            // Tier 3: an observatory spire on the dome with a lit ring and tip, a bright halo
            // round the dome and a second antenna.
            mb.Frustum(new Vector3(0, 0.55f, 0), new Vector3(0, 1.0f, 0), 0.06f, 0.025f, 6, Hull);
            mb.Frustum(new Vector3(0, 0.77f, 0), new Vector3(0, 0.80f, 0), 0.058f, 0.058f, 6, CyanBright);
            mb.Frustum(new Vector3(0, 1.0f, 0), new Vector3(0, 1.12f, 0), 0.04f, 0f, 6, CyanBright);
            mb.Frustum(new Vector3(0, 0.43f, 0), new Vector3(0, 0.45f, 0), 0.36f, 0.36f, 8, Glow(CyanBright, 0.8f));
            mb.Frustum(new Vector3(0.33f, 0.2f, 0.25f), new Vector3(0.33f, 0.80f, 0.25f), 0.02f, 0.012f, 5, HullDark);
            mb.Frustum(new Vector3(0.33f, 0.80f, 0.25f), new Vector3(0.33f, 0.86f, 0.25f), 0.04f, 0f, 5, CyanGlow);
        }

        private static void BuildDepot(MeshBuilder mb, int tier)
        {
            Color strip = Glow(AmberGlow, tier == 2 ? 0.75f : 1f);

            // Tier 1: slab and a cluster of crates.
            mb.Box(new Vector3(0, 0.05f, 0), new Vector3(0.95f, 0.1f, 0.95f), Steel);
            mb.Box(new Vector3(-0.2f, 0.30f, -0.18f), new Vector3(0.42f, 0.40f, 0.42f), Amber);
            mb.Box(new Vector3(0.24f, 0.26f, -0.2f), new Vector3(0.36f, 0.32f, 0.36f), Hull);
            mb.Box(new Vector3(0.02f, 0.24f, 0.26f), new Vector3(0.5f, 0.28f, 0.34f), HullDark);
            mb.Box(new Vector3(-0.2f, 0.62f, -0.18f), new Vector3(0.3f, 0.22f, 0.3f), Hull);
            if (tier < 2) return;

            // Tier 2: more stock stacked on the low crates, a lit band on the big crate and a jib
            // crane in the back corner (taller at tier 3). The hook hangs clear of the stacks.
            mb.Box(new Vector3(0.10f, 0.48f, 0.26f), new Vector3(0.26f, 0.2f, 0.26f), Amber);
            mb.Box(new Vector3(0.24f, 0.52f, -0.2f), new Vector3(0.26f, 0.2f, 0.26f), HullDark);
            mb.Box(new Vector3(-0.2f, 0.42f, -0.18f), new Vector3(0.43f, 0.03f, 0.43f), strip);
            float craneTop = tier == 2 ? 0.95f : 1.2f;
            var jibEnd = new Vector3(0f, craneTop - 0.03f, 0f);
            Beam(mb, new Vector3(0.40f, 0.1f, 0.40f), new Vector3(0.40f, craneTop, 0.40f), 0.03f, Steel);
            Beam(mb, new Vector3(0.44f, craneTop - 0.03f, 0.44f), jibEnd, 0.02f, Amber);
            mb.Box(new Vector3(0.44f, craneTop - 0.03f, 0.44f), new Vector3(0.06f, 0.06f, 0.06f), Steel);
            Beam(mb, jibEnd, jibEnd + Vector3.down * 0.16f, 0.006f, HullDark);
            mb.Box(jibEnd + Vector3.down * 0.18f, new Vector3(0.05f, 0.03f, 0.05f), Amber);
            mb.Box(new Vector3(0.40f, craneTop + 0.03f, 0.40f), new Vector3(0.07f, 0.06f, 0.07f), strip);
            if (tier < 3) return;

            // Tier 3: the tallest stack, a lit band on the white crate and landing beacons on
            // three corners of the slab (the crane stands on the fourth).
            mb.Box(new Vector3(-0.2f, 0.84f, -0.18f), new Vector3(0.24f, 0.2f, 0.24f), Amber);
            mb.Box(new Vector3(0.24f, 0.30f, -0.2f), new Vector3(0.37f, 0.03f, 0.37f), strip);
            for (int x = -1; x <= 1; x += 2)
                for (int z = -1; z <= 1; z += 2)
                    if (x < 0 || z < 0)
                        mb.Box(new Vector3(x * 0.445f, 0.12f, z * 0.445f), new Vector3(0.04f, 0.04f, 0.04f), AmberBright);
        }

        /// <summary>
        /// Gas Harvester (v0.12.0), built on an orbital platform. Its intake funnel opens along +Z,
        /// which WorldView turns towards the gas giant, and glows where the gas is drawn in.
        /// </summary>
        private static void BuildHarvester(MeshBuilder mb, int tier)
        {
            Color strip = Glow(CyanGlow, tier == 2 ? 0.8f : 1f);
            Color intake = Glow(CyanGlow, tier == 1 ? 0.6f : tier == 2 ? 0.75f : 0.9f);
            const float y = 0.42f;   // funnel axis height

            // Tier 1: slab, a gas tank at the back, a cradle holding the intake funnel, the funnel
            // itself (narrow end at the back, mouth facing +Z) with its glowing throat, and a feed pipe.
            mb.Box(new Vector3(0, 0.06f, 0), new Vector3(0.85f, 0.12f, 0.85f), Steel);
            mb.Frustum(new Vector3(-0.22f, 0.12f, -0.24f), new Vector3(-0.22f, 0.62f, -0.24f), 0.15f, 0.15f, 8, Hull);
            mb.Dome(new Vector3(-0.22f, 0.62f, -0.24f), 0.15f, 8, 2, Hull);
            Beam(mb, new Vector3(0.12f, 0.12f, 0.02f), new Vector3(0.12f, y - 0.06f, 0.06f), 0.03f, HullDark);
            Beam(mb, new Vector3(0.12f, 0.12f, 0.28f), new Vector3(0.12f, y - 0.16f, 0.24f), 0.03f, HullDark);
            // The funnel is a capped cone, so the glowing intake sits just proud of its mouth.
            mb.Frustum(new Vector3(0.12f, y, -0.06f), new Vector3(0.12f, y, 0.44f), 0.08f, 0.30f, 8, Amber);
            mb.Frustum(new Vector3(0.12f, y, 0.44f), new Vector3(0.12f, y, 0.455f), 0.26f, 0.26f, 8, intake);
            mb.Frustum(new Vector3(0.12f, y, -0.06f), new Vector3(-0.10f, y, -0.20f), 0.045f, 0.045f, 6, HullDark);
            // A lit band high on the tank, seen from behind and above when the intake faces away.
            mb.Frustum(new Vector3(-0.22f, 0.52f, -0.24f), new Vector3(-0.22f, 0.55f, -0.24f), 0.156f, 0.156f, 8, Glow(CyanGlow, 0.6f));
            if (tier < 2) return;

            // Tier 2: a compressor block between tank and funnel with a lit band, a lit ring round
            // the tank, and a smaller second intake above the first.
            mb.Box(new Vector3(0.12f, 0.2f, -0.28f), new Vector3(0.32f, 0.16f, 0.22f), HullDark);
            mb.Box(new Vector3(0.12f, 0.24f, -0.394f), new Vector3(0.26f, 0.03f, 0.012f), strip);
            mb.Frustum(new Vector3(-0.22f, 0.40f, -0.24f), new Vector3(-0.22f, 0.43f, -0.24f), 0.156f, 0.156f, 8, strip);
            Beam(mb, new Vector3(0.12f, y + 0.08f, 0.0f), new Vector3(-0.08f, y + 0.30f, 0.02f), 0.025f, HullDark);
            mb.Frustum(new Vector3(-0.08f, y + 0.30f, -0.02f), new Vector3(-0.08f, y + 0.30f, 0.26f), 0.05f, 0.16f, 8, Amber);
            mb.Frustum(new Vector3(-0.08f, y + 0.30f, 0.26f), new Vector3(-0.08f, y + 0.30f, 0.272f), 0.135f, 0.135f, 8, intake);
            if (tier < 3) return;

            // Tier 3: a second tank, a bright collar on the main funnel mouth, a beacon mast and lit
            // trim round the slab.
            mb.Frustum(new Vector3(-0.30f, 0.12f, 0.16f), new Vector3(-0.30f, 0.50f, 0.16f), 0.11f, 0.11f, 8, Hull);
            mb.Dome(new Vector3(-0.30f, 0.50f, 0.16f), 0.11f, 8, 2, Hull);
            mb.Frustum(new Vector3(0.12f, y, 0.44f), new Vector3(0.12f, y, 0.47f), 0.31f, 0.31f, 8, CyanBright);   // a bright rim over the intake
            Beam(mb, new Vector3(0.36f, 0.12f, -0.36f), new Vector3(0.36f, 1.15f, -0.36f), 0.02f, HullDark);
            mb.Frustum(new Vector3(0.36f, 1.15f, -0.36f), new Vector3(0.36f, 1.25f, -0.36f), 0.05f, 0f, 6, CyanBright);
            for (int s = -1; s <= 1; s += 2)
            {
                mb.Box(new Vector3(0, 0.125f, s * 0.435f), new Vector3(0.62f, 0.014f, 0.025f), strip);
                mb.Box(new Vector3(s * 0.435f, 0.125f, 0), new Vector3(0.025f, 0.014f, 0.62f), strip);
            }
        }

        /// <summary>
        /// Light scaffold drawn around a facility while it is being upgraded: thin amber posts and
        /// rails with a warning light. Same frame as the facility model (base on y = 0).
        /// </summary>
        public static Mesh UpgradeScaffold()
        {
            return Cached("scaffold", mb =>
            {
                // The posts stand just outside the pad, where the curved ground falls away, so they
                // start below y = 0 and the planet hides the excess.
                const float h = 0.49f, top = 0.9f, foot = -0.12f;
                Color frame = Glow(Amber, 0.2f);
                for (int x = -1; x <= 1; x += 2)
                    for (int z = -1; z <= 1; z += 2)
                        Beam(mb, new Vector3(x * h, foot, z * h), new Vector3(x * h, top, z * h), 0.022f, frame);
                for (int s = -1; s <= 1; s += 2)
                {
                    foreach (float y in new[] { 0.45f, top })
                    {
                        mb.Box(new Vector3(0, y, s * h), new Vector3(2f * h, 0.025f, 0.025f), frame);
                        mb.Box(new Vector3(s * h, y, 0), new Vector3(0.025f, 0.025f, 2f * h), frame);
                    }
                }
                Beam(mb, new Vector3(-h, 0.02f, -h), new Vector3(h, 0.45f, -h), 0.012f, HullDark);
                Beam(mb, new Vector3(h, 0.02f, -h), new Vector3(h, 0.45f, h), 0.012f, HullDark);
                mb.Box(new Vector3(h, top + 0.04f, -h), new Vector3(0.07f, 0.06f, 0.07f), AmberBright);
                mb.Box(new Vector3(-h, top + 0.035f, h), new Vector3(0.05f, 0.05f, 0.05f), AmberGlow);
                return mb;
            });
        }

        /// <summary>
        /// Small colony rover, about 0.25 units long, pointing along +Z with its wheels on y = 0.
        /// </summary>
        public static Mesh Rover()
        {
            return Cached("rover", mb =>
            {
                mb.Box(new Vector3(0, 0.055f, 0), new Vector3(0.12f, 0.035f, 0.24f), Hull);
                mb.Box(new Vector3(0, 0.095f, 0.06f), new Vector3(0.11f, 0.05f, 0.08f), Hull);
                mb.Box(new Vector3(0, 0.1f, 0.101f), new Vector3(0.09f, 0.025f, 0.006f), HullDark);
                mb.Box(new Vector3(0, 0.09f, -0.06f), new Vector3(0.1f, 0.035f, 0.1f), Amber);
                for (int x = -1; x <= 1; x += 2)
                {
                    mb.Box(new Vector3(x * 0.035f, 0.06f, 0.122f), new Vector3(0.025f, 0.014f, 0.006f), AmberGlow);
                    for (int z = -1; z <= 1; z += 2)
                        mb.Frustum(new Vector3(x * 0.06f, 0.03f, z * 0.075f), new Vector3(x * 0.085f, 0.03f, z * 0.075f), 0.03f, 0.03f, 8, Steel);
                }
                Beam(mb, new Vector3(-0.04f, 0.12f, 0.03f), new Vector3(-0.04f, 0.19f, 0.03f), 0.004f, HullDark);
                mb.Box(new Vector3(-0.04f, 0.195f, 0.03f), new Vector3(0.012f, 0.012f, 0.012f), AmberGlow);
                return mb;
            });
        }

        /// <summary>
        /// Flat unit-radius disc in the XZ plane for the completion flash: a faint centre, a bright
        /// rim at about 0.9 and a soft outer edge. White, so the material tints it; vertex alpha
        /// scales the brightness under the premultiplied additive blend.
        /// </summary>
        public static Mesh Shockwave()
        {
            return Cached("shockwave", mb =>
            {
                Color faint = new Color(1f, 1f, 1f, 0.22f), dim = new Color(1f, 1f, 1f, 0.1f), clear = new Color(1f, 1f, 1f, 0f);
                mb.Annulus(0f, 0.6f, 48, faint, dim);
                mb.Annulus(0.6f, 0.9f, 48, dim, Color.white);
                mb.Annulus(0.9f, 1f, 48, Color.white, clear);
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

        /// <summary>
        /// Ring-station platform that carries one facility in orbit round a gas giant (v0.12.0). The
        /// deck top is at y = 0.07 like a pad's, so a facility model sits on it the same way; below
        /// hang a hub with a thruster glow and a habitat ring on three spokes. Front is +Z.
        /// </summary>
        public static Mesh OrbitalPlatform() { return OrbitalPlatform(false); }

        /// <summary>The platform; a locked one has a dim deck and no running lights.</summary>
        public static Mesh OrbitalPlatform(bool locked)
        {
            return Cached("platform:" + locked, mb =>
            {
                Color top = locked ? Hex("#3a4060") : Hex("#3fd6c9", 0.55f);
                Color lights = locked ? HullDark : Glow(CyanGlow, 0.8f);
                // Deck: a hexagonal slab with the lit landing square on top.
                mb.Frustum(new Vector3(0, -0.05f, 0), new Vector3(0, 0.05f, 0), 0.5f, 0.5f, 6, Steel);
                mb.Frustum(new Vector3(0, 0.05f, 0), new Vector3(0, 0.07f, 0), 0.34f, 0.30f, 6, top);
                // Hub under the deck, with an engine glow at the bottom.
                mb.Frustum(new Vector3(0, -0.05f, 0), new Vector3(0, -0.30f, 0), 0.2f, 0.09f, 8, HullDark);
                mb.Frustum(new Vector3(0, -0.30f, 0), new Vector3(0, -0.34f, 0), 0.09f, 0.06f, 8, locked ? Steel : Glow(AmberGlow, 0.9f));
                // Habitat ring on three spokes, with running lights.
                const int segments = 12;
                const float ringR = 0.66f, ringY = -0.14f;
                for (int i = 0; i < segments; i++)
                {
                    float a0 = Mathf.PI * 2f * i / segments, a1 = Mathf.PI * 2f * (i + 1) / segments;
                    var p0 = new Vector3(Mathf.Cos(a0) * ringR, ringY, Mathf.Sin(a0) * ringR);
                    var p1 = new Vector3(Mathf.Cos(a1) * ringR, ringY, Mathf.Sin(a1) * ringR);
                    mb.Frustum(p0, p1, 0.05f, 0.05f, 6, Hull);
                    if (i % 2 == 0) mb.Box(p0 + Vector3.up * 0.05f, new Vector3(0.04f, 0.02f, 0.04f), lights);
                }
                for (int k = 0; k < 3; k++)
                {
                    float a = Mathf.PI * 2f * k / 3f + Mathf.PI / 6f;
                    var rim = new Vector3(Mathf.Cos(a) * ringR, ringY, Mathf.Sin(a) * ringR);
                    Beam(mb, new Vector3(0, ringY, 0), rim, 0.022f, Steel);
                }
                // Two small radiator fins on the sides.
                for (int x = -1; x <= 1; x += 2)
                    mb.Box(new Vector3(x * 0.86f, ringY, 0), new Vector3(0.36f, 0.015f, 0.2f), locked ? Steel : Glow(PanelGlow, 0.3f));
                return mb;
            });
        }

        /// <summary>Visual tier of the command station: 1 for levels 1-3, 2 for levels 4-6, 3 for levels 7-10.</summary>
        public static int StationTier(int level)
        {
            return level >= 7 ? 3 : level >= 4 ? 2 : 1;
        }

        /// <summary>Tier 1 station; kept for callers that do not know the level.</summary>
        public static Mesh Station() { return Station(1); }

        /// <summary>
        /// The command station, centred on the origin with its spine along Y. Each tier keeps the
        /// model of the one before and adds to it: tier 2 a second habitat ring, a second pair of
        /// solar wings and two docking arms; tier 3 two more docking arms, an antenna array, a lit
        /// band round the spine and brighter windows and beacons. Everything stays within about
        /// 1.2 units of the spine so haulers holding near the station stay clear of it.
        /// </summary>
        public static Mesh Station(int tier)
        {
            tier = Mathf.Clamp(tier, 1, 3);
            return Cached("station:" + tier, mb =>
            {
                Color window = Glow(CyanGlow, tier == 1 ? 0.5f : tier == 2 ? 0.65f : 0.85f);
                Color panel = Glow(PanelGlow, tier == 1 ? 0.25f : tier == 2 ? 0.32f : 0.4f);

                // Tier 1: spine, end caps, mast, a habitat ring of 12 segments on four spokes, and
                // two solar wings.
                mb.Frustum(new Vector3(0, -0.45f, 0), new Vector3(0, 0.45f, 0), 0.22f, 0.22f, 8, Hull);
                mb.Frustum(new Vector3(0, 0.45f, 0), new Vector3(0, 0.75f, 0), 0.22f, 0.06f, 8, HullDark);
                mb.Frustum(new Vector3(0, -0.45f, 0), new Vector3(0, -0.7f, 0), 0.22f, 0.10f, 8, HullDark);
                mb.Frustum(new Vector3(0, 0.75f, 0), new Vector3(0, 1.05f, 0), 0.02f, 0.02f, 4, tier == 3 ? CyanBright : CyanGlow);
                for (int i = 0; i < 12; i++)
                {
                    float a = Mathf.PI * 2f * i / 12f;
                    var pos = new Vector3(Mathf.Cos(a) * 0.8f, 0, Mathf.Sin(a) * 0.8f);
                    var rot = Quaternion.Euler(0, -a * Mathf.Rad2Deg, 0);
                    mb.Box(pos, new Vector3(0.16f, 0.16f, 0.44f), rot, i % 3 == 0 ? window : Hull);
                }
                for (int i = 0; i < 4; i++)
                {
                    float a = Mathf.PI * 0.5f * i;
                    var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    mb.Frustum(dir * 0.2f, dir * 0.74f, 0.035f, 0.035f, 4, HullDark);
                }
                mb.Box(new Vector3(0, -0.15f, 0.72f), new Vector3(0.5f, 0.02f, 0.9f), Quaternion.Euler(0, 0, 18f), panel);
                mb.Box(new Vector3(0, -0.15f, -0.72f), new Vector3(0.5f, 0.02f, 0.9f), Quaternion.Euler(0, 0, -18f), panel);
                if (tier < 2) return mb;

                // Tier 2: a smaller second habitat ring above the first, on spokes set between the
                // lower ones; a second pair of solar wings on struts along X, below the rings; and
                // two docking arms angled down from the lower cap, each ending in a lit collar.
                const float ring2Y = 0.34f, ring2R = 0.58f;
                for (int i = 0; i < 10; i++)
                {
                    float a = Mathf.PI * 2f * (i + 0.5f) / 10f;
                    var pos = new Vector3(Mathf.Cos(a) * ring2R, ring2Y, Mathf.Sin(a) * ring2R);
                    var rot = Quaternion.Euler(0, -a * Mathf.Rad2Deg, 0);
                    mb.Box(pos, new Vector3(0.13f, 0.13f, 0.36f), rot, i % 2 == 0 ? window : Hull);
                }
                for (int i = 0; i < 4; i++)
                {
                    float a = Mathf.PI * 0.5f * i + Mathf.PI * 0.25f;
                    var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    mb.Frustum(dir * 0.2f + Vector3.up * ring2Y, dir * (ring2R - 0.06f) + Vector3.up * ring2Y, 0.03f, 0.03f, 4, HullDark);
                }
                for (int s = -1; s <= 1; s += 2)
                {
                    Beam(mb, new Vector3(s * 0.2f, -0.34f, 0), new Vector3(s * 0.32f, -0.34f, 0), 0.025f, HullDark);
                    mb.Box(new Vector3(s * 0.74f, -0.34f, 0), new Vector3(0.86f, 0.02f, 0.44f), Quaternion.Euler(s * 14f, 0, 0), panel);
                    mb.Box(new Vector3(s * 0.74f, -0.355f, 0), new Vector3(0.88f, 0.015f, 0.46f), Quaternion.Euler(s * 14f, 0, 0), HullDark);
                }
                // Two opposite arms at tier 2 (45 and 225 degrees); tier 3 adds the other two.
                for (int i = 0; i < (tier == 2 ? 2 : 4); i++)
                    DockingArm(mb, Mathf.PI * (tier == 2 ? i : 0.5f * i) + Mathf.PI * 0.25f, tier);
                if (tier < 3) return mb;

                // Tier 3: an antenna array above the mast (a dish and two whips with bright tips),
                // a lit band round the spine, and beacons on the outer ring.
                mb.Frustum(new Vector3(0, 1.05f, 0), new Vector3(0, 1.12f, 0), 0.06f, 0.06f, 6, Steel);
                var dishPos = new Vector3(0, 1.12f, 0);
                Vector3 aim = new Vector3(0.5f, 0.8f, 0.2f).normalized;
                mb.Frustum(dishPos, dishPos + aim * 0.07f, 0.03f, 0.17f, 8, Hull);
                Beam(mb, dishPos + aim * 0.07f, dishPos + aim * 0.2f, 0.01f, HullDark);
                mb.Frustum(dishPos + aim * 0.2f, dishPos + aim * 0.25f, 0.025f, 0f, 4, CyanBright);
                for (int s = -1; s <= 1; s += 2)
                {
                    Beam(mb, new Vector3(s * 0.12f, 0.6f, 0), new Vector3(s * 0.12f, 1.32f, 0), 0.012f, HullDark);
                    mb.Box(new Vector3(s * 0.12f, 1.34f, 0), new Vector3(0.04f, 0.04f, 0.04f), AmberBright);
                }
                mb.Frustum(new Vector3(0, 0.12f, 0), new Vector3(0, 0.18f, 0), 0.228f, 0.228f, 8, Glow(CyanBright, 0.9f));
                mb.Frustum(new Vector3(0, -0.28f, 0), new Vector3(0, -0.24f, 0), 0.228f, 0.228f, 8, Glow(CyanBright, 0.9f));
                for (int i = 0; i < 4; i++)
                {
                    float a = Mathf.PI * 0.5f * i + Mathf.PI / 12f;
                    mb.Box(new Vector3(Mathf.Cos(a) * 0.8f, 0.1f, Mathf.Sin(a) * 0.8f), new Vector3(0.05f, 0.05f, 0.05f), AmberBright);
                }
                return mb;
            });
        }

        /// <summary>A docking arm from the station's lower cap, out and down along an azimuth, with a lit collar.</summary>
        private static void DockingArm(MeshBuilder mb, float azimuth, int tier)
        {
            var dir = new Vector3(Mathf.Cos(azimuth), 0, Mathf.Sin(azimuth));
            Vector3 root = new Vector3(0, -0.55f, 0) + dir * 0.14f;
            Vector3 elbow = root + dir * 0.42f + Vector3.down * 0.12f;
            Vector3 tip = elbow + dir * 0.2f;
            Beam(mb, root, elbow, 0.035f, Steel);
            mb.Frustum(elbow, tip, 0.05f, 0.05f, 6, Hull);
            mb.Frustum(tip, tip + dir * 0.06f, 0.075f, 0.075f, 6, HullDark);
            mb.Frustum(tip + dir * 0.06f, tip + dir * 0.08f, 0.06f, 0.06f, 6, tier == 3 ? AmberBright : AmberGlow);
        }

        /// <summary>
        /// Light scaffold drawn round the station while it is upgrading: a cage of thin amber posts
        /// and rails around the spine, inside the habitat ring, with warning lights. Same frame as Station().
        /// </summary>
        public static Mesh StationScaffold()
        {
            return Cached("station-scaffold", mb =>
            {
                Color frame = Glow(Amber, 0.3f);
                const float r = 0.36f, bottom = -0.62f, top = 0.86f;
                var corners = new Vector3[8];
                for (int i = 0; i < 8; i++)
                {
                    float a = Mathf.PI * 2f * (i + 0.5f) / 8f;
                    corners[i] = new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
                }
                for (int i = 0; i < 8; i += 2) Beam(mb, corners[i] + Vector3.up * bottom, corners[i] + Vector3.up * top, 0.016f, frame);
                foreach (float y in new[] { -0.5f, 0.55f, top })
                    for (int i = 0; i < 8; i++)
                        Beam(mb, corners[i] + Vector3.up * y, corners[(i + 1) % 8] + Vector3.up * y, 0.012f, frame);
                mb.Box(corners[0] + Vector3.up * (top + 0.04f), new Vector3(0.06f, 0.06f, 0.06f), AmberBright);
                mb.Box(corners[4] + Vector3.up * (top + 0.04f), new Vector3(0.06f, 0.06f, 0.06f), AmberBright);
                mb.Box(corners[2] + Vector3.up * (bottom - 0.03f), new Vector3(0.05f, 0.05f, 0.05f), AmberGlow);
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
                else if (role == ShipRole.Research) BuildResearchVessel(mb);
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

        // ------------------------------------------------------------------ megaprojects (v0.16.0)

        /// <summary>
        /// Radius of the Orbital Ring round the home star, in system units: between the lattice shell
        /// (1.5) and the station, which orbits at 2.5 and reaches about 0.61 towards the star with
        /// its Trade Concourse (the ring's docks reach out to about 1.83).
        /// </summary>
        public const float MegaRingRadius = 1.7f;
        /// <summary>Radius of the Dyson Lattice shell round the home star, in system units.</summary>
        public const float MegaLatticeRadius = 1.5f;
        /// <summary>Length of the Stellar Foundry's draw beam ahead of its intake (local units, before the landmark's scale).</summary>
        public const float FoundryBeamLength = 1.2f;
        /// <summary>Height of one Hyperlane Beacon spire section (local units).</summary>
        public const float BeaconSection = 0.55f;
        /// <summary>Lattice panels added per finished Dyson Lattice stage (of the 80 faces of the shell).</summary>
        private const int LatticePanelsPerStage = 12;

        /// <summary>True for the megaprojects that have a landmark in the home system.</summary>
        public static bool HasMegaLandmark(int id) { return id >= MegaprojectCatalog.OrbitalRing && id <= MegaprojectCatalog.HyperlaneBeacon; }

        /// <summary>
        /// The landmark of a megaproject with <paramref name="stages"/> stages finished (1 to 5), or
        /// null for an id without one. Each stage keeps the parts of the one before and adds more,
        /// so the landmark visibly grows. Frames: Orbital Ring and Dyson Lattice are centred on the
        /// star; the Trade Concourse is in the station's own frame; the Deep-Space Array, Stellar
        /// Foundry and Hyperlane Beacon stand on their own origin (see WorldView.Mega).
        /// </summary>
        public static Mesh Megaproject(int id, int stages)
        {
            if (!HasMegaLandmark(id)) return null;
            stages = Mathf.Clamp(stages, 1, 5);
            return Cached("mega:" + id + ":" + stages, mb =>
            {
                switch (id)
                {
                    case MegaprojectCatalog.OrbitalRing: BuildOrbitalRing(mb, stages); break;
                    case MegaprojectCatalog.DysonLattice: BuildDysonLattice(mb, stages); break;
                    case MegaprojectCatalog.DeepSpaceArray: BuildDeepSpaceArray(mb, stages); break;
                    case MegaprojectCatalog.TradeConcourse: BuildTradeConcourse(mb, stages); break;
                    case MegaprojectCatalog.StellarFoundry: BuildStellarFoundry(mb, stages); break;
                    default: BuildHyperlaneBeacon(mb, stages); break;
                }
                return mb;
            });
        }

        /// <summary>A point on a circle in the XZ plane at height <paramref name="y"/>.</summary>
        private static Vector3 OnCircle(float radius, float y, float angle)
        {
            return new Vector3(Mathf.Cos(angle) * radius, y, Mathf.Sin(angle) * radius);
        }

        /// <summary>A tube along an arc of a circle in the XZ plane, in straight sections.</summary>
        private static void TubeArc(MeshBuilder mb, float radius, float y, float a0, float a1, int sections, float tube, int sides, Color col)
        {
            for (int i = 0; i < sections; i++)
            {
                float t0 = Mathf.Lerp(a0, a1, (float)i / sections), t1 = Mathf.Lerp(a0, a1, (float)(i + 1) / sections);
                mb.Frustum(OnCircle(radius, y, t0), OnCircle(radius, y, t1), tube, tube, sides, col);
            }
        }

        /// <summary>Box rotation for a part on a circle at <paramref name="angle"/>: local X points out from the centre, local Z along the circle.</summary>
        private static Quaternion OnCircleRotation(float angle) { return Quaternion.Euler(0, -angle * Mathf.Rad2Deg, 0); }

        /// <summary>
        /// Orbital Ring: a ring of docks and silos round the star in the XZ plane, one fifth per
        /// stage (a main tube and an inner rail, a dock module with lit windows, two silos and running
        /// lights per fifth). The gaps between the fifths close when the ring is complete. About 370
        /// triangles per stage.
        /// </summary>
        private static void BuildOrbitalRing(MeshBuilder mb, int stages)
        {
            const float r = MegaRingRadius, rail = MegaRingRadius - 0.17f;
            float span = Mathf.PI * 2f / 5f, gap = stages >= 5 ? 0f : 0.045f;
            Color windows = Glow(CyanGlow, 0.85f), lights = Glow(AmberGlow, 1f);
            for (int k = 0; k < stages; k++)
            {
                float a0 = k * span + gap, a1 = (k + 1) * span - gap, mid = (a0 + a1) * 0.5f;
                TubeArc(mb, r, 0f, a0, a1, 6, 0.065f, 6, Hull);
                TubeArc(mb, rail, 0f, a0, a1, 6, 0.025f, 4, HullDark);
                foreach (float t in new[] { 0.2f, 0.8f })
                {
                    float a = Mathf.Lerp(a0, a1, t);
                    Beam(mb, OnCircle(rail, 0f, a), OnCircle(r, 0f, a), 0.02f, Steel);
                }
                // Dock module with a lit window band on its outer face.
                mb.Box(OnCircle(r, 0f, mid), new Vector3(0.24f, 0.2f, 0.38f), OnCircleRotation(mid), Steel);
                mb.Box(OnCircle(r + 0.124f, 0.02f, mid), new Vector3(0.012f, 0.05f, 0.3f), OnCircleRotation(mid), windows);
                // Silos near the ends of the section, and running lights on top.
                foreach (float t in new[] { 0.12f, 0.88f })
                {
                    float a = Mathf.Lerp(a0, a1, t);
                    Vector3 p = OnCircle(r, 0f, a);
                    mb.Frustum(p + Vector3.down * 0.15f, p + Vector3.up * 0.15f, 0.075f, 0.075f, 6, Amber);
                }
                foreach (float t in new[] { 0.32f, 0.68f })
                    mb.Box(OnCircle(r, 0.075f, Mathf.Lerp(a0, a1, t)), new Vector3(0.045f, 0.03f, 0.045f), lights);
            }
        }

        /// <summary>
        /// Dyson Lattice: collector panels on a shell round the star, twelve more per stage, in a
        /// belt that starts at the star's equator and widens towards the poles (60 of the shell's 80
        /// faces when complete, so the poles stay open). Each panel is an inset triangular slab: a
        /// glowing collector face outwards (the camera side, which the star does not light) and a
        /// pale hull face inwards. 8 triangles per panel, about 100 per stage.
        /// </summary>
        private static void BuildDysonLattice(MeshBuilder mb, int stages)
        {
            List<Vector3> verts;
            List<int> tris;
            Icosphere(1, out verts, out tris);
            int faces = tris.Count / 3;
            var centroids = new Vector3[faces];
            var order = new List<int>(faces);
            for (int f = 0; f < faces; f++)
            {
                centroids[f] = (verts[tris[f * 3]] + verts[tris[f * 3 + 1]] + verts[tris[f * 3 + 2]]) / 3f;
                order.Add(f);
            }
            order.Sort((a, b) =>
            {
                int byBelt = Mathf.Abs(centroids[a].y).CompareTo(Mathf.Abs(centroids[b].y));
                return byBelt != 0 ? byBelt : a.CompareTo(b);
            });

            const float r = MegaLatticeRadius, inset = 0.74f, depth = 0.05f;
            Color collector = Glow(PanelGlow, 0.6f), frame = Glow(Amber, 0.35f);
            int shown = Mathf.Min(faces, stages * LatticePanelsPerStage);
            for (int i = 0; i < shown; i++)
            {
                int f = order[i];
                Vector3 c = centroids[f], n = c.normalized;
                var outer = new Vector3[3];
                var inner = new Vector3[3];
                for (int k = 0; k < 3; k++)
                {
                    Vector3 v = verts[tris[f * 3 + k]];
                    outer[k] = (c + (v - c) * inset) * r;
                    inner[k] = outer[k] - n * depth;
                }
                mb.Tri(outer[0], outer[1], outer[2], collector, n);
                mb.Tri(inner[0], inner[1], inner[2], Hull, -n);
                Vector3 centre = c * r;
                for (int k = 0; k < 3; k++)
                {
                    int j = (k + 1) % 3;
                    Vector3 side = (outer[k] + outer[j]) * 0.5f - centre;
                    mb.Quad(outer[k], outer[j], inner[j], inner[k], k == 0 ? frame : Steel, side);
                }
            }
        }

        /// <summary>
        /// Deep-Space Array: a truss with a control module and one great dish per stage, filled from
        /// the middle outwards. The truss runs along X; the dishes stand up and lean towards +Z
        /// (outwards, away from the star), each with a feed and a glowing receiver. About 85
        /// triangles per dish, 570 when complete.
        /// </summary>
        private static void BuildDeepSpaceArray(MeshBuilder mb, int stages)
        {
            const float spacing = 0.62f, half = 2f * spacing + 0.36f, rail = 0.13f;
            Color windows = Glow(CyanGlow, 0.8f);
            Beam(mb, new Vector3(-half, 0f, -rail), new Vector3(half, 0f, -rail), 0.04f, Steel);
            Beam(mb, new Vector3(-half, 0f, rail), new Vector3(half, 0f, rail), 0.04f, Steel);
            for (int i = -2; i <= 2; i++)
                Beam(mb, new Vector3(i * spacing, 0f, -rail), new Vector3(i * spacing, 0f, rail), 0.03f, HullDark);
            // Control module at one end, with lit windows and a solar wing.
            mb.Box(new Vector3(-half - 0.2f, 0f, 0f), new Vector3(0.4f, 0.28f, 0.44f), Hull);
            mb.Box(new Vector3(-half - 0.2f, 0.03f, 0.222f), new Vector3(0.3f, 0.05f, 0.012f), windows);
            mb.Box(new Vector3(-half - 0.2f, 0.18f, -0.1f), new Vector3(0.7f, 0.02f, 0.3f), Quaternion.Euler(-20f, 0f, 0f), Glow(PanelGlow, 0.35f));

            Vector3 aim = new Vector3(0f, 0.82f, 0.57f).normalized;
            int[] slots = { 0, -1, 1, -2, 2 };
            for (int k = 0; k < stages; k++)
            {
                Vector3 foot = new Vector3(slots[k] * spacing, 0.04f, 0f);
                Vector3 top = foot + Vector3.up * 0.34f;
                Beam(mb, foot, top, 0.03f, HullDark);
                mb.Frustum(top, top + aim * 0.1f, 0.05f, 0.28f, 10, Hull);
                Beam(mb, top + aim * 0.1f, top + aim * 0.34f, 0.012f, HullDark);
                mb.Frustum(top + aim * 0.34f, top + aim * 0.4f, 0.035f, 0f, 6, k == 4 ? CyanBright : CyanGlow);
            }
        }

        /// <summary>
        /// Trade Concourse: a trading ring round the command station, in the station's frame (spine
        /// along Y, habitat ring at radius 0.8). One fifth of the ring per stage, each with a market
        /// pod and lit windows, a spoke to the spine, cargo and lights; it stays inside the space the
        /// station keeps clear for haulers (about 2.4 station units). About 210 triangles per stage.
        /// </summary>
        private static void BuildTradeConcourse(MeshBuilder mb, int stages)
        {
            // Just above the habitat ring's plane, so the market pods clear the tips of the solar wings.
            const float r = 1.3f, y = 0.12f;
            float span = Mathf.PI * 2f / 5f, gap = stages >= 5 ? 0f : 0.05f;
            Color windows = Glow(AmberGlow, 0.85f), lights = Glow(CyanGlow, 1f);
            for (int k = 0; k < stages; k++)
            {
                float a0 = k * span + gap, a1 = (k + 1) * span - gap, mid = (a0 + a1) * 0.5f;
                TubeArc(mb, r, y, a0, a1, 5, 0.085f, 6, Hull);
                mb.Box(OnCircle(r, y, mid), new Vector3(0.3f, 0.26f, 0.46f), OnCircleRotation(mid), Amber);
                mb.Box(OnCircle(r + 0.151f, y + 0.03f, mid), new Vector3(0.012f, 0.06f, 0.38f), OnCircleRotation(mid), windows);
                Beam(mb, OnCircle(0.24f, y, mid), OnCircle(r - 0.15f, y, mid), 0.03f, HullDark);
                float c0 = Mathf.Lerp(a0, a1, 0.22f), c1 = Mathf.Lerp(a0, a1, 0.78f);
                mb.Box(OnCircle(r, y + 0.14f, c0), new Vector3(0.14f, 0.12f, 0.2f), OnCircleRotation(c0), Hull);
                mb.Box(OnCircle(r, y + 0.14f, c1), new Vector3(0.14f, 0.12f, 0.2f), OnCircleRotation(c1), Amber);
                mb.Box(OnCircle(r, y + 0.1f, a0 + 0.03f), new Vector3(0.05f, 0.05f, 0.05f), lights);
                mb.Box(OnCircle(r, y + 0.1f, a1 - 0.03f), new Vector3(0.05f, 0.05f, 0.05f), lights);
            }
        }

        /// <summary>
        /// Stellar Foundry: a forge whose intake faces +Z (WorldView turns it towards the star) with
        /// a glowing draw beam of FoundryBeamLength ahead of the intake. Stage 1 is the core and
        /// intake; then smelter tanks, radiator fins, a second tank pair with an output spine, and
        /// finally a bright halo round the intake. About 650 triangles when complete.
        /// </summary>
        private static void BuildStellarFoundry(MeshBuilder mb, int stages)
        {
            Color strip = Glow(AmberGlow, 0.9f);
            // Stage 1: core hub along Z, the intake funnel, its glowing throat and the draw beam.
            mb.Frustum(new Vector3(0, 0, -0.45f), new Vector3(0, 0, 0.15f), 0.26f, 0.26f, 8, Steel);
            mb.Frustum(new Vector3(0, 0, 0.15f), new Vector3(0, 0, 0.55f), 0.2f, 0.46f, 10, Amber);
            mb.Frustum(new Vector3(0, 0, 0.53f), new Vector3(0, 0, 0.56f), 0.42f, 0.42f, 10, AmberBright);
            mb.Frustum(new Vector3(0, 0, 0.6f), new Vector3(0, 0, 0.6f + FoundryBeamLength), 0.05f, 0.02f, 6, Glow(AmberGlow, 1f));
            mb.Frustum(new Vector3(0, 0, -0.2f), new Vector3(0, 0, -0.16f), 0.265f, 0.265f, 8, strip);
            if (stages < 2) return;

            // Stage 2: a pair of smelter tanks beside the hub, with lit bands.
            for (int s = -1; s <= 1; s += 2)
            {
                mb.Frustum(new Vector3(s * 0.44f, -0.3f, -0.2f), new Vector3(s * 0.44f, 0.32f, -0.2f), 0.15f, 0.15f, 8, Hull);
                mb.Frustum(new Vector3(s * 0.44f, 0.12f, -0.2f), new Vector3(s * 0.44f, 0.15f, -0.2f), 0.156f, 0.156f, 8, strip);
                Beam(mb, new Vector3(s * 0.26f, 0f, -0.2f), new Vector3(s * 0.3f, 0f, -0.2f), 0.04f, HullDark);
            }
            if (stages < 3) return;

            // Stage 3: radiator fins above and below the hub, glowing with waste heat.
            for (int s = -1; s <= 1; s += 2)
            {
                mb.Box(new Vector3(0, s * 0.48f, -0.3f), new Vector3(0.05f, 0.42f, 0.8f), Glow(Amber, 0.55f));
                Beam(mb, new Vector3(0, s * 0.24f, -0.3f), new Vector3(0, s * 0.28f, -0.3f), 0.04f, HullDark);
            }
            if (stages < 4) return;

            // Stage 4: a second tank pair further back and an output spine with a loading module.
            for (int s = -1; s <= 1; s += 2)
            {
                mb.Frustum(new Vector3(s * 0.44f, -0.26f, -0.62f), new Vector3(s * 0.44f, 0.26f, -0.62f), 0.13f, 0.13f, 8, Hull);
                Beam(mb, new Vector3(s * 0.3f, 0f, -0.62f), new Vector3(0f, 0f, -0.62f), 0.035f, HullDark);
            }
            Beam(mb, new Vector3(0, 0, -0.45f), new Vector3(0, 0, -1.0f), 0.06f, HullDark);
            mb.Box(new Vector3(0, 0, -1.08f), new Vector3(0.42f, 0.3f, 0.2f), Hull);
            mb.Box(new Vector3(0, 0.1f, -1.181f), new Vector3(0.3f, 0.04f, 0.012f), strip);
            if (stages < 5) return;

            // Stage 5: a bright halo round the intake on four struts, and beacons on the fins.
            const int sections = 12;
            const float halo = 0.66f, z = 0.5f;
            for (int i = 0; i < sections; i++)
            {
                float a0 = Mathf.PI * 2f * i / sections, a1 = Mathf.PI * 2f * (i + 1) / sections;
                mb.Frustum(new Vector3(Mathf.Cos(a0) * halo, Mathf.Sin(a0) * halo, z), new Vector3(Mathf.Cos(a1) * halo, Mathf.Sin(a1) * halo, z), 0.035f, 0.035f, 4, AmberBright);
            }
            for (int i = 0; i < 4; i++)
            {
                float a = Mathf.PI * 0.5f * i + Mathf.PI * 0.25f;
                Beam(mb, new Vector3(Mathf.Cos(a) * 0.36f, Mathf.Sin(a) * 0.36f, 0.45f), new Vector3(Mathf.Cos(a) * halo, Mathf.Sin(a) * halo, z), 0.015f, HullDark);
            }
            for (int s = -1; s <= 1; s += 2)
                mb.Box(new Vector3(0, s * 0.71f, -0.3f), new Vector3(0.06f, 0.05f, 0.06f), AmberBright);
        }

        /// <summary>
        /// Hyperlane Beacon: a spire standing on +Y from a base hub. Each stage adds a section of the
        /// spire (BeaconSection tall, tapering) and a glowing ring round it on three struts; the tip
        /// carries the beacon light, brighter when complete. About 260 triangles per stage.
        /// </summary>
        private static void BuildHyperlaneBeacon(MeshBuilder mb, int stages)
        {
            mb.Frustum(new Vector3(0, 0, 0), new Vector3(0, 0.3f, 0), 0.34f, 0.22f, 8, Steel);
            for (int i = 0; i < 4; i++)
            {
                float a = Mathf.PI * 0.5f * i;
                mb.Box(OnCircle(0.3f, 0.1f, a), new Vector3(0.24f, 0.2f, 0.05f), OnCircleRotation(a), HullDark);
            }
            mb.Frustum(new Vector3(0, 0.2f, 0), new Vector3(0, 0.23f, 0), 0.275f, 0.27f, 8, Glow(CyanGlow, 0.8f));

            Color ring = Glow(CyanGlow, stages >= 5 ? 1f : 0.85f);
            float top = 0.3f;
            for (int k = 0; k < stages; k++)
            {
                float y0 = 0.3f + k * BeaconSection, y1 = y0 + BeaconSection;
                float r0 = 0.16f - k * 0.022f, r1 = 0.16f - (k + 1) * 0.022f;
                mb.Frustum(new Vector3(0, y0, 0), new Vector3(0, y1, 0), r0, r1, 6, Hull);
                float ringY = y1 - 0.12f, ringR = 0.52f - k * 0.06f;
                const int sections = 12;
                for (int i = 0; i < sections; i++)
                {
                    float a0 = Mathf.PI * 2f * i / sections, a1 = Mathf.PI * 2f * (i + 1) / sections;
                    mb.Frustum(OnCircle(ringR, ringY, a0), OnCircle(ringR, ringY, a1), 0.028f, 0.028f, 4, ring);
                }
                for (int i = 0; i < 3; i++)
                {
                    float a = Mathf.PI * 2f * i / 3f + k * 0.5f;
                    Beam(mb, OnCircle(r1 + 0.01f, ringY, a), OnCircle(ringR, ringY, a), 0.012f, HullDark);
                }
                top = y1;
            }
            mb.Frustum(new Vector3(0, top, 0), new Vector3(0, top + 0.3f, 0), 0.06f, 0f, 6, stages >= 5 ? CyanBright : CyanGlow);
            if (stages >= 5) mb.Box(new Vector3(0, top + 0.02f, 0), new Vector3(0.12f, 0.04f, 0.12f), AmberBright);
        }

        // ------------------------------------------------------------------ research vessel and anomalies (v0.19.0)

        /// <summary>
        /// The research vessel: a long white science hull pointing along +Z, a sensor dish on a mast,
        /// a glowing sensor ring round the middle and violet engine glow. About 230 triangles.
        /// </summary>
        private static void BuildResearchVessel(MeshBuilder mb)
        {
            Color violet = Hex("#9b7bff"), violetGlow = Hex("#c2a8ff", 1f);
            mb.Frustum(new Vector3(0, 0, -0.42f), new Vector3(0, 0, 0.32f), 0.13f, 0.13f, 6, Hull);
            mb.Frustum(new Vector3(0, 0, 0.32f), new Vector3(0, 0, 0.62f), 0.13f, 0.05f, 6, Hull);
            mb.Box(new Vector3(0, 0.08f, 0.38f), new Vector3(0.1f, 0.06f, 0.16f), Glow(CyanGlow, 0.7f));
            // Sensor ring round the hull on four struts.
            const int sections = 10;
            for (int i = 0; i < sections; i++)
            {
                float a0 = Mathf.PI * 2f * i / sections, a1 = Mathf.PI * 2f * (i + 1) / sections;
                Vector3 p0 = new Vector3(Mathf.Cos(a0) * 0.3f, Mathf.Sin(a0) * 0.3f, 0.02f), p1 = new Vector3(Mathf.Cos(a1) * 0.3f, Mathf.Sin(a1) * 0.3f, 0.02f);
                mb.Frustum(p0, p1, 0.022f, 0.022f, 4, violetGlow);
            }
            for (int i = 0; i < 4; i++)
            {
                float a = Mathf.PI * 0.5f * i + Mathf.PI * 0.25f;
                Beam(mb, new Vector3(Mathf.Cos(a) * 0.12f, Mathf.Sin(a) * 0.12f, 0.02f), new Vector3(Mathf.Cos(a) * 0.29f, Mathf.Sin(a) * 0.29f, 0.02f), 0.012f, HullDark);
            }
            // Mast and dish on top, facing forward.
            Beam(mb, new Vector3(0, 0.12f, -0.18f), new Vector3(0, 0.34f, -0.18f), 0.018f, Steel);
            mb.Frustum(new Vector3(0, 0.36f, -0.24f), new Vector3(0, 0.36f, -0.12f), 0.02f, 0.16f, 8, Hull);
            mb.Box(new Vector3(0, 0.36f, -0.1f), new Vector3(0.04f, 0.04f, 0.04f), violetGlow);
            // Side pods and engines.
            mb.Box(new Vector3(0.17f, -0.05f, -0.2f), new Vector3(0.08f, 0.08f, 0.3f), violet);
            mb.Box(new Vector3(-0.17f, -0.05f, -0.2f), new Vector3(0.08f, 0.08f, 0.3f), violet);
            mb.Frustum(new Vector3(0, 0, -0.42f), new Vector3(0, 0, -0.52f), 0.1f, 0.07f, 6, violetGlow);
        }

        /// <summary>
        /// The marker of an anomaly in the system view, centred on its origin, about 1 unit across
        /// (WorldView.Anomaly scales and turns it). Each kind has its own silhouette and glow colour:
        /// a broken hull, crackling storm shards, an obelisk with rings, a crystal cluster, a lens
        /// ring and a dish with signal rings. 100 to 400 triangles each.
        /// </summary>
        public static Mesh Anomaly(AnomalyKind kind)
        {
            return Cached("anomaly:" + kind, mb =>
            {
                switch (kind)
                {
                    case AnomalyKind.DerelictHulk: BuildDerelict(mb); break;
                    case AnomalyKind.IonStorm: BuildIonStorm(mb); break;
                    case AnomalyKind.AncientBeacon: BuildAncientBeacon(mb); break;
                    case AnomalyKind.CrystalField: BuildCrystalField(mb); break;
                    case AnomalyKind.GravitationalLens: BuildLens(mb); break;
                    default: BuildSignalSource(mb); break;
                }
                return mb;
            });
        }

        /// <summary>The glow colour of an anomaly kind, for its halo (WorldView.Anomaly).</summary>
        public static Color AnomalyGlow(AnomalyKind kind)
        {
            switch (kind)
            {
                case AnomalyKind.DerelictHulk: return new Color(1f, 0.62f, 0.25f);
                case AnomalyKind.IonStorm: return new Color(0.45f, 0.65f, 1f);
                case AnomalyKind.AncientBeacon: return new Color(0.4f, 1f, 0.85f);
                case AnomalyKind.CrystalField: return new Color(0.75f, 0.45f, 1f);
                case AnomalyKind.GravitationalLens: return new Color(0.85f, 0.9f, 1f);
                default: return new Color(0.4f, 1f, 0.55f);
            }
        }

        /// <summary>A faceted ball added to a mesh being built.</summary>
        private static void AddSphere(MeshBuilder mb, Vector3 center, float radius, int subdivisions, Color col)
        {
            List<Vector3> verts; List<int> tris;
            Icosphere(subdivisions, out verts, out tris);
            for (int i = 0; i < tris.Count; i += 3)
            {
                Vector3 a = verts[tris[i]], b = verts[tris[i + 1]], c = verts[tris[i + 2]];
                mb.Tri(center + a * radius, center + b * radius, center + c * radius, col, a + b + c);
            }
        }

        /// <summary>A drifting broken hull: a long tilted section, a snapped-off bow, loose plates and dim amber lights.</summary>
        private static void BuildDerelict(MeshBuilder mb)
        {
            Color rust = Hex("#7a5a48"), dark = Hex("#3d4150");
            mb.Box(new Vector3(0, 0, 0), new Vector3(0.28f, 0.22f, 0.7f), Quaternion.Euler(8, 12, 18), HullDark);
            mb.Box(new Vector3(0.05f, 0.14f, -0.05f), new Vector3(0.18f, 0.1f, 0.34f), Quaternion.Euler(8, 12, 18), rust);
            mb.Frustum(new Vector3(0.12f, 0.08f, 0.42f), new Vector3(0.24f, 0.16f, 0.72f), 0.12f, 0.03f, 5, dark);
            mb.Frustum(new Vector3(-0.1f, -0.06f, -0.4f), new Vector3(-0.16f, -0.1f, -0.55f), 0.1f, 0.12f, 6, Steel);
            mb.Box(new Vector3(-0.32f, 0.1f, 0.2f), new Vector3(0.16f, 0.02f, 0.12f), Quaternion.Euler(30, 40, 10), rust);
            mb.Box(new Vector3(0.3f, -0.18f, -0.25f), new Vector3(0.12f, 0.02f, 0.18f), Quaternion.Euler(-20, 10, 50), HullDark);
            mb.Box(new Vector3(0.02f, 0.13f, 0.22f), new Vector3(0.04f, 0.03f, 0.04f), Glow(AmberGlow, 0.7f));
            mb.Box(new Vector3(-0.08f, -0.02f, -0.3f), new Vector3(0.03f, 0.03f, 0.03f), Glow(AmberGlow, 0.5f));
        }

        /// <summary>Jagged glowing shards round a dark core, like frozen lightning.</summary>
        private static void BuildIonStorm(MeshBuilder mb)
        {
            Color core = Hex("#26315c"), bolt = Hex("#7fa8ff", 1f), pale = Hex("#cfe0ff", 1f);
            AddSphere(mb, Vector3.zero, 0.2f, 0, core);
            var rng = new System.Random(52);
            for (int i = 0; i < 9; i++)
            {
                Vector3 dir = RandomDir(rng);
                Vector3 side = Vector3.Cross(dir, Vector3.up).normalized;
                if (side.sqrMagnitude < 0.01f) side = Vector3.right;
                Vector3 a = dir * 0.2f, b = dir * 0.38f + side * 0.08f, c = dir * 0.56f - side * 0.05f;
                mb.Frustum(a, b, 0.035f, 0.025f, 4, i % 3 == 0 ? pale : bolt);
                mb.Frustum(b, c, 0.025f, 0f, 4, bolt);
            }
        }

        /// <summary>A dark obelisk with a glowing seam, two tilted rings round it and a light on top.</summary>
        private static void BuildAncientBeacon(MeshBuilder mb)
        {
            Color stone = Hex("#2f3a3a"), seam = Hex("#5ff0c8", 1f);
            mb.Frustum(new Vector3(0, -0.45f, 0), new Vector3(0, 0.35f, 0), 0.14f, 0.08f, 4, stone);
            mb.Frustum(new Vector3(0, 0.35f, 0), new Vector3(0, 0.5f, 0), 0.08f, 0f, 4, stone);
            mb.Box(new Vector3(0, -0.05f, 0.105f), new Vector3(0.03f, 0.6f, 0.02f), seam);
            mb.Box(new Vector3(0, 0.52f, 0), new Vector3(0.05f, 0.05f, 0.05f), Glow(CyanBright, 1f));
            for (int r = 0; r < 2; r++)
            {
                var tilt = Quaternion.Euler(r == 0 ? 18f : -24f, r * 50f, r == 0 ? 8f : -12f);
                float radius = r == 0 ? 0.34f : 0.27f, y = r == 0 ? 0.05f : -0.18f;
                const int sections = 14;
                for (int i = 0; i < sections; i++)
                {
                    float a0 = Mathf.PI * 2f * i / sections, a1 = Mathf.PI * 2f * (i + 1) / sections;
                    mb.Frustum(tilt * OnCircle(radius, y, a0), tilt * OnCircle(radius, y, a1), 0.016f, 0.016f, 4, Glow(seam, 0.8f));
                }
            }
        }

        /// <summary>A cluster of glowing violet crystal prisms on a rough rock.</summary>
        private static void BuildCrystalField(MeshBuilder mb)
        {
            Color rock = Hex("#3b3346"), crystal = Hex("#b27bff", 0.85f), bright = Hex("#e2c8ff", 1f);
            AddSphere(mb, Vector3.zero, 0.18f, 0, rock);
            var rng = new System.Random(31);
            for (int i = 0; i < 8; i++)
            {
                Vector3 dir = RandomDir(rng);
                if (dir.y < -0.2f) dir.y = -dir.y;
                float length = 0.3f + (float)rng.NextDouble() * 0.28f;
                mb.Frustum(dir * 0.15f, dir * (0.15f + length), 0.07f, 0.0f, 5, i % 3 == 0 ? bright : crystal);
            }
        }

        /// <summary>A shimmering ring with a dark centre: the bent light round an unseen mass.</summary>
        private static void BuildLens(MeshBuilder mb)
        {
            Color glow = Hex("#dfe8ff", 1f), outer = Hex("#8fa8ff", 0.8f);
            TubeArc(mb, 0.42f, 0f, 0f, Mathf.PI * 2f, 24, 0.035f, 5, glow);
            TubeArc(mb, 0.5f, 0f, 0.2f, Mathf.PI * 1.1f, 10, 0.018f, 4, outer);
            TubeArc(mb, 0.5f, 0f, Mathf.PI * 1.3f, Mathf.PI * 2.1f, 8, 0.018f, 4, outer);
            AddSphere(mb, Vector3.zero, 0.22f, 1, Hex("#05060c"));
        }

        /// <summary>A small dish on a frame with three glowing signal rings ahead of it.</summary>
        private static void BuildSignalSource(MeshBuilder mb)
        {
            Color ring = Hex("#6dff9a", 1f);
            mb.Box(new Vector3(0, -0.15f, 0), new Vector3(0.22f, 0.12f, 0.22f), HullDark);
            Beam(mb, new Vector3(0, -0.1f, 0), new Vector3(0, 0.1f, 0), 0.03f, Steel);
            mb.Frustum(new Vector3(0, 0.08f, 0), new Vector3(0, 0.12f, 0.16f), 0.03f, 0.22f, 8, Hull);
            for (int k = 0; k < 3; k++)
            {
                float r = 0.12f + k * 0.08f, z = 0.28f + k * 0.12f;
                const int sections = 12;
                for (int i = 0; i < sections; i++)
                {
                    float a0 = Mathf.PI * 2f * i / sections, a1 = Mathf.PI * 2f * (i + 1) / sections;
                    mb.Frustum(new Vector3(Mathf.Cos(a0) * r, 0.12f + Mathf.Sin(a0) * r, z), new Vector3(Mathf.Cos(a1) * r, 0.12f + Mathf.Sin(a1) * r, z), 0.012f, 0.012f, 4, Glow(ring, 1f - k * 0.25f));
                }
            }
        }
    }
}
