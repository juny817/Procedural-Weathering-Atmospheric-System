using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

#if UNITY_EDITOR
using UnityEditor;
#endif

[ExecuteAlways]
public class GlobalWeatherManager : MonoBehaviour
{
    public static GlobalWeatherManager Instance { get; private set; }

    public enum ErosionSimulationMode
    {
        RealTimeOnly,
        PreCookedStatic,
        PreCookedHybrid
    }

    #region Inspector Parameters
    [Header("Compute Shader & VRAM Resources")]
    [SerializeField] private ComputeShader erosionComputeShader;
    [Tooltip("Controls groove sharpness. Higher (1024) fills more slowly; lower (256) looks chunkier but fills faster.")]
    [SerializeField] private int mapResolution = 512;
    [Tooltip("Controls simulation speed & GPU cost without altering groove physics (16 * 64 = 1024 droplets/frame).")]
    [SerializeField] private int threadGroupsPerFrame = 16;

    [Header("Pre-Cook / Baking Settings")]
    [SerializeField] private ErosionSimulationMode erosionMode = ErosionSimulationMode.RealTimeOnly;
    [SerializeField] private Texture2D preCookedHeightMap;
    [Range(10, 5000)]
    [SerializeField] private int preCookIterations = 2000;
    [SerializeField] private int preCookSeed = 1337;
    [Range(0.1f, 1.0f)]
    [SerializeField] private float preCookRainIntensity = 0.9f;
    [SerializeField] private string preCookSaveFolder = "Assets/Textures/BakedErosion";

    [Header("Rain & Erosion Settings")]
    [Tooltip("Higher = storm-level runoff carves deeply and rapidly; Lower = softens erosion.")]
    [Range(0f, 1f)] public float rainIntensity = 0f;
    [Tooltip("Enables real-time GPGPU erosion dispatch in RealTimeOnly and PreCookedHybrid modes.")]
    public bool enableErosion = false;
    [Tooltip("Sets actual 3D vertex indentation depth in world-space meters.")]
    [Range(0f, 0.1f)] public float maxDisplacementDepth = 0.003f;

    [Header("Runtime Stop & Completion Diagnostics")]
    [Tooltip("Automatically stops real-time erosion dispatch after this many frames (0 = unlimited).")]
    [Min(0)][SerializeField] private int maxRuntimeIterations = 3000;
    [Tooltip("Performs a one-time scene scan on stop to list affected renderers. Disable during Profiler benchmarks.")]
    [SerializeField] private bool logAffectedSceneObjects = true;
    [SerializeField] private string weatheringShaderName = "Shader Graphs/MasterWeatheringShader";

    [Header("Hydraulic Erosion Physics Constants")]
    [Tooltip("Maximum simulation steps per droplet. Higher values carve longer channels at higher GPU cost.")]
    [Range(16, 128)] public int maxLifetime = 80;
    [Tooltip("Downhill gravitational acceleration scaling flow speed and sediment capacity.")]
    [Range(1f, 12f)] public float gravity = 4.0f;
    [Tooltip("Maximum depth carved per step. Keep at 0.004 for realistic rills; raise up to 0.02 for extreme stress tests.")]
    [Range(0.001f, 0.02f)] public float maxStepErosion = 0.004f;
    [Tooltip("Lower = droplets snap tightly to micro-bumps; Higher = smoother, sweeping channels.")]
    [Range(0.01f, 0.5f)] public float inertia = 0.18f;
    [Tooltip("Higher = deeper, longer trenches; Lower = saturate earlier for shorter, gentler grooves.")]
    [Range(1f, 100f)] public float sedimentCapacity = 4.0f;
    [Tooltip("Higher = force carving even on flat slopes; Lower = encourage deposition and soft alluvial smoothing.")]
    [Range(0.001f, 0.3f)] public float minCapacity = 0.01f;
    [Tooltip("Higher = dig steeper grooves toward the 0.95 bedrock limit faster; Lower = sculpt more gradually.")]
    [Range(0.1f, 3.0f)] public float erosionSpeed = 0.3f;
    [Tooltip("Higher = smooth and soften groove beds; Lower = leave sharper, rawer cuts.")]
    [Range(0.1f, 2.0f)] public float depositionSpeed = 0.3f;
    [Tooltip("Controls droplet water decay and rill termination length.")]
    [Range(0.01f, 1.0f)] public float evaporationRate = 0.1f;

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
    [Range(0f, 1f)] public float globalRustSpread = 0f;
    [Range(0f, 0.005f)] public float globalRustThickness = 0f;

