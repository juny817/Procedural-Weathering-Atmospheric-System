#ifndef CUSTOM_NOISE_LIBRARY_H
#define CUSTOM_NOISE_LIBRARY_H
float2 Hash2D(float2 p)
{
    float3 p3 = frac(float3(p.xyx) * float3(.1031, .1030, .0973));
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.xx + p3.yz) * p3.zy) * 2.0 - 1.0;
}

float GradientNoise2D(float2 uv, float scale)
{
    uv *= scale;
    float2 i = floor(uv);
    float2 f = frac(uv);

    // Quintic Hermite interpolation to eliminate hard edges
    float2 u = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);

    float n = lerp(
        lerp(dot(Hash2D(i + float2(0.0, 0.0)), f - float2(0.0, 0.0)),
            dot(Hash2D(i + float2(1.0, 0.0)), f - float2(1.0, 0.0)), u.x),
        lerp(dot(Hash2D(i + float2(0.0, 1.0)), f - float2(0.0, 1.0)),
            dot(Hash2D(i + float2(1.0, 1.0)), f - float2(1.0, 1.0)), u.x), u.y);

    // Convert noise output from [-1, 1] to [0, 1]
    return n * 0.5 + 0.5;
}

float SimpleHash2D(float2 p)
{
    float n = dot(p, float2(127.1, 311.7));
    return frac(sin(n) * 43758.5453123);
}

float SimpleNoise2D(float2 uv, float scale) {
    uv *= scale;
    float2 i = floor(uv);
    float2 f = frac(uv);

    float2 u = f * f * (3.0 - 2.0 * f);

    float n00 = SimpleHash2D(i + float2(0.0, 0.0));
    float n10 = SimpleHash2D(i + float2(1.0, 0.0));
    float n01 = SimpleHash2D(i + float2(0.0, 1.0));
    float n11 = SimpleHash2D(i + float2(1.0, 1.0));

    float nx0 = lerp(n00, n10, u.x);
    float nx1 = lerp(n01, n11, u.x);

    return lerp(nx0, nx1, u.y);
}

float UnitySimpleNoiseHash(float2 uv)
{
    float temp = dot(uv, float2(12.9898, 78.233));
    return frac(sin(temp) * 43758.5453123);
}

float UnitySimpleNoise(float2 uv, float scale)
{
    float2 s = uv * scale;
    float2 c = floor(s);
    return UnitySimpleNoiseHash(c);
}
#endif // CUSTOM_NOISE_LIBRARY_H