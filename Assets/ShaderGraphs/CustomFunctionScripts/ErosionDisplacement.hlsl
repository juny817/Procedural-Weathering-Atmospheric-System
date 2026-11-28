#ifndef EROSION_DISPLACEMENT_INCLUDED
#define EROSION_DISPLACEMENT_INCLUDED

TEXTURE2D(_ErosionHeightMap);
SAMPLER(sampler_ErosionHeightMap);
// Automatically populated by Unity: (1/width, 1/height, width, height)
float4 _ErosionHeightMap_TexelSize;
float _MaxDisplacementDepth;

// 9-tap box filter for Vertex Stage so macro displacement remains smooth
float SampleSmoothedHeightLOD(float2 uv)
{
    // 3-texel smoothing kernel scaled dynamically to active heightmap resolution
    float s = max(_ErosionHeightMap_TexelSize.x * 3.0, 1e-4);
    float sum = 0.0;
    sum += SAMPLE_TEXTURE2D_LOD(_ErosionHeightMap, sampler_ErosionHeightMap, uv, 0).r * 0.25;
    sum += SAMPLE_TEXTURE2D_LOD(_ErosionHeightMap, sampler_ErosionHeightMap, uv + float2(s, 0.0), 0).r * 0.125;
    sum += SAMPLE_TEXTURE2D_LOD(_ErosionHeightMap, sampler_ErosionHeightMap, uv - float2(s, 0.0), 0).r * 0.125;
    sum += SAMPLE_TEXTURE2D_LOD(_ErosionHeightMap, sampler_ErosionHeightMap, uv + float2(0.0, s), 0).r * 0.125;
    sum += SAMPLE_TEXTURE2D_LOD(_ErosionHeightMap, sampler_ErosionHeightMap, uv - float2(0.0, s), 0).r * 0.125;
    sum += SAMPLE_TEXTURE2D_LOD(_ErosionHeightMap, sampler_ErosionHeightMap, uv + float2(s, s), 0).r * 0.0625;
    sum += SAMPLE_TEXTURE2D_LOD(_ErosionHeightMap, sampler_ErosionHeightMap, uv + float2(-s, s), 0).r * 0.0625;
    sum += SAMPLE_TEXTURE2D_LOD(_ErosionHeightMap, sampler_ErosionHeightMap, uv + float2(s, -s), 0).r * 0.0625;
    sum += SAMPLE_TEXTURE2D_LOD(_ErosionHeightMap, sampler_ErosionHeightMap, uv + float2(-s, -s), 0).r * 0.0625;
    return sum;
}

// Computes physical rain exposure so overhangs (NormalWS.y < 0) are not eroded
float ComputeRainErosionAttenuation(float3 nWS)
{
    // Surfaces facing downward cannot be struck by falling raindrops
    float rainExposure = smoothstep(-0.15, 0.25, nWS.y);
    // Vertical and sloped surfaces experience stronger runoff than flat horizontal tops
    float runoffSlope = lerp(0.35, 1.0, saturate(1.0 - abs(nWS.y) * 0.75));
    return rainExposure * runoffSlope;
}

// ==========================================
// 1. Vertex Stage Function: ApplyTriplanarErosionVertex
// ==========================================
void ApplyTriplanarErosionVertex_float(
    float3 PosOS,
    float3 NormalOS,
    float3 PosWS,
    float3 NormalWS,
    float ErosionScale,
    out float3 OutDisplacedPosOS)
{
    float3 nWS = normalize(NormalWS);
    float3 weights = pow(abs(nWS), 4.0);
    weights /= (weights.x + weights.y + weights.z + 1e-5);

    // CRITICAL FIX: Use PosWS.zy for X-plane so uv.y is ALWAYS PosWS.y (World Vertical) on side walls
    float2 uvX = PosWS.zy * ErosionScale;
    float2 uvY = PosWS.xz * ErosionScale;
    float2 uvZ = PosWS.xy * ErosionScale;

    float hX = SampleSmoothedHeightLOD(uvX);
    float hY = SampleSmoothedHeightLOD(uvY);
    float hZ = SampleSmoothedHeightLOD(uvZ);

    float attenuation = ComputeRainErosionAttenuation(nWS);
    float erodedDepth = saturate((hX * weights.x + hY * weights.y + hZ * weights.z) * attenuation);

    // Cap physical vertex indentation to prevent mesh self-intersection
    float safeDisplacement = min(_MaxDisplacementDepth, 0.01);
    OutDisplacedPosOS = PosOS - normalize(NormalOS + float3(0.0, 1e-5, 0.0)) * (erodedDepth * safeDisplacement);
}

