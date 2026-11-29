using UnityEngine;

[ExecuteAlways]
public class GlobalWeatherManager : MonoBehaviour
{
    public static GlobalWeatherManager Instance { get; private set; }

    [Header("Compute Shader & VRAM Resources")]
    [SerializeField] private ComputeShader erosionComputeShader;
    [SerializeField] private int mapResolution = 512;
    [SerializeField] private int threadGroupsPerFrame = 16; // 16 * 64 = 1024 droplets per frame

    [Header("Rain & Erosion Settings")]
    [Tooltip("Controls active raindrop density/visibility and hydraulic erosion intensity.")]
    [Range(0f, 1f)] public float rainIntensity = 0f;
    public bool enableErosion = false;
    [Range(0f, 0.01f)] public float maxDisplacementDepth = 0.003f;

    [Header("Hydraulic Erosion Physics Constants")]
    [Range(0.01f, 0.5f)] public float inertia = 0.05f;
    [Range(1f, 10f)] public float sedimentCapacity = 4.0f;
    [Range(0.001f, 0.05f)] public float minCapacity = 0.01f;
    [Range(0.1f, 0.9f)] public float erosionSpeed = 0.3f;
    [Range(0.1f, 0.9f)] public float depositionSpeed = 0.3f;
    [Range(0.01f, 0.2f)] public float evaporationRate = 0.05f;

    [Header("Wetness Settings")]
    [Tooltip("Controls surface albedo darkening and wet-film specular smoothness independently of active rain.")]
    [Range(0f, 1f)] public float globalWetness = 0f;

    [Header("Winter Weather Settings")]
    [Range(0f, 1f)] public float globalSnowCoverage = 0f;
    [Range(0f, 0.03f)] public float globalSnowThickness = 0f;

    [Header("Wind Settings")]
    [Tooltip("Horizontal wind direction on the XZ plane (e.g., (1, 0) blows along +X).")]
    public Vector2 windDirectionXZ = new Vector2(1f, 0f);
    [Tooltip("Wind strength: 0 indicates vertical precipitation; higher values tilt snow and rain exposure.")]
    [Range(0f, 5f)] public float windStrength = 0f;

    [Header("Rust Settings")]
    [Range(-1f, 1f)] public float globalRustSpread = -1f;
    [Range(0f, 0.005f)] public float globalRustThickness = 0f;

    [Header("Other Settings")]
    public bool useVertexAO = false;

    private RenderTexture _erosionHeightMap;
    private int _kernelIndex = -1;

    // Cached global shader property IDs shared across all weathering materials
    private static readonly int RainIntensityID = Shader.PropertyToID("_RainIntensity");
    private static readonly int WetnessID = Shader.PropertyToID("_Wetness");
    private static readonly int SnowCoverageID = Shader.PropertyToID("_SnowCoverage");
    private static readonly int SnowThicknessID = Shader.PropertyToID("_SnowThickness");
    private static readonly int RustSpreadID = Shader.PropertyToID("_RustSpread");
    private static readonly int RustThicknessID = Shader.PropertyToID("_RustThickness");
    private static readonly int WindDirectionID = Shader.PropertyToID("_WindDirection");
    private static readonly int UseVertexAOID = Shader.PropertyToID("_UseVertexAO");
    private static readonly int ErosionHeightMapID = Shader.PropertyToID("_ErosionHeightMap");
    private static readonly int ErosionTexelSizeID = Shader.PropertyToID("_ErosionHeightMap_TexelSize");
    private static readonly int MaxDisplacementID = Shader.PropertyToID("_MaxDisplacementDepth");

    // Cached Compute Shader uniform IDs to eliminate per-frame string hashing
    private static readonly int MapResolutionID = Shader.PropertyToID("_MapResolution");
    private static readonly int MaxLifetimeID = Shader.PropertyToID("_MaxLifetime");
    private static readonly int InertiaID = Shader.PropertyToID("_Inertia");
    private static readonly int SedimentCapacityID = Shader.PropertyToID("_SedimentCapacity");
    private static readonly int MinCapacityID = Shader.PropertyToID("_MinCapacity");
    private static readonly int ErosionSpeedID = Shader.PropertyToID("_ErosionSpeed");
    private static readonly int DepositionSpeedID = Shader.PropertyToID("_DepositionSpeed");
    private static readonly int EvaporationRateID = Shader.PropertyToID("_EvaporationRate");
    private static readonly int GravityID = Shader.PropertyToID("_Gravity");
    private static readonly int FrameSeedID = Shader.PropertyToID("_FrameSeed");

