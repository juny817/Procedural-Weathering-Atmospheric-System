using UnityEngine;

/// <summary>
/// Spawns a deterministic 1,000-mesh grid inside camera frustum for controlled
/// PT-01 through PT-04 SRP Batcher and GPGPU scalability benchmarks.
/// </summary>
public class WeatheringBenchmarkSpawner : MonoBehaviour
{
    [Header("Grid Configuration (Rows x Columns = 1,000)")]
    [SerializeField] private Mesh targetMesh;
    [SerializeField] private int rows = 25;
    [SerializeField] private int columns = 40;
    [SerializeField] private float spacing = 1.6f;
    [Header("Mesh Transform Override (Compensates for 100x FBX / Z-Up Assets)")]
    [SerializeField] private Vector3 meshScale = new Vector3(100f, 100f, 100f);
    [SerializeField] private Vector3 meshRotationEuler = new Vector3(-90f, 0f, 0f);

    [Header("Material Sets (Must Have Equal Count, GPU Instancing Disabled)")]
    [SerializeField] private Material[] urpLitBaselineMaterials;
    [SerializeField] private Material[] weatheringMaterials;

    [Header("Active Benchmark Mode")]
    [Tooltip("True = PT-01 (Standard URP Lit Baseline); False = PT-02..PT-04 (MasterWeatheringShader).")]
    [SerializeField] private bool useBaselineMaterials = false;

    private MeshRenderer[] _spawnedRenderers;

    private void Awake()
    {
        // Enforce uncapped frame rate for accurate CPU/GPU frame time measurement
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = -1;
    }

    private void Start()
    {
        SpawnGrid();
    }

    /// <summary>
    /// Instantiates the non-static mesh array with round-robin heterogeneous material assignment.
    /// </summary>
    private void SpawnGrid()
    {
        Material[] activeSet = useBaselineMaterials ? urpLitBaselineMaterials : weatheringMaterials;
        if (targetMesh == null || activeSet == null || activeSet.Length == 0)
        {
            Debug.LogError("[WeatheringBenchmarkSpawner] Assign targetMesh and both material arrays before running.");
            return;
        }

        int totalCount = rows * columns;
        _spawnedRenderers = new MeshRenderer[totalCount];

        float halfWidth = (columns - 1) * spacing * 0.5f;
        float halfDepth = (rows - 1) * spacing * 0.5f;

        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < columns; c++)
            {
                int index = r * columns + c;
                GameObject instance = new GameObject($"BenchObj_{index:D4}");
                instance.isStatic = false;
                instance.transform.SetParent(transform, false);
                instance.transform.localRotation = Quaternion.Euler(meshRotationEuler);
                instance.transform.localScale = meshScale;
                instance.transform.localPosition = new Vector3(
                    c * spacing - halfWidth,
                    0f,
                    r * spacing - halfDepth);

                MeshFilter mf = instance.AddComponent<MeshFilter>();
                mf.sharedMesh = targetMesh;

                MeshRenderer mr = instance.AddComponent<MeshRenderer>();
                // Assign via sharedMaterial to prevent silent runtime material cloning
                mr.sharedMaterial = activeSet[index % activeSet.Length];
                _spawnedRenderers[index] = mr;
            }
        }
    }
}