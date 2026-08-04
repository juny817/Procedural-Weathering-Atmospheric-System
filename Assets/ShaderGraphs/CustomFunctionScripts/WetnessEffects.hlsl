#include "Assets/ShaderGraphs/CustomFunctionScripts/CustomNoiseLibrary.hlsl"

// ==========================================
// Define current mesh need to generate dew drop or not
// ==========================================
float DropHash1D(float2 p)
{
    return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453123);
}

void GetDewDrops_float(float2 UV, float DropScale, float DropSize, float DropAmount, out float DropMask, out float3 DropNormalTS)
{
    DropMask = 0.0;
    DropNormalTS = float3(0.0, 0.0, 1.0);

    UV *= DropScale;
    float2 g = floor(UV);
    float2 f = frac(UV);

    float m_dist = 8.0;
    float2 m_diff = float2(0.0, 0.0);

    // Loop 3x3 grid, find nearest and alive dew drop
    for (int y = -1; y <= 1; y++)
    {
        for (int x = -1; x <= 1; x++)
        {
            float2 neighbor = float2(float(x), float(y));
            float2 cellID = g + neighbor;

            float spawnChance = DropHash1D(cellID);

            // DropAmount range should be 0.0 (none) to 1.0 (full)
            if (spawnChance > DropAmount)
            {
                continue;
            }

            // Random displacement point
            float2 pointOffset = VoronoiHash2D(cellID);

            float2 diff = neighbor + pointOffset - f;
            float dist = length(diff);

            if (dist < m_dist)
            {
                m_dist = dist;
                m_diff = diff;
            }
        }
    }

    // Limit dew drop radius not greather than 0.5, eliminate der drop stick together
    float maxRadius = clamp(DropSize, 0.01, 0.5);

    if (m_dist < maxRadius)
    {
        DropMask = 1.0 - smoothstep(maxRadius * 0.8, maxRadius, m_dist);

        float2 normalXY = -m_diff / maxRadius;

        float xyLengthSq = dot(normalXY, normalXY);
        xyLengthSq = min(xyLengthSq, 1.0);

        float normalZ = sqrt(1.0 - xyLengthSq);

        DropNormalTS = normalize(float3(normalXY.x, normalXY.y, normalZ));
    }
}


void GetTriplanarDewDrops_float(float3 PosWS, float3 GeoNormalWS, float DropScale, float DropSize, float DropAmount, out float FinalDropMask, out float3 FinalDropNormalWS)
{
    FinalDropMask = 0.0;
    FinalDropNormalWS = GeoNormalWS;

    float3 blendWeights = abs(GeoNormalWS);
    blendWeights /= (blendWeights.x + blendWeights.y + blendWeights.z);

    float maskX, maskY, maskZ;
    float3 normX_TS, normY_TS, normZ_TS;

    GetDewDrops_float(PosWS.yz, DropScale, DropSize, DropAmount, maskX, normX_TS);
    GetDewDrops_float(PosWS.xz, DropScale, DropSize, DropAmount, maskY, normY_TS);
    GetDewDrops_float(PosWS.xy, DropScale, DropSize, DropAmount, maskZ, normZ_TS);

    FinalDropMask = maskX * blendWeights.x + maskY * blendWeights.y + maskZ * blendWeights.z;

    float3 worldNormX = float3(normX_TS.z * sign(GeoNormalWS.x), normX_TS.y, normX_TS.x * sign(GeoNormalWS.x));
    float3 worldNormY = float3(normY_TS.x * sign(GeoNormalWS.y), normY_TS.z * sign(GeoNormalWS.y), normY_TS.y);
    float3 worldNormZ = float3(normZ_TS.x * sign(GeoNormalWS.z), normZ_TS.y, normZ_TS.z * sign(GeoNormalWS.z));

    FinalDropNormalWS = worldNormX * blendWeights.x + worldNormY * blendWeights.y + worldNormZ * blendWeights.z;
    FinalDropNormalWS = normalize(FinalDropNormalWS);
}

void GetTriplanarDewDrops_half(half3 PosWS, half3 GeoNormalWS, half DropScale, half DropSize, half DropAmount, out half FinalDropMask, out half3 FinalDropNormalWS)
{
    float fFinalDropMask;
    float3 fFinalDropNormalWS;

    GetTriplanarDewDrops_float(
        (float3)PosWS,
        (float3)GeoNormalWS,
        (float)DropScale,
        (float)DropSize,
        (float)DropAmount,
        fFinalDropMask,
        fFinalDropNormalWS
    );

    FinalDropMask = (half)fFinalDropMask;
    FinalDropNormalWS = (half3)fFinalDropNormalWS;
}