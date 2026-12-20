// Soft glowing halo around a planet. Drawn on the inside faces of a slightly larger sphere, so the
// planet itself hides the middle and only the ring outside its edge is visible. Brighter on the
// side facing the star.
// SCATTERING (v0.27.0): with _Scatter = 1 (in-game halos) the shell is lit by analytic single
// scattering instead: the eye ray's chord through the shell, Rayleigh colour with its phase, a
// forward Mie lobe and a reddened sunset ring along the terminator. With _Scatter = 0 (the default:
// the app icon's halo) FragClassic runs, which is the fragment above unchanged.
Shader "LongOrbit/Atmosphere"
{
    Properties
    {
        _BaseColor ("Color", Color) = (0.5,0.7,1,1)
        _Intensity ("Intensity", Range(0,4)) = 1
        _Falloff ("Falloff", Range(0.5,6)) = 2
        _Edge ("Limb value at the planet edge", Range(0.05,1)) = 0.45
        _Scatter ("Scattering (0 = classic halo)", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" }

        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Front

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _Intensity;
                half _Falloff;
                half _Edge;
                float _Scatter;
            CBUFFER_END

            float4 _LongOrbitSunPos;
            half4 _LongOrbitSunColor;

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
                // Scattering only: the shell point, the camera and the sun in halo object space,
                // where the shell has radius 1 and the planet sqrt(1 - _Edge^2).
                float3 positionOS : TEXCOORD2;
                float3 cameraOS : TEXCOORD3;
                float3 sunOS : TEXCOORD4;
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
                o.positionOS = input.positionOS.xyz;
                o.cameraOS = TransformWorldToObject(_WorldSpaceCameraPos.xyz);
                o.sunOS = TransformWorldToObject(_LongOrbitSunPos.xyz);   // the planet is the origin
                return o;
            }

            // Analytic single scattering along the eye ray (about 50 instructions). The optical
            // depth is the classic glow profile, read at the ray's closest approach to the planet,
            // so _Intensity, _Falloff and _Edge keep their meaning and terraformed air still
            // thickens the halo.
            half4 FragScatter(Varyings i)
            {
                float3 rd = normalize(i.positionOS - i.cameraOS);
                float3 pc = i.cameraOS - rd * dot(i.cameraOS, rd);      // closest approach to the centre
                float b = length(pc);
                // 0 at the shell's edge, 1 where the ray grazes the planet (as the classic limb).
                float limb = saturate(sqrt(saturate(1.0 - b * b)) / _Edge);
                float tau = pow(limb, _Falloff) * _Intensity;
                float3 L = normalize(i.sunOS);
                float mu = dot(rd, L);
                float cosS = dot(pc, L) / max(b, 1e-4);                  // sun height at that point
                // Sunlight crossing the air is reddened, more on the long paths near the terminator:
                // a fixed Rayleigh-like extinction (blue lost first), so every world's sunset ring is
                // warm. Using the air's own colour gave warm atmospheres a cyan or blue ring.
                float path = 1.0 / (saturate(cosS + 0.1) * 4.0 + 0.4) - 0.21;
                float3 redden = exp(-float3(0.25, 0.55, 1.0) * (max(path, 0.0) * 2.0));
                float day = smoothstep(-0.3, 0.2, cosS);
                // Rayleigh (1 + mu^2) in the air's colour, and a Henyey-Greenstein Mie lobe (g 0.72)
                // that lights the rim when the star is behind the planet.
                float phaseR = 0.55 * (1.0 + mu * mu);                   // 1.1 front- or back-lit: the classic peak
                float hgBase = 1.5184 - 1.44 * mu;                        // 1 + g^2 - 2 g mu
                float phaseM = 0.0383 / (hgBase * sqrt(hgBase));          // (1 - g^2) / (4 pi) / base^1.5
                float3 sun = _LongOrbitSunColor.rgb * redden;
                float3 col = (_BaseColor.rgb * phaseR + phaseM * 0.35) * sun * (tau * day);
                // Sunset ring: the terminator band glows in the reddened light.
                float ring = exp(-cosS * cosS * 40.0);
                col += sun * (ring * tau * 0.6);
                // A trace round the night side, as the classic halo keeps.
                col += _BaseColor.rgb * (tau * 0.06);
                return half4(col, 1.0);
            }

            // The fragment from before the scattering path, unchanged (the app icon's halo).
            half4 FragClassic(Varyings i)
            {
                float3 n = normalize(i.normalWS);
                float3 toEye = normalize(_WorldSpaceCameraPos.xyz - i.positionWS);
                float3 toSun = normalize(_LongOrbitSunPos.xyz - i.positionWS);
                // Inside faces: 0 at the outer silhouette, _Edge where the shell meets the planet's edge.
                float limb = saturate(dot(-n, toEye) / _Edge);
                float glow = pow(limb, _Falloff);
                float lit = saturate(dot(n, toSun) * 0.5 + 0.6);
                return half4(_BaseColor.rgb * glow * lit * _Intensity, 1.0);
            }

            half4 frag(Varyings i) : SV_Target
            {
                [branch] if (_Scatter > 0.5)
                    return FragScatter(i);
                return FragClassic(i);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
