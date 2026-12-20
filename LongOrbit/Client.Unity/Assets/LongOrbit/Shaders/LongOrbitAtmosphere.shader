// Soft glowing halo around a planet. Drawn on the inside faces of a slightly larger sphere, so the
// planet itself hides the middle and only the ring outside its edge is visible. Brighter on the
// side facing the star.
Shader "LongOrbit/Atmosphere"
{
    Properties
    {
        _BaseColor ("Color", Color) = (0.5,0.7,1,1)
        _Intensity ("Intensity", Range(0,4)) = 1
        _Falloff ("Falloff", Range(0.5,6)) = 2
        _Edge ("Limb value at the planet edge", Range(0.05,1)) = 0.45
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
            CBUFFER_END

            float4 _LongOrbitSunPos;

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
                return o;
            }

            half4 frag(Varyings i) : SV_Target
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
            ENDHLSL
        }
    }
    Fallback Off
}
