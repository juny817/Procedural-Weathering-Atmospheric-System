using System.Collections.Generic;
using UnityEngine;

[ExecuteAlways]
public class WeatheringZoneVolume : MonoBehaviour
{
    public enum ZoneMode
    {
        ExcludeIndoor = 0,       // Blocks weathering inside this box (e.g., interiors, pavilions)
        IncludeWeatherArea = 1   // Restricts weathering strictly to this box (specific outdoor regions)
    }

    public enum FadeMode
    {
        OutwardFromBounds = 0,   // 100% effect inside wireframe; blends smoothly outside [0, +fade] (sealed rooms)
        InwardFromBounds = 1     // Blends smoothly inside wireframe [-fade, 0]; edges catch weather (pavilions/eaves)
    }

    public static readonly List<WeatheringZoneVolume> ActiveZones = new List<WeatheringZoneVolume>();

    [Header("Zone Configuration")]
    public ZoneMode mode = ZoneMode.ExcludeIndoor;
    [Tooltip("Outward: 100% effect inside bounds (sealed rooms). Inward: edges partially receive weather (pavilions/eaves).")]
    public FadeMode fadeMode = FadeMode.OutwardFromBounds;
    [Tooltip("Local-space box dimensions in meters before Transform scale.")]
    public Vector3 boxSize = new Vector3(4f, 3f, 4f);
    [Tooltip("Local-space center offset.")]
    public Vector3 centerOffset = Vector3.zero;
    [Tooltip("Transition distance in meters. In Inward mode, must be smaller than half the shortest box dimension.")]
    [Range(0.01f, 3f)] public float edgeFadeDistance = 0.4f;

    private void OnEnable()
    {
        if (!ActiveZones.Contains(this))
        {
            ActiveZones.Add(this);
        }
    }

    private void OnDisable()
    {
        ActiveZones.Remove(this);
    }

    public void GetShaderData(out Matrix4x4 worldToLocalRigid, out Vector4 halfExtentsAndFade, out Vector4 modeData)
    {
        Vector3 worldCenter = transform.TransformPoint(centerOffset);
        // Rigid inverse matrix (no scale) preserves meter-accurate SDF falloff on non-cubic rooms
        worldToLocalRigid = Matrix4x4.TRS(worldCenter, transform.rotation, Vector3.one).inverse;

        Vector3 absScale = new Vector3(
            Mathf.Abs(transform.lossyScale.x),
            Mathf.Abs(transform.lossyScale.y),
            Mathf.Abs(transform.lossyScale.z));

        Vector3 halfExtents = Vector3.Scale(boxSize * 0.5f, absScale);
        halfExtents = Vector3.Max(halfExtents, new Vector3(0.01f, 0.01f, 0.01f));

        float safeFade = GetEffectiveFadeDistance(halfExtents);
        halfExtentsAndFade = new Vector4(halfExtents.x, halfExtents.y, halfExtents.z, safeFade);
        modeData = new Vector4((float)mode, (float)fadeMode, 0f, 0f);
    }

    /// <summary>
    /// Computes the effective fade distance in world meters, clamping Inward mode below the
    /// shortest half-extent so the interior core always reaches full shelter (0% weathering).
    /// </summary>
    private float GetEffectiveFadeDistance(Vector3 halfExtents)
    {
        float safeFade = Mathf.Max(0.01f, edgeFadeDistance);
        if (fadeMode == FadeMode.InwardFromBounds)
        {
            float minHalfExtent = Mathf.Min(halfExtents.x, Mathf.Min(halfExtents.y, halfExtents.z));
            safeFade = Mathf.Min(safeFade, Mathf.Max(0.01f, minHalfExtent - 0.01f));
        }
        return safeFade;
    }

    private void OnDrawGizmos()
    {
        Vector3 worldCenter = transform.TransformPoint(centerOffset);
        Vector3 absScale = new Vector3(
            Mathf.Abs(transform.lossyScale.x),
            Mathf.Abs(transform.lossyScale.y),
            Mathf.Abs(transform.lossyScale.z));
        Vector3 worldSize = Vector3.Scale(boxSize, absScale);

        Matrix4x4 prevMatrix = Gizmos.matrix;
        Gizmos.matrix = Matrix4x4.TRS(worldCenter, transform.rotation, Vector3.one);

        // Red = shelter exclusion; Cyan = designated active weathering region
        Color baseColor = (mode == ZoneMode.ExcludeIndoor)
            ? new Color(1f, 0.25f, 0.2f, 1f)
            : new Color(0.15f, 0.85f, 1f, 1f);

        // Primary geometric bounds
        Gizmos.color = new Color(baseColor.r, baseColor.g, baseColor.b, 0.12f);
        Gizmos.DrawCube(Vector3.zero, worldSize);
        Gizmos.color = new Color(baseColor.r, baseColor.g, baseColor.b, 0.85f);
        Gizmos.DrawWireCube(Vector3.zero, worldSize);

        // Secondary fade boundary (outer shell for Outward mode, inner 100%-core for Inward mode)
        Vector3 halfExtents = Vector3.Max(worldSize * 0.5f, new Vector3(0.01f, 0.01f, 0.01f));
        float fadeSpan = GetEffectiveFadeDistance(halfExtents) * 2f;
        Vector3 fadeBoundarySize = (fadeMode == FadeMode.InwardFromBounds)
            ? worldSize - Vector3.one * fadeSpan
            : worldSize + Vector3.one * fadeSpan;

        if (fadeBoundarySize.x > 0.001f && fadeBoundarySize.y > 0.001f && fadeBoundarySize.z > 0.001f)
        {
            Gizmos.color = new Color(baseColor.r, baseColor.g, baseColor.b, 0.35f);
            Gizmos.DrawWireCube(Vector3.zero, fadeBoundarySize);
        }

        Gizmos.matrix = prevMatrix;
    }
}