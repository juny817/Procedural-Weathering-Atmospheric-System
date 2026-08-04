using UnityEngine;

[ExecuteInEditMode] // Allow to view real time changes even not running the game
public class GlobalWeatherManager : MonoBehaviour
{
    public static GlobalWeatherManager Instance { get; private set; }

    [Header("Winter Weather Settings")]
    [Range(0f, 1f)] public float globalSnowCoverage = 0f;
    [Range(0f, 0.5f)] public float globalSnowThickness = 0f;

    [Header("Wind Settings")]
    [Tooltip("The horizontal direction of the wind (e.g., 1,0,0 represents blowing along the X-axis).")]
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

    // Cache Shader property ID
    private readonly int _snowCoverageID = Shader.PropertyToID("_SnowCoverage");
    private readonly int _snowThicknessID = Shader.PropertyToID("_SnowThickness");
    private readonly int _wetnessID = Shader.PropertyToID("_Wetness");
    private readonly int _rustSpreadID = Shader.PropertyToID("_RustSpread");
    private readonly int _rustThicknessID = Shader.PropertyToID("_RustThickness");
    private readonly int _windDirectionID = Shader.PropertyToID("_WindDirection");
    private const string keywordVertexAO = "_USEVERTEXAO";

    // State caching: prevent meaningless GPU data submissions per frame.
    private float _lastSnowCoverage = -1f;
    private float _lastSnowThickness = -1f;
    private Vector2 _lastWindDirection = Vector2.zero;
    private float _lastWindStrength = -1f;
    private float _lastWetness = -1f;
    private float _lastRustSpread = -1f;
    private float _lastRustThickness = -1f;
    private bool _lastUseVertexAO = !false;

    void Awake()
    {
        if(Instance == null)
        {
            Instance = this;
        } else
        {
            Destroy(gameObject);
        }
    }

    // call if inspector value changes
    void OnValidate()
    {
        // Ensure the wind direction vector is not zero to avoid mathematical errors such as dividing by zero.
        if (windDirectionXZ.sqrMagnitude < 0.001f) windDirectionXZ = Vector2.right;
        windDirectionXZ.Normalize();
    }

    // Update is called once per frame
    void Update()
    {
        if (HasWeatherChanged())
        {
            UpdateWeather();
            UpdateCache();
        }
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

    void UpdateWeather()
    {
        float safeSnowThickness = Mathf.Clamp(globalSnowThickness, 0f, 0.5f);
        float safeRustThickness = Mathf.Clamp(globalRustThickness, 0f, 0.05f);

        Vector3 finalSnowDirection = Vector3.up + new Vector3(windDirectionXZ.x, 0f, windDirectionXZ.y) * windStrength;
        finalSnowDirection.Normalize();

        // Snow
        Shader.SetGlobalFloat(_snowCoverageID, globalSnowCoverage);
        Shader.SetGlobalFloat(_snowThicknessID, safeSnowThickness);
        Shader.SetGlobalVector(_windDirectionID, finalSnowDirection);

        // Wetness
        Shader.SetGlobalFloat(_wetnessID, globalWetness);
        
        // Rust
        Shader.SetGlobalFloat(_rustSpreadID, globalRustSpread);
        Shader.SetGlobalFloat(_rustThicknessID, safeRustThickness);
        
        if (useVertexAO)
        {
            Shader.EnableKeyword(keywordVertexAO);
        }
        else
        {
            Shader.DisableKeyword(keywordVertexAO);
        }
    }
}
