// Shared code of LongOrbit/Toon (Shaders/LongOrbitToon.shader) and LongOrbit/ToonCut
// (Shaders/Resources/LongOrbitToonCut.shader). Include after URP's Core.hlsl.
//
// LongOrbit/ToonCut defines LONGORBIT_TOON_CUT before including this file. Only that shader
// has the construction reveal (_BuildCut): it clips, and it draws both faces, so a half-built
// shell shows a dark inside instead of the ground through it. Toon itself never clips, so
// tile-based GPUs keep early depth rejection for every other hull draw. No keywords.
//
// Light comes from the star at _LongOrbitSunPos (set from script), so every world gets a correct
// day and night side without any scene lights. Vertex colour carries the palette; its alpha is an
// emission mask (lava cracks, lit windows, engine blocks).
//
// Hull path: materials with _HullDetail = 1 switch to a small PBR-style hull model when the detail
// layers are loaded (_LO_ArtReady) and the graphics quality is High (_LO_Quality). It is a uniform
// branch, not a keyword. Otherwise the original seam-grid look runs, plus baked occlusion and
// nav-light blinking, which work on both paths.
//
// Vertex data: UV0 = (material slot, part hash 0..1, baked occlusion 0..1, motion code).
// Slots: 0 painted hull, 1 bare metal, 2 dark composite, 3 window band, 4 solar, 5 grille,
// 6 steady light or nozzle, 7 nav blink, 8 white strobe.
//
// Motion (v0.31.0, Audit 9: the scene shows work going on): UV0.w = 1 turns the vertex about the
// object's Y axis (an Extractor's top drive and what rides on it), 2 breathes it along its normal
// (a vent grille). Both run in the vertex stage of every pass (Forward and DepthOnly move a vertex
// alike) from _Time.y times _LO_MotionScale (0 with Reduced motion) times _LO_Quality (0 at Low),
// so Low quality and Reduced motion hold every part at rest. A uniform branch, no keyword, no
// per-object property: the material and the SRP Batcher are untouched. Code 0 (every other
// vertex, and every mesh made before v0.31.0) leaves the vertex exactly where it was.

#ifndef LONGORBIT_TOON_INCLUDED
#define LONGORBIT_TOON_INCLUDED

// Same block in both shaders and every pass (SRP Batcher). Every entry is also in Properties.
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
// Sky colour of the hull's hemisphere light, set by WorldView.Hardware from the space track's
// _LO_SkyTint at a usable level (the raw tint is the average of a mostly black cube). Its alpha
// is 1 once set; until then the built-in sky colour is used.
half4 _LO_HullSky;

TEXTURE2D_ARRAY(_LO_HullArr);
SAMPLER(sampler_trilinear_repeat);   // trilinear: mips blended, so the detail never bands
TEXTURECUBE(_LO_SkyCube);
SAMPLER(sampler_trilinear_clamp);

// The hull path is on for this draw (a uniform value).
bool LongOrbitHullOn()
{
    return _HullDetail * _LO_ArtReady * _LO_Quality > 0.5;
}

// Turn rate of a top drive (radians per second) and the breathing of a vent: amplitude in object
// units, rate in radians per second (v0.31.0).
#define LONGORBIT_SPIN_RATE 0.9
#define LONGORBIT_VENT_DEPTH 0.015
#define LONGORBIT_VENT_RATE 2.6

// Animates a vertex by its motion code (UV0.w; see the header). At rest (code 0, Low quality or
// Reduced motion) the position and normal are returned unchanged.
void LongOrbitAnimate(inout float3 positionOS, inout float3 normalOS, float code, float hash)
{
    float motion = _LO_MotionScale * _LO_Quality;
    [branch] if (code < 0.5 || motion <= 0.0) return;
    float t = _Time.y * motion;
    if (code < 1.5)
    {
        float s, c;
        sincos(t * LONGORBIT_SPIN_RATE, s, c);
        positionOS.xz = float2(c * positionOS.x - s * positionOS.z, s * positionOS.x + c * positionOS.z);
        normalOS.xz = float2(c * normalOS.x - s * normalOS.z, s * normalOS.x + c * normalOS.z);
    }
    else
    {
        positionOS += normalOS * (LONGORBIT_VENT_DEPTH * motion * (0.5 + 0.5 * sin(t * LONGORBIT_VENT_RATE + hash * 6.2831853)));
    }
}

