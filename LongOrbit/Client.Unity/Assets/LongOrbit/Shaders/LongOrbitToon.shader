// Stylized lit shader for planets, ships and buildings.
// Light comes from the star at _LongOrbitSunPos (set from script), so every world gets a correct
// day and night side without any scene lights. Vertex colour carries the palette; its alpha is an
// emission mask (lava cracks, lit windows, engine blocks).
Shader "LongOrbit/Toon"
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
        _SeamScale ("Panel Seam Scale", Range(1,40)) = 8
        _SeamStrength ("Panel Seam Strength", Range(0,1)) = 0.2
        _NoiseScale ("Surface Variation Scale", Range(0.5,40)) = 5
        _NoiseStrength ("Surface Variation Strength", Range(0,0.3)) = 0.07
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
            float _SeamScale;
            half _SeamStrength;
            float _NoiseScale;
            half _NoiseStrength;
        CBUFFER_END

        float4 _LongOrbitSunPos;
        half4 _LongOrbitSunColor;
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
                float3 positionOS : TEXCOORD2;  // object space, nudged just inside the face
                half3 seamMask : TEXCOORD3;     // which object axes may draw seams on this face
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
                // Nudged inward so a face lying exactly on a grid plane never straddles two cells.
                o.positionOS = input.positionOS.xyz - input.normalOS * 0.002;
                // Seams run along the axes a face extends in; the axis closest to its normal is
                // masked out, so a face sitting on a grid plane does not go dark all over.
                o.seamMask = saturate((0.9 - abs((half3)input.normalOS)) * 5.0);
                o.color = input.color;
                return o;
            }

            // Sin-free hash, 0..1, for one value per integer cell.
            float LongOrbitHash13(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.zyx + 31.32);
                return frac((p.x + p.y) * p.z);
            }

            // Albedo multiplier for surface detail without textures: faint panel seams on a grid
            // aligned to the object axes, a slight tint per panel and a soft large-scale variation.
            // Seams and panel tint fade out where panels shrink to a few pixels, so small or distant
            // buildings do not shimmer.
            half LongOrbitSurfaceDetail(float3 positionOS, half3 seamMask)
            {
                float3 p = positionOS * _SeamScale;
                float3 fw = max(fwidth(p), 1e-4);
                float3 dist = abs(frac(p + 0.5) - 0.5);                 // distance to the nearest grid line, in cells
                half3 seams = (half3)saturate(1.0 - (dist - 0.03) / fw); // thin line, about a pixel wider, anti-aliased
                half seam = max(max(seams.x * seamMask.x, seams.y * seamMask.y), seams.z * seamMask.z);
                half fade = (half)saturate(1.5 - max(fw.x, max(fw.y, fw.z)) * 6.0);

                half panel = (half)LongOrbitHash13(floor(p) + 17.0) * 2.0 - 1.0;
                float3 q = positionOS * _NoiseScale;
                half soft = (half)(sin(q.x * 1.7 + sin(q.z * 1.3)) * sin(q.y * 1.9 + q.z * 0.6 + q.x * 0.4));
                half variation = soft * 0.6 + panel * 0.4 * fade;

                return (1.0 - seam * fade * _SeamStrength) * (1.0 + variation * _NoiseStrength);
            }

            half4 frag(Varyings i) : SV_Target
            {
                half3 n = normalize(i.normalWS);
                half3 toSun = normalize(_LongOrbitSunPos.xyz - i.positionWS);
                half3 toEye = normalize(_WorldSpaceCameraPos.xyz - i.positionWS);

                half3 albedo = i.color.rgb * _BaseColor.rgb;
                half grey = dot(albedo, half3(0.299, 0.587, 0.114));
                albedo = lerp(albedo, half3(grey, grey, grey), _Desaturate);
                // Detail only touches the lit surface: emissive parts keep their exact colour.
                half detail = lerp(LongOrbitSurfaceDetail(i.positionOS, i.seamMask), 1.0, saturate(i.color.a));

                // Wrapped diffuse keeps the terminator soft and the night side readable.
                half wrapped = saturate(dot(n, toSun) * 0.6 + 0.4);
                half lit = lerp(wrapped * wrapped, 1.0, _Unlit);
                half3 light = _Ambient + (1.0 - _Ambient) * lit * _LongOrbitSunColor.rgb;

                half fresnel = pow(1.0 - saturate(dot(n, toEye)), _RimPower) * _RimStrength;
                half3 rim = _RimColor.rgb * fresnel * (0.25 + 0.75 * lit);

                half3 emission = albedo * i.color.a * _Emission;
                return half4(albedo * detail * light + rim + emission, 1.0);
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
