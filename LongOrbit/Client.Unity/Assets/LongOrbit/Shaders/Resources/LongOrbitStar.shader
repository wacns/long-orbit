// The system's star: an unlit, HDR, slowly boiling photosphere on MeshFactory.SmoothSphere(4).
// - Granulation: two counter-scrolling layers of 3D Worley F2-F1 cells on the object-space
//   position (the feature points also wander, so the cells boil), with dark intergranular lanes,
//   modulated by large supergranules.
// - Seeded sunspots (_Seed.w of them, 0-4) in the activity belts, umbra and penumbra, turning
//   slowly with the star.
// - Limb darkening I = 1 - _Limb.x (1 - mu) - _Limb.y (1 - mu)^2 with mu = dot(N, V), and a
//   redder limb.
// - Output _BaseColor * _Intensity * pattern: an HDR core of 1.8-2.4 (GameApp.LuminanceBudget's
//   SunCore), just above the bloom threshold, so the disc keeps its colour under ACES (at 3-6 it
//   tone-mapped to a white blob and bloomed over everything round it) and bloom adds a modest
//   glow. Once the disc is big on screen (close up) it is held at 0.45 x _Intensity, about
//   0.8-1.1 (SunResolved), on ACES's mid-slope so the granulation and limb darkening show.
// Detail fades to its mean by on-screen size (fwidth), so the small system-view star stays calm.
// Animation is _Phase (seconds, advanced and held by the driver) times _LO_MotionScale.
// COST per pixel (fxc counts): High about 640 instructions close up (2 x 8-cell Worley, one
// gradient noise, 4 spot tests), Low about 470 (one Worley layer); where the granulation has
// faded out (the small system-view star) about 370. No texture fetches.
Shader "LongOrbit/Star"
{
    Properties
    {
        _BaseColor ("Star Color (linear, max channel 1)", Color) = (1,0.82,0.58,1)
        _Intensity ("HDR Core Intensity (1.8..2.4)", Float) = 2
        _Seed ("Noise Offset xyz, Sunspot Count w (0..4)", Vector) = (0,0,0,2)
        _Granule ("Granulation Cells per Radius", Float) = 18
        _Phase ("Animation Phase (seconds)", Float) = 0
        _Limb ("Limb Darkening x linear, y quadratic", Vector) = (0.6,0.2,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForward" }
            ZWrite On
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../LongOrbitSpaceNoise.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _Intensity;
                float4 _Seed;
                float _Granule;
                float _Phase;
                half4 _Limb;
            CBUFFER_END

            float _LO_MotionScale;      // global: 0 with Reduced motion, else 1
            float _LO_Quality;          // global: 0 Low, 1 High

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionOS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                float radiusPx : TEXCOORD3;   // the star's radius on screen (the same over the whole disc)
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                float3 ws = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(ws);
                o.positionOS = input.positionOS.xyz;
                o.positionWS = ws;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                // Screen pixels per world unit at the star's centre (abs: y can be flipped into an
                // intermediate target) times its world radius.
                float3 centreWS = TransformObjectToWorld(float3(0.0, 0.0, 0.0));
                float w = max(abs(TransformWorldToHClip(centreWS).w), 1e-5);
                o.radiusPx = length(ws - centreWS) * 0.5 * _ScreenParams.y * abs(UNITY_MATRIX_P._m11) / w;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.positionOS);
                float t = _Phase * _LO_MotionScale;

                // Granulation domain and its on-screen footprint (cells per pixel), taken before
                // any branch. Above about half a cell per pixel the cells fade to their mean.
                float3 gp = n * _Granule + _Seed.xyz;
                float footprint = length(fwidth(gp));
                half detail = (half)(1.0 - smoothstep(0.3, 0.85, footprint));
                // Close up (the star 57 to 212 px in radius and more: about 0.45 to 0.12 cells per
                // pixel at the disc's centre) the whole disc steps down to the ACES mid-slope; the
                // system-view star (about 45 px) keeps its full intensity and bloom. Gated on the
                // radius, the same over the disc, so the limb keeps its darkening.
                half hot = _Intensity * lerp((half)1.0, (half)0.45, (half)smoothstep(57.0, 212.0, i.radiusPx));

                // Granulation: soft dark lanes along the cell walls (mean 0.44, so the pattern
                // below averages 0.8 either way: lanes about 0.47, cell centres about 1.2). Skipped
                // where it has faded out; the second layer only on High.
                half gran = 0.44;
                [branch] if (detail > 0.002)
                {
                    float2 w1 = LOSWorley8(gp + float3(0.031, 0.017, -0.023) * t, t * 0.35);
                    half g1 = (half)smoothstep(0.0, 0.42, w1.y - w1.x);
                    half g2 = g1;
                    [branch] if (_LO_Quality > 0.5)
                    {
                        float2 w2 = LOSWorley8(gp * 1.73 + 7.1 - float3(0.027, -0.021, 0.019) * t, t * 0.5);
                        g2 = (half)smoothstep(0.0, 0.42, w2.y - w2.x);
                    }
                    gran = g1 * 0.65 + g2 * 0.35;
                }
                half super = (half)(0.9 + 0.25 * LOSGrad(n * (_Granule * 0.18) + _Seed.zxy + float3(0.0, 0.0, t * 0.004)));
                half pattern = lerp((half)0.8, (half)0.47 + (half)0.75 * gran, detail) * super;

                // Sunspots: up to four, seeded, at latitudes within +-32 degrees, turning slowly.
                float turn = t * 0.012;
                float ct = cos(turn), st = sin(turn);
                float3 ns = float3(n.x * ct - n.z * st, n.y, n.x * st + n.z * ct);
                float count = clamp(floor(_Seed.w + 0.5), 0.0, 4.0);
                half spotFade = (half)(1.0 - smoothstep(1.5, 3.0, footprint));
                half spots = 1.0;
                [unroll] for (int k = 0; k < 4; k++)
                {
                    float3 h = LOSHash33(_Seed.xyz * 0.731 + (float)k * 19.19 + 3.3);
                    float lat = (h.x * 2.0 - 1.0) * 0.56;
                    float lon = h.y * 6.2831853;
                    float3 sd = float3(cos(lat) * cos(lon), sin(lat), cos(lat) * sin(lon));
                    float size = 0.035 + 0.05 * h.z;                              // radians
                    float rr = sqrt(max(2.0 - 2.0 * dot(ns, sd), 0.0)) / size;   // chord / size
                    half umbra = (half)(1.0 - smoothstep(0.32, 0.5, rr));
                    half penumbra = (half)(1.0 - smoothstep(0.75, 1.05, rr));
                    half s = 1.0 - 0.42 * penumbra - 0.4 * umbra;
                    spots *= lerp((half)1.0, s, (half)step((float)k + 0.5, count) * spotFade);
                }

                // Limb darkening and a redder limb.
                float3 V = normalize(_WorldSpaceCameraPos - i.positionWS);
                half mu = (half)saturate(dot(normalize(i.normalWS), V));
                half om = 1.0 - mu;
                half limb = max((half)0.0, (half)1.0 - _Limb.x * om - _Limb.y * om * om);
                half3 color = pow(max(_BaseColor.rgb, (half)1e-3), (half)1.0 + (half)0.7 * om);

                return half4(color * (hot * pattern * spots * limb), 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
