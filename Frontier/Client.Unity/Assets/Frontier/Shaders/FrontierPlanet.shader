// Stylized planet (and star) surface, shaded per pixel with procedural noise: no texture maps.
// A height field picks a colour from a four-step palette with soft cartoon edges; optional
// latitude banding (deserts, gas giants), polar caps, glowing lava, sea glint and a drifting
// cloud layer are all driven by material properties set per world type.
// PERFORMANCE NOTE: this is three to six noise octaves per pixel. Fine on desktop; it must be
// profiled on the target phones (spec AC-11) and may need a cheaper low-quality variant.
Shader "Frontier/Planet"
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
        CBUFFER_END

        float4 _FrontierSunPos;
        half4 _FrontierSunColor;

        float FrontierHash(float3 p)
        {
            p = frac(p * 0.3183099 + 0.1);
            p *= 17.0;
            return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
        }

        float FrontierNoise(float3 x)
        {
            float3 i = floor(x);
            float3 f = frac(x);
            f = f * f * (3.0 - 2.0 * f);
            float a = lerp(FrontierHash(i), FrontierHash(i + float3(1, 0, 0)), f.x);
            float b = lerp(FrontierHash(i + float3(0, 1, 0)), FrontierHash(i + float3(1, 1, 0)), f.x);
            float c = lerp(FrontierHash(i + float3(0, 0, 1)), FrontierHash(i + float3(1, 0, 1)), f.x);
            float d = lerp(FrontierHash(i + float3(0, 1, 1)), FrontierHash(i + float3(1, 1, 1)), f.x);
            return lerp(lerp(a, b, f.y), lerp(c, d, f.y), f.z);
        }

        float FrontierFbm(float3 p)
        {
            float sum = FrontierNoise(p) * 0.5;
            sum += FrontierNoise(p * 2.03 + 11.7) * 0.25;
            sum += FrontierNoise(p * 4.11 + 23.1) * 0.125;
            sum += FrontierNoise(p * 8.27 + 41.3) * 0.0625;
            return sum / 0.9375;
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
                float3 toSun = normalize(_FrontierSunPos.xyz - i.positionWS);
                float3 toEye = normalize(_WorldSpaceCameraPos.xyz - i.positionWS);

                // Height field, optionally pulled towards horizontal bands.
                float3 p = dir * _Scale + _Seed.xyz;
                float h = FrontierFbm(p);
                float swirl = FrontierNoise(dir * 2.3 + _Seed.zxy);
                float band = sin(dir.y * _BandFreq + swirl * 3.0 + h * 2.0) * 0.5 + 0.5;
                h = lerp(h, band, _Banding);

                // Four-step palette with soft cartoon edges.
                float s = _Steps.w;
                half3 col = lerp(_ColA.rgb, _ColB.rgb, smoothstep(_Steps.x - s, _Steps.x + s, h));
                col = lerp(col, _ColC.rgb, smoothstep(_Steps.y - s, _Steps.y + s, h));
                col = lerp(col, _ColD.rgb, smoothstep(_Steps.z - s, _Steps.z + s, h));

                // Fine grain so large flat areas are not perfectly uniform.
                float grain = FrontierNoise(dir * 19.0 + _Seed.yzx);
                col *= 0.9 + 0.2 * grain;

                // Polar caps with a ragged edge.
                float pole = smoothstep(_PoleStart - 0.03, _PoleStart + 0.03, abs(dir.y) + (grain - 0.5) * 0.08);
                col = lerp(col, _PoleColor.rgb, pole);

                half grey = dot(col, half3(0.299, 0.587, 0.114));
                col = lerp(col, half3(grey, grey, grey), _Desaturate);

                // Light from the star, wrapped so the night side stays readable.
                float ndl = dot(n, toSun);
                float lit = saturate(ndl * 0.65 + 0.35);
                lit = lit * lit;
                half3 light = _Ambient + (1.0 - _Ambient) * lit * _FrontierSunColor.rgb;

                // Sea glint.
                float water = step(h, _SeaLevel) * (1.0 - pole);
                float3 halfway = normalize(toSun + toEye);
                float glint = pow(saturate(dot(n, halfway)), 48.0) * water * 0.9;

                half3 surface = col * light + glint * _FrontierSunColor.rgb;

                // Lava and other self-glowing lowlands.
                float glow = (1.0 - smoothstep(_EmitLevel - 0.03, _EmitLevel + 0.03, h)) * step(0.001, _EmitLevel);
                surface += col * glow * _EmitStrength;

                // Cloud layer drifting slowly around the axis.
                float drift = _Time.y * _Cloud.w;
                float3 cp = float3(dir.x * cos(drift) - dir.z * sin(drift), dir.y * 1.6, dir.x * sin(drift) + dir.z * cos(drift));
                float cloudField = FrontierFbm(cp * _Cloud.z + _Seed.zyx + 5.0);
                float cloud = smoothstep(_Cloud.x, _Cloud.x + 0.08, cloudField) * _Cloud.y;
                surface = lerp(surface, _CloudColor.rgb * light, cloud);

                // Night-side city lights on colonised worlds: warm dots in hashed direction cells,
                // clustered round the colony and thinned by the grain noise. Uniform branch: only
                // worlds with a colony pay for it. The pixel footprint is taken outside the branch,
                // since screen-space derivatives must not be taken inside flow control.
                float dirPx = length(fwidth(dir));
                [branch] if (_CityLights > 0.001)
                {
                    float toCity = dot(dir, _CityDir.xyz);
                    float spread = smoothstep(_CityDir.w, lerp(_CityDir.w, 1.0, 0.45), toCity);
                    float3 cityP = dir * 46.0 + _Seed.xyz;
                    float3 cell = floor(cityP);
                    float pick = FrontierHash(cell);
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

                // Atmosphere rim, strongest on the lit side.
                float ndv = saturate(dot(n, toEye));
                float fresnel = pow(1.0 - ndv, _RimPower) * _RimStrength;
                surface += _RimColor.rgb * fresnel * (0.2 + 0.8 * lit);

                // Terminator glow: the atmosphere colour bleeds a little into the night side along
                // the day/night line. Scales with the rim strength, so airless rock barely shows it.
                float term = saturate(1.0 - abs(ndl + 0.12) * 4.0);
                surface += _RimColor.rgb * (term * term * _Terminator * _RimStrength * 0.35);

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