    [Header("Other Settings")]
    public bool useVertexAO = false;
    #endregion

    #region Private Variables
    private RenderTexture _erosionHeightMap;
    private RenderTexture _microTopographyRT;
    private int _kernelIndex = -1;
    private int _initTopographyKernel = -1;
    private bool _pipelineDirty = false;

    // Runtime erosion session tracking for completion logging
    private int _runtimeIterationCount = 0;
    private bool _isErosionSessionActive = false;
    private readonly Stopwatch _wallClockWatch = new Stopwatch();
    private readonly Stopwatch _cpuDispatchWatch = new Stopwatch();
    #endregion

    #region Cache Properties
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
    private static readonly int FrameCountID = Shader.PropertyToID("_FrameCount");
    private static readonly int InertiaID = Shader.PropertyToID("_Inertia");
    private static readonly int SedimentCapacityID = Shader.PropertyToID("_SedimentCapacity");
    private static readonly int MinCapacityID = Shader.PropertyToID("_MinCapacity");
    private static readonly int ErosionSpeedID = Shader.PropertyToID("_ErosionSpeed");
    private static readonly int DepositionSpeedID = Shader.PropertyToID("_DepositionSpeed");
    private static readonly int EvaporationRateID = Shader.PropertyToID("_EvaporationRate");
    private static readonly int GravityID = Shader.PropertyToID("_Gravity");
    private static readonly int MicroTopographyWriteID = Shader.PropertyToID("_MicroTopographyWrite");
    private static readonly int MicroTopographyReadID = Shader.PropertyToID("_MicroTopographyRead");
    private static readonly int MaxStepErosionID = Shader.PropertyToID("_MaxStepErosion");

    private const int MaxWeatheringZones = 16;

    private static readonly int WeatheringZoneCountID = Shader.PropertyToID("_WeatheringZoneCount");
    private static readonly int WeatheringZoneInvMatricesID = Shader.PropertyToID("_WeatheringZoneInvMatrices");
    private static readonly int WeatheringZoneParamsID = Shader.PropertyToID("_WeatheringZoneParams");
    private static readonly int WeatheringZoneModesID = Shader.PropertyToID("_WeatheringZoneModes");

    // Pre-allocated fixed-length buffers prevent GC allocations and Unity's global array length lock bug
    private readonly Matrix4x4[] _zoneInvMatrices = new Matrix4x4[MaxWeatheringZones];
    private readonly Vector4[] _zoneParams = new Vector4[MaxWeatheringZones];
    private readonly Vector4[] _zoneModes = new Vector4[MaxWeatheringZones];

