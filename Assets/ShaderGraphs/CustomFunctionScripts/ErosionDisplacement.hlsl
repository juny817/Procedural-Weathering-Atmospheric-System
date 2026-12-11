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
    // Compute 4th-power triplanar weights via squaring to avoid pow(0, 4) NaN edge cases on axis-aligned geometry
    float3 nWS = normalize(NormalWS + float3(0.0, 1e-5, 0.0));
    float3 n2 = nWS * nWS;
    float3 weights = n2 * n2;
    weights /= (weights.x + weights.y + weights.z + 1e-5);

    // Use PosWS.zy for X-plane so uv.y always maps to World Vertical (PosWS.y) on side walls
    float2 uvX = PosWS.zy * ErosionScale;
    float2 uvY = PosWS.xz * ErosionScale;
    float2 uvZ = PosWS.xy * ErosionScale;

    float hX = SampleSmoothedHeightLOD(uvX);
    float hY = SampleSmoothedHeightLOD(uvY);
    float hZ = SampleSmoothedHeightLOD(uvZ);

    float attenuation = ComputeRainErosionAttenuation(nWS);
    float erodedDepth = saturate((hX * weights.x + hY * weights.y + hZ * weights.z) * attenuation);

    // Cap physical vertex indentation strictly in World-Space meters to match GlobalWeatherManager [0.0, 0.1]
    float safeDisplacement = clamp(_MaxDisplacementDepth, 0.0, 0.1);

    // Compute inward displacement in World Space so arbitrary Transform.Scale (e.g., 100x Blender FBX)
    // or non-uniform scaling never amplifies the offset, then map the delta back to Object Space
    float3 displacementWS = -nWS * (erodedDepth * safeDisplacement);
    float3 displacementOS = mul((float3x3)GetWorldToObjectMatrix(), displacementWS);

    OutDisplacedPosOS = PosOS + displacementOS;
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
// 2. Single-Plane Smoothed Height & Central-Difference Derivative Helper
// ==========================================
void SamplePlaneErosionDerivatives(
    float2 uv,
    float texelSize,
    float bumpStrength,
    out float erosionMask,
    out float2 dHdUV)
{
    // Sample a wider 1.5-texel cross kernel to eliminate 1-texel staircase aliasing on narrow rills
    float stepUV = texelSize * 1.5;
    float hC = SAMPLE_TEXTURE2D_LOD(_ErosionHeightMap, sampler_ErosionHeightMap, uv, 0).r;
    float hL = SAMPLE_TEXTURE2D_LOD(_ErosionHeightMap, sampler_ErosionHeightMap, uv - float2(stepUV, 0.0), 0).r;
    float hR = SAMPLE_TEXTURE2D_LOD(_ErosionHeightMap, sampler_ErosionHeightMap, uv + float2(stepUV, 0.0), 0).r;
    float hD = SAMPLE_TEXTURE2D_LOD(_ErosionHeightMap, sampler_ErosionHeightMap, uv - float2(0.0, stepUV), 0).r;
    float hU = SAMPLE_TEXTURE2D_LOD(_ErosionHeightMap, sampler_ErosionHeightMap, uv + float2(0.0, stepUV), 0).r;

    // Cross-filtered average depth softens razor-sharp black ink lines into natural damp grooves
    float hAvg = (hC * 2.0 + hL + hR + hD + hU) * (1.0 / 6.0);
    // Raise 0.60 up to 0.85 if deeper groove albedo darkening is desired under extreme erosion presets
    erosionMask = smoothstep(0.10, 0.80, hAvg) * 0.60;

    // Symmetric central-difference partial derivatives (+dH/dU, +dH/dV) shade grooves inward without half-texel shift
    float2 rawDeriv = float2(hR - hL, hU - hD) * 0.5 * bumpStrength;

    // Soft-clamp gradient magnitude to <= 1.2 so steep rill walls never invert normals into pure black self-shadowing
    float derivLen = length(rawDeriv);
    dHdUV = (derivLen > 1.2) ? (rawDeriv * (1.2 / derivLen)) : rawDeriv;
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
    // Compute 4th-power triplanar weights via squaring to match Vertex Stage and avoid pow(0, 4) edge cases
    float3 nWS = normalize(GeoNormalWS + float3(0.0, 1e-5, 0.0));
    float3 n2 = nWS * nWS;
    float3 blendWeights = n2 * n2;
    blendWeights /= (blendWeights.x + blendWeights.y + blendWeights.z + 1e-5);

    // Use dynamic texel width broadcast by GlobalWeatherManager
    float texelSize = max(_ErosionHeightMap_TexelSize.x, 1e-4);

    float maskX = 0.0, maskY = 0.0, maskZ = 0.0;
    float2 derivX = float2(0.0, 0.0);
    float2 derivY = float2(0.0, 0.0);
    float2 derivZ = float2(0.0, 0.0);

    // Skip texture lookups on projection planes with negligible triplanar contribution
    if (blendWeights.x > 0.01)
    {
        SamplePlaneErosionDerivatives(PosWS.zy * ErosionScale, texelSize, BumpStrength, maskX, derivX);
    }
    if (blendWeights.y > 0.01)
    {
        SamplePlaneErosionDerivatives(PosWS.xz * ErosionScale, texelSize, BumpStrength, maskY, derivY);
    }
    if (blendWeights.z > 0.01)
    {
        SamplePlaneErosionDerivatives(PosWS.xy * ErosionScale, texelSize, BumpStrength, maskZ, derivZ);
    }

    float attenuation = ComputeRainErosionAttenuation(nWS);

    // Suppress deep groove masking on flat upward-facing tops where water sheets rather than carves vertical rills
    float sideMaskWeight = blendWeights.x * maskX + blendWeights.z * maskZ + blendWeights.y * maskY * 0.35;
    OutErosionMask = saturate(sideMaskWeight * attenuation);

    // Map 2D plane derivatives (U, V) back into 3D World Space (X, Y, Z)
    float3 gradX_WS = float3(0.0, derivX.y, derivX.x);
    float3 gradY_WS = float3(derivY.x, 0.0, derivY.y) * 0.35;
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