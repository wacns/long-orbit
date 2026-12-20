// Animated corona around the system's star, on a camera-facing quad centred on the star. The
// star sphere hides the middle of the quad, so only the ring outside its limb shows: a thin hot
// limb line, then noisy radial rays that fade outward, slowly turning and shimmering.
// Animation comes from _Phase (seconds, advanced from script and held still under Reduced
// motion), not from _Time, so a frozen phase gives a perfectly steady corona.
// COST: 2 value-noise lookups per covered pixel plus a few exp/sin; only the quad is shaded.
Shader "LongOrbit/Corona"
{
    Properties
    {
        _BaseColor ("Star Color", Color) = (1,0.8,0.45,1)
        _HotColor ("Hot Limb Color", Color) = (1,0.95,0.85,1)
        _Intensity ("Intensity", Range(0,4)) = 1
        _Inner ("Limb Radius (quad half-size = 1)", Range(0.05,0.95)) = 0.4
        _RayLength ("Ray Length (quad half-size = 1)", Range(0.02,0.6)) = 0.15
        _Phase ("Animation Phase (seconds)", Float) = 0
        _Flicker ("Flicker", Range(0,0.3)) = 0.06
        _Seed ("Seed", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "IgnoreProjector"="True" }

        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForward" }
            Blend One One
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _HotColor;
                half _Intensity;
                float _Inner;
                float _RayLength;
                float _Phase;
                half _Flicker;
                float _Seed;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float CoronaHash(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            float CoronaNoise(float3 x)
            {
                float3 i = floor(x);
                float3 f = frac(x);
                f = f * f * (3.0 - 2.0 * f);
                float a = lerp(CoronaHash(i), CoronaHash(i + float3(1, 0, 0)), f.x);
                float b = lerp(CoronaHash(i + float3(0, 1, 0)), CoronaHash(i + float3(1, 1, 0)), f.x);
                float c = lerp(CoronaHash(i + float3(0, 0, 1)), CoronaHash(i + float3(1, 0, 1)), f.x);
                float d = lerp(CoronaHash(i + float3(0, 1, 1)), CoronaHash(i + float3(1, 1, 1)), f.x);
                return lerp(lerp(a, b, f.y), lerp(c, d, f.y), f.z);
            }

            Varyings vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.uv = input.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 c = i.uv * 2.0 - 1.0;            // -1..1 across the quad
                float r = length(c);
                float2 dir2 = c / max(r, 1e-4);          // angle as a unit vector: no atan2 seam

                // Slow rotation of the whole pattern.
                float turn = _Phase * 0.025;
                float ct = cos(turn), st = sin(turn);
                float2 rd = float2(dir2.x * ct - dir2.y * st, dir2.x * st + dir2.y * ct);

                // Broad rays and finer streaks, both evolving slowly along the third axis.
                float rays = CoronaNoise(float3(rd * 4.5, _Phase * 0.09 + _Seed));
                float fine = CoronaNoise(float3(rd * 13.0, _Phase * 0.21 + _Seed + 7.3));
                float streak = rays * 0.65 + fine * 0.35;

                float outR = max(r - _Inner, 0.0);
                float reach = _RayLength * (0.35 + 1.3 * streak * streak);
                float body = exp(-outR / reach);
                float limb = exp(-abs(r - _Inner) * 22.0);

                // Fade to nothing well before the quad's edge so its square outline never shows.
                float edge = saturate((0.98 - r) / 0.3);
                edge *= edge;

                float flicker = 1.0 + _Flicker * (0.6 * sin(_Phase * 2.3) + 0.4 * sin(_Phase * 3.7 + 1.3));
                half3 col = lerp(_BaseColor.rgb, _HotColor.rgb, saturate(limb + body * 0.35));
                float glow = (body * (0.45 + 0.55 * streak) + limb * 0.5) * edge * flicker;
                return half4(col * glow * _Intensity, 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