    // State cache to prevent redundant GPU uniform submissions on unchanged frames
    private ErosionSimulationMode _lastErosionMode;
    private Texture2D _lastPreCookedHeightMap;
    private int _lastMapResolution = -1;
    private float _lastRainIntensity = -1f;
    private float _lastMaxDisplacementDepth = -1f;
    private float _lastWetness = -1f;
    private float _lastSnowCoverage = -1f;
    private float _lastSnowThickness = -1f;
    private Vector2 _lastWindDirection = Vector2.zero;
    private float _lastWindStrength = -1f;
    private float _lastRustSpread = -2f;
    private float _lastRustThickness = -1f;
    private bool _lastUseVertexAO = true;
    private ComputeShader _lastErosionComputeShader;
    #endregion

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
        InitializeErosionPipeline();
        UploadWeatheringZones();
        UpdateWeather();
        UpdateCache();
    }

    private void OnValidate()
    {
        // Enforce power-of-two resolution required by bitmask coordinate wrapping in HydraulicErosion.compute
        mapResolution = Mathf.Clamp(Mathf.ClosestPowerOfTwo(Mathf.Max(64, mapResolution)), 64, 2048);
        threadGroupsPerFrame = Mathf.Clamp(threadGroupsPerFrame, 1, 128);
        preCookIterations = Mathf.Clamp(preCookIterations, 10, 5000);

        if (windDirectionXZ.sqrMagnitude < 0.001f)
        {
            windDirectionXZ = Vector2.right;
        }
        windDirectionXZ.Normalize();

        // Mark pipeline dirty ONLY when structural GPU resources or mode change;
        // toggling enableErosion or adjusting weather sliders must preserve the accumulated heightmap
        if (HasPipelineConfigChanged())
        {
            _kernelIndex = -1;
            _initTopographyKernel = -1;
            _pipelineDirty = true;
        }

        if (isActiveAndEnabled)
        {
            UpdateWeather();
            if (erosionMode == ErosionSimulationMode.PreCookedStatic)
            {
                BroadcastGlobalErosionTexture(preCookedHeightMap);
            }
        }
    }

    private void Update()
    {
        if (_pipelineDirty || HasPipelineConfigChanged())
        {
            _pipelineDirty = false;
            InitializeErosionPipeline();
            UpdateWeather();
            UpdateCache();
        }

        UploadWeatheringZones();

        // Dispatch GPGPU hydraulic erosion strictly during Play Mode for RealTimeOnly and PreCookedHybrid modes
        if (ShouldDispatchRealtimeErosion())
        {
            if (!_isErosionSessionActive)
            {
                _isErosionSessionActive = true;
                // Resume stopwatch without resetting prior active time so pause/resume sessions accumulate accurately
                _wallClockWatch.Start();
            }

            _cpuDispatchWatch.Start();
            DispatchHydraulicErosion();
            _cpuDispatchWatch.Stop();

            _runtimeIterationCount++;

            if (maxRuntimeIterations > 0 && _runtimeIterationCount >= maxRuntimeIterations)
            {
                NotifyErosionDispatchStopped($"Reached Max Runtime Iterations: {maxRuntimeIterations}", waitForGpu: true);
            }
        }
        else if (_isErosionSessionActive)
        {
            // Triggered when user disables enableErosion or lowers rainIntensity to 0 during Play Mode
            NotifyErosionDispatchStopped("Stopped Manually (Disabled or Rain = 0)", waitForGpu: true);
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
        ReleaseMicroTopography();
    }

    private void OnDestroy()
    {
        ReleaseErosionTexture();
        ReleaseMicroTopography();
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private bool ShouldDispatchRealtimeErosion()
    {
        if (!Application.isPlaying || erosionMode == ErosionSimulationMode.PreCookedStatic)
        {
            return false;
        }

        if (maxRuntimeIterations > 0 && _runtimeIterationCount >= maxRuntimeIterations)
        {
            return false;
        }

        return enableErosion && rainIntensity > 0.001f;
    }

    private void InitializeErosionPipeline()
    {
        // Flush completion report before releasing or resetting active runtime RenderTextures
        if (_isErosionSessionActive)
        {
            NotifyErosionDispatchStopped($"Pipeline Reinitialized ({erosionMode})", waitForGpu: false);
        }

        ResetRuntimeErosionTracking();

        if (erosionMode == ErosionSimulationMode.PreCookedStatic)
        {
            // Release runtime UAV textures so PreCookedStatic incurs zero Compute Shader and RT overhead
            ReleaseErosionTexture();
            ReleaseMicroTopography();
            BroadcastGlobalErosionTexture(preCookedHeightMap);
            return;
        }

        InitializeErosionRenderTexture();

        if (_erosionHeightMap == null)
        {
            BroadcastGlobalErosionTexture(null);
            return;
        }

        if (erosionMode == ErosionSimulationMode.PreCookedHybrid && preCookedHeightMap != null)
        {
            // Seed the runtime UAV heightmap with the baked baseline so live rain continues from it
            Graphics.Blit(preCookedHeightMap, _erosionHeightMap);
        }
        else
        {
            ClearRenderTexture(_erosionHeightMap);
        }

        BroadcastGlobalErosionTexture(_erosionHeightMap);
    }

    private static void BroadcastGlobalErosionTexture(Texture targetTex)
    {
        Texture safeTex = targetTex != null ? targetTex : Texture2D.blackTexture;
        int width = Mathf.Max(1, safeTex.width);
        int height = Mathf.Max(1, safeTex.height);

        Shader.SetGlobalTexture(ErosionHeightMapID, safeTex);
        // Explicitly broadcast texel dimensions matching the bound texture for accurate triplanar groove normals
        Shader.SetGlobalVector(ErosionTexelSizeID, new Vector4(1f / width, 1f / height, width, height));
    }

    private void ReleaseErosionTexture()
    {
        if (_erosionHeightMap != null)
        {
            // Unbind global texture reference before destroying the RenderTexture to avoid dangling GPU handles
            BroadcastGlobalErosionTexture(null);

            _erosionHeightMap.Release();
            DestroyObjectSafe(_erosionHeightMap);
            _erosionHeightMap = null;
        }
    }

    private void ReleaseMicroTopography()
    {
        if (_microTopographyRT != null)
        {
            _microTopographyRT.Release();
            DestroyObjectSafe(_microTopographyRT);
            _microTopographyRT = null;
        }
    }

    private static void DestroyObjectSafe(Object obj)
    {
        if (obj == null)
        {
            return;
        }

        if (Application.isPlaying)
        {
            Destroy(obj);
        }
        else
        {
            DestroyImmediate(obj);
        }
    }

    private static void ClearRenderTexture(RenderTexture target)
    {
        if (target == null || !target.IsCreated())
        {
            return;
        }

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
            Debug.LogError("[GlobalWeatherManager] HydraulicErosion.compute does not contain a compiled 'CSMain' kernel.");
            return false;
        }

        if (_kernelIndex < 0)
        {
            _kernelIndex = erosionComputeShader.FindKernel("CSMain");
        }

        bool heightMapInvalid = _erosionHeightMap == null || !_erosionHeightMap.IsCreated() || _erosionHeightMap.width != mapResolution;
        bool topoInvalid = _microTopographyRT == null || !_microTopographyRT.IsCreated() || _microTopographyRT.width != mapResolution;

        if (heightMapInvalid || topoInvalid)
        {
            InitializeErosionPipeline();
        }

        return _erosionHeightMap != null && _microTopographyRT != null && _kernelIndex >= 0;
    }

    private void ApplyErosionUniforms(float effectiveRainIntensity)
    {
        erosionComputeShader.SetInt(MapResolutionID, mapResolution);
        erosionComputeShader.SetInt(MaxLifetimeID, Mathf.Clamp(maxLifetime, 16, 128));
        erosionComputeShader.SetFloat(InertiaID, inertia);
        // Scale sediment transport capacity by rainfall intensity rather than static surface wetness
        erosionComputeShader.SetFloat(SedimentCapacityID, sedimentCapacity * effectiveRainIntensity);
        erosionComputeShader.SetFloat(MinCapacityID, minCapacity);
        erosionComputeShader.SetFloat(ErosionSpeedID, erosionSpeed);
        erosionComputeShader.SetFloat(DepositionSpeedID, depositionSpeed);
        erosionComputeShader.SetFloat(EvaporationRateID, evaporationRate);
        erosionComputeShader.SetFloat(GravityID, gravity);
        erosionComputeShader.SetFloat(MaxStepErosionID, maxStepErosion);
    }

    private void DispatchHydraulicErosion()
    {
        if (!EnsureErosionResourcesValid())
        {
            return;
        }

        ApplyErosionUniforms(rainIntensity);

        erosionComputeShader.SetInt(FrameCountID, Time.frameCount);
        erosionComputeShader.SetTexture(_kernelIndex, ErosionHeightMapID, _erosionHeightMap);
        erosionComputeShader.SetTexture(_kernelIndex, MicroTopographyReadID, _microTopographyRT);

        erosionComputeShader.Dispatch(_kernelIndex, threadGroupsPerFrame, 1, 1);
    }

    private bool HasPipelineConfigChanged()
    {
        return erosionMode != _lastErosionMode ||
               preCookedHeightMap != _lastPreCookedHeightMap ||
               mapResolution != _lastMapResolution ||
               erosionComputeShader != _lastErosionComputeShader;
    }

    private bool HasWeatherChanged()
    {
        return rainIntensity != _lastRainIntensity ||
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
        _lastErosionMode = erosionMode;
        _lastPreCookedHeightMap = preCookedHeightMap;
        _lastMapResolution = mapResolution;
        _lastRainIntensity = rainIntensity;
        _lastMaxDisplacementDepth = maxDisplacementDepth;
        _lastWetness = globalWetness;
        _lastSnowCoverage = globalSnowCoverage;
        _lastSnowThickness = globalSnowThickness;
        _lastWindDirection = windDirectionXZ;
        _lastWindStrength = windStrength;
        _lastRustSpread = globalRustSpread;
        _lastRustThickness = globalRustThickness;
        _lastUseVertexAO = useVertexAO;
        _lastErosionComputeShader = erosionComputeShader;
    }

    private void UpdateWeather()
    {
        float safeMaxDisplacement = Mathf.Clamp(maxDisplacementDepth, 0f, 0.1f);
        float safeSnowThickness = Mathf.Clamp(globalSnowThickness, 0f, 0.03f);
        float safeRustThickness = Mathf.Clamp(globalRustThickness, 0f, 0.005f);

        Vector3 finalPrecipitationDir = Vector3.up + new Vector3(windDirectionXZ.x, 0f, windDirectionXZ.y) * windStrength;
        finalPrecipitationDir.Normalize();

        Shader.SetGlobalFloat(RainIntensityID, rainIntensity);
        // Always broadcast safeMaxDisplacement so PreCookedStatic and frozen heightmaps retain 3D vertex grooves
        Shader.SetGlobalFloat(MaxDisplacementID, safeMaxDisplacement);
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
            filterMode = FilterMode.Bilinear,
            name = "ErosionHeightMapRT"
        };
        _erosionHeightMap.Create();

        InitializeMicroTopography();

        if (erosionComputeShader != null && erosionComputeShader.HasKernel("CSMain"))
        {
            _kernelIndex = erosionComputeShader.FindKernel("CSMain");
        }
    }

    private void InitializeMicroTopography()
    {
        ReleaseMicroTopography();

        if (erosionComputeShader == null)
        {
            return;
        }

        if (!erosionComputeShader.HasKernel("InitTopography"))
        {
            Debug.LogError("[GlobalWeatherManager] HydraulicErosion.compute does not contain a compiled 'InitTopography' kernel.");
            return;
        }

        _microTopographyRT = new RenderTexture(mapResolution, mapResolution, 0, RenderTextureFormat.RFloat)
        {
            enableRandomWrite = true,
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Repeat,
            name = "MicroTopographyMap"
        };
        _microTopographyRT.Create();

        _initTopographyKernel = erosionComputeShader.FindKernel("InitTopography");
        erosionComputeShader.SetInt(MapResolutionID, mapResolution);
        erosionComputeShader.SetTexture(_initTopographyKernel, MicroTopographyWriteID, _microTopographyRT);

        int groups = Mathf.CeilToInt(mapResolution / 8f);
        erosionComputeShader.Dispatch(_initTopographyKernel, groups, groups, 1);
    }

    private void UploadWeatheringZones()
    {
        var zones = WeatheringZoneVolume.ActiveZones;
        int count = Mathf.Min(zones.Count, MaxWeatheringZones);

        if (zones.Count > MaxWeatheringZones)
        {
            Debug.LogWarning($"[GlobalWeatherManager] Active WeatheringZoneVolume count ({zones.Count}) " +
                $"exceeds limit ({MaxWeatheringZones}). Extra zones are ignored.");
        }

        for (int i = 0; i < count; i++)
        {
            if (zones[i] == null) continue;
            zones[i].GetShaderData(out _zoneInvMatrices[i], out _zoneParams[i], out _zoneModes[i]);
        }

        Shader.SetGlobalInt(WeatheringZoneCountID, count);
        Shader.SetGlobalMatrixArray(WeatheringZoneInvMatricesID, _zoneInvMatrices);
        Shader.SetGlobalVectorArray(WeatheringZoneParamsID, _zoneParams);
        Shader.SetGlobalVectorArray(WeatheringZoneModesID, _zoneModes);
    }

    public void ResetWeatherAndErosion()
    {
        rainIntensity = 0f;
        enableErosion = false;
        globalWetness = 0f;
        globalSnowCoverage = 0f;
        globalSnowThickness = 0f;
        globalRustSpread = 0f;
        globalRustThickness = 0f;

        ResetRuntimeErosionTracking();

        if (erosionMode == ErosionSimulationMode.PreCookedHybrid && preCookedHeightMap != null && _erosionHeightMap != null)
        {
            // Restore runtime UAV heightmap back to the pre-cooked baseline
            Graphics.Blit(preCookedHeightMap, _erosionHeightMap);
        }
        else
        {
            ClearRenderTexture(_erosionHeightMap);
        }

        UpdateWeather();
        UpdateCache();
    }

    /// <summary>
    /// Resets runtime iteration counters and diagnostic timers for a fresh erosion run.
    /// </summary>
    public void ResetRuntimeErosionTracking()
    {
        _runtimeIterationCount = 0;
        _isErosionSessionActive = false;
        _wallClockWatch.Reset();
        _cpuDispatchWatch.Reset();
    }

    /// <summary>
    /// Finalizes the active real-time erosion session and optionally enqueues a 1x1 (4-byte)
    /// AsyncGPUReadback barrier so completion time reflects actual GPU execution finish.
    /// </summary>
    private void NotifyErosionDispatchStopped(string stopReason, bool waitForGpu)
    {
        _isErosionSessionActive = false;

        int completedIterations = _runtimeIterationCount;
        int totalDroplets = completedIterations * threadGroupsPerFrame * 64;
        double cpuDispatchMs = _cpuDispatchWatch.Elapsed.TotalMilliseconds;
        string controllerName = gameObject.name;

        if (!waitForGpu || _erosionHeightMap == null || !_erosionHeightMap.IsCreated() || !SystemInfo.supportsAsyncGPUReadback)
        {
            _wallClockWatch.Stop();
            EmitCompletionLog(controllerName, stopReason, completedIterations, totalDroplets,
                _wallClockWatch.Elapsed.TotalSeconds, cpuDispatchMs, gpuConfirmed: false);
            return;
        }

        // Single-texel readback acts as a non-blocking GPU execution fence without stalling the main thread
        AsyncGPUReadback.Request(_erosionHeightMap, 0, 0, 1, 0, 1, 0, 1, TextureFormat.RFloat, request =>
        {
            double elapsedSeconds = _wallClockWatch.Elapsed.TotalSeconds;
            // Pause stopwatch only if erosion was not immediately re-enabled before GPU readback completed
            if (!_isErosionSessionActive)
            {
                _wallClockWatch.Stop();
            }

            if (request.hasError)
            {
                Debug.LogError($"[GlobalWeatherManager] GPU readback failed while confirming erosion stop on '{controllerName}'.");
                return;
            }

            EmitCompletionLog(controllerName, stopReason, completedIterations, totalDroplets,
                elapsedSeconds, cpuDispatchMs, gpuConfirmed: true);
        });
    }

    /// <summary>
    /// Formats and emits the completion report strictly after GPU synchronization (when enabled),
    /// ensuring the header timestamp and elapsed duration match actual execution completion.
    /// </summary>
    private void EmitCompletionLog(
        string controllerName,
        string stopReason,
        int iterations,
        int totalDroplets,
        double wallClockSeconds,
        double cpuDispatchMs,
        bool gpuConfirmed)
    {
        string affectedSummary = (logAffectedSceneObjects && this != null)
            ? CollectAffectedObjectNames()
            : "Skipped (diagnostic scan disabled)";

        Object contextObj = this != null ? this : null;

        // Capture wall-clock timestamp and Play Mode time at actual completion (post-GPU readback)
        string completedTimestamp = DateTime.Now.ToString("HH:mm:ss.fff");
        float playModeTime = Time.time;

        Debug.Log(
            $"[GlobalWeatherManager] Erosion Dispatch Stopped ({stopReason} | Completed at {completedTimestamp}, PlayTime: {playModeTime:F2}s, Elapsed: {wallClockSeconds:F3}s)\n" +
            $"Controller Obj: {controllerName} | Mode: {erosionMode} | GPU Confirmed: {gpuConfirmed}\n" +
            $"Iterations: {iterations} ({totalDroplets:N0} droplets) | Accumulated CPU Dispatch: {cpuDispatchMs:F3}ms\n" +
            $"Affected Scene Objects ({weatheringShaderName}): {affectedSummary}",
            contextObj
        );
    }

    /// <summary>
    /// Performs a one-time scene scan strictly upon stop using sharedMaterials to avoid material instancing leaks.
    /// </summary>
    private string CollectAffectedObjectNames()
    {
        Renderer[] renderers = FindObjectsByType<Renderer>(FindObjectsSortMode.None);
        List<string> affectedNames = new List<string>();

        for (int i = 0; i < renderers.Length; i++)
        {
            Material[] sharedMats = renderers[i].sharedMaterials;
            bool usesWeathering = false;

            for (int m = 0; m < sharedMats.Length; m++)
            {
                if (sharedMats[m] != null &&
                    sharedMats[m].shader != null &&
                    sharedMats[m].shader.name == weatheringShaderName)
                {
                    usesWeathering = true;
                    break;
                }
            }

            if (usesWeathering)
            {
                affectedNames.Add(renderers[i].gameObject.name);
            }
        }

        return affectedNames.Count > 0
            ? $"{affectedNames.Count} objects -> [{string.Join(", ", affectedNames)}]"
            : "0 objects found (verify weatheringShaderName matches Shader Graph name)";
    }

