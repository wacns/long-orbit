// Stylized planet (and star) surface, shaded per pixel with procedural noise: no texture maps.
// A height field picks a colour from a four-step palette with crisp, anti-aliased edges and a
// little shading inside each step; optional latitude banding with turbulence and a storm (gas
// giants), craters, dunes, cracks (lava or crevasses), polar caps, coastal shallows, glowing lava,
// sea glint and a drifting cloud layer are all driven by material properties set per world type.
// Terraformed worlds (v0.21.0) also get vegetation over their lowlands (_Terraform, _TerraColor);
// the rest of a terraformed look is the same properties moved by PlanetLook.ApplyTerraform.
// Every detail layer fades out by its on-screen size (fwidth of the surface direction), so small
// and distant worlds stay calm instead of shimmering, and skip the finest noise.
// PERFORMANCE NOTE: one noise evaluation is eight hashes. Close up the cost is 6-12 noise
// evaluations per pixel depending on the world type (see the type notes in PlanetLook); small
// worlds skip the finest octaves, the eddies and the craters (cracks only widen and dim). Uniform
// branches keep each world type paying only for its own features; worlds without clouds skip the
// cloud noise entirely. Still to be profiled on the target phones (spec AC-11).
// BAKED PATH (v0.27.0): once PlanetBaker binds a per-world cube (_Baked = 1), frag() runs
// FragBaked instead: height, moisture, features and clouds from the cube, colour from a per-world
// biome LUT, relief lighting, scattering haze, ocean glint and the CC0 detail layers close up.
// With _Baked = 0 (the default: app icons, galaxy stars, the sun) FragClassic runs, which is the
// fragment above unchanged. Budgets are noted at FragBaked.
Shader "LongOrbit/Planet"
{
    Properties
    {
        _ColA ("Lowest", Color) = (0.2,0.2,0.3,1)
        _ColB ("Low", Color) = (0.4,0.4,0.5,1)
        _ColC ("High", Color) = (0.6,0.6,0.7,1)
        _ColD ("Highest", Color) = (0.9,0.9,1,1)
        _Steps ("Thresholds xyz, softness w", Vector) = (0.42,0.55,0.68,0.02)
        _Seed ("Noise Offset", Vector) = (0,0,0,0)
        _Scale ("Noise Scale", Range(0.3,6)) = 1.8
        _Banding ("Latitude Banding", Range(0,1)) = 0
        _BandFreq ("Band Frequency", Range(1,24)) = 9
        _PoleColor ("Pole Color", Color) = (1,1,1,1)
        _PoleStart ("Pole Start (1 = none)", Range(0.4,1.01)) = 1.01
        _EmitLevel ("Glow Below Height", Range(0,1)) = 0
        _EmitStrength ("Glow Strength", Range(0,8)) = 0
        _SeaLevel ("Sea Level (glint below)", Range(0,1)) = 0
        _CloudColor ("Cloud Color", Color) = (1,1,1,1)
        _Cloud ("Cloud cover x, opacity y, scale z, drift w", Vector) = (0.6,0,2.2,0.01)
        _RimColor ("Atmosphere Rim", Color) = (0.5,0.7,1,1)
        _RimStrength ("Rim Strength", Range(0,3)) = 0.6
        _RimPower ("Rim Power", Range(0.5,8)) = 3
        _Ambient ("Ambient", Range(0,1)) = 0.22
        _Desaturate ("Desaturate", Range(0,1)) = 0
        _SelfLit ("Self Lit (stars)", Range(0,4)) = 0
        _Terminator ("Terminator Glow", Range(0,2)) = 0.6
        _CityLights ("City Lights (colonised worlds)", Range(0,2)) = 0
        _CityDir ("City Centre (object space) xyz, cos of spread w", Vector) = (0,1,0,0.7)
        _Wrap ("Light Wrap (terminator softness)", Range(0,0.6)) = 0.12
        _Variation ("Colour Variation", Range(0,1)) = 0
        _Craters ("Craters: amount x, cells per unit y, rim z, floor w", Vector) = (0,5,0.3,0.2)
        _Cracks ("Cracks: amount x, scale y, width z, glow w", Vector) = (0,3,0.02,0)
        _CrackColor ("Crack / Storm Color", Color) = (1,0.48,0.12,1)
        _Dunes ("Dunes: amount x, frequency y, warp z", Vector) = (0,18,5,0)
        _ShallowColor ("Shallows (a = depth band, 0 = none)", Color) = (0.25,0.77,0.79,0)
        _Gloss ("Sea Glint", Range(0,3)) = 1
        _Turbulence ("Band Turbulence", Range(0,2)) = 0
        _Storm ("Storm Centre (object space) xyz, size w (0 = none)", Vector) = (0,-0.3,0.95,0)
        _Terraform ("Terraformed Life (0 = none)", Range(0,1)) = 0
        _TerraColor ("Vegetation Color", Color) = (0.3,0.58,0.25,1)
        // Baked path (PlanetBaker and PlanetLook.Bind set these; the defaults keep it off).
        _Baked ("Baked Surface (0 = procedural)", Float) = 0
        _PlanetCubeSize ("Baked Cube Face Size", Float) = 128
        _BakeMode ("Bake Mode: 0 terrain, 1 gas giant", Float) = 0
        _ReliefStrength ("Baked Relief Strength", Range(0,2)) = 1
        _Airless ("Lommel-Seeliger Weight", Range(0,1)) = 0
        _GlintRoughness ("Ocean Roughness", Range(0.04,0.3)) = 0.12
        _LutTemp ("LUT Temp: offset x, latitude weight y, moisture jitter z, baked sea level w (< 0: _SeaLevel)", Vector) = (0,1,0.15,0)
        _DetailLayers ("Detail: layer A x, layer B y, tiling z, strength w (0 = off)", Vector) = (0,4,80,0)
        _DetailFrame ("Detail Projection Rotation (quaternion xyzw)", Vector) = (0,0,0,1)
        _GasWind ("Gas Drift: equator rad/s x, shear rad/s y, band freq z, unused w", Vector) = (0,0,0,0)
        [NoScaleOffset] _PlanetCube ("Baked Surface", Cube) = "grey" {}
        [NoScaleOffset] _BiomeLut ("Biome LUT", 2D) = "white" {}
        [NoScaleOffset] _BlackbodyLut ("Lava Ramp", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _ColA;
            half4 _ColB;
            half4 _ColC;
            half4 _ColD;
            float4 _Steps;
            float4 _Seed;
            float _Scale;
            float _Banding;
            float _BandFreq;
            half4 _PoleColor;
            float _PoleStart;
            float _EmitLevel;
            half _EmitStrength;
            float _SeaLevel;
            half4 _CloudColor;
            float4 _Cloud;
            half4 _RimColor;
            half _RimStrength;
            half _RimPower;
            half _Ambient;
            half _Desaturate;
            half _SelfLit;
            half _Terminator;
            half _CityLights;
            float4 _CityDir;
            float _Wrap;
            half _Variation;
            float4 _Craters;
            float4 _Cracks;
            half4 _CrackColor;
            float4 _Dunes;
            half4 _ShallowColor;
            half _Gloss;
            float _Turbulence;
            float4 _Storm;
            half _Terraform;
            half4 _TerraColor;
            // Baked path, in the Properties order. Textures are not in the buffer.
            float _Baked;
            float _PlanetCubeSize;
            float _BakeMode;
            float _ReliefStrength;
            float _Airless;
            float _GlintRoughness;
            float4 _LutTemp;
            float4 _DetailLayers;
            float4 _DetailFrame;
            float4 _GasWind;
            // Contact shadows of the colony's hardware (SetVectorArray; no Properties entry):
            // xyz object-space unit direction, w footprint radius in radians.
            float4 _SiteData[8];
            float _SiteCount;
        CBUFFER_END

        float4 _LongOrbitSunPos;
        half4 _LongOrbitSunColor;

        float LongOrbitHash(float3 p)
        {
            p = frac(p * 0.3183099 + 0.1);
            p *= 17.0;
            return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
        }

        float LongOrbitNoise(float3 x)
        {
            float3 i = floor(x);
            float3 f = frac(x);
            f = f * f * (3.0 - 2.0 * f);
            float a = lerp(LongOrbitHash(i), LongOrbitHash(i + float3(1, 0, 0)), f.x);
            float b = lerp(LongOrbitHash(i + float3(0, 1, 0)), LongOrbitHash(i + float3(1, 1, 0)), f.x);
            float c = lerp(LongOrbitHash(i + float3(0, 0, 1)), LongOrbitHash(i + float3(1, 0, 1)), f.x);
            float d = lerp(LongOrbitHash(i + float3(0, 1, 1)), LongOrbitHash(i + float3(1, 1, 1)), f.x);
            return lerp(lerp(a, b, f.y), lerp(c, d, f.y), f.z);
        }

        // 1 while a feature of this many cells per unit of the sphere spans several pixels, falling
        // to 0 before it shrinks to a couple of pixels, where it would only shimmer.
        float LongOrbitResolve(float cellsPerUnit, float px)
        {
            return 1.0 - smoothstep(0.12, 0.4, cellsPerUnit * px);
        }

        // Diffuse light with a defined day/night edge: a short smoothstep across the terminator
        // (width set by the wrap) carries the light most of the way up, then Lambert shading
        // takes over. Crisp but soft, instead of the long linear fade into the night side.
        float LongOrbitDiffuse(float ndl, float wrap)
        {
            float lambert = saturate((ndl + wrap) / (1.0 + wrap));
            return smoothstep(-wrap, wrap, ndl) * (0.45 + 0.55 * lambert);
        }

        // Four octaves; the finest one fades to its mean (and is skipped) when it cannot resolve.
        float LongOrbitFbm(float3 p, float fine)
        {
            float sum = LongOrbitNoise(p) * 0.5;
            sum += LongOrbitNoise(p * 2.03 + 11.7) * 0.25;
            sum += LongOrbitNoise(p * 4.11 + 23.1) * 0.125;
            float o4 = 0.5;
            [branch] if (fine > 0.01) o4 = lerp(0.5, LongOrbitNoise(p * 8.27 + 41.3), fine);
            return (sum + o4 * 0.0625) / 0.9375;
        }

        // One crater per hashed cell, as in the city lights: a jittered centre in the middle of the
        // cell and a radius small enough that the crater and its flank never cross the cell edge,
        // so no neighbour search is needed. Measured in 3D, so a centre off the surface gives a
        // smaller circle (free size variety) or none at all. Adds to the colour scale and the
        // normal tilt (object space) of the caller.
        void LongOrbitCrater(float3 p, float3 dir, float coverage, float rimLight, float floorDark, float amount,
                            inout half shade, inout float3 tiltOS)
        {
            float3 cell = floor(p);
            float rnd = LongOrbitHash(cell);
            float3 centre = cell + 0.3 + 0.4 * frac(rnd * float3(13.13, 71.71, 37.37));
            float r = lerp(0.12, 0.22, frac(rnd * 5.37));
            float k = step(frac(rnd * 9.71), coverage) * amount;
            float3 off = p - centre;
            float d = length(off) / r;
            float floorM = 1.0 - smoothstep(0.5, 0.88, d);
            float rim = smoothstep(0.7, 0.95, d) * (1.0 - smoothstep(0.98, 1.3, d));
            shade *= (half)(1.0 - floorM * floorDark * k) * (half)(1.0 + rim * rimLight * k);
            // Wall slopes: the inner wall faces the centre, the outer flank faces away.
            float slope = d < 1.0 ? smoothstep(0.3, 0.95, d) : -0.5 * (1.0 - smoothstep(1.0, 1.35, d));
            float3 across = off - dir * dot(off, dir);
            across *= rsqrt(max(dot(across, across), 1e-8));
            tiltOS += across * (slope * 0.55 * k);
        }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma target 3.5   // texture arrays (the baked path's detail layers)

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 dirOS : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.dirOS = input.positionOS.xyz;
                return o;
            }

            // ================================================================== baked path
            // Runs only when _Baked > 0.5 (PlanetBaker has bound a cube). Inputs:
            // - _PlanetCube, read with the normalised object-space direction (+Y the pole), as baked:
            //   terrain R height (equalised), G moisture, B feature (0.5 none), A cloud cover;
            //   gas giants R band, G shade (0.5 neutral), B storm.
            // - _BiomeLut: x height, y temperature (gas giants: one row, x band). _BlackbodyLut: x heat.
            // - _LO_TerrainArr (ArtCatalog): RG normal xy with a 0.5 bias (never UnpackNormal), B tone,
            //   A cavity. _LO_ArtReady is 0 with -noart, which turns only the detail off.
            // Every fetch takes an explicit LOD or gradient, and every derivative is taken in frag()
            // before the branch, so nothing depends on derivatives inside flow control.
            //
            // FETCH BUDGET, worst path per pixel (limits: 14 close up, 6 on system-view globes):
            //   terrain: cube 1 + relief taps 2 + biome LUT 1 ..................................... 4
            //     + lava ramp (volcanic: _EmitStrength > 0) ...................................... +1
            //     + cloud 1 (worlds with clouds) ................................................ +1
            //     + hero cubes only (_PlanetCubeSize > 200: 512 or 256), on discs wider than
            //       ~300 px: sun shadow tap (High, near the terminator), cloud shadow tap ......... +2
            //     + close-up detail (High only, hero cubes on discs wider than ~100 px): layers A
            //       and B x 2 planes 4, snow x 2 planes 2 (polar caps only), coarse second
            //       frequency 1 ..................................................................... +7
            //   Worst close up: Ocean / Frozen 4+1+2+7 = 14; Volcanic (no caps) 4+1+1+2+5 = 13.
            //   Low quality (no detail, no sun shadow tap): at most 7.
            //   System view (128 / 64 cubes, so no shadow taps; no detail): Volcanic 6,
            //   Ocean / Frozen / Desert 5, Rocky 4. A world that keeps a hero cube back in the system
            //   view (the LRU of 2) takes the detail fetches only while its disc is over ~60 px radius.
            //   gas giant: cube 2 (looping shear; 1 when _GasWind.y = 0) + LUT 1 ................... 3
            // ALU, measured as fxc ps_5_0 instruction slots of FragBaked per kind of pixel, the
            // uniforms of an Ocean colony fixed (no sites) and the branches a pixel of that kind
            // cannot take removed; the others (clouds, shadow taps, ripples, second frequency) are
            // counted as taken, so these are upper bounds:
            //   day land High 495 (465 off the terminator), Low 278; day sea High 379, Low 323;
            //   night land with city lights High 532, Low 346; the shared core without clouds 189;
            //   gas giant 161. Each colony site adds about 25. The detail block is about 180 of
            //   the High figures. Still over the plan's "about 220": further cuts (or a
            //   measured budget) are the lead's call. For scale, FragClassic's longest path is about 2070.

            float _LO_ArtReady;      // ArtCatalog: 1 once the detail arrays are bound (0 with -noart)
            float _LO_Quality;       // 0 Low, 1 High
            float _LO_MotionScale;   // 0 with Reduced motion, else 1
            TEXTURE2D_ARRAY(_LO_TerrainArr);
            TEXTURECUBE(_PlanetCube);
            TEXTURE2D(_BiomeLut);
            TEXTURE2D(_BlackbodyLut);
            SAMPLER(sampler_linear_clamp);       // the LUTs (no mips)
            SAMPLER(sampler_trilinear_clamp);    // the baked cube (mips blended, so LODs never band)
            SAMPLER(sampler_trilinear_repeat);   // the detail array

            float4 LOCube(float3 d, float lod)
            {
                return SAMPLE_TEXTURECUBE_LOD(_PlanetCube, sampler_trilinear_clamp, d, lod);
            }

            // Biome LUT at texel centres, so 0 and 1 land on the first and last entries written.
            half3 LOLut(float x, float y, float rows)
            {
                float2 uv = float2(x * (255.0 / 256.0) + 0.5 / 256.0, y * ((rows - 1.0) / rows) + 0.5 / rows);
                return (half3)SAMPLE_TEXTURE2D_LOD(_BiomeLut, sampler_linear_clamp, uv, 0).rgb;
            }

            // Rotation about +Y (the pole), the same sense as the classic cloud drift.
            float3 LORotY(float3 d, float a)
            {
                float c = cos(a), s = sin(a);
                return float3(d.x * c - d.z * s, d.y, d.x * s + d.z * c);
            }

            float3 LORotQ(float4 q, float3 v)
            {
                return v + 2.0 * cross(q.xyz, cross(q.xyz, v) + q.w * v);
            }

            // Orthonormal tangents at n with no singular point (Duff et al. 2017). The frame flips
            // across n.z = 0, which the relief gradient does not notice: it is the same in any frame.
            void LOBasis(float3 n, out float3 t1, out float3 t2)
            {
                float s = n.z >= 0.0 ? 1.0 : -1.0;
                float a = -1.0 / (s + n.z);
                float b = n.x * n.y * a;
                t1 = float3(1.0 + s * n.x * n.x * a, s * b, -s * n.x);
                t2 = float3(b, s + n.y * n.y * a, -n.y);
            }

            // Biplanar projection (Quilez): the planes of the major and the median axis.
            struct LOBiplanar
            {
                float2 uv0, dx0, dy0, uv1, dx1, dy1;
                float3 u0, v0, u1, v1;   // each plane's axes in the rotated detail frame
                float2 flip;             // mirror sign of each plane's u, so no plane reads mirrored
                float2 w;                // blend weights, summing to 1
            };

            // One detail layer through both planes, raw: RG normal xy, B tone, A cavity per plane.
            // Layers are blended per plane first, so the normal is decoded only once (LODetailTilt).
            void LODetail(LOBiplanar bp, float layer, out float4 p0, out float4 p1)
            {
                p0 = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LO_TerrainArr, sampler_trilinear_repeat, bp.uv0, layer, bp.dx0, bp.dy0);
                p1 = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LO_TerrainArr, sampler_trilinear_repeat, bp.uv1, layer, bp.dx1, bp.dy1);
            }

            // The blended planes' tangential normal tilt, in the detail frame.
            float3 LODetailTilt(LOBiplanar bp, float4 p0, float4 p1)
            {
                float2 n0 = p0.rg * 2.0 - 1.0;
                float2 n1 = p1.rg * 2.0 - 1.0;
                return (n0.x * bp.flip.x * bp.u0 + n0.y * bp.v0) * bp.w.x + (n1.x * bp.flip.y * bp.u1 + n1.y * bp.v1) * bp.w.y;
            }

            // Height blend (tone doubles as height): the second layer takes its crests first as tB
            // rises, so the boundary follows the texture instead of a soft cross-fade.
            float2 LOHeightBlend(float hA, float hB, float tB)
            {
                float2 h = float2(hA + 1.0 - tB, hB + tB);
                float2 w = max(h - (max(h.x, h.y) - 0.2), 0.0);
                return w / (w.x + w.y);
            }

            half4 FragBaked(Varyings i, float3 dir, float3 dirDx, float3 dirDy, float ndvMesh, float ndvPx)
            {
                // Lighting in object space: the globe is scaled uniformly, so dot products match
                // world space and only the two light directions need transforming.
                float3 L = TransformWorldToObjectDir(_LongOrbitSunPos.xyz - i.positionWS);
                float3 V = TransformWorldToObjectDir(_WorldSpaceCameraPos.xyz - i.positionWS);
                float ndlS = dot(dir, L);                      // sphere: the sine of the sun's elevation
                float ndvS = saturate(dot(dir, V));
                float dirPx = max(length(abs(dirDx) + abs(dirDy)), 1e-5);   // fwidth(dir), as FragClassic
                // Cube mip for this footprint (a level-0 texel spans about 2 / size of direction).
                float lod = max(log2(dirPx * _PlanetCubeSize * 0.4), 0.0);
                // Analytic limb: 0 on the silhouette, 1 a pixel and a half inside it.
                float limbK = saturate(ndvMesh / max(ndvPx * 1.5, 1e-4));
                // 1 on hero globes wider than about 300 px: only they get the two shadow taps. The
                // cube size test is uniform, so system-view globes (small cubes) never take them.
                float nearK = (1.0 - smoothstep(0.006, 0.01, dirPx)) * step(200.0, _PlanetCubeSize);
                float t = _Time.y * _LO_MotionScale;
                float3 sunT = L - dir * ndlS;                  // toward the sun along the surface
                sunT *= rsqrt(max(dot(sunT, sunT), 1e-8));
                float reliefAmp = 0.03 * _ReliefStrength;      // radius per unit of baked height

                half3 col;
                float3 nObj = dir;
                float R = 0.5, G = 0.5;
                float temp = 0.5;
                // The shore: the baked sea of a world terraforming floods (PlanetLook, _LutTemp.w),
                // else the material's sea level.
                float seaLevel = _LutTemp.w >= 0.0 ? _LutTemp.w : _SeaLevel;
                float water = 0.0, pole = 0.0;
                float cavity = 1.0;
                half3 emit = half3(0.0, 0.0, 0.0);

                [branch] if (_BakeMode > 0.5)
                {
                    // ---- gas giant: bands from the LUT, drifting by latitude. A solid spin (x) plus
                    // a slow shear (y, a fraction of the spin) that loops over at most 0.03 rad and
                    // cross-fades two samples 0.015 rad apart (one loop every 4 to 25 s), so the
                    // storms never smear into streaks however long the game runs.
                    float spin = frac(t * _GasWind.x * 0.15915494) * 6.2831853;
                    float shear = _GasWind.y * cos(2.0 * dir.y * max(_GasWind.z, 1.0));
                    float loopT = 0.03 / max(abs(_GasWind.y), 1e-4);
                    float ph = frac(t / loopT);
                    float4 g = LOCube(LORotY(dir, spin + shear * loopT * ph), lod);
                    [branch] if (abs(_GasWind.y) > 1e-6)
                    {
                        float4 g1 = LOCube(LORotY(dir, spin + shear * loopT * frac(ph + 0.5)), lod);
                        g = lerp(g, g1, abs(ph * 2.0 - 1.0));   // each sample fades out as it wraps
                    }
                    col = LOLut(g.r, 0.5, 1.0);
                    // The storms tint the spiral-warped bands under them (modulated by the band
                    // value, so the arms show) instead of covering them; then the shade.
                    half sk = (half)smoothstep(0.15, 0.85, g.b);
                    col = lerp(col, _CrackColor.rgb * (half)(0.6 + 0.8 * g.r), sk * (half)0.55);
                    col *= (half)(1.0 + (g.g - 0.5) * 0.8);
                    // Soft limb darkening (tune1): a deep atmosphere dims toward the edge of the disc.
                    col *= (half)(0.55 + 0.45 * sqrt(ndvS));
                }
                else
                {
                    // ---- terrain: height and its gradient from two taps along the sphere's tangents.
                    float4 s = LOCube(dir, lod);
                    R = s.r;
                    G = s.g;
                    float3 t1, t2;
                    LOBasis(dir, t1, t2);
                    float stepD = max(1.5 / _PlanetCubeSize, dirPx);
                    float2 grad = float2(LOCube(dir + t1 * stepD, lod).r - R, LOCube(dir + t2 * stepD, lod).r - R) / stepD;
                    float hPx = length(grad) * dirPx;           // height change across one pixel

                    // Polar caps whose edge follows the terrain; sea below _SeaLevel, off the caps.
                    float poleAA = 0.015 + dirPx * 0.5;
                    pole = smoothstep(_PoleStart - poleAA, _PoleStart + poleAA, abs(dir.y) + (R - 0.5) * 0.16 + (G - 0.5) * 0.05) * step(_PoleStart, 1.0);
                    float seaAA = hPx + 0.002;
                    water = (1.0 - smoothstep(seaLevel - seaAA, seaLevel + seaAA, R)) * step(0.001, seaLevel) * (1.0 - pole);
                    float land = 1.0 - water;

                    // Relief: the gradient tilts the normal, on land only (seas stay flat). The slope
                    // test for the detail layers uses the unscaled relief (0.03), so a stronger
                    // _ReliefStrength sharpens the lighting without moving the layer blend (tune1;
                    // on the types whose strength was below 1 the slope term is now that much larger,
                    // which knowingly puts a little more of layer A on their slopes).
                    float3 tilt0 = (grad.x * t1 + grad.y * t2) * (0.03 * land * limbK);
                    float3 tilt = tilt0 * _ReliefStrength;
                    nObj = normalize(dir - tilt);
                    float steep = saturate(dot(tilt0, tilt0) * 40.0);

                    // Colour: the world's biome LUT by height and temperature (latitude, the star's
                    // heat and terraforming in _LutTemp, moisture as jitter). Its rows below
                    // the sea level hold the sea colours, deep to shallow.
                    temp = saturate(_LutTemp.x + (1.0 - abs(dir.y)) * _LutTemp.y + (G - 0.5) * _LutTemp.z);
                    col = LOLut(R, temp, 16.0);
                    [branch] if (_EmitStrength > 0.001)
                    {
                        // Volcanic (only lava worlds glow: PlanetLook.Apply sets _EmitStrength 0 on
                        // every other type): B is heat.
                        emit = (half3)(SAMPLE_TEXTURE2D_LOD(_BlackbodyLut, sampler_linear_clamp, float2(s.b * (255.0 / 256.0) + 0.5 / 256.0, 0.5), 0).rgb * _EmitStrength);
                    }
                    else
                    {
                        // Crater floors, shadows and crevasses below 0.5, rims and ejecta above;
                        // crevasses take the crack colour on worlds that have cracks (frozen).
                        float f = (s.b - 0.5) * land;
                        col *= (half)(1.0 + f * 0.9);
                        col = lerp(col, _CrackColor.rgb, (half)(saturate(-f * 2.0) * saturate(_Cracks.x) * 0.6));
                    }
                    col = lerp(col, _PoleColor.rgb, (half)pole);

                    // ---- close-up detail from the CC0 terrain layers, on land, High quality only,
                    // and only on hero cubes drawn on discs wider than about 100 px in radius (a
                    // hero cube can stay bound on its globe back in the system view, which keeps its
                    // 6-fetch limit), while a tile spans more than a few pixels.
                    float detailK = LongOrbitResolve(_DetailLayers.z * 0.5, dirPx) * saturate(_DetailLayers.w) * limbK * land
                                  * step(200.0, _PlanetCubeSize) * (1.0 - smoothstep(0.014, 0.024, dirPx));
                    [branch] if (_LO_ArtReady > 0.5 && _LO_Quality > 0.5 && detailK > 0.01)
                    {
                        float tiling = _DetailLayers.z;
                        float3 pr = LORotQ(_DetailFrame, dir);
                        float3 q = pr * tiling;
                        float3 qx = LORotQ(_DetailFrame, dirDx) * tiling;
                        float3 qy = LORotQ(_DetailFrame, dirDy) * tiling;
                        float3 an = abs(pr);
                        float3 mA = an.x > an.y && an.x > an.z ? float3(1.0, 0.0, 0.0) : (an.y > an.z ? float3(0.0, 1.0, 0.0) : float3(0.0, 0.0, 1.0));
                        float3 mI = an.x < an.y && an.x < an.z ? float3(1.0, 0.0, 0.0) : (an.y < an.z ? float3(0.0, 1.0, 0.0) : float3(0.0, 0.0, 1.0));
                        float3 mE = saturate(1.0 - mA - mI);
                        LOBiplanar bp;
                        bp.u0 = mA.zxy;
                        bp.v0 = mA.yzx;
                        bp.u1 = mE.zxy;
                        bp.v1 = mE.yzx;
                        bp.flip = float2(dot(pr, mA) < 0.0 ? -1.0 : 1.0, dot(pr, mE) < 0.0 ? -1.0 : 1.0);
                        bp.uv0 = float2(dot(q, bp.u0) * bp.flip.x, dot(q, bp.v0));
                        bp.dx0 = float2(dot(qx, bp.u0) * bp.flip.x, dot(qx, bp.v0));
                        bp.dy0 = float2(dot(qy, bp.u0) * bp.flip.x, dot(qy, bp.v0));
                        bp.uv1 = float2(dot(q, bp.u1) * bp.flip.y, dot(q, bp.v1));
                        bp.dx1 = float2(dot(qx, bp.u1) * bp.flip.y, dot(qx, bp.v1));
                        bp.dy1 = float2(dot(qy, bp.u1) * bp.flip.y, dot(qy, bp.v1));
                        float2 pw = saturate((float2(dot(an, mA), dot(an, mE)) - 0.5773) / (1.0 - 0.5773));
                        bp.w = pw / (pw.x + pw.y + 1e-5);

                        // Layer A (x) takes slopes and highlands, layer B (y) flats and lowlands.
                        float4 a0, a1, b0, b1;
                        LODetail(bp, floor(_DetailLayers.x + 0.5), a0, a1);
                        LODetail(bp, floor(_DetailLayers.y + 0.5), b0, b1);
                        float tA = saturate((R - 0.35) * 1.6 + steep);
                        float2 bw = LOHeightBlend(a0.b * bp.w.x + a1.b * bp.w.y, b0.b * bp.w.x + b1.b * bp.w.y, 1.0 - tA);
                        float4 p0 = a0 * bw.x + b0 * bw.y;
                        float4 p1 = a1 * bw.x + b1 * bw.y;
                        // Polar caps: snow (ArtCatalog.TerrainSnow) on every type.
                        [branch] if (pole > 0.01)
                        {
                            float4 s0, s1;
                            LODetail(bp, 3.0, s0, s1);
                            float2 sw = LOHeightBlend(p0.b * bp.w.x + p1.b * bp.w.y, s0.b * bp.w.x + s1.b * bp.w.y, pole);
                            p0 = p0 * sw.x + s0 * sw.y;
                            p1 = p1 * sw.x + s1 * sw.y;
                        }
                        // Second frequency, about 2.7 times coarser (0.37: not a whole fraction, so
                        // the two tilings never line up): the dominant layer on the major plane, faded out
                        // wherever either choice would switch.
                        float f2 = LongOrbitResolve(tiling * 0.185, dirPx);
                        [branch] if (f2 > 0.01)
                        {
                            float layer = pole > 0.5 ? 3.0 : floor((bw.x >= bw.y ? _DetailLayers.x : _DetailLayers.y) + 0.5);
                            float dom = pole > 0.5 ? saturate(pole * 2.0 - 1.0) : abs(bw.x - bw.y) * saturate(1.0 - pole * 2.0);
                            float k2 = f2 * dom * saturate((bp.w.x - bp.w.y) * 3.0);
                            float4 d2 = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LO_TerrainArr, sampler_trilinear_repeat, bp.uv0 * 0.37, layer, bp.dx0 * 0.37, bp.dy0 * 0.37);
                            p0.rg += (d2.rg - 0.5) * (0.5 * k2);
                            p0.b += (d2.b - 0.5) * (0.6 * k2);
                            p0.a *= lerp(1.0, d2.a, 0.5 * k2);
                        }
                        float4 d = p0 * bp.w.x + p1 * bp.w.y;
                        float3 dTilt = LODetailTilt(bp, p0, p1);

                        // Tone multiplies the LUT colour (mean 0.5, so the palette survives on
                        // average); vegetation (whose hue the LUT already holds) flattens the rock
                        // tone and darkens it a little.
                        half3 toneMul = (half3)lerp(1.0, d.b * 2.0, detailK);
                        float veg = _Terraform * (1.0 - pole);
                        toneMul = lerp(toneMul, lerp((half3)1.0, toneMul, (half)0.6) * (half)0.85, (half)(veg * detailK));
                        col *= toneMul;
                        cavity = lerp(1.0, d.a, detailK);
                        // Whiteout-style: the detail's tangential tilt is added to the relief normal.
                        nObj = normalize(nObj + LORotQ(float4(-_DetailFrame.xyz, _DetailFrame.w), dTilt) * (0.35 * detailK));
                    }
                }

                half grey = dot(col, half3(0.299, 0.587, 0.114));
                col = lerp(col, half3(grey, grey, grey), _Desaturate);
                col = min(col, (half3)1.0);

                // ---- contact shadows of the colony's hardware: a soft disc under each site and an
                // ellipse cast away from the sun. A world with no sites skips the loop entirely.
                float siteAO = 1.0, siteSun = 1.0;
                [branch] if (_SiteCount > 0.5)
                {
                    int count = (int)_SiteCount;
                    [loop] for (int si = 0; si < 8; si++)
                    {
                        if (si >= count) break;
                        float4 site = _SiteData[si];
                        float rad = max(site.w, 1e-4);
                        float ang = sqrt(max(2.0 - 2.0 * dot(dir, site.xyz), 0.0));   // chord, about the angle
                        float disc = (1.0 - smoothstep(0.3 * rad, rad, ang)) * 0.65;
                        float3 away = site.xyz * dot(L, site.xyz) - L;
                        away *= rsqrt(max(dot(away, away), 1e-8));
                        float3 off = dir - (site.xyz + away * (0.5 * rad));
                        float along = dot(off, away);
                        float across = length(off - away * along - site.xyz * dot(off, site.xyz));
                        float ell = (1.0 - smoothstep(0.5, 1.0, length(float2(along / rad, across / (0.6 * rad)))))
                                  * 0.65 * saturate(dot(site.xyz, L) * 4.0);
                        siteAO = min(siteAO, 1.0 - disc);
                        siteSun = min(siteSun, 1.0 - max(disc, ell));
                    }
                }

                // ---- terminator self-shadow: one height tap toward the sun within about 15 degrees
                // of the terminator (High quality, big discs, land).
                float selfSh = 1.0;
                [branch] if (_LO_Quality > 0.5 && _BakeMode < 0.5 && nearK > 0.01 && ndlS > -0.05 && ndlS < 0.26 && water < 0.99)
                {
                    float ds = max(6.0 / _PlanetCubeSize, dirPx * 3.0);
                    float rise = (LOCube(dir + sunT * ds, lod).r - R) * reliefAmp / ds;
                    selfSh = 1.0 - smoothstep(0.0, 0.04, rise - ndlS) * (1.0 - smoothstep(0.15, 0.26, ndlS)) * nearK * 0.85 * (1.0 - water);
                }

                // ---- clouds from cube A, drifting about the pole; their shadow is one tap offset
                // toward the sun (big discs only).
                // tune1: the shadow tap reads 1.5 mips blurrier (a soft shadow), and its difference
                // from the cover here shades the cloud itself: the flank turned from the sun (more
                // cloud toward the sun than here) darkens, so the deck has volume instead of reading
                // as flat paint.
                float cover = 0.0, cloud = 0.0, cloudSh = 0.0, cloudSelf = 1.0;
                [branch] if (_BakeMode < 0.5 && _Cloud.y > 0.001)
                {
                    float drift = frac(t * _Cloud.w * 0.15915494) * 6.2831853;
                    cover = LOCube(LORotY(dir, drift), lod).a;
                    cloud = cover * _Cloud.y;
                    [branch] if (nearK > 0.01 && ndlS > -0.1)
                    {
                        float coverSun = LOCube(LORotY(dir + sunT * 0.012, drift), lod + 1.5).a;
                        cloudSh = coverSun * _Cloud.y * 0.7 * nearK;
                        cloudSelf = 1.0 - saturate((coverSun - cover) * 1.6) * 0.4 * nearK;
                    }
                }

                // ---- light: the classic wrap, or Lommel-Seeliger on airless worlds (an even disc
                // bright to the limb); relief never lights the globe's own night side.
                float wrap = max(_Wrap, 0.01);
                float ndl = dot(nObj, L);
                float ndv = saturate(dot(nObj, V));
                float lit = LongOrbitDiffuse(ndl, wrap);
                [branch] if (_Airless > 0.001)
                {
                    float mu0 = saturate(ndl);
                    float ls = min(2.0 * mu0 / (mu0 + max(ndv, 0.02)), 1.1) * smoothstep(-wrap, wrap, ndl);   // pale highlands stay under the bloom threshold
                    lit = lerp(lit, ls, _Airless);
                }
                lit *= saturate((ndlS + 0.15) * 6.0);
                float direct = lit * selfSh * (1.0 - cloudSh) * siteSun * cavity;
                // The classic ambient plus a cool skylight fill of 0.06 that follows the relief, so
                // night sides keep their form; cavity darkens both.
                half3 sky = half3(0.82, 0.9, 1.12);
                // Night fill (tune1): a dim cool light from the viewer's side where the sun does not
                // reach, so a night side (the colony close-up at night, worlds between the camera and
                // the star) shows its relief instead of a flat dark grey. Terrain only; strongest on
                // airless worlds, whose night side has no glow of its own.
                float nightFill = (0.04 + 0.08 * _Airless) * saturate(dot(nObj, V)) * (1.0 - lit) * (1.0 - _BakeMode);
                half3 ambient = (half)((_Ambient + 0.06 * saturate(dot(nObj, dir) * 2.0 - 1.0) + nightFill) * cavity * siteAO) * sky;
                half3 sunCol = _LongOrbitSunColor.rgb;
                half3 surface = col * (ambient + (half)((1.0 - _Ambient) * direct) * sunCol) + emit;

                // ---- day side: the ocean glint; night side: the city lights. One or the other per
                // pixel (the glint is 0 on the night side, the lights about 0 on the day side), so
                // a pixel never pays for both. The lights are added after the cloud layer below.
                half3 cityAdd = half3(0.0, 0.0, 0.0);
                [branch] if (ndlS > 0.0)
                {
                    // GGX (F0 0.02) on an analytic two-octave ripple normal (High only), which fades
                    // to the flat sea as the ripples shrink below a pixel. Clamped like URP's
                    // specular, and faded off a frozen world's sea ice (the LUT's cold seas).
                    [branch] if (water > 0.01)
                    {
                        float rip = LongOrbitResolve(90.0, dirPx) * step(0.5, _LO_Quality);
                        float3 nr = dir;
                        [branch] if (rip > 0.01)
                        {
                            float3 w1 = float3(0.80, 0.12, 0.59), w2 = float3(-0.33, 0.47, 0.82);
                            float3 rg = w1 * (cos(dot(dir, w1) * 150.0 + t * 0.9) * 0.6) + w2 * (cos(dot(dir, w2) * 330.0 - t * 1.3) * 0.4);
                            nr = normalize(dir - (rg - dir * dot(rg, dir)) * (0.08 * rip));
                        }
                        float3 hv = normalize(L + V);
                        float nh = saturate(dot(nr, hv));
                        float lh = saturate(dot(L, hv));
                        float a2 = _GlintRoughness * _GlintRoughness;
                        float dd = nh * nh * (a2 - 1.0) + 1.00001;
                        float spec = a2 / (dd * dd * max(0.1, lh * lh) * (_GlintRoughness * 4.0 + 2.0));
                        float fres = 0.02 + 0.98 * pow(1.0 - lh, 5.0);
                        float seaIce = step(0.001, _Cracks.x) * (1.0 - smoothstep(0.1, 0.3, temp));   // only frozen worlds have cracks and a sea
                        float glint = min(spec * fres * saturate(dot(nr, L)), 4.0) * _Gloss * water * saturate(ndlS * 4.0) * selfSh * (1.0 - seaIce);
                        surface += (half3)(glint * (1.0 - cloudSh)) * sunCol;
                    }
                }
                else
                {
                    // The classic hashed clusters round the colony, drawn to lowland coasts by the
                    // baked height and hidden by cloud.
                    [branch] if (_CityLights > 0.001 && _BakeMode < 0.5)
                    {
                        float toCity = dot(dir, _CityDir.xyz);
                        float spread = smoothstep(_CityDir.w, lerp(_CityDir.w, 1.0, 0.45), toCity);
                        float3 cityP = dir * 46.0 + _Seed.xyz;
                        float3 cell = floor(cityP);
                        float pick = LongOrbitHash(cell);
                        float3 centre = cell + 0.3 + 0.4 * frac(pick * float3(13.13, 71.71, 37.37));
                        float rad = 0.2 + dirPx * 46.0;
                        float3 off = cityP - centre;
                        off -= dir * dot(off, dir);
                        float spot = saturate(1.0 - length(off) / rad);
                        float coast = 1.0 - smoothstep(0.0, 0.14, R - seaLevel);
                        float has = step(1.0 - spread * 0.22 * (0.4 + G) * (0.5 + 1.2 * coast), frac(pick * 7.77 + 0.3));
                        float night = 1.0 - smoothstep(-0.25, 0.02, ndlS);
                        float cityGlow = spot * spot * has * night * (1.0 - water) * (1.0 - cloud * 0.9) * (0.2 / rad);
                        cityAdd = half3(1.0, 0.72, 0.38) * (half)(cityGlow * _CityLights * 1.3);
                    }
                }

                // ---- cloud layer over the ground (it hides the lava glow and the glint)
                [branch] if (cloud > 0.001)
                {
                    // Self-shaded in sunlight; only a little ambient (0.6 of the ground's), so night
                    // clouds stay dim shapes rather than flat grey paint over the dark side.
                    float cl = LongOrbitDiffuse(ndlS, wrap) * cloudSelf;
                    half3 cloudCol = _CloudColor.rgb * ((half)(_Ambient * 0.6) * sky + (half)((1.0 - _Ambient) * cl) * sunCol);
                    // Silver lining: thin cloud edges near the terminator glow when lit from behind,
                    // only where sunlight still reaches them.
                    // Thin cover only (tune1: with the bake's wide cloud edges most of a deck sits at
                    // mid cover, where 4c(1-c) would light the whole deck near the terminator).
                    float edge = smoothstep(0.02, 0.2, cover) * (1.0 - smoothstep(0.25, 0.55, cover));
                    float term = (1.0 - smoothstep(0.0, 0.3, abs(ndlS - 0.06))) * smoothstep(-0.08, 0.04, ndlS);
                    float fwd = saturate(dot(-V, L) * 0.5 + 0.5);
                    fwd *= fwd;
                    fwd *= fwd;
                    cloudCol += sunCol * (half)(edge * term * (0.25 + 0.75 * fwd) * 0.6);
                    surface = lerp(surface, cloudCol, (half)cloud);
                }
                surface += cityAdd;   // the night-side city lights, over the cloud (they carry their own cloud dimming)

                // ---- aerial perspective: toward the lit haze colour at the limb (the scattering
                // halo continues it outside), and the classic terminator glow.
                float dayK = 0.06 + 0.94 * smoothstep(-0.2, 0.5, ndlS);
                half3 haze = _RimColor.rgb * (half)(_RimStrength * dayK);
                float aerial = 1.0 - ndvS;
                aerial *= aerial * aerial * saturate(_RimStrength * 1.5);
                // Gas giants keep less of it (tune1), so their limb darkens instead of glowing.
                surface = lerp(surface, haze, (half)(aerial * (0.85 - 0.45 * _BakeMode)));
                float termGlow = saturate(1.0 - abs(ndlS + 0.05) * 3.5);
                surface += _RimColor.rgb * (half)(termGlow * termGlow * _Terminator * _RimStrength * 0.15);
                // Limb: the last pixel and a half fade into the haze, smooth at any size.
                surface = lerp(haze, surface, (half)limbK);
                return half4(surface, 1.0);
            }

            // ============================================================ classic path
            // The fragment from before the baked path, unchanged: what icons, stars, the sun and
            // every unbaked globe draw.
            half4 FragClassic(Varyings i)
            {
                float3 dir = normalize(i.dirOS);
                float3 n = normalize(i.normalWS);
                float3 toSun = normalize(_LongOrbitSunPos.xyz - i.positionWS);
                float3 toEye = normalize(_WorldSpaceCameraPos.xyz - i.positionWS);

                // How much of the unit sphere one pixel covers: every detail layer fades by it.
                // Screen-space derivatives are only taken at the top level, never inside a branch.
                float dirPx = max(length(fwidth(dir)), 1e-5);

                // ---- height field, stretched along the bands on turbulent gas giants
                float3 p = dir * float3(1.0, 1.0 + _Turbulence * 1.5, 1.0) * _Scale + _Seed.xyz;
                float h = LongOrbitFbm(p, LongOrbitResolve(_Scale * 8.27, dirPx));
                float swirl = LongOrbitNoise(dir * 2.3 + _Seed.zxy);
                float grain = LongOrbitNoise(dir * 19.0 + _Seed.yzx);   // unfaded: the city lights use it
                float fine = LongOrbitResolve(19.0, dirPx);
                float grainSeen = lerp(0.5, grain, fine);

                // ---- gas giants: a storm oval the bands flow round, and eddies along the band edges
                float lat = dir.y;
                float stormE = 9.0;
                float2 stormUV = float2(0.0, 0.0);
                [branch] if (_Storm.w > 0.001)
                {
                    float3 sd = normalize(_Storm.xyz);
                    float3 east = normalize(cross(float3(0.0, 1.0, 0.0), sd));
                    float3 north = cross(sd, east);
                    float3 off = dir - sd;
                    stormUV = float2(dot(off, east), dot(off, north)) / _Storm.w;
                    stormE = dot(dir, sd) > 0.0 ? length(float2(stormUV.x * 0.6, stormUV.y)) : 9.0;
                    float bulge = saturate(1.6 - stormE);
                    lat -= stormUV.y * _Storm.w * 0.6 * bulge * bulge;
                }
                [branch] if (_Turbulence > 0.001)
                {
                    float3 q = float3(dir.x * 5.0, dir.y * 12.0, dir.z * 5.0) + _Seed.yzx;
                    float eddy = LongOrbitNoise(q) - 0.5;
                    float fineEddy = LongOrbitResolve(26.0, dirPx);
                    [branch] if (fineEddy > 0.01) eddy += (LongOrbitNoise(q * 2.17 + 7.3) - 0.5) * 0.5 * fineEddy;
                    lat += eddy * 0.11 * _Turbulence * LongOrbitResolve(12.0, dirPx);
                }
                float band = sin(lat * _BandFreq + swirl * 3.0 + h * 2.5) * 0.5 + 0.5;
                h = lerp(h, band, _Banding);

                // ---- four-step palette with crisp edges, softened only as far as the pixel needs
                float hw = fwidth(h);
                float s = max(max(_Steps.w, hw * 0.8), 1e-4);
                half3 col = lerp(_ColA.rgb, _ColB.rgb, smoothstep(_Steps.x - s, _Steps.x + s, h));
                col = lerp(col, _ColC.rgb, smoothstep(_Steps.y - s, _Steps.y + s, h));
                col = lerp(col, _ColD.rgb, smoothstep(_Steps.z - s, _Steps.z + s, h));

                // Inside each step the colour shades from its lower to its upper edge, so a biome
                // reads as terrain rather than a flat fill, and a broad warm/cool drift keeps large
                // regions from repeating.
                float lo = h < _Steps.x ? 0.0 : (h < _Steps.y ? _Steps.x : (h < _Steps.z ? _Steps.y : _Steps.z));
                float hi = h < _Steps.x ? _Steps.x : (h < _Steps.y ? _Steps.y : (h < _Steps.z ? _Steps.z : 1.0));
                half inStep = (half)saturate((h - lo) / max(hi - lo, 1e-3));
                // Faded to nothing at the step edges, where it would otherwise jump unsmoothed.
                half edgeFade = (half)smoothstep(0.0, 2.0 * s, min(h - lo, hi - h));
                col *= 1.0 + _Variation * (inStep - 0.5) * edgeFade * 0.3;
                col *= 1.0 + _Variation * ((half)swirl - 0.5) * half3(0.5, 0.22, -0.25);

                // Fine grain so large flat areas are not perfectly uniform.
                col *= 0.9 + 0.2 * (half)grainSeen;

                // ---- storm oval: a dark core wound into a spiral, inside a pale collar
                [branch] if (stormE < 1.2)
                {
                    float spin = sin(stormE * 9.0 + atan2(stormUV.y, stormUV.x + 1e-5) * 2.0);
                    float core = 1.0 - smoothstep(0.78, 0.95, stormE);
                    float collar = smoothstep(0.62, 0.86, stormE) * core;
                    half3 storm = _CrackColor.rgb * (half)(0.9 + 0.12 * spin * fine);
                    storm = lerp(storm, _ColD.rgb, (half)collar * 0.8);
                    col = lerp(col, storm, (half)core);
                }

                // Polar caps whose edge follows the terrain.
                float poleAA = 0.015 + dirPx * 0.5;
                float pole = smoothstep(_PoleStart - poleAA, _PoleStart + poleAA, abs(dir.y) + (h - 0.5) * 0.16 + (grainSeen - 0.5) * 0.05);
                pole *= step(_PoleStart, 1.0);
                col = lerp(col, _PoleColor.rgb, (half)pole);

                // ---- sea: everything below sea level, with turquoise shallows and a pale surf line
                float seaAA = hw + 0.002;
                float water = (1.0 - smoothstep(_SeaLevel - seaAA, _SeaLevel + seaAA, h)) * step(0.001, _SeaLevel) * (1.0 - pole);
                [branch] if (_ShallowColor.a > 0.001)
                {
                    float shallow = smoothstep(_SeaLevel - _ShallowColor.a, _SeaLevel, h) * water;
                    col = lerp(col, _ShallowColor.rgb, (half)(shallow * shallow * 0.85));
                    float surf = 1.0 - smoothstep(0.0, 0.004 + seaAA, abs(h - _SeaLevel + 0.003));
                    col = lerp(col, half3(0.88, 0.95, 0.93), (half)(surf * 0.35 * fine * (1.0 - pole)));
                }
                float land = 1.0 - water;

                // ---- terraformed life (v0.21.0): vegetation spreads over the land from the coasts
                // up, below the highest step and off the ice, in patches that grow with _Terraform.
                // No new noise: it reuses the height, the swirl and the grain. Uniform branch, so
                // untouched worlds pay nothing; no derivatives inside.
                [branch] if (_Terraform > 0.001)
                {
                    float lowland = smoothstep(_SeaLevel + 0.005, _SeaLevel + 0.04, h) * (1.0 - smoothstep(_Steps.z - 0.03, _Steps.z + 0.01, h));
                    float patch = smoothstep(0.35, 0.6, swirl * 0.7 + grainSeen * 0.3 + (_Terraform - 0.6) * 0.9);
                    float veg = lowland * patch * land * (1.0 - pole) * saturate(_Terraform * 3.0);
                    half3 green = _TerraColor.rgb * (half)(0.8 + 0.35 * inStep);
                    col = lerp(col, green, (half)(veg * 0.85));
                }

                // ---- relief: craters and dunes shade the colour and tilt the lighting normal
                float3 tiltOS = float3(0.0, 0.0, 0.0);
                half shade = 1.0;
                [branch] if (_Craters.x > 0.001)
                {
                    float bigFade = LongOrbitResolve(_Craters.y * 0.9, dirPx) * _Craters.x * land;
                    float smallFade = LongOrbitResolve(_Craters.y * 2.4, dirPx) * _Craters.x * land;
                    [branch] if (bigFade > 0.01)
                        LongOrbitCrater(dir * (_Craters.y * 0.45) + _Seed.zxy, dir, 0.55, _Craters.z, _Craters.w, bigFade, shade, tiltOS);
                    [branch] if (smallFade > 0.01)
                        LongOrbitCrater(dir * _Craters.y + _Seed.yzx, dir, 0.75, _Craters.z, _Craters.w, smallFade, shade, tiltOS);
                }
                [branch] if (_Dunes.x > 0.001)
                {
                    // Wave fronts across a tilted axis, warped by the terrain; faded near the axis
                    // (where they would close into rings) and kept to the sand seas.
                    float3 axis = float3(0.3313, 0.9114, 0.2445);
                    float along = dot(dir, axis);
                    float duneFade = LongOrbitResolve(_Dunes.y * 1.5, dirPx) * _Dunes.x * land
                                   * smoothstep(_Steps.x, _Steps.x + 0.05, h) * (1.0 - smoothstep(_Steps.z - 0.04, _Steps.z, h))
                                   * (1.0 - smoothstep(0.7, 0.92, abs(along)));
                    [branch] if (duneFade > 0.01)
                    {
                        float wave = along * _Dunes.y + (h - 0.5) * _Dunes.z + swirl * 1.5;
                        float f = frac(wave);
                        // Long gentle windward slope, short steep slip face, a crisp crest between.
                        float crest = f < 0.78 ? f / 0.78 : (1.0 - f) / 0.22;
                        float slope = f < 0.78 ? 0.35 : -1.0;
                        shade *= (half)(1.0 + ((crest - 0.5) * 0.16 - (slope < 0.0 ? 0.07 : 0.0)) * duneFade);
                        float3 g = axis - dir * along;
                        g *= rsqrt(max(dot(g, g), 1e-8));
                        tiltOS += g * (slope * 0.6 * duneFade);
                    }
                }
                col *= shade;

                // ---- cracks: thin lines where a noise crosses its middle value, on land above the
                // lava or the sea. They widen and dim with distance instead of breaking into dashes.
                float crack = 0.0;
                [branch] if (_Cracks.x > 0.001)
                {
                    float3 cp = dir * _Cracks.y + _Seed.zxy * 1.3;
                    float cn = LongOrbitNoise(cp) * 0.7 + LongOrbitNoise(cp * 2.31 + 5.7) * 0.3;
                    float aa = dirPx * _Cracks.y * 0.8;
                    float width = _Cracks.z;
                    float floorLevel = max(_EmitLevel, _SeaLevel);
                    crack = (1.0 - smoothstep(width * 0.4, width + aa, abs(cn - 0.5))) * (width / (width + aa));
                    crack *= _Cracks.x * smoothstep(floorLevel + 0.01, floorLevel + 0.05, h) * (1.0 - pole);
                    col = lerp(col, _CrackColor.rgb, (half)crack);
                }

                half grey = dot(col, half3(0.299, 0.587, 0.114));
                col = lerp(col, half3(grey, grey, grey), _Desaturate);
                // Grain and crater rims must not push white ice or pale bands past the bloom threshold
                // (stars keep their unclamped colours).
                col = lerp(min(col, (half3)1.0), col, (half)saturate(_SelfLit));

                // ---- light from the star: a small wrap, so the terminator is crisp but not cut
                float ndl = dot(n, toSun);
                float wrap = max(_Wrap, 0.01);
                float lit = LongOrbitDiffuse(ndl, wrap);
                float3 nb = n;
                [branch] if (dot(tiltOS, tiltOS) > 1e-6)
                    nb = normalize(n - TransformObjectToWorldDir(tiltOS, false) / max(length(TransformObjectToWorldDir(float3(1.0, 0.0, 0.0), false)), 1e-4));
                float litRelief = LongOrbitDiffuse(dot(nb, toSun), wrap);
                half3 ambient = _Ambient * half3(0.82, 0.9, 1.12);
                half3 light = ambient + (1.0 - _Ambient) * (half)lit * _LongOrbitSunColor.rgb;
                half3 groundLight = ambient + (1.0 - _Ambient) * (half)litRelief * _LongOrbitSunColor.rgb;

                // Sea glint: a sharp sun highlight over a broad sheen, on the day side only.
                float3 halfway = normalize(toSun + toEye);
                float nh = saturate(dot(n, halfway));
                float glint = (pow(nh, 120.0) * 1.3 + pow(nh, 16.0) * 0.12) * water * _Gloss * saturate(ndl * 4.0);

                half3 surface = col * groundLight + glint * _LongOrbitSunColor.rgb;

                // Lava and other self-glowing lowlands, and glowing cracks.
                float glow = (1.0 - smoothstep(_EmitLevel - 0.03, _EmitLevel + 0.03, h)) * step(0.001, _EmitLevel);
                surface += col * glow * _EmitStrength;
                surface += _CrackColor.rgb * (half)(crack * (0.6 + 0.4 * crack) * _Cracks.w);

                // Cloud layer drifting slowly around the axis.
                float cloud = 0.0;
                [branch] if (_Cloud.y > 0.001)
                {
                    float drift = _Time.y * _Cloud.w;
                    float cd = cos(drift), sd = sin(drift);
                    float3 cp = float3(dir.x * cd - dir.z * sd, dir.y * 1.6, dir.x * sd + dir.z * cd);
                    float cloudField = LongOrbitFbm(cp * _Cloud.z + _Seed.zyx + 5.0, LongOrbitResolve(_Cloud.z * 8.27, dirPx));
                    cloud = smoothstep(_Cloud.x, _Cloud.x + 0.08, cloudField) * _Cloud.y;
                    surface = lerp(surface, _CloudColor.rgb * light, (half)cloud);
                }

                // Night-side city lights on colonised worlds: warm dots in hashed direction cells,
                // clustered round the colony and thinned by the grain noise. Uniform branch: only
                // worlds with a colony pay for it. The pixel footprint is taken outside the branch,
                // since screen-space derivatives must not be taken inside flow control.
                [branch] if (_CityLights > 0.001)
                {
                    float toCity = dot(dir, _CityDir.xyz);
                    float spread = smoothstep(_CityDir.w, lerp(_CityDir.w, 1.0, 0.45), toCity);
                    float3 cityP = dir * 46.0 + _Seed.xyz;
                    float3 cell = floor(cityP);
                    float pick = LongOrbitHash(cell);
                    float3 centre = cell + 0.3 + 0.4 * frac(pick * float3(13.13, 71.71, 37.37));
                    // The dot grows with the pixel footprint and dims to match, so far away it
                    // becomes a faint warm haze instead of sparkling.
                    float rad = 0.2 + dirPx * 46.0;
                    float3 off = cityP - centre;
                    off -= dir * dot(off, dir);   // across the surface only (see the sky's star cells)
                    float spot = saturate(1.0 - length(off) / rad);
                    float has = step(1.0 - spread * 0.22 * (0.4 + grain), frac(pick * 7.77 + 0.3));
                    float night = 1.0 - smoothstep(-0.25, 0.02, ndl);
                    float cityGlow = spot * spot * has * night * (1.0 - water) * (1.0 - cloud * 0.7) * (0.2 / rad);
                    surface += half3(1.0, 0.72, 0.38) * cityGlow * _CityLights * 1.3;
                }

                // Atmosphere rim on the lit limb, with only a faint trace round the night side.
                float ndv = saturate(dot(n, toEye));
                float fresnel = pow(1.0 - ndv, _RimPower) * _RimStrength;
                surface += _RimColor.rgb * (half)(fresnel * (0.06 + 0.94 * smoothstep(-0.2, 0.5, ndl)));

                // Terminator glow: the atmosphere colour bleeds a little into the night side along
                // the day/night line. Scales with the rim strength, so airless rock barely shows it.
                float term = saturate(1.0 - abs(ndl + 0.05) * 3.5);
                surface += _RimColor.rgb * (half)(term * term * _Terminator * _RimStrength * 0.15);

                // Stars ignore external light and simply glow, with a hot rim at the limb.
                half3 star = col * _SelfLit * (0.75 + 0.5 * ndv) + _ColD.rgb * (pow(1.0 - ndv, 3.0) * 0.35 * _SelfLit);
                surface = lerp(surface, star, saturate(_SelfLit));

                return half4(surface, 1.0);
            }

            half4 frag(Varyings i) : SV_Target
            {
                // Derivatives for the baked path, taken here at the top level and never inside flow
                // control (undefined on GLES and Metal). The classic path does not use them.
                float3 dirT = normalize(i.dirOS);
                float3 dirDx = ddx(dirT);
                float3 dirDy = ddy(dirT);
                float ndvT = saturate(dot(normalize(i.normalWS), normalize(_WorldSpaceCameraPos.xyz - i.positionWS)));
                // The limb fade's input: the larger of the mesh's and the sphere's view angle. The
                // sculpted mesh (rocky and volcanic relief) has facets facing away from the camera
                // well inside the disc; the sphere's angle keeps them in, so only the silhouette fades.
                float ndvSph = saturate(dot(dirT, normalize(TransformWorldToObject(_WorldSpaceCameraPos.xyz) - i.dirOS)));
                float ndvLimb = max(ndvT, ndvSph);
                float ndvPx = fwidth(ndvLimb);
                [branch] if (_Baked > 0.5)
                    return FragBaked(i, dirT, dirDx, dirDy, ndvLimb, ndvPx);
                return FragClassic(i);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex vertDepth
            #pragma fragment fragDepth
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings vertDepth(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return o;
            }

            half4 fragDepth(Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }
    }
    Fallback Off
}
