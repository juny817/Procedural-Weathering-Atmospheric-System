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
    float3 blendWeights = abs(NormalWS);
    blendWeights /= (blendWeights.x + blendWeights.y + blendWeights.z + 1e-5);

    // 1. Macro patch clustering (low-frequency fBm shared by both Vertex and Fragment outputs)
    float macroPatch = SampleTriplanarFbm(PosWS, blendWeights, NoiseScale);

    // 2. Micro pitting speckles (reduced multiplier from 25x to 14x to avoid TV-static aliasing)
    float microSpeckles = SampleTriplanarSpeckles(PosWS, blendWeights, NoiseScale * 14.0);

    // Prioritize macro patches (68%) over micro speckles (32%) for organic creeping rust clusters
    float combinedField = saturate((macroPatch * 0.68 + microSpeckles * 0.32 - 0.12) / 0.76);

    // 3. Vertex AO crevice amplification and smooth spread ramp
    float creviceFactor = smoothstep(0.06, 0.30, 1.0 - saturate(VertexAO));
    float spreadRamp = saturate((RustSpread - 0.45) / 0.55);
    float exposedResistance = lerp(0.45, 0.0, spreadRamp);
    float creviceBias = lerp(0.0, -0.30, saturate(RustSpread * 2.5));
    float aoThresholdBias = lerp(0.0, lerp(exposedResistance, creviceBias, creviceFactor), saturate(UseVertexAO));

    // 4. Object-relative height bias and AO threshold offset
    float relativeHeight = PosWS.y - ObjectPosWS.y;
    float localThreshold = (1.0 - RustSpread) + (relativeHeight * HeightInfluence) + aoThresholdBias;

    float safeSoftness = max(EdgeSoftness, 1e-4);
    float fragmentMask = smoothstep(localThreshold, localThreshold + safeSoftness, combinedField);

    // Keep heavy rust cores cohesive (0.70 floor) while retaining subtle pitting variation
    float granularPitting = smoothstep(0.20, 0.80, microSpeckles);
    RustCoverArea = saturate(fragmentMask * lerp(0.70, 1.0, granularPitting));

    // Vertex displacement output uses low-frequency macro fBm only with wider transition and quadratic taper
    float macroOnlyField = saturate((macroPatch - 0.18) / 0.64);
    float smoothMacroMask = smoothstep(localThreshold, localThreshold + max(safeSoftness, 0.18), macroOnlyField);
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