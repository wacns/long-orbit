// Stylized lit shader for planets, ships and buildings.
// Light comes from the star at _LongOrbitSunPos (set from script), so every world gets a correct
// day and night side without any scene lights. Vertex colour carries the palette; its alpha is an
// emission mask (lava cracks, lit windows, engine blocks).
//
// Hull path: materials with _HullDetail = 1 switch to a small PBR-style hull model when the detail
// layers are loaded (_LO_ArtReady) and the graphics quality is High (_LO_Quality). It is a uniform
// branch, not a keyword. Otherwise the original seam-grid look runs, plus baked occlusion, nav-light
// blinking and the build-cut reveal, which work on both paths.
//
// Vertex data: UV0 = (material slot, part hash 0..1, baked occlusion 0..1, 0).
// Slots: 0 painted hull, 1 bare metal, 2 dark composite, 3 window band, 4 solar, 5 grille,
// 6 steady light or nozzle, 7 nav blink, 8 white strobe.
Shader "LongOrbit/Toon"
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
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        // Same block in every pass (SRP Batcher). Every entry is also in Properties.
        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _RimColor;
            half _RimPower;
            half _RimStrength;
            half _Ambient;
            half _Emission;
            half _Desaturate;
            half _Unlit;
            float _SeamScale;
            half _SeamStrength;
            float _NoiseScale;
            half _NoiseStrength;
            half _HullDetail;
            half4 _PaintA;
            half4 _PaintB;
            float _HullTile;
            float _WindowCell;
            half _WindowBoost;
            float _BuildCut;
            float _BuildCutWidth;
            half4 _BuildCutColor;
            half4 _GroundColor;
            float4 _GroundPos;
        CBUFFER_END

        float4 _LongOrbitSunPos;
        half4 _LongOrbitSunColor;

        // Globals from the art loader (0 until bound) and from the space track (0 when it is absent).
        float _LO_ArtReady;
        float _LO_Quality;
        float _LO_MotionScale;
        float _LO_SkyCubeReady;
        half4 _LO_SkyTint;
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma target 3.5

            TEXTURE2D_ARRAY(_LO_HullArr);
            SAMPLER(sampler_linear_repeat);
            TEXTURECUBE(_LO_SkyCube);
            SAMPLER(sampler_linear_clamp);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                float4 uv0 : TEXCOORD0;     // slot, part hash, occlusion, 0
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float3 positionOS : TEXCOORD2;  // object space, nudged just inside the face
                half3 seamMask : TEXCOORD3;     // which object axes may draw seams on this face
                half3 normalOS : TEXCOORD4;     // object-space normal, picks the projection axis
                float4 data : TEXCOORD5;        // slot, part hash, occlusion, object-space y (not nudged)
                half4 color : COLOR;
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
                // Nudged inward so a face lying exactly on a grid plane never straddles two cells.
                o.positionOS = input.positionOS.xyz - input.normalOS * 0.002;
                // Seams run along the axes a face extends in; the axis closest to its normal is
                // masked out, so a face sitting on a grid plane does not go dark all over.
                o.seamMask = saturate((0.9 - abs((half3)input.normalOS)) * 5.0);
                o.normalOS = (half3)input.normalOS;
                o.data = float4(input.uv0.xyz, input.positionOS.y);
                o.color = input.color;
                return o;
            }

            // Sin-free hash, 0..1, for one value per integer cell.
            float LongOrbitHash13(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.zyx + 31.32);
                return frac((p.x + p.y) * p.z);
            }

            // Albedo multiplier for surface detail without textures: faint panel seams on a grid
            // aligned to the object axes, a slight tint per panel and a soft large-scale variation.
            // Seams and panel tint fade out where panels shrink to a few pixels, so small or distant
            // buildings do not shimmer.
            half LongOrbitSurfaceDetail(float3 positionOS, half3 seamMask)
            {
                float3 p = positionOS * _SeamScale;
                float3 fw = max(fwidth(p), 1e-4);
                float3 dist = abs(frac(p + 0.5) - 0.5);                 // distance to the nearest grid line, in cells
                half3 seams = (half3)saturate(1.0 - (dist - 0.03) / fw); // thin line, about a pixel wider, anti-aliased
                half seam = max(max(seams.x * seamMask.x, seams.y * seamMask.y), seams.z * seamMask.z);
                half fade = (half)saturate(1.5 - max(fw.x, max(fw.y, fw.z)) * 6.0);

                half panel = (half)LongOrbitHash13(floor(p) + 17.0) * 2.0 - 1.0;
                float3 q = positionOS * _NoiseScale;
                half soft = (half)(sin(q.x * 1.7 + sin(q.z * 1.3)) * sin(q.y * 1.9 + q.z * 0.6 + q.x * 0.4));
                half variation = soft * 0.6 + panel * 0.4 * fade;

                return (1.0 - seam * fade * _SeamStrength) * (1.0 + variation * _NoiseStrength);
            }

            // Nav lights: slot 7 red/green blink, slot 8 white strobe, phase from the part hash.
            // Steadily on when motion is reduced or the global is unset (_LO_MotionScale 0).
            half LongOrbitBlink(float slot, float phase)
            {
                bool strobe = slot > 7.5;
                float rate = strobe ? 1.1 : 0.8;
                float duty = strobe ? 0.08 : 0.5;
                half on = (half)step(frac(_Time.y * rate + phase), duty);
                return slot > 6.5 ? lerp((half)1.0, on, (half)_LO_MotionScale) : (half)1.0;
            }

            // Quarter turns for the detail: swap gives (-y, x), half flips both (180 degrees).
            float2 LongOrbitTurn(float2 a, bool swap, float half180)
            {
                return (swap ? float2(-a.y, a.x) : a) * half180;
            }

            // Hull path (uniform branch on _HullDetail * _LO_ArtReady * _LO_Quality), slots 0-5;
            // lights (6-8) are handled in frag. dpx, dpy = screen derivatives of positionOS, taken
            // before any per-slot branch.
            //
            // Cost (limit: 6 fetches, about 120 ALU). Counted on the fxc ps_5_0 listing of the
            // whole fragment with this path forced on and the slot fixed; fxc instructions stand
            // in for mobile ALU:
            // - Fetches: 1 from _LO_HullArr, plus 1 sky-cube fetch only when _LO_SkyCubeReady.
            //   2 at most.
            // - Painted or composite pixel: 166 instructions = 143 ALU + 1 fetch + 12 moves
            //   + 10 for the build cut that both paths share. With the sky cube: 176.
            // - Metal 162, solar 156, grille 145 (no fetch), lights 24 (no fetch).
            // - Window band 196, only on its own triangles (coherent branch).
            // - The fallback path is 106 (82 before the hull work; the rest is the build cut,
            //   blink, occlusion and slot decode).
            half3 LongOrbitHull(Varyings i, float slot, float3 dpx, float3 dpy, half3 vertexEmission)
            {
                float hash = i.data.y;
                half occ = (half)saturate(i.data.z);
                bool metalSlot = slot > 0.5 && slot < 1.5;
                bool window = slot > 2.5 && slot < 3.5;
                bool solar = slot > 3.5 && slot < 4.5;
                bool grille = slot > 4.5;

                // ---- dominant-axis box projection on the object position
                // w = the projection axis; U, V = the face's two in-plane axes. U is negated on back
                // faces (and on +Z) so the detail is never mirrored.
                float3 nOS = (float3)i.normalOS;   // interpolated, near unit length; n is normalized below
                float3 an = abs(nOS);
                float3 w = an.x >= max(an.y, an.z) ? float3(1.0, 0.0, 0.0) : (an.y >= an.z ? float3(0.0, 1.0, 0.0) : float3(0.0, 0.0, 1.0));
                float axisN = dot(nOS, w);
                float3 axU = float3(w.y + w.z, 0.0, w.x) * ((axisN < 0.0) != (w.z > 0.5) ? -1.0 : 1.0);
                float3 axV = float3(0.0, w.x + w.z, w.y);
                float2 face = float2(dot(i.positionOS, axU), dot(i.positionOS, axV));   // object units

                // Per-part offset and quarter turn, so neighbouring parts do not line up.
                bool swap = frac(hash * 7.31) >= 0.5;
                float half180 = frac(hash * 3.17) >= 0.5 ? -1.0 : 1.0;
                float2 uv = LongOrbitTurn(face * _HullTile, swap, half180) + float2(hash, frac(hash * 13.37));
                // Explicit gradients: on a flat face the position derivative lies in the face plane,
                // so its length is the projected UV derivative. Edges between faces and parts then
                // keep the right mip instead of dropping to the smallest one.
                float2 dx = float2(length(dpx) * _HullTile, 0.0);
                float2 dy = float2(0.0, length(dpy) * _HullTile);
                float layer = metalSlot ? 1.0 : (solar ? 2.0 : 0.0);

                half4 texel = (half4)SAMPLE_TEXTURE2D_ARRAY_GRAD(_LO_HullArr, sampler_linear_repeat, uv, layer, dx, dy);
                // The packer centres tone at 0.5 (2nd/98th percentiles 0.15/0.85); turn it into a
                // multiplier around 1, so the paint or vertex colour stays the mean albedo.
                half tone = 1.0 + (texel.b - 0.5) * 1.2;

                // ---- normal: whiteout blend of the detail normal with the face normal, no tangents
                half detailNormal = (slot < 2.5 || solar) ? (half)1.0 : (half)0.0;   // slots 0, 1, 2 and 4
                half2 dn = (texel.rg * 2.0 - 1.0) * detailNormal;
                half dz = sqrt(saturate(1.0 - dot(dn, dn)));
                float2 dnFace = (swap ? float2(dn.y, -dn.x) : (float2)dn) * half180;   // undo the quarter turn
                float3 t = float3(dnFace + float2(dot(nOS, axU), dot(nOS, axV)), dz * axisN);
                float3 n = TransformObjectToWorldNormal(axU * t.x + axV * t.y + w * t.z);

                // ---- material per slot
                half3 vrgb = i.color.rgb;
                half3 albedo = vrgb * tone;
                half metal = metalSlot ? (half)1.0 : (solar ? (half)0.6 : (half)0.0);
                half rough = solar ? (half)0.15 : texel.a;
                if (slot < 0.5) albedo = lerp(_PaintA.rgb, _PaintB.rgb, (half)step(0.75, hash)) * tone;
                // Slots 0-2 and 5 carry no vertex emission by contract (alpha 0); kept so a part
                // without a slot still glows as before. Solar never glows; windows are set below.
                half3 emission = solar ? (half3)0 : vertexEmission;

                [branch] if (window)
                {
                    float2 faceFw = abs(float2(dot(dpx, axU), dot(dpx, axV))) + abs(float2(dot(dpy, axU), dot(dpy, axV)));
                    // Dark hull with a grid of lit panes; about 55% lit, warm white or cyan, HDR 4-8.
                    float2 cellSize = max(float2(_WindowCell, _WindowCell * 1.4), 1e-4);   // about 1:1.4 cells
                    float2 g = face / cellSize;
                    float2 fwG = max(faceFw / cellSize, 1e-4);
                    const float2 paneHalf = float2(0.30, 0.34);
                    float2 pane2 = saturate((paneHalf - abs(frac(g) - 0.5)) / fwG + 0.5);   // anti-aliased pane edges
                    float h1 = LongOrbitHash13(float3(floor(g), dot(w, float3(0.0, 17.0, 34.0)) + hash * 113.0));
                    float h2 = frac(h1 * 37.17);
                    half3 cyan = half3(0.45, 0.85, 1.0);
                    half3 paneColour = h2 < 0.3 ? cyan : vrgb;
                    half level = (half)(step(h1, 0.55) * lerp(4.0, 8.0, frac(h2 * 7.1)));
                    // A few panes breathe slowly; none at all with reduced motion.
                    half flicker = 1.0 - (half)(_LO_MotionScale * step(0.85, h2) * (0.125 + 0.125 * sin(_Time.y * (0.6 + h1 * 1.4) + h2 * 6.283)));
                    half3 cellLight = paneColour * ((half)(pane2.x * pane2.y) * level * flicker);
                    // Cells under about 1.5 px fade to the grid's average so the band never shimmers.
                    half3 avgLight = lerp(vrgb, cyan, (half)0.3) * (half)(0.55 * 4.0 * paneHalf.x * paneHalf.y * 6.0);
                    half gridFade = (half)saturate((0.7 - max(fwG.x, fwG.y)) * 4.0);
                    albedo = half3(0.05, 0.055, 0.065) * tone;
                    rough = 0.3;
                    emission = lerp(avgLight, cellLight, gridFade) * _WindowBoost;
                }
                else if (grille)
                {
                    // Anti-aliased stripes along the face's second axis, one per 0.025 object units.
                    float sg = face.y * 40.0;
                    float sfw = max((abs(dot(dpx, axV)) + abs(dot(dpy, axV))) * 40.0, 1e-4);
                    half stripe = (half)saturate((abs(frac(sg) - 0.5) - 0.18) / sfw + 0.5);
                    stripe = lerp((half)0.6, stripe, (half)saturate((0.7 - sfw) * 4.0));
                    albedo = vrgb * lerp((half)0.35, (half)1.0, stripe);
                    metal = 0.3;
                    rough = 0.55;
                }

                half grey = dot(albedo, half3(0.299, 0.587, 0.114));
                albedo = lerp(albedo, half3(grey, grey, grey), _Desaturate) * _BaseColor.rgb;

                // ---- lighting: wrap Lambert (0.3), GGX + Schlick, hemisphere ambient, sky reflection
                float3 L = normalize(_LongOrbitSunPos.xyz - i.positionWS);
                float3 V = normalize(_WorldSpaceCameraPos.xyz - i.positionWS);
                float3 H = normalize(L + V);
                float NoL = dot(n, L);
                float NoV = saturate(dot(n, V));
                float NoH = saturate(dot(n, H));
                float LoH = saturate(dot(L, H));

                half sunLit = lerp((half)saturate((NoL + 0.3) / 1.3), (half)1.0, _Unlit);

                float r = max((float)rough, 0.08);
                float r2 = r * r;
                float d = NoH * NoH * (r2 - 1.0) + 1.00001;
                float ggx = min(r2 / (d * d * max(0.1, LoH * LoH) * (4.0 * r + 2.0)), 64.0);
                half3 f0 = lerp(half3(0.04, 0.04, 0.04), albedo, metal);
                half fl = (half)(1.0 - LoH);
                half fl2 = fl * fl;
                half3 fresnel = f0 + (1.0 - f0) * (fl2 * fl2 * fl);
                half3 diffuse = albedo * (1.0 - metal);
                half3 direct = (diffuse * sunLit + fresnel * (half)(ggx * saturate(NoL))) * _LongOrbitSunColor.rgb;

                // Hemisphere ambient: sky from above, the body below from underneath.
                float3 up = _GroundPos.w > 0.5 ? normalize(i.positionWS - _GroundPos.xyz) : float3(0.0, 1.0, 0.0);
                half3 sky = _LO_SkyCubeReady >= 0.5 ? _LO_SkyTint.rgb : half3(0.30, 0.36, 0.48);
                half3 ground = _GroundColor.a > 0.5 ? _GroundColor.rgb : half3(0.06, 0.06, 0.06);
                half strength = 0.15 + _Ambient;
                half3 hemi = lerp(ground, sky, (half)(dot(n, up) * 0.5 + 0.5)) * strength;

                // Reflection: the sky cube at a roughness mip when the space track has baked it;
                // otherwise the hemisphere colour stands in (no fetch).
                half3 reflection = hemi;
                [branch] if (_LO_SkyCubeReady >= 0.5)
                    reflection = (half3)SAMPLE_TEXTURECUBE_LOD(_LO_SkyCube, sampler_linear_clamp, reflect(-V, n), r * 6.0).rgb;
                half fv = (half)(1.0 - NoV);
                half fv2 = fv * fv;
                half3 envF = f0 + (max((half3)(1.0 - r), f0) - f0) * (fv2 * fv2 * fv);

                half3 colour = (direct + diffuse * hemi + envF * reflection) * (1.0 - occ);
                half rim = (half)pow(fv, _RimPower) * 0.2;
                colour += _RimColor.rgb * rim * (0.25 + 0.75 * sunLit);
                return colour + emission;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float slot = floor(i.data.x + 0.5);
                half blink = LongOrbitBlink(slot, i.data.y);

                half3 albedo = i.color.rgb * _BaseColor.rgb;
                half grey = dot(albedo, half3(0.299, 0.587, 0.114));
                albedo = lerp(albedo, half3(grey, grey, grey), _Desaturate);
                half3 emission = albedo * i.color.a * _Emission * blink;

                half3 result;
                [branch] if (_HullDetail * _LO_ArtReady * _LO_Quality > 0.5)
                {
                    float3 dpx = ddx(i.positionOS);
                    float3 dpy = ddy(i.positionOS);
                    // Lights and nozzles (slots 6-8) are emissive only, HDR. The slot is constant per
                    // triangle (so per 2x2 quad), so this branch is coherent.
                    [branch] if (slot > 5.5)
                        result = emission * 3.0;
                    else
                        result = LongOrbitHull(i, slot, dpx, dpy, emission);
                }
                else
                {
                    half3 n = normalize(i.normalWS);
                    half3 toSun = normalize(_LongOrbitSunPos.xyz - i.positionWS);
                    half3 toEye = normalize(_WorldSpaceCameraPos.xyz - i.positionWS);

                    // Detail only touches the lit surface: emissive parts keep their exact colour.
                    half detail = lerp(LongOrbitSurfaceDetail(i.positionOS, i.seamMask), 1.0, saturate(i.color.a));
                    half occlusion = 1.0 - 0.6 * (half)saturate(i.data.z);

                    // Wrapped diffuse keeps the terminator soft and the night side readable.
                    half wrapped = saturate(dot(n, toSun) * 0.6 + 0.4);
                    half lit = lerp(wrapped * wrapped, 1.0, _Unlit);
                    half3 light = _Ambient + (1.0 - _Ambient) * lit * _LongOrbitSunColor.rgb;

                    half fresnel = pow(1.0 - saturate(dot(n, toEye)), _RimPower) * _RimStrength;
                    half3 rim = _RimColor.rgb * fresnel * (0.25 + 0.75 * lit);

                    result = albedo * detail * occlusion * light + rim + emission;
                }

                // Build reveal: everything above the edge is cut away, a glow band sits just below
                // it. Clipped last, after every derivative, so the quad's helper pixels stay valid.
                if (_BuildCut >= -0.5)
                {
                    float below = _BuildCut - i.data.w;
                    clip(below);
                    result += _BuildCutColor.rgb * (half)saturate(1.0 - below / max(_BuildCutWidth, 1e-4));
                }
                return half4(result, 1.0);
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
                float objectY : TEXCOORD0;   // for the build cut
            };

            Varyings vertDepth(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.objectY = input.positionOS.y;
                return o;
            }

            half4 fragDepth(Varyings i) : SV_Target
            {
                if (_BuildCut >= -0.5) clip(_BuildCut - i.objectY);
                return 0;
            }
            ENDHLSL
        }
    }
    Fallback Off
}
