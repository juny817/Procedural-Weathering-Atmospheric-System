using UnityEngine;

[ExecuteAlways]
public class GlobalWeatherManager : MonoBehaviour
{
    public static GlobalWeatherManager Instance { get; private set; }

    [Header("Compute Shader & VRAM Resources")]
    [SerializeField] private ComputeShader erosionComputeShader;
    [SerializeField] private int mapResolution = 512;
    [SerializeField] private int threadGroupsPerFrame = 16; // 16 * 64 = 1024 droplets per frame

    [Header("Global Weather Parameters")]
    [Range(0f, 1f)] public float rainIntensity = 0f;
    public bool enableErosion = false;
    [Range(0f, 0.5f)] public float maxDisplacementDepth = 0.15f;

    [Header("Hydraulic Erosion Physics Constants")]
    [Range(0.01f, 0.5f)] public float inertia = 0.05f;
    [Range(1f, 10f)] public float sedimentCapacity = 4.0f;
    [Range(0.001f, 0.05f)] public float minCapacity = 0.01f;
    [Range(0.1f, 0.9f)] public float erosionSpeed = 0.3f;
    [Range(0.1f, 0.9f)] public float depositionSpeed = 0.3f;
    [Range(0.01f, 0.2f)] public float evaporationRate = 0.05f;

    [Header("Winter Weather Settings")]
    [Range(0f, 1f)] public float globalSnowCoverage = 0f;
    [Range(0f, 0.5f)] public float globalSnowThickness = 0f;

    [Header("Wind Settings")]
    [Tooltip("The horizontal direction of the wind (e.g., 1,0 represents blowing along the X-axis).")]
    public Vector2 windDirectionXZ = new Vector2(1, 0);
    [Tooltip("Wind strength: 0 indicates vertical snowfall; the higher the value, the more sloping the snow line.")]
    [Range(0f, 5f)] public float windStrength = 0f;

    [Header("Wet Settings")]
    [Range(0f, 1f)] public float globalWetness = 0f;

    [Header("Rust Settings")]
    [Range(-1f, 1f)] public float globalRustSpread = -1f;
    [Range(0f, 0.05f)] public float globalRustThickness = 0f;

    [Header("Other Settings")]
    public bool useVertexAO = false;

    private RenderTexture _erosionHeightMap;
    private int _kernelIndex = -1;

    // Cache Shader property IDs
    private readonly int _snowCoverageID = Shader.PropertyToID("_SnowCoverage");
    private readonly int _snowThicknessID = Shader.PropertyToID("_SnowThickness");
    private readonly int _wetnessID = Shader.PropertyToID("_Wetness");
    private readonly int _rustSpreadID = Shader.PropertyToID("_RustSpread");
    private readonly int _rustThicknessID = Shader.PropertyToID("_RustThickness");
    private readonly int _windDirectionID = Shader.PropertyToID("_WindDirection");
    private const string KeywordVertexAO = "_USEVERTEXAO";

    private static readonly int ErosionHeightMapID = Shader.PropertyToID("_ErosionHeightMap");
    private static readonly int MaxDisplacementID = Shader.PropertyToID("_MaxDisplacementDepth");
    private static readonly int RainIntensityID = Shader.PropertyToID("_RainIntensity");

