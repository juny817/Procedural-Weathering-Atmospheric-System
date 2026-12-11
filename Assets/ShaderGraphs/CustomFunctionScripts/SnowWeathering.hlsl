#ifndef SNOW_WEATHERING_INCLUDED
#define SNOW_WEATHERING_INCLUDED

#include "Assets/ShaderGraphs/CustomFunctionScripts/CustomNoiseLibrary.hlsl"

// Samples 2D Perlin gradient noise across orthogonal world planes to prevent vertical streaking on steep walls
float SampleTriplanarSnowNoise(float3 posWS, float3 nWS, float noiseScale)
{
    float3 n2 = nWS * nWS;
    float3 blendWeights = n2 * n2;
    blendWeights /= (blendWeights.x + blendWeights.y + blendWeights.z + 1e-5);

    // Axis orientation matches ErosionDisplacement.hlsl and RustWeathering.hlsl
    float nX = GradientNoise2D(posWS.zy, noiseScale);
    float nY = GradientNoise2D(posWS.xz, noiseScale);
    float nZ = GradientNoise2D(posWS.xy, noiseScale);

    return nX * blendWeights.x + nY * blendWeights.y + nZ * blendWeights.z;
}

// ============================================================================
// Unified Procedural Triplanar Snow Coverage Mask
// Evaluates wind-biased directional snow accumulation with triplanar edge breakup.
// Purely arithmetic (no mipmapped texture fetches), safe for both Vertex and Fragment stages.
// ============================================================================
void GetSnowCoverArea_float(
    float SnowCoverage,
    float3 PosWS,
    float3 NormalWS,
    float3 WindDirection,
    float SnowNoiseScale,
    float SnowNoiseIntensity,
    float SnowEdgeSoftness,
    out float SnowCoverArea)
{
    // Guard against degenerate zero-length vectors by biasing slightly along World Up
    float3 nWS = normalize(NormalWS + float3(0.0, 1e-5, 0.0));
    float3 snowDir = normalize(WindDirection + float3(0.0, 1e-5, 0.0));

    // Directional alignment against combined gravity + wind vector
    float snowDot = dot(nWS, snowDir);

    // Zero-centered triplanar edge perturbation in [-0.5 * Intensity, +0.5 * Intensity]
    float triplanarNoise = SampleTriplanarSnowNoise(PosWS, nWS, SnowNoiseScale) - 0.5;
    float snowRandomness = triplanarNoise * SnowNoiseIntensity;
    float perturbedAlignment = snowDot + snowRandomness;

    // Map global coverage [0, 1] to directional threshold [1.5, -0.5]
    float clampedCoverage = saturate(SnowCoverage);
    float threshold = lerp(1.5, -0.5, clampedCoverage);
    float safeSoftness = max(SnowEdgeSoftness, 1e-4);

    float rawMask = smoothstep(threshold, threshold + safeSoftness, perturbedAlignment);

    // Enforce strict zero output when SnowCoverage is 0 regardless of SnowNoiseIntensity
    SnowCoverArea = rawMask * smoothstep(0.0, 0.01, clampedCoverage);
}

// Half-precision wrapper strictly delegates to FP32 to prevent world-space precision artifacts
void GetSnowCoverArea_half(
    half SnowCoverage,
    half3 PosWS,
    half3 NormalWS,
    half3 WindDirection,
    half SnowNoiseScale,
    half SnowNoiseIntensity,
    half SnowEdgeSoftness,
    out half SnowCoverArea)
{
    float fResult;
    GetSnowCoverArea_float(
        (float)SnowCoverage,
        (float3)PosWS,
        (float3)NormalWS,
        (float3)WindDirection,
        (float)SnowNoiseScale,
        (float)SnowNoiseIntensity,
        (float)SnowEdgeSoftness,
        fResult);
    SnowCoverArea = (half)fResult;
}

#endif // SNOW_WEATHERING_INCLUDED