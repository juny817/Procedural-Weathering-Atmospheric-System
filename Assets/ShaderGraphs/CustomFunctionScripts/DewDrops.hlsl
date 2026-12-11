#ifndef DEW_DROPS_INCLUDED
#define DEW_DROPS_INCLUDED

#include "Assets/ShaderGraphs/CustomFunctionScripts/CustomNoiseLibrary.hlsl"

// Evaluates a single 2D Voronoi cellular layer of flattened, size-varied dew droplets in tangent space
void EvaluatePlaneDewDrops(
    float2 uv,
    float dropScale,
    float dropSize,
    float dropAmount,
    out float dropMask,
    out float3 dropNormalTS)
{
    dropMask = 0.0;
    dropNormalTS = float3(0.0, 0.0, 1.0);

    float2 scaledUV = uv * dropScale;
    float2 gridID = floor(scaledUV);
    float2 localFrac = frac(scaledUV);

    // Clamp maximum radius to <= 0.5 so droplets never clip across neighboring cell boundaries
    float maxRadius = clamp(dropSize, 0.01, 0.5);

    float minDistSq = 8.0;
    float2 nearestDiff = float2(0.0, 0.0);
    float winningRadius = 0.0;

    // Search 3x3 Voronoi neighborhood and keep only the closest droplet that actually covers this fragment
    [unroll]
        for (int y = -1; y <= 1; y++)
        {
            [unroll]
            for (int x = -1; x <= 1; x++)
            {
                float2 neighbor = float2((float)x, (float)y);
                float2 cellID = gridID + neighbor;

                float spawnChance = SimpleHash2D(cellID);
                if (spawnChance > dropAmount)
                {
                    continue;
                }

                // Introduce per-droplet radius variation to eliminate artificial uniform polka-dot patterns
                float sizeRand = SimpleHash2D(cellID + float2(17.3, 31.7));
                float cellRadius = maxRadius * lerp(0.45, 1.0, sizeRand);

                float2 pointOffset = VoronoiHash2D(cellID);
                float2 diff = neighbor + pointOffset - localFrac;
                float distSq = dot(diff, diff);

                if (distSq < cellRadius * cellRadius && distSq < minDistSq)
                {
                    minDistSq = distSq;
                    nearestDiff = diff;
                    winningRadius = cellRadius;
                }
            }
        }

    if (winningRadius > 0.0)
    {
        float minDist = sqrt(minDistSq);
        dropMask = 1.0 - smoothstep(winningRadius * 0.72, winningRadius, minDist);

        // Flatten contact angle (~29 deg max slope) so opaque PBR shading catches crisp glints without dark clay undersides
        const float contactAngleScale = 0.48;
        float2 normalXY = (-nearestDiff / winningRadius) * dropMask * contactAngleScale;
        float xyLengthSq = min(dot(normalXY, normalXY), 1.0);
        float normalZ = sqrt(max(0.0, 1.0 - xyLengthSq));

        dropNormalTS = normalize(float3(normalXY.x, normalXY.y, normalZ));
    }
}

// ============================================================================
// Triplanar Procedural Dew Drops with Whiteout World-Space Normal Reconstruction
// Projects droplets along PosWS.zy / xz / xy without negative-face normal inversion.
// ============================================================================
void GetTriplanarDewDrops_float(
    float3 PosWS,
    float3 GeoNormalWS,
    float DropScale,
    float DropSize,
    float DropAmount,
    out float FinalDropMask,
    out float3 FinalDropNormalWS)
{
    float3 nWS = normalize(GeoNormalWS + float3(0.0, 1e-5, 0.0));
    FinalDropMask = 0.0;
    FinalDropNormalWS = nWS;

    float clampedAmount = saturate(DropAmount);
    if (clampedAmount <= 1e-4)
    {
        return;
    }

    // Sharp 4th-power triplanar weights eliminate 45-degree double-droplet ghosting
    float3 n2 = nWS * nWS; 
    float3 blendWeights = n2 * n2;
    blendWeights /= (blendWeights.x + blendWeights.y + blendWeights.z + 1e-5);

    float maskX = 0.0, maskY = 0.0, maskZ = 0.0;
    float3 normX_TS = float3(0.0, 0.0, 1.0);
    float3 normY_TS = float3(0.0, 0.0, 1.0);
    float3 normZ_TS = float3(0.0, 0.0, 1.0);

    // Skip Voronoi evaluation on planes with negligible blend contribution
    if (blendWeights.x > 0.01)
    {
        EvaluatePlaneDewDrops(PosWS.zy, DropScale, DropSize, clampedAmount, maskX, normX_TS);
    }
    if (blendWeights.y > 0.01)
    {
        EvaluatePlaneDewDrops(PosWS.xz, DropScale, DropSize, clampedAmount, maskY, normY_TS);
    }
    if (blendWeights.z > 0.01)
    {
        EvaluatePlaneDewDrops(PosWS.xy, DropScale, DropSize, clampedAmount, maskZ, normZ_TS);
    }

    FinalDropMask = saturate(maskX * blendWeights.x + maskY * blendWeights.y + maskZ * blendWeights.z);

    // Whiteout triplanar normal blending preserves true GeoNormalWS on slopes and keeps convex domes upright on negative faces
    // X-plane (PosWS.zy): u = Z, v = Y | Y-plane (PosWS.xz): u = X, v = Z | Z-plane (PosWS.xy): u = X, v = Y
    float3 worldNormX = float3(normX_TS.z * nWS.x, normX_TS.y + nWS.y, normX_TS.x + nWS.z);
    float3 worldNormY = float3(normY_TS.x + nWS.x, normY_TS.z * nWS.y, normY_TS.y + nWS.z);
    float3 worldNormZ = float3(normZ_TS.x + nWS.x, normZ_TS.y + nWS.y, normZ_TS.z * nWS.z);

    FinalDropNormalWS = normalize(
        worldNormX * blendWeights.x +
        worldNormY * blendWeights.y +
        worldNormZ * blendWeights.z);
}

// Half-precision wrapper strictly delegates to FP32 to avoid world-space cellular quantization
void GetTriplanarDewDrops_half(
    half3 PosWS,
    half3 GeoNormalWS,
    half DropScale,
    half DropSize,
    half DropAmount,
    out half FinalDropMask,
    out half3 FinalDropNormalWS)
{
    float fMask;
    float3 fNormalWS;
    GetTriplanarDewDrops_float(
        (float3)PosWS,
        (float3)GeoNormalWS,
        (float)DropScale,
        (float)DropSize,
        (float)DropAmount,
        fMask,
        fNormalWS);
    FinalDropMask = (half)fMask;
    FinalDropNormalWS = (half3)fNormalWS;
}

#endif // DEW_DROPS_INCLUDED