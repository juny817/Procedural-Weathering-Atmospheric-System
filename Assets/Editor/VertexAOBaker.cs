using UnityEditor;
using UnityEngine;

/// <summary>
/// Editor utility that bakes raycast-based Ambient Occlusion directly into a mesh's Vertex Color channel.
/// </summary>
public static class VertexAOBaker
{
    private const int SampleCount = 48;
    private const float AoContrast = 1.6f;

    [MenuItem("Tools/Weathering/Bake Vertex Color AO")]
    private static void BakeSelectedMeshAO()
    {
        GameObject selectedObj = Selection.activeGameObject;
        if (selectedObj == null)
        {
            Debug.LogError("[VertexAOBaker] Select a GameObject (e.g., bunny or its child mesh) in the Hierarchy first.");
            return;
        }

        MeshFilter meshFilter = selectedObj.GetComponentInChildren<MeshFilter>();
        if (meshFilter == null || meshFilter.sharedMesh == null)
        {
            Debug.LogError("[VertexAOBaker] No MeshFilter with a valid mesh found on the selected object or its children.");
            return;
        }

        Mesh sourceMesh = meshFilter.sharedMesh;
        if (!sourceMesh.isReadable)
        {
            Debug.LogError($"[VertexAOBaker] Mesh '{sourceMesh.name}' is not Read/Write enabled. " +
                           "Select the source model asset in the Project window, check 'Read/Write' in Import Settings, and click Apply.");
            return;
        }

        string savePath = EditorUtility.SaveFilePanelInProject(
            "Save Baked Vertex AO Mesh",
            sourceMesh.name + "_VertexAO",
            "asset",
            "Choose a location inside Assets to store the mesh with baked Vertex Color AO.");

        if (string.IsNullOrEmpty(savePath))
        {
            return;
        }

        MeshCollider collider = meshFilter.GetComponent<MeshCollider>();
        bool addedTempCollider = false;

        try
        {
            // Attach a temporary non-convex MeshCollider to use PhysX BVH acceleration for raycasting
            if (collider == null)
            {
                collider = meshFilter.gameObject.AddComponent<MeshCollider>();
                collider.sharedMesh = sourceMesh;
                collider.convex = false;
                addedTempCollider = true;
            }

            // Force PhysX to build the collision tree in Edit Mode before casting rays
            Physics.SyncTransforms();

            Vector3[] vertices = sourceMesh.vertices;
            Vector3[] normals = sourceMesh.normals;
            Color[] colors = new Color[vertices.Length];

            Transform targetTransform = meshFilter.transform;
            float boundsDiagonal = sourceMesh.bounds.size.magnitude *
                                   Mathf.Max(targetTransform.lossyScale.x, targetTransform.lossyScale.y, targetTransform.lossyScale.z);

            // Adaptive ray distance and normal offset prevent self-intersection across varying mesh scales
            float rayDistance = Mathf.Max(0.05f, boundsDiagonal * 0.35f);
            float rayBias = Mathf.Max(0.0005f, boundsDiagonal * 0.002f);
            float goldenAngle = Mathf.PI * (3f - Mathf.Sqrt(5f));

            for (int i = 0; i < vertices.Length; i++)
            {
                if (i % 500 == 0)
                {
                    float progress = (float)i / vertices.Length;
                    EditorUtility.DisplayProgressBar("Baking Vertex Color AO", $"Processing vertex {i} / {vertices.Length}...", progress);
                }

                Vector3 worldPos = targetTransform.TransformPoint(vertices[i]);
                Vector3 worldNormal = targetTransform.TransformDirection(normals[i]).normalized;

                // Construct orthonormal tangent basis around the vertex normal
                Vector3 referenceAxis = Mathf.Abs(worldNormal.y) < 0.999f ? Vector3.up : Vector3.right;
                Vector3 tangent = Vector3.Cross(referenceAxis, worldNormal).normalized;
                Vector3 bitangent = Vector3.Cross(worldNormal, tangent);

                int occludedHits = 0;
                Vector3 rayOrigin = worldPos + worldNormal * rayBias;

                // Cast Fibonacci-distributed hemisphere rays, skipping near-grazing angles (< 0.18) to avoid curved-surface self-shadowing
                for (int s = 0; s < SampleCount; s++)
                {
                    float y = Mathf.Lerp(0.18f, 1.0f, (s + 0.5f) / SampleCount);
                    float radius = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y));
                    float theta = goldenAngle * s;

                    Vector3 localDir = new Vector3(Mathf.Cos(theta) * radius, y, Mathf.Sin(theta) * radius);
                    Vector3 worldDir = (tangent * localDir.x + worldNormal * localDir.y + bitangent * localDir.z).normalized;

                    if (collider.Raycast(new Ray(rayOrigin, worldDir), out _, rayDistance))
                    {
                        occludedHits++;
                    }
                }

                float ao = 1f - ((float)occludedHits / SampleCount);
                ao = Mathf.Clamp01(Mathf.Pow(ao, AoContrast));
                colors[i] = new Color(ao, ao, ao, 1f);
            }

            // Clone source mesh and persist the baked Vertex Colors as a standalone .asset file
            Mesh bakedMesh = Object.Instantiate(sourceMesh);
            bakedMesh.name = sourceMesh.name + "_VertexAO";
            bakedMesh.colors = colors;

            AssetDatabase.CreateAsset(bakedMesh, savePath);
            AssetDatabase.SaveAssets();

            meshFilter.sharedMesh = bakedMesh;
            EditorUtility.SetDirty(meshFilter);

            Debug.Log($"[VertexAOBaker] Successfully baked Vertex Color AO for '{sourceMesh.name}' ({vertices.Length} vertices) to '{savePath}'.");
        }
        finally
        {
            EditorUtility.ClearProgressBar();
            if (addedTempCollider && collider != null)
            {
                Object.DestroyImmediate(collider);
            }
        }
    }
}