#if UNITY_EDITOR
    /// <summary>
    /// Synchronously executes HydraulicErosion.compute for a deterministic number of iterations
    /// and saves the lossless 32-bit RFloat heightmap as a reusable Texture2D .asset file.
    /// </summary>
    public void BakeErosionHeightMapToAsset()
    {
        if (erosionComputeShader == null)
        {
            Debug.LogError("[GlobalWeatherManager] Assign HydraulicErosion.compute before pre-cooking.");
            return;
        }

        if (!erosionComputeShader.HasKernel("InitTopography") || !erosionComputeShader.HasKernel("CSMain"))
        {
            Debug.LogError("[GlobalWeatherManager] HydraulicErosion.compute must contain both 'InitTopography' and 'CSMain' kernels.");
            return;
        }

        const int flushBatchSize = 250;
        RenderTexture tempHeightRT = null;
        RenderTexture tempTopoRT = null;

        try
        {
            Stopwatch bakeWatch = Stopwatch.StartNew();

            tempHeightRT = new RenderTexture(mapResolution, mapResolution, 0, RenderTextureFormat.RFloat)
            {
                enableRandomWrite = true,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Repeat
            };
            tempHeightRT.Create();
            ClearRenderTexture(tempHeightRT);

            tempTopoRT = new RenderTexture(mapResolution, mapResolution, 0, RenderTextureFormat.RFloat)
            {
                enableRandomWrite = true,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Repeat
            };
            tempTopoRT.Create();

            // Step 1: Pre-bake static periodic micro-topography once
            int initKernel = erosionComputeShader.FindKernel("InitTopography");
            erosionComputeShader.SetInt(MapResolutionID, mapResolution);
            erosionComputeShader.SetTexture(initKernel, MicroTopographyWriteID, tempTopoRT);
            int topoGroups = Mathf.CeilToInt(mapResolution / 8f);
            erosionComputeShader.Dispatch(initKernel, topoGroups, topoGroups, 1);

            // Step 2: Run deterministic erosion dispatches in flushed batches to avoid DX12 TDR stalls
            int mainKernel = erosionComputeShader.FindKernel("CSMain");
            ApplyErosionUniforms(preCookRainIntensity);
            erosionComputeShader.SetTexture(mainKernel, ErosionHeightMapID, tempHeightRT);
            erosionComputeShader.SetTexture(mainKernel, MicroTopographyReadID, tempTopoRT);

            int safeIterations = Mathf.Clamp(preCookIterations, 10, 5000);
            for (int i = 0; i < safeIterations; i++)
            {
                erosionComputeShader.SetInt(FrameCountID, preCookSeed + i);
                erosionComputeShader.Dispatch(mainKernel, threadGroupsPerFrame, 1, 1);

                // Periodically flush queued GPU work and update progress bar for high iteration counts
                if ((i + 1) % flushBatchSize == 0 || i == safeIterations - 1)
                {
                    GL.Flush();
                    EditorUtility.DisplayProgressBar(
                        "Pre-Cooking Hydraulic Erosion",
                        $"Simulating iteration {i + 1} / {safeIterations}...",
                        (float)(i + 1) / safeIterations);
                }
            }

            // Step 3: Read back exact 32-bit float data without DX12 ReadPixels issues or 8-bit PNG banding
            AsyncGPUReadbackRequest request = AsyncGPUReadback.Request(tempHeightRT, 0, TextureFormat.RFloat);
            request.WaitForCompletion();

            bakeWatch.Stop();

            if (request.hasError)
            {
                Debug.LogError("[GlobalWeatherManager] GPU readback failed while pre-cooking erosion heightmap.");
                return;
            }

            var pixelData = request.GetData<float>();

            // Compute heightmap statistics to verify erosion depth objectively instead of guessing from thumbnails
            float maxDepth = 0f;
            double sumDepth = 0d;
            int carvedPixels = 0;
            for (int i = 0; i < pixelData.Length; i++)
            {
                float d = pixelData[i];
                if (d > maxDepth) maxDepth = d;
                sumDepth += d;
                if (d > 0.05f) carvedPixels++;
            }

            float avgDepth = (float)(sumDepth / pixelData.Length);
            float carvedPercent = (100f * carvedPixels) / pixelData.Length;

            Texture2D bakedTexture = new Texture2D(mapResolution, mapResolution, TextureFormat.RFloat, mipChain: false, linear: true)
            {
                name = $"BakedErosion_{mapResolution}_Iter{safeIterations}_Seed{preCookSeed}",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear
            };

            bakedTexture.SetPixelData(pixelData, 0);
            // Keep readable = true so AssetDatabase.CreateAsset can serialize pixel data to disk
            bakedTexture.Apply(updateMipmaps: false, makeNoLongerReadable: false);

            // Step 4: Persist lossless RFloat asset to disk and bind to manager
            if (!Directory.Exists(preCookSaveFolder))
            {
                Directory.CreateDirectory(preCookSaveFolder);
            }

            string assetPath = AssetDatabase.GenerateUniqueAssetPath(
                Path.Combine(preCookSaveFolder, bakedTexture.name + ".asset").Replace("\\", "/"));

            AssetDatabase.CreateAsset(bakedTexture, assetPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Undo.RecordObject(this, "Assign Pre-Cooked Erosion HeightMap");
            preCookedHeightMap = bakedTexture;
            EditorUtility.SetDirty(this);

            InitializeErosionPipeline();
            UpdateWeather();
            UpdateCache();

            int totalDroplets = safeIterations * threadGroupsPerFrame * 64;
            Debug.Log(
                 $"[GlobalWeatherManager] Pre-cooked {safeIterations} iterations ({totalDroplets:N0} droplets) " +
                 $"on '{gameObject.name}' in {bakeWatch.Elapsed.TotalSeconds:F3}s -> {assetPath}\n" +
                 $"[PreCook Stats] MaxDepth={maxDepth:F4}, AvgDepth={avgDepth:F4}, Carved(>0.05)={carvedPercent:F1}%, ActiveMode={erosionMode}",
                 this);

            if (erosionMode == ErosionSimulationMode.RealTimeOnly)
            {
                Debug.LogWarning("[GlobalWeatherManager] ErosionMode is currently RealTimeOnly; switch to PreCookedStatic or PreCookedHybrid to preview the baked asset.");
            }
        }
        finally
        {
            EditorUtility.ClearProgressBar();
            if (tempHeightRT != null) { tempHeightRT.Release(); DestroyImmediate(tempHeightRT); }
            if (tempTopoRT != null) { tempTopoRT.Release(); DestroyImmediate(tempTopoRT); }
        }
    }
#endif
}