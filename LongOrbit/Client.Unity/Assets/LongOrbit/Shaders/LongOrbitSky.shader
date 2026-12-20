// The sky backdrop, on the inside of a large sphere that follows the camera, first in the frame
// and without depth, so everything else draws over it and zooming or panning never moves it.
//
// BAKED PATH (_LO_SkyCubeReady > 0.5): the per-system nebula baked by Hidden/LongOrbit/SkyBake
// into the global cube _LO_SkyCube (stored rgb = HDR * 0.5, decoded x2 here), plus crisp
// procedural stars on top: a 2D grid on the six cube faces (tangent-warped so cells are nearly
// equal in angle), each pixel testing its own and the 8 neighbour cells, so no star is ever cut
// into a dash. Gaussian cores of sigma _StarSigmaPx screen pixels (measured from fwidth of the
// view direction), power-law magnitudes, blackbody colours from the global _LO_BlackbodyLut, 3x
// _BandBoost density inside the _Band great circle, a twinkle of at most 3% (x _LO_MotionScale)
// and a small dither. Stars in a face's outermost cells sit 3 sigma (at most 0.45 cell) inside it, so none spills over a seam.
// COST (baked): 1 cube fetch + 1 LUT fetch + 9 cells of about 25 instructions (hash and
// tests) + about 30 more for each cell that holds a star (12% of cells, 36% in the band):
// about 300 instructions on average, 540 at worst, against 720 (High) / 400 (Low) for the
// procedural path (fxc counts).
//
// PROCEDURAL PATH (otherwise: before the first bake, with -noart or on any failure), unchanged:
// computed per pixel from the view direction only (no texture maps).
// Layers: a deep indigo base with broad variation, a faint dusty band along a great circle,
// teal and violet wisps from fbm noise, a few soft bright cores, thin dark dust lanes and a
// fine layer of tiny stars from hashed direction cells. Kept dark on purpose: the peak is far
// below the planets and the bloom threshold.
// COST: High = 4 fbm octaves + 2 single noises (6 value-noise lookups, ~500 ALU per pixel);
// Low (_Octaves 2) = 2 octaves + 1 noise, no dust lanes (3 lookups, ~260 ALU). The octave and
// dust switches are uniform branches on a material float, so every pixel takes the same path.
Shader "LongOrbit/Sky"
{
    Properties
    {
        _BaseColor ("Deep Space", Color) = (0.020,0.026,0.090,1)
        _BaseColor2 ("Deep Space Variation", Color) = (0.040,0.030,0.115,1)
        _TealColor ("Teal Wisps", Color) = (0.030,0.135,0.165,1)
        _VioletColor ("Violet Wisps", Color) = (0.145,0.042,0.185,1)
        _DustColor ("Dusty Band", Color) = (0.075,0.062,0.085,1)
        _CoreColor ("Bright Cores", Color) = (0.20,0.16,0.24,1)
        _Seed ("Noise Offset xyz, teal/violet bias w", Vector) = (0,0,0,0.5)
        _Band ("Band Plane Normal xyz, sharpness w", Vector) = (0.94,0.2,0.28,7)
        _CoreA ("Core A direction xyz, strength w", Vector) = (0.35,-0.62,0.70,0.8)
        _CoreB ("Core B direction xyz, strength w", Vector) = (-0.70,-0.45,0.55,0.6)
        _CoreC ("Core C direction xyz, strength w", Vector) = (0.10,-0.40,-0.91,0.45)
        _Nebula ("Nebula Strength", Range(0,2)) = 1
        _DustDark ("Dust Lane Darkness", Range(0,1)) = 0.55
        _Octaves ("Octaves (2 Low, 4 High)", Range(2,4)) = 4
        _StarDensity ("Fine Star Cells per Radian", Range(40,400)) = 170
        _StarAmount ("Fine Star Share of Cells", Range(0,0.3)) = 0.02
        _StarBright ("Fine Star Brightness", Range(0,2)) = 0.55
        _StarSigmaPx ("Baked Path: Star Core Sigma (px, at most 0.7)", Float) = 0.7
        _BandBoost ("Baked Path: Star Density in the Band", Float) = 3
    }
    SubShader
    {
        Tags { "RenderType"="Background" "RenderPipeline"="UniversalPipeline" "Queue"="Background" "PreviewType"="Skybox" }

        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForward" }
            ZWrite Off
            ZTest LEqual
            Cull Front

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "LongOrbitSpaceNoise.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _BaseColor2;
                half4 _TealColor;
                half4 _VioletColor;
                half4 _DustColor;
                half4 _CoreColor;
                float4 _Seed;
                float4 _Band;
                float4 _CoreA;
                float4 _CoreB;
                float4 _CoreC;
                half _Nebula;
                half _DustDark;
                float _Octaves;
                float _StarDensity;
                float _StarAmount;
                half _StarBright;
                float _StarSigmaPx;
                float _BandBoost;
            CBUFFER_END

            // Globals (outside the per-material buffer). The space driver sets the cube, its ready
            // flag and the seed; the art seam sets the motion scale; Blackbody.cs binds the LUT.
            TEXTURECUBE(_LO_SkyCube);
            SAMPLER(sampler_LO_SkyCube);
            float _LO_SkyCubeReady;     // 1 only while a fully baked cube is bound
            float _LO_SkySeed;          // 0..1, changes with the baked sky
            float _LO_MotionScale;      // 0 with Reduced motion, else 1
            TEXTURE2D(_LO_BlackbodyLut);
            SAMPLER(sampler_LO_BlackbodyLut);

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 dirOS : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            // Crisp procedural stars over the baked sky (see the header). d is the unit view
            // direction, pixelAngle the size of one screen pixel in radians, pixel its position.
            half3 BakedStars(float3 d, float pixelAngle)
            {
                // Face of the cube and the face coordinates, tangent-warped to -1..1 in angle.
                float3 a = abs(d);
                bool fx = a.x >= a.y && a.x >= a.z;
                bool fy = !fx && a.y >= a.z;
                float2 uv = fx ? d.zy / a.x : (fy ? d.xz / a.y : d.xy / a.z);
                float face = fx ? (d.x > 0.0 ? 0.0 : 1.0) : (fy ? (d.y > 0.0 ? 2.0 : 3.0) : (d.z > 0.0 ? 4.0 : 5.0));
                float cellsPerFace = max(floor(_StarDensity * 1.5707963 + 0.5), 8.0);
                float2 g = (atan(uv) * 0.63661977 + 0.5) * cellsPerFace;   // 0..cellsPerFace
                float2 cell = floor(g);

                // Gaussian sigma in cells; capped at a quarter cell so a star never reaches past
                // the neighbour cells. A capped star is drawn smaller, so its peak rises to keep
                // its energy (at most 4x).
                float pxCells = pixelAngle * _StarDensity;
                float wanted = clamp(_StarSigmaPx, 0.2, 0.7) * pxCells;
                float sigma = max(min(wanted, 0.25), 1e-4);
                float energy = min((wanted * wanted) / (sigma * sigma), 4.0);
                float inv2s2 = 0.5 / (sigma * sigma);

                // Share of cells with a star: denser in the band, and corrected for the cell's
                // solid angle (cells near the face corners are slightly smaller).
                float3 bn = _Band.xyz * rsqrt(max(dot(_Band.xyz, _Band.xyz), 1e-6));
                float bd = dot(d, bn);
                float band = exp(-bd * bd * _Band.w);
                float2 uv2 = uv * uv;
                float area = (1.0 + uv2.x) * (1.0 + uv2.y) * rsqrt(pow(1.0 + uv2.x + uv2.y, 3.0));
                float share = saturate(_StarAmount * 6.0) * (1.0 + (max(_BandBoost, 1.0) - 1.0) * band) * area;

                // Stars in a face's outermost cells are kept 3 sigma (0.15..0.45 cell) off the face's
                // edge, so none is cut by the seam and the edge cells are not left empty.
                float edgeInset = clamp(3.0 * sigma, 0.15, 0.45);
                float salt = face * 97.0 + _LO_SkySeed * 613.0 + _Seed.x * 3.1 + _Seed.y * 0.37;
                float twinkleTime = _Time.y * _LO_MotionScale;
                float lum = 0.0;
                float lumU = 0.0;
                [unroll] for (int y = -1; y <= 1; y++)
                [unroll] for (int x = -1; x <= 1; x++)
                {
                    float2 c = cell + float2(x, y);
                    float4 h = LOSHash43(float3(c, salt));
                    // Only the face's own cells (not the neighbours past its edge, -1 and cellsPerFace):
                    // every star stays inside its own face.
                    float inside = step(-0.5, c.x) * step(c.x, cellsPerFace - 0.5) * step(-0.5, c.y) * step(c.y, cellsPerFace - 0.5);
                    // Most cells are empty (and neighbouring pixels share cells), so the rest is skipped.
                    [branch] if (h.x < share && inside > 0.5)
                    {
                        float2 edge = 1.0 - step(0.5, c) * step(c, cellsPerFace - 1.5);   // 1 on an outermost row/column
                        float2 inset = lerp(float2(0.15, 0.15), float2(edgeInset, edgeInset), edge);
                        float2 o = g - (c + inset + (1.0 - 2.0 * inset) * h.yz);
                        // Power law: N(>L) ~ L^-1.5, from 0.05 (barely there) up to 3, before _StarBright.
                        float L = min(0.05 * pow(max(h.w, 1e-4), -0.6667), 3.0);
                        float tw = 1.0 + 0.03 * sin(twinkleTime * (1.3 + 2.1 * frac(h.w * 7.31)) + h.w * 40.0);
                        float v = L * tw * exp(-dot(o, o) * inv2s2);
                        lum += v;
                        // Temperature 3000-25000 K, weighted towards cool stars, as LUT u.
                        lumU += v * lerp(0.195, 0.854, pow(frac(h.w * 61.7 + h.x * 17.3), 1.3));
                    }
                }
                float u = lumU / max(lum, 1e-5);
                half3 tint = (half3)SAMPLE_TEXTURE2D_LOD(_LO_BlackbodyLut, sampler_LO_BlackbodyLut, float2(u, 0.5), 0).rgb;
                tint = lerp(tint, half3(1.0, 1.0, 1.0), 0.2);   // hot cores read whiter
                return tint * (half)(lum * energy * _StarBright);
            }

            float SkyHash(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            float SkyNoise(float3 x)
            {
                float3 i = floor(x);
                float3 f = frac(x);
                f = f * f * (3.0 - 2.0 * f);
                float a = lerp(SkyHash(i), SkyHash(i + float3(1, 0, 0)), f.x);
                float b = lerp(SkyHash(i + float3(0, 1, 0)), SkyHash(i + float3(1, 1, 0)), f.x);
                float c = lerp(SkyHash(i + float3(0, 0, 1)), SkyHash(i + float3(1, 0, 1)), f.x);
                float d = lerp(SkyHash(i + float3(0, 1, 1)), SkyHash(i + float3(1, 1, 1)), f.x);
                return lerp(lerp(a, b, f.y), lerp(c, d, f.y), f.z);
            }

            // Two octaves always, a third and fourth only when the material asks for them (High).
            float SkyFbm(float3 p)
            {
                float sum = SkyNoise(p) * 0.5;
                sum += SkyNoise(p * 2.03 + 11.7) * 0.25;
                float norm = 0.75;
                [branch] if (_Octaves > 2.5)
                {
                    sum += SkyNoise(p * 4.11 + 23.1) * 0.125;
                    norm += 0.125;
                }
                [branch] if (_Octaves > 3.5)
                {
                    sum += SkyNoise(p * 8.27 + 41.3) * 0.0625;
                    norm += 0.0625;
                }
                return sum / norm;
            }

            // A soft blob around a direction: a tight core plus a wide halo.
            float SkyCore(float3 d, float4 core)
            {
                float c = dot(d, core.xyz) - 1.0;   // 0 at the centre, down to -2 opposite
                return core.w * (exp(c * 28.0) + 0.35 * exp(c * 6.0));
            }

            Varyings vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                // The sphere is centred on the camera and never rotated, so the object-space
                // position is the view direction (exact per pixel once normalised).
                o.dirOS = input.positionOS.xyz;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.dirOS);
                // Derivatives first, outside any branch (both paths use them).
                float3 dPx = fwidth(d);

                [branch] if (_LO_SkyCubeReady > 0.5)
                {
                    half3 baked = (half3)(SAMPLE_TEXTURECUBE_LOD(_LO_SkyCube, sampler_LO_SkyCube, d, 0).rgb * 2.0);
                    baked += BakedStars(d, length(dPx) * 0.70710678);
                    // A quarter of a decoded 8-bit step of dither breaks the cube's contours.
                    baked += (half)((LOSIgn(i.positionCS.xy) - 0.5) * (1.0 / 255.0));
                    return half4(max(baked, 0.0), 1.0);
                }

                float3 p = d * 2.1 + _Seed.xyz;

                // Broad, very low-frequency field: base variation, where the clouds gather, their
                // tint, and a free domain warp for the wisps.
                float broad = SkyNoise(d * 1.3 + _Seed.zxy);
                float3 q = p + (broad - 0.5) * float3(1.3, -0.9, 1.0);
                float n = SkyFbm(q);

                // Faint dusty band along a great circle (plane normal _Band.xyz).
                float bd = dot(d, _Band.xyz);
                float band = exp(-bd * bd * _Band.w);

                float cores = SkyCore(d, _CoreA) + SkyCore(d, _CoreB) + SkyCore(d, _CoreC);

                // Wisps live mostly in the band and around the cores.
                float region = saturate(0.2 + band * 0.7 + cores * 0.8 + (broad - 0.5) * 0.6);
                float wisps = smoothstep(0.40, 0.86, n) * region;
                half3 tint = lerp(_TealColor.rgb, _VioletColor.rgb, saturate(broad * 1.6 - 0.3 + (_Seed.w - 0.5)));

                // Thin dark filaments (ridged noise), only on High.
                float lane = 0.0;
                [branch] if (_Octaves > 2.5)
                {
                    float dn = SkyNoise(q * 3.1 + 17.0);
                    float ridge = 1.0 - abs(dn * 2.0 - 1.0);
                    lane = smoothstep(0.78, 0.96, ridge) * saturate(band * 1.2 + wisps * 1.5) * _DustDark;
                }

                half3 col = lerp(_BaseColor.rgb, _BaseColor2.rgb, broad);
                col += _DustColor.rgb * band * (0.45 + 0.55 * n);
                col += tint * wisps * _Nebula;
                col += _CoreColor.rgb * cores * n * n * _Nebula;
                col *= 1.0 - lane;

                // Tiny stars: one hashed candidate per direction cell, jittered inside the cell.
                // The disc grows with the pixel footprint (fwidth) and dims to match, so it neither
                // vanishes nor sparkles when it is smaller than a pixel.
                float3 sp = d * _StarDensity + _Seed.xyz * 7.0;
                float3 cell = floor(sp);
                float pick = SkyHash(cell);
                float3 centre = cell + 0.3 + 0.4 * frac(pick * float3(13.13, 71.71, 37.37));
                float px = length(dPx * _StarDensity);   // = length(fwidth(sp)): _StarDensity is uniform
                float rad = 0.16 + px;
                // Measure across the sphere only: a centre off the sphere radially would otherwise
                // be lost, and near the grid axes that offset is shared by whole rings of cells.
                float3 off = sp - centre;
                off -= d * dot(off, d);
                float spark = saturate(1.0 - length(off) / rad);
                spark *= spark;
                float amount = _StarAmount * (1.0 + band * 1.5) * (1.0 - lane);
                float has = step(1.0 - amount, frac(pick * 7.77 + 0.3));
                float bright = (0.35 + 0.65 * frac(pick * 113.7)) * (0.16 / rad);
                half3 starTint = lerp(half3(0.75, 0.85, 1.0), half3(1.0, 0.9, 0.78), frac(pick * 53.3));
                col += starTint * (has * spark * bright * _StarBright);

                // Banding in the dark gradients is handled by the camera's dithering (GameApp), which
                // dithers after tonemapping, where an 8-bit step is the same size at every level.
                return half4(max(col, 0.0), 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
