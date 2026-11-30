#ifndef WEATHERING_ZONE_INCLUDED
#define WEATHERING_ZONE_INCLUDED

#define MAX_WEATHERING_ZONES 16

int _WeatheringZoneCount;
// World-to-local rigid inverse matrices (rotation + translation only; scale stays 1.0 for meter-accurate fade)
float4x4 _WeatheringZoneInvMatrices[MAX_WEATHERING_ZONES];
// xyz = half-extents in world meters, w = boundary fade distance in meters
float4 _WeatheringZoneParams[MAX_WEATHERING_ZONES];
// x = zone mode (0.0 = Exclude / Indoor shelter, 1.0 = Include / Specific weathering region)
// y = fade direction (0.0 = Outward [0, +fade], 1.0 = Inward [-fade, 0])
float4 _WeatheringZoneModes[MAX_WEATHERING_ZONES];

// ============================================================================
// Evaluates combined Per-Object switch and World-Space OBB Weathering Zones.
// Supports both sealed-room outward fade and open-pavilion inward fade per zone.
// ============================================================================
void EvaluateWeatheringMask_float(
    float3 PosWS,
    float ObjectWeatheringWeight,
    out float WeatheringMask)
{
    float exclusionMask = 1.0;
    float inclusionMask = 0.0;
    bool hasInclusionZone = false;

    int count = min(_WeatheringZoneCount, MAX_WEATHERING_ZONES);

    [loop]
        for (int i = 0; i < count; i++)
        {
            float3 localPos = mul(_WeatheringZoneInvMatrices[i], float4(PosWS, 1.0)).xyz;
            float3 halfExtents = _WeatheringZoneParams[i].xyz;
            float fade = max(_WeatheringZoneParams[i].w, 1e-4);

            // Exact 3D OBB signed distance (negative inside volume, 0 on boundary, positive outside)
            float3 d = abs(localPos) - halfExtents;
            float sdf = length(max(d, 0.0)) + min(max(d.x, max(d.y, d.z)), 0.0);

            // Select smoothstep interval based on per-zone fade direction:
            // Inward  (y > 0.5): 1.0 deep inside (-fade) -> 0.0 at boundary (0.0) [open pavilions / eaves]
            // Outward (y <= 0.5): 1.0 everywhere inside (0.0) -> 0.0 outside (+fade) [sealed rooms]
            bool fadeInward = (_WeatheringZoneModes[i].y > 0.5);
            float edgeStart = fadeInward ? -fade : 0.0;
            float edgeEnd = fadeInward ? 0.0 : fade;
            float zoneWeight = 1.0 - smoothstep(edgeStart, edgeEnd, sdf);

            if (_WeatheringZoneModes[i].x > 0.5)
            {
                // Mode 1: Inclusion zone — weathering is restricted to the union of inclusion volumes
                hasInclusionZone = true;
                inclusionMask = max(inclusionMask, zoneWeight);
            }
            else
            {
                // Mode 0: Exclusion zone — shelter suppresses weathering proportionally to zoneWeight
                exclusionMask = min(exclusionMask, 1.0 - zoneWeight);
            }
        }

    // If no inclusion zones exist, weathering applies globally except inside exclusion volumes
    float spatialMask = hasInclusionZone ? (inclusionMask * exclusionMask) : exclusionMask;
    WeatheringMask = saturate(ObjectWeatheringWeight) * spatialMask;
}

// Half-precision wrapper delegating to FP32 for Shader Graph precision compatibility
void EvaluateWeatheringMask_half(
    half3 PosWS,
    half ObjectWeatheringWeight,
    out half WeatheringMask)
{
    float fMask;
    EvaluateWeatheringMask_float((float3)PosWS, (float)ObjectWeatheringWeight, fMask);
    WeatheringMask = (half)fMask;
}

#endif