// Stylized planet (and star) surface, shaded per pixel with procedural noise: no texture maps.
// A height field picks a colour from a four-step palette with crisp, anti-aliased edges and a
// little shading inside each step; optional latitude banding with turbulence and a storm (gas
// giants), craters, dunes, cracks (lava or crevasses), polar caps, coastal shallows, glowing lava,
// sea glint and a drifting cloud layer are all driven by material properties set per world type.
// Terraformed worlds (v0.21.0) also get vegetation over their lowlands (_Terraform, _TerraColor);
// the rest of a terraformed look is the same properties moved by PlanetLook.ApplyTerraform.
// Every detail layer fades out by its on-screen size (fwidth of the surface direction), so small
// and distant worlds stay calm instead of shimmering, and skip the finest noise.
// PERFORMANCE NOTE: one noise evaluation is eight hashes. Close up the cost is 6-12 noise
// evaluations per pixel depending on the world type (see the type notes in PlanetLook); small
// worlds skip the finest octaves, the eddies and the craters (cracks only widen and dim). Uniform
// branches keep each world type paying only for its own features; worlds without clouds skip the
// cloud noise entirely. Still to be profiled on the target phones (spec AC-11).
Shader "LongOrbit/Planet"
{
    Properties
    {
        _ColA ("Lowest", Color) = (0.2,0.2,0.3,1)
        _ColB ("Low", Color) = (0.4,0.4,0.5,1)
        _ColC ("High", Color) = (0.6,0.6,0.7,1)
        _ColD ("Highest", Color) = (0.9,0.9,1,1)
        _Steps ("Thresholds xyz, softness w", Vector) = (0.42,0.55,0.68,0.02)
        _Seed ("Noise Offset", Vector) = (0,0,0,0)
        _Scale ("Noise Scale", Range(0.3,6)) = 1.8
        _Banding ("Latitude Banding", Range(0,1)) = 0
        _BandFreq ("Band Frequency", Range(1,24)) = 9
        _PoleColor ("Pole Color", Color) = (1,1,1,1)
        _PoleStart ("Pole Start (1 = none)", Range(0.4,1.01)) = 1.01
        _EmitLevel ("Glow Below Height", Range(0,1)) = 0
        _EmitStrength ("Glow Strength", Range(0,8)) = 0
        _SeaLevel ("Sea Level (glint below)", Range(0,1)) = 0
        _CloudColor ("Cloud Color", Color) = (1,1,1,1)
        _Cloud ("Cloud cover x, opacity y, scale z, drift w", Vector) = (0.6,0,2.2,0.01)
        _RimColor ("Atmosphere Rim", Color) = (0.5,0.7,1,1)
        _RimStrength ("Rim Strength", Range(0,3)) = 0.6
        _RimPower ("Rim Power", Range(0.5,8)) = 3
        _Ambient ("Ambient", Range(0,1)) = 0.22
        _Desaturate ("Desaturate", Range(0,1)) = 0
        _SelfLit ("Self Lit (stars)", Range(0,4)) = 0
        _Terminator ("Terminator Glow", Range(0,2)) = 0.6
        _CityLights ("City Lights (colonised worlds)", Range(0,2)) = 0
        _CityDir ("City Centre (object space) xyz, cos of spread w", Vector) = (0,1,0,0.7)
        _Wrap ("Light Wrap (terminator softness)", Range(0,0.6)) = 0.12
        _Variation ("Colour Variation", Range(0,1)) = 0
        _Craters ("Craters: amount x, cells per unit y, rim z, floor w", Vector) = (0,5,0.3,0.2)
        _Cracks ("Cracks: amount x, scale y, width z, glow w", Vector) = (0,3,0.02,0)
        _CrackColor ("Crack / Storm Color", Color) = (1,0.48,0.12,1)
        _Dunes ("Dunes: amount x, frequency y, warp z", Vector) = (0,18,5,0)
        _ShallowColor ("Shallows (a = depth band, 0 = none)", Color) = (0.25,0.77,0.79,0)
        _Gloss ("Sea Glint", Range(0,3)) = 1
        _Turbulence ("Band Turbulence", Range(0,2)) = 0
        _Storm ("Storm Centre (object space) xyz, size w (0 = none)", Vector) = (0,-0.3,0.95,0)
        _Terraform ("Terraformed Life (0 = none)", Range(0,1)) = 0
        _TerraColor ("Vegetation Color", Color) = (0.3,0.58,0.25,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _ColA;
            half4 _ColB;
            half4 _ColC;
            half4 _ColD;
            float4 _Steps;
            float4 _Seed;
            float _Scale;
            float _Banding;
            float _BandFreq;
            half4 _PoleColor;
            float _PoleStart;
            float _EmitLevel;
            half _EmitStrength;
            float _SeaLevel;
            half4 _CloudColor;
            float4 _Cloud;
            half4 _RimColor;
            half _RimStrength;
            half _RimPower;
            half _Ambient;
            half _Desaturate;
            half _SelfLit;
            half _Terminator;
            half _CityLights;
            float4 _CityDir;
            float _Wrap;
            half _Variation;
            float4 _Craters;
            float4 _Cracks;
            half4 _CrackColor;
            float4 _Dunes;
            half4 _ShallowColor;
            half _Gloss;
            float _Turbulence;
            float4 _Storm;
            half _Terraform;
            half4 _TerraColor;
        CBUFFER_END

        float4 _LongOrbitSunPos;
        half4 _LongOrbitSunColor;

        float LongOrbitHash(float3 p)
        {
            p = frac(p * 0.3183099 + 0.1);
            p *= 17.0;
            return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
        }

        float LongOrbitNoise(float3 x)
        {
            float3 i = floor(x);
            float3 f = frac(x);
            f = f * f * (3.0 - 2.0 * f);
            float a = lerp(LongOrbitHash(i), LongOrbitHash(i + float3(1, 0, 0)), f.x);
            float b = lerp(LongOrbitHash(i + float3(0, 1, 0)), LongOrbitHash(i + float3(1, 1, 0)), f.x);
            float c = lerp(LongOrbitHash(i + float3(0, 0, 1)), LongOrbitHash(i + float3(1, 0, 1)), f.x);
            float d = lerp(LongOrbitHash(i + float3(0, 1, 1)), LongOrbitHash(i + float3(1, 1, 1)), f.x);
            return lerp(lerp(a, b, f.y), lerp(c, d, f.y), f.z);
        }

        // 1 while a feature of this many cells per unit of the sphere spans several pixels, falling
        // to 0 before it shrinks to a couple of pixels, where it would only shimmer.
        float LongOrbitResolve(float cellsPerUnit, float px)
        {
            return 1.0 - smoothstep(0.12, 0.4, cellsPerUnit * px);
        }

        // Diffuse light with a defined day/night edge: a short smoothstep across the terminator
        // (width set by the wrap) carries the light most of the way up, then Lambert shading
        // takes over. Crisp but soft, instead of the long linear fade into the night side.
        float LongOrbitDiffuse(float ndl, float wrap)
        {
            float lambert = saturate((ndl + wrap) / (1.0 + wrap));
            return smoothstep(-wrap, wrap, ndl) * (0.45 + 0.55 * lambert);
        }

        // Four octaves; the finest one fades to its mean (and is skipped) when it cannot resolve.
        float LongOrbitFbm(float3 p, float fine)
        {
            float sum = LongOrbitNoise(p) * 0.5;
            sum += LongOrbitNoise(p * 2.03 + 11.7) * 0.25;
            sum += LongOrbitNoise(p * 4.11 + 23.1) * 0.125;
            float o4 = 0.5;
            [branch] if (fine > 0.01) o4 = lerp(0.5, LongOrbitNoise(p * 8.27 + 41.3), fine);
            return (sum + o4 * 0.0625) / 0.9375;
        }

        // One crater per hashed cell, as in the city lights: a jittered centre in the middle of the
        // cell and a radius small enough that the crater and its flank never cross the cell edge,
        // so no neighbour search is needed. Measured in 3D, so a centre off the surface gives a
        // smaller circle (free size variety) or none at all. Adds to the colour scale and the
        // normal tilt (object space) of the caller.
        void LongOrbitCrater(float3 p, float3 dir, float coverage, float rimLight, float floorDark, float amount,
                            inout half shade, inout float3 tiltOS)
        {
            float3 cell = floor(p);
            float rnd = LongOrbitHash(cell);
            float3 centre = cell + 0.3 + 0.4 * frac(rnd * float3(13.13, 71.71, 37.37));
            float r = lerp(0.12, 0.22, frac(rnd * 5.37));
            float k = step(frac(rnd * 9.71), coverage) * amount;
            float3 off = p - centre;
            float d = length(off) / r;
            float floorM = 1.0 - smoothstep(0.5, 0.88, d);
            float rim = smoothstep(0.7, 0.95, d) * (1.0 - smoothstep(0.98, 1.3, d));
            shade *= (half)(1.0 - floorM * floorDark * k) * (half)(1.0 + rim * rimLight * k);
            // Wall slopes: the inner wall faces the centre, the outer flank faces away.
            float slope = d < 1.0 ? smoothstep(0.3, 0.95, d) : -0.5 * (1.0 - smoothstep(1.0, 1.35, d));
            float3 across = off - dir * dot(off, dir);
            across *= rsqrt(max(dot(across, across), 1e-8));
            tiltOS += across * (slope * 0.55 * k);
        }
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
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 dirOS : TEXCOORD2;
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
                o.dirOS = input.positionOS.xyz;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 dir = normalize(i.dirOS);
                float3 n = normalize(i.normalWS);
                float3 toSun = normalize(_LongOrbitSunPos.xyz - i.positionWS);
                float3 toEye = normalize(_WorldSpaceCameraPos.xyz - i.positionWS);

                // How much of the unit sphere one pixel covers: every detail layer fades by it.
                // Screen-space derivatives are only taken at the top level, never inside a branch.
                float dirPx = max(length(fwidth(dir)), 1e-5);

                // ---- height field, stretched along the bands on turbulent gas giants
                float3 p = dir * float3(1.0, 1.0 + _Turbulence * 1.5, 1.0) * _Scale + _Seed.xyz;
                float h = LongOrbitFbm(p, LongOrbitResolve(_Scale * 8.27, dirPx));
                float swirl = LongOrbitNoise(dir * 2.3 + _Seed.zxy);
                float grain = LongOrbitNoise(dir * 19.0 + _Seed.yzx);   // unfaded: the city lights use it
                float fine = LongOrbitResolve(19.0, dirPx);
                float grainSeen = lerp(0.5, grain, fine);

                // ---- gas giants: a storm oval the bands flow round, and eddies along the band edges
                float lat = dir.y;
                float stormE = 9.0;
                float2 stormUV = float2(0.0, 0.0);
                [branch] if (_Storm.w > 0.001)
                {
                    float3 sd = normalize(_Storm.xyz);
                    float3 east = normalize(cross(float3(0.0, 1.0, 0.0), sd));
                    float3 north = cross(sd, east);
                    float3 off = dir - sd;
                    stormUV = float2(dot(off, east), dot(off, north)) / _Storm.w;
                    stormE = dot(dir, sd) > 0.0 ? length(float2(stormUV.x * 0.6, stormUV.y)) : 9.0;
                    float bulge = saturate(1.6 - stormE);
                    lat -= stormUV.y * _Storm.w * 0.6 * bulge * bulge;
                }
                [branch] if (_Turbulence > 0.001)
                {
                    float3 q = float3(dir.x * 5.0, dir.y * 12.0, dir.z * 5.0) + _Seed.yzx;
                    float eddy = LongOrbitNoise(q) - 0.5;
                    float fineEddy = LongOrbitResolve(26.0, dirPx);
                    [branch] if (fineEddy > 0.01) eddy += (LongOrbitNoise(q * 2.17 + 7.3) - 0.5) * 0.5 * fineEddy;
                    lat += eddy * 0.11 * _Turbulence * LongOrbitResolve(12.0, dirPx);
                }
                float band = sin(lat * _BandFreq + swirl * 3.0 + h * 2.5) * 0.5 + 0.5;
                h = lerp(h, band, _Banding);

                // ---- four-step palette with crisp edges, softened only as far as the pixel needs
                float hw = fwidth(h);
                float s = max(max(_Steps.w, hw * 0.8), 1e-4);
                half3 col = lerp(_ColA.rgb, _ColB.rgb, smoothstep(_Steps.x - s, _Steps.x + s, h));
                col = lerp(col, _ColC.rgb, smoothstep(_Steps.y - s, _Steps.y + s, h));
                col = lerp(col, _ColD.rgb, smoothstep(_Steps.z - s, _Steps.z + s, h));

                // Inside each step the colour shades from its lower to its upper edge, so a biome
                // reads as terrain rather than a flat fill, and a broad warm/cool drift keeps large
                // regions from repeating.
                float lo = h < _Steps.x ? 0.0 : (h < _Steps.y ? _Steps.x : (h < _Steps.z ? _Steps.y : _Steps.z));
                float hi = h < _Steps.x ? _Steps.x : (h < _Steps.y ? _Steps.y : (h < _Steps.z ? _Steps.z : 1.0));
                half inStep = (half)saturate((h - lo) / max(hi - lo, 1e-3));
                // Faded to nothing at the step edges, where it would otherwise jump unsmoothed.
                half edgeFade = (half)smoothstep(0.0, 2.0 * s, min(h - lo, hi - h));
                col *= 1.0 + _Variation * (inStep - 0.5) * edgeFade * 0.3;
                col *= 1.0 + _Variation * ((half)swirl - 0.5) * half3(0.5, 0.22, -0.25);

                // Fine grain so large flat areas are not perfectly uniform.
                col *= 0.9 + 0.2 * (half)grainSeen;

                // ---- storm oval: a dark core wound into a spiral, inside a pale collar
                [branch] if (stormE < 1.2)
                {
                    float spin = sin(stormE * 9.0 + atan2(stormUV.y, stormUV.x + 1e-5) * 2.0);
                    float core = 1.0 - smoothstep(0.78, 0.95, stormE);
                    float collar = smoothstep(0.62, 0.86, stormE) * core;
                    half3 storm = _CrackColor.rgb * (half)(0.9 + 0.12 * spin * fine);
                    storm = lerp(storm, _ColD.rgb, (half)collar * 0.8);
                    col = lerp(col, storm, (half)core);
                }

                // Polar caps whose edge follows the terrain.
                float poleAA = 0.015 + dirPx * 0.5;
                float pole = smoothstep(_PoleStart - poleAA, _PoleStart + poleAA, abs(dir.y) + (h - 0.5) * 0.16 + (grainSeen - 0.5) * 0.05);
                pole *= step(_PoleStart, 1.0);
                col = lerp(col, _PoleColor.rgb, (half)pole);

                // ---- sea: everything below sea level, with turquoise shallows and a pale surf line
                float seaAA = hw + 0.002;
                float water = (1.0 - smoothstep(_SeaLevel - seaAA, _SeaLevel + seaAA, h)) * step(0.001, _SeaLevel) * (1.0 - pole);
                [branch] if (_ShallowColor.a > 0.001)
                {
                    float shallow = smoothstep(_SeaLevel - _ShallowColor.a, _SeaLevel, h) * water;
                    col = lerp(col, _ShallowColor.rgb, (half)(shallow * shallow * 0.85));
                    float surf = 1.0 - smoothstep(0.0, 0.004 + seaAA, abs(h - _SeaLevel + 0.003));
                    col = lerp(col, half3(0.88, 0.95, 0.93), (half)(surf * 0.35 * fine * (1.0 - pole)));
                }
                float land = 1.0 - water;

                // ---- terraformed life (v0.21.0): vegetation spreads over the land from the coasts
                // up, below the highest step and off the ice, in patches that grow with _Terraform.
                // No new noise: it reuses the height, the swirl and the grain. Uniform branch, so
                // untouched worlds pay nothing; no derivatives inside.
                [branch] if (_Terraform > 0.001)
                {
                    float lowland = smoothstep(_SeaLevel + 0.005, _SeaLevel + 0.04, h) * (1.0 - smoothstep(_Steps.z - 0.03, _Steps.z + 0.01, h));
                    float patch = smoothstep(0.35, 0.6, swirl * 0.7 + grainSeen * 0.3 + (_Terraform - 0.6) * 0.9);
                    float veg = lowland * patch * land * (1.0 - pole) * saturate(_Terraform * 3.0);
                    half3 green = _TerraColor.rgb * (half)(0.8 + 0.35 * inStep);
                    col = lerp(col, green, (half)(veg * 0.85));
                }

                // ---- relief: craters and dunes shade the colour and tilt the lighting normal
                float3 tiltOS = float3(0.0, 0.0, 0.0);
                half shade = 1.0;
                [branch] if (_Craters.x > 0.001)
                {
                    float bigFade = LongOrbitResolve(_Craters.y * 0.9, dirPx) * _Craters.x * land;
                    float smallFade = LongOrbitResolve(_Craters.y * 2.4, dirPx) * _Craters.x * land;
                    [branch] if (bigFade > 0.01)
                        LongOrbitCrater(dir * (_Craters.y * 0.45) + _Seed.zxy, dir, 0.55, _Craters.z, _Craters.w, bigFade, shade, tiltOS);
                    [branch] if (smallFade > 0.01)
                        LongOrbitCrater(dir * _Craters.y + _Seed.yzx, dir, 0.75, _Craters.z, _Craters.w, smallFade, shade, tiltOS);
                }
                [branch] if (_Dunes.x > 0.001)
                {
                    // Wave fronts across a tilted axis, warped by the terrain; faded near the axis
                    // (where they would close into rings) and kept to the sand seas.
                    float3 axis = float3(0.3313, 0.9114, 0.2445);
                    float along = dot(dir, axis);
                    float duneFade = LongOrbitResolve(_Dunes.y * 1.5, dirPx) * _Dunes.x * land
                                   * smoothstep(_Steps.x, _Steps.x + 0.05, h) * (1.0 - smoothstep(_Steps.z - 0.04, _Steps.z, h))
                                   * (1.0 - smoothstep(0.7, 0.92, abs(along)));
                    [branch] if (duneFade > 0.01)
                    {
                        float wave = along * _Dunes.y + (h - 0.5) * _Dunes.z + swirl * 1.5;
                        float f = frac(wave);
                        // Long gentle windward slope, short steep slip face, a crisp crest between.
                        float crest = f < 0.78 ? f / 0.78 : (1.0 - f) / 0.22;
                        float slope = f < 0.78 ? 0.35 : -1.0;
                        shade *= (half)(1.0 + ((crest - 0.5) * 0.16 - (slope < 0.0 ? 0.07 : 0.0)) * duneFade);
                        float3 g = axis - dir * along;
                        g *= rsqrt(max(dot(g, g), 1e-8));
                        tiltOS += g * (slope * 0.6 * duneFade);
                    }
                }
                col *= shade;

                // ---- cracks: thin lines where a noise crosses its middle value, on land above the
                // lava or the sea. They widen and dim with distance instead of breaking into dashes.
                float crack = 0.0;
                [branch] if (_Cracks.x > 0.001)
                {
                    float3 cp = dir * _Cracks.y + _Seed.zxy * 1.3;
                    float cn = LongOrbitNoise(cp) * 0.7 + LongOrbitNoise(cp * 2.31 + 5.7) * 0.3;
                    float aa = dirPx * _Cracks.y * 0.8;
                    float width = _Cracks.z;
                    float floorLevel = max(_EmitLevel, _SeaLevel);
                    crack = (1.0 - smoothstep(width * 0.4, width + aa, abs(cn - 0.5))) * (width / (width + aa));
                    crack *= _Cracks.x * smoothstep(floorLevel + 0.01, floorLevel + 0.05, h) * (1.0 - pole);
                    col = lerp(col, _CrackColor.rgb, (half)crack);
                }

                half grey = dot(col, half3(0.299, 0.587, 0.114));
                col = lerp(col, half3(grey, grey, grey), _Desaturate);
                // Grain and crater rims must not push white ice or pale bands past the bloom threshold
                // (stars keep their unclamped colours).
                col = lerp(min(col, (half3)1.0), col, (half)saturate(_SelfLit));

                // ---- light from the star: a small wrap, so the terminator is crisp but not cut
                float ndl = dot(n, toSun);
                float wrap = max(_Wrap, 0.01);
                float lit = LongOrbitDiffuse(ndl, wrap);
                float3 nb = n;
                [branch] if (dot(tiltOS, tiltOS) > 1e-6)
                    nb = normalize(n - TransformObjectToWorldDir(tiltOS, false) / max(length(TransformObjectToWorldDir(float3(1.0, 0.0, 0.0), false)), 1e-4));
                float litRelief = LongOrbitDiffuse(dot(nb, toSun), wrap);
                half3 ambient = _Ambient * half3(0.82, 0.9, 1.12);
                half3 light = ambient + (1.0 - _Ambient) * (half)lit * _LongOrbitSunColor.rgb;
                half3 groundLight = ambient + (1.0 - _Ambient) * (half)litRelief * _LongOrbitSunColor.rgb;

                // Sea glint: a sharp sun highlight over a broad sheen, on the day side only.
                float3 halfway = normalize(toSun + toEye);
                float nh = saturate(dot(n, halfway));
                float glint = (pow(nh, 120.0) * 1.3 + pow(nh, 16.0) * 0.12) * water * _Gloss * saturate(ndl * 4.0);

                half3 surface = col * groundLight + glint * _LongOrbitSunColor.rgb;

                // Lava and other self-glowing lowlands, and glowing cracks.
                float glow = (1.0 - smoothstep(_EmitLevel - 0.03, _EmitLevel + 0.03, h)) * step(0.001, _EmitLevel);
                surface += col * glow * _EmitStrength;
                surface += _CrackColor.rgb * (half)(crack * (0.6 + 0.4 * crack) * _Cracks.w);

                // Cloud layer drifting slowly around the axis.
                float cloud = 0.0;
                [branch] if (_Cloud.y > 0.001)
                {
                    float drift = _Time.y * _Cloud.w;
                    float cd = cos(drift), sd = sin(drift);
                    float3 cp = float3(dir.x * cd - dir.z * sd, dir.y * 1.6, dir.x * sd + dir.z * cd);
                    float cloudField = LongOrbitFbm(cp * _Cloud.z + _Seed.zyx + 5.0, LongOrbitResolve(_Cloud.z * 8.27, dirPx));
                    cloud = smoothstep(_Cloud.x, _Cloud.x + 0.08, cloudField) * _Cloud.y;
                    surface = lerp(surface, _CloudColor.rgb * light, (half)cloud);
                }

                // Night-side city lights on colonised worlds: warm dots in hashed direction cells,
                // clustered round the colony and thinned by the grain noise. Uniform branch: only
                // worlds with a colony pay for it. The pixel footprint is taken outside the branch,
                // since screen-space derivatives must not be taken inside flow control.
                [branch] if (_CityLights > 0.001)
                {
                    float toCity = dot(dir, _CityDir.xyz);
                    float spread = smoothstep(_CityDir.w, lerp(_CityDir.w, 1.0, 0.45), toCity);
                    float3 cityP = dir * 46.0 + _Seed.xyz;
                    float3 cell = floor(cityP);
                    float pick = LongOrbitHash(cell);
                    float3 centre = cell + 0.3 + 0.4 * frac(pick * float3(13.13, 71.71, 37.37));
                    // The dot grows with the pixel footprint and dims to match, so far away it
                    // becomes a faint warm haze instead of sparkling.
                    float rad = 0.2 + dirPx * 46.0;
                    float3 off = cityP - centre;
                    off -= dir * dot(off, dir);   // across the surface only (see the sky's star cells)
                    float spot = saturate(1.0 - length(off) / rad);
                    float has = step(1.0 - spread * 0.22 * (0.4 + grain), frac(pick * 7.77 + 0.3));
                    float night = 1.0 - smoothstep(-0.25, 0.02, ndl);
                    float cityGlow = spot * spot * has * night * (1.0 - water) * (1.0 - cloud * 0.7) * (0.2 / rad);
                    surface += half3(1.0, 0.72, 0.38) * cityGlow * _CityLights * 1.3;
                }

                // Atmosphere rim on the lit limb, with only a faint trace round the night side.
                float ndv = saturate(dot(n, toEye));
                float fresnel = pow(1.0 - ndv, _RimPower) * _RimStrength;
                surface += _RimColor.rgb * (half)(fresnel * (0.06 + 0.94 * smoothstep(-0.2, 0.5, ndl)));

                // Terminator glow: the atmosphere colour bleeds a little into the night side along
                // the day/night line. Scales with the rim strength, so airless rock barely shows it.
                float term = saturate(1.0 - abs(ndl + 0.05) * 3.5);
                surface += _RimColor.rgb * (half)(term * term * _Terminator * _RimStrength * 0.15);

                // Stars ignore external light and simply glow, with a hot rim at the limb.
                half3 star = col * _SelfLit * (0.75 + 0.5 * ndv) + _ColD.rgb * (pow(1.0 - ndv, 3.0) * 0.35 * _SelfLit);
                surface = lerp(surface, star, saturate(_SelfLit));

                return half4(surface, 1.0);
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
