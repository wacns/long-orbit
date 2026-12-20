// LongOrbitSpaceNoise.hlsl: hashes and noises shared by the space shaders (Sky, SkyBake, Star,
// StarSprite, Corona). Plain HLSL with no URP dependency and no globals, so any pass can include
// it: "LongOrbitSpaceNoise.hlsl" from Shaders, "../LongOrbitSpaceNoise.hlsl" from Shaders/Resources.
// Every input that is a position or a noise domain stays float (half would show the lattice).
#ifndef LONGORBIT_SPACENOISE_INCLUDED
#define LONGORBIT_SPACENOISE_INCLUDED

// Hashes without sine (Dave Hoskins), 0..1 per component. Fine for inputs up to a few thousand.
float3 LOSHash33(float3 p)
{
    p = frac(p * float3(0.1031, 0.1030, 0.0973));
    p += dot(p, p.yxz + 33.33);
    return frac((p.xxy + p.yxx) * p.zyx);
}

float4 LOSHash43(float3 p)
{
    float4 p4 = frac(p.xyzx * float4(0.1031, 0.1030, 0.0973, 0.1099));
    p4 += dot(p4, p4.wzxy + 33.33);
    return frac((p4.xxyz + p4.yzzw) * p4.zywx);
}

// Interleaved gradient noise (Jimenez), 0..1, for dithering by pixel position.
float LOSIgn(float2 pixel)
{
    return frac(52.9829189 * frac(dot(pixel, float2(0.06711056, 0.00583715))));
}

// 3D gradient (Perlin-style) noise with quintic fade, roughly -0.9..0.9 around 0.
float LOSGrad(float3 x)
{
    float3 i = floor(x);
    float3 f = x - i;
    float3 u = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
    float n000 = dot(LOSHash33(i) * 2.0 - 1.0, f);
    float n100 = dot(LOSHash33(i + float3(1, 0, 0)) * 2.0 - 1.0, f - float3(1, 0, 0));
    float n010 = dot(LOSHash33(i + float3(0, 1, 0)) * 2.0 - 1.0, f - float3(0, 1, 0));
    float n110 = dot(LOSHash33(i + float3(1, 1, 0)) * 2.0 - 1.0, f - float3(1, 1, 0));
    float n001 = dot(LOSHash33(i + float3(0, 0, 1)) * 2.0 - 1.0, f - float3(0, 0, 1));
    float n101 = dot(LOSHash33(i + float3(1, 0, 1)) * 2.0 - 1.0, f - float3(1, 0, 1));
    float n011 = dot(LOSHash33(i + float3(0, 1, 1)) * 2.0 - 1.0, f - float3(0, 1, 1));
    float n111 = dot(LOSHash33(i + float3(1, 1, 1)) * 2.0 - 1.0, f - float3(1, 1, 1));
    float x00 = lerp(n000, n100, u.x);
    float x10 = lerp(n010, n110, u.x);
    float x01 = lerp(n001, n101, u.x);
    float x11 = lerp(n011, n111, u.x);
    return lerp(lerp(x00, x10, u.y), lerp(x01, x11, u.y), u.z);
}

// Fractal sum of LOSGrad, up to 8 octaves (the loop stops at 'octaves'), each octave rotated so
// the lattice never lines up. Normalised by the summed weights: about -0.5..0.5, mean 0.
float LOSFbm(float3 p, float octaves)
{
    const float3x3 rot = float3x3(0.00, 0.80, 0.60, -0.80, 0.36, -0.48, -0.60, -0.48, 0.64);
    float sum = 0.0;
    float amp = 0.5;
    float norm = 0.0;
    [loop] for (int k = 0; k < 8; k++)
    {
        if ((float)k >= octaves) break;
        sum += amp * LOSGrad(p);
        norm += amp;
        p = mul(rot, p) * 1.93 + float3(17.1, 5.3, 11.7);
        amp *= 0.5;
    }
    return sum / max(norm, 1e-4);
}

// Cellular (Worley) distances F1 and F2 over the full 3x3x3 neighbourhood: exact, 27 hashes.
// Used once per texel by the sky bake only.
float2 LOSWorley27(float3 x)
{
    float3 i = floor(x);
    float3 f = x - i;
    float f1 = 8.0;
    float f2 = 8.0;
    [unroll] for (int z = -1; z <= 1; z++)
    [unroll] for (int y = -1; y <= 1; y++)
    [unroll] for (int k = -1; k <= 1; k++)
    {
        float3 g = float3(k, y, z);
        float3 d = g + LOSHash33(i + g) - f;
        float dd = dot(d, d);
        f2 = min(f2, max(f1, dd));
        f1 = min(f1, dd);
    }
    return sqrt(float2(f1, f2));
}

// Cellular distances F1 and F2 over the 2x2x2 cells whose centres are nearest (8 hashes). The
// feature points wander around their cell centres (+-0.35) with 'time', which makes the cells
// boil. The small search can miss a far point now and then; at granulation scale it never shows.
float2 LOSWorley8(float3 x, float time)
{
    float3 b = floor(x - 0.5);
    float f1 = 8.0;
    float f2 = 8.0;
    [unroll] for (int z = 0; z <= 1; z++)
    [unroll] for (int y = 0; y <= 1; y++)
    [unroll] for (int k = 0; k <= 1; k++)
    {
        float3 c = b + float3(k, y, z);
        float3 h = LOSHash33(c);
        float3 pt = c + 0.5 + 0.35 * sin(h * 6.2831853 + time * (0.6 + 0.8 * h.zxy));
        float3 d = pt - x;
        float dd = dot(d, d);
        f2 = min(f2, max(f1, dd));
        f1 = min(f1, dd);
    }
    return sqrt(float2(f1, f2));
}

#endif // LONGORBIT_SPACENOISE_INCLUDED
