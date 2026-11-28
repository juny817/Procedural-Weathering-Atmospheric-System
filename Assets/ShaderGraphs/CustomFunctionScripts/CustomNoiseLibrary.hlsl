#ifndef CUSTOM_NOISE_LIBRARY_INCLUDED
#define CUSTOM_NOISE_LIBRARY_INCLUDED

// ============================================================================
// Hash Utilities
// ============================================================================

// Produces a pseudo-random 2D gradient vector in the range [-1, 1] without sin() artifacts.
float2 Hash2D(float2 p)
{
    float3 p3 = frac(float3(p.xyx) * float3(0.1031, 0.1030, 0.0973));
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.xx + p3.yz) * p3.zy) * 2.0 - 1.0;
}

// Produces a scalar pseudo-random hash in [0, 1] from 2D integer grid coordinates.
float SimpleHash2D(float2 p)
{
    float n = dot(p, float2(127.1, 311.7));
    return frac(sin(n) * 43758.5453123);
}

// Produces a 2D feature point offset in [0, 1] for Voronoi cellular noise (used by Dew Drops).
float2 VoronoiHash2D(float2 p)
{
    float n = dot(p, float2(127.1, 311.7));
    float2 v = frac(sin(float2(n, n + 57.0)) * 43758.5453123);
    return sin(v * 6.2831853) * 0.5 + 0.5;
}

// ============================================================================
// Procedural 2D Noise Basis Functions
// ============================================================================

// Computes 2D Perlin-style gradient noise normalized to [0, 1] using quintic Hermite smoothing.
float GradientNoise2D(float2 uv, float scale)
{
    uv *= scale;
    float2 i = floor(uv);
    float2 f = frac(uv);

    // Quintic C2-continuous interpolation curve to eliminate derivative discontinuities
    float2 u = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);

    float n = lerp(
        lerp(dot(Hash2D(i + float2(0.0, 0.0)), f - float2(0.0, 0.0)),
            dot(Hash2D(i + float2(1.0, 0.0)), f - float2(1.0, 0.0)), u.x),
        lerp(dot(Hash2D(i + float2(0.0, 1.0)), f - float2(0.0, 1.0)),
            dot(Hash2D(i + float2(1.0, 1.0)), f - float2(1.0, 1.0)), u.x),
        u.y);

    return n * 0.5 + 0.5;
}

// Computes single-octave bilinear value noise in [0, 1].
float SimpleNoise2D(float2 uv, float scale)
{
    uv *= scale;
    float2 i = floor(uv);
    float2 f = frac(uv);
    float2 u = f * f * (3.0 - 2.0 * f);

    float n00 = SimpleHash2D(i + float2(0.0, 0.0));
    float n10 = SimpleHash2D(i + float2(1.0, 0.0));
    float n01 = SimpleHash2D(i + float2(0.0, 1.0));
    float n11 = SimpleHash2D(i + float2(1.0, 1.0));

    return lerp(lerp(n00, n10, u.x), lerp(n01, n11, u.x), u.y);
}

// Computes 3-octave Fractal Brownian Motion (fBm) noise in [0, 1] for organic weathering boundaries.
float FbmSimpleNoise2D(float2 uv, float baseScale)
{
    float value = 0.0;
    float amplitude = 0.5;
    float frequency = baseScale;

    [unroll]
        for (int octave = 0; octave < 3; octave++)
        {
            value += SimpleNoise2D(uv, frequency) * amplitude;
            frequency *= 2.03;
            amplitude *= 0.5;
        }

    // Normalize sum of geometric series (0.5 + 0.25 + 0.125 = 0.875) to [0, 1]
    return saturate(value / 0.875);
}

#endif // CUSTOM_NOISE_LIBRARY_INCLUDED