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

// ==========================================
// Voronoi 2D 核心哈希散列函数
// ==========================================
float2 VoronoiHash2D(float2 p)
{
    // 1. 降维散列：将 2D 网格坐标通过点乘转换为一个无理数标量种子
    float n = dot(p, float2(127.1, 311.7));

    // 2. 伪随机生成：利用正弦函数截断和极大数乘法，强行生成高频随机的 float2 向量
    // n + 57.0 是一种经典的数学偏移，用于让 x 和 y 产生无关联的随机性
    float2 v = frac(sin(float2(n, n + 57.0)) * 43758.5453123);

    // 3. 核心点钳制：6.2831853 即 2π
    // 利用 sin() 将结果强制包裹在平滑的波形中，再乘以 0.5 + 0.5 映射到 [0, 1] 的绝对安全范围。
    // 这确保了生成的细胞核心点永远乖乖待在当前的网格内部，绝对不会溢出到相邻网格导致渲染破裂。
    return sin(v * 6.2831853) * 0.5 + 0.5;
}
#endif // CUSTOM_NOISE_LIBRARY_H