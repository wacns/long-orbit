// Per-system nebula sky, baked once per system into a cube map through Client/CubeBake.cs (one
// face per call) and then sampled by LongOrbit/Sky. Nothing here runs per frame.
// Layers, back to front:
//   deep-space base -> Milky-Way band (seeded plane _Band, brighter towards a seeded galactic
//   centre, grainy star clouds) -> 0-2 small distant galaxies -> the nebula: 8-octave gradient
//   fbm on a two-level domain warp, Worley F2-F1 filaments as bright rims, two emission hues and
//   bright regions (_CoreA/_CoreB) -> dust absorption exp(-dust * _DustK), the dust on its own
//   warp, plus dark lanes along the band's mid-plane.
// Luminance (linear HDR): deep space about 0.01, band about 0.2 * _BandStrength, nebula peak
// _Nebula (0.5-0.8), emission cores up to _CoreBoost (1.1-1.4); anything brighter is scaled back
// to max(_Nebula, _CoreBoost) by luminance, keeping the hue.
// OUTPUT: rgb = HDR * 0.5 (readers decode x2), a = 1, linear, into an sRGB ARGB32 cube
// (WorldView.Polish NewSkyCube: the GPU encodes on write and decodes on sample, so the deep-space
// blacks keep 8-bit precision), with +-0.5 LSB of the stored value as dither so it does not band.
// COST per texel (High, _Octaves 8): 6 warp fbms of 3 octaves + 1 fbm of 8 + 1 dust fbm of 6 +
// 1 layout fbm of 3 = 35 gradient noises (8 hashes each) + one 27-cell Worley; about 6k ALU.
// Low (_Octaves 6): warp fbms of 2 octaves, about 4.3k ALU. No texture fetches.
Shader "Hidden/LongOrbit/SkyBake"
{
    Properties
    {
        _Seed ("Noise Offset xyz (0..60), Warp Strength w (0..1)", Vector) = (0,0,0,0.6)
        _Band ("Band Plane Normal xyz, Sharpness w (5..9)", Vector) = (0.94,0.2,0.28,7)
        _BandStrength ("Milky-Way Band Strength (0..1)", Float) = 0.6
        _HueA ("Emission Hue A (linear)", Color) = (0.95,0.28,0.38,1)
        _HueB ("Emission Hue B (linear)", Color) = (0.22,0.62,0.78,1)
        _DustColor ("Dust Color (linear)", Color) = (0.06,0.045,0.04,1)
        _DustK ("Dust Absorption k", Float) = 2.5
        _Octaves ("Octaves (8 High, 6 Low; clamped 2..8)", Float) = 8
        _Nebula ("Nebula Peak Luminance (0.5..0.8)", Float) = 0.65
        _CoreBoost ("Emission Core Peak (1.1..1.4)", Float) = 1.25
        _CoreA ("Bright Region A direction xyz, strength w", Vector) = (0.35,-0.62,0.70,0.8)
        _CoreB ("Bright Region B direction xyz, strength w", Vector) = (-0.70,-0.45,0.55,0.6)
        _GalaxyCount ("Distant Galaxies (0..2)", Float) = 0
        _GalaxyA ("Galaxy A direction xyz, angular radius w (radians)", Vector) = (0.5,-0.3,-0.81,0.05)
        _GalaxyB ("Galaxy B direction xyz, angular radius w (radians)", Vector) = (-0.6,-0.5,-0.62,0.035)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }

        Pass
        {
            Name "Bake"
            Cull Off
            ZWrite Off
            ZTest Always

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex LOCubeBakeVert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../LongOrbitCubeBake.hlsl"
            #include "../LongOrbitSpaceNoise.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Seed;
                float4 _Band;
                float _BandStrength;
                float4 _HueA;
                float4 _HueB;
                float4 _DustColor;
                float _DustK;
                float _Octaves;
                float _Nebula;
                float _CoreBoost;
                float4 _CoreA;
                float4 _CoreB;
                float _GalaxyCount;
                float4 _GalaxyA;
                float4 _GalaxyB;
            CBUFFER_END

            // The exact sRGB curves (IEC 61966-2-1), per channel, without vector branches.
            float3 SkyLinearToSrgb(float3 c)
            {
                float3 lo = c * 12.92;
                float3 hi = 1.055 * pow(max(c, 1e-7), 1.0 / 2.4) - 0.055;
                return lerp(lo, hi, step(0.0031308, c));
            }

            float3 SkySrgbToLinear(float3 c)
            {
                float3 lo = c / 12.92;
                float3 hi = pow(max((c + 0.055) / 1.055, 1e-7), 2.4);
                return lerp(lo, hi, step(0.04045, c));
            }

            float3 SafeNormalize(float3 v, float3 fallback)
            {
                float l2 = dot(v, v);
                return l2 > 1e-8 ? v * rsqrt(l2) : fallback;
            }

            // A small distant galaxy around G.xyz (angular radius G.w): a warm bulge, a bluish
            // exponential disc with a hint of two arms, tilted and turned from its own hash.
            float3 Galaxy(float3 dir, float4 g, float salt)
            {
                float3 gd = SafeNormalize(g.xyz, float3(0, -1, 0));
                float front = dot(dir, gd);
                float rad = max(g.w, 0.005);
                float3 up = abs(gd.y) < 0.95 ? float3(0, 1, 0) : float3(1, 0, 0);
                float3 ex = normalize(cross(up, gd));
                float3 ey = cross(gd, ex);
                float2 lp = float2(dot(dir, ex), dot(dir, ey)) / rad;
                float3 gh = LOSHash33(gd * 13.1 + salt);
                float a = gh.x * 6.2831853;
                float ca = cos(a), sa = sin(a);
                lp = float2(lp.x * ca - lp.y * sa, lp.x * sa + lp.y * ca);
                lp.y /= 0.22 + 0.7 * gh.y;                       // inclination: axis ratio 0.22..0.92
                float rr = length(lp);
                float bulge = exp(-rr * rr * 28.0);
                float disc = exp(-rr * 4.5);
                float th = atan2(lp.y, lp.x);
                float arms = 0.6 + 0.4 * sin(2.0 * th - log(rr + 0.05) * 4.0 + gh.z * 6.2831853);
                float window = saturate(1.6 - rr) * step(0.5, front);   // only the near side, never its antipode
                return (float3(1.0, 0.86, 0.68) * bulge * 0.26 + float3(0.72, 0.80, 1.0) * disc * 0.11 * arms) * window;
            }

            float4 frag(LOCubeBakeVaryings i) : SV_Target
            {
                float3 dir = normalize(i.dir);
                float oct = clamp(floor(_Octaves + 0.5), 2.0, 8.0);
                float warpOct = oct > 6.5 ? 3.0 : 2.0;
                float warp = saturate(_Seed.w) * 3.0;
                float3 p = dir * 1.45 + _Seed.xyz;

                // Two-level domain warp (q, then r) and the nebula's fine structure n on top of it.
                float3 q = float3(LOSFbm(p, warpOct),
                                  LOSFbm(p + float3(5.2, 1.3, 2.8), warpOct),
                                  LOSFbm(p + float3(1.7, 9.2, 4.1), warpOct));
                float3 pq = p + warp * q;
                float3 r = float3(LOSFbm(pq + float3(8.3, 2.8, 1.1), warpOct),
                                  LOSFbm(pq + float3(3.1, 7.4, 6.6), warpOct),
                                  LOSFbm(pq + float3(6.9, 4.4, 9.5), warpOct));
                float3 pw = p + warp * r;
                float n = LOSFbm(pw, oct);

                // Filaments: thin walls between Worley cells of the warped domain.
                float2 wf = LOSWorley27(pw * 2.3 + 3.7);
                float fil = 1.0 - smoothstep(0.0, 0.11, wf.y - wf.x);

                // Layout: where the clouds gather (very low frequency) and the two bright regions.
                float big = LOSFbm(dir * 0.8 + _Seed.zxy * 0.37 + 31.0, 3.0);
                float cA = dot(dir, SafeNormalize(_CoreA.xyz, float3(0, -1, 0)));
                float cB = dot(dir, SafeNormalize(_CoreB.xyz, float3(0, -1, 0)));
                float wide = exp((cA - 1.0) * 5.0) * _CoreA.w + exp((cB - 1.0) * 5.0) * _CoreB.w;
                float tight = exp((cA - 1.0) * 45.0) * _CoreA.w + exp((cB - 1.0) * 45.0) * _CoreB.w;
                float region = saturate(smoothstep(0.04, 0.32, big) + 0.8 * wide);

                // Emission: density from n, rims from the filaments, two hues mixed by the warp.
                float dens = saturate(n * 1.7 + 0.5);
                float neb = region * smoothstep(0.32, 0.95, dens);
                float rim = fil * region * smoothstep(0.38, 0.72, dens);
                float3 hue = lerp(_HueA.rgb, _HueB.rgb, saturate(0.5 + q.x * 2.4 + big * 0.9));
                hue /= max(max(hue.r, max(hue.g, hue.b)), 1e-3);      // peak channel 1: _Nebula sets the peak
                float3 emission = hue * (neb * 0.85 + rim * 0.4) * _Nebula;
                emission += lerp(hue, float3(1, 1, 1), 0.45) * tight * saturate(0.3 + dens) * _CoreBoost;

                // Milky-Way band: a great circle around _Band.xyz, brighter towards a galactic centre
                // picked from the seed, grainy with unresolved star clouds.
                float3 bn = SafeNormalize(_Band.xyz, float3(0, 1, 0));
                float bd = dot(dir, bn);
                float band = exp(-bd * bd * _Band.w);
                float bandMid = exp(-bd * bd * _Band.w * 6.0);
                float3 gc = SafeNormalize(cross(bn, LOSHash33(_Seed.xyz + 0.5) * 2.0 - 1.0), float3(1, 0, 0));
                float towards = dot(dir, gc) * 0.5 + 0.5;
                float clouds = saturate(0.55 + n * 1.2 + big * 0.6);
                float bulge = exp((dot(dir, gc) - 1.0) * 7.0);
                float3 bandColor = lerp(float3(1.0, 0.88, 0.74), hue, 0.2);
                float3 milky = bandColor * (band * (0.25 + 0.75 * towards * towards) * clouds * 0.24 + bulge * band * 0.16) * saturate(_BandStrength);

                // Distant galaxies (0-2).
                float3 galaxies = 0.0;
                galaxies += Galaxy(dir, _GalaxyA, 1.0) * step(0.5, _GalaxyCount);
                galaxies += Galaxy(dir, _GalaxyB, 2.0) * step(1.5, _GalaxyCount);

                // Dust on its own warp, plus the band's dark mid-plane lanes.
                float3 pd = p * 1.35 + float3(13.7, 3.1, 7.9) + warp * 0.55 * q.zxy;
                float dn = LOSFbm(pd, min(oct, 6.0));
                float dust = smoothstep(-0.02, 0.30, dn) * (0.3 + 0.7 * region);
                float lane = bandMid * smoothstep(-0.12, 0.18, dn + 0.15 * q.y) * saturate(_BandStrength);
                float trans = exp(-(dust * 0.9 + lane * 1.3) * max(_DustK, 0.0));

                float3 deep = float3(0.0045, 0.0055, 0.0125) * (0.7 + 0.6 * saturate(big + 0.5)) + hue * 0.003 * region;
                float3 col = (deep + milky + galaxies + emission) * trans + _DustColor.rgb * (1.0 - trans) * 0.15 * region;

                // Keep the peak inside the budget, by luminance so the hue survives.
                float lum = dot(col, float3(0.2126, 0.7152, 0.0722));
                float cap = max(max(_CoreBoost, _Nebula), 0.05);
                col *= min(1.0, cap / max(lum, 1e-5));

                // Encode (x0.5) and dither by half an 8-bit step of the stored (sRGB) value, different
                // on every face: the cube is sRGB, so the GPU applies the sRGB curve on write and the
                // dither has to be sized in that space (decoded again here, encoded by the GPU).
                float faceSalt = dot(_LO_FaceForward.xyz, float3(1.0, 2.0, 3.0)) * 17.0;
                float dither = (LOSIgn(i.positionCS.xy + faceSalt) - 0.5) / 255.0;
                float3 stored = SkyLinearToSrgb(saturate(col * 0.5));
                return float4(SkySrgbToLinear(saturate(stored + dither)), 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
