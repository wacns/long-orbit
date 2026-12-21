using System.Collections.Generic;
using LongOrbit.Core;
using UnityEngine;

namespace LongOrbit.Client
{
    /// <summary>
    /// Builds meshes from code. The original primitives (Tri, Quad, Box, Frustum, Dome) give every
    /// face its own vertices, so lighting is faceted; BevelBox, SmoothFrustum and the swept shapes
    /// share vertices for smooth or chamfered shading. Colour comes from vertex colours; for lit
    /// meshes the colour alpha is an emission mask, so it defaults to zero.
    ///
    /// UV0 is a float4 (the LongOrbitToon hull contract):
    /// x = material slot (an integer: 0 painted hull, 1 bare metal, 2 dark composite, 3 window band,
    ///     4 solar, 5 radiator, 6 steady light or nozzle, 7 nav blink, 8 strobe), from <see cref="Slot"/>;
    /// y = part hash in [0,1), one value per primitive call (the blink phase for slots 7 and 8);
    /// z = baked ambient occlusion in [0,1] (0 open, 1 fully occluded), written by ToMesh when
    ///     <see cref="BakeOcclusion"/> is on; w = the motion code from <see cref="Motion"/> (v0.31.0):
    ///     0 still, 1 turns about the object's Y axis (a drill's top drive), 2 breathes along its
    ///     normal (a vent). The Toon vertex stage animates codes 1 and 2 (LongOrbitToon.hlsl).
    /// UvQuad and Annulus keep their 0..1 UVs in xy with z = w = 0. A builder made with the
    /// default constructor writes slot 0, hash 0 and occlusion 0 everywhere, which is harmless.
    /// </summary>
    public sealed class MeshBuilder
    {
        private readonly List<Vector3> _v = new List<Vector3>();
        private readonly List<Vector3> _n = new List<Vector3>();
        private readonly List<Color> _c = new List<Color>();
        private readonly List<Vector4> _uv = new List<Vector4>();
        private readonly List<int> _t = new List<int>();
        private readonly List<int> _vPart = new List<int>();          // part index of each vertex, for the AO self-skip
        private readonly List<Occluder> _occ = new List<Occluder>();

        private readonly int _seed;
        private int _partIndex, _depth;
        private float _hash, _nextHash = -1f;

        public MeshBuilder() : this(0) { }

        /// <summary>A builder whose part hashes come from <paramref name="seed"/> (0 = every hash is 0).</summary>
        public MeshBuilder(int seed) { _seed = seed; }

        /// <summary>Material slot written into UV0.x by the primitives that follow.</summary>
        public int Slot { get; set; }

        /// <summary>
        /// Motion code written into UV0.w by the primitives that follow (v0.31.0): 0 still, 1 turns
        /// about the object's Y axis, 2 breathes along its normal. Only parts centred on the Y axis
        /// may take code 1. Animated by the Toon vertex stage at no cost to the material or batching.
        /// </summary>
        public int Motion { get; set; }

        /// <summary>
        /// When set, every vertex takes its slot and colour from this instead of <see cref="Slot"/>
        /// and the colour it was given: for meshes drawn in a palette of whole colours (the
        /// megaproject landmarks), so they take the hull look without each part naming a slot.
        /// </summary>
        public System.Func<Color, (Color col, int slot)> Look { get; set; }

        /// <summary>When true, ToMesh bakes hemisphere occlusion into UV0.z (needs recorded hull primitives or a ground plane).</summary>
        public bool BakeOcclusion { get; set; }

        /// <summary>Adds a ground plane at y = 0 to the occlusion bake (buildings, pads, rovers).</summary>
        public bool GroundPlane { get; set; }

        /// <summary>Longest occlusion ray, in mesh units.</summary>
        public float OcclusionRange { get; set; } = 0.25f;

        /// <summary>
        /// Far detail, for a model a few pixels tall (a colony in the system view): bevelled boxes
        /// become plain boxes, smooth parts, domes, discs and tori get about half the sides, struts
        /// and cones lose their end caps, and hull plates (greebles), plain boxes under
        /// <see cref="FarMinBox"/> (terminals, caps) and plain plates <see cref="FarThinPlate"/> thick
        /// or less (panel backing, wall plates) are left out; lights and windows always stay. Every
        /// primitive still opens and closes its part, so the part hashes (and with them the paint)
        /// stay those of the full model.
        /// </summary>
        public bool Far { get; set; }

        /// <summary>Far detail leaves out unlit plain boxes whose longest side is under this (mesh units).</summary>
        public const float FarMinBox = 0.045f;

        /// <summary>Far detail leaves out unlit plain boxes whose thinnest side is this or less (mesh units).</summary>
        public const float FarThinPlate = 0.0201f;

        /// <summary>
        /// When false, far detail keeps every part (no plates or small boxes left out) and only
        /// simplifies shapes: for ships, whose radiators and panels still read at system-view size.
        /// </summary>
        public bool FarDropsParts { get; set; } = true;

        /// <summary>Sides of a round part at the current detail: about half when <see cref="Far"/>, never under 6.</summary>
        public int Sides(int sides) { return Far ? Mathf.Max(6, sides / 2) : sides; }

        /// <summary>Number of triangles added so far.</summary>
        public int TriangleCount { get { return _t.Count / 3; } }

        // ------------------------------------------------------------------ parts and hashes

        /// <summary>
        /// Uses <paramref name="hash"/> (0..1) as the part hash of the next primitive instead of the
        /// seeded one: the blink phase of a nav light or strobe, or a chosen paint (slot 0 takes the
        /// second paint from 0.75 up). The part count still advances, so later hashes do not move.
        /// </summary>
        public void Phase(float hash) { _nextHash = Mathf.Clamp(hash - Mathf.Floor(hash), 0f, 0.9999f); }

        /// <summary>
        /// Starts a part: everything added until the matching EndPart shares one hash and one
        /// occlusion group. Parts nest; only the outermost one counts. Every primitive opens its own.
        /// </summary>
        public void BeginPart()
        {
            if (_depth++ > 0) return;
            _partIndex++;
            _hash = _nextHash >= 0f ? _nextHash : PartHash(_seed, _partIndex);
            _nextHash = -1f;
        }

        public void EndPart() { if (_depth > 0) _depth--; }

        private static float PartHash(int seed, int index)
        {
            if (seed == 0) return 0f;
            unchecked
            {
                uint h = (uint)seed * 0x9E3779B1u ^ (uint)index * 0x85EBCA77u;
                h ^= h >> 15; h *= 0x2C1B3C6Du;
                h ^= h >> 12; h *= 0x297A2D39u;
                h ^= h >> 15;
                return (h & 0xFFFFFF) / (float)0x1000000;
            }
        }

        private int Vert(Vector3 p, Vector3 normal, Color col)
        {
            int i = _v.Count;
            int slot = Slot;
            if (Look != null)
            {
                var look = Look(col);
                col = look.col;
                slot = look.slot;
            }
            _v.Add(p); _n.Add(normal); _c.Add(col);
            _uv.Add(new Vector4(slot, _hash, 0f, Motion));
            _vPart.Add(_partIndex);
            return i;
        }

        /// <summary>Indexed triangle wound so that its face points along <paramref name="outward"/>.</summary>
        private void TriIdx(int a, int b, int c, Vector3 outward)
        {
            Vector3 normal = Vector3.Cross(_v[b] - _v[a], _v[c] - _v[a]);
            if (Vector3.Dot(normal, outward) < 0f) { int tmp = b; b = c; c = tmp; }
            _t.Add(a); _t.Add(b); _t.Add(c);
        }

        // ------------------------------------------------------------------ flat primitives

        /// <summary>Adds a triangle wound so that its normal points along <paramref name="outward"/>.</summary>
        public void Tri(Vector3 a, Vector3 b, Vector3 c, Color col, Vector3 outward)
        {
            BeginPart();
            Vector3 normal = Vector3.Cross(b - a, c - a);
            if (Vector3.Dot(normal, outward) < 0f)
            {
                Vector3 tmp = b; b = c; c = tmp;
                normal = -normal;
            }
            normal.Normalize();
            int i = Vert(a, normal, col);
            Vert(b, normal, col);
            Vert(c, normal, col);
            _t.Add(i); _t.Add(i + 1); _t.Add(i + 2);
            EndPart();
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col, Vector3 outward)
        {
            BeginPart();
            Tri(a, b, c, col, outward);
            Tri(a, c, d, col, outward);
            EndPart();
        }

        /// <summary>A quad with 0..1 UVs, visible from both sides when the material does not cull.</summary>
        public void UvQuad(Vector3 center, Vector3 right, Vector3 up, Color col)
        {
            int i = _v.Count;
            Vector3 normal = Vector3.Cross(up, right).normalized;
            _v.Add(center - right - up); _v.Add(center - right + up); _v.Add(center + right + up); _v.Add(center + right - up);
            _uv.Add(new Vector4(0, 0, 0, 0)); _uv.Add(new Vector4(0, 1, 0, 0)); _uv.Add(new Vector4(1, 1, 0, 0)); _uv.Add(new Vector4(1, 0, 0, 0));
            for (int k = 0; k < 4; k++) { _n.Add(normal); _c.Add(col); _vPart.Add(0); }
            _t.Add(i); _t.Add(i + 1); _t.Add(i + 2);
            _t.Add(i); _t.Add(i + 2); _t.Add(i + 3);
        }

        public void Box(Vector3 center, Vector3 size, Quaternion rot, Color col)
        {
            BeginPart();
            // Slots 3 (windows) and 6-8 (lights) glow, so they always stay.
            if (Far && FarDropsParts && Slot < 6 && Slot != 3 && (Mathf.Max(size.x, Mathf.Max(size.y, size.z)) < FarMinBox || Mathf.Min(size.x, Mathf.Min(size.y, size.z)) <= FarThinPlate))
            {
                EndPart();
                return;
            }
            Vector3 h = size * 0.5f;
            AddBoxOccluder(center, h, rot);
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
            EndPart();
        }

        public void Box(Vector3 center, Vector3 size, Color col) { Box(center, size, Quaternion.identity, col); }

        /// <summary>A cylinder, cone or tapered tower between two points.</summary>
        public void Frustum(Vector3 from, Vector3 to, float r0, float r1, int sides, Color col)
        {
            BeginPart();
            AddConeOccluder(from, to, r0, r1);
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
                if (Far) continue;   // no end caps at far detail (struts and cones a pixel wide)
                if (r0 > 0.0001f) Tri(from, b0, b1, col, -axis);
                if (r1 > 0.0001f) Tri(to, t0, t1, col, axis);
            }
            EndPart();
        }

        public void Dome(Vector3 center, float radius, int sides, int rings, Color col)
        {
            BeginPart();
            AddConeOccluder(center, center + Vector3.up * radius, radius, 0f);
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
            EndPart();
        }

        private static Vector3 Sph(float azimuth, float elevation)
        {
            return new Vector3(Mathf.Cos(azimuth) * Mathf.Cos(elevation), Mathf.Sin(elevation), Mathf.Sin(azimuth) * Mathf.Cos(elevation));
        }

