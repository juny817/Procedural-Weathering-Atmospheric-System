#include "Assets/ShaderGraphs/CustomFunctionScripts/CustomNoiseLibrary.hlsl"

void GetSnowMask_float(float3 WorldNormal, float3 SnowDirection, float SnowRandomness, out float SnowMask) {
    SnowMask = 0.0;
    float3 normal = normalize(WorldNormal);
    float snowDot = dot(normal, SnowDirection);
    float snowAdd = SnowRandomness + snowDot;
    //SnowMask = saturate(snowAdd);
    SnowMask = SnowRandomness + snowDot;
}

void GetSnowMask_half(half3 WorldNormal, half3 SnowDirection, half SnowRandomness, out half SnowMask) {
    SnowMask = 0.0;
    half3 normal = normalize(WorldNormal);
    float snowDot = dot(normal, SnowDirection);
    float snowAdd = SnowRandomness + snowDot;
    //SnowMask = saturate(snowAdd);
    SnowMask = SnowRandomness + snowDot;
}

void GetSnowRandomness_float(float3 PosWS, float SnowNoiseScale, float SnowNoiseIntensity, out float SnowRandomness) {
    SnowRandomness = 0.0;
    float2 uv = float2(PosWS.x, PosWS.z);
    float noise = GradientNoise2D(uv, SnowNoiseScale) - 0.5;
    SnowRandomness = noise * SnowNoiseIntensity;
}

void GetSnowRandomness_half(half3 PosWS, half SnowNoiseScale, half SnowNoiseIntensity, out half SnowRandomness) {
    SnowRandomness = 0.0;
    half2 uv = half2(PosWS.x, PosWS.z);
    half noise = (half)GradientNoise2D((float2)uv, (float)SnowNoiseScale) - 0.5;
    SnowRandomness = noise * SnowNoiseIntensity;
}

void GetSnowCoverArea_float(float SnowCoverage, float SnowMask, out float SnowCoverArea) {
    SnowCoverArea = 0.0;
    /*float threshold = 1.0 - SnowCoverage;
    float addResult = threshold + 0.05;*/
    float threshold = lerp(1.5, -0.5, SnowCoverage);
    float smoothEdge = threshold + 0.1;
    //SnowCoverArea = smoothstep(threshold, addResult, SnowMask);
    SnowCoverArea = smoothstep(threshold, smoothEdge, SnowMask);
}

void GetSnowCoverArea_half(half SnowCoverage, half SnowMask, out half SnowCoverArea) {
    SnowCoverArea = 0.0;
    /*half threshold = (half)1.0 - SnowCoverage;
    half addResult = threshold + (half)0.05;
    SnowCoverArea = smoothstep(SnowCoverage, addResult, SnowMask);*/
    half threshold = lerp(1.5, -0.5, SnowCoverage);
    half smoothEdge = threshold + 0.1;
    //SnowCoverArea = smoothstep(threshold, addResult, SnowMask);
    SnowCoverArea = smoothstep(threshold, smoothEdge, SnowMask);
}