// Unlit vertex-colour shader with configurable blending. Used for the star, glows, the star
// field, orbit lines, route lines, selection rings and engine trails. _Soft > 0 fades a quad into a
// soft disc. _EdgeSoft > 0 anti-aliases a line or trail across its width (uv.y 0 and 1): the
// alpha ramps from each long edge (half covered on the edge itself) over max(_EdgeSoft, one
// pixel) of the half-width, measured with screen derivatives, so 1 is the old soft triangle
// profile, a small value (0.02) a crisp line with a one-pixel analytic edge, and 0 leaves the
// line as it was. _MainTex (white by default, so it changes
// nothing) multiplies rgba; _Scroll moves it along uv.x (per second, x _LO_MotionScale), for the
// tiled engine-trail noise.
// _DepthFade (view depth in world units, per vertex; all 0 = off, the default): x..y fades a line
// in from nothing at depth x to full at depth y, so a world-space line or trail that passes right
// by the camera (an orbit through the close-up's world, a ship skimming the lens) never cuts
// across the view as a wide band; z..w fades it from full to _FarAlpha with distance.
Shader "LongOrbit/Unlit"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (1,1,1,1)
        _Intensity ("Intensity", Range(0,8)) = 1
        _Soft ("Soft Disc Falloff", Range(0,8)) = 0
        _EdgeSoft ("Soft Line Edges", Range(0,1)) = 0
        _MainTex ("Texture (rgba multiply)", 2D) = "white" {}
        _Scroll ("Texture Scroll (uv.x per second)", Float) = 0
        _DepthFade ("Depth Fade (near hidden, near full, far start, far end)", Vector) = (0,0,0,0)
        _FarAlpha ("Alpha Beyond the Far End", Range(0,1)) = 1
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
                float4 _MainTex_ST;
                float _Scroll;
                float4 _DepthFade;
                half _FarAlpha;
            CBUFFER_END

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            float _LO_MotionScale;      // global: 0 with Reduced motion, else 1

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
                float2 uvTex : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(positionWS);
                o.color = input.color * _BaseColor;
                // Depth fade (off unless set): linear along a segment, so per vertex is exact.
                float depth = -TransformWorldToView(positionWS).z;
                if (_DepthFade.y > 0.0)
                    o.color.a *= (half)saturate((depth - _DepthFade.x) / max(_DepthFade.y - _DepthFade.x, 1e-3));
                if (_DepthFade.w > _DepthFade.z)
                    o.color.a *= lerp((half)1.0, _FarAlpha, (half)saturate((depth - _DepthFade.z) / (_DepthFade.w - _DepthFade.z)));
                o.uv = input.uv;
                // frac keeps the offset small however long the game runs (the texture tiles).
                o.uvTex = TRANSFORM_TEX(input.uv, _MainTex) + float2(frac(_Scroll * _Time.y * _LO_MotionScale), 0.0);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 c = i.color * (half4)SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uvTex);
                c.rgb *= _Intensity;
                // Distance to the nearer long edge (0 at the edges, 1 on the centre line) and its
                // change per screen pixel (the gradient's length, the same in every direction); the
                // derivatives are taken here, outside the branch.
                float across = 1.0 - abs(i.uv.y * 2.0 - 1.0);
                float acrossPx = length(float2(ddx(across), ddy(across)));
                if (_Soft > 0.0)
                {
                    half d = saturate(1.0 - length(i.uv - 0.5) * 2.0);
                    c.a *= pow(d, _Soft);
                }
                // Coverage: a pixel centre on the edge is half covered (+ half a pixel), so thin
                // lines keep their alpha instead of losing half a pixel on each side.
                if (_EdgeSoft > 0.0)
                    c.a *= (half)saturate((across + 0.5 * acrossPx) / max(max((float)_EdgeSoft, acrossPx), 1e-5));
                // Premultiply so additive (One, One) and alpha (One, OneMinusSrcAlpha) both fade correctly.
                c.rgb *= c.a;
                return c;
            }
            ENDHLSL
        }
    }
    Fallback Off
}
