// LongOrbitPlanetBake.shader: the per-world surface cube, baked once on the GPU by PlanetBaker
// (Client/PlanetBaker.cs) through CubeBake.RenderFace, one face per draw, and read by the planet
// frame shader (LongOrbitPlanet.shader) with normalize(dirOS).
//
// INPUTS (the only two, set per bake on one shared material):
//   _BkType  (float)(int)BodyType: Unknown 0, Rocky 1, Desert 2, Frozen 3, Ocean 4, Volcanic 5, GasGiant 6
//   _BkSeed  xyz: the world's noise-space offset (0..1500), w: a hash in 0..1 (PlanetBaker.BakeSeed)
// Every other number (frequencies, octave counts, warp, crater and storm placement, band layout,
// cloud systems) is hashed from _BkSeed in here, so one (_BkType, _BkSeed) always bakes the same
// bytes. The seed is folded into the integer lattice hash rather than added to the noise
// coordinates, so the coordinates stay small (|p| < ~250) and every octave keeps full precision.
//
// OUTPUT (linear ARGB32, every channel 0..1), the contract with the frame shader:
//   Terrain types (all but GasGiant)
//     R  height, equalised: the share of the sphere with R < h is about h (see BkEqualise), so a sea
//        level of h floods about h of the surface. Water is R < _SeaLevel (frame side).
//     G  moisture, mean about 0.5 (temperature jitter for the biome LUT).
//     B  feature code. Rocky, Unknown, Frozen, Desert, Ocean: 0.5 = none, below 0.5 crater floors,
//        shadowed walls and (Frozen) crevasses, above 0.5 rims, ejecta and rays. Ocean stays 0.5.
//        Volcanic: 0 cold crust (exactly 0 away from seams), 1 the centre of a molten seam or lava
//        river (read as the blackbody ramp).
//     A  cloud cover: Desert a thin haze, Volcanic ash plumes, Ocean the most. Rocky has a field
//        too, which the frame shows only once terraforming brings air (_Cloud.y, 0 until then).
//   GasGiant
//     R  band value (biome LUT x), G shade/turbulence (0.5 neutral), B storm intensity, A exactly 0.
//
// COST: no derivatives except one fwidth at the top. Every fractal sum fades each octave to nothing
// as it nears the texel size (BkFade), so a 64 or 128 face computes only the coarse octaves and a
// 512 face the rest: the small cube is a blurred copy of the hero cube, and the swap sharpens
// rather than pops. Worst paths at 512 (Ocean, Unknown, Rocky, Volcanic): about 49 simplex
// evaluations a texel (tune1 added 4 to the clouds and 3 to the lava mask), plus the crater stamps
// or the two 27-cell cellular passes.
// No keywords, no branch on quality: Low quality only halves the face size.
Shader "Hidden/LongOrbit/PlanetBake"
{
    Properties
    {
        _BkType ("Body Type (BodyType as a float)", Float) = 0
        _BkSeed ("Seed: noise offset xyz, hash w", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }

        Pass
        {
            Name "PlanetBake"
            Cull Off
            ZWrite Off
            ZTest Always

            HLSLPROGRAM
            #pragma target 3.5
            #include "../LongOrbitCubeBake.hlsl"
            #pragma vertex LOCubeBakeVert
            #pragma fragment frag

            #ifndef CBUFFER_START
            #define CBUFFER_START(name) cbuffer name {
            #define CBUFFER_END };
            #endif

            CBUFFER_START(UnityPerMaterial)
                float _BkType;
                float4 _BkSeed;
            CBUFFER_END

            // ---------------------------------------------------------------- hashing

            // PCG3D (Jarzynski and Olano 2020): three well-mixed 32-bit outputs from three inputs.
            uint3 BkPcg(uint3 v)
            {
                v = v * 1664525u + 1013904223u;
                v.x += v.y * v.z; v.y += v.z * v.x; v.z += v.x * v.y;
                v ^= v >> 16u;
                v.x += v.y * v.z; v.y += v.z * v.x; v.z += v.x * v.y;
                return v;
            }

            // The world key, hashed from all four seed components once per pixel (frag).
            static uint3 gKey;
            // Angular size of one texel of the face being baked (from fwidth, taken once at the top).
            static float gPx;

            // 24-bit unsigned float in 0..1 from the high bits.
            float BkU(uint h) { return float(h >> 8u) * (1.0 / 16777216.0); }

            // The i-th seeded parameter of this world, 0..1.
            float BkRand(uint i)
            {
                return BkU(BkPcg(gKey + uint3(i, i * 0x9E37u + 0x51u, 0xB5297A4Du)).x);
            }
            float3 BkRand3(uint i)
            {
                uint3 h = BkPcg(gKey + uint3(i, i * 0x9E37u + 0x51u, 0x68E31DA4u));
                return float3(BkU(h.x), BkU(h.y), BkU(h.z));
            }

            // A field salt: every noise field of the world gets its own lattice hash.
            uint3 BkSalt(uint field) { return gKey + uint3(field * 0x27D4EB2Du, field * 0x165667B1u, field); }

            // A seeded unit direction, uniform on the sphere.
            float3 BkDirection(float2 u)
            {
                float z = u.x * 2.0 - 1.0;
                float a = u.y * 6.2831853;
                float r = sqrt(saturate(1.0 - z * z));
                return float3(r * cos(a), z, r * sin(a));
            }

            // Rotates v about the unit axis k by angle a (Rodrigues).
            float3 BkRotate(float3 v, float3 k, float a)
            {
                float c = cos(a), s = sin(a);
                return v * c + cross(k, v) * s + k * (dot(k, v) * (1.0 - c));
            }

            // ---------------------------------------------------------------- noise

            // Lattice gradient: a hashed unit vector.
            float3 BkGrad(int3 c, uint3 salt)
            {
                uint3 h = BkPcg(uint3(c) + salt);
                float3 g = float3(h >> 22u) - 511.5;
                return g * rsqrt(max(dot(g, g), 1.0));
            }

            // 3D simplex gradient noise with its analytic gradient: (value, d/dx, d/dy, d/dz).
            // Kernel radius^2 0.5 (continuous across simplex edges, unlike 0.6). The value spans about
            // -1..1 with a standard deviation of about 0.39.
            float4 BkNoise(float3 p, uint3 salt)
            {
                float3 s = floor(p + dot(p, float3(1.0 / 3.0, 1.0 / 3.0, 1.0 / 3.0)));
                float3 x0 = p - s + dot(s, float3(1.0 / 6.0, 1.0 / 6.0, 1.0 / 6.0));
                float3 g = step(x0.yzx, x0);
                float3 l = 1.0 - g;
                float3 i1 = min(g, l.zxy);
                float3 i2 = max(g, l.zxy);
                float3 x1 = x0 - i1 + (1.0 / 6.0);
                float3 x2 = x0 - i2 + (1.0 / 3.0);
                float3 x3 = x0 - 0.5;
                int3 c = int3(s);
                float3 g0 = BkGrad(c, salt);
                float3 g1 = BkGrad(c + int3(i1), salt);
                float3 g2 = BkGrad(c + int3(i2), salt);
                float3 g3 = BkGrad(c + int3(1, 1, 1), salt);
                float4 t = max(0.5 - float4(dot(x0, x0), dot(x1, x1), dot(x2, x2), dot(x3, x3)), 0.0);
                float4 t2 = t * t;
                float4 t4 = t2 * t2;
                float4 gx = float4(dot(g0, x0), dot(g1, x1), dot(g2, x2), dot(g3, x3));
                float4 k = -8.0 * t2 * t * gx;
                float3 d = k.x * x0 + k.y * x1 + k.z * x2 + k.w * x3
                         + t4.x * g0 + t4.y * g1 + t4.z * g2 + t4.w * g3;
                return float4(dot(t4, gx), d) * 108.0;
            }

            // Octave weight: 1 while a frequency (cycles per unit of the sphere) spans 5+ texels,
            // 0 by 2.5 texels, where it would only alias.
            float BkFade(float freq) { return saturate(2.0 - 5.0 * freq * gPx); }

            // Fractal sum normalised to a standard deviation of about 0.39 (one octave's), so the
            // seeded octave count and gain do not change its spread. Lacunarity 2.03, each octave on
            // its own lattice hash. Returns (value, flow gradient): the gradient is each octave's
            // noise-space gradient weighted by its amplitude only (not by its frequency), so the
            // coarse octaves dominate it and it follows the large-scale slope. A direction for
            // downhill flow, not the true slope of the value.
            float4 BkFbm(float3 x, float freq, int octaves, float gain, uint3 salt)
            {
                float4 sum = float4(0.0, 0.0, 0.0, 0.0);
                float amp = 1.0;
                float norm = 0.0;
                [loop] for (int o = 0; o < octaves; o++)
                {
                    float w = BkFade(freq);
                    norm += amp * amp;
                    if (w > 0.0)
                    {
                        float4 n = BkNoise(x * freq, salt + uint3(o * 0x3C6EF372u, o, o * 0x9E37u));
                        sum += n * (amp * w);
                    }
                    freq *= 2.03;
                    amp *= gain;
                }
                return sum * rsqrt(max(norm, 1e-4));
            }

            // Billow sum (|noise|) over the sum of the amplitudes, so 0..~1 with a median of about
            // 0.14: puffy rounded blobs with creased valleys.
            float BkBillow(float3 x, float freq, int octaves, uint3 salt)
            {
                float sum = 0.0, amp = 1.0;
                float norm = 2.0 - 2.0 * exp2(-(float)octaves);   // 1 + 1/2 + ... for every octave, faded or not
                [loop] for (int o = 0; o < octaves; o++)
                {
                    float w = BkFade(freq);
                    if (w <= 0.0) break;
                    sum += abs(BkNoise(x * freq, salt + uint3(o * 0x3C6EF372u, o, o)).x) * amp * w;
                    freq *= 2.03;
                    amp *= 0.5;
                }
                return sum / norm;
            }

            // Ridged multifractal (Musgrave) with slope damping. Each octave is the squared ridge
            // 1-|n|, weighted by the octave before (sharp crests, smooth valleys) and divided by
            // 1 + the slope accumulated so far, so steep flanks stay smooth and the fine detail
            // gathers on crests and in valleys: an eroded look (after Quilez). About 0..0.7.
            float BkRidged(float3 dir, float freq, int octaves, float damping, uint3 salt)
            {
                float sum = 0.0, amp = 0.5, prev = 1.0;
                float3 slope = float3(0.0, 0.0, 0.0);
                [loop] for (int o = 0; o < octaves; o++)
                {
                    float w = BkFade(freq);
                    if (w <= 0.0) break;
                    float4 n = BkNoise(dir * freq, salt + uint3(o * 0x3C6EF372u, o, o * 0x2545Fu));
                    float3 gt = n.yzw - dir * dot(n.yzw, dir);
                    float r = 1.0 - abs(n.x);
                    float ridge = r * r;
                    slope += gt * (r * (n.x < 0.0 ? 1.0 : -1.0) * amp * 2.0);
                    sum += ridge * amp * prev * w / (1.0 + damping * dot(slope, slope));
                    prev = saturate(ridge * 1.6);
                    freq *= 2.0;
                    amp *= 0.5;
                }
                return sum;
            }

            // ---------------------------------------------------------------- equalisation

            // THE REMAP CURVE. kCq holds the continent field C (BkFbm of the warped direction,
            // normalised, nearly Gaussian with a standard deviation of 0.39) at shares 0.002, 0.1,
            // 0.2 ... 0.9, 0.998 of the sphere. It was measured with a float32 port of this file over
            // 30 worlds (PlanetBaker.BakeSeed of 1 + 7919 i, plus small, mid and very large seeds),
            // 30 000 uniform sphere directions each, at the 512-face footprint. BkEqualise is the
            // piecewise-linear curve through (kCq[i], share), clamped beyond the ends, so the
            // equalised field is the share of the sphere below C. The relief added after it
            // (mountains centred on their mean and scaled by the headroom, craters, crevasses,
            // seams, terraces) is small or roughly zero-mean, so the final R keeps the contract:
            // measured over 18 worlds per type at the 512, 128 and 64 face footprints, the share
            // with R < h stays within 0.013 of h on average and within 0.08 of h for the worst
            // world, at every h from 0.1 to 0.9 (including the driver's sea levels 0.36, 0.38,
            // 0.40 and 0.56). The per-world spread
            // comes from the continents' low frequencies and is part of the variety.
            static const float kCq[11] = { -1.0079, -0.5114, -0.3283, -0.1995, -0.093, 0.003, 0.0995, 0.2042, 0.3285, 0.5077, 1.0104 };

            float BkEqualise(float c)
            {
                float r = 0.0;
                [unroll] for (int i = 0; i < 10; i++)
                    r += saturate((c - kCq[i]) / (kCq[i + 1] - kCq[i]));
                return r * 0.1;
            }

            // ---------------------------------------------------------------- per-type constants

            // Index by type (0 Unknown, 1 Rocky, 2 Desert, 3 Frozen, 4 Ocean, 5 Volcanic).
            // Mountains rise only on land above the reference level, set at or just above the sea
            // levels the driver uses, so shores are not pushed above their water.
            static const float kSeaRef[6]      = { 0.45, 0.42, 0.38, 0.40, 0.58, 0.30 };
            static const float kMountains[6]   = { 0.22, 0.15, 0.22, 0.20, 0.30, 0.30 };
            static const float kContGain[6]    = { 0.45, 0.38, 0.45, 0.45, 0.47, 0.45 };  // Rocky: smoother basins, craters on top
            static const float kWarp[6]        = { 0.8, 0.5, 1.0, 0.8, 1.0, 1.0 };
            static const float kBigCraters[6]  = { 8.0, 14.0, 3.0, 6.0, 0.0, 0.0 };     // seeded +-30%
            static const float kSmallCrater[6] = { 0.30, 0.50, 0.06, 0.22, 0.0, 0.0 };  // share of cells holding one
            static const float kCraterDepth[6] = { 1.6, 2.4, 0.6, 0.7, 0.0, 0.0 };      // Desert and Frozen: eroded, relaxed
            static const float kRays[6]        = { 0.6, 1.0, 0.0, 0.3, 0.0, 0.0 };

            // ---------------------------------------------------------------- craters

            // One crater at distance d (in radii) from its centre, added to the height h and the
            // feature code. Profile: a flat floor at -depth out to 0.4 of the radius, a wall rising
            // to the rim crest at d = 1 (0.3 x depth above the plain), and an ejecta blanket falling
            // as d^-3 and gone by d = 2. 'fresh' (0..1) scales the albedo contrast (old craters fade).
            void BkCraterStamp(float d, float depth, float fresh, inout float h, inout float code)
            {
                float wall = smoothstep(0.4, 1.0, d);
                float hIn = -1.0 + 1.3 * wall * wall;
                float id = 1.0 / max(d, 1.0);
                float hOut = 0.3 * id * id * id * (1.0 - smoothstep(1.4, 2.0, d));
                h += (d < 1.0 ? hIn : hOut) * depth;
                float rimBand = (d - 1.0) / 0.16;
                code -= 0.2 * (1.0 - smoothstep(0.35, 0.75, d)) * (0.5 + 0.5 * fresh);
                code -= 0.12 * smoothstep(0.45, 0.8, d) * (1.0 - smoothstep(0.8, 0.97, d));   // inner wall in shade
                code += 0.24 * exp(-rimBand * rimBand) * (0.5 + 0.5 * fresh);
                code += 0.14 * fresh * saturate(d - 1.0) * (1.0 - smoothstep(1.2, 2.0, d)) * 2.0;
            }

            // Large craters: a seeded list of directions with power-law radii (0.04-0.24 rad), so
            // their rays can reach far past the crater. Fresh ones throw bright rays.
            void BkBigCraters(float3 dir, int type, inout float h, inout float code)
            {
                float countF = kBigCraters[type] * lerp(0.7, 1.3, BkRand(40u));
                int count = (int)countF;
                float rays = kRays[type];
                float depthK = kCraterDepth[type] * 0.22;
                [loop] for (int k = 0; k < count; k++)
                {
                    float3 u = BkRand3(100u + (uint)k);
                    float3 c = BkDirection(u.xy);
                    // Power law: N(>r) ~ r^-2 between 0.04 and 0.24 rad.
                    float rad = 0.04 * rsqrt(lerp(1.0, 0.0278, u.z));
                    float fresh = BkRand(200u + (uint)k);
                    float3 off = dir - c;
                    float d = length(off) / rad;
                    float reach = rays > 0.0 && fresh > 0.55 ? 5.0 : 2.0;
                    [branch] if (d < reach)
                    {
                        BkCraterStamp(d, depthK * exp2(0.6 * log2(rad)), fresh, h, code);
                        [branch] if (reach > 2.0 && d > 0.9)
                        {
                            // Rays: a noise round the crater's centre, sharpened into thin streaks.
                            float3 t = off - c * dot(off, c);
                            float3 around = t * rsqrt(max(dot(t, t), 1e-8));
                            float n = BkNoise(around * 5.0 + c * 3.0, BkSalt(300u + (uint)k)).x;
                            float streak = 1.0 - saturate(abs(n) * 3.0);
                            streak *= streak * streak;
                            float fall = saturate((d - 0.9) * 4.0) * (1.0 - smoothstep(2.0, 5.0, d)) * (1.6 / d);
                            code += 0.32 * rays * (fresh - 0.55) * 2.2 * streak * fall;
                        }
                    }
                }
            }

            // Small craters: one candidate per cell at 5 doubling scales (6 to 96 cells per unit),
            // so their count grows 4x per halving of size, a power law. The centre sits in the
            // middle 0.4 of its cell and the stamp (radius at most 0.19 cell, reach 2 radii) never
            // leaves it, so no neighbour search is needed; the distance is measured in 3D, so a
            // centre off the sphere gives a smaller circle (free size variety). Scales too small
            // for the face (radius under 1.5 texels) are skipped.
            void BkSmallCraters(float3 dir, int type, inout float h, inout float code)
            {
                float share = kSmallCrater[type] * lerp(0.7, 1.3, BkRand(41u));
                float depthK = kCraterDepth[type] * 0.22;
                float freq = 6.0;
                [loop] for (int lv = 0; lv < 5; lv++)
                {
                    if (0.19 / freq < 1.5 * gPx) break;
                    float3 p = dir * freq;
                    float3 cell = floor(p);
                    uint3 hh = BkPcg(uint3(int3(cell)) + BkSalt(500u + (uint)lv));
                    float3 j = float3(BkU(hh.x), BkU(hh.y), BkU(hh.z));
                    uint h2 = BkPcg(hh).x;
                    float present = BkU(h2);
                    float r = lerp(0.08, 0.19, BkU(h2 * 747796405u + 2891336453u));
                    float d = length(p - (cell + 0.3 + 0.4 * j)) / r;
                    [branch] if (present < share && d < 2.0)
                        BkCraterStamp(d, depthK * exp2(0.6 * log2(r / freq)), frac(present * 13.7), h, code);
                    freq *= 2.0;
                }
            }

            // ---------------------------------------------------------------- volcanic

            // Cellular F1/F2 (distances to the nearest and second-nearest feature point), 27 cells.
            float2 BkVoronoi(float3 p, uint3 salt)
            {
                float3 cell = floor(p);
                float f1 = 8.0, f2 = 8.0;
                [loop] for (int z = -1; z <= 1; z++)
                [loop] for (int y = -1; y <= 1; y++)
                [loop] for (int x = -1; x <= 1; x++)
                {
                    float3 c = cell + float3(x, y, z);
                    uint3 hh = BkPcg(uint3(int3(c)) + salt);
                    float3 q = c + 0.1 + 0.8 * float3(BkU(hh.x), BkU(hh.y), BkU(hh.z));
                    float3 o = p - q;
                    float d = dot(o, o);
                    f2 = d < f1 ? f1 : min(f2, d);
                    f1 = min(f1, d);
                }
                return sqrt(float2(f1, f2));
            }

            // ---------------------------------------------------------------- clouds

            // Cloud cover for the terrain types. Latitude bands (a narrow ITCZ, dry subtropics,
            // mid-latitude storm tracks), 3-6 seeded cyclones, a light curl-noise warp, fine wisps
            // stretched along the wind, then a WIDE smoothstep of the sum (tune1): soft edges and
            // varied density inside a system instead of flat white cut-outs. 'amount' is the type's
            // opacity, 'cover' its coverage setting, 'softness' the width of its edges (1 normal,
            // 2 for a haze). Measured with a numpy port over 3 seeds (cover 0.62, softness 1): mean
            // opacity about 0.38 of 'amount', against about 0.5 for the old ramp at cover 0.52.
            float BkClouds(float3 dir, float amount, float cover, float softness)
            {
                float3 wp = dir;
                float y = dir.y;
                float ay = abs(y);
                float itcz = y - (BkRand(60u) - 0.5) * 0.12;
                float lat = 0.30 * exp(-itcz * itcz * 60.0)
                          - 0.22 * exp(-(ay - 0.45) * (ay - 0.45) * 60.0)
                          + 0.24 * exp(-(ay - 0.80) * (ay - 0.80) * 50.0);

                float spiral = 0.0;
                int cyclones = 3 + (int)(BkRand(61u) * 3.999);
                [loop] for (int k = 0; k < cyclones; k++)
                {
                    float3 u = BkRand3(620u + (uint)k);
                    // Mostly in the storm tracks, some tropical; either hemisphere.
                    float latC = u.x < 0.7 ? lerp(0.55, 0.88, u.y) : lerp(0.18, 0.38, u.y);
                    float sgn = u.z < 0.5 ? -1.0 : 1.0;
                    latC *= sgn;
                    float lon = frac(u.y * 7.31 + u.x * 3.7) * 6.2831853;
                    float rc = sqrt(1.0 - latC * latC);
                    float3 c = float3(rc * cos(lon), latC, rc * sin(lon));
                    float rad = lerp(0.12, 0.26, frac(u.z * 5.3));
                    float3 o = wp - c;
                    float dd = length(o) / rad;
                    float f = exp(-dd * dd);
                    // Counter-clockwise lows in the north, clockwise in the south. A gentle wind-up
                    // (at most 2 rad at the eye, so the noise is never sheared into thin streaks);
                    // the arms are drawn analytically, a two-armed logarithmic spiral.
                    float twist = lerp(1.5, 2.0, frac(u.x * 11.1)) * sgn;
                    float3 east = normalize(cross(float3(0.0, 1.0, 0.0), c));
                    float3 north = cross(c, east);
                    float ang = atan2(dot(o, north), dot(o, east) + 1e-6);
                    float arm = cos(2.0 * ang - sgn * 3.0 * log(dd + 0.08));
                    wp = BkRotate(wp, c, twist * f);
                    spiral += f * (0.12 + 0.45 * arm * saturate(dd * 2.0) - 0.6 * exp(-dd * dd * 40.0));   // arms, a clear eye
                }

                float4 curl = BkNoise(wp * 3.2, BkSalt(70u));
                wp += cross(wp, curl.yzw) * 0.006;
                float3 sp = float3(wp.x, wp.y * 1.3, wp.z);   // stretched along the parallels
                float f = BkFbm(sp, lerp(2.2, 3.2, BkRand(62u)), 6, 0.5, BkSalt(71u)).x;
                // Fine wisps, strongly stretched along the parallels: they fray the edges.
                // (written as the across-wind frequency, 9 x 2.6, so BkFade sees the finest direction)
                float wisp = BkFbm(float3(wp.x * (1.0 / 2.6), wp.y, wp.z * (1.0 / 2.6)), 23.4, 3, 0.5, BkSalt(72u)).x;
                float v = f + lat + spiral + wisp * 0.14;
                float thr = (0.5 - cover) * 0.8;
                // A wide smoothstep (about 1.7 standard deviations of the field): thin fringes,
                // dense cores only where the field is well above the threshold.
                float c = smoothstep(thr - 0.12 * softness, thr + 0.55 * softness, v);
                // Varied opacity between systems.
                float op = 0.72 + 0.28 * saturate(0.5 + BkNoise(dir * 1.6, BkSalt(73u)).x * 0.9);
                return amount * c * op;
            }

            // Volcanic ash: 3-5 vents whose plumes trail east and widen, broken up by a fractal.
            float BkAsh(float3 dir)
            {
                float ash = 0.0;
                int vents = 3 + (int)(BkRand(80u) * 2.999);
                [loop] for (int k = 0; k < vents; k++)
                {
                    float3 u = BkRand3(810u + (uint)k);
                    float3 c = BkDirection(float2(lerp(0.15, 0.85, u.x), u.y));
                    float3 east = normalize(cross(float3(0.0, 1.0, 0.0), c));
                    float3 north = cross(c, east);
                    float3 o = dir - c;
                    float x = dot(o, east);
                    float yv = dot(o, north) - x * (u.z - 0.5) * 0.6;   // seeded bend
                    float len = lerp(0.5, 1.0, u.z);
                    float wdt = 0.04 + 0.3 * saturate(x);
                    float along = smoothstep(-0.04, 0.02, x) * exp(-max(x, 0.0) / len);
                    ash += exp(-yv * yv / (wdt * wdt)) * along * smoothstep(0.15, 0.6, dot(dir, c));   // gone before the far side
                }
                float4 curl = BkNoise(dir * 3.0, BkSalt(82u));
                float3 wp = dir + cross(dir, curl.yzw) * 0.03;
                float f = BkFbm(float3(wp.x, wp.y * 1.6, wp.z), 3.5, 5, 0.55, BkSalt(83u)).x;
                return saturate(ash * (0.75 + f * 1.4)) * 0.9;
            }

            // ---------------------------------------------------------------- terrain

            float4 BkTerrain(float3 dir, int type)
            {
                // Domain warp (Quilez): the continents are a fractal of the direction pushed by a
                // vector fractal, fbm(p + k * fbm3(p)), which gives bent coasts and sheared bays.
                float wf = lerp(0.8, 1.3, BkRand(1u));
                float warpK = lerp(0.10, 0.26, BkRand(2u)) * kWarp[type];
                float3 warp = float3(BkFbm(dir, wf, 3, 0.5, BkSalt(1u)).x,
                                     BkFbm(dir, wf, 3, 0.5, BkSalt(2u)).x,
                                     BkFbm(dir, wf, 3, 0.5, BkSalt(3u)).x);
                float3 q = dir + warp * warpK;
                float cf = lerp(1.1, 1.6, BkRand(3u));
                float4 cont = BkFbm(q, cf, 7, kContGain[type], BkSalt(4u));
                float h = BkEqualise(cont.x);

                // Land above the reference level gets highlands: a billow mask picks rounded
                // upland regions, and the ridged multifractal raises ranges inside them. The relief
                // is scaled by the headroom (1 - h) so peaks never clip.
                float seaRef = kSeaRef[type];
                float land = smoothstep(seaRef - 0.02, seaRef + 0.10, h);
                float billow = BkBillow(q, cf * 1.7, 4, BkSalt(5u));
                float upland = smoothstep(0.10, 0.26, billow);
                int ridgeOct = 8 + (int)(BkRand(4u) * 4.999);   // 8-12, fewer where the face cannot hold them
                float ridged = BkRidged(dir, lerp(2.6, 4.2, BkRand(5u)), ridgeOct, lerp(0.4, 1.2, BkRand(6u)), BkSalt(6u));
                float mount = kMountains[type] * lerp(0.75, 1.25, BkRand(7u));
                h += (ridged - 0.18) * mount * land * (0.25 + 0.75 * upland) * (1.0 - h) * 2.0;

                // Fine relief everywhere (plains and sea floors are not perfectly flat).
                h += BkFbm(dir, 9.0, 4, 0.5, BkSalt(7u)).x * 0.025;

                // Desert: terraced mesas where a seeded mask allows, flat treads and steep risers.
                [branch] if (type == 2)
                {
                    float steps = 6.0 + floor(BkRand(8u) * 8.0);
                    float mesa = smoothstep(0.05, 0.25, BkFbm(dir, 2.2, 3, 0.5, BkSalt(8u)).x);
                    // tune1: half strength and wider risers. Fully flat treads each took one LUT
                    // colour, so a desert read as a topographic heat map of flat-filled steps.
                    float t = h * steps;
                    float terr = (floor(t) + smoothstep(0.35, 0.95, frac(t))) / steps;
                    h = lerp(h, terr, mesa * land * 0.5);
                }

                float code = 0.5;
                float vol = 0.0;
                [branch] if (type != 4 && type != 5)
                {
                    BkBigCraters(dir, type, h, code);
                    BkSmallCraters(dir, type, h, code);
                }

                [branch] if (type == 3)
                {
                    // Crevasses: thin dark lines where a warped fractal crosses zero, on the ice.
                    float3 cp = dir + warp * 0.12;
                    float n = BkFbm(cp, lerp(3.0, 4.5, BkRand(9u)), 4, 0.5, BkSalt(9u)).x;
                    float wdt = max(0.025, gPx * 6.0);
                    float lines = (1.0 - smoothstep(0.0, wdt, abs(n))) * land;
                    code -= 0.32 * lines;
                    h -= 0.012 * lines;
                }

                [branch] if (type == 5)
                {
                    // Crust plates (cellular F2-F1) with molten seams, finer cracks inside the
                    // plates, lava rivers running downhill and lava lakes in the lowest ground.
                    // tune1: the first build read as a football (an even net of straight, equally
                    // bright seams). The plate edges are bent harder by the continent warp, the seams
                    // are thinner, and a broad mask keeps only about half of them molten: the rest
                    // are cold grooves (heat about 0.3, below the ramp's glow).
                    float vf = lerp(2.6, 4.2, BkRand(10u));
                    float3 vp = (dir + warp * 0.12) * vf;
                    float2 v1 = BkVoronoi(vp, BkSalt(10u));
                    float hot = smoothstep(-0.35, 0.3, BkFbm(dir, 1.6, 3, 0.5, BkSalt(14u)).x);
                    float sw = max(lerp(0.035, 0.07, BkRand(11u)), gPx * vf * 3.0);
                    float seamM = 1.0 - smoothstep(0.0, sw, v1.y - v1.x);
                    float seam = seamM * lerp(0.3, 1.0, hot);
                    float2 v2 = BkVoronoi(vp * 2.7, BkSalt(11u));
                    float crack = (1.0 - smoothstep(0.0, max(0.05, gPx * vf * 8.0), v2.y - v2.x)) * 0.45 * hot;
                    // Rivers: a noise averaged along the downhill direction of the continents (a
                    // 5-tap line convolution over a whole noise cell), so its zero lines run with
                    // the slope. Gated by the flow gradient's length (measured: 10% of the sphere
                    // below 0.8, half below 2.0), so they run on slopes, not across flats.
                    float3 gt = cont.yzw - dir * dot(cont.yzw, dir);
                    float gl = length(gt);
                    float3 down = -gt / max(gl, 1e-5);
                    float rf = lerp(5.0, 8.0, BkRand(12u));
                    uint3 rs = BkSalt(12u);
                    float rn = 0.0;
                    [loop] for (int tap = -2; tap <= 2; tap++)
                        rn += BkNoise((dir + down * (tap * 0.5 / rf)) * rf, rs).x * 0.2;
                    float rw = max(0.06, gPx * rf * 4.0);
                    float river = (1.0 - smoothstep(0.0, rw, abs(rn))) * smoothstep(0.8, 2.0, gl)
                                * (1.0 - smoothstep(seaRef + 0.1, seaRef + 0.35, h));
                    // Lava lakes carry a broken crust: dark plates (the fine cells) over bright cracks,
                    // instead of one flat glowing blob.
                    float lake = (1.0 - smoothstep(0.07, 0.1, h)) * lerp(0.95, 0.5, smoothstep(0.0, 0.12, v2.y - v2.x));
                    vol = max(max(seam, crack), max(river * 0.8, lake));
                    h -= 0.03 * seamM;
                    code = vol;
                }

                // Moisture: a broad fractal, a little drier on high ground.
                float moist = 0.5 + BkFbm(dir, lerp(1.2, 2.0, BkRand(13u)), 4, 0.5, BkSalt(13u)).x * 0.7 - (h - 0.5) * 0.25;

                // Clouds by type: Ocean the most, Frozen and Unknown less, a Desert haze,
                // Volcanic ash. Airless Rocky gets a moderate field for the day terraforming gives it
                // air: the frame draws it only by _Cloud.y, which stays 0 on an untouched world.
                float cloud = 0.0;
                [branch] if (type == 5)
                {
                    cloud = BkAsh(dir);
                }
                else
                {
                    // Coverage settings sit about 0.1 above the old ramp's: with BkClouds' wide
                    // edge they give somewhat less cloud overall than before (tune1).
                    float r = BkRand(20u);
                    float3 cl = type == 4 ? float3(1.0, lerp(0.55, 0.68, r), 1.0)      // opacity, coverage, edge softness
                              : type == 3 ? float3(0.85, lerp(0.34, 0.46, r), 1.0)
                              : type == 0 ? float3(0.9, lerp(0.44, 0.55, r), 1.0)
                              : type == 1 ? float3(0.85, lerp(0.38, 0.5, r), 1.0)      // Rocky, once terraformed
                              : float3(0.35, lerp(0.36, 0.5, r), 2.0);                 // Desert haze
                    cloud = BkClouds(dir, cl.x, cl.y, cl.z);
                }

                return float4(h, moist, code, cloud);
            }

            // ---------------------------------------------------------------- gas giant

            float BkJitter(float i, uint3 salt) { return 0.15 + 0.7 * BkU(BkPcg(uint3(int(i) + 64, 7, 3) + salt).x); }

            // Band value: dark belts and pale zones alternate (by the parity of k), each pulled about
            // a third of the way toward a hashed value, so the alternation always reads (tune1: was
            // 0.55 of the way, which let neighbours match and the banding dissolve).
            float BkBandValue(float k, uint3 salt)
            {
                float alt = frac(k * 0.5) < 0.25 ? 0.28 : 0.72;
                return saturate(lerp(alt, BkU(BkPcg(uint3(int(k) + 64, 11, 5) + salt).x), 0.32));
            }

            // Band profile at latitude coordinate x (in band units, 0..n pole to pole). Boundary i sits
            // at i + jitter_i (jitter 0.15..0.85), so bands have random widths with an O(1) lookup.
            // Returns the band value (blended softly across the nearest boundary) and, in dist, the
            // distance to the nearest boundary in band units (0 on it, up to about 0.85).
            float BkBands(float x, uint3 salt, out float dist)
            {
                float i = floor(x);
                float bi = i + BkJitter(i, salt);
                bool below = x < bi;
                float k = below ? i : i + 1.0;          // band k lies between boundary k-1 and boundary k
                float lower = below ? (i - 1.0 + BkJitter(i - 1.0, salt)) : bi;
                float upper = below ? bi : (i + 1.0 + BkJitter(i + 1.0, salt));
                float dl = x - lower, du = upper - x;
                float vk = BkBandValue(k, salt);
                float nearLower = dl < du ? 1.0 : 0.0;
                float vn = BkBandValue(k + (nearLower > 0.5 ? -1.0 : 1.0), salt);
                dist = min(dl, du);
                float blend = 0.5 * (1.0 - smoothstep(0.0, 0.18, dist));   // 0.5 on the boundary itself
                return lerp(vk, vn, blend);
            }

            // Gas giant (tune1, after the first build showed marbled paint): zones and belts parallel
            // to the equator, with turbulence only along the band edges. Latitude is never advected
            // far: every displacement is in band units and bounded (the bands meander by at most
            // about a third of a band, the edges ripple by at most about a quarter), and the ovals
            // only swirl their own cores. A numpy port of this function was rendered over 6 seeds
            // before it was written here.
            float4 BkGasGiant(float3 dir)
            {
                float n = 10.0 + floor(BkRand(30u) * 10.999);   // 10-20 bands, pole to pole
                uint3 bs = BkSalt(30u);
                float3 wp = dir;
                float shift = 0.0;   // latitude offset round the ovals, in tLat units (0..1 pole to pole)

                // Storms: one big oval (tinted by the frame through B) and 2-7 small pale ones.
                // The bands are squeezed round each oval (its inside reads as one band) and only the
                // core is wound, by at most 1.4 rad.
                float storm = 0.0, pale = 0.0;
                int ovals = 2 + (int)(BkRand(31u) * 5.999);
                [loop] for (int k = 0; k <= ovals; k++)
                {
                    float3 u = BkRand3(900u + (uint)k);
                    bool big = k == 0;
                    float latC = big ? lerp(0.18, 0.42, u.x) * (u.z < 0.5 ? -1.0 : 1.0) : (u.x * 2.0 - 1.0) * 0.75;
                    float lon = u.y * 6.2831853;
                    float rc = sqrt(1.0 - latC * latC);
                    float3 c = float3(rc * cos(lon), latC, rc * sin(lon));
                    float a = big ? lerp(0.16, 0.24, frac(u.z * 7.7)) : lerp(0.03, 0.07, frac(u.z * 7.7));
                    float b = a * lerp(0.5, 0.62, frac(u.x * 3.3));
                    float3 east = normalize(cross(float3(0.0, 1.0, 0.0), c));
                    float3 north = cross(c, east);
                    float3 o = dir - c;
                    float2 e2 = float2(dot(o, east) / a, dot(o, north) / b);
                    float e = length(e2);
                    [branch] if (e < 2.0 && dot(dir, c) > 0.0)
                    {
                        float bulge = saturate(1.8 - e);
                        shift -= dot(o, north) * 0.75 * bulge * bulge * (1.0 / 3.1415927);
                        float sgn = latC > 0.0 ? 1.0 : -1.0;
                        wp = BkRotate(wp, c, sgn * (big ? 1.4 : 1.0) * exp(-e * e * 2.5));
                        float arms = 0.5 + 0.5 * cos(2.0 * atan2(e2.y, e2.x + 1e-5) + e * 6.0 * sgn);
                        float core = 1.0 - smoothstep(0.6, 1.0, e);
                        [flatten] if (big) storm = max(storm, core * (0.75 + 0.25 * arms));
                        else pale = max(pale, core * lerp(0.5, 0.9, frac(u.y * 9.1)));
                    }
                }

                float tLat = asin(clamp(wp.y, -1.0, 1.0)) * (1.0 / 3.1415927) + 0.5 + shift;
                // A slow meander of the whole band system (standard deviation about 0.12 of a band).
                tLat += BkFbm(float3(dir.x, dir.y * 2.0, dir.z), 1.4, 3, 0.5, BkSalt(32u)).x * (0.30 / n);
                // Edge turbulence: festoons and eddies within about a quarter band of each boundary,
                // from a noise stretched three to one along the parallels.
                float dist;
                BkBands(tLat * n, bs, dist);
                float em = 1.0 - smoothstep(0.0, 0.28, dist);
                float ft = lerp(3.5, 5.5, BkRand(33u));
                float3 sq = float3(wp.x, wp.y * 3.0, wp.z);
                // Each tap fades by its frequency across the bands (3x the noise frequency), so a
                // 128 face gets smooth edges rather than aliased ones.
                float turb = BkNoise(sq * ft, BkSalt(34u)).x * BkFade(ft * 3.0)
                           + 0.35 * BkNoise(sq * (ft * 2.1), BkSalt(35u)).x * BkFade(ft * 6.3);
                tLat += turb * em * (0.2 / n);

                float value = BkBands(tLat * n, bs, dist);
                // Fine sub-bands inside each band (a noise of latitude alone), streaks along the
                // parallels, and darker, mottled, less banded poles.
                value += BkNoise(float3(tLat * n * 1.9, 0.37, 0.71), BkSalt(38u)).x * 0.07;
                // (written as the across-band frequency, 24, so BkFade sees the finest direction)
                float streak = BkFbm(float3(wp.x * (1.0 / 6.0), wp.y, wp.z * (1.0 / 6.0)), 24.0, 4, 0.55, BkSalt(36u)).x;
                float polar = smoothstep(0.78, 0.95, abs(wp.y));
                float mott = BkFbm(wp, 5.0, 3, 0.5, BkSalt(37u)).x;
                value = lerp(value, 0.5 + mott * 0.18, polar * 0.45) + streak * 0.035;
                value = lerp(value, 0.82, pale * 0.8);   // small white ovals
                float shade = 0.5 + streak * 0.07 + turb * em * 0.06 + mott * polar * 0.06 - polar * 0.08;
                return float4(value, shade, storm, 0.0);
            }

            // ---------------------------------------------------------------- entry

            float4 frag(LOCubeBakeVaryings i) : SV_Target
            {
                float3 dir = normalize(i.dir);
                // Texel footprint on the unit sphere, the only derivative (top level, no branches).
                gPx = max(length(fwidth(dir)) * 0.7071, 1e-5);
                uint3 sk = uint3(int3(floor(_BkSeed.xyz * 64.0 + 0.5)));
                gKey = BkPcg(sk + uint3((uint)(_BkSeed.w * 65536.0 + 0.5), 0x2545F491u, 0x9E3779B9u));
                int type = clamp((int)(_BkType + 0.5), 0, 6);

                float4 o;
                [branch] if (type == 6)
                {
                    o = BkGasGiant(dir);
                }
                else
                {
                    o = BkTerrain(dir, type);
                    // Half a code step of hashed dither on the height, so flat floors and plains do
                    // not turn into 8-bit contour rings in the frame shader's normals.
                    uint3 dh = BkPcg(uint3(int3(dir * 8388608.0)));
                    o.x += (BkU(dh.x) - BkU(dh.y)) * (0.5 / 255.0);
                }
                return saturate(o);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