    // State caching to prevent redundant GPU data submissions per frame
    private float _lastSnowCoverage = -1f;
    private float _lastSnowThickness = -1f;
    private Vector2 _lastWindDirection = Vector2.zero;
    private float _lastWindStrength = -1f;
    private float _lastWetness = -1f;
    private float _lastRustSpread = -1f;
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
        if (windDirectionXZ.sqrMagnitude < 0.001f)
        {
            windDirectionXZ = Vector2.right;
        }
        windDirectionXZ.Normalize();
    }

    private void Update()
    {
        Shader.SetGlobalFloat(RainIntensityID, rainIntensity);
        Shader.SetGlobalFloat(MaxDisplacementID, enableErosion ? maxDisplacementDepth : 0f);

        // Execute GPGPU erosion simulation strictly during Play Mode when parameters are valid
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
    }

    private void ReleaseErosionTexture()
    {
        if (_erosionHeightMap != null)
        {
            _erosionHeightMap.Release();
            _erosionHeightMap = null;
        }
    }

    private bool EnsureErosionResourcesValid()
    {
        if (erosionComputeShader == null)
        {
            return false;
        }

        if (!erosionComputeShader.HasKernel("CSMain"))
        {
            Debug.LogError("HydraulicErosion.compute does not contain a compiled 'CSMain' kernel. Check the shader Inspector for HLSL syntax errors.");
            return false;
        }

        if (_kernelIndex < 0)
        {
            _kernelIndex = erosionComputeShader.FindKernel("CSMain");
        }

        if (_erosionHeightMap == null || !_erosionHeightMap.IsCreated())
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
        erosionComputeShader.SetInt("_MapResolution", mapResolution);
        erosionComputeShader.SetInt("_MaxLifetime", 30);
        erosionComputeShader.SetFloat("_Inertia", inertia);
        erosionComputeShader.SetFloat("_SedimentCapacity", sedimentCapacity * rainIntensity);
        erosionComputeShader.SetFloat("_MinCapacity", minCapacity);
        erosionComputeShader.SetFloat("_ErosionSpeed", erosionSpeed);
        erosionComputeShader.SetFloat("_DepositionSpeed", depositionSpeed);
        erosionComputeShader.SetFloat("_EvaporationRate", evaporationRate);
        erosionComputeShader.SetFloat("_Gravity", 4.0f);
        erosionComputeShader.SetFloat("_FrameSeed", Time.time);

        erosionComputeShader.Dispatch(_kernelIndex, threadGroupsPerFrame, 1, 1);
    }

    private bool HasWeatherChanged()
    {
        return globalSnowCoverage != _lastSnowCoverage ||
               globalSnowThickness != _lastSnowThickness ||
               windDirectionXZ != _lastWindDirection ||
               windStrength != _lastWindStrength ||
               globalWetness != _lastWetness ||
               globalRustSpread != _lastRustSpread ||
               globalRustThickness != _lastRustThickness ||
               useVertexAO != _lastUseVertexAO;
    }

    private void UpdateCache()
    {
        _lastSnowCoverage = globalSnowCoverage;
        _lastSnowThickness = globalSnowThickness;
        _lastWindDirection = windDirectionXZ;
        _lastWindStrength = windStrength;
        _lastWetness = globalWetness;
        _lastRustSpread = globalRustSpread;
        _lastRustThickness = globalRustThickness;
        _lastUseVertexAO = useVertexAO;
    }

    private void UpdateWeather()
    {
        float safeSnowThickness = Mathf.Clamp(globalSnowThickness, 0f, 0.5f);
        float safeRustThickness = Mathf.Clamp(globalRustThickness, 0f, 0.05f);

        Vector3 finalSnowDirection = Vector3.up + new Vector3(windDirectionXZ.x, 0f, windDirectionXZ.y) * windStrength;
        finalSnowDirection.Normalize();

        Shader.SetGlobalFloat(_snowCoverageID, globalSnowCoverage);
        Shader.SetGlobalFloat(_snowThicknessID, safeSnowThickness);
        Shader.SetGlobalVector(_windDirectionID, finalSnowDirection);

        Shader.SetGlobalFloat(_wetnessID, globalWetness);

        Shader.SetGlobalFloat(_rustSpreadID, globalRustSpread);
        Shader.SetGlobalFloat(_rustThicknessID, safeRustThickness);

        if (useVertexAO)
        {
            Shader.EnableKeyword(KeywordVertexAO);
        }
        else
        {
            Shader.DisableKeyword(KeywordVertexAO);
        }
    }

    private void InitializeErosionRenderTexture()
    {
        ReleaseErosionTexture();

        _erosionHeightMap = new RenderTexture(mapResolution, mapResolution, 0, RenderTextureFormat.RFloat)
        {
            enableRandomWrite = true,
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Bilinear
        };

        _erosionHeightMap.Create();

        RenderTexture.active = _erosionHeightMap;
        GL.Clear(false, true, Color.black);
        RenderTexture.active = null;

        if (erosionComputeShader != null && erosionComputeShader.HasKernel("CSMain"))
        {
            _kernelIndex = erosionComputeShader.FindKernel("CSMain");
        }

        Shader.SetGlobalTexture(ErosionHeightMapID, _erosionHeightMap);
    }

    public void ResetWeatherAndErosion()
    {
        rainIntensity = 0f;
        globalSnowCoverage = 0f;
        enableErosion = false;

        if (_erosionHeightMap != null && _erosionHeightMap.IsCreated())
        {
            RenderTexture.active = _erosionHeightMap;
            GL.Clear(false, true, Color.black);
            RenderTexture.active = null;
        }
    }
}