// Animated corona around the system's star, on a camera-facing quad centred on the star. The
// star sphere hides the middle of the quad, so only the shell outside its limb shows:
// - a thin hot limb line and a soft inner shell;
// - streamers: a polar-UV shell (angle as a unit vector, so there is no atan2 seam; radius above
//   the limb) of two noise octaves scrolling slowly outward, with an exponential radial falloff;
// - _Prominences (0-3) thin, faint arches standing on the limb itself (radial height above the
//   circle, not above its tangent, so the feet touch the disc and never float as loose rings),
//   placed from _Seed, _ArcHeight tall (in quad half-sizes), gently breathing;
// - _Halo: the star's soft glow, pow(1 - r, 2.4) over the whole quad in the star colour (what
//   the separate StarGlow quad used to draw, so the sun is one draw less). 0 leaves it out.
// Radial sizes and noise scales are taken relative to the limb radius _Inner, so the look does
// not change with the quad's size. Below the bloom threshold by design (_Intensity about 0.45):
// the disc is the only part of the sun that blooms, so the glow stays modest.
// Animation comes from _Phase (seconds, advanced from script and held still under Reduced
// motion) times _LO_MotionScale, never from _Time, so a frozen phase gives a perfectly steady
// corona.
// COST (fxc counts): about 300 instructions per pixel within reach of the streamers (2
// value-noise lookups), plus about 70 per arc only near the limb; the outer quad (the halo
// only) about 20.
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
        _Halo ("Glow Halo Strength", Range(0,1)) = 0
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
                half _Halo;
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
                float inner = max(_Inner, 1e-3);

                // Slow rotation of the whole pattern.
                float turn = t * 0.02;
                float ct = cos(turn), st = sin(turn);
                float2 rd = float2(dir2.x * ct - dir2.y * st, dir2.x * st + dir2.y * ct);

                // Height above the limb, in quad half-sizes and in star radii.
                float h = max(r - _Inner, 0.0);
                float hR = h / inner;

                // Fade to nothing well before the quad's edge so its square outline never shows.
                float edge = saturate((0.98 - r) / 0.3);
                edge *= edge;
                float flicker = 1.0 + _Flicker * (0.6 * sin(t * 2.3) + 0.4 * sin(t * 3.7 + 1.3));

                // Polar shell: two octaves drifting outward, faded out between 1.7 and 3.6 ray
                // lengths above the limb (where the old 5.6-unit quad's edge used to end it), so the
                // outer quad (the halo only) skips the noise.
                half3 col = _BaseColor.rgb;
                float glow = 0.0;
                float broad = 0.5, fine = 0.5;
                float rayLength = max(_RayLength, 1e-3);
                [branch] if (h < rayLength * 3.6)
                {
                    float reachFade = saturate((rayLength * 3.56 - h) / (rayLength * 1.875));
                    reachFade *= reachFade;
                    broad = CoronaNoise(float3(rd * 3.2, hR * 3.7 - t * 0.11 + _Seed));
                    fine = CoronaNoise(float3(rd * 9.5, hR * 9.0 - t * 0.23 + _Seed + 7.3));
                    float streak = broad * 0.7 + fine * 0.3;
                    float reach = _RayLength * (0.55 + 0.9 * streak);
                    float body = exp(-h / reach);
                    float shell = exp(-h / (rayLength * 0.3));
                    float limb = exp(-abs(r - _Inner) / (inner * 0.135));
                    col = lerp(_BaseColor.rgb, _HotColor.rgb, (half)saturate(limb + shell * 0.5));
                    glow = (body * (0.35 + 0.65 * streak) * 0.85 + shell * 0.3 + limb * 0.45) * reachFade * flicker;
                }

                // Prominences: thin arches standing on the limb. x runs along the limb (arc length
                // for the small angles an arch spans), y is the radial height above the circle, so
                // the footpoints touch the disc. Each is a Gaussian ribbon about a half ellipse,
                // footpoints 2W apart, height H, at least a pixel wide.
                float count = clamp(floor(_Prominences + 0.5), 0.0, 3.0);
                float arcs = 0.0;
                // An arch never reaches further from the limb than its height plus its half-width,
                // so the rest of the quad skips the tests.
                float arcReach = max(_ArcHeight, 0.0) * 1.1 + inner * 0.075;
                [branch] if (count > 0.5 && h < arcReach)
                {
                    [unroll] for (int k = 0; k < 3; k++)
                    {
                        float3 hk = LOSHash33(float3(_Seed * 1.37 + (float)k * 7.1, (float)k * 3.3 + 1.0, _Seed * 0.71 + 2.0));
                        float ang = hk.x * 6.2831853 + turn;
                        float2 e = float2(cos(ang), sin(ang));
                        float front = step(0.0, dot(dir2, e));          // the half of the quad facing the arch
                        float x = (dir2.x * -e.y + dir2.y * e.x) * inner; // along the limb
                        float y = r - _Inner;                            // radial height above the limb
                        float W = inner * (0.10 + 0.12 * hk.y);
                        float H = max(_ArcHeight, 0.0) * (0.55 + 0.45 * hk.z) * (1.0 + 0.08 * sin(t * 0.4 + hk.x * 20.0));
                        float2 en = float2(x / W, y / max(H, 1e-3));
                        float el = length(en);
                        float scale = min(W, max(H, 1e-3));
                        // Brighter and thicker near the footpoints, ragged along the loop.
                        float foot = abs(en.x) / max(el, 1e-4);
                        float thick = max(inner * (0.0098 + 0.0146 * fine) * (0.7 + 0.5 * foot), pixel * 0.8);
                        float d1 = (el - 1.0) * scale;
                        float ribbon = exp(-d1 * d1 / (thick * thick));
                        ribbon *= (0.55 + 0.45 * foot) * (0.75 + 0.5 * broad) * smoothstep(-0.01, 0.01, y);
                        ribbon += 0.04 * saturate(1.0 - el) * step(0.0, y);   // faint plasma inside the loop
                        arcs += ribbon * front * step((float)k + 0.5, count);
                    }
                }
                // Prominences are cooler than the corona: the star colour, deepened, kept faint.
                half3 arcColor = _BaseColor.rgb * _BaseColor.rgb * (half)0.9;

                // The soft glow over the whole quad (the old StarGlow quad's profile), not scaled by
                // _Intensity: the star colour times _Halo.
                float halo = _Halo * pow(saturate(1.0 - r), 2.4);

                return half4((col * glow + arcColor * (half)(arcs * edge)) * _Intensity + _BaseColor.rgb * (half)halo, 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
