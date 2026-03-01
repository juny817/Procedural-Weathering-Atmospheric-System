using UnityEngine;

[ExecuteInEditMode] // Allow to view real time changes even not running the game
public class GlobalWeatherManager : MonoBehaviour
{
    public static GlobalWeatherManager Instance { get; private set; }

    [Header("Winter Weather Settings")]
    [Range(0f, 1f)]
    public float globalSnowCoverage = 0f;

    [Range(0f, 0.5f)]
    public float globalSnowThickness = 0f;

    [Range(0f, 1f)]
    public float globalWetness = 0f;

    [Range(0f, 1f)]
    public float globalRustSpread = 0f;

    [Range(0f, 0.05f)]
    public float globalRustThickness = 0f;

    [Header("Rust Settings")]
    public bool useVertexAO = false;

    // Cache Shader property ID
    private readonly int _snowCoverageID = Shader.PropertyToID("_SnowCoverage");
    private readonly int _snowThicknessID = Shader.PropertyToID("_SnowThickness");
    private readonly int _wetnessID = Shader.PropertyToID("_Wetness");
    private readonly int _rustSpreadID = Shader.PropertyToID("_RustSpread");
    private readonly int _rustThicknessID = Shader.PropertyToID("_RustThickness");
    private const string keywordVertexAO = "_USEVERTEXAO";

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
        UpdateWeather();
    }

    // Update is called once per frame
    void Update()
    {
        UpdateWeather();
    }

    void UpdateWeather()
    {
        float safeSnowThickness = Mathf.Clamp(globalSnowThickness, 0f, 0.5f);
        float safeRustThickness = Mathf.Clamp(globalRustThickness, 0f, 0.05f);

        Shader.SetGlobalFloat(_snowCoverageID, globalSnowCoverage);
        Shader.SetGlobalFloat(_snowThicknessID, safeSnowThickness);
        Shader.SetGlobalFloat(_wetnessID, globalWetness);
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
