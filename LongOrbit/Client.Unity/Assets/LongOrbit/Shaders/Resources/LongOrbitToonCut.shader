// LongOrbit/Toon with the construction reveal (_BuildCut): a building going up is cut away above
// the reveal height, with a glowing band under the edge, and both faces are drawn so the half-built
// shell shows a dark inside. Only the model of a building under construction uses it, so LongOrbit/Toon
// never clips. Same Properties and per-material block as LongOrbit/Toon (SRP Batcher); the code is
// in ../LongOrbitToon.hlsl. Loaded with Resources.Load by WorldView.Hardware.
Shader "LongOrbit/ToonCut"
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
        _HullDetail ("Hull Detail", Float) = 0
        _PaintA ("Paint A", Color) = (0.55,0.57,0.60,1)
        _PaintB ("Paint B", Color) = (0.35,0.37,0.40,1)
        _HullTile ("Hull Detail Tiles Per Unit", Float) = 2
        _WindowCell ("Window Cell", Float) = 0.06
        _WindowBoost ("Window Boost", Float) = 1
        _BuildCut ("Build Cut Height", Float) = -1
        _BuildCutWidth ("Build Cut Band Width", Float) = 0.04
        [HDR] _BuildCutColor ("Build Cut Colour", Color) = (0.4,1.6,1.5,1)
        _GroundColor ("Ground Colour", Color) = (0.08,0.07,0.06,0)
        _GroundPos ("Ground Centre", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        HLSLINCLUDE
        #define LONGORBIT_TOON_CUT 1
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "../LongOrbitToon.hlsl"
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForward" }
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma target 3.5
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Off

            HLSLPROGRAM
            #pragma vertex vertDepth
            #pragma fragment fragDepth
            #pragma multi_compile_instancing
            ENDHLSL
        }
    }
    Fallback Off
}
