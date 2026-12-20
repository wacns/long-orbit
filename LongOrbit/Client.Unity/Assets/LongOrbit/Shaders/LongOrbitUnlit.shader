// Unlit vertex-colour shader with configurable blending. Used for the star, glows, the star
// field, orbit lines, route lines, selection rings and engine trails. _Soft > 0 fades a quad into a
// soft disc; _EdgeSoft > 0 fades a line or trail towards its long edges (uv.y 0 and 1).
Shader "LongOrbit/Unlit"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (1,1,1,1)
        _Intensity ("Intensity", Range(0,8)) = 1
        _Soft ("Soft Disc Falloff", Range(0,8)) = 0
        _EdgeSoft ("Soft Line Edges", Range(0,1)) = 0
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src Blend", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst Blend", Float) = 0
        [Enum(Off,0,On,1)] _ZWrite ("ZWrite", Float) = 1
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForward" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _Intensity;
                half _Soft;
                half _EdgeSoft;
                half _SrcBlend;
                half _DstBlend;
                half _ZWrite;
                half _Cull;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.color = input.color * _BaseColor;
                o.uv = input.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 c = i.color;
                c.rgb *= _Intensity;
                if (_Soft > 0.0)
                {
                    half d = saturate(1.0 - length(i.uv - 0.5) * 2.0);
                    c.a *= pow(d, _Soft);
                }
                c.a *= lerp(1.0, saturate(1.0 - abs(i.uv.y * 2.0 - 1.0)), _EdgeSoft);
                // Premultiply so additive (One, One) and alpha (One, OneMinusSrcAlpha) both fade correctly.
                c.rgb *= c.a;
                return c;
            }
            ENDHLSL
        }
    }
    Fallback Off
}