void ApplyTriplanarErosionVertex_half(
    half3 PosOS,
    half3 NormalOS,
    half3 PosWS,
    half3 NormalWS,
    half ErosionScale,
    out half3 OutDisplacedPosOS)
{
    float3 fOutPos;
    ApplyTriplanarErosionVertex_float(
        (float3)PosOS, (float3)NormalOS, (float3)PosWS, (float3)NormalWS, (float)ErosionScale, fOutPos);
    OutDisplacedPosOS = (half3)fOutPos;
}

// ==========================================
// 2. Single-Plane Height & Partial Derivative Helper
// ==========================================
void SamplePlaneErosionDerivatives(
    float2 uv,
    float texelSize,
    float bumpStrength,
    out float erosionMask,
    out float2 dHdUV)
{
    float hC = SAMPLE_TEXTURE2D_LOD(_ErosionHeightMap, sampler_ErosionHeightMap, uv, 0).r;
    float hR = SAMPLE_TEXTURE2D_LOD(_ErosionHeightMap, sampler_ErosionHeightMap, uv + float2(texelSize, 0.0), 0).r;
    float hU = SAMPLE_TEXTURE2D_LOD(_ErosionHeightMap, sampler_ErosionHeightMap, uv + float2(0.0, texelSize), 0).r;

    // Gradual smoothstep curve prevents harsh black cartoon outlines inside grooves
    erosionMask = smoothstep(0.18, 0.90, hC) * 0.75;

    // Forward-difference partial derivatives (+dH/dU, +dH/dV) so nWS + gradH shades carved grooves inward
    dHdUV = float2(hR - hC, hU - hC) * bumpStrength;
}

// ==========================================
// 3. Fragment Stage Function: GetTriplanarErosionFragment
// ==========================================
void GetTriplanarErosionFragment_float(
    float3 PosWS,
    float3 GeoNormalWS,
    float ErosionScale,
    float BumpStrength,
    out float OutErosionMask,
    out float3 OutErosionNormalWS)
{
    float3 nWS = normalize(GeoNormalWS);
    float3 blendWeights = pow(abs(nWS), 4.0);
    blendWeights /= (blendWeights.x + blendWeights.y + blendWeights.z + 1e-5);

    // Use dynamic texel width instead of hardcoding 1/512 so resolution changes remain accurate
    float texelSize = max(_ErosionHeightMap_TexelSize.x, 1e-4);

    float maskX, maskY, maskZ;
    float2 derivX, derivY, derivZ;

    // X-plane uses PosWS.zy (U = Z, V = Y) so V aligns with vertical gravity
    SamplePlaneErosionDerivatives(PosWS.zy * ErosionScale, texelSize, BumpStrength, maskX, derivX);
    SamplePlaneErosionDerivatives(PosWS.xz * ErosionScale, texelSize, BumpStrength, maskY, derivY);
    SamplePlaneErosionDerivatives(PosWS.xy * ErosionScale, texelSize, BumpStrength, maskZ, derivZ);

    float attenuation = ComputeRainErosionAttenuation(nWS);

    // Suppress deep groove masking on flat upward-facing tops where water sheets rather than carves vertical rills
    float sideMaskWeight = blendWeights.x * maskX + blendWeights.z * maskZ + blendWeights.y * maskY * 0.35;
    OutErosionMask = saturate(sideMaskWeight * attenuation);

    // Map 2D plane derivatives (U, V) back into 3D World Space (X, Y, Z)
    // For X-plane (PosWS.zy): derivX.x is d/dZ, derivX.y is d/dY
    float3 gradX_WS = float3(0.0, derivX.y, derivX.x);
    // For Y-plane (PosWS.xz): derivY.x is d/dX, derivY.y is d/dZ
    float3 gradY_WS = float3(derivY.x, 0.0, derivY.y) * 0.35;
    // For Z-plane (PosWS.xy): derivZ.x is d/dX, derivZ.y is d/dY
    float3 gradZ_WS = float3(derivZ.x, derivZ.y, 0.0);

    float3 surfaceGradientWS = (gradX_WS * blendWeights.x +
        gradY_WS * blendWeights.y +
        gradZ_WS * blendWeights.z) * attenuation;

    OutErosionNormalWS = normalize(nWS + surfaceGradientWS);
}

void GetTriplanarErosionFragment_half(
    half3 PosWS,
    half3 GeoNormalWS,
    half ErosionScale,
    half BumpStrength,
    out half OutErosionMask,
    out half3 OutErosionNormalWS)
{
    float fMask;
    float3 fNormWS;
    GetTriplanarErosionFragment_float(
        (float3)PosWS, (float3)GeoNormalWS, (float)ErosionScale, (float)BumpStrength, fMask, fNormWS);
    OutErosionMask = (half)fMask;
    OutErosionNormalWS = (half3)fNormWS;
}

#endif