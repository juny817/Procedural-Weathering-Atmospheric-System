#include "Assets/ShaderGraphs/CustomFunctionScripts/CustomNoiseLibrary.hlsl"

void GetRustCoverArea_float(float RustSpread, float3 PosWS, float3 ObjectPosWS, float3 NormalWS, float HeightInfluence, out float RustCoverArea) {
    RustCoverArea = 0.0;

    // ==========================================
    // Triplanar Mapping
    // ==========================================

    float3 blendWeights = abs(NormalWS);

    // normalize, make sure is 1
    blendWeights = blendWeights / (blendWeights.x + blendWeights.y + blendWeights.z);

    // 2D noise sampling
    // Side projection 1
    float noiseX = SimpleNoise2D(PosWS.yz, 500.0);
    // Top projection
    float noiseY = SimpleNoise2D(PosWS.xz, 500.0);
    // Side projection 2
    float noiseZ = SimpleNoise2D(PosWS.xy, 500.0);

    // Blend noise
    float noise = noiseX * blendWeights.x + noiseY * blendWeights.y + noiseZ * blendWeights.z;

    float relativeHeight = PosWS.y - ObjectPosWS.y;
    float heightOffset = relativeHeight * HeightInfluence;

    float baseThreshold = 1.0 - RustSpread;
    float localThreshold = baseThreshold + heightOffset;

    float addResult = localThreshold + 0.1;
    RustCoverArea = smoothstep(localThreshold, addResult, noise);
}

void GetRustCoverArea_half(half RustSpread, half3 PosWS, half3 ObjectPosWS, half3 NormalWS, half HeightInfluence, out half RustCoverArea) {
    RustCoverArea = 0.0;

    half3 blendWeights = abs(NormalWS);
    blendWeights = blendWeights / (blendWeights.x + blendWeights.y + blendWeights.z);

    half noiseX = (half)SimpleNoise2D(PosWS.yz, 500.0);
    half noiseY = (half)SimpleNoise2D(PosWS.xz, 500.0);
    half noiseZ = (half)SimpleNoise2D(PosWS.xy, 500.0);

    half noise = noiseX * blendWeights.x + noiseY * blendWeights.y + noiseZ * blendWeights.z;

    half relativeHeight = PosWS.y - ObjectPosWS.y;
    half heightOffset = relativeHeight * HeightInfluence;

    half baseThreshold = (half)1.0 - RustSpread;
    half localThreshold = baseThreshold + heightOffset;

    half addResult = localThreshold + (half)0.1;
    RustCoverArea = smoothstep(localThreshold, addResult, noise);
}