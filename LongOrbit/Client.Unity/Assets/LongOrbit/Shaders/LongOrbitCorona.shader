// Animated corona around the system's star, on a camera-facing quad centred on the star. The
// star sphere hides the middle of the quad, so only the shell outside its limb shows:
// - a thin hot limb line and a soft inner shell;
// - streamers: a polar-UV shell (angle as a unit vector, so there is no atan2 seam; radius above
//   the limb) of two noise octaves scrolling slowly outward, with an exponential radial falloff;
// - _Prominences (0-3) thin emissive arcs standing on the limb, placed from _Seed, _ArcHeight
//   tall (in quad half-sizes), gently breathing.
// Animation comes from _Phase (seconds, advanced from script and held still under Reduced
// motion) times _LO_MotionScale, never from _Time, so a frozen phase gives a perfectly steady
// corona.
// COST (fxc counts): about 300 instructions per covered pixel (2 value-noise lookups), plus
// about 70 per arc only within reach of the limb; only the quad is shaded.
Shader "LongOrbit/Corona"
{
    Properties
    {
        _BaseColor ("Star Color", Color) = (1,0.8,0.45,1)
        _HotColor ("Hot Limb Color", Color) = (1,0.95,0.85,1)
        _Intensity ("Intensity", Range(0,4)) = 1
        _Inner ("Limb Radius (quad half-size = 1)", Range(0.05,0.95)) = 0.4
        _RayLength ("Ray Length (quad half-size = 1)", Range(0.02,0.6)) = 0.15
        _Phase ("Animation Phase (seconds)", Float) = 0
        _Flicker ("Flicker", Range(0,0.3)) = 0.06
        _Seed ("Seed", Float) = 0
        _Prominences ("Prominence Arcs (0..3)", Range(0,3)) = 2
        _ArcHeight ("Prominence Arc Height (quad half-size = 1)", Range(0,0.5)) = 0.12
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
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "LongOrbitSpaceNoise.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _HotColor;
                half _Intensity;
                float _Inner;
                float _RayLength;
                float _Phase;
                half _Flicker;
                float _Seed;
                float _Prominences;
                float _ArcHeight;
            CBUFFER_END

            float _LO_MotionScale;      // global: 0 with Reduced motion, else 1

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float CoronaHash(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            float CoronaNoise(float3 x)
            {
                float3 i = floor(x);
                float3 f = frac(x);
                f = f * f * (3.0 - 2.0 * f);
                float a = lerp(CoronaHash(i), CoronaHash(i + float3(1, 0, 0)), f.x);
                float b = lerp(CoronaHash(i + float3(0, 1, 0)), CoronaHash(i + float3(1, 1, 0)), f.x);
                float c = lerp(CoronaHash(i + float3(0, 0, 1)), CoronaHash(i + float3(1, 0, 1)), f.x);
                float d = lerp(CoronaHash(i + float3(0, 1, 1)), CoronaHash(i + float3(1, 1, 1)), f.x);
                return lerp(lerp(a, b, f.y), lerp(c, d, f.y), f.z);
            }

            Varyings vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.uv = input.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 c = i.uv * 2.0 - 1.0;            // -1..1 across the quad
                float r = length(c);
                float pixel = max(fwidth(r), 1e-4);      // one screen pixel in quad half-sizes
                float2 dir2 = c / max(r, 1e-4);          // angle as a unit vector: no atan2 seam
                float t = _Phase * _LO_MotionScale;

                // Slow rotation of the whole pattern.
                float turn = t * 0.02;
                float ct = cos(turn), st = sin(turn);
                float2 rd = float2(dir2.x * ct - dir2.y * st, dir2.x * st + dir2.y * ct);

                // Polar shell: height above the limb, two octaves drifting outward.
                float h = max(r - _Inner, 0.0);
                float broad = CoronaNoise(float3(rd * 3.2, h * 9.0 - t * 0.11 + _Seed));
                float fine = CoronaNoise(float3(rd * 9.5, h * 22.0 - t * 0.23 + _Seed + 7.3));
                float streak = broad * 0.7 + fine * 0.3;

                float reach = _RayLength * (0.55 + 0.9 * streak);
                float body = exp(-h / reach);
                float shell = exp(-h / max(_RayLength * 0.3, 1e-3));
                float limb = exp(-abs(r - _Inner) * 18.0);

                // Fade to nothing well before the quad's edge so its square outline never shows.
                float edge = saturate((0.98 - r) / 0.3);
                edge *= edge;

                float flicker = 1.0 + _Flicker * (0.6 * sin(t * 2.3) + 0.4 * sin(t * 3.7 + 1.3));
                half3 col = lerp(_BaseColor.rgb, _HotColor.rgb, (half)saturate(limb + shell * 0.5));
                float glow = (body * (0.35 + 0.65 * streak) * 0.85 + shell * 0.3 + limb * 0.45) * edge * flicker;

                // Prominences: thin arcs (half ellipses) standing on the limb, footpoints apart by
                // 2W, height H; each is a Gaussian ribbon about the ellipse, at least a pixel wide.
                float count = clamp(floor(_Prominences + 0.5), 0.0, 3.0);
                float arcs = 0.0;
                // An arc never reaches further from the limb than its height plus its half-width,
                // so the rest of the quad skips the tests.
                float arcReach = max(_ArcHeight, 0.0) * 1.1 + _Inner * 0.23 + 0.03;
                [branch] if (count > 0.5 && h < arcReach)
                {
                    [unroll] for (int k = 0; k < 3; k++)
                    {
                        float3 hk = LOSHash33(float3(_Seed * 1.37 + (float)k * 7.1, (float)k * 3.3 + 1.0, _Seed * 0.71 + 2.0));
                        float ang = hk.x * 6.2831853 + turn;
                        float2 e = float2(cos(ang), sin(ang));
                        float x = c.x * -e.y + c.y * e.x;           // along the limb
                        float y = dot(c, e) - _Inner;               // height above the limb
                        float W = _Inner * (0.10 + 0.12 * hk.y);
                        float H = max(_ArcHeight, 0.0) * (0.55 + 0.45 * hk.z) * (1.0 + 0.08 * sin(t * 0.4 + hk.x * 20.0));
                        float2 en = float2(x / W, y / max(H, 1e-3));
                        float el = length(en);
                        float scale = min(W, max(H, 1e-3));
                        // Brighter and thicker near the footpoints, ragged along the loop.
                        float foot = abs(en.x) / max(el, 1e-4);
                        float thick = max((0.004 + 0.006 * fine) * (0.7 + 0.5 * foot), pixel * 0.8);
                        float d1 = (el - 1.0) * scale;              // the main strand
                        float d2 = (el - 0.78) * scale;             // a fainter nested strand
                        float ribbon = exp(-d1 * d1 / (thick * thick)) + 0.45 * exp(-d2 * d2 / (thick * thick * 0.6));
                        ribbon *= (0.55 + 0.45 * foot) * (0.75 + 0.5 * broad) * smoothstep(-0.01, 0.01, y);
                        ribbon += 0.06 * saturate(1.0 - el) * step(0.0, y);   // faint plasma inside the loop
                        arcs += ribbon * step((float)k + 0.5, count);
                    }
                }
                // Prominences are cooler than the corona: the star colour, deepened, in HDR.
                half3 arcColor = _BaseColor.rgb * _BaseColor.rgb * (half)1.5;

                return half4((col * glow + arcColor * (half)(arcs * edge)) * _Intensity, 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
