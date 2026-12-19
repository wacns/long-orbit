// Stylized lit shader for planets, ships and buildings.
// Light comes from the star at _FrontierSunPos (set from script), so every world gets a correct
// day and night side without any scene lights. Vertex colour carries the palette; its alpha is an
// emission mask (lava cracks, lit windows, engine blocks).
Shader "Frontier/Toon"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (1,1,1,1)
        _RimColor ("Rim Color", Color) = (0.45,0.7,1,1)
        _RimPower ("Rim Power", Range(0.5,8)) = 3
        _RimStrength ("Rim Strength", Range(0,3)) = 0.5
        _Ambient ("Ambient", Range(0,1)) = 0.3
        _Emission ("Emission", Range(0,8)) = 1.5
        _Desaturate ("Desaturate", Range(0,1)) = 0
        _Unlit ("Ignore Sun", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _RimColor;
            half _RimPower;
            half _RimStrength;
            half _Ambient;
            half _Emission;
            half _Desaturate;
            half _Unlit;
        CBUFFER_END

        float4 _FrontierSunPos;
        half4 _FrontierSunColor;
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half4 color : COLOR;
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
                o.color = input.color;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half3 n = normalize(i.normalWS);
                half3 toSun = normalize(_FrontierSunPos.xyz - i.positionWS);
                half3 toEye = normalize(_WorldSpaceCameraPos.xyz - i.positionWS);

                half3 albedo = i.color.rgb * _BaseColor.rgb;
                half grey = dot(albedo, half3(0.299, 0.587, 0.114));
                albedo = lerp(albedo, half3(grey, grey, grey), _Desaturate);

                // Wrapped diffuse keeps the terminator soft and the night side readable.
                half wrapped = saturate(dot(n, toSun) * 0.6 + 0.4);
                half lit = lerp(wrapped * wrapped, 1.0, _Unlit);
                half3 light = _Ambient + (1.0 - _Ambient) * lit * _FrontierSunColor.rgb;

                half fresnel = pow(1.0 - saturate(dot(n, toEye)), _RimPower) * _RimStrength;
                half3 rim = _RimColor.rgb * fresnel * (0.25 + 0.75 * lit);

                half3 emission = albedo * i.color.a * _Emission;
                return half4(albedo * light + rim + emission, 1.0);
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
