#include "Assets/ShaderGraphs/CustomFunctionScripts/CustomNoiseLibrary.hlsl"

void GetRustCoverArea_float(float RustSpread, float3 PosOS, out float RustCoverArea) {
    RustCoverArea = 0.0;
    float threshold = 1.0 - RustSpread;
    float addResult = threshold + 0.1;
    float2 uv = float2(PosOS.x, PosOS.y);
    float noise = SimpleNoise2D(uv, 500);
    RustCoverArea = smoothstep(threshold, addResult, noise);
}

void GetRustCoverArea_half(half RustSpread, half3 PosOS, out half RustCoverArea) {
    RustCoverArea = 0.0;
    half threshold = (half)1.0 - RustSpread;
    half addResult = threshold + (half)0.1;
    half2 uv = half2(PosOS.x, PosOS.y);
    half noise = (half)SimpleNoise2D((float2)uv, 500);
    RustCoverArea = smoothstep(threshold, addResult, noise);
}