    // State cache to prevent redundant GPU uniform submissions on unchanged frames
    private float _lastRainIntensity = -1f;
    private bool _lastEnableErosion = true;
    private float _lastMaxDisplacementDepth = -1f;
    private float _lastWetness = -1f;
    private float _lastSnowCoverage = -1f;
    private float _lastSnowThickness = -1f;
    private Vector2 _lastWindDirection = Vector2.zero;
    private float _lastWindStrength = -1f;
    private float _lastRustSpread = -2f;
    private float _lastRustThickness = -1f;
    private bool _lastUseVertexAO = true;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            if (Application.isPlaying)
            {
                Destroy(gameObject);
            }
            return;
        }
        Instance = this;
    }

    private void OnEnable()
    {
        Instance = this;
        InitializeErosionRenderTexture();
        UpdateWeather();
        UpdateCache();
    }

    private void OnValidate()
    {
        // Enforce power-of-two resolution required by bitmask coordinate wrapping in HydraulicErosion.compute
        mapResolution = Mathf.Clamp(Mathf.ClosestPowerOfTwo(Mathf.Max(64, mapResolution)), 64, 2048);
        threadGroupsPerFrame = Mathf.Clamp(threadGroupsPerFrame, 1, 128);
        _kernelIndex = -1;

        if (windDirectionXZ.sqrMagnitude < 0.001f)
        {
            windDirectionXZ = Vector2.right;
        }
        windDirectionXZ.Normalize();
    }

    private void Update()
    {
        // Dispatch GPGPU hydraulic erosion strictly during Play Mode when active rain is falling
        if (Application.isPlaying && rainIntensity > 0f && enableErosion)
        {
            DispatchHydraulicErosion();
        }

        if (HasWeatherChanged())
        {
            UpdateWeather();
            UpdateCache();
        }
    }

    private void OnDisable()
    {
        ReleaseErosionTexture();
    }

    private void OnDestroy()
    {
        ReleaseErosionTexture();
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void ReleaseErosionTexture()
    {
        if (_erosionHeightMap != null)
        {
            // Unbind global texture reference before destroying the RenderTexture to avoid dangling GPU handles
            Shader.SetGlobalTexture(ErosionHeightMapID, Texture2D.blackTexture);

            _erosionHeightMap.Release();
            if (Application.isPlaying)
            {
                Destroy(_erosionHeightMap);
            }
            else
            {
                DestroyImmediate(_erosionHeightMap);
            }
            _erosionHeightMap = null;
        }
    }

    private static void ClearRenderTexture(RenderTexture target)
    {
        if (target == null || !target.IsCreated())
        {
            return;
        }

        // Preserve and restore the previously active RenderTexture to avoid corrupting external render passes
        RenderTexture previousActive = RenderTexture.active;
        RenderTexture.active = target;
        GL.Clear(false, true, Color.black);
        RenderTexture.active = previousActive;
    }

    private bool EnsureErosionResourcesValid()
    {
        if (erosionComputeShader == null)
        {
            return false;
        }

        if (!erosionComputeShader.HasKernel("CSMain"))
        {
            Debug.LogError("HydraulicErosion.compute does not contain a compiled 'CSMain' kernel.");
            return false;
        }

        if (_kernelIndex < 0)
        {
            _kernelIndex = erosionComputeShader.FindKernel("CSMain");
        }

        // Recreate RenderTexture if uninitialized or if mapResolution changed in the Inspector
        if (_erosionHeightMap == null || !_erosionHeightMap.IsCreated() || _erosionHeightMap.width != mapResolution)
        {
            InitializeErosionRenderTexture();
        }

        return _erosionHeightMap != null && _kernelIndex >= 0;
    }

    private void DispatchHydraulicErosion()
    {
        if (!EnsureErosionResourcesValid())
        {
            return;
        }

        erosionComputeShader.SetTexture(_kernelIndex, ErosionHeightMapID, _erosionHeightMap);
        erosionComputeShader.SetInt(MapResolutionID, mapResolution);
        erosionComputeShader.SetInt(MaxLifetimeID, 80);
        erosionComputeShader.SetFloat(InertiaID, inertia);
        // Scale sediment transport capacity by active rainfall intensity rather than static surface wetness
        erosionComputeShader.SetFloat(SedimentCapacityID, sedimentCapacity * rainIntensity);
        erosionComputeShader.SetFloat(MinCapacityID, minCapacity);
        erosionComputeShader.SetFloat(ErosionSpeedID, erosionSpeed);
        erosionComputeShader.SetFloat(DepositionSpeedID, depositionSpeed);
        erosionComputeShader.SetFloat(EvaporationRateID, evaporationRate);
        erosionComputeShader.SetFloat(GravityID, 4.0f);
        erosionComputeShader.SetFloat(FrameSeedID, Time.time);

        erosionComputeShader.Dispatch(_kernelIndex, threadGroupsPerFrame, 1, 1);
    }

    private bool HasWeatherChanged()
    {
        return rainIntensity != _lastRainIntensity ||
               enableErosion != _lastEnableErosion ||
               maxDisplacementDepth != _lastMaxDisplacementDepth ||
               globalWetness != _lastWetness ||
               globalSnowCoverage != _lastSnowCoverage ||
               globalSnowThickness != _lastSnowThickness ||
               windDirectionXZ != _lastWindDirection ||
               windStrength != _lastWindStrength ||
               globalRustSpread != _lastRustSpread ||
               globalRustThickness != _lastRustThickness ||
               useVertexAO != _lastUseVertexAO;
    }

    private void UpdateCache()
    {
        _lastRainIntensity = rainIntensity;
        _lastEnableErosion = enableErosion;
        _lastMaxDisplacementDepth = maxDisplacementDepth;
        _lastWetness = globalWetness;
        _lastSnowCoverage = globalSnowCoverage;
        _lastSnowThickness = globalSnowThickness;
        _lastWindDirection = windDirectionXZ;
        _lastWindStrength = windStrength;
        _lastRustSpread = globalRustSpread;
        _lastRustThickness = globalRustThickness;
        _lastUseVertexAO = useVertexAO;
    }

    private void UpdateWeather()
    {
        float safeMaxDisplacement = Mathf.Clamp(maxDisplacementDepth, 0f, 0.01f);
        float safeSnowThickness = Mathf.Clamp(globalSnowThickness, 0f, 0.03f);
        float safeRustThickness = Mathf.Clamp(globalRustThickness, 0f, 0.005f);

        Vector3 finalPrecipitationDir = Vector3.up + new Vector3(windDirectionXZ.x, 0f, windDirectionXZ.y) * windStrength;
        finalPrecipitationDir.Normalize();

        Shader.SetGlobalFloat(RainIntensityID, rainIntensity);
        Shader.SetGlobalFloat(MaxDisplacementID, enableErosion ? safeMaxDisplacement : 0f);
        Shader.SetGlobalFloat(WetnessID, globalWetness);

        Shader.SetGlobalFloat(SnowCoverageID, globalSnowCoverage);
        Shader.SetGlobalFloat(SnowThicknessID, safeSnowThickness);
        Shader.SetGlobalVector(WindDirectionID, finalPrecipitationDir);

        Shader.SetGlobalFloat(RustSpreadID, globalRustSpread);
        Shader.SetGlobalFloat(RustThicknessID, safeRustThickness);

        // Broadcast Vertex AO toggle as a global scalar (0.0 = disabled, 1.0 = enabled) to prevent shader variant doubling
        Shader.SetGlobalFloat(UseVertexAOID, useVertexAO ? 1f : 0f);
    }

    private void InitializeErosionRenderTexture()
    {
        ReleaseErosionTexture();

        mapResolution = Mathf.Clamp(Mathf.ClosestPowerOfTwo(Mathf.Max(64, mapResolution)), 64, 2048);

        _erosionHeightMap = new RenderTexture(mapResolution, mapResolution, 0, RenderTextureFormat.RFloat)
        {
            enableRandomWrite = true,
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Bilinear
        };

        _erosionHeightMap.Create();
        ClearRenderTexture(_erosionHeightMap);

        if (erosionComputeShader != null && erosionComputeShader.HasKernel("CSMain"))
        {
            _kernelIndex = erosionComputeShader.FindKernel("CSMain");
        }

        Shader.SetGlobalTexture(ErosionHeightMapID, _erosionHeightMap);
        // Explicitly broadcast texel dimensions so global-texture shaders never read a zeroed _TexelSize vector
        float invRes = 1f / mapResolution;
        Shader.SetGlobalVector(ErosionTexelSizeID, new Vector4(invRes, invRes, mapResolution, mapResolution));
    }

    public void ResetWeatherAndErosion()
    {
        rainIntensity = 0f;
        enableErosion = false;
        globalWetness = 0f;
        globalSnowCoverage = 0f;
        globalSnowThickness = 0f;
        globalRustSpread = -1f;
        globalRustThickness = 0f;

        ClearRenderTexture(_erosionHeightMap);
        UpdateWeather();
        UpdateCache();
    }
}