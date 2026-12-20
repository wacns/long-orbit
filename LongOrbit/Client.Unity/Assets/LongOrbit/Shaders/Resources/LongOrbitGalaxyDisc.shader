// The galaxy map's spiral disc (Client/GalaxyArt.cs). Two passes share one material:
//  - pass 1 "Bake" is drawn once per seed with Graphics.Blit(null, rt, mat, 1) into a square,
//    linear ARGB32 render texture: 2-4 logarithmic arms (pitch from the seed), domain-warped fbm
//    dust lanes in front of them, a warm core bulge and pink H-II knots along the arms. Output
//    peaks near 1 and fades to exactly 0 before the texture's edge. Its LightMode is never drawn by URP.
//  - pass 0 "Forward" shows the bake on a quad under the star plane, additively, at _Brightness,
//    times the explored mask (64x64, mapped over the map by _MaskRect): explored space is brighter.
// No keywords: Low quality only lowers _Octaves and the bake size. Nothing here animates.
// Drawn with no texture (the warm-up's plain quad), pass 0 adds black.
Shader "LongOrbit/GalaxyDisc"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Baked Disc", 2D) = "black" {}
        [NoScaleOffset] _MaskTex ("Explored Mask", 2D) = "white" {}
        _MaskRect ("Mask Rect (xy min xz, zw 1/size)", Vector) = (0,0,0,0)
        _Brightness ("Brightness", Range(0,1)) = 0.6
        _MaskFloor ("Unexplored Level", Range(0,1)) = 0.6
        _Seed ("Seed (xyz offset, w turn)", Vector) = (0,0,0,0)
        _Arms ("Arm Count", Range(2,4)) = 2
        _Pitch ("Arm Pitch (tan)", Range(0.1,0.6)) = 0.3
        _ArmColor ("Arm Color", Color) = (0.55,0.68,1,1)
        _CoreColor ("Core Color", Color) = (1,0.8,0.55,1)
        _KnotColor ("H-II Knot Color", Color) = (1,0.42,0.66,1)
        _DustK ("Dust Absorption", Range(0,6)) = 2.5
        _Octaves ("Octaves", Range(2,8)) = 7
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-100" "IgnoreProjector"="True" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _MaskRect;
            half _Brightness;
            half _MaskFloor;
            float4 _Seed;
            float _Arms;
            float _Pitch;
            half4 _ArmColor;
            half4 _CoreColor;
            half4 _KnotColor;
            float _DustK;
            float _Octaves;
        CBUFFER_END

        TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
        TEXTURE2D(_MaskTex); SAMPLER(sampler_MaskTex);
        ENDHLSL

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

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 maskUV : TEXCOORD1;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(positionWS);
                o.uv = input.uv;
                o.maskUV = (positionWS.xz - _MaskRect.xy) * _MaskRect.zw;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half3 c = (half3)SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).rgb;
                half m = (half)SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, i.maskUV).r;
                c *= _Brightness * lerp(_MaskFloor, (half)1.0, m);
                // Interleaved gradient noise, about one 8-bit step, so the soft gradients do not band.
                float ign = frac(52.9829189 * frac(dot(i.positionCS.xy, float2(0.06711056, 0.00583715))));
                c = max(c + (half)((ign - 0.5) / 255.0) * step((half)0.002, c.g), (half)0.0);
                return half4(c, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Bake"
            Tags { "LightMode"="LOBake" }
            Blend Off
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vertBake
            #pragma fragment fragBake

            struct BakeAttributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct BakeVaryings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            // Blit's quad has uv 0..1 over the target: the clip position comes from it directly, so the
            // bake does not depend on the matrices Blit sets. Where the target is flipped the disc is
            // only mirrored, which changes nothing a player can see.
            BakeVaryings vertBake(BakeAttributes input)
            {
                BakeVaryings o;
                o.uv = input.uv;
                o.positionCS = float4(input.uv * 2.0 - 1.0, 0.5, 1.0);
                return o;
            }

            // Hash without sine (Dave Hoskins): stable at float precision on every GPU.
            float2 GxHash22(float2 p)
            {
                float3 p3 = frac(p.xyx * float3(0.1031, 0.1030, 0.0973));
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.xx + p3.yz) * p3.zy) * 2.0 - 1.0;
            }

            // 2D gradient noise, about -0.7..0.7, quintic fade.
            float GxNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = p - i;
                float2 u = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
                float a = dot(GxHash22(i), f);
                float b = dot(GxHash22(i + float2(1.0, 0.0)), f - float2(1.0, 0.0));
                float c = dot(GxHash22(i + float2(0.0, 1.0)), f - float2(0.0, 1.0));
                float d = dot(GxHash22(i + float2(1.0, 1.0)), f - float2(1.0, 1.0));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            // fbm with up to 8 octaves, stopping after the whole number `octaves` (uniform across the
            // bake, so the loop exit is coherent and Low really does less work).
            float GxFbm(float2 p, float octaves)
            {
                float sum = 0.0, amp = 0.5;
                [loop] for (int k = 0; k < 8; k++)
                {
                    if ((float)k >= octaves) break;
                    sum += amp * GxNoise(p);
                    p = float2(p.x * 1.6 - p.y * 1.2, p.x * 1.2 + p.y * 1.6) + float2(17.1, 9.3);   // turn and double
                    amp *= 0.5;
                }
                return sum;
            }

            float4 fragBake(BakeVaryings i) : SV_Target
            {
                float octaves = clamp(floor(_Octaves + 0.5), 2.0, 8.0);
                float2 p = i.uv * 2.0 - 1.0;               // -1..1 across the texture
                float r = length(p);
                float theta = atan2(p.y, p.x) + _Seed.w;

                // Two-level domain warp, so the arms fray into spurs instead of tracing perfect curves.
                float2 q = p * 2.6 + _Seed.xy;
                float2 w1 = float2(GxFbm(q, octaves), GxFbm(q + float2(5.2, 1.3), octaves));
                float2 w2 = float2(GxFbm(q + 3.0 * w1 + float2(1.7, 9.2), octaves), GxFbm(q + 3.0 * w1 + float2(8.3, 2.8), octaves));
                float rw = max(r + 0.05 * w2.x, 1e-3);
                float tw = theta + 0.45 * w2.y;

                // Logarithmic spiral: phase = arms * (theta - ln(r) / tan(pitch)).
                float pitch = max(_Pitch, 0.05);
                float arms = clamp(floor(_Arms + 0.5), 2.0, 4.0);
                float phase = arms * (tw - log(rw) / pitch);
                float arm = pow(saturate(0.5 + 0.5 * cos(phase)), 2.5);
                float armIn = smoothstep(0.04, 0.2, r);    // the arms start outside the bulge

                // Light: exponential disc lit up along the arms, clumped by noise; the bulge on top.
                float disc = exp(-rw / 0.3);
                float clump = 0.55 + 0.9 * saturate(GxFbm(p * 8.0 + _Seed.yz, octaves) + 0.45);
                float3 light = _ArmColor.rgb * disc * lerp(0.07, 1.0, arm * armIn) * clump * 1.8;
                float bulge = exp(-(r * r) / (0.14 * 0.14)) + 0.4 * exp(-r / 0.05);
                light += _CoreColor.rgb * bulge * 0.9;

                // Dust lanes on the inner (trailing) edge of each arm, filamentary, absorbing what is behind.
                float dustArm = pow(saturate(0.5 + 0.5 * cos(phase - 0.85)), 5.0);
                float dustNoise = saturate(GxFbm(p * 5.5 + _Seed.zx + w1 * 1.5, octaves) * 1.4 + 0.55);
                float dust = dustArm * dustNoise * smoothstep(0.06, 0.25, r) * (1.0 - smoothstep(0.65, 0.92, r));
                float absorb = exp(-dust * _DustK);
                light *= absorb;

                // H-II knots: small pink clusters strung along the arm crests only (not the faint
                // inter-arm disc), smaller, and dimming outward with the disc, so they read as
                // star-forming knots rather than pink confetti scattered over the whole map.
                float knotNoise = GxNoise(p * 34.0 + _Seed.xy * 3.0) + 0.5 * GxNoise(p * 68.0 + _Seed.zx);
                float knots = smoothstep(0.38, 0.6, knotNoise) * smoothstep(0.35, 0.8, arm) * armIn * (1.0 - smoothstep(0.7, 0.86, r));
                light += _KnotColor.rgb * knots * 0.9 * saturate(0.3 + 2.5 * disc) * sqrt(absorb);

                // Fade to nothing well inside the edge, then compress the peak to about 1.
                light *= 1.0 - smoothstep(0.78, 0.96, r);
                light = 1.0 - exp(-light * 1.25);
                return float4(max(light, 0.0), 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