        /// <summary>
        /// Part of an annulus in the XZ plane from angle <paramref name="a0"/> to <paramref name="a1"/>
        /// (radians), wound like <see cref="Annulus"/> (v0.30.0: the dashes of the Overdrive ring).
        /// </summary>
        public void Arc(float inner, float outer, float a0, float a1, int segments, Color innerCol, Color outerCol)
        {
            for (int i = 0; i < segments; i++)
            {
                float b0 = Mathf.Lerp(a0, a1, (float)i / segments), b1 = Mathf.Lerp(a0, a1, (float)(i + 1) / segments);
                Vector3 d0 = new Vector3(Mathf.Cos(b0), 0, Mathf.Sin(b0)), d1 = new Vector3(Mathf.Cos(b1), 0, Mathf.Sin(b1));
                int k = _v.Count;
                _v.Add(d0 * inner); _v.Add(d1 * inner); _v.Add(d1 * outer); _v.Add(d0 * outer);
                _c.Add(innerCol); _c.Add(innerCol); _c.Add(outerCol); _c.Add(outerCol);
                for (int j = 0; j < 4; j++) { _n.Add(Vector3.up); _uv.Add(Vector4.zero); _vPart.Add(0); }
                _t.Add(k); _t.Add(k + 2); _t.Add(k + 1);
                _t.Add(k); _t.Add(k + 3); _t.Add(k + 2);
            }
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
                for (int j = 0; j < 4; j++) { _n.Add(Vector3.up); _uv.Add(Vector4.zero); _vPart.Add(0); }
                _t.Add(k); _t.Add(k + 2); _t.Add(k + 1);
                _t.Add(k); _t.Add(k + 3); _t.Add(k + 2);
            }
        }

        // ------------------------------------------------------------------ hull primitives

        /// <summary>
        /// A box with one 45-degree chamfer of width <paramref name="bevel"/> on every edge, in
        /// <paramref name="slot"/>. The chamfers and corners reuse the face vertices (face-weighted
        /// normals), so the faces stay flat and the edges shade as soft rounded highlights.
        /// 24 vertices, 44 triangles.
        /// </summary>
        public void BevelBox(Vector3 center, Vector3 size, Quaternion rot, Color col, int slot, float bevel)
        {
            int savedSlot = Slot;
            Slot = slot;
            BeginPart();
            Vector3 h = size * 0.5f;
            AddBoxOccluder(center, h, rot);
            // Far: a plain box (the six faces on the same vertices, 12 triangles).
            float b = Far ? 0f : Mathf.Clamp(bevel, 0f, 0.45f * Mathf.Min(h.x, Mathf.Min(h.y, h.z)));
            // vid[axis * 8 + corner]: the vertex of the face on that axis nearest to that box corner;
            // corner = (x>0 ? 4 : 0) + (y>0 ? 2 : 0) + (z>0 ? 1 : 0).
            var vid = new int[24];
            for (int axis = 0; axis < 3; axis++)
                for (int corner = 0; corner < 8; corner++)
                {
                    var s = new Vector3((corner & 4) != 0 ? 1f : -1f, (corner & 2) != 0 ? 1f : -1f, (corner & 1) != 0 ? 1f : -1f);
                    var p = new Vector3(s.x * (h.x - b), s.y * (h.y - b), s.z * (h.z - b));
                    var n = Vector3.zero;
                    p[axis] = s[axis] * h[axis];
                    n[axis] = s[axis];
                    vid[axis * 8 + corner] = Vert(center + rot * p, rot * n, col);
                }
            // Faces.
            for (int axis = 0; axis < 3; axis++)
                for (int sign = 0; sign < 2; sign++)
                {
                    int u = (axis + 1) % 3, w = (axis + 2) % 3;
                    var c = new int[4];
                    for (int k = 0; k < 4; k++)
                    {
                        int su = k == 1 || k == 2 ? 1 : 0, sw = k >= 2 ? 1 : 0;
                        c[k] = vid[axis * 8 + CornerIndex(axis, sign, u, su, w, sw)];
                    }
                    var n = Vector3.zero;
                    n[axis] = sign == 1 ? 1f : -1f;
                    Vector3 outward = rot * n;
                    TriIdx(c[0], c[1], c[2], outward);
                    TriIdx(c[0], c[2], c[3], outward);
                }
            // Edge chamfers: between the faces on axes a and b, along the third axis.
            for (int a = 0; a < 3 && !Far; a++)
                for (int bb = a + 1; bb < 3; bb++)
                {
                    int along = 3 - a - bb;
                    for (int sa = 0; sa < 2; sa++)
                        for (int sb = 0; sb < 2; sb++)
                        {
                            int lo = CornerIndex(a, sa, bb, sb, along, 0), hi = CornerIndex(a, sa, bb, sb, along, 1);
                            var n = Vector3.zero;
                            n[a] = sa == 1 ? 1f : -1f;
                            n[bb] = sb == 1 ? 1f : -1f;
                            Vector3 outward = rot * n;
                            int p0 = vid[a * 8 + lo], p1 = vid[a * 8 + hi], p2 = vid[bb * 8 + hi], p3 = vid[bb * 8 + lo];
                            TriIdx(p0, p1, p2, outward);
                            TriIdx(p0, p2, p3, outward);
                        }
                }
            // Corner triangles.
            for (int corner = 0; corner < 8 && !Far; corner++)
            {
                var s = new Vector3((corner & 4) != 0 ? 1f : -1f, (corner & 2) != 0 ? 1f : -1f, (corner & 1) != 0 ? 1f : -1f);
                TriIdx(vid[corner], vid[8 + corner], vid[16 + corner], rot * s);
            }
            EndPart();
            Slot = savedSlot;
        }

        public void BevelBox(Vector3 center, Vector3 size, Color col, int slot, float bevel)
        {
            BevelBox(center, size, Quaternion.identity, col, slot, bevel);
        }

        /// <summary>Corner index from per-axis signs (0 = negative, 1 = positive) given for three distinct axes.</summary>
        private static int CornerIndex(int a0, int s0, int a1, int s1, int a2, int s2)
        {
            int x = 0, y = 0, z = 0;
            Set(a0, s0, ref x, ref y, ref z);
            Set(a1, s1, ref x, ref y, ref z);
            Set(a2, s2, ref x, ref y, ref z);
            return x * 4 + y * 2 + z;
        }

        private static void Set(int axis, int sign, ref int x, ref int y, ref int z)
        {
            if (axis == 0) x = sign; else if (axis == 1) y = sign; else z = sign;
        }

        /// <summary>
        /// A round cylinder, cone or tapered tower with smooth sides and hard caps, in
        /// <paramref name="slot"/>. Sides: 2 triangles per side (1 for a cone); each cap: 1 per side.
        /// A <paramref name="footBand"/> above 0 adds a ring of vertices that far from
        /// <paramref name="from"/> (2 more triangles per side), so the baked contact shadow of a tall
        /// part standing on something stays in a band at its foot instead of fading up its whole height.
        /// </summary>
        public void SmoothFrustum(Vector3 from, Vector3 to, float r0, float r1, int sides, Color col, int slot, bool capFrom = true, bool capTo = true, float footBand = 0f)
        {
            int savedSlot = Slot;
            Slot = slot;
            BeginPart();
            AddConeOccluder(from, to, r0, r1);
            sides = Sides(sides);
            if (Far) footBand = 0f;
            Vector3 delta = to - from;
            float length = delta.magnitude;
            Vector3 axis = delta / Mathf.Max(length, 1e-6f);
            Vector3 side = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 fwd = Vector3.Cross(axis, side);
            bool cone = r1 <= 0.0001f, cone0 = r0 <= 0.0001f;
            bool band = footBand > 0f && footBand < length * 0.8f && !cone0;
            int rings = band ? 3 : 2;
            float tBand = band ? footBand / length : 0f;
            int baseIdx = _v.Count;
            for (int i = 0; i < sides; i++)
            {
                float a = Mathf.PI * 2f * i / sides;
                Vector3 d = side * Mathf.Cos(a) + fwd * Mathf.Sin(a);
                Vector3 n = (d * length + axis * (r0 - r1)).normalized;
                Vert(from + d * r0, n, col);
                if (band) Vert(from + delta * tBand + d * Mathf.Lerp(r0, r1, tBand), n, col);
                Vert(to + d * r1, n, col);
            }
            for (int i = 0; i < sides; i++)
            {
                int j = (i + 1) % sides;
                float am = Mathf.PI * 2f * (i + 0.5f) / sides;
                Vector3 outward = side * Mathf.Cos(am) + fwd * Mathf.Sin(am);
                for (int row = 0; row < rings - 1; row++)
                {
                    int b0 = baseIdx + i * rings + row, t0 = b0 + 1, b1 = baseIdx + j * rings + row, t1 = b1 + 1;
                    bool pointedTop = cone && row == rings - 2, pointedBase = cone0 && row == 0;
                    // At a pointed end the ring collapses to one point (one vertex per side, for the
                    // normals), so one of the two triangles is degenerate and is skipped.
                    if (!pointedBase) TriIdx(b0, b1, t1, outward);
                    if (!pointedTop) TriIdx(b0, t1, t0, outward);
                }
            }
            if (capFrom && !cone0) Cap(from, -axis, side, fwd, r0, sides, col);
            if (capTo && !cone) Cap(to, axis, side, fwd, r1, sides, col);
            EndPart();
            Slot = savedSlot;
        }

        private void Cap(Vector3 center, Vector3 normal, Vector3 side, Vector3 fwd, float r, int sides, Color col)
        {
            int c = Vert(center, normal, col);
            int first = _v.Count;
            for (int i = 0; i < sides; i++)
            {
                float a = Mathf.PI * 2f * i / sides;
                Vert(center + (side * Mathf.Cos(a) + fwd * Mathf.Sin(a)) * r, normal, col);
            }
            for (int i = 0; i < sides; i++) TriIdx(c, first + i, first + (i + 1) % sides, normal);
        }

        /// <summary>A flat round disc facing <paramref name="normal"/> (an engine nozzle exit, a deck), in <paramref name="slot"/>.</summary>
        public void Disc(Vector3 center, Vector3 normal, float radius, int sides, Color col, int slot)
        {
            int savedSlot = Slot;
            Slot = slot;
            BeginPart();
            Vector3 n = normal.normalized;
            Vector3 side = Vector3.Cross(n, Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Cap(center, n, side, Vector3.Cross(n, side), radius, Sides(sides), col);
            EndPart();
            Slot = savedSlot;
        }

        /// <summary>A flat ring between two radii facing <paramref name="normal"/>, in <paramref name="slot"/> (2 triangles per side).</summary>
        public void FlatRing(Vector3 center, Vector3 normal, float inner, float outer, int sides, Color col, int slot, float angleOffset = 0f)
        {
            int savedSlot = Slot;
            Slot = slot;
            BeginPart();
            Vector3 n = normal.normalized;
            Vector3 side = Vector3.Cross(n, Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 fwd = Vector3.Cross(n, side);
            sides = Sides(sides);
            int first = _v.Count;
            for (int i = 0; i < sides; i++)
            {
                float a = Mathf.PI * 2f * i / sides + angleOffset;
                Vector3 d = side * Mathf.Cos(a) + fwd * Mathf.Sin(a);
                Vert(center + d * inner, n, col);
                Vert(center + d * outer, n, col);
            }
            for (int i = 0; i < sides; i++)
            {
                int j = (i + 1) % sides;
                TriIdx(first + i * 2, first + j * 2, first + j * 2 + 1, n);
                TriIdx(first + i * 2, first + j * 2 + 1, first + i * 2 + 1, n);
            }
            EndPart();
            Slot = savedSlot;
        }

        /// <summary>
        /// A smooth half-sphere on <paramref name="center"/> opening downwards (tank caps, domes), in
        /// <paramref name="slot"/>. sides * (2 * rings - 1) triangles.
        /// </summary>
        public void SmoothDome(Vector3 center, float radius, int sides, int rings, Color col, int slot)
        {
            int savedSlot = Slot;
            Slot = slot;
            BeginPart();
            AddConeOccluder(center, center + Vector3.up * radius * 0.9f, radius, radius * 0.45f);
            sides = Sides(sides);
            if (Far) rings = Mathf.Max(2, rings - 1);
            int first = _v.Count;
            for (int r = 0; r < rings; r++)
            {
                float e = Mathf.PI * 0.5f * r / rings;
                for (int i = 0; i < sides; i++)
                {
                    Vector3 d = Sph(Mathf.PI * 2f * i / sides, e);
                    Vert(center + d * radius, d, col);
                }
            }
            int top = Vert(center + Vector3.up * radius, Vector3.up, col);
            for (int r = 0; r < rings; r++)
                for (int i = 0; i < sides; i++)
                {
                    int j = (i + 1) % sides;
                    int a = first + r * sides + i, b = first + r * sides + j;
                    Vector3 outward = Sph(Mathf.PI * 2f * (i + 0.5f) / sides, Mathf.PI * 0.5f * (r + 0.5f) / rings);
                    if (r == rings - 1) TriIdx(a, b, top, outward);
                    else
                    {
                        int c = a + sides, d = b + sides;
                        TriIdx(a, b, d, outward);
                        TriIdx(a, d, c, outward);
                    }
                }
            EndPart();
            Slot = savedSlot;
        }

        /// <summary>
        /// A smooth torus swept round the Y axis at height <paramref name="y"/>: <paramref name="segments"/>
        /// round the ring, <paramref name="tubeSides"/> round the tube. Each strip round the tube gets its
        /// own slot and colour from <paramref name="strip"/> (index 0 faces outwards, then upwards), so a
        /// window band can run along the outer face. One part (one hash), segments * tubeSides * 2 triangles.
        /// </summary>
        public void Torus(float y, float radius, float tube, int segments, int tubeSides, System.Func<int, (Color col, int slot)> strip)
        {
            int savedSlot = Slot;
            BeginPart();
            if (Far) segments = Mathf.Max(8, segments / 2);
            // The tube as straight sections, for the occlusion of the parts inside and round it.
            int sections = Mathf.Max(6, segments / 2);
            for (int i = 0; i < sections; i++)
            {
                float a0 = Mathf.PI * 2f * i / sections, a1 = Mathf.PI * 2f * (i + 1) / sections;
                AddConeOccluder(new Vector3(Mathf.Cos(a0) * radius, y, Mathf.Sin(a0) * radius), new Vector3(Mathf.Cos(a1) * radius, y, Mathf.Sin(a1) * radius), tube, tube);
            }
            for (int s = 0; s < tubeSides; s++)
            {
                var look = strip(s);
                Slot = look.slot;
                float p0 = Mathf.PI * 2f * (s - 0.5f) / tubeSides, p1 = Mathf.PI * 2f * (s + 0.5f) / tubeSides;
                int first = _v.Count;
                for (int i = 0; i < segments; i++)
                {
                    float a = Mathf.PI * 2f * i / segments;
                    var radial = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    Vector3 n0 = radial * Mathf.Cos(p0) + Vector3.up * Mathf.Sin(p0);
                    Vector3 n1 = radial * Mathf.Cos(p1) + Vector3.up * Mathf.Sin(p1);
                    Vector3 ring = radial * radius + Vector3.up * y;
                    Vert(ring + n0 * tube, n0, look.col);
                    Vert(ring + n1 * tube, n1, look.col);
                }
                float pm = (p0 + p1) * 0.5f;
                for (int i = 0; i < segments; i++)
                {
                    int j = (i + 1) % segments;
                    float am = Mathf.PI * 2f * (i + 0.5f) / segments;
                    Vector3 outward = new Vector3(Mathf.Cos(am), 0f, Mathf.Sin(am)) * Mathf.Cos(pm) + Vector3.up * Mathf.Sin(pm);
                    int a0 = first + i * 2, a1 = a0 + 1, b0 = first + j * 2, b1 = b0 + 1;
                    TriIdx(a0, b0, b1, outward);
                    TriIdx(a0, b1, a1, outward);
                }
            }
            EndPart();
            Slot = savedSlot;
        }

        // ------------------------------------------------------------------ baked occlusion

        /// <summary>A recorded hull primitive: an oriented box or a capped cone, for the occlusion rays.</summary>
        private sealed class Occluder
        {
            public bool IsBox;
            public int Part;
            public Vector3 Center;          // box centre, or the cone's base centre
            public Vector3 AxisX, AxisY, AxisZ;   // box axes, or the cone's (side, forward, axis)
            public Vector3 Half;            // box half extents
            public float Length, R0, R1;    // cone
            public Vector3 SphereCenter;
            public float SphereRadius;
        }

        private void AddBoxOccluder(Vector3 center, Vector3 half, Quaternion rot)
        {
            _occ.Add(new Occluder
            {
                IsBox = true, Part = _partIndex, Center = center, Half = new Vector3(Mathf.Abs(half.x), Mathf.Abs(half.y), Mathf.Abs(half.z)),
                AxisX = rot * Vector3.right, AxisY = rot * Vector3.up, AxisZ = rot * Vector3.forward,
                SphereCenter = center, SphereRadius = half.magnitude,
            });
        }

        private void AddConeOccluder(Vector3 from, Vector3 to, float r0, float r1)
        {
            Vector3 delta = to - from;
            float length = delta.magnitude;
            if (length < 1e-5f) return;
            Vector3 axis = delta / length;
            Vector3 side = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            float r = Mathf.Max(r0, r1);
            _occ.Add(new Occluder
            {
                IsBox = false, Part = _partIndex, Center = from, AxisX = side, AxisY = Vector3.Cross(axis, side), AxisZ = axis,
                Length = length, R0 = Mathf.Max(0f, r0), R1 = Mathf.Max(0f, r1),
                SphereCenter = (from + to) * 0.5f, SphereRadius = Mathf.Sqrt(length * length * 0.25f + r * r),
            });
        }

        // Twelve fixed, cosine-weighted directions over the hemisphere round +Z (a golden-angle spiral),
        // so every vertex gets the same, deterministic sampling.
        private static readonly Vector3[] AoDirections = BuildAoDirections();

        private static Vector3[] BuildAoDirections()
        {
            var dirs = new Vector3[12];
            for (int i = 0; i < dirs.Length; i++)
            {
                float u = (i + 0.5f) / dirs.Length;
                float r = Mathf.Sqrt(u), phi = i * 2.3999632f;
                dirs[i] = new Vector3(r * Mathf.Cos(phi), r * Mathf.Sin(phi), Mathf.Sqrt(1f - u));
            }
            return dirs;
        }

        /// <summary>
        /// Writes hemisphere occlusion into UV0.z: 12 rays per distinct (position, normal) against the
        /// recorded boxes and cones of the other parts, plus the ground plane when asked. A hit at
        /// distance t counts (1 - t / range)^2, so contact creases are darkest and far hits fade out.
        /// Bounding-sphere early-outs at three levels: per part (the occluders that can reach any of
        /// its vertices), per vertex (in reach, in front of the surface, not containing the origin, so
        /// a buried beam end does not smear black along its length) and per ray.
        /// Cost (mesh build included), measured by running this file under desktop .NET with an
        /// optimising JIT (best of 5 runs): 10-20 ms for a tier 3 station (6,300 vertices, 4,200
        /// distinct), 2-6 ms for a tier 3 building, about 1 ms for a ship, under 1 ms for a pad. Unity's Mono JIT
        /// may take up to about twice that; IL2CPP about the same. Paid once per cached mesh.
        /// </summary>
        private void BakeAo()
        {
            float range = Mathf.Max(0.01f, OcclusionRange);
            const float bias = 0.002f;
            var done = new Dictionary<(int, int, int, int, int, int), float>();
            var near = new List<Occluder>(32);
            var partOcc = new List<Occluder>(64);
            int start = 0;
            while (start < _v.Count)
            {
                // Vertices of one part are contiguous.
                int part = _vPart[start], end = start + 1;
                while (end < _v.Count && _vPart[end] == part) end++;
                if (part != 0)   // part 0: UvQuad and Annulus, left as they are
                {
                    Vector3 lo = _v[start], hi = _v[start];
                    for (int i = start + 1; i < end; i++) { lo = Vector3.Min(lo, _v[i]); hi = Vector3.Max(hi, _v[i]); }
                    Vector3 centre = (lo + hi) * 0.5f;
                    float radius = (hi - lo).magnitude * 0.5f + bias;
                    partOcc.Clear();
                    for (int k = 0; k < _occ.Count; k++)
                    {
                        Occluder o = _occ[k];
                        float reach = range + radius + o.SphereRadius;
                        if (o.Part != part && (o.SphereCenter - centre).sqrMagnitude <= reach * reach) partOcc.Add(o);
                    }
                    for (int i = start; i < end; i++)
                    {
                        Vector3 p = _v[i], n = _n[i];
                        var key = (Mathf.RoundToInt(p.x * 4096f), Mathf.RoundToInt(p.y * 4096f), Mathf.RoundToInt(p.z * 4096f),
                                   Mathf.RoundToInt(n.x * 256f), Mathf.RoundToInt(n.y * 256f), Mathf.RoundToInt(n.z * 256f));
                        float occlusion;
                        if (!done.TryGetValue(key, out occlusion))
                        {
                            occlusion = Occlusion(p + n * bias, n, partOcc, range, near);
                            done[key] = occlusion;
                        }
                        Vector4 uv = _uv[i];
                        uv.z = occlusion;
                        _uv[i] = uv;
                    }
                }
                start = end;
            }
        }

        // Per-vertex scratch for the occluders in reach: the occluder, its bounding-sphere centre
        // relative to the ray origin, and the sphere radius squared.
        private Vector3[] _nearCenter = new Vector3[32];
        private float[] _nearRadius = new float[32];

        private float Occlusion(Vector3 origin, Vector3 n, List<Occluder> candidates, float range, List<Occluder> near)
        {
            near.Clear();
            for (int k = 0; k < candidates.Count; k++)
            {
                Occluder o = candidates[k];
                Vector3 oc = o.SphereCenter - origin;
                float reach = range + o.SphereRadius;
                if (oc.sqrMagnitude > reach * reach) continue;
                if (Vector3.Dot(oc, n) < -o.SphereRadius) continue;   // wholly behind the surface
                if (Contains(o, origin)) continue;
                if (near.Count == _nearCenter.Length)
                {
                    System.Array.Resize(ref _nearCenter, near.Count * 2);
                    System.Array.Resize(ref _nearRadius, near.Count * 2);
                }
                _nearCenter[near.Count] = oc;
                _nearRadius[near.Count] = o.SphereRadius;
                near.Add(o);
            }
            bool ground = GroundPlane && origin.y >= 0f;
            if (near.Count == 0 && !ground) return 0f;

            Vector3 t = Vector3.Cross(n, Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 b = Vector3.Cross(n, t);
            float sum = 0f;
            for (int r = 0; r < AoDirections.Length; r++)
            {
                Vector3 l = AoDirections[r];
                Vector3 d = t * l.x + b * l.y + n * l.z;
                float best = range;
                if (ground && d.y < -1e-4f) best = Mathf.Min(best, origin.y / -d.y);
                for (int k = 0; k < near.Count; k++)
                {
                    // Bounding-sphere early-out: skip unless the ray passes through the sphere
                    // somewhere in front of the origin and nearer than the best hit so far.
                    Vector3 oc = _nearCenter[k];
                    float rad = _nearRadius[k];
                    float tc = Vector3.Dot(oc, d);
                    if (tc < -rad || tc - rad > best) continue;
                    if (oc.sqrMagnitude - tc * tc > rad * rad) continue;
                    float hit = near[k].IsBox ? RayBox(near[k], origin, d, best) : RayCone(near[k], origin, d, best);
                    if (hit < best) best = hit;
                }
                if (best < range)
                {
                    // Soft falloff: a hit at half the range counts a quarter, a contact counts fully.
                    float f = 1f - best / range;
                    sum += f * f;
                }
            }
            return Mathf.Clamp01(sum / AoDirections.Length);
        }

        private static bool Contains(Occluder o, Vector3 p)
        {
            Vector3 q = p - o.Center;
            const float eps = 1e-4f;
            if (o.IsBox)
                return Mathf.Abs(Vector3.Dot(q, o.AxisX)) < o.Half.x - eps && Mathf.Abs(Vector3.Dot(q, o.AxisY)) < o.Half.y - eps
                    && Mathf.Abs(Vector3.Dot(q, o.AxisZ)) < o.Half.z - eps;
            float z = Vector3.Dot(q, o.AxisZ);
            if (z <= eps || z >= o.Length - eps) return false;
            float x = Vector3.Dot(q, o.AxisX), y = Vector3.Dot(q, o.AxisY);
            float rz = o.R0 + (o.R1 - o.R0) * z / o.Length - eps;
            return rz > 0f && x * x + y * y < rz * rz;
        }

        /// <summary>Distance to the first hit of a ray with an oriented box, or <paramref name="tMax"/>.</summary>
        private static float RayBox(Occluder o, Vector3 origin, Vector3 dir, float tMax)
        {
            Vector3 q = origin - o.Center;
            float tMin = 0f, tFar = tMax;
            for (int a = 0; a < 3; a++)
            {
                Vector3 axis = a == 0 ? o.AxisX : a == 1 ? o.AxisY : o.AxisZ;
                float h = a == 0 ? o.Half.x : a == 1 ? o.Half.y : o.Half.z;
                float p = Vector3.Dot(q, axis), d = Vector3.Dot(dir, axis);
                if (Mathf.Abs(d) < 1e-6f)
                {
                    if (p < -h || p > h) return tMax;
                    continue;
                }
                float inv = 1f / d;
                float t0 = (-h - p) * inv, t1 = (h - p) * inv;
                if (t0 > t1) { float tmp = t0; t0 = t1; t1 = tmp; }
                if (t0 > tMin) tMin = t0;
                if (t1 < tFar) tFar = t1;
                if (tMin > tFar) return tMax;
            }
            return tMin < tMax ? tMin : tMax;
        }

        /// <summary>Distance to the first hit of a ray with a capped cone frustum, or <paramref name="tMax"/>.</summary>
        private static float RayCone(Occluder o, Vector3 origin, Vector3 dir, float tMax)
        {
            Vector3 q = origin - o.Center;
            float ox = Vector3.Dot(q, o.AxisX), oy = Vector3.Dot(q, o.AxisY), oz = Vector3.Dot(q, o.AxisZ);
            float dx = Vector3.Dot(dir, o.AxisX), dy = Vector3.Dot(dir, o.AxisY), dz = Vector3.Dot(dir, o.AxisZ);
            float L = o.Length, k = (o.R1 - o.R0) / L;
            float best = tMax;
            // Side: x^2 + y^2 = (r0 + k z)^2 with 0 <= z <= L.
            float rz0 = o.R0 + k * oz;
            float A = dx * dx + dy * dy - k * k * dz * dz;
            float B = 2f * (ox * dx + oy * dy - k * rz0 * dz);
            float C = ox * ox + oy * oy - rz0 * rz0;
            if (Mathf.Abs(A) > 1e-7f)
            {
                float disc = B * B - 4f * A * C;
                if (disc >= 0f)
                {
                    float s = Mathf.Sqrt(disc), inv = 0.5f / A;
                    float t0 = (-B - s) * inv, t1 = (-B + s) * inv;
                    best = SideHit(t0, oz, dz, L, o.R0, k, best);
                    best = SideHit(t1, oz, dz, L, o.R0, k, best);
                }
            }
            else if (Mathf.Abs(B) > 1e-7f) best = SideHit(-C / B, oz, dz, L, o.R0, k, best);
            // Caps.
            if (Mathf.Abs(dz) > 1e-6f)
            {
                float tc = -oz / dz;
                if (tc > 0f && tc < best)
                {
                    float x = ox + dx * tc, y = oy + dy * tc;
                    if (x * x + y * y <= o.R0 * o.R0) best = tc;
                }
                tc = (L - oz) / dz;
                if (tc > 0f && tc < best)
                {
                    float x = ox + dx * tc, y = oy + dy * tc;
                    if (x * x + y * y <= o.R1 * o.R1) best = tc;
                }
            }
            return best;
        }

        private static float SideHit(float t, float oz, float dz, float L, float r0, float k, float best)
        {
            if (t <= 0f || t >= best) return best;
            float z = oz + dz * t;
            if (z < 0f || z > L || r0 + k * z < 0f) return best;
            return t;
        }

        public Mesh ToMesh(string name)
        {
            if (BakeOcclusion && (_occ.Count > 0 || GroundPlane)) BakeAo();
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

        /// <summary>Like <see cref="Cached"/>, with a builder made by the caller (a seed, a look).</summary>
        private static Mesh CachedBuilt(string key, MeshBuilder builder, System.Func<MeshBuilder, MeshBuilder> build)
        {
            Mesh m;
            if (Cache.TryGetValue(key, out m)) return m;
            m = build(builder).ToMesh(key);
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
        /// A ring of <paramref name="dashes"/> dashes in the XZ plane, each three quarters of its
        /// step with a gap after it, so the ring is seen to turn (v0.30.0: the station's Overdrive
        /// ring). White, for an additive material to tint. 4 segments a dash.
        /// </summary>
        public static Mesh DashedRing(float inner, float outer, int dashes)
        {
            dashes = Mathf.Max(1, dashes);
            return Cached("dashedring:" + inner + ":" + outer + ":" + dashes, mb =>
            {
                float step = Mathf.PI * 2f / dashes;
                for (int d = 0; d < dashes; d++) mb.Arc(inner, outer, d * step, d * step + step * 0.75f, 4, Color.white, Color.white);
                return mb;
            });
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

        // Shared palette (megaprojects, anomalies, and the light colours of built things): white
        // hulls, amber for industry, cyan for science.
        private static readonly Color Hull = Hex("#e8ecf5");
        private static readonly Color HullDark = Hex("#8a93ad");
        private static readonly Color Steel = Hex("#56607c");
        private static readonly Color Amber = Hex("#f5a524");
        private static readonly Color AmberGlow = Hex("#ffb640", 1f);
        private static readonly Color CyanGlow = Hex("#5ff0e6", 1f);
        private static readonly Color PanelGlow = Hex("#4a86ff", 0.25f);
        // Hotter, paler accents for the top tier: beacons and light strips that read at a glance.
        private static readonly Color AmberBright = Hex("#ffd27a", 1f);
        private static readonly Color CyanBright = Hex("#a6fff6", 1f);

        /// <summary>Same colour with a different emission mask.</summary>
        private static Color Glow(Color c, float emission) { c.a = emission; return c; }

        /// <summary>Emission mask of the Harvester's wide intake discs and rim (see BuildHarvester): about 1.2 HDR on the site material.</summary>
        private const float IntakeGlow = 0.6f;

        /// <summary>A thin square strut between two points.</summary>
        private static void Beam(MeshBuilder mb, Vector3 a, Vector3 b, float radius, Color col)
        {
            mb.Frustum(a, b, radius, radius, 4, col);
        }

        // ------------------------------------------------------------------ hull look (art upgrade)
        //
        // Built things are made for the LongOrbitToon hull path: UV0.x carries a material slot, UV0.y a
        // per-part hash, UV0.z baked occlusion (see MeshBuilder). Vertex RGB is the part's colour
        // without occlusion; alpha stays the emission mask. Paint is not baked in: slot 0 parts take
        // _PaintA/_PaintB from a property block (hash < 0.75 / >= 0.75), so one cached mesh per type
        // and tier serves every colony and ship. Saturated colour is kept for lights only.
        //
        // TRIANGLE BUDGET. Primitive costs: Box 12, BevelBox 44, Frustum/SmoothFrustum 2 per side
        // (1 for a cone; 2 more with a foot band) plus 1 per side for each cap, Disc 1 per side,
        // Torus segments * tubeSides * 2, SmoothDome sides * (2 * rings - 1), a greeble plate 10,
        // a slab 44 + 10 per greeble (3-4 per side). Far detail (MeshBuilder.Far): BevelBox 12, round
        // parts at half the sides (6 at least), no strut caps; sites also drop greebles, unlit boxes
        // under 0.045 and plates 0.02 thick or less. Totals per mesh, summed from those costs over the
        // code below (and checked by building every mesh outside Unity). Limits: station 6000,
        // building 1500, ship 1200, the whole system view 60k.
        //
        // Full detail, and far detail after the slash: sites on every world but the focused one or
        // one the camera is close to, ships more than about 22 units from the camera.
        //
        // | Mesh                 | t1         | t2         | t3         | | Mesh                    | Triangles |
        // |----------------------|------------|------------|------------| |-------------------------|-----------|
        // | Station              | 1552       | 2928       | 3672       | | Ship Scout              | 444 / 192 |
        // | Facility Generator   |  388 / 104 |  712 / 188 |  920 / 316 | | Ship Hauler             | 600 / 268 |
        // | Facility Extractor   |  332 /  65 |  488 / 129 |  616 / 205 | | Ship Research           | 636 / 342 |
        // | Facility Refinery    |  488 / 130 |  716 / 236 | 1008 / 358 | | Pad (foundation)        |  182 / 91 |
        // | Facility Laboratory  |  302 / 117 |  482 / 189 |  672 / 272 | | Pad (locked: 4 stakes)  |  112 / 32 |
        // | Facility Depot       |  450 /  60 |  746 / 168 |  886 / 240 | | Rover                   | 268 / 156 |
        // | Facility Harvester   |  476 / 138 |  734 / 236 |  982 / 360 | | Orbital platform        | 668 / 350 |
        // | Construction site    |  448 / 116 |            |            | | Upgrade scaffold        | 216 / 168 |
        // | Dust apron           |  112 /  32 |            |            | | Station scaffold        |       484 |
        //
        // Tune 1 turned the lit strips and rings into light points (LightPoints): counted by hand from
        // the primitive costs above, a few dozen triangles more per mesh (the far detail keeps one
        // light per group). Before the v0.27.0 change a tier 3 building was 226-520, the station
        // 344-1208, a ship 96-392 and a pad 48. Scene (system view): 4 globes at 5,120 with shells, star and sky are about 31k.
        // A typical late home system (station t3, all six landmarks 6.2k, 4 haulers, 9 sites at a
        // tier 2-3 mix on pads, 2 colonies' rovers) is about 45k with the far detail (53k without).
        // The theoretical maximum (3 surface colonies of 6 tier 3 Refineries, the largest far surface
        // model, each on a pad with an apron; 4 platforms with tier 3 harvesters; 9 rovers; 10
        // research vessels; the station upgrading) is about 31k + 4k station + 6.2k + 18 x 481 +
        // 4 x 710 + 9 x 160 + 10 x 342 = 57.6k, plus 168 for each site being upgraded (about 80k at
        // full detail). The smoke run measures the system view (SmokeRunner.Hardware).
        //
        // v0.31.0 (counted by building every mesh outside Unity with the builder above):
        // | Mesh                 | t4         | t5         | t6         |
        // |----------------------|------------|------------|------------|
        // | Station              | 4688       | 5274       |            |
        // | Facility Generator   |  968 / 340 | 1016 / 364 | 1064 / 388 |
        // | Facility Extractor   |  664 / 229 |  712 / 253 |  760 / 277 |
        // | Facility Refinery    | 1056 / 382 | 1104 / 406 | 1152 / 430 |
        // | Facility Laboratory  |  800 / 336 |  928 / 400 | 1056 / 464 |
        // | Facility Depot       |  934 / 264 |  982 / 288 | 1030 / 312 |
        // | Facility Harvester   | 1030 / 384 | 1078 / 408 | 1126 / 432 |
        // Crate stacks (WorldView.Growth): 88-484 full, 24-132 far, by crate count (1-10).
        // Station tiers 4-5 only come with the eras, and the rank bands add at most 72 per far site
        // (192 for a Laboratory), so the system view keeps inside 60k (checked at era 4, smoke step 6).

        private const int SlotPaint = 0, SlotMetal = 1, SlotDark = 2, SlotWindow = 3, SlotSolar = 4,
            SlotRadiator = 5, SlotLight = 6, SlotNav = 7, SlotStrobe = 8;

        private static readonly Color PaintBase = Hex("#e8ecf5");                 // slot 0: the legacy hull white
        private static readonly Color Metal = new Color(0.45f, 0.45f, 0.46f, 0f);  // slot 1
        private static readonly Color Composite = new Color(0.12f, 0.12f, 0.13f, 0f);   // slot 2
        private static readonly Color WindowWarm = new Color(1f, 0.82f, 0.56f, 0.6f);   // slot 3

        // Window rows: the Toon shader's window grid starts at the object origin, with rows of
        // 1.4 x the material's window cell (WorldView.Hardware: 0.06 on sites, 0.05 on ships and
        // the station). A band on a wall covers whole rows, or sits inside one row's panes, so no
        // row is cut off and no lit sliver of the next row shows along an edge.
        private const float SiteWindowRow = 0.084f, ShipWindowRow = 0.07f;
        private static readonly Color Solar = Hex("#16285c");                        // slot 4, never emissive
        private static readonly Color Radiator = new Color(0.30f, 0.30f, 0.31f, 0f);    // slot 5
        // Painted markings go in slot 2 (a dielectric with the vertex colour as albedo): in slot 1
        // (bare metal, no diffuse) the hull path would turn the paint into a dark tinted reflection.
        private static readonly Color Hazard = Hex("#c8902c");                       // painted marking (slot 2)
        private static readonly Color MarkWhite = Hex("#d6dbe4");                    // painted marking (slot 2)
        private static readonly Color NavRed = new Color(1f, 0.18f, 0.14f, 1f);
        private static readonly Color NavGreen = new Color(0.2f, 1f, 0.4f, 1f);
        private static readonly Color StrobeWhite = new Color(1f, 1f, 1f, 1f);
        private static readonly Color Headlight = Hex("#fff1cf", 1f);

        /// <summary>Stable 32-bit seed of a string (FNV-1a), the same on every platform and run.</summary>
        private static int StableSeed(string s)
        {
            unchecked
            {
                uint h = 2166136261u;
                for (int i = 0; i < s.Length; i++) { h ^= s[i]; h *= 16777619u; }
                return h == 0 ? 1 : (int)h;
            }
        }

        /// <summary>Small deterministic generator (xorshift32) for seeded detail inside one mesh.</summary>
        private sealed class SeedRng
        {
            private uint _s;
            public SeedRng(int seed) { unchecked { _s = (uint)seed * 2654435761u ^ 0x9E3779B9u; } if (_s == 0) _s = 1; }
            public float Next()
            {
                _s ^= _s << 13; _s ^= _s >> 17; _s ^= _s << 5;
                return (_s & 0xFFFFFF) / (float)0x1000000;
            }
            public float Range(float lo, float hi) { return lo + (hi - lo) * Next(); }
            public int Range(int lo, int hiInclusive) { return lo + Mathf.Min(hiInclusive - lo, (int)(Next() * (hiInclusive - lo + 1))); }
        }

        /// <summary>
        /// Cached hull mesh: part hashes from <paramref name="seed"/> and occlusion baked once, with
        /// rays of <paramref name="range"/> and a ground plane at y = 0 when <paramref name="ground"/>.
        /// <paramref name="far"/> builds the far detail (<see cref="MeshBuilder.Far"/>) under the key plus ":far".
        /// </summary>
        private static Mesh CachedHull(string key, int seed, float range, bool ground, System.Func<MeshBuilder, MeshBuilder> build, bool far = false)
        {
            Mesh m;
            if (far) key += ":far";
            if (Cache.TryGetValue(key, out m)) return m;
            var mb = new MeshBuilder(seed) { BakeOcclusion = true, GroundPlane = ground, OcclusionRange = range, Far = far };
            m = build(mb).ToMesh(key);
            Cache[key] = m;
            return m;
        }

        private static void SBox(MeshBuilder mb, int slot, Vector3 center, Vector3 size, Quaternion rot, Color col)
        {
            int saved = mb.Slot;
            mb.Slot = slot;
            mb.Box(center, size, rot, col);
            mb.Slot = saved;
        }

        private static void SBox(MeshBuilder mb, int slot, Vector3 center, Vector3 size, Color col) { SBox(mb, slot, center, size, Quaternion.identity, col); }

        private static void SFrustum(MeshBuilder mb, int slot, Vector3 from, Vector3 to, float r0, float r1, int sides, Color col)
        {
            int saved = mb.Slot;
            mb.Slot = slot;
            mb.Frustum(from, to, r0, r1, sides, col);
            mb.Slot = saved;
        }

        /// <summary>A square strut, never thinner than 0.02 (thinner beams shimmer at colony scale).</summary>
        private static void Strut(MeshBuilder mb, Vector3 a, Vector3 b, float radius, Color col, int slot = SlotMetal)
        {
            SFrustum(mb, slot, a, b, Mathf.Max(0.02f, radius), Mathf.Max(0.02f, radius), 4, col);
        }

        private static void Strut(MeshBuilder mb, Vector3 a, Vector3 b, float radius) { Strut(mb, a, b, radius, Metal); }

        /// <summary>A small light box in slot 7 (blinking nav light) or 8 (strobe) with a fixed blink phase.</summary>
        private static void Blinker(MeshBuilder mb, int slot, Vector3 center, float size, Color col, float phase)
        {
            mb.Phase(phase);
            SBox(mb, slot, center, new Vector3(size, size, size), col);
        }

        // Light points (tune 1): the lit strips, bands and trims of v0.27.0 bloomed into white bars,
        // so a lit edge is now a few small steady lights (slot 6) on an unlit band or edge. Each
        // replacement is one part (BeginPart/EndPart round it), as the strip it replaces was, so the
        // part hashes of everything after it, and with them the paint, stay as they were. Far detail
        // (a building a few pixels tall) keeps only the first light of each group: the rest would
        // be sub-pixel and only cost triangles in the system view.
        private const float LightPointSize = 0.035f;

        /// <summary>Small steady lights (slot 6, cubes of <paramref name="size"/>) at <paramref name="points"/>, as one part. 12 triangles each (one group's first only at far detail).</summary>
        private static void LightPoints(MeshBuilder mb, Color col, float size, params Vector3[] points)
        {
            mb.BeginPart();
            for (int i = 0; i < points.Length && (i == 0 || !mb.Far); i++) SBox(mb, SlotLight, points[i], new Vector3(size, size, size), col);
            mb.EndPart();
        }

        /// <summary>
        /// An unlit band round a vertical cylinder (a <see cref="MeshBuilder.SmoothFrustum"/> in slot
        /// <paramref name="bandSlot"/>) with <paramref name="count"/> light points spaced round it
        /// just proud of its face, as one part: what a lit ring of v0.27.0 became.
        /// </summary>
        private static void BandWithLights(MeshBuilder mb, Vector3 from, Vector3 to, float radius, int sides, int count, Color light, float phase = 0.4f,
                                           int bandSlot = SlotMetal)
        {
            mb.BeginPart();
            mb.SmoothFrustum(from, to, radius, radius, sides, bandSlot == SlotMetal ? Metal : Composite, bandSlot, false, false);
            Vector3 mid = (from + to) * 0.5f;
            for (int i = 0; i < count && (i == 0 || !mb.Far); i++)
            {
                float a = phase + Mathf.PI * 2f * i / count;
                SBox(mb, SlotLight, mid + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (radius + 0.008f), new Vector3(0.03f, 0.03f, 0.03f), light);
            }
            mb.EndPart();
        }

        /// <summary>
        /// A seam band round a crate (a thin metal plate <paramref name="size"/> square at the
        /// crate's centre line) with a small light at each corner, as one part: the Depot's lit
        /// bands of v0.27.0.
        /// </summary>
        private static void CrateLights(MeshBuilder mb, Vector3 centre, float size, Color light)
        {
            mb.BeginPart();
            SBox(mb, SlotMetal, centre, new Vector3(size, 0.03f, size), Metal);
            float h = size * 0.5f;
            for (int x = -1; x <= 1; x += 2)
                for (int z = -1; z <= 1; z += 2)
                    if (!mb.Far || (x < 0 && z < 0))
                        SBox(mb, SlotLight, centre + new Vector3(x * h, 0f, z * h), new Vector3(0.03f, 0.03f, 0.03f), light);
            mb.EndPart();
        }

        private static float Bev(Vector3 size, float max = 0.025f) { return Mathf.Min(max, 0.18f * Mathf.Min(size.x, Mathf.Min(size.y, size.z))); }

        private static void BBox(MeshBuilder mb, Vector3 center, Vector3 size, Color col, int slot) { mb.BevelBox(center, size, Quaternion.identity, col, slot, Bev(size)); }

        private static void BBox(MeshBuilder mb, Vector3 center, Vector3 size, Quaternion rot, Color col, int slot) { mb.BevelBox(center, size, rot, col, slot, Bev(size)); }

        /// <summary>
        /// Seeded machinery on a vertical face (vents, hatches, conduit boxes): <paramref name="count"/>
        /// plain boxes on the face through <paramref name="point"/> facing <paramref name="normal"/>,
        /// within <paramref name="halfWidth"/> of the point along the face and between yMin and yMax.
        /// They stand at most 0.012 proud, so a slab inset by that much keeps its footprint. 10 triangles each.
        /// </summary>
        private static void Greebles(MeshBuilder mb, SeedRng rng, Vector3 point, Vector3 normal, float halfWidth, float yMin, float yMax, int count,
                                     bool ventsBreathe = false)
        {
            Vector3 along = Vector3.Cross(Vector3.up, normal).normalized;
            float height = yMax - yMin;
            if (height < 0.02f || halfWidth < 0.03f) return;
            for (int i = 0; i < count; i++)
            {
                float kind = rng.Next();
                float w, h;
                int slot;
                Color col;
                if (kind < 0.35f) { w = rng.Range(0.06f, 0.12f); h = height * rng.Range(0.25f, 0.45f); slot = SlotRadiator; col = Radiator; }      // vent grille
                else if (kind < 0.65f) { w = rng.Range(0.04f, 0.08f); h = height * rng.Range(0.45f, 0.75f); slot = SlotMetal; col = Metal; }      // access hatch
                else if (kind < 0.85f) { w = rng.Range(0.10f, 0.20f); h = Mathf.Min(0.025f, height * 0.3f); slot = SlotMetal; col = Metal; }     // conduit
                else { w = rng.Range(0.03f, 0.05f); h = w; slot = SlotDark; col = Composite; }                                                    // junction box
                w = Mathf.Min(w, halfWidth * 2f);
                h = Mathf.Min(h, height - 0.01f);
                float depth = rng.Range(0.006f, 0.012f);
                float x = rng.Range(-halfWidth + w * 0.5f, halfWidth - w * 0.5f);
                float y = rng.Range(yMin + h * 0.5f + 0.005f, yMax - h * 0.5f - 0.005f);
                // v0.31.0: a vent grille breathes (motion code 2) where the caller asks for it.
                mb.Motion = ventsBreathe && slot == SlotRadiator ? 2 : 0;
                Plate(mb, slot, new Vector3(point.x, y, point.z) + along * x, along, normal, w, h, depth, col);
                mb.Motion = 0;
            }
        }

        /// <summary>
        /// A box standing <paramref name="depth"/> proud of a vertical face, without the back face
        /// that would lie hidden against it: 5 quads, 10 triangles, one part.
        /// </summary>
        private static void Plate(MeshBuilder mb, int slot, Vector3 onFace, Vector3 along, Vector3 normal, float w, float h, float depth, Color col)
        {
            if (mb.Far && mb.FarDropsParts)
            {
                // Far detail: no plates, but the part still counts, so later part hashes do not move.
                mb.BeginPart();
                mb.EndPart();
                return;
            }
            int saved = mb.Slot;
            mb.Slot = slot;
            mb.BeginPart();
            Vector3 u = along * (w * 0.5f), v = Vector3.up * (h * 0.5f), d = normal * depth;
            Vector3 a = onFace - u - v, b = onFace + u - v, c = onFace + u + v, e = onFace - u + v;
            mb.Quad(a + d, b + d, c + d, e + d, col, normal);
            mb.Quad(a, b, b + d, a + d, col, -Vector3.up);
            mb.Quad(e, c, c + d, e + d, col, Vector3.up);
            mb.Quad(a, e, e + d, a + d, col, -along);
            mb.Quad(b, c, c + d, b + d, col, along);
            mb.EndPart();
            mb.Slot = saved;
        }

        /// <summary>
        /// A building's base slab of <paramref name="sx"/> by <paramref name="sz"/> and <paramref name="h"/>
        /// high on y = 0: a bevelled plate inset by 0.012 with 3-4 seeded greebles on each side, so the
        /// footprint stays today's. About 44 + 4 * 3.5 * 10 = 184 triangles.
        /// </summary>
        private static void Slab(MeshBuilder mb, SeedRng rng, float sx, float h, float sz, bool ventsBreathe = false)
        {
            const float inset = 0.012f;
            float hx = sx * 0.5f - inset, hz = sz * 0.5f - inset;
            mb.BevelBox(new Vector3(0, h * 0.5f, 0), new Vector3(hx * 2f, h, hz * 2f), Quaternion.identity, Metal, SlotMetal, Mathf.Min(0.02f, h * 0.2f));
            float lo = Mathf.Min(0.02f, h * 0.2f) + 0.004f, hi = h - lo;
            Greebles(mb, rng, new Vector3(hx, 0, 0), Vector3.right, hz - 0.04f, lo, hi, rng.Range(3, 4), ventsBreathe);
            Greebles(mb, rng, new Vector3(-hx, 0, 0), Vector3.left, hz - 0.04f, lo, hi, rng.Range(3, 4), ventsBreathe);
            Greebles(mb, rng, new Vector3(0, 0, hz), Vector3.forward, hx - 0.04f, lo, hi, rng.Range(3, 4), ventsBreathe);
            Greebles(mb, rng, new Vector3(0, 0, -hz), Vector3.back, hx - 0.04f, lo, hi, rng.Range(3, 4), ventsBreathe);
        }

        /// <summary>Seeded detail generator for one tier's parts of a facility, so an upgrade keeps the detail it had.</summary>
        private static SeedRng TierRng(FacilityType type, int tier) { return new SeedRng(StableSeed("facility:" + type + ":" + tier)); }

        /// <summary>
        /// Visual tier of a facility: 1 for levels 1-3, 2 for levels 4-6, 3 for levels 7-14, and
        /// (v0.31.0, the ladder past 10) 4 from Lv 15, 5 from Lv 20 and 6 at Lv 25. Level 0 (first
        /// construction) shows the construction site instead.
        /// </summary>
        public static int FacilityTier(int level)
        {
            return level >= 25 ? 6 : level >= 20 ? 5 : level >= 15 ? 4 : level >= 7 ? 3 : level >= 4 ? 2 : 1;
        }

        /// <summary>The highest facility tier (v0.31.0): tier 3's model with three rank bands.</summary>
        public const int FacilityTierMax = 6;

        /// <summary>
        /// How much larger a facility model stands on its site at each tier, from tier 3 (v0.31.0):
        /// 1.00, 1.05, 1.10 and 1.15 for tiers 3-6 (tiers 1 and 2 stay at 1). The site slab is 0.3
        /// world units and the tier 3 model at 0.82 of it leaves room for 1.15x.
        /// </summary>
        public static float FacilityTierScale(int tier)
        {
            return tier <= 3 ? 1f : tier == 4 ? 1.05f : tier == 5 ? 1.10f : 1.15f;
        }

        /// <summary>Tier 1 model; kept for callers that do not know the level.</summary>
        public static Mesh Facility(FacilityType type) { return Facility(type, 1); }

        /// <summary>Full-detail model of a tier (see <see cref="Facility(FacilityType, int, bool)"/>).</summary>
        public static Mesh Facility(FacilityType type, int tier) { return Facility(type, tier, false); }

        /// <summary>
        /// Building miniature about one unit wide with its base on y = 0. Each tier keeps the
        /// footprint and silhouette of the one before and adds parts and lights on top of it.
        /// Major boxes are bevelled, round parts are smooth, and each tier's parts carry seeded
        /// greebles (seed: type and tier). The part hashes depend on the type only, so the parts a
        /// tier keeps keep their paint after an upgrade. <paramref name="far"/>: the far detail for
        /// the system view (about a third of the triangles, same paint; see MeshBuilder.Far).
        /// </summary>
        public static Mesh Facility(FacilityType type, int tier, bool far)
        {
            tier = Mathf.Clamp(tier, 1, FacilityTierMax);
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
            return CachedHull("facility:" + type + ":" + tier, StableSeed("facility:" + type), 0.2f, true, mb =>
            {
                // Tiers 4-6 (v0.31.0) are tier 3's model plus one, two or three rank bands, added
                // last so every earlier part keeps its hash (and its paint).
                int model = Mathf.Min(tier, 3);
                switch (type)
                {
                    case FacilityType.Generator: BuildGenerator(mb, model); break;
                    case FacilityType.Extractor: BuildExtractor(mb, model); break;
                    case FacilityType.Refinery: BuildRefinery(mb, model); break;
                    case FacilityType.Laboratory: BuildLaboratory(mb, model); break;
                    case FacilityType.Depot: BuildDepot(mb, model); break;
                    case FacilityType.Harvester: BuildHarvester(mb, model); break;
                    default: BuildConstructionSite(mb, TierRng(type, 1)); break;
                }
                if (tier > 3) RankBands(mb, type, tier - 3);
                return mb;
            }, far);
        }

        // Rank bands (v0.31.0, facility tiers 4-6): thin lit frames (window band, slot 3) round the
        // rim of the slab, stacked one above the other, one per tier past 3. The Laboratory has no
        // slab: its bands are rings round the dome. A square band is four boxes (48 triangles; two at
        // far detail, 24), a round one a 16-segment torus (128; 64 at far detail).
        private const float RankBandHeight = 0.016f, RankBandDepth = 0.014f, RankBandStep = 0.026f;

        /// <summary>The slab of each facility type: half-width along X, half-depth along Z and height (see the builders).</summary>
        private static Vector3 SlabOf(FacilityType type)
        {
            switch (type)
            {
                case FacilityType.Generator: return new Vector3(0.45f, 0.12f, 0.45f);
                case FacilityType.Extractor: return new Vector3(0.425f, 0.16f, 0.425f);
                case FacilityType.Refinery: return new Vector3(0.475f, 0.14f, 0.40f);
                case FacilityType.Depot: return new Vector3(0.475f, 0.10f, 0.475f);
                case FacilityType.Harvester: return new Vector3(0.425f, 0.12f, 0.425f);
                default: return new Vector3(0.45f, 0.08f, 0.45f);
            }
        }

        /// <summary><paramref name="count"/> (1-3) rank bands round a tier 3 facility of <paramref name="type"/>.</summary>
        private static void RankBands(MeshBuilder mb, FacilityType type, int count)
        {
            if (type == FacilityType.Laboratory)
            {
                // Rings round the dome (centre y 0.25, radius 0.38), clear of the tier 3 halo at 0.43.
                float[] heights = { 0.29f, 0.345f, 0.395f };
                for (int k = 0; k < count && k < heights.Length; k++)
                {
                    float h = heights[k] - 0.25f;
                    float r = Mathf.Sqrt(0.38f * 0.38f - h * h) + 0.012f;
                    mb.Torus(heights[k], r, 0.011f, 16, 4, s => (WindowWarm, SlotWindow));
                }
                return;
            }
            Vector3 slab = SlabOf(type);
            // On the slab's inset rim (Slab insets the plate by 0.012), so the band stands on the plate.
            float hx = slab.x - 0.012f - RankBandDepth * 0.5f, hz = slab.z - 0.012f - RankBandDepth * 0.5f;
            for (int k = 0; k < count; k++)
            {
                float y = slab.y + RankBandHeight * 0.5f + 0.002f + k * RankBandStep;
                mb.BeginPart();
                SBox(mb, SlotWindow, new Vector3(0f, y, hz), new Vector3(hx * 2f + RankBandDepth, RankBandHeight, RankBandDepth), WindowWarm);
                SBox(mb, SlotWindow, new Vector3(0f, y, -hz), new Vector3(hx * 2f + RankBandDepth, RankBandHeight, RankBandDepth), WindowWarm);
                if (!mb.Far)
                {
                    // Far detail (a building a few pixels tall) keeps the two long sides only.
                    SBox(mb, SlotWindow, new Vector3(hx, y, 0f), new Vector3(RankBandDepth, RankBandHeight, hz * 2f - RankBandDepth), WindowWarm);
                    SBox(mb, SlotWindow, new Vector3(-hx, y, 0f), new Vector3(RankBandDepth, RankBandHeight, hz * 2f - RankBandDepth), WindowWarm);
                }
                mb.EndPart();
            }
        }

        /// <summary>Construction site: a plate with hazard-painted corner posts and rails, a half-built core and a work light.</summary>
        private static void BuildConstructionSite(MeshBuilder mb, SeedRng rng)
        {
            Slab(mb, rng, 0.9f, 0.08f, 0.9f);
            for (int x = -1; x <= 1; x += 2)
                for (int z = -1; z <= 1; z += 2)
                    Strut(mb, new Vector3(x * 0.34f, 0.08f, z * 0.34f), new Vector3(x * 0.34f, 0.6f, z * 0.34f), 0.035f, Hazard, SlotDark);
            BBox(mb, new Vector3(0, 0.6f, 0.34f), new Vector3(0.74f, 0.05f, 0.05f), Hazard, SlotDark);
            BBox(mb, new Vector3(0, 0.6f, -0.34f), new Vector3(0.74f, 0.05f, 0.05f), Hazard, SlotDark);
            BBox(mb, new Vector3(0, 0.2f, 0), new Vector3(0.3f, 0.24f, 0.3f), PaintBase, SlotPaint);
            BBox(mb, new Vector3(0.06f, 0.36f, -0.04f), new Vector3(0.16f, 0.08f, 0.16f), Metal, SlotMetal);
            SBox(mb, SlotLight, new Vector3(0, 0.33f, 0.1f), new Vector3(0.08f, 0.025f, 0.05f), AmberGlow);
            Blinker(mb, SlotNav, new Vector3(0.34f, 0.63f, 0.34f), 0.05f, AmberBright, 0.1f);
        }

        // Each builder draws tier 1, then adds the tier 2 and tier 3 parts. Lights are small points in
        // slot 6 (steady; see LightPoints); tier 3 uses the paler, hotter accents so the top tier stands out when the
        // building is a few pixels; beacons blink (slot 7) with a fixed phase.

        private static void BuildGenerator(MeshBuilder mb, int tier)
        {
            var tilt = Quaternion.Euler(-28f, 0, 0);
            var rng = TierRng(FacilityType.Generator, 1);

            // Tier 1: plate, mast on a foot collar, a carrier beam and three tilted solar panels.
            Slab(mb, rng, 0.9f, 0.12f, 0.9f);
            mb.SmoothFrustum(new Vector3(0, 0.12f, 0), new Vector3(0, 0.2f, 0), 0.11f, 0.10f, 12, Metal, SlotMetal, false, true);
            mb.SmoothFrustum(new Vector3(0, 0.2f, 0), new Vector3(0, tier == 1 ? 0.55f : 0.95f, 0), 0.07f, 0.05f, 12, PaintBase, SlotPaint, false, true);
            BBox(mb, new Vector3(0.14f, 0.17f, 0.04f), new Vector3(0.08f, 0.1f, 0.12f), PaintBase, SlotPaint);
            Strut(mb, new Vector3(-0.44f, 0.585f, 0), new Vector3(0.44f, 0.585f, 0), 0.02f);
            for (int i = -1; i <= 1; i++)
            {
                SBox(mb, SlotSolar, new Vector3(i * 0.31f, 0.62f, 0), new Vector3(0.27f, 0.03f, 0.75f), tilt, Solar);
                SBox(mb, SlotMetal, new Vector3(i * 0.31f, 0.60f, 0), new Vector3(0.29f, 0.02f, 0.79f), tilt, Metal);
            }
            if (tier < 2) return;

            // Tier 2: battery banks with charge strips and terminals under the array, and a second,
            // higher row of panels on the extended mast (two panels, three at tier 3).
            rng = TierRng(FacilityType.Generator, 2);
            Color strip = tier == 2 ? AmberGlow : AmberBright;
            for (int s = -1; s <= 1; s += 2)
            {
                BBox(mb, new Vector3(0, 0.20f, s * 0.36f), new Vector3(0.64f, 0.16f, 0.12f), PaintBase, SlotPaint);
                LightPoints(mb, strip, LightPointSize, new Vector3(-0.18f, 0.22f, s * 0.428f), new Vector3(0.18f, 0.22f, s * 0.428f));
                int terminals = rng.Range(3, 4);
                for (int k = 0; k < terminals; k++)
                    SBox(mb, SlotMetal, new Vector3(-0.24f + k * 0.48f / (terminals - 1), 0.29f, s * 0.36f), new Vector3(0.035f, 0.02f, 0.035f), Metal);
            }
            mb.BevelBox(new Vector3(0, 0.955f, 0), new Vector3(tier == 2 ? 0.6f : 0.9f, 0.04f, 0.04f), Quaternion.identity, Metal, SlotMetal, 0.008f);
            int upper = tier == 2 ? 2 : 3;
            for (int i = 0; i < upper; i++)
            {
                float x = upper == 2 ? (i - 0.5f) * 0.31f : (i - 1) * 0.31f;
                SBox(mb, SlotSolar, new Vector3(x, 0.99f, -0.04f), new Vector3(0.27f, 0.03f, 0.5f), tilt, Solar);
                SBox(mb, SlotMetal, new Vector3(x, 0.97f, -0.04f), new Vector3(0.29f, 0.02f, 0.54f), tilt, Metal);
            }
            if (tier < 3) return;

            // Tier 3: a transmitter mast with a blinking beacon in the back corner, a transformer
            // collar on the main mast and lit trim round the slab.
            Strut(mb, new Vector3(0.40f, 0.12f, 0.40f), new Vector3(0.40f, 1.42f, 0.40f), 0.02f);
            SBox(mb, SlotMetal, new Vector3(0.40f, 1.05f, 0.40f), new Vector3(0.09f, 0.03f, 0.09f), Metal);
            mb.Phase(0.15f);
            SFrustum(mb, SlotNav, new Vector3(0.40f, 1.42f, 0.40f), new Vector3(0.40f, 1.52f, 0.40f), 0.05f, 0f, 6, AmberBright);
            mb.SmoothFrustum(new Vector3(0, 0.12f, 0), new Vector3(0, 0.32f, 0), 0.13f, 0.12f, 12, Metal, SlotMetal, false, true);
            BandWithLights(mb, new Vector3(0, 0.24f, 0), new Vector3(0, 0.27f, 0), 0.134f, 12, 3, strip);
            // Corner lights on the slab, one where each side's lit trim used to start.
            for (int s = -1; s <= 1; s += 2)
            {
                LightPoints(mb, strip, LightPointSize, new Vector3(s * 0.4f, 0.13f, s * 0.435f));
                LightPoints(mb, strip, LightPointSize, new Vector3(s * 0.435f, 0.13f, -s * 0.4f));
            }
        }

        private static void BuildExtractor(MeshBuilder mb, int tier)
        {
            float top = tier == 1 ? 1.05f : tier == 2 ? 1.17f : 1.28f;
            Color strip = tier == 3 ? AmberBright : AmberGlow;
            var rng = TierRng(FacilityType.Extractor, 1);

            // Tier 1: plate, tapered drill tower with bracing bands, cab, beacon and a side unit with
            // a grille. The tower grows taller with each tier.
            Slab(mb, rng, 0.85f, 0.16f, 0.85f);
            SFrustum(mb, SlotPaint, new Vector3(0, 0.16f, 0), new Vector3(0, top, 0), 0.30f, 0.09f, 4, PaintBase);
            foreach (float y in new[] { 0.34f, 0.72f })
            {
                float r = Mathf.Lerp(0.30f, 0.09f, (y - 0.16f) / (top - 0.16f));
                SFrustum(mb, SlotMetal, new Vector3(0, y, 0), new Vector3(0, y + 0.03f, 0), r + 0.012f, r + 0.008f, 4, Metal);
            }
            // v0.31.0: the cab on the tower is the drill's top drive and turns (motion code 1, with
            // everything on it); the side unit's grille breathes (code 2). See MeshBuilder.Motion.
            mb.Motion = 1;
            BBox(mb, new Vector3(0, top + 0.05f, 0), new Vector3(0.26f, 0.12f, 0.26f), PaintBase, SlotPaint);
            mb.Phase(0.35f);
            SFrustum(mb, SlotNav, new Vector3(0, top + 0.11f, 0), new Vector3(0, top + 0.27f, 0), 0.04f, 0.0f, 5, tier == 3 ? AmberBright : AmberGlow);
            mb.Motion = 0;
            BBox(mb, new Vector3(0.34f, 0.26f, 0.2f), new Vector3(0.22f, 0.2f, 0.3f), PaintBase, SlotPaint);
            mb.Motion = 2;
            SBox(mb, SlotRadiator, new Vector3(0.34f, 0.26f, 0.354f), new Vector3(0.16f, 0.12f, 0.008f), Radiator);
            mb.Motion = 0;
            if (tier < 2) return;

            // Tier 2: a lit window band on the cab, a drive collar on the tower, and an ore hopper
            // fed by a conveyor. The tower is a diamond (corners on the X and Z axes), so the
            // collar uses the same four sides and the hopper sits between two corners.
            rng = TierRng(FacilityType.Extractor, 2);
            // Centred on the window row the cab's middle falls in, so the band is all pane.
            float bandY = (Mathf.Floor((top + 0.05f) / SiteWindowRow) + 0.5f) * SiteWindowRow;
            mb.Motion = 1;   // on the turning cab
            SBox(mb, SlotWindow, new Vector3(0, bandY, 0), new Vector3(0.275f, 0.03f, 0.275f), WindowWarm);
            mb.Motion = 0;
            const float collarY = 0.55f;
            float collarR = Mathf.Lerp(0.30f, 0.09f, (collarY - 0.16f) / (top - 0.16f));
            SFrustum(mb, SlotMetal, new Vector3(0, collarY, 0), new Vector3(0, collarY + 0.08f, 0), collarR + 0.04f, collarR + 0.03f, 4, Metal);
            mb.SmoothFrustum(new Vector3(-0.30f, 0.16f, -0.28f), new Vector3(-0.30f, 0.40f, -0.28f), 0.06f, 0.12f, 12, PaintBase, SlotPaint, false, true);
            mb.SmoothFrustum(new Vector3(-0.30f, 0.40f, -0.28f), new Vector3(-0.30f, 0.42f, -0.28f), 0.125f, 0.125f, 12, Metal, SlotMetal, false, true);
            Strut(mb, new Vector3(-0.15f, 0.22f, -0.14f), new Vector3(-0.28f, 0.44f, -0.26f), 0.028f);
            Greebles(mb, rng, new Vector3(0.34f, 0, 0.05f), Vector3.back, 0.08f, 0.18f, 0.34f, rng.Range(3, 4));
            if (tier < 3) return;

            // Tier 3: an A-frame of bracing legs on the two free corners, a bright lit ring high on
            // the tower, floodlights on the cab, and a lit strip and warning light on the side unit.
            Strut(mb, new Vector3(0.36f, 0.16f, -0.36f), new Vector3(0.07f, 0.85f, -0.07f), 0.035f);
            Strut(mb, new Vector3(-0.36f, 0.16f, 0.36f), new Vector3(-0.07f, 0.85f, 0.07f), 0.035f);
            const float ringY = 0.92f;
            float ringR = Mathf.Lerp(0.30f, 0.09f, (ringY - 0.16f) / (top - 0.16f));
            // Four lights on the tower's corners (the tower is a diamond: corners on the X and Z axes).
            LightPoints(mb, AmberBright, LightPointSize, new Vector3(ringR + 0.01f, ringY + 0.025f, 0), new Vector3(-ringR - 0.01f, ringY + 0.025f, 0),
                        new Vector3(0, ringY + 0.025f, ringR + 0.01f), new Vector3(0, ringY + 0.025f, -ringR - 0.01f));
            mb.Motion = 1;   // the floodlights ride on the turning cab
            for (int x = -1; x <= 1; x += 2)
                SBox(mb, SlotLight, new Vector3(x * 0.15f, top + 0.12f, 0.15f), new Vector3(0.05f, 0.035f, 0.035f), AmberBright);
            mb.Motion = 0;
            Blinker(mb, SlotNav, new Vector3(0.34f, 0.38f, 0.2f), 0.06f, AmberBright, 0.6f);
            LightPoints(mb, strip, LightPointSize, new Vector3(0.455f, 0.3f, 0.1f));
        }

        private static void BuildRefinery(MeshBuilder mb, int tier)
        {
            float tankTop = tier == 3 ? 0.86f : 0.70f;
            Color strip = tier == 3 ? AmberBright : AmberGlow;
            var rng = TierRng(FacilityType.Refinery, 1);

            // Tier 1: plate, main tank (taller at tier 3) with a hatch and two riser pipes, a second
            // tank and a flare stack. v0.31.0: the furnace vents (the slab's grilles) breathe.
            Slab(mb, rng, 0.95f, 0.14f, 0.8f, true);
            mb.SmoothFrustum(new Vector3(-0.22f, 0.14f, 0.05f), new Vector3(-0.22f, tankTop, 0.05f), 0.22f, 0.22f, 16, PaintBase, SlotPaint, false, true, 0.08f);
            BBox(mb, new Vector3(-0.22f, tankTop + 0.02f, 0.05f), new Vector3(0.14f, 0.04f, 0.14f), Metal, SlotMetal);
            foreach (float a in new[] { 2.2f, 2.75f })
            {
                var p = new Vector3(-0.22f + Mathf.Cos(a) * 0.245f, 0, 0.05f + Mathf.Sin(a) * 0.245f);
                Strut(mb, p + Vector3.up * 0.14f, p + Vector3.up * (tankTop - 0.04f), 0.02f);
            }
            mb.SmoothFrustum(new Vector3(0.20f, 0.14f, -0.12f), new Vector3(0.20f, 0.52f, -0.12f), 0.17f, 0.17f, 12, PaintBase, SlotPaint, false, true, 0.08f);
            mb.SmoothFrustum(new Vector3(0.28f, 0.14f, 0.24f), new Vector3(0.28f, 1.05f, 0.24f), 0.08f, 0.06f, 12, Metal, SlotMetal, false, false, 0.08f);
            // The stack's tip: a metal cap with a small pilot light on top.
            mb.BeginPart();
            mb.SmoothFrustum(new Vector3(0.28f, 1.05f, 0.24f), new Vector3(0.28f, 1.12f, 0.24f), 0.07f, 0.07f, 12, Metal, SlotMetal, true, true);
            SBox(mb, SlotLight, new Vector3(0.28f, 1.14f, 0.24f), new Vector3(0.04f, 0.04f, 0.04f), tier == 3 ? AmberBright : AmberGlow);
            mb.EndPart();
            if (tier < 2) return;

            // Tier 2: a lit band round the main tank, a transfer pipe over the top of the second
            // tank, and a horizontal storage tank on a saddle along the front.
            rng = TierRng(FacilityType.Refinery, 2);
            BandWithLights(mb, new Vector3(-0.22f, 0.46f, 0.05f), new Vector3(-0.22f, 0.49f, 0.05f), 0.226f, 16, 4, strip);
            mb.SmoothFrustum(new Vector3(0.20f, 0.50f, -0.12f), new Vector3(0.20f, 0.66f, -0.12f), 0.025f, 0.025f, 8, Metal, SlotMetal, false, true);
            mb.SmoothFrustum(new Vector3(0.20f, 0.66f, -0.12f), new Vector3(-0.10f, 0.66f, 0.0f), 0.025f, 0.025f, 8, Metal, SlotMetal, true, true);
            mb.SmoothFrustum(new Vector3(-0.42f, 0.23f, -0.30f), new Vector3(-0.06f, 0.23f, -0.30f), 0.085f, 0.085f, 12, PaintBase, SlotPaint, true, true);
            BBox(mb, new Vector3(-0.24f, 0.21f, -0.30f), new Vector3(0.04f, 0.14f, 0.18f), Metal, SlotMetal);
            if (tier < 3) return;

            // Tier 3: a second, taller flare stack, a catwalk ring on the taller main tank, a domed
            // cap and a lit band on the second tank.
            mb.SmoothFrustum(new Vector3(0.04f, 0.14f, 0.31f), new Vector3(0.04f, 1.25f, 0.31f), 0.06f, 0.045f, 12, Metal, SlotMetal, false, false, 0.08f);
            mb.BeginPart();
            mb.SmoothFrustum(new Vector3(0.04f, 1.25f, 0.31f), new Vector3(0.04f, 1.31f, 0.31f), 0.055f, 0.055f, 12, Metal, SlotMetal, true, true);
            SBox(mb, SlotLight, new Vector3(0.04f, 1.33f, 0.31f), new Vector3(0.04f, 0.04f, 0.04f), AmberBright);
            mb.EndPart();
            mb.SmoothFrustum(new Vector3(-0.22f, 0.60f, 0.05f), new Vector3(-0.22f, 0.62f, 0.05f), 0.27f, 0.27f, 16, Metal, SlotMetal, true, true);
            mb.SmoothDome(new Vector3(0.20f, 0.52f, -0.12f), 0.17f, 12, 3, PaintBase, SlotPaint);
            BandWithLights(mb, new Vector3(0.20f, 0.36f, -0.12f), new Vector3(0.20f, 0.39f, -0.12f), 0.176f, 12, 3, strip);
        }

        private static void BuildLaboratory(MeshBuilder mb, int tier)
        {
            var rng = TierRng(FacilityType.Laboratory, 1);

            // Tier 1: round base with a window band, a dark glass observatory dome on a metal
            // collar, and an antenna with a blinking tip. (The dome sits 0.03 higher than the old
            // glowing one, on its collar.)
            mb.SmoothFrustum(new Vector3(0, 0, 0), new Vector3(0, 0.22f, 0), 0.46f, 0.42f, 16, PaintBase, SlotPaint, false, true);
            mb.SmoothFrustum(new Vector3(0, 0.10f, 0), new Vector3(0, 0.16f, 0), 0.4458f, 0.4349f, 16, WindowWarm, SlotWindow, false, false);
            mb.SmoothFrustum(new Vector3(0, 0.22f, 0), new Vector3(0, 0.25f, 0), 0.39f, 0.39f, 16, Metal, SlotMetal, false, true);
            mb.SmoothDome(new Vector3(0, 0.25f, 0), 0.38f, 16, 4, Composite, SlotDark);
            Strut(mb, new Vector3(0.30f, 0.2f, -0.28f), new Vector3(0.30f, 0.95f, -0.28f), 0.02f);
            mb.Phase(0.8f);
            SFrustum(mb, SlotNav, new Vector3(0.30f, 0.95f, -0.28f), new Vector3(0.30f, 1.03f, -0.28f), 0.05f, 0.0f, 5, tier == 3 ? CyanBright : CyanGlow);
            for (int k = 0; k < 3; k++)
            {
                float a = 0.9f + k * 1.9f + rng.Range(-0.2f, 0.2f);
                Vector3 n = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                SBox(mb, k == 1 ? SlotRadiator : SlotMetal, n * 0.452f + Vector3.up * 0.065f, new Vector3(0.07f, 0.05f, 0.012f), Quaternion.LookRotation(n), k == 1 ? Radiator : Metal);
            }
            if (tier < 2) return;

            // Tier 2: a lit ring round the foot of the base and a dish on a short mast at the rim.
            BandWithLights(mb, new Vector3(0, 0.015f, 0), new Vector3(0, 0.04f, 0), 0.4595f, 16, 5, tier == 3 ? CyanBright : CyanGlow);
            var dishPos = new Vector3(-0.30f, 0.58f, 0.27f);
            Vector3 aim = new Vector3(-0.45f, 0.8f, 0.4f).normalized;
            Strut(mb, new Vector3(-0.30f, 0.2f, 0.27f), dishPos, 0.02f);
            mb.SmoothFrustum(dishPos, dishPos + aim * 0.06f, 0.03f, 0.15f, 12, PaintBase, SlotPaint, true, true);
            Strut(mb, dishPos + aim * 0.06f, dishPos + aim * 0.16f, 0.02f);
            SFrustum(mb, SlotLight, dishPos + aim * 0.16f, dishPos + aim * 0.2f, 0.025f, 0f, 4, CyanGlow);
            if (tier < 3) return;

            // Tier 3: an observatory spire on the dome with a lit ring and a blinking tip, a bright
            // halo round the dome and a second antenna.
            mb.SmoothFrustum(new Vector3(0, 0.55f, 0), new Vector3(0, 1.0f, 0), 0.06f, 0.025f, 12, PaintBase, SlotPaint, false, false);
            BandWithLights(mb, new Vector3(0, 0.77f, 0), new Vector3(0, 0.80f, 0), 0.056f, 12, 1, CyanBright);
            mb.Phase(0.3f);
            SFrustum(mb, SlotNav, new Vector3(0, 1.0f, 0), new Vector3(0, 1.12f, 0), 0.04f, 0f, 6, CyanBright);
            BandWithLights(mb, new Vector3(0, 0.43f, 0), new Vector3(0, 0.45f, 0), 0.345f, 16, 5, CyanBright, 1.1f);
            Strut(mb, new Vector3(0.33f, 0.2f, 0.25f), new Vector3(0.33f, 0.80f, 0.25f), 0.02f);
            SFrustum(mb, SlotLight, new Vector3(0.33f, 0.80f, 0.25f), new Vector3(0.33f, 0.86f, 0.25f), 0.04f, 0f, 5, CyanGlow);
        }

        private static void BuildDepot(MeshBuilder mb, int tier)
        {
            Color strip = tier == 3 ? AmberBright : AmberGlow;
            var rng = TierRng(FacilityType.Depot, 1);

            // Tier 1: plate and a cluster of bevelled crates (paint A or B per crate) with doors and
            // vents on their open faces.
            Slab(mb, rng, 0.95f, 0.1f, 0.95f);
            BBox(mb, new Vector3(-0.2f, 0.30f, -0.18f), new Vector3(0.42f, 0.40f, 0.42f), PaintBase, SlotPaint);
            BBox(mb, new Vector3(0.24f, 0.26f, -0.2f), new Vector3(0.36f, 0.32f, 0.36f), PaintBase, SlotPaint);
            BBox(mb, new Vector3(0.02f, 0.24f, 0.26f), new Vector3(0.5f, 0.28f, 0.34f), PaintBase, SlotPaint);
            BBox(mb, new Vector3(-0.2f, 0.62f, -0.18f), new Vector3(0.3f, 0.22f, 0.3f), PaintBase, SlotPaint);
            Greebles(mb, rng, new Vector3(-0.41f, 0, -0.18f), Vector3.left, 0.16f, 0.13f, 0.46f, rng.Range(3, 4));
            Greebles(mb, rng, new Vector3(0.42f, 0, -0.2f), Vector3.right, 0.13f, 0.13f, 0.38f, rng.Range(3, 4));
            Greebles(mb, rng, new Vector3(0.02f, 0, 0.43f), Vector3.forward, 0.2f, 0.13f, 0.34f, rng.Range(3, 4));
            if (tier < 2) return;

            // Tier 2: more stock stacked on the low crates, a lit band on the big crate and a jib
            // crane in the back corner (taller at tier 3). The hook hangs clear of the stacks.
            rng = TierRng(FacilityType.Depot, 2);
            BBox(mb, new Vector3(0.10f, 0.48f, 0.26f), new Vector3(0.26f, 0.2f, 0.26f), PaintBase, SlotPaint);
            BBox(mb, new Vector3(0.24f, 0.52f, -0.2f), new Vector3(0.26f, 0.2f, 0.26f), PaintBase, SlotPaint);
            CrateLights(mb, new Vector3(-0.2f, 0.42f, -0.18f), 0.43f, strip);
            float craneTop = tier == 2 ? 0.95f : 1.2f;
            var jibEnd = new Vector3(0f, craneTop - 0.03f, 0f);
            Strut(mb, new Vector3(0.40f, 0.1f, 0.40f), new Vector3(0.40f, craneTop, 0.40f), 0.03f);
            Strut(mb, new Vector3(0.44f, craneTop - 0.03f, 0.44f), jibEnd, 0.02f, PaintBase, SlotPaint);
            BBox(mb, new Vector3(0.44f, craneTop - 0.03f, 0.44f), new Vector3(0.07f, 0.07f, 0.07f), Metal, SlotMetal);
            Strut(mb, jibEnd, jibEnd + Vector3.down * 0.14f, 0.02f, Composite, SlotDark);
            BBox(mb, jibEnd + Vector3.down * 0.17f, new Vector3(0.06f, 0.04f, 0.06f), Hazard, SlotDark);
            Blinker(mb, SlotNav, new Vector3(0.40f, craneTop + 0.03f, 0.40f), 0.06f, strip, 0.45f);
            if (tier < 3) return;

            // Tier 3: the tallest stack, a lit band on the white crate and blinking landing beacons
            // on three corners of the plate (the crane stands on the fourth), in a chase.
            BBox(mb, new Vector3(-0.2f, 0.84f, -0.18f), new Vector3(0.24f, 0.2f, 0.24f), PaintBase, SlotPaint);
            CrateLights(mb, new Vector3(0.24f, 0.30f, -0.2f), 0.37f, strip);
            int beacon = 0;
            for (int x = -1; x <= 1; x += 2)
                for (int z = -1; z <= 1; z += 2)
                    if (x < 0 || z < 0)
                        Blinker(mb, SlotNav, new Vector3(x * 0.43f, 0.12f, z * 0.43f), 0.04f, AmberBright, 0.33f * beacon++);
        }

        /// <summary>
        /// Gas Harvester (v0.12.0), built on an orbital platform. Its intake funnel opens along +Z,
        /// which WorldView turns towards the gas giant, and glows where the gas is drawn in.
        /// </summary>
        private static void BuildHarvester(MeshBuilder mb, int tier)
        {
            Color strip = tier == 3 ? CyanBright : CyanGlow;
            const float y = 0.42f;   // funnel axis height
            var rng = TierRng(FacilityType.Harvester, 1);

            // Tier 1: plate, a domed gas tank at the back with a window band, a cradle holding the
            // intake funnel, the funnel itself (narrow end at the back, mouth facing +Z) with its
            // glowing throat, and a feed pipe.
            Slab(mb, rng, 0.85f, 0.12f, 0.85f);
            mb.SmoothFrustum(new Vector3(-0.22f, 0.12f, -0.24f), new Vector3(-0.22f, 0.62f, -0.24f), 0.15f, 0.15f, 12, PaintBase, SlotPaint, false, false, 0.08f);
            mb.SmoothDome(new Vector3(-0.22f, 0.62f, -0.24f), 0.15f, 12, 3, PaintBase, SlotPaint);
            mb.SmoothFrustum(new Vector3(-0.22f, 0.52f, -0.24f), new Vector3(-0.22f, 0.55f, -0.24f), 0.154f, 0.154f, 12, WindowWarm, SlotWindow, false, false);
            Strut(mb, new Vector3(0.12f, 0.12f, 0.02f), new Vector3(0.12f, y - 0.06f, 0.06f), 0.03f);
            Strut(mb, new Vector3(0.12f, 0.12f, 0.28f), new Vector3(0.12f, y - 0.16f, 0.24f), 0.03f);
            // The funnel is a capped cone, so the glowing intake sits just proud of its mouth. It
            // always takes the second paint (hash >= 0.75), as an accent.
            mb.Phase(0.87f);
            mb.SmoothFrustum(new Vector3(0.12f, y, -0.06f), new Vector3(0.12f, y, 0.44f), 0.08f, 0.30f, 16, PaintBase, SlotPaint, true, true);
            // A wide glowing disc: emission 0.6 x the site material's 2 gives about 1.2 HDR, just over
            // the bloom threshold (a lit intake, not a blob that blooms over the funnel). Small lights keep 1.
            mb.SmoothFrustum(new Vector3(0.12f, y, 0.44f), new Vector3(0.12f, y, 0.455f), 0.26f, 0.26f, 16, Glow(CyanGlow, IntakeGlow), SlotLight, false, true);
            mb.SmoothFrustum(new Vector3(0.12f, y, -0.06f), new Vector3(-0.10f, y, -0.20f), 0.045f, 0.045f, 8, Metal, SlotMetal, false, false);
            if (tier < 2) return;

            // Tier 2: a compressor block between tank and funnel with a grille and a lit band, a lit
            // ring round the tank, and a smaller second intake above the first.
            rng = TierRng(FacilityType.Harvester, 2);
            BBox(mb, new Vector3(0.12f, 0.2f, -0.28f), new Vector3(0.32f, 0.16f, 0.22f), PaintBase, SlotPaint);
            LightPoints(mb, strip, LightPointSize, new Vector3(0.02f, 0.24f, -0.398f), new Vector3(0.22f, 0.24f, -0.398f));
            Greebles(mb, rng, new Vector3(0.28f, 0, -0.28f), Vector3.right, 0.07f, 0.14f, 0.26f, rng.Range(3, 4));
            BandWithLights(mb, new Vector3(-0.22f, 0.40f, -0.24f), new Vector3(-0.22f, 0.43f, -0.24f), 0.154f, 12, 3, strip);
            Strut(mb, new Vector3(0.12f, y + 0.08f, 0.0f), new Vector3(-0.08f, y + 0.30f, 0.02f), 0.025f);
            mb.SmoothFrustum(new Vector3(-0.08f, y + 0.30f, -0.02f), new Vector3(-0.08f, y + 0.30f, 0.26f), 0.05f, 0.16f, 12, PaintBase, SlotPaint, true, true);
            mb.SmoothFrustum(new Vector3(-0.08f, y + 0.30f, 0.26f), new Vector3(-0.08f, y + 0.30f, 0.272f), 0.135f, 0.135f, 12, Glow(CyanGlow, IntakeGlow), SlotLight, false, true);
            if (tier < 3) return;

            // Tier 3: a second domed tank, a bright collar on the main funnel mouth, a beacon mast
            // and lit trim round the slab.
            mb.SmoothFrustum(new Vector3(-0.30f, 0.12f, 0.16f), new Vector3(-0.30f, 0.50f, 0.16f), 0.11f, 0.11f, 12, PaintBase, SlotPaint, false, false, 0.08f);
            mb.SmoothDome(new Vector3(-0.30f, 0.50f, 0.16f), 0.11f, 12, 3, PaintBase, SlotPaint);
            mb.SmoothFrustum(new Vector3(0.12f, y, 0.44f), new Vector3(0.12f, y, 0.47f), 0.31f, 0.31f, 16, Glow(CyanBright, IntakeGlow), SlotLight, true, true);   // a bright rim over the intake
            Strut(mb, new Vector3(0.36f, 0.12f, -0.36f), new Vector3(0.36f, 1.15f, -0.36f), 0.02f);
            mb.Phase(0.55f);
            SFrustum(mb, SlotNav, new Vector3(0.36f, 1.15f, -0.36f), new Vector3(0.36f, 1.25f, -0.36f), 0.05f, 0f, 6, CyanBright);
            for (int s = -1; s <= 1; s += 2)
            {
                LightPoints(mb, strip, LightPointSize, new Vector3(s * 0.39f, 0.13f, s * 0.425f));
                LightPoints(mb, strip, LightPointSize, new Vector3(s * 0.425f, 0.13f, -s * 0.39f));
            }
        }

        /// <summary>
        /// Light scaffold drawn around a facility while it is being upgraded: hazard-painted posts
        /// and rails, two braces and warning lights. Same frame as the facility model (base on y = 0).
        /// </summary>
        public static Mesh UpgradeScaffold() { return UpgradeScaffold(false); }

        /// <summary>The upgrade scaffold at full or far detail (the system view).</summary>
        public static Mesh UpgradeScaffold(bool far)
        {
            return Cached(far ? "scaffold:far" : "scaffold", mb =>
            {
                mb.Far = far;
                // The posts stand just outside the pad, where the curved ground falls away, so they
                // start below y = 0 and the planet hides the excess.
                const float h = 0.49f, top = 0.9f, foot = -0.12f;
                for (int x = -1; x <= 1; x += 2)
                    for (int z = -1; z <= 1; z += 2)
                        Strut(mb, new Vector3(x * h, foot, z * h), new Vector3(x * h, top, z * h), 0.022f, Hazard, SlotDark);
                for (int s = -1; s <= 1; s += 2)
                {
                    foreach (float y in new[] { 0.45f, top })
                    {
                        SBox(mb, SlotDark, new Vector3(0, y, s * h), new Vector3(2f * h, 0.025f, 0.025f), Hazard);
                        SBox(mb, SlotDark, new Vector3(s * h, y, 0), new Vector3(0.025f, 0.025f, 2f * h), Hazard);
                    }
                }
                Strut(mb, new Vector3(-h, 0.02f, -h), new Vector3(h, 0.45f, -h), 0.02f);
                Strut(mb, new Vector3(h, 0.02f, -h), new Vector3(h, 0.45f, h), 0.02f);
                Blinker(mb, SlotNav, new Vector3(h, top + 0.04f, -h), 0.07f, AmberBright, 0f);
                SBox(mb, SlotLight, new Vector3(-h, top + 0.035f, h), new Vector3(0.05f, 0.05f, 0.05f), AmberGlow);
                return mb;
            });
        }

        /// <summary>
        /// Small colony rover, about 0.25 units long, pointing along +Z with its wheels on y = 0.
        /// Headlights (slot 6) at (±0.035, 0.06) with their faces on z = 0.125, and a roof beacon.
        /// </summary>
        public static Mesh Rover() { return Rover(false); }

        /// <summary>The rover at full or far detail (the system view).</summary>
        public static Mesh Rover(bool far)
        {
            return CachedHull("rover", StableSeed("rover"), 0.05f, true, mb =>
            {
                mb.BevelBox(new Vector3(0, 0.055f, 0), new Vector3(0.12f, 0.035f, 0.24f), Quaternion.identity, PaintBase, SlotPaint, 0.008f);
                mb.BevelBox(new Vector3(0, 0.095f, 0.06f), new Vector3(0.11f, 0.05f, 0.08f), Quaternion.identity, PaintBase, SlotPaint, 0.008f);
                SBox(mb, SlotWindow, new Vector3(0, 0.1f, 0.101f), new Vector3(0.09f, 0.025f, 0.006f), WindowWarm);
                SBox(mb, SlotMetal, new Vector3(0, 0.09f, -0.06f), new Vector3(0.1f, 0.035f, 0.1f), Metal);
                for (int x = -1; x <= 1; x += 2)
                {
                    SBox(mb, SlotLight, new Vector3(x * 0.035f, 0.06f, 0.122f), new Vector3(0.025f, 0.014f, 0.006f), Headlight);
                    for (int z = -1; z <= 1; z += 2)
                    {
                        mb.SmoothFrustum(new Vector3(x * 0.06f, 0.03f, z * 0.075f), new Vector3(x * 0.085f, 0.03f, z * 0.075f), 0.03f, 0.03f, 10, Composite, SlotDark, false, true);
                    }
                }
                Blinker(mb, SlotNav, new Vector3(-0.035f, 0.126f, 0.05f), 0.012f, AmberGlow, 0.25f);
                return mb;
            }, far);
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

        private const int FoundationSides = 14;

        /// <summary>Sides of the foundation: 14, or 7 at far detail.</summary>
        private static int FoundationSidesOf(MeshBuilder mb) { return mb.Far ? FoundationSides / 2 : FoundationSides; }

        /// <summary>
        /// A flat band of the 14-sided foundation between two radii at height y, facing up, one colour
        /// per side. A side painted anything but <see cref="Metal"/> is a marking, in slot 2.
        /// </summary>
        private static void FoundationRing(MeshBuilder mb, float y, float inner, float outer, System.Func<int, Color> colour)
        {
            int saved = mb.Slot, sides = FoundationSidesOf(mb);
            mb.BeginPart();
            for (int i = 0; i < sides; i++)
            {
                float a0 = Mathf.PI * 2f * i / sides, a1 = Mathf.PI * 2f * (i + 1) / sides;
                Vector3 d0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)), d1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
                Vector3 up = Vector3.up * y;
                Color col = colour(i);
                mb.Slot = col == Metal ? saved : SlotDark;
                if (inner <= 0.0001f) mb.Tri(up, up + d0 * outer, up + d1 * outer, col, Vector3.up);
                else mb.Quad(up + d0 * inner, up + d1 * inner, up + d1 * outer, up + d0 * outer, col, Vector3.up);
            }
            mb.Slot = saved;
            mb.EndPart();
        }

        /// <summary>A faceted side band of the 14-sided foundation from (y0, r0) up to (y1, r1).</summary>
        private static void FoundationSide(MeshBuilder mb, float y0, float r0, float y1, float r1, Color col)
        {
            int sides = FoundationSidesOf(mb);
            mb.BeginPart();
            for (int i = 0; i < sides; i++)
            {
                float a0 = Mathf.PI * 2f * i / sides, a1 = Mathf.PI * 2f * (i + 1) / sides;
                Vector3 d0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)), d1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
                Vector3 outward = (d0 + d1).normalized * (y1 - y0) + Vector3.up * (r0 - r1);
                mb.Quad(d0 * r0 + Vector3.up * y0, d1 * r0 + Vector3.up * y0, d1 * r1 + Vector3.up * y1, d0 * r1 + Vector3.up * y1, col, outward);
            }
            mb.EndPart();
        }

        /// <summary>
        /// The 14-sided bevelled foundation (7 sides at far detail) in bare metal (slot 1): sides from (<paramref name="bottomY"/>,
        /// <paramref name="bottomR"/>) to (0.04, 0.47), a 45-degree chamfer to the top at (0.05, 0.46),
        /// the top ring in to the deck, and the deck from 0.34 at y = 0.05 to 0.30 at y = 0.07. With
        /// <paramref name="markings"/>, the paint is in the vertex colour (slot 2): hazard dashes round
        /// the rim and two white approach marks. The deck, which a building covers, is plain. No emission.
        /// 182 triangles (plus 14 with a bottom).
        /// </summary>
        private static void Foundation(MeshBuilder mb, float bottomY, float bottomR, bool markings, bool bottom)
        {
            int saved = mb.Slot;
            mb.Slot = SlotMetal;
            // One part (one hash and occlusion group) with the painted lines in it.
            mb.BeginPart();
            FoundationSide(mb, bottomY, bottomR, 0.04f, 0.47f, Metal);
            FoundationSide(mb, 0.04f, 0.47f, 0.05f, 0.46f, Metal);
            FoundationRing(mb, 0.05f, 0.43f, 0.46f, i => markings && i % 2 == 0 ? Hazard : Metal);
            FoundationRing(mb, 0.05f, 0.40f, 0.43f, i => Metal);
            FoundationRing(mb, 0.05f, 0.34f, 0.40f, i => markings && i % 7 == 3 ? MarkWhite : Metal);
            FoundationSide(mb, 0.05f, 0.34f, 0.07f, 0.30f, Metal);
            FoundationRing(mb, 0.07f, 0f, 0.30f, i => Metal);
            if (bottom) mb.Disc(new Vector3(0, bottomY, 0), Vector3.down, bottomR, FoundationSides, Metal, SlotMetal);
            mb.EndPart();
            mb.Slot = saved;
        }

        /// <summary>
        /// Landing pad that marks a facility site: the 14-sided bevelled foundation (base radius
        /// 0.50 on y = 0, top 0.46 at y = 0.05, deck 0.34 to 0.30 up to y = 0.07, where a building
        /// sits). A locked site has no slab, only four dim survey stakes inside radius 0.40, at most
        /// 0.12 high. Neither glows.
        /// </summary>
        public static Mesh Pad(bool locked) { return Pad(locked, false); }

        /// <summary>The pad at full or far detail (system view: 7 sides, about half the triangles).</summary>
        public static Mesh Pad(bool locked, bool far)
        {
            return CachedHull("pad:" + locked, StableSeed("pad"), 0.08f, true, mb =>
            {
                if (!locked) { Foundation(mb, 0f, 0.5f, true, false); return mb; }
                for (int k = 0; k < 4; k++)
                {
                    float a = Mathf.PI * 0.5f * k + Mathf.PI * 0.25f;
                    var p = new Vector3(Mathf.Cos(a) * 0.34f, 0, Mathf.Sin(a) * 0.34f);
                    Strut(mb, p + Vector3.down * 0.02f, p + Vector3.up * 0.09f, 0.02f, Composite, SlotDark);
                    SBox(mb, SlotDark, p + Vector3.up * 0.105f, new Vector3(0.03f, 0.03f, 0.03f), Hazard);
                }
                return mb;
            }, far);
        }

        /// <summary>
        /// Ring-station platform that carries one facility in orbit round a gas giant (v0.12.0). The
        /// deck top is at y = 0.07 like a pad's, so a facility model sits on it the same way; below
        /// hang a hub with an engine and a habitat ring on three spokes. Front is +Z.
        /// </summary>
        public static Mesh OrbitalPlatform() { return OrbitalPlatform(false); }

        /// <summary>The platform; a locked one has no markings, no lit windows and no running lights.</summary>
        public static Mesh OrbitalPlatform(bool locked) { return OrbitalPlatform(locked, false); }

        /// <summary>The platform at full or far detail (the system view).</summary>
        public static Mesh OrbitalPlatform(bool locked, bool far)
        {
            return CachedHull("platform:" + locked, StableSeed("platform"), 0.2f, false, mb =>
            {
                // Deck: the foundation on a straight-sided slab from y = -0.05, closed underneath.
                Foundation(mb, -0.05f, 0.5f, !locked, true);
                // Hub under the deck, with an engine bell and its glow at the bottom.
                mb.SmoothFrustum(new Vector3(0, -0.05f, 0), new Vector3(0, -0.30f, 0), 0.2f, 0.09f, 12, PaintBase, SlotPaint, false, true);
                mb.SmoothFrustum(new Vector3(0, -0.30f, 0), new Vector3(0, -0.34f, 0), 0.05f, 0.075f, 12, Metal, SlotMetal, false, false);
                if (locked) mb.Disc(new Vector3(0, -0.34f, 0), Vector3.down, 0.07f, 12, Composite, SlotDark);
                else mb.Disc(new Vector3(0, -0.34f, 0), Vector3.down, 0.07f, 12, AmberGlow, SlotLight);
                // Habitat ring on three spokes, with windows along the outside and running lights.
                const float ringR = 0.66f, ringY = -0.14f;
                mb.Torus(ringY, ringR, 0.05f, 16, 6, s => s == 0 && !locked ? (WindowWarm, SlotWindow) : s == 3 ? (Metal, SlotMetal) : (PaintBase, SlotPaint));
                for (int i = 0; i < 6; i++)
                {
                    float a = Mathf.PI * 2f * i / 6f;
                    var p = new Vector3(Mathf.Cos(a) * ringR, ringY + 0.06f, Mathf.Sin(a) * ringR);
                    if (locked) SBox(mb, SlotMetal, p, new Vector3(0.04f, 0.02f, 0.04f), Metal);
                    else if (i % 3 == 0) Blinker(mb, SlotStrobe, p, 0.035f, StrobeWhite, 0.5f + 0.1f * i);
                    else Blinker(mb, SlotNav, p, 0.035f, i < 3 ? NavGreen : NavRed, 0f);
                }
                for (int k = 0; k < 3; k++)
                {
                    float a = Mathf.PI * 2f * k / 3f + Mathf.PI / 6f;
                    var rim = new Vector3(Mathf.Cos(a) * (ringR - 0.04f), ringY, Mathf.Sin(a) * (ringR - 0.04f));
                    Strut(mb, new Vector3(Mathf.Cos(a) * 0.12f, ringY, Mathf.Sin(a) * 0.12f), rim, 0.022f);
                }
                // Two radiator fins on the sides.
                for (int x = -1; x <= 1; x += 2)
                    mb.BevelBox(new Vector3(x * 0.86f, ringY, 0), new Vector3(0.36f, 0.02f, 0.2f), Quaternion.identity, Radiator, SlotRadiator, 0.006f);
                return mb;
            }, far);
        }

        /// <summary>
        /// Visual tier of the command station by its level: 1 for levels 1-3, 2 for levels 4-6, 3 from
        /// level 7. Tiers 4 and 5 (v0.31.0) come only from the era drawn (WorldView.StationTierShown),
        /// never from the level, so the era's pull-back has something to reveal.
        /// </summary>
        public static int StationTier(int level)
        {
            return level >= 7 ? 3 : level >= 4 ? 2 : 1;
        }

        /// <summary>Tier 1 station; kept for callers that do not know the level.</summary>
        public static Mesh Station() { return Station(1); }

        /// <summary>The highest station tier (v0.31.0): tier 5, the Beacon era's station.</summary>
        public const int StationTierMax = 5;

        /// <summary>A lattice spoke: two rails and three diagonals in a vertical plane, from <paramref name="a"/> to <paramref name="b"/>.</summary>
        private static void Truss(MeshBuilder mb, Vector3 a, Vector3 b, float halfHeight)
        {
            Vector3 up = Vector3.up * halfHeight;
            Strut(mb, a + up, b + up, 0.02f);
            Strut(mb, a - up, b - up, 0.02f);
            for (int k = 0; k < 3; k++)
            {
                Vector3 p0 = Vector3.Lerp(a, b, k / 3f), p1 = Vector3.Lerp(a, b, (k + 1) / 3f);
                Strut(mb, p0 + (k % 2 == 0 ? up : -up), p1 + (k % 2 == 0 ? -up : up), 0.02f);
            }
        }

        /// <summary>
        /// A solar wing: a boom from <paramref name="root"/> along <paramref name="dir"/> for
        /// <paramref name="length"/>, carrying four solar panels (slot 4) of <paramref name="width"/>
        /// on metal backing, rolled by <paramref name="roll"/> about the boom.
        /// </summary>
        private static void SolarWing(MeshBuilder mb, Vector3 root, Vector3 dir, float start, float length, float width, Quaternion roll)
        {
            Strut(mb, root, root + dir * (start + length), 0.02f);
            const int panels = 4;
            float gap = 0.02f, step = length / panels;
            Quaternion frame = roll * Quaternion.LookRotation(dir, Vector3.up);
            for (int k = 0; k < panels; k++)
            {
                Vector3 c = root + dir * (start + step * (k + 0.5f));
                SBox(mb, SlotSolar, c + roll * Vector3.up * 0.006f, new Vector3(width, 0.012f, step - gap), frame, Solar);
                SBox(mb, SlotMetal, c - roll * Vector3.up * 0.006f, new Vector3(width + 0.02f, 0.008f, step - gap + 0.01f), frame, Metal);
            }
        }

        /// <summary>
        /// The command station, centred on the origin with its spine along Y. Each tier keeps the
        /// model of the one before and adds to it: tier 1 a smooth spine with window bands, a
        /// 24-segment habitat torus (windows along its outer face) on four truss spokes, bulkhead
        /// collars, radiators and two solar wings with nav lights; tier 2 a second torus on its own
        /// spokes, a second pair of solar wings and two docking arms; tier 3 two more docking arms,
        /// an antenna array, lit rings round the spine and blinking beacons on the outer torus.
        /// Everything stays within about 1.2 units of the spine (the wing tips, as before) so haulers
        /// holding near the station stay clear of it; the tier 3 whips reach 1.37 up, as before.
        /// v0.31.0, the eras: tier 4 (Citadel) adds an outer habitat torus at 1.18x the first one's
        /// radius, raised clear of it, on six truss spokes, and two more solar wings high on the
        /// diagonals; tier 5 (Beacon) adds the beacon mast with a ring of 12 lit windows and its
        /// beam, and three docking arms, one above and two below the plane the haulers hold in
        /// (never in it). Both keep within 1.2 units of the spine and under 6,000 triangles.
        /// </summary>
        public static Mesh Station(int tier)
        {
            tier = Mathf.Clamp(tier, 1, StationTierMax);
            return CachedHull("station:" + tier, StableSeed("station"), 0.22f, false, mb =>
            {
                System.Func<int, (Color col, int slot)> ringLook = s => s == 0 || s == 1 ? (WindowWarm, SlotWindow) : s == 4 ? (Metal, SlotMetal) : (PaintBase, SlotPaint);

                // Tier 1: spine, end cones, a mast with a strobe, the habitat torus on four truss
                // spokes, bulkhead collars, radiators and two solar wings.
                mb.SmoothFrustum(new Vector3(0, -0.45f, 0), new Vector3(0, 0.45f, 0), 0.22f, 0.22f, 16, PaintBase, SlotPaint, false, false);
                mb.SmoothFrustum(new Vector3(0, 0.45f, 0), new Vector3(0, 0.75f, 0), 0.22f, 0.06f, 16, Metal, SlotMetal, false, true);
                mb.SmoothFrustum(new Vector3(0, -0.45f, 0), new Vector3(0, -0.7f, 0), 0.22f, 0.10f, 16, Metal, SlotMetal, false, true);
                foreach (float y in new[] { 2f * ShipWindowRow, -4f * ShipWindowRow })   // one whole row each
                    mb.SmoothFrustum(new Vector3(0, y, 0), new Vector3(0, y + ShipWindowRow, 0), 0.224f, 0.224f, 16, WindowWarm, SlotWindow, false, false);
                mb.SmoothFrustum(new Vector3(0, -0.7f, 0), new Vector3(0, -0.76f, 0), 0.07f, 0.07f, 12, Composite, SlotDark, false, true);
                Strut(mb, new Vector3(0, 0.75f, 0), new Vector3(0, 1.05f, 0), 0.02f);
                Blinker(mb, SlotStrobe, new Vector3(0.035f, 1.0f, 0), 0.04f, StrobeWhite, 0.5f);
                mb.Torus(0f, 0.8f, 0.085f, 24, 8, ringLook);
                for (int i = 0; i < 8; i++)
                {
                    float a = Mathf.PI * 2f * i / 8f + Mathf.PI / 8f;
                    var c = new Vector3(Mathf.Cos(a) * 0.8f, 0, Mathf.Sin(a) * 0.8f);
                    var t = new Vector3(-Mathf.Sin(a), 0, Mathf.Cos(a));
                    mb.SmoothFrustum(c - t * 0.02f, c + t * 0.02f, 0.097f, 0.097f, 8, Metal, SlotMetal, true, true);
                }
                for (int i = 0; i < 4; i++)
                {
                    float a = Mathf.PI * 0.5f * i;
                    var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    Truss(mb, dir * 0.2f, dir * 0.72f, 0.035f);
                }
                for (int s = -1; s <= 1; s += 2)
                    mb.BevelBox(new Vector3(s * 0.31f, 0.27f, 0), new Vector3(0.18f, 0.16f, 0.02f), Quaternion.identity, Radiator, SlotRadiator, 0.005f);
                for (int s = -1; s <= 1; s += 2)
                {
                    var dir = new Vector3(0, 0, s);
                    SolarWing(mb, new Vector3(0, -0.15f, s * 0.2f), dir, 0.08f, 0.89f, 0.5f, Quaternion.Euler(0, 0, s * 18f));
                    Blinker(mb, SlotNav, new Vector3(0, -0.15f, s * 1.19f), 0.035f, s > 0 ? NavGreen : NavRed, 0f);
                }
                if (tier < 2) return mb;

                // Tier 2: a smaller second torus above the first, on truss spokes set between the
                // lower ones; a second pair of solar wings along X, below the rings, with strobes;
                // and two docking arms angled down from the lower cone, each ending in a lit collar.
                const float ring2Y = 0.34f, ring2R = 0.58f;
                mb.Torus(ring2Y, ring2R, 0.065f, 20, 8, ringLook);
                for (int i = 0; i < 5; i++)
                {
                    float a = Mathf.PI * 2f * i / 5f;
                    var c = new Vector3(Mathf.Cos(a) * ring2R, ring2Y, Mathf.Sin(a) * ring2R);
                    var t = new Vector3(-Mathf.Sin(a), 0, Mathf.Cos(a));
                    mb.SmoothFrustum(c - t * 0.018f, c + t * 0.018f, 0.076f, 0.076f, 8, Metal, SlotMetal, true, true);
                }
                for (int i = 0; i < 4; i++)
                {
                    float a = Mathf.PI * 0.5f * i + Mathf.PI * 0.25f;
                    var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    Truss(mb, dir * 0.2f + Vector3.up * ring2Y, dir * (ring2R - 0.06f) + Vector3.up * ring2Y, 0.025f);
                }
                for (int s = -1; s <= 1; s += 2)
                {
                    var dir = new Vector3(s, 0, 0);
                    Strut(mb, new Vector3(s * 0.2f, -0.34f, 0), new Vector3(s * 0.32f, -0.34f, 0), 0.025f);
                    SolarWing(mb, new Vector3(s * 0.2f, -0.34f, 0), dir, 0.12f, 0.85f, 0.44f, Quaternion.Euler(s * 14f, 0, 0));
                    Blinker(mb, SlotStrobe, new Vector3(s * 1.18f, -0.34f, 0), 0.035f, StrobeWhite, s > 0 ? 0.25f : 0.75f);
                }
                // Two opposite arms at tier 2 (45 and 225 degrees); tier 3 adds the other two.
                for (int i = 0; i < (tier == 2 ? 2 : 4); i++)
                    DockingArm(mb, Mathf.PI * (tier == 2 ? i : 0.5f * i) + Mathf.PI * 0.25f, tier);
                if (tier < 3) return mb;

                // Tier 3: an antenna array above the mast (a dish and two whips with strobes), lit
                // rings round the spine, and blinking beacons on the outer torus.
                mb.SmoothFrustum(new Vector3(0, 1.05f, 0), new Vector3(0, 1.12f, 0), 0.06f, 0.06f, 12, Metal, SlotMetal, true, true);
                var dishPos = new Vector3(0, 1.12f, 0);
                Vector3 aim = new Vector3(0.5f, 0.8f, 0.2f).normalized;
                mb.SmoothFrustum(dishPos, dishPos + aim * 0.07f, 0.03f, 0.17f, 16, PaintBase, SlotPaint, true, true);
                Strut(mb, dishPos + aim * 0.07f, dishPos + aim * 0.2f, 0.02f);
                SFrustum(mb, SlotLight, dishPos + aim * 0.2f, dishPos + aim * 0.25f, 0.025f, 0f, 4, CyanBright);
                for (int s = -1; s <= 1; s += 2)
                {
                    Strut(mb, new Vector3(s * 0.12f, 0.6f, 0), new Vector3(s * 0.12f, 1.32f, 0), 0.02f);
                    Blinker(mb, SlotStrobe, new Vector3(s * 0.12f, 1.34f, 0), 0.04f, StrobeWhite, s > 0 ? 0f : 0.5f);
                }
                BandWithLights(mb, new Vector3(0, 0.40f, 0), new Vector3(0, 0.43f, 0), 0.226f, 16, 6, CyanBright);
                BandWithLights(mb, new Vector3(0, -0.42f, 0), new Vector3(0, -0.39f, 0), 0.226f, 16, 6, CyanBright, 0.9f);
                for (int i = 0; i < 4; i++)
                {
                    float a = Mathf.PI * 0.5f * i + Mathf.PI / 12f;
                    Blinker(mb, SlotNav, new Vector3(Mathf.Cos(a) * 0.8f, 0.1f, Mathf.Sin(a) * 0.8f), 0.045f, AmberBright, 0.25f * i);
                }
                if (tier < 4) return mb;

                // Tier 4 (v0.31.0, the Citadel era): an outer habitat torus at 1.18x the first one's
                // radius (within the 1.2 hauler clearance at era scale 1.20), raised to y 0.17 so it
                // clears the first torus, on six truss spokes from the spine; and two more solar
                // wings high on the diagonals (45 and 225 degrees), clear of the whips on X.
                const float ring3Y = 0.17f, ring3R = 0.8f * 1.18f, ring3Tube = 0.06f;
                mb.Torus(ring3Y, ring3R, ring3Tube, 24, 6, ringLook);
                for (int i = 0; i < 6; i++)
                {
                    float a = Mathf.PI * 2f * i / 6f + Mathf.PI / 12f;
                    var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    Truss(mb, dir * 0.2f + Vector3.up * ring3Y, dir * (ring3R - ring3Tube * 0.6f) + Vector3.up * ring3Y, 0.022f);
                }
                for (int s = -1; s <= 1; s += 2)
                {
                    var dir = new Vector3(s, 0, s).normalized;
                    SolarWing(mb, dir * 0.11f + Vector3.up * 0.62f, dir, 0.08f, 0.82f, 0.38f, Quaternion.AngleAxis(s * 16f, dir));
                    Blinker(mb, SlotNav, dir * 1.04f + Vector3.up * 0.62f, 0.035f, s > 0 ? NavGreen : NavRed, 0.5f);
                }
                if (tier < 5) return mb;

                // Tier 5 (v0.31.0, the Beacon era): the beacon mast off the upper shoulder at 315
                // degrees (clear of the dish, the whips and the new wings) with a ring of 12 lit
                // windows (window slot) and a blinking crown, and its beam (a thin light cylinder,
                // slot 6) above it; three docking arms out of the haulers' holding plane: one above,
                // off the upper cone, and two below on a keel under the lower cone.
                var mast = new Vector3(0.18f, 0f, -0.18f);
                const float mastBase = 0.45f, mastTop = 1.95f, windowsY = 1.52f;
                mb.SmoothFrustum(mast + Vector3.up * mastBase, mast + Vector3.up * mastTop, 0.045f, 0.03f, 10, PaintBase, SlotPaint, false, true);
                mb.SmoothFrustum(mast + Vector3.up * (windowsY - 0.05f), mast + Vector3.up * (windowsY + 0.05f), 0.06f, 0.06f, 12, Metal, SlotMetal, true, true);
                mb.BeginPart();
                for (int i = 0; i < 12; i++)
                {
                    float a = Mathf.PI * 2f * i / 12f;
                    var n = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    SBox(mb, SlotWindow, mast + Vector3.up * windowsY + n * 0.061f, new Vector3(0.022f, 0.035f, 0.022f), Quaternion.LookRotation(n), WindowWarm);
                }
                mb.EndPart();
                Blinker(mb, SlotStrobe, mast + Vector3.up * (mastTop + 0.03f), 0.05f, StrobeWhite, 0.15f);
                SFrustum(mb, SlotLight, mast + Vector3.up * (mastTop + 0.06f), mast + Vector3.up * (mastTop + 0.72f), 0.014f, 0.006f, 6, CyanBright);
                DockingArmAt(mb, Mathf.PI * 0.75f, 0.55f, 0.14f, 0.46f);
                Strut(mb, new Vector3(0, -0.76f, 0), new Vector3(0, -1.0f, 0), 0.04f);
                mb.SmoothFrustum(new Vector3(0, -0.93f, 0), new Vector3(0, -1.0f, 0), 0.1f, 0.1f, 12, Metal, SlotMetal, true, true);
                DockingArmAt(mb, Mathf.PI * 0.5f, -0.965f, 0.09f, 0.44f);
                DockingArmAt(mb, Mathf.PI * 1.5f, -0.965f, 0.09f, 0.44f);
                return mb;
            });
        }

        /// <summary>
        /// A level docking arm (v0.31.0, station tier 5): a strut out along <paramref name="azimuth"/>
        /// at height <paramref name="y"/> from <paramref name="from"/> to <paramref name="reach"/>
        /// from the spine, a short tube and a dark collar rim with one small light on top.
        /// </summary>
        private static void DockingArmAt(MeshBuilder mb, float azimuth, float y, float from, float reach)
        {
            var dir = new Vector3(Mathf.Cos(azimuth), 0, Mathf.Sin(azimuth));
            Vector3 root = dir * from + Vector3.up * y, tip = dir * reach + Vector3.up * y;
            Strut(mb, root, tip, 0.03f);
            mb.SmoothFrustum(tip, tip + dir * 0.12f, 0.05f, 0.05f, 10, PaintBase, SlotPaint, true, false);
            mb.BeginPart();
            mb.SmoothFrustum(tip + dir * 0.12f, tip + dir * 0.14f, 0.065f, 0.065f, 10, Composite, SlotDark, false, true);
            SBox(mb, SlotLight, tip + dir * 0.13f + Vector3.up * 0.07f, new Vector3(0.03f, 0.03f, 0.03f), AmberBright);
            mb.EndPart();
        }

        /// <summary>A docking arm from the station's lower cone, out and down along an azimuth, with a lit collar.</summary>
        private static void DockingArm(MeshBuilder mb, float azimuth, int tier)
        {
            var dir = new Vector3(Mathf.Cos(azimuth), 0, Mathf.Sin(azimuth));
            Vector3 root = new Vector3(0, -0.55f, 0) + dir * 0.14f;
            Vector3 elbow = root + dir * 0.42f + Vector3.down * 0.12f;
            Vector3 tip = elbow + dir * 0.2f;
            Strut(mb, root, elbow, 0.035f);
            mb.SmoothFrustum(elbow, tip, 0.05f, 0.05f, 12, PaintBase, SlotPaint, true, false);
            mb.SmoothFrustum(tip, tip + dir * 0.06f, 0.075f, 0.075f, 12, Metal, SlotMetal, true, true);
            // The collar's rim: a dark ring with one small light on top.
            mb.BeginPart();
            mb.SmoothFrustum(tip + dir * 0.06f, tip + dir * 0.08f, 0.06f, 0.06f, 12, Composite, SlotDark, false, true);
            SBox(mb, SlotLight, tip + dir * 0.07f + Vector3.up * 0.065f, new Vector3(0.03f, 0.03f, 0.03f), tier >= 3 ? AmberBright : AmberGlow);
            mb.EndPart();
        }

        // ------------------------------------------------------------------ crate stacks (v0.31.0, Audit 9)

        /// <summary>Crates a full stack holds: one per tenth of the storage it stands for (WorldView.Growth).</summary>
        public const int CrateStackMax = 10;

        /// <summary>
        /// Where each crate of a stack stands: a pallet of 2 x 3 on the ground, then 2 x 2 on top,
        /// so the stack grows in footprint first and then in height. (x, z, layer.)
        /// </summary>
        private static readonly Vector3[] CrateSpots =
        {
            new Vector3(-0.12f, 0f, -0.24f), new Vector3(0.12f, 0f, -0.24f), new Vector3(-0.12f, 0f, 0f),
            new Vector3(0.12f, 0f, 0f), new Vector3(-0.12f, 0f, 0.24f), new Vector3(0.12f, 0f, 0.24f),
            new Vector3(-0.12f, 1f, -0.12f), new Vector3(0.12f, 1f, -0.12f), new Vector3(-0.12f, 1f, 0.12f), new Vector3(0.12f, 1f, 0.12f),
        };

        /// <summary>
        /// A stack of <paramref name="crates"/> (1-10) cargo crates on a metal pallet, base on y = 0,
        /// about 0.5 x 0.7 units: one combined static mesh per count (cached as "crates:" + count),
        /// so a pad's stack is one draw in the hull material it already uses. Crates take paint A or
        /// B by a fixed hash, with a dark band; 0 crates is an empty mesh never drawn. Full detail
        /// 44 x 11 = 484 triangles at most; far detail 132.
        /// </summary>
        public static Mesh CrateStack(int crates, bool far)
        {
            crates = Mathf.Clamp(crates, 0, CrateStackMax);
            return CachedHull("crates:" + crates, StableSeed("crates"), 0.12f, true, mb =>
            {
                if (crates == 0) return mb;
                const float size = 0.2f, pallet = 0.04f;
                BBox(mb, new Vector3(0f, pallet * 0.5f, 0f), new Vector3(0.52f, pallet, 0.76f), Metal, SlotMetal);
                for (int i = 0; i < crates; i++)
                {
                    Vector3 spot = CrateSpots[i];
                    float y = pallet + size * (spot.y + 0.5f);
                    mb.Phase(i % 3 == 1 ? 0.85f : 0.2f + 0.05f * i);
                    BBox(mb, new Vector3(spot.x, y, spot.z), new Vector3(size, size * 0.96f, size), PaintBase, SlotPaint);
                }
                return mb;
            }, far);
        }

        /// <summary>
        /// Light scaffold drawn round the station while it is upgrading: a cage of hazard-painted
        /// posts and rails around the spine, inside the habitat ring, with warning lights. Same frame as Station().
        /// </summary>
        public static Mesh StationScaffold()
        {
            return Cached("station-scaffold", mb =>
            {
                const float r = 0.36f, bottom = -0.62f, top = 0.86f;
                var corners = new Vector3[8];
                for (int i = 0; i < 8; i++)
                {
                    float a = Mathf.PI * 2f * (i + 0.5f) / 8f;
                    corners[i] = new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
                }
                for (int i = 0; i < 8; i += 2) Strut(mb, corners[i] + Vector3.up * bottom, corners[i] + Vector3.up * top, 0.02f, Hazard, SlotDark);
                foreach (float y in new[] { -0.5f, 0.55f, top })
                    for (int i = 0; i < 8; i++)
                        Strut(mb, corners[i] + Vector3.up * y, corners[(i + 1) % 8] + Vector3.up * y, 0.02f, Hazard, SlotDark);
                Blinker(mb, SlotNav, corners[0] + Vector3.up * (top + 0.04f), 0.06f, AmberBright, 0f);
                Blinker(mb, SlotNav, corners[4] + Vector3.up * (top + 0.04f), 0.06f, AmberBright, 0.5f);
                SBox(mb, SlotLight, corners[2] + Vector3.up * (bottom - 0.03f), new Vector3(0.05f, 0.05f, 0.05f), AmberGlow);
                return mb;
            });
        }

        /// <summary>
        /// Ship meshes point along +Z. Each ends in engine bells whose glowing nozzle discs (slot 6)
        /// sit exactly on the nozzle exits: Scout (0, 0, -0.45) r 0.09; Hauler (±0.10, 0, -0.60)
        /// r 0.05; Research (0, 0, -0.52) r 0.07. Red nav light to port (-X), green to starboard.
        /// </summary>
        public static Mesh Ship(ShipRole role) { return Ship(role, false); }

        /// <summary>
        /// A ship at full or far detail (a ship tens of pixels long in the system view): the same
        /// parts with plain boxes for bevelled ones and round parts at half the sides.
        /// </summary>
        public static Mesh Ship(ShipRole role, bool far)
        {
            return CachedHull("ship:" + role, StableSeed("ship:" + role), 0.15f, false, mb =>
            {
                mb.FarDropsParts = false;
                if (role == ShipRole.Scout) BuildScout(mb);
                else if (role == ShipRole.Research) BuildResearchVessel(mb);
                else BuildHauler(mb);
                return mb;
            }, far);
        }

        /// <summary>An engine bell from its throat to the nozzle exit, closed by a glowing nozzle disc facing aft.</summary>
        private static void EngineBell(MeshBuilder mb, Vector3 throat, Vector3 exit, float throatR, float exitR, Color glow)
        {
            mb.SmoothFrustum(throat, exit, throatR, exitR, 12, Metal, SlotMetal, false, false);
            mb.Disc(exit, exit - throat, exitR * 0.94f, 12, glow, SlotLight);
        }

        private static void BuildScout(MeshBuilder mb)
        {
            // Fuselage and nose, a canopy, swept wings with radiator panels and wing-tip nav lights,
            // side intakes, a dorsal fin with a strobe, and one engine.
            mb.SmoothFrustum(new Vector3(0, 0, -0.35f), new Vector3(0, 0, 0.25f), 0.16f, 0.12f, 12, PaintBase, SlotPaint, true, false);
            mb.SmoothFrustum(new Vector3(0, 0, 0.25f), new Vector3(0, 0, 0.72f), 0.12f, 0.0f, 12, PaintBase, SlotPaint, false, false);
            mb.BevelBox(new Vector3(0, 0.095f, 0.18f), new Vector3(0.12f, 0.07f, 0.24f), Quaternion.identity, WindowWarm, SlotWindow, 0.02f);   // sides: one row's panes and its frame
            for (int s = -1; s <= 1; s += 2)
            {
                var rot = Quaternion.Euler(0, -18f * s, -8f * s);
                var wing = new Vector3(0.30f * s, -0.02f, -0.18f);
                mb.BevelBox(wing, new Vector3(0.42f, 0.03f, 0.30f), rot, PaintBase, SlotPaint, 0.01f);
                SBox(mb, SlotRadiator, wing + rot * new Vector3(0, 0.017f, -0.02f), new Vector3(0.28f, 0.006f, 0.16f), rot, Radiator);
                Blinker(mb, SlotNav, wing + rot * new Vector3(0.215f * s, 0, -0.06f), 0.03f, s > 0 ? NavGreen : NavRed, 0f);
                mb.BevelBox(new Vector3(0.12f * s, -0.05f, 0.0f), new Vector3(0.06f, 0.06f, 0.18f), Quaternion.identity, Composite, SlotDark, 0.012f);
            }
            mb.BevelBox(new Vector3(0, 0.19f, -0.26f), new Vector3(0.03f, 0.1f, 0.14f), Quaternion.identity, PaintBase, SlotPaint, 0.006f);
            Blinker(mb, SlotStrobe, new Vector3(0, 0.25f, -0.29f), 0.025f, StrobeWhite, 0.5f);
            mb.SmoothFrustum(new Vector3(0, 0, -0.35f), new Vector3(0, 0, -0.38f), 0.13f, 0.10f, 12, Metal, SlotMetal, false, true);
            EngineBell(mb, new Vector3(0, 0, -0.38f), new Vector3(0, 0, -0.45f), 0.06f, 0.09f, CyanGlow);
        }

        private static void BuildHauler(MeshBuilder mb)
        {
            // Cab with a window band, a spine carrying six bevelled containers (paint A or B each), an
            // engine block with radiator panels, two engines, nav lights and a strobe on the cab.
            mb.BevelBox(new Vector3(0, 0, 0.42f), new Vector3(0.30f, 0.24f, 0.30f), Quaternion.identity, PaintBase, SlotPaint, 0.03f);
            SBox(mb, SlotWindow, new Vector3(0, 0.5f * ShipWindowRow, 0.575f), new Vector3(0.24f, ShipWindowRow, 0.03f), WindowWarm);   // one whole row
            SBox(mb, SlotMetal, new Vector3(0, 0, 0), new Vector3(0.14f, 0.14f, 0.62f), Metal);   // mostly hidden between the containers
            // Container hashes are chosen, not seeded, so two of the six always take the second paint.
            float[] containerHash = { 0.21f, 0.83f, 0.47f, 0.09f, 0.91f, 0.36f };
            for (int i = 0; i < 3; i++)
            {
                float z = 0.2f - i * 0.22f;
                mb.Phase(containerHash[i * 2]);
                mb.BevelBox(new Vector3(0.19f, 0, z), new Vector3(0.22f, 0.26f, 0.19f), Quaternion.identity, PaintBase, SlotPaint, 0.02f);
                mb.Phase(containerHash[i * 2 + 1]);
                mb.BevelBox(new Vector3(-0.19f, 0, z), new Vector3(0.22f, 0.26f, 0.19f), Quaternion.identity, PaintBase, SlotPaint, 0.02f);
            }
            mb.BevelBox(new Vector3(0, 0, -0.42f), new Vector3(0.36f, 0.28f, 0.2f), Quaternion.identity, Metal, SlotMetal, 0.025f);
            for (int s = -1; s <= 1; s += 2)
            {
                Strut(mb, new Vector3(0.17f * s, 0.08f, -0.42f), new Vector3(0.2f * s, 0.08f, -0.42f), 0.02f);
                SBox(mb, SlotRadiator, new Vector3(0.29f * s, 0.08f, -0.42f), new Vector3(0.18f, 0.014f, 0.16f), Radiator);
                mb.SmoothFrustum(new Vector3(0.1f * s, 0, -0.52f), new Vector3(0.1f * s, 0, -0.535f), 0.065f, 0.065f, 10, Composite, SlotDark, false, true);
                EngineBell(mb, new Vector3(0.1f * s, 0, -0.535f), new Vector3(0.1f * s, 0, -0.60f), 0.035f, 0.05f, AmberGlow);
                Blinker(mb, SlotNav, new Vector3(0.305f * s, 0.1f, 0.2f), 0.025f, s > 0 ? NavGreen : NavRed, 0f);
            }
            Blinker(mb, SlotStrobe, new Vector3(0, 0.135f, 0.42f), 0.025f, StrobeWhite, 0.5f);
        }

        /// <summary>
        /// The research vessel: a long science hull pointing along +Z, a sensor dish on a mast, a
        /// glowing violet sensor ring round the middle, side pods and one engine with a violet glow.
        /// </summary>
        private static void BuildResearchVessel(MeshBuilder mb)
        {
            Color violetGlow = Hex("#c2a8ff", 1f);
            mb.SmoothFrustum(new Vector3(0, 0, -0.42f), new Vector3(0, 0, 0.32f), 0.13f, 0.13f, 12, PaintBase, SlotPaint, true, false);
            mb.SmoothFrustum(new Vector3(0, 0, 0.32f), new Vector3(0, 0, 0.62f), 0.13f, 0.05f, 12, PaintBase, SlotPaint, false, true);
            mb.BevelBox(new Vector3(0, 0.095f, 0.38f), new Vector3(0.1f, 0.06f, 0.16f), Quaternion.identity, WindowWarm, SlotWindow, 0.015f);
            // Sensor ring round the hull on four struts.
            const int sections = 10;
            mb.BeginPart();
            for (int i = 0; i < sections; i++)
            {
                float a0 = Mathf.PI * 2f * i / sections, a1 = Mathf.PI * 2f * (i + 1) / sections;
                Vector3 p0 = new Vector3(Mathf.Cos(a0) * 0.3f, Mathf.Sin(a0) * 0.3f, 0.02f), p1 = new Vector3(Mathf.Cos(a1) * 0.3f, Mathf.Sin(a1) * 0.3f, 0.02f);
                SFrustum(mb, SlotDark, p0, p1, 0.022f, 0.022f, 4, Composite);
                // A small violet light at every other joint, not a glowing hoop.
                if (i % 2 == 0) SBox(mb, SlotLight, p0 * 1.04f, new Vector3(0.03f, 0.03f, 0.03f), violetGlow);
            }
            mb.EndPart();
            for (int i = 0; i < 4; i++)
            {
                float a = Mathf.PI * 0.5f * i + Mathf.PI * 0.25f;
                Strut(mb, new Vector3(Mathf.Cos(a) * 0.12f, Mathf.Sin(a) * 0.12f, 0.02f), new Vector3(Mathf.Cos(a) * 0.29f, Mathf.Sin(a) * 0.29f, 0.02f), 0.02f);
            }
            // Mast and dish on top, facing forward, with a strobe on the mast.
            Strut(mb, new Vector3(0, 0.12f, -0.18f), new Vector3(0, 0.34f, -0.18f), 0.02f);
            mb.SmoothFrustum(new Vector3(0, 0.36f, -0.24f), new Vector3(0, 0.36f, -0.12f), 0.02f, 0.16f, 12, PaintBase, SlotPaint, true, true);
            SBox(mb, SlotLight, new Vector3(0, 0.36f, -0.1f), new Vector3(0.04f, 0.04f, 0.04f), violetGlow);
            Blinker(mb, SlotStrobe, new Vector3(0, 0.26f, -0.18f), 0.03f, StrobeWhite, 0.5f);
            // Side pods with nav lights, and the engine.
            for (int s = -1; s <= 1; s += 2)
            {
                mb.BevelBox(new Vector3(0.17f * s, -0.05f, -0.2f), new Vector3(0.08f, 0.08f, 0.3f), Quaternion.identity, PaintBase, SlotPaint, 0.015f);
                Blinker(mb, SlotNav, new Vector3(0.217f * s, -0.05f, -0.1f), 0.02f, s > 0 ? NavGreen : NavRed, 0f);
            }
            EngineBell(mb, new Vector3(0, 0, -0.42f), new Vector3(0, 0, -0.52f), 0.05f, 0.07f, violetGlow);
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

        /// <summary>Muted ochre for the landmarks' amber parts on the hull path: a painted marking, not a yellow block.</summary>
        private static readonly Color MegaOchre = Hex("#a9813f");

        /// <summary>
        /// The landmarks' palette in hull slots (tune 1; LongOrbit/Toon's hull path, set on the
        /// megaproject material in WorldView.Mega): white hull is painted (the station's paint, a
        /// quarter of the parts the second one), steel and dark hull are bare metal, amber a
        /// painted marking, and anything with an emission mask a steady light. On the fallback
        /// look the slot is ignored and the colours are the ones the landmarks always had, but amber.
        /// </summary>
        private static (Color col, int slot) MegaLook(Color c)
        {
            if (c.a > 0.001f) return (c, SlotLight);
            if (c == Hull) return (PaintBase, SlotPaint);
            if (c == Amber) return (MegaOchre, SlotDark);
            return (c, SlotMetal);
        }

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
            string key = "mega:" + id + ":" + stages;
            Mesh cached;
            if (Cache.TryGetValue(key, out cached)) return cached;
            // Seeded part hashes (a quarter of the hull parts take the second paint) and the hull
            // slots from the palette (MegaLook); no occlusion bake, so a new stage costs no long frame.
            var builder = new MeshBuilder(StableSeed("mega:" + id)) { Look = MegaLook };
            return CachedBuilt(key, builder, mb =>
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

        // ------------------------------------------------------------------ anomalies (v0.19.0)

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
