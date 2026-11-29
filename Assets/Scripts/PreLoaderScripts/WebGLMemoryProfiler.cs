using UnityEngine;
using UnityEngine.Profiling;

public class WebGLMemoryProfiler : MonoBehaviour
{
    [Header("Settings")]
    public bool showInEditor = true;
    public int fontSize = 10;
    public Color textColor = Color.green;

    private static WebGLMemoryProfiler instance;

    private float _smoothedDeltaTime = 1f / 60f;
    private float _refreshTimer;
    private string _displayText = string.Empty;
    private GUIStyle _textStyle;
    private GUIStyle _shadowStyle;
    private int _cachedFontSize = -1;
    private Color _cachedTextColor;

    void Awake()
    {
        if (instance != null)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);
        RefreshStatsText();
    }

    void Update()
    {
        if (Application.platform != RuntimePlatform.WebGLPlayer && !showInEditor) return;

        float unscaledDt = Mathf.Max(0.0001f, Time.unscaledDeltaTime);
        _smoothedDeltaTime += (unscaledDt - _smoothedDeltaTime) * 0.1f;

        _refreshTimer -= unscaledDt;
        if (_refreshTimer <= 0f)
        {
            _refreshTimer = 0.2f;
            RefreshStatsText();
        }
    }

    private void RefreshStatsText()
    {
        float fps = 1.0f / Mathf.Max(0.0001f, _smoothedDeltaTime);
        float ms = _smoothedDeltaTime * 1000.0f;

        // Convert bytes to Megabytes
        long ramUsed = Profiler.GetTotalAllocatedMemoryLong() / 1048576;
        long ramReserved = Profiler.GetTotalReservedMemoryLong() / 1048576;
        long vramUsed = Profiler.GetAllocatedMemoryForGraphicsDriver() / 1048576;

        _displayText =
            $"FPS: {fps:0} ({ms:0.0} ms)\n" +
            $"RAM: {ramUsed}/{ramReserved} MB\n" +
            $"VRAM: {vramUsed} MB | Tot: {ramUsed + vramUsed} MB";
    }

    private void EnsureStyles()
    {
        int clampedSize = Mathf.Clamp(fontSize, 8, 14);
        if (_textStyle != null && _shadowStyle != null && _cachedFontSize == clampedSize && _cachedTextColor == textColor)
            return;

        _cachedFontSize = clampedSize;
        _cachedTextColor = textColor;

        _textStyle = new GUIStyle
        {
            fontSize = clampedSize,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.UpperRight
        };
        _textStyle.normal.textColor = textColor;

        _shadowStyle = new GUIStyle(_textStyle);
        _shadowStyle.normal.textColor = new Color(0f, 0f, 0f, 0.85f);
    }

    void OnGUI()
    {
        if (Application.platform != RuntimePlatform.WebGLPlayer && !showInEditor) return;

        if (string.IsNullOrEmpty(_displayText))
        {
            RefreshStatsText();
        }

        EnsureStyles();

        Rect rect = new Rect(Screen.width - 230f - 10f, 8f, 230f, 64f);
        GUI.Label(new Rect(rect.x + 1f, rect.y + 1f, rect.width, rect.height), _displayText, _shadowStyle);
        GUI.Label(rect, _displayText, _textStyle);
    }
}