// ------------------------------------------------------------------ Forward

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
    float3 toSun : TEXCOORD0;       // unit vector to the star, per vertex (not renormalised: the star is far)
    half3 normalWS : TEXCOORD1;
    float3 positionOS : TEXCOORD2;  // object space, nudged just inside the face
    half3 seamMask : TEXCOORD3;     // which object axes may draw seams on this face
    half3 normalOS : TEXCOORD4;     // object-space normal, picks the projection axis
    float4 data : TEXCOORD5;        // slot, part hash, occlusion, object-space y (not nudged)
    float3 toEye : TEXCOORD6;       // unit vector to the camera, per vertex
    half4 up : TEXCOORD7;           // hemisphere up (xyz) and the horizon factor of the sun (w)
    half4 color : COLOR;            // albedo (the paint on slot 0 when the hull path is on) and emission mask
    UNITY_VERTEX_OUTPUT_STEREO
};

Varyings vert(Attributes input)
{
    Varyings o;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    float3 positionOS = input.positionOS.xyz;
    float3 normalOS = input.normalOS;
    LongOrbitAnimate(positionOS, normalOS, input.uv0.w, input.uv0.y);   // v0.31.0: top drives and vents
    float3 positionWS = TransformObjectToWorld(positionOS);
    o.positionCS = TransformWorldToHClip(positionWS);
    o.normalWS = TransformObjectToWorldNormal(normalOS);
    // Nudged inward so a face lying exactly on a grid plane never straddles two cells.
    o.positionOS = positionOS - normalOS * 0.002;
    // Seams run along the axes a face extends in; the axis closest to its normal is
    // masked out, so a face sitting on a grid plane does not go dark all over.
    o.seamMask = saturate((0.9 - abs((half3)normalOS)) * 5.0);
    o.normalOS = (half3)normalOS;
    o.data = float4(input.uv0.xyz, positionOS.y);

    // Per-vertex terms that are near linear across a triangle (moved here from the pixel).
    float3 toSun = normalize(_LongOrbitSunPos.xyz - positionWS);
    o.toSun = toSun;
    o.toEye = normalize(_WorldSpaceCameraPos.xyz - positionWS);
    // Hemisphere up: away from the world below (_GroundPos.w > 0.5), else world up. On a surface
    // part (_GroundPos.w > 1.5) the sun fades out as it sets below the local horizon, so walls
    // that face it are not lit at night; ships and platforms (w = 1) keep the full sun.
    float3 up = _GroundPos.w > 0.5 ? normalize(positionWS - _GroundPos.xyz) : float3(0.0, 1.0, 0.0);
    float horizon = _GroundPos.w > 1.5 ? saturate(dot(up, toSun) * 6.0 + 0.6) : 1.0;
    o.up = half4((half3)up, (half)horizon);

    // Paint: slot 0 takes the colony's or ship's paint A, or paint B from a part hash of 0.75 up.
    half3 albedo = input.color.rgb;
    if (LongOrbitHullOn() && input.uv0.x < 0.5) albedo = input.uv0.y >= 0.75 ? _PaintB.rgb : _PaintA.rgb;
    o.color = half4(albedo * _BaseColor.rgb, input.color.a);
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
// before any per-slot branch. _Desaturate and _Unlit are not used here: no hull material
// sets them. Slots 0-5 carry no vertex emission (alpha 0 by contract); only windows glow.
//
// Cost (limit: 6 fetches, about 120 ALU). Counted on the fxc ps_5_0 listing of LongOrbit/Toon's
// fragment with this path forced on and the slot fixed, sky-cube branch included; ALU here =
// every instruction except moves, flow control (if/else/endif/ret) and fetches. fxc
// instructions stand in for mobile ALU:
// - Fetches: 1 from _LO_HullArr, plus 1 sky-cube fetch only when _LO_SkyCubeReady. 2 at most.
// - Painted, metal or composite pixel (slots 0-2): 119, 118 and 119 ALU (138, 136 and 138
//   instruction slots; 177 before the per-vertex terms, the paint in the vertex colour and the
//   cut moved out). Float and min16float listings are the same length.
// - Solar 116, grille 107 (no hull fetch), nav lights 9 (no fetch).
// - Window band 157 (175 slots), only on its own triangles (coherent branch).
// - The seam-grid fallback is 91 ALU (93 slots; 82 slots at v0.26.0, 107 with the cut in it).
// - LongOrbit/ToonCut adds the cut and the inside faces of a building going up: about 10.
half3 LongOrbitHull(Varyings i, float slot, float3 dpx, float3 dpy)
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

    half4 texel = (half4)SAMPLE_TEXTURE2D_ARRAY_GRAD(_LO_HullArr, sampler_trilinear_repeat, uv, layer, dx, dy);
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

    // ---- material per slot (the vertex colour already holds the paint on slot 0)
    half3 vrgb = i.color.rgb;
    half3 albedo = vrgb * tone;
    half metal = metalSlot ? (half)1.0 : (solar ? (half)0.6 : (half)0.0);
    // Perceptual roughness from the texture (A) or fixed per slot.
    half rough = solar ? (half)0.15 : texel.a;
    half3 emission = (half3)0;

    [branch] if (window)
    {
        float2 faceFw = abs(float2(dot(dpx, axU), dot(dpx, axV))) + abs(float2(dot(dpy, axU), dot(dpy, axV)));
        // Dark hull with a grid of small lit panes: about a third lit, mostly warm, HDR 1.15-1.6
        // (x _WindowBoost at night), so a pane sits just over the bloom threshold (1.05) and a
        // band reads as scattered windows, not a bar. The grid starts at the object origin;
        // window bands are sized and placed to whole rows of 1.4 x _WindowCell (MeshFactory).
        float2 cellSize = max(float2(_WindowCell, _WindowCell * 1.4), 1e-4);   // about 1:1.4 cells
        float2 g = face / cellSize;
        float2 fwG = max(faceFw / cellSize, 1e-4);
        const float2 paneHalf = float2(0.22, 0.26);
        const float litShare = 0.35;
        const float levelLow = 1.15, levelHigh = 1.6;
        float2 pane2 = saturate((paneHalf - abs(frac(g) - 0.5)) / fwG + 0.5);   // anti-aliased pane edges
        float h1 = LongOrbitHash13(float3(floor(g), dot(w, float3(0.0, 17.0, 34.0)) + hash * 113.0));
        float h2 = frac(h1 * 37.17);
        half3 cyan = half3(0.45, 0.85, 1.0);
        half3 paneColour = h2 < 0.1 ? cyan : vrgb;
        half level = (half)(step(h1, litShare) * lerp(levelLow, levelHigh, frac(h2 * 7.1)));
        // A few panes breathe slowly; none at all with reduced motion.
        half flicker = 1.0 - (half)(_LO_MotionScale * step(0.85, h2) * (0.125 + 0.125 * sin(_Time.y * (0.6 + h1 * 1.4) + h2 * 6.283)));
        half3 cellLight = paneColour * ((half)(pane2.x * pane2.y) * level * flicker);
        // Cells under about 1.5 px fade to the grid's average (lit share x pane area x mean
        // level) so the band never shimmers.
        half3 avgLight = lerp(vrgb, cyan, (half)0.1) * (half)(litShare * 4.0 * paneHalf.x * paneHalf.y * 0.5 * (levelLow + levelHigh));
        half gridFade = (half)saturate((0.7 - max(fwG.x, fwG.y)) * 4.0);
        albedo = half3(0.05, 0.055, 0.065) * tone;
        rough = 0.55;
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
        rough = 0.75;
    }

    // ---- lighting: wrap Lambert (0.3), GGX + Schlick, hemisphere ambient, sky reflection
    float3 L = i.toSun;
    float3 V = i.toEye;
    float3 H = normalize(L + V);
    float NoL = dot(n, L);
    float NoV = saturate(dot(n, V));
    float NoH = saturate(dot(n, H));
    float LoH = saturate(dot(L, H));

    half sunLit = (half)saturate((NoL + 0.3) / 1.3);

    // GGX on alpha = perceptual roughness squared (as URP), floored so tiny bevels do not
    // sparkle; the visibility term is URP's (4 alpha + 2) normalisation alone.
    float r = max((float)(rough * rough), 0.06);
    float r2 = r * r;
    float d = NoH * NoH * (r2 - 1.0) + 1.00001;
    float ggx = min(r2 / (d * d * (4.0 * r + 2.0)), 64.0);
    half3 f0 = lerp(half3(0.04, 0.04, 0.04), albedo, metal);
    half fl = (half)(1.0 - LoH);
    half fl2 = fl * fl;
    half3 fresnel = f0 + (1.0 - f0) * (fl2 * fl2 * fl);
    half3 diffuse = albedo * (1.0 - metal);
    // i.up.w: the sun below a surface part's horizon.
    half3 direct = (diffuse * sunLit + fresnel * (half)(ggx * saturate(NoL))) * (_LongOrbitSunColor.rgb * i.up.w);

    // Hemisphere ambient: sky from above, the body below from underneath.
    half3 sky = _LO_HullSky.a > 0.5 ? _LO_HullSky.rgb : half3(0.30, 0.36, 0.48);
    half3 ground = _GroundColor.a > 0.5 ? _GroundColor.rgb : half3(0.06, 0.06, 0.06);
    half strength = 0.15 + _Ambient;
    half3 hemi = lerp(ground, sky, (half)(dot(n, (float3)i.up.xyz) * 0.5 + 0.5)) * strength;

    // Reflection: the sky cube (stored as HDR x 0.5) at a roughness mip when the space track
    // has baked it; otherwise the hemisphere colour stands in (no fetch).
    half3 reflection = hemi;
    [branch] if (_LO_SkyCubeReady >= 0.5)
        reflection = (half3)SAMPLE_TEXTURECUBE_LOD(_LO_SkyCube, sampler_trilinear_clamp, reflect(-V, n), rough * 6.0).rgb * 2.0;
    half fv = (half)(1.0 - NoV);
    half fv2 = fv * fv;
    half3 envF = f0 + (max((half3)(1.0 - rough), f0) - f0) * (fv2 * fv2 * fv);

    half3 colour = (direct + diffuse * hemi + envF * reflection) * (1.0 - occ);
    half rim = (half)pow(fv, _RimPower) * 0.2;
    colour += _RimColor.rgb * rim * (0.25 + 0.75 * sunLit);
    return colour + emission;
}

