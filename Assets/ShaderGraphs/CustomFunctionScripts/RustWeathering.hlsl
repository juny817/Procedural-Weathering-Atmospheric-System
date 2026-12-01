#ifndef RUST_WEATHERING_INCLUDED
#define RUST_WEATHERING_INCLUDED

#include "Assets/ShaderGraphs/CustomFunctionScripts/CustomNoiseLibrary.hlsl"

// Samples 3-octave fBm noise across triplanar world axes to form organic macro rust clusters
float SampleTriplanarFbm(float3 posWS, float3 weights, float scale)
{
    float nX = FbmSimpleNoise2D(posWS.zy, scale);
    float nY = FbmSimpleNoise2D(posWS.xz, scale);
    float nZ = FbmSimpleNoise2D(posWS.xy, scale);
    return nX * weights.x + nY * weights.y + nZ * weights.z;
}

// Samples medium-high frequency granular noise across triplanar world axes for pitting detail
float SampleTriplanarSpeckles(float3 posWS, float3 weights, float speckleScale)
{
    float sX = SimpleNoise2D(posWS.zy, speckleScale);
    float sY = SimpleNoise2D(posWS.xz, speckleScale);
    float sZ = SimpleNoise2D(posWS.xy, speckleScale);
    return sX * weights.x + sY * weights.y + sZ * weights.z;
}

// ============================================================================
// Dual-Frequency Procedural Triplanar Rust Mask with Vertex-Fragment Decoupling
// Outputs:
//   RustCoverArea        - Cohesive macro rust patches with subtle pitting breakup for Fragment PBR.
//   RustDisplacementMask - Low-frequency smooth macro mask for Vertex displacement to prevent
//                          Nyquist spatial aliasing (spiky mesh silhouettes).
// ============================================================================
void GetRustCoverArea_float(
    float RustSpread,
    float3 PosWS,
    float3 ObjectPosWS,
    float3 NormalWS,
    float HeightInfluence,
    float NoiseScale,
    float EdgeSoftness,
    float VertexAO,
    float UseVertexAO,
    out float RustCoverArea,
    out float RustDisplacementMask)
{
    // Normalize and compute 4th-power triplanar weights via squaring to avoid pow(0, 4) NaN edge cases
    float3 nWS = normalize(NormalWS + float3(0.0, 1e-5, 0.0));
    float3 n2 = nWS * nWS;
    float3 blendWeights = n2 * n2;
    blendWeights /= (blendWeights.x + blendWeights.y + blendWeights.z + 1e-5);

    // 1. Macro patch clustering (low-frequency fBm shared by both Vertex and Fragment outputs)
    float macroPatch = SampleTriplanarFbm(PosWS, blendWeights, NoiseScale);

    // 2. Micro pitting speckles (14x frequency multiplier avoids sub-pixel TV-static aliasing)
    float microSpeckles = SampleTriplanarSpeckles(PosWS, blendWeights, NoiseScale * 14.0);

    // Prioritize macro patches (68%) over micro speckles (32%) for organic creeping rust clusters
    float combinedField = saturate((macroPatch * 0.68 + microSpeckles * 0.32 - 0.12) / 0.76);

    float spread = saturate(RustSpread);

    // 3. Dual-AO crevice amplification calibrated for both baked Vertex AO and 2D PBR AO maps
    float creviceFactor = smoothstep(0.10, 0.45, 1.0 - saturate(VertexAO));
    float spreadRamp = saturate((spread - 0.45) / 0.55);
    float exposedResistance = lerp(0.45, 0.0, spreadRamp);
    float creviceBias = lerp(0.0, -0.30, saturate(spread * 2.5));
    float aoThresholdBias = lerp(0.0, lerp(exposedResistance, creviceBias, creviceFactor), saturate(UseVertexAO));

    // 4. Clamp object-relative height to prevent extreme threshold skew on tall assets
    float relativeHeight = clamp(PosWS.y - ObjectPosWS.y, -2.0, 2.0);

    // Envelope tapers height/AO biases to 0 at spread endpoints (0.0 and 1.0) so 0 guarantees zero rust
    // and 1.0 guarantees complete coverage across tall or non-occluded surfaces
    float biasEnvelope = saturate(spread * 10.0) * saturate((1.0 - spread) * 5.0);
    float totalBias = (relativeHeight * HeightInfluence + aoThresholdBias) * biasEnvelope;

    float safeSoftness = max(EdgeSoftness, 1e-4);
    float fragThreshold = lerp(1.0, -safeSoftness, spread) + totalBias;
    float fragmentMask = smoothstep(fragThreshold, fragThreshold + safeSoftness, combinedField);

    // Keep heavy rust cores cohesive (0.70 floor) while retaining subtle pitting variation
    float granularPitting = smoothstep(0.20, 0.80, microSpeckles);
    RustCoverArea = saturate(fragmentMask * lerp(0.70, 1.0, granularPitting));

    // Vertex displacement uses low-frequency macro fBm only with endpoint-safe threshold sweep
    float macroOnlyField = saturate((macroPatch - 0.18) / 0.64);
    float dispSoftness = max(safeSoftness, 0.18);
    float dispThreshold = lerp(1.0, -dispSoftness, spread) + totalBias;
    float smoothMacroMask = smoothstep(dispThreshold, dispThreshold + dispSoftness, macroOnlyField);
    RustDisplacementMask = smoothMacroMask * smoothMacroMask;
}

// Half-precision wrapper strictly matches FP32 parameter signature and delegates computation to FP32
void GetRustCoverArea_half(
    half RustSpread,
    half3 PosWS,
    half3 ObjectPosWS,
    half3 NormalWS,
    half HeightInfluence,
    half NoiseScale,
    half EdgeSoftness,
    half VertexAO,
    half UseVertexAO,
    out half RustCoverArea,
    out half RustDisplacementMask)
{
    float fCoverArea;
    float fDispMask;
    GetRustCoverArea_float(
        (float)RustSpread,
        (float3)PosWS,
        (float3)ObjectPosWS,
        (float3)NormalWS,
        (float)HeightInfluence,
        (float)NoiseScale,
        (float)EdgeSoftness,
        (float)VertexAO,
        (float)UseVertexAO,
        fCoverArea,
        fDispMask);
    RustCoverArea = (half)fCoverArea;
    RustDisplacementMask = (half)fDispMask;
}

#endif