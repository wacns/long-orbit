// Procedural nebula backdrop, computed per pixel from the view direction only (no texture maps).
// Drawn on the inside of a large sphere that follows the camera, first in the frame and without
// depth, so everything else draws over it and zooming or panning never moves it.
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
            CBUFFER_END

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
                float px = length(fwidth(sp));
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