#ifdef LONGORBIT_TOON_CUT
// Build reveal: everything above the edge is cut away, a glow band sits just below it.
// Clipped last, after every derivative, so the quad's helper pixels stay valid. The inside
// faces of the shell are drawn flat and dark under the band.
half4 frag(Varyings i, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
#else
half4 frag(Varyings i) : SV_Target
#endif
{
    float slot = floor(i.data.x + 0.5);

    half3 result;
    [branch] if (LongOrbitHullOn())
    {
        float3 dpx = ddx(i.positionOS);
        float3 dpy = ddy(i.positionOS);
        // Lights and nozzles (slots 6-8) are emissive only, HDR: vertex colour x mask x
        // _Emission (2-2.8 on the hull materials), so a light is about 1.5-2.5, a small point
        // that blooms a little, as on the fallback path. The slot is constant per triangle (so
        // per 2x2 quad), so this branch is coherent.
        [branch] if (slot > 5.5)
            result = i.color.rgb * (i.color.a * _Emission * LongOrbitBlink(slot, i.data.y));
        else
            result = LongOrbitHull(i, slot, dpx, dpy);
    }
    else
    {
        half3 albedo = i.color.rgb;
        half grey = dot(albedo, half3(0.299, 0.587, 0.114));
        albedo = lerp(albedo, half3(grey, grey, grey), _Desaturate);
        half3 emission = albedo * i.color.a * _Emission * LongOrbitBlink(slot, i.data.y);

        half3 n = normalize(i.normalWS);
        half3 toSun = (half3)normalize(i.toSun);
        half3 toEye = (half3)normalize(i.toEye);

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

#ifdef LONGORBIT_TOON_CUT
    if (_BuildCut >= -0.5)
    {
        float below = _BuildCut - i.data.w;
        clip(below);
        if (!IS_FRONT_VFACE(face, true, false)) result = half3(0.025, 0.027, 0.032);
        result += _BuildCutColor.rgb * (half)saturate(1.0 - below / max(_BuildCutWidth, 1e-4));
    }
#endif
    return half4(result, 1.0);
}

// ------------------------------------------------------------------ DepthOnly

struct AttributesDepth
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;     // v0.31.0: the same motion as the Forward pass
    float4 uv0 : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct VaryingsDepth
{
    float4 positionCS : SV_POSITION;
#ifdef LONGORBIT_TOON_CUT
    float objectY : TEXCOORD0;   // for the build cut
#endif
};

VaryingsDepth vertDepth(AttributesDepth input)
{
    VaryingsDepth o;
    UNITY_SETUP_INSTANCE_ID(input);
    float3 positionOS = input.positionOS.xyz;
    float3 normalOS = input.normalOS;
    LongOrbitAnimate(positionOS, normalOS, input.uv0.w, input.uv0.y);
    o.positionCS = TransformObjectToHClip(positionOS);
#ifdef LONGORBIT_TOON_CUT
    o.objectY = positionOS.y;
#endif
    return o;
}

half4 fragDepth(VaryingsDepth i) : SV_Target
{
#ifdef LONGORBIT_TOON_CUT
    if (_BuildCut >= -0.5) clip(_BuildCut - i.objectY);
#endif
    return 0;
}

#endif // LONGORBIT_TOON_INCLUDED
