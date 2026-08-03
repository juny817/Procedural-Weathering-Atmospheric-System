#include "Assets/ShaderGraphs/CustomFunctionScripts/CustomNoiseLibrary.hlsl"

void GetRustCoverArea_float(float RustSpread, float3 PosWS, float3 ObjectPosWS, float3 NormalWS, float HeightInfluence, out float RustCoverArea) {
    RustCoverArea = 0.0;

    // ==========================================
    // 核心重构：三轴平面映射 (Triplanar Mapping)
    // ==========================================

    // 1. 获取各个方向的混合权重 (取绝对值，因为法线可能有负方向)
    float3 blendWeights = abs(NormalWS);
    // 将权重归一化，确保它们加起来等于 1，防止噪声过曝
    blendWeights = blendWeights / (blendWeights.x + blendWeights.y + blendWeights.z);

    // 2. 从三个正交平面分别采样 2D 噪声
    // 侧面投影 1
    float noiseX = SimpleNoise2D(PosWS.yz, 500.0);
    // 顶部投影 (你之前只写了这一种)
    float noiseY = SimpleNoise2D(PosWS.xz, 500.0);
    // 侧面投影 2
    float noiseZ = SimpleNoise2D(PosWS.xy, 500.0);

    // 3. 根据法线权重，将三个平面的噪声完美融合在一起
    float noise = noiseX * blendWeights.x + noiseY * blendWeights.y + noiseZ * blendWeights.z;

    // ==========================================
    // 高度蔓延逻辑 (保持不变)
    // ==========================================
    float relativeHeight = PosWS.y - ObjectPosWS.y;
    float heightOffset = relativeHeight * HeightInfluence;

    float baseThreshold = 1.0 - RustSpread;
    float localThreshold = baseThreshold + heightOffset;

    float addResult = localThreshold + 0.1;
    RustCoverArea = smoothstep(localThreshold, addResult, noise);
}

// 对应的 half 版本，严格遵守类型转换规范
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