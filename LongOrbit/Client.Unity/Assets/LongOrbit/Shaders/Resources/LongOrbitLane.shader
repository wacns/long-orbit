// Every jump lane of the galaxy map in one mesh (Client/GalaxyArt.cs). Each lane is a ribbon of
// 4 vertices that the vertex shader turns to face the camera and widens to at least a few pixels;
// the fragment draws a soft Gaussian core (windowed to 0 at the ribbon's edges) whose width never drops below 1.5 px (fwidth), so far
// lanes stay smooth and unbroken without MSAA. Premultiplied alpha.
//
// VERTEX LAYOUT (4 per lane: start -, start +, end -, end +; triangles 0,1,2 1,3,2)
//   POSITION  float3  this end of the lane, object space
//   TEXCOORD0 float4  xyz the other end; w the side: -1/+1 at the start, -2/+2 at the end
//   TEXCOORD1 float4  x distance from the start (map units); y core half width (map units);
//                     z pattern: 0 faint solid, 1 dashed (charted), 2 solid with travelling pulses
//                     (open), 3 braided double strand (sector gate); w phase offset 0..1
//   COLOR             rgb colour, a opacity
// The four patterns differ in a still frame; motion (pulses, the dash shimmer, the braid's twist)
// is multiplied by _LO_MotionScale, and the pulses are off at Low quality. No keywords.
// Drawn with no vertex data (the warm-up's plain quad) every triangle collapses: nothing shows.
Shader "LongOrbit/Lane"
{
    Properties
    {
        _Intensity ("Intensity", Range(0,4)) = 1.8
        _DashPeriod ("Dash Period (map units)", Float) = 1.6
        _DashDuty ("Dash Duty", Range(0.1,0.9)) = 0.56
        _PulsePeriod ("Pulse Period (map units)", Float) = 3.2
        _PulseSpeed ("Pulse Speed (map units per second)", Float) = 1.2
        _BraidPeriod ("Gate Braid Period (map units)", Float) = 1.4
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-50" "IgnoreProjector"="True" }

        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _Intensity;
                float _DashPeriod;
                float _DashDuty;
                float _PulsePeriod;
                float _PulseSpeed;
                float _BraidPeriod;
            CBUFFER_END

            // Globals (ArtCatalog.ApplyQuality): 0 with Reduced motion, else 1; 0 Low, 1 High.
            float _LO_MotionScale;
            float _LO_Quality;

            struct Attributes
            {
                float3 positionOS : POSITION;
                float4 other : TEXCOORD0;
                float4 lane : TEXCOORD1;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 lane : TEXCOORD0;     // as TEXCOORD1 in
                float across : TEXCOORD1;    // signed distance from the lane's centre line, map units
                float edge : TEXCOORD2;      // -1 .. +1 from one long edge of the ribbon to the other
                half4 color : COLOR;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                float3 here = TransformObjectToWorld(input.positionOS);
                float3 there = TransformObjectToWorld(input.other.xyz);
                bool atEnd = abs(input.other.w) > 1.5;
                float side = input.other.w < 0.0 ? -1.0 : 1.0;

                // Start-to-end direction at both ends, so both ends agree on which side is which.
                float3 along = atEnd ? here - there : there - here;
                float lenSq = dot(along, along);
                along = lenSq > 1e-10 ? along * rsqrt(lenSq) : float3(1.0, 0.0, 0.0);
                float3 across = cross(along, _WorldSpaceCameraPos - here);
                float acrossSq = dot(across, across);
                across = acrossSq > 1e-10 ? across * rsqrt(acrossSq) : float3(0.0, 0.0, 1.0);

                // One screen pixel in map units at this depth; the ribbon covers the core and its tails,
                // and never less than 3 px each side.
                float4 centreCS = TransformWorldToHClip(here);
                float pixel = 2.0 * max(centreCS.w, 1e-4) / max(abs(UNITY_MATRIX_P._m11) * _ScreenParams.y, 1.0);
                float halfWidth = max(input.lane.y, 0.0);
                float reach = max(halfWidth * 3.5, pixel * 3.5);

                o.positionCS = TransformWorldToHClip(here + across * side * reach);
                o.lane = input.lane;
                o.across = side * reach;
                o.edge = side;
                o.color = input.color;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float halfWidth = max(i.lane.y, 1e-4);
                float pixel = max(fwidth(i.across), 1e-6);          // map units per pixel across the lane
                // Gaussian core: sigma = half the half width, but its full width at half maximum stays >= 1.5 px.
                float sigma = max(halfWidth * 0.5, 0.64 * pixel);
                float x = i.across / sigma;
                float core = exp(-0.5 * x * x);
                float glow = 0.16 * exp(-0.5 * x * x / 6.25);        // a soft halo 2.5 times as wide
                // A lane held at the pixel minimum would brighten as it thins; give part of that back.
                float energy = lerp(0.6, 1.0, saturate(halfWidth * 0.5 / sigma));

                float u = i.lane.x;
                float pattern = i.lane.z;
                float motion = _LO_MotionScale;
                float t = _Time.y * motion;
                float du = max(fwidth(u), 1e-5);
                float body = core;      // the profile across the lane
                float shape = 1.0;      // multiplies it along the lane
                float flare = 0.0;      // extra HDR on top of it

                if (pattern > 2.5)
                {
                    // Sector gate: two strands twisting around the centre line, crossing every half period.
                    float period = max(_BraidPeriod, 0.05);
                    float swing = sin(6.2831853 * (u / period - t * 0.25 + i.lane.w)) * halfWidth * 1.2;
                    float sigmaStrand = max(halfWidth * 0.3, 0.64 * pixel);
                    float s1 = (i.across - swing) / sigmaStrand;
                    float s2 = (i.across + swing) / sigmaStrand;
                    float strands = max(exp(-0.5 * s1 * s1), exp(-0.5 * s2 * s2));
                    // Far away the strands merge into one; draw the plain core then instead of noise.
                    float merge = saturate(pixel / (halfWidth * 0.8));
                    body = lerp(max(strands, 0.25 * core), core, merge);
                }
                else if (pattern > 1.5)
                {
                    // Open lane: solid, with pulses travelling from the start to the end (sharp front, soft tail).
                    float period = max(_PulsePeriod, 0.05);
                    float ph = frac(u / period - t * _PulseSpeed / period + i.lane.w);
                    float pulse = exp(-(1.0 - ph) * 9.0);
                    flare = pulse * 1.4 * motion * step(0.5, _LO_Quality);
                }
                else if (pattern > 0.5)
                {
                    // Charted lane: dashes, anti-aliased along the lane; far away they fade to their average.
                    float period = max(_DashPeriod, 0.05);
                    float f = frac(u / period + i.lane.w);
                    float aa = du / period;
                    float duty = saturate(_DashDuty);
                    float dash = smoothstep(0.0, aa, f) * (1.0 - smoothstep(duty - aa, duty, f));
                    shape = lerp(dash, duty, saturate(aa * 2.0 - 0.5));
                    shape *= 0.9 + 0.1 * sin(6.2831853 * (u / (period * 5.0) - t * 0.3));   // faint shimmer
                }

                // The ribbon's long edges fade to exactly 0, so the glow's tail never shows a hard border.
                float window = 1.0 - smoothstep(0.7, 1.0, abs(i.edge));
                float lit = body * shape * window;
                glow *= window;
                half a = (half)saturate((lit + glow) * energy) * i.color.a;
                half3 rgb = i.color.rgb * _Intensity * (half)((lit * (1.0 + flare) + glow) * energy) * i.color.a;
                return half4(rgb, a);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
