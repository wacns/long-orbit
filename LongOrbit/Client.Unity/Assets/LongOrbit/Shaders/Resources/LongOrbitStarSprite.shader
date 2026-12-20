// Point-light stars as camera-facing billboards, many per mesh (the hero stars of a system's sky,
// the mid-depth parallax layer, the galaxy map's stars). Additive HDR: a hot core exp(-r^2), a
// halo 1/(1+3r^2) tinted by the blackbody LUT, and analytic 4- or 6-point diffraction spikes.
//
// VERTEX LAYOUT (4 vertices per star, all with the same centre; indices 0,1,2 0,2,3):
//   POSITION  float3  sprite centre, object space
//   TEXCOORD0 float4  xy corner in {-1,+1}, z radius in world units, w spike count (0, 4 or 6)
//   TEXCOORD1 float4  x blackbody LUT u, y core intensity (HDR), z halo strength 0..1, w phase seed 0..1
//   COLOR     Color32 rgb tint multiplier (normally white), a brightness 0..1
// The radius is the quad's half-size (corner * radius * _SizeScale), clamped to at least
// _MinPixels screen pixels; nothing is drawn outside it. Inside, r is measured in a shape unit of
// radius / Q, with Q = clamp(radius in px / 0.75, 2, 4): the core exp(-r^2) stays at least about
// a pixel wide on the smallest stars, and the halo and spikes get the room out to the edge. On
// big sprites the core is held to a pinpoint (sigma at most 1.2 px), so a star close up is a
// crisp hot point in its blackbody halo, not a white disc; the halo and spikes still scale.
// Everything fades to 0 before the edge, so no square ever shows. Spikes (_SpikeLength 1 = to
// the edge) only on hero stars (TEXCOORD1.y >= 2), the only ones that may be soft blobs larger
// than 4 px: any other star has its radius capped at max(_MinPixels, 2) px. The minimum-pixel
// clamp does not dim a star (the galaxy map keeps its state brightness when zoomed out).
// The world centre gets + _WorldSpaceCameraPos * (_CameraFollow - 1): 1 is no change; a layer
// parented to a camera-following root with 0.95 lags the camera a little (parallax).
// The LUT colour and the twinkle (at most _Twinkle, x _LO_MotionScale) are per vertex.
// COST: per vertex 1 LUT fetch; per pixel about 45 ALU, no fetches.
Shader "LongOrbit/StarSprite"
{
    Properties
    {
        _SizeScale ("Radius Multiplier", Float) = 1
        _MinPixels ("Minimum Radius (screen px)", Float) = 1.5
        _Twinkle ("Twinkle Amplitude", Float) = 0.03
        _SpikeLength ("Spike Length (0..1, 1 = to the quad edge)", Float) = 1
        _Intensity ("Intensity", Float) = 1
        _CameraFollow ("Camera Follow (1 = none)", Float) = 1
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
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _SizeScale;
                float _MinPixels;
                half _Twinkle;
                float _SpikeLength;
                half _Intensity;
                float _CameraFollow;
            CBUFFER_END

            // Globals (outside the per-material buffer).
            float _LO_MotionScale;      // 0 with Reduced motion, else 1
            TEXTURE2D(_LO_BlackbodyLut);
            SAMPLER(sampler_LO_BlackbodyLut);

            struct Attributes
            {
                float3 positionOS : POSITION;
                float4 corner : TEXCOORD0;
                float4 star : TEXCOORD1;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 shape : TEXCOORD0;   // xy position in shape units, z px per shape unit, w Q (half-size in shape units)
                half4 amp : TEXCOORD1;      // x core, y halo, z spike count, w spike length in shape units
                half3 tint : TEXCOORD2;     // LUT colour
                half3 gain : TEXCOORD3;     // COLOR.rgb * COLOR.a * _Intensity * twinkle
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                float3 centreWS = TransformObjectToWorld(input.positionOS) + _WorldSpaceCameraPos * (_CameraFollow - 1.0);
                float3 centreVS = TransformWorldToView(centreWS);
                float4 centreCS = TransformWViewToHClip(centreVS);

                // Screen pixels per world unit at the star's depth. abs(): the projection's y can be
                // flipped when URP renders into an intermediate target.
                float pxPerUnit = 0.5 * _ScreenParams.y * abs(UNITY_MATRIX_P._m11) / max(abs(centreCS.w), 1e-5);
                float radiusPx = max(input.corner.z * _SizeScale, 0.0) * pxPerUnit;
                bool hero = input.star.y >= 2.0;
                radiusPx = max(radiusPx, _MinPixels);
                radiusPx = hero ? radiusPx : min(radiusPx, max(_MinPixels, 2.0));
                float quad = clamp(radiusPx / 0.75, 2.0, 4.0);
                float spikeLen = quad * 0.95 * saturate(_SpikeLength);

                float radiusWorld = radiusPx / max(pxPerUnit, 1e-5);
                float2 corner = input.corner.xy;
                o.positionCS = TransformWViewToHClip(centreVS + float3(corner * radiusWorld, 0.0));
                o.shape = float4(corner * quad, radiusPx / quad, quad);

                float spikes = input.corner.w > 5.0 ? 6.0 : (input.corner.w > 3.0 ? 4.0 : 0.0);
                o.amp = half4(input.star.y, saturate(input.star.z), spikes, hero ? spikeLen : 0.0);
                o.tint = (half3)SAMPLE_TEXTURE2D_LOD(_LO_BlackbodyLut, sampler_LO_BlackbodyLut, float2(saturate(input.star.x), 0.5), 0).rgb;

                float phase = input.star.w * 6.2831853;
                float time = _Time.y;
                float wave = 0.6 * sin(time * (1.7 + 1.9 * input.star.w) + phase) + 0.4 * sin(time * (3.1 + 1.3 * input.star.w) + phase * 2.0);
                float twinkle = 1.0 + _Twinkle * _LO_MotionScale * wave;
                o.gain = input.color.rgb * (half)(input.color.a * _Intensity * twinkle);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 p = i.shape.xy;
                float r2 = dot(p, p);
                float quad = i.shape.w;
                half window = (half)saturate(1.0 - r2 / (quad * quad));
                window *= window;

                // The core in shape units (sigma 0.71), but never wider than sigma 1.2 px:
                // coreK = max(1, pxPerUnit^2 / (2 * 1.2^2)). Small stars keep coreK 1.
                float coreK = max(1.0, i.shape.z * i.shape.z * 0.34722222);
                half core = (half)exp(-r2 * coreK) * i.amp.x;
                half halo = i.amp.y / (half)(1.0 + 3.0 * r2);

                // Diffraction spikes: thin Gaussian lines (sigma 0.6 px) through the centre, 2 for
                // four points (0 and 90 degrees), 3 for six (90, 30 and 150 degrees), tapering out
                // over amp.w shape units (quadratic taper).
                half spike = 0.0;
                [branch] if (i.amp.z > 0.5 && i.amp.w > 0.0)
                {
                    bool six = i.amp.z > 5.0;
                    float2 d0 = six ? float2(0.0, 1.0) : float2(1.0, 0.0);
                    float2 d1 = six ? float2(0.8660254, 0.5) : float2(0.0, 1.0);
                    float2 d2 = float2(-0.8660254, 0.5);
                    float k = i.shape.z * i.shape.z * 1.3888889;   // (px per shape unit)^2 / (2 * 0.6^2)
                    float len = (float)i.amp.w;
                    float a0 = dot(p, d0), a1 = dot(p, d1), a2 = dot(p, d2);
                    float c0 = p.x * d0.y - p.y * d0.x, c1 = p.x * d1.y - p.y * d1.x, c2 = p.x * d2.y - p.y * d2.x;
                    float t0 = saturate(1.0 - abs(a0) / len), t1 = saturate(1.0 - abs(a1) / len), t2 = saturate(1.0 - abs(a2) / len);
                    float s = exp(-c0 * c0 * k) * t0 * t0 + exp(-c1 * c1 * k) * t1 * t1;
                    s += six ? exp(-c2 * c2 * k) * t2 * t2 : 0.0;
                    spike = (half)(s * saturate(r2 * 2.0 * coreK)) * i.amp.x * (half)0.3;   // not stacked on the core
                }

                half3 coreTint = lerp(half3(1.0, 1.0, 1.0), i.tint, (half)0.35);
                half3 spikeTint = lerp(half3(1.0, 1.0, 1.0), i.tint, (half)0.6);
                // The spikes end inside the quad's inscribed circle (len < quad), so they need no window.
                half3 col = ((coreTint * core + i.tint * halo) * window + spikeTint * spike) * i.gain;
                return half4(col, 0.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
