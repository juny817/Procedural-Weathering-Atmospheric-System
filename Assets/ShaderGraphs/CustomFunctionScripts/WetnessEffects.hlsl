#include "Assets/ShaderGraphs/CustomFunctionScripts/CustomNoiseLibrary.hlsl"

// ==========================================
// 1D 概率哈希 (用于决定当前网格是否生成水滴)
// ==========================================
float DropHash1D(float2 p)
{
    // 利用大数点乘生成 0.0 到 1.0 之间的伪随机浮点数
    return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453123);
}

// ==========================================
// 重构后的露珠生成器 (支持随机数量剔除)
// ==========================================
void GetDewDrops_float(float2 UV, float DropScale, float DropSize, float DropAmount, out float DropMask, out float3 DropNormalTS)
{
    // 铁律：赋初值
    DropMask = 0.0;
    DropNormalTS = float3(0.0, 0.0, 1.0);

    UV *= DropScale;
    float2 g = floor(UV);
    float2 f = frac(UV);

    float m_dist = 8.0;
    float2 m_diff = float2(0.0, 0.0);

    // 1. 遍历 3x3 相邻网格，寻找最近且存活的水滴核心
    for (int y = -1; y <= 1; y++)
    {
        for (int x = -1; x <= 1; x++)
        {
            float2 neighbor = float2(float(x), float(y));
            float2 cellID = g + neighbor;

            // 核心剔除逻辑：计算当前网格的生存概率
            float spawnChance = DropHash1D(cellID);

            // 如果生成的随机概率大于用户设定的数量阈值，当前网格强行报废，不生成水滴
            // DropAmount 范围应为 0.0 (全无) 到 1.0 (全满)
            if (spawnChance > DropAmount)
            {
                continue;
            }

            // 获取该网格内的随机偏移点
            float2 pointOffset = VoronoiHash2D(cellID);

            // 计算当前像素到该水滴核心的向量和距离
            float2 diff = neighbor + pointOffset - f;
            float dist = length(diff);

            if (dist < m_dist)
            {
                m_dist = dist;
                m_diff = diff;
            }
        }
    }

    // 2. 形状与边界计算
    // 限制水滴最大半径不超过 0.5，绝对禁止相邻网格的水滴互相粘连
    float maxRadius = clamp(DropSize, 0.01, 0.5);

    // 只有在有效半径内才计算掩码和法线
    if (m_dist < maxRadius)
    {
        // 遮罩：产生水滴边缘的抗锯齿平滑过渡
        DropMask = 1.0 - smoothstep(maxRadius * 0.8, maxRadius, m_dist);

        // 3. 计算水滴半球形法线
        float2 normalXY = -m_diff / maxRadius;

        float xyLengthSq = dot(normalXY, normalXY);
        xyLengthSq = min(xyLengthSq, 1.0);

        float normalZ = sqrt(1.0 - xyLengthSq);

        DropNormalTS = normalize(float3(normalXY.x, normalXY.y, normalZ));
    }
}

// ==========================================
// 重构版：露珠的三轴投影封装 (Triplanar Dew Drops)
// 纯净输出世界空间水滴法线，彻底杜绝底图法线污染
// ==========================================
void GetTriplanarDewDrops_float(float3 PosWS, float3 GeoNormalWS, float DropScale, float DropSize, float DropAmount, out float FinalDropMask, out float3 FinalDropNormalWS)
{
    FinalDropMask = 0.0;
    FinalDropNormalWS = GeoNormalWS;

    // 1. 计算三个方向的投影权重 (严格依赖平滑的几何法线)
    float3 blendWeights = abs(GeoNormalWS);
    blendWeights /= (blendWeights.x + blendWeights.y + blendWeights.z);

    // 2. 声明临时变量
    float maskX, maskY, maskZ;
    float3 normX_TS, normY_TS, normZ_TS;

    // 3. 三轴采样 (传入新增的 Size 和 Amount)
    GetDewDrops_float(PosWS.yz, DropScale, DropSize, DropAmount, maskX, normX_TS);
    GetDewDrops_float(PosWS.xz, DropScale, DropSize, DropAmount, maskY, normY_TS);
    GetDewDrops_float(PosWS.xy, DropScale, DropSize, DropAmount, maskZ, normZ_TS);

    // 4. 混合遮罩
    FinalDropMask = maskX * blendWeights.x + maskY * blendWeights.y + maskZ * blendWeights.z;

    // 5. 数学修正：完美的切线到世界空间 (Tangent-to-World) 映射矩阵
    // 不再引入粗糙的 BaseNormal，而是直接推算水滴在绝对空间中的凸起方向
    float3 worldNormX = float3(normX_TS.z * sign(GeoNormalWS.x), normX_TS.y, normX_TS.x * sign(GeoNormalWS.x));
    float3 worldNormY = float3(normY_TS.x * sign(GeoNormalWS.y), normY_TS.z * sign(GeoNormalWS.y), normY_TS.y);
    float3 worldNormZ = float3(normZ_TS.x * sign(GeoNormalWS.z), normZ_TS.y, normZ_TS.z * sign(GeoNormalWS.z));

    // 6. 按照权重混合水滴自身的纯净世界法线
    FinalDropNormalWS = worldNormX * blendWeights.x + worldNormY * blendWeights.y + worldNormZ * blendWeights.z;
    FinalDropNormalWS = normalize(FinalDropNormalWS);
}

// ==========================================
// 露珠的三轴投影封装 - 强制升维 Half 版本
// 警告：严禁在此处重写底层的 half 数学矩阵！
// ==========================================
void GetTriplanarDewDrops_half(half3 PosWS, half3 GeoNormalWS, half DropScale, half DropSize, half DropAmount, out half FinalDropMask, out half3 FinalDropNormalWS)
{
    // 1. 声明高精度 float 变量用于接收核心运算结果
    float fFinalDropMask;
    float3 fFinalDropNormalWS;

    // 2. 将所有输入的 half 参数强转为 float，调用高精度核心逻辑
    GetTriplanarDewDrops_float(
        (float3)PosWS,
        (float3)GeoNormalWS,
        (float)DropScale,
        (float)DropSize,
        (float)DropAmount,
        fFinalDropMask,
        fFinalDropNormalWS
    );

    // 3. 将计算完毕的高精度结果降维回 half，输出给渲染管线
    FinalDropMask = (half)fFinalDropMask;
    FinalDropNormalWS = (half3)fFinalDropNormalWS;
}