using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// Global runtime Graphics & Quality manager driven by the Graphics sub-menu in Main Menu & Pause Menu.
/// Separates:
/// - Quality tier (shadows, MSAA, camera AA, SSAO, post-processing, LOD bias, anisotropic filtering, skin weights, probes, particles)
/// - Resolution scale tier (screen resolution / URP renderScale; TV screen RT resolution stays unaffected)
/// - Drawn Shader ON/OFF toggle
/// - Pixelation post-process ON/OFF toggle (OFF by default)
/// - Startup hardware guesstimate + live micro-benchmark during loading screen
/// </summary>
public static class GlobalQualitySettings
{
    public const string QualityPrefKey = "Settings_QualityLevel";
    public const string ResolutionPrefKey = "Settings_ResolutionLevel";
    public const string DrawnShaderPrefKey = "Settings_DrawnShaderEnabled";
    public const string PixelationPrefKey = "Settings_PixelationEnabled";
    public const string AutoBenchmarkVersionPrefKey = "Settings_AutoBenchmarkVersion";
    private const int CurrentAutoBenchmarkVersion = 1;

    public const int MinQualityLevel = 0; // VERY LOW
    public const int MaxQualityLevel = 4; // ULTRA
    public const int DefaultQualityLevel = 4;

    public const int MinResolutionLevel = 0; // 40%
    public const int MaxResolutionLevel = 4; // 100%
    public const int DefaultResolutionLevel = 4;

    private static int cachedQualityLevel = -1;
    private static int cachedResolutionLevel = -1;
    private static int cachedDrawnShaderEnabled = -1; // 1 = ON by default
    private static int cachedPixelationEnabled = -1;  // 0 = OFF by default
    private static bool hasSubscribedEvents = false;
    private static bool hasCapturedBaselines = false;
    private static bool hasRunSessionBenchmark = false;

    private static readonly int DrawnShaderFastModeId = Shader.PropertyToID("_DrawnShaderFastMode");

    // Native resolution captured before any Screen.SetResolution call
    private static int nativeScreenWidth = 0;
    private static int nativeScreenHeight = 0;

    // Captured QualitySettings baselines
    private static UnityEngine.ShadowQuality baseQsShadows;
    private static UnityEngine.ShadowResolution baseQsShadowRes;
    private static float baseQsShadowDist;
    private static int baseQsShadowCascades;
    private static ShadowmaskMode baseQsShadowmaskMode;
    private static int baseQsAA;
    private static int baseQsMipLimit;
    private static AnisotropicFiltering baseQsAniso;
    private static float baseQsLodBias;
    private static SkinWeights baseQsSkinWeights;
    private static bool baseQsRealtimeProbes;
    private static bool baseQsSoftVeg;
    private static bool baseQsSoftParticles;
    private static int baseQsParticleBudget;

    // Captured URP asset baselines
    private static UniversalRenderPipelineAsset baselineUrpAsset;
    private static float baseUrpRenderScale = 1f;
    private static float activeUrpRenderScale = 1f;
    private static bool isOverridingScaleForOffscreenCam = false;
    private static float savedScaleBeforeOffscreenCam = 1f;
    private static UpscalingFilterSelection baseUrpUpscalingFilter = UpscalingFilterSelection.Auto;
    private static int baseUrpMsaa = 1;
    private static float baseUrpShadowDist = 50f;
    private static int baseUrpShadowCascades = 2;
    private static bool baseUrpOpaqueTex = false;
    private static bool baseUrpDepthTex = true;

    // Reflection fields for non-public URP shadow settings
    private static readonly BindingFlags AllInstanceFlags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private static FieldInfo fiMainLightShadows;
    private static FieldInfo fiMainLightShadowRes;
    private static FieldInfo fiAddLightShadows;
    private static FieldInfo fiAddLightShadowRes;
    private static FieldInfo fiSoftShadows;
    private static FieldInfo fiAnyShadows;
    private static FieldInfo fiRendererDataList;

    private static object baseMainLightShadowsObj;
    private static object baseMainLightShadowResObj;
    private static object baseAddLightShadowsObj;
    private static object baseAddLightShadowResObj;
    private static object baseSoftShadowsObj;
    private static object baseAnyShadowsObj;

    // Captured SSAO baselines across ScriptableRendererData assets
    private struct SsaoBaseline
    {
        public ScriptableRendererFeature feature;
        public bool wasActive;
        public object settingsObj;
        public FieldInfo downsampleField;
        public bool wasDownsampled;
        public FieldInfo intensityField;
        public float baseIntensity;
    }

    private struct FeatureActiveBaseline
    {
        public ScriptableRendererFeature feature;
        public bool wasActive;
    }

    private struct VolumeProfileBaseline
    {
        public bool hasBloom;
        public bool bloomActive;
        public BloomDownscaleMode bloomDownscale;
        public bool bloomHighQuality;
        public int bloomMaxIterations;

        public bool hasFilmGrain;
        public bool filmGrainActive;

        public bool hasChromaticAberration;
        public bool chromaticAberrationActive;
    }

    private struct CachedFrameCapture
    {
        public RenderTexture rt;
        public int width;
        public int height;
    }

    private struct PixelationBaseline
    {
        public ScriptableRendererFeature feature;
        public bool wasActive;
        public object settingsObj;
        public FieldInfo resolutionField;
        public int baseResolution;
        public FieldInfo renderEventField;
        public RenderPassEvent baseRenderEvent;
        public FieldInfo effectMaterialField;
        public Material effectMaterial;
        public float basePixelSize;
    }

    private static readonly List<SsaoBaseline> ssaoBaselines = new List<SsaoBaseline>();
    private static readonly List<FeatureActiveBaseline> decalBaselines = new List<FeatureActiveBaseline>();
    private static readonly List<FeatureActiveBaseline> ditheringBaselines = new List<FeatureActiveBaseline>();
    private static readonly List<PixelationBaseline> pixelationBaselines = new List<PixelationBaseline>();
    private static readonly Dictionary<int, VolumeProfileBaseline> volumeProfileBaselines = new Dictionary<int, VolumeProfileBaseline>();
    private static readonly Dictionary<int, CachedFrameCapture> frameCaptureCache = new Dictionary<int, CachedFrameCapture>();
    private static int cachedCaptureFrame = -1;
    private static bool hasCapturedSsao = false;

    // Per-scene object baselines (keyed by GetInstanceID)
    private static readonly Dictionary<int, LightShadows> originalLightShadows = new Dictionary<int, LightShadows>();
    private static readonly Dictionary<int, bool> originalCamAllowMSAA = new Dictionary<int, bool>();
    private static readonly Dictionary<int, AntialiasingMode> originalCamAA = new Dictionary<int, AntialiasingMode>();
    private static readonly Dictionary<int, AntialiasingQuality> originalCamAAQuality = new Dictionary<int, AntialiasingQuality>();
    private static readonly Dictionary<int, float> originalTvResScale = new Dictionary<int, float>();

    public static int QualityLevel
    {
        get
        {
            if (cachedQualityLevel < MinQualityLevel)
            {
                cachedQualityLevel = Mathf.Clamp(
                    PlayerPrefs.GetInt(QualityPrefKey, DefaultQualityLevel),
                    MinQualityLevel,
                    MaxQualityLevel);
            }
            return cachedQualityLevel;
        }
    }

    public static int ResolutionLevel
    {
        get
        {
            if (cachedResolutionLevel < MinResolutionLevel)
            {
                cachedResolutionLevel = Mathf.Clamp(
                    PlayerPrefs.GetInt(ResolutionPrefKey, DefaultResolutionLevel),
                    MinResolutionLevel,
                    MaxResolutionLevel);
            }
            return cachedResolutionLevel;
        }
    }

    public static bool DrawnShaderEnabled
    {
        get
        {
            if (cachedDrawnShaderEnabled < 0)
            {
                cachedDrawnShaderEnabled = PlayerPrefs.GetInt(DrawnShaderPrefKey, 1) != 0 ? 1 : 0;
            }
            return cachedDrawnShaderEnabled != 0;
        }
    }

    public static bool PixelationEnabled
    {
        get
        {
            if (cachedPixelationEnabled < 0)
            {
                cachedPixelationEnabled = PlayerPrefs.GetInt(PixelationPrefKey, 0) != 0 ? 1 : 0;
            }
            return cachedPixelationEnabled != 0;
        }
    }

    public static string GetQualityTierName(int level)
    {
        int clamped = Mathf.Clamp(level, MinQualityLevel, MaxQualityLevel);
        switch (clamped)
        {
            case 0: return "VERY LOW";
            case 1: return "LOW";
            case 2: return "MEDIUM";
            case 3: return "HIGH";
            default: return "ULTRA";
        }
    }

    public static string GetResolutionScaleLabel(int level)
    {
        int clamped = Mathf.Clamp(level, MinResolutionLevel, MaxResolutionLevel);
        switch (clamped)
        {
            case 0: return "40%";
            case 1: return "55%";
            case 2: return "70%";
            case 3: return "85%";
            default: return "100%";
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void InitializeAfterSceneLoad()
    {
        EnsureEventSubscriptions();
        CaptureBaselinesIfNeeded();
        ApplyQualityLevel(QualityLevel);
        ApplyResolutionLevel(ResolutionLevel);
        ApplyDrawnShaderEnabled(DrawnShaderEnabled);
        ApplyPixelationEnabled(PixelationEnabled);
    }

    public static void EnsureEventSubscriptions()
    {
        if (hasSubscribedEvents) return;
        hasSubscribedEvents = true;

        SceneManager.sceneLoaded += OnSceneLoaded;
        RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
        RenderPipelineManager.endCameraRendering += OnEndCameraRendering;

#if UNITY_EDITOR
        UnityEditor.EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
#endif
    }

    private static void OnBeginCameraRendering(ScriptableRenderContext context, Camera cam)
    {
        if (!Application.isPlaying || cam == null) return;

        UniversalRenderPipelineAsset urp = GetActiveUrpAsset();
        if (urp == null) return;

        if (cam.targetTexture != null)
        {
            if (!isOverridingScaleForOffscreenCam && Mathf.Abs(urp.renderScale - 1.0f) > 0.0001f)
            {
                savedScaleBeforeOffscreenCam = urp.renderScale;
                isOverridingScaleForOffscreenCam = true;
                urp.renderScale = 1.0f;
            }
        }
        else if (isOverridingScaleForOffscreenCam)
        {
            urp.renderScale = savedScaleBeforeOffscreenCam;
            isOverridingScaleForOffscreenCam = false;
        }
    }

    private static void OnEndCameraRendering(ScriptableRenderContext context, Camera cam)
    {
        if (!isOverridingScaleForOffscreenCam) return;

        isOverridingScaleForOffscreenCam = false;
        UniversalRenderPipelineAsset urp = GetActiveUrpAsset();
        if (urp != null)
        {
            urp.renderScale = savedScaleBeforeOffscreenCam;
        }
    }

#if UNITY_EDITOR
    [UnityEditor.InitializeOnLoadMethod]
    private static void HealRendererMasksInEditor()
    {
        string[] guids = UnityEditor.AssetDatabase.FindAssets("t:UniversalRendererData");
        for (int i = 0; i < guids.Length; i++)
        {
            string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guids[i]);
            UniversalRendererData urd = UnityEditor.AssetDatabase.LoadAssetAtPath<UniversalRendererData>(path);
            HealRendererData(urd);
        }
    }

    private static void OnPlayModeStateChanged(UnityEditor.PlayModeStateChange state)
    {
        if (state == UnityEditor.PlayModeStateChange.ExitingPlayMode || state == UnityEditor.PlayModeStateChange.EnteredEditMode)
        {
            RestoreAssetBaselinesForEditorExit();
            HealRendererMasksInEditor();
            originalLightShadows.Clear();
            originalCamAllowMSAA.Clear();
            originalCamAA.Clear();
            originalCamAAQuality.Clear();
            originalTvResScale.Clear();
            volumeProfileBaselines.Clear();
            frameCaptureCache.Clear();
            cachedCaptureFrame = -1;
            hasRunSessionBenchmark = false;
        }
    }

    private static void RestoreAssetBaselinesForEditorExit()
    {
        isOverridingScaleForOffscreenCam = false;

        if (hasCapturedBaselines)
        {
            QualitySettings.shadowmaskMode = baseQsShadowmaskMode;
        }

        if (baselineUrpAsset != null && hasCapturedBaselines)
        {
            baselineUrpAsset.renderScale = baseUrpRenderScale;
            activeUrpRenderScale = baseUrpRenderScale;
            baselineUrpAsset.upscalingFilter = baseUrpUpscalingFilter;
            baselineUrpAsset.msaaSampleCount = baseUrpMsaa;
            baselineUrpAsset.shadowDistance = baseUrpShadowDist;
            baselineUrpAsset.shadowCascadeCount = baseUrpShadowCascades;
            baselineUrpAsset.supportsCameraOpaqueTexture = baseUrpOpaqueTex;
            baselineUrpAsset.supportsCameraDepthTexture = baseUrpDepthTex;

            SetReflectionValue(baselineUrpAsset, fiMainLightShadows, baseMainLightShadowsObj);
            SetReflectionValue(baselineUrpAsset, fiMainLightShadowRes, baseMainLightShadowResObj);
            SetReflectionValue(baselineUrpAsset, fiAddLightShadows, baseAddLightShadowsObj);
            SetReflectionValue(baselineUrpAsset, fiAddLightShadowRes, baseAddLightShadowResObj);
            SetReflectionValue(baselineUrpAsset, fiSoftShadows, baseSoftShadowsObj);
            SetReflectionValue(baselineUrpAsset, fiAnyShadows, baseAnyShadowsObj);
        }

        Shader.SetGlobalFloat(DrawnShaderFastModeId, 0f);
        AdjustableACESEffect.ResetGlobalACESUniformsIfUnused();

        for (int i = 0; i < ssaoBaselines.Count; i++)
        {
            SsaoBaseline b = ssaoBaselines[i];
            if (b.feature == null) continue;
            b.feature.SetActive(b.wasActive);
            if (b.settingsObj != null && b.downsampleField != null)
            {
                try { b.downsampleField.SetValue(b.settingsObj, b.wasDownsampled); } catch { }
            }
            if (b.settingsObj != null && b.intensityField != null)
            {
                try { b.intensityField.SetValue(b.settingsObj, b.baseIntensity); } catch { }
            }
        }

        for (int i = 0; i < decalBaselines.Count; i++)
        {
            FeatureActiveBaseline b = decalBaselines[i];
            if (b.feature != null) b.feature.SetActive(b.wasActive);
        }

        for (int i = 0; i < ditheringBaselines.Count; i++)
        {
            FeatureActiveBaseline b = ditheringBaselines[i];
            if (b.feature != null) b.feature.SetActive(b.wasActive);
        }

        for (int i = 0; i < pixelationBaselines.Count; i++)
        {
            PixelationBaseline p = pixelationBaselines[i];
            if (p.feature != null)
            {
                p.feature.SetActive(p.wasActive);
                if (p.settingsObj != null && p.resolutionField != null)
                {
                    try { p.resolutionField.SetValue(p.settingsObj, p.baseResolution); } catch { }
                }
                if (p.settingsObj != null && p.renderEventField != null)
                {
                    try { p.renderEventField.SetValue(p.settingsObj, p.baseRenderEvent); } catch { }
                }
                if (p.effectMaterial != null && p.effectMaterial.HasProperty("_PixelSize"))
                {
                    p.effectMaterial.SetFloat("_PixelSize", p.basePixelSize);
                }
            }
        }
    }
#endif

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        // Prune destroyed instance entries across scene transitions
        originalLightShadows.Clear();
        originalCamAllowMSAA.Clear();
        originalCamAA.Clear();
        originalCamAAQuality.Clear();
        originalTvResScale.Clear();
        frameCaptureCache.Clear();
        cachedCaptureFrame = -1;

        AdjustableACESEffect.ResetGlobalACESUniformsIfUnused();

        CaptureBaselinesIfNeeded();
        ApplyQualityLevel(QualityLevel);
        ApplyResolutionLevel(ResolutionLevel);
        ApplyDrawnShaderEnabled(DrawnShaderEnabled);
        ApplyPixelationEnabled(PixelationEnabled);
    }

    public static void SetQualityLevel(int level)
    {
        int clamped = Mathf.Clamp(level, MinQualityLevel, MaxQualityLevel);
        cachedQualityLevel = clamped;
        PlayerPrefs.SetInt(QualityPrefKey, clamped);
        PlayerPrefs.Save();

        EnsureEventSubscriptions();
        CaptureBaselinesIfNeeded();
        ApplyQualityLevel(clamped);
    }

    public static void SetResolutionLevel(int level)
    {
        int clamped = Mathf.Clamp(level, MinResolutionLevel, MaxResolutionLevel);
        cachedResolutionLevel = clamped;
        PlayerPrefs.SetInt(ResolutionPrefKey, clamped);
        PlayerPrefs.Save();

        EnsureEventSubscriptions();
        CaptureBaselinesIfNeeded();
        ApplyResolutionLevel(clamped);
    }

    public static void SetDrawnShaderEnabled(bool enabled)
    {
        cachedDrawnShaderEnabled = enabled ? 1 : 0;
        PlayerPrefs.SetInt(DrawnShaderPrefKey, cachedDrawnShaderEnabled);
        PlayerPrefs.Save();

        EnsureEventSubscriptions();
        ApplyDrawnShaderEnabled(enabled);
    }

    public static void SetPixelationEnabled(bool enabled)
    {
        cachedPixelationEnabled = enabled ? 1 : 0;
        PlayerPrefs.SetInt(PixelationPrefKey, cachedPixelationEnabled);
        PlayerPrefs.Save();

        EnsureEventSubscriptions();
        CaptureBaselinesIfNeeded();
        ApplyPixelationEnabled(enabled);
    }

    public static void ApplyLoadedSettings()
    {
        EnsureEventSubscriptions();
        CaptureBaselinesIfNeeded();
        ApplyQualityLevel(QualityLevel);
        ApplyResolutionLevel(ResolutionLevel);
        ApplyDrawnShaderEnabled(DrawnShaderEnabled);
        ApplyPixelationEnabled(PixelationEnabled);
    }

    private static UniversalRenderPipelineAsset GetActiveUrpAsset()
    {
        RenderPipelineAsset rpa = QualitySettings.renderPipeline != null
            ? QualitySettings.renderPipeline
            : GraphicsSettings.currentRenderPipeline;
        return rpa as UniversalRenderPipelineAsset;
    }

    /// <summary>
    /// Returns the current URP-scaled pixel dimensions for offscreen screen-capture RenderTextures.
    /// At ULTRA (renderScale == 1), returns exact (Screen.width, Screen.height).
    /// Below ULTRA, scales dimensions to match URP's active renderScale so offscreen RTs save VRAM/fillrate and match 1:1.
    /// </summary>
    public static void GetScaledScreenDimensions(out int width, out int height)
    {
        GetScaledScreenDimensions(null, out width, out height);
    }

    public static void GetScaledScreenDimensions(Camera targetCamera, out int width, out int height)
    {
        int screenW = (targetCamera != null && targetCamera.pixelWidth >= 64) ? targetCamera.pixelWidth : Mathf.Max(64, Screen.width);
        int screenH = (targetCamera != null && targetCamera.pixelHeight >= 64) ? targetCamera.pixelHeight : Mathf.Max(64, Screen.height);

        UniversalRenderPipelineAsset urp = GetActiveUrpAsset();
        float scale = urp != null ? urp.renderScale : activeUrpRenderScale;

        // Match URP's kRenderScaleThreshold = 0.05f (UniversalRenderPipeline.cs line 1504)
        if (Mathf.Abs(1.0f - scale) < 0.05f)
        {
            width = screenW;
            height = screenH;
            return;
        }

        width = Mathf.Max(64, Mathf.RoundToInt(screenW * scale));
        height = Mathf.Max(64, Mathf.RoundToInt(screenH * scale));
    }

    /// <summary>
    /// Renders targetCamera into an already-scaled destinationRT with urp.renderScale temporarily set to 1.0f
    /// so Unity 6 URP renders full-viewport (0..1) into destinationRT instead of a sub-viewport corner.
    /// </summary>
    public static void RenderCameraToTexture(Camera targetCamera, RenderTexture destinationRT)
    {
        if (targetCamera == null || destinationRT == null) return;

        int currentFrame = Time.frameCount;
        if (cachedCaptureFrame != currentFrame)
        {
            frameCaptureCache.Clear();
            cachedCaptureFrame = currentFrame;
        }

        int camId = targetCamera.GetInstanceID();
        if (frameCaptureCache.TryGetValue(camId, out CachedFrameCapture cached) &&
            cached.rt != null &&
            cached.rt != destinationRT &&
            cached.rt.IsCreated() &&
            cached.width == destinationRT.width &&
            cached.height == destinationRT.height)
        {
            Graphics.Blit(cached.rt, destinationRT);
            return;
        }

        UniversalRenderPipelineAsset urp = GetActiveUrpAsset();
        float savedScale = urp != null ? urp.renderScale : 1.0f;
        bool restoreScale = urp != null && Mathf.Abs(savedScale - 1.0f) > 0.0001f;

        RenderTexture prevTarget = targetCamera.targetTexture;
        try
        {
            if (restoreScale)
                urp.renderScale = 1.0f;

            targetCamera.targetTexture = destinationRT;
            targetCamera.Render();
            frameCaptureCache[camId] = new CachedFrameCapture
            {
                rt = destinationRT,
                width = destinationRT.width,
                height = destinationRT.height
            };
        }
        finally
        {
            targetCamera.targetTexture = prevTarget;
            if (restoreScale && urp != null)
                urp.renderScale = savedScale;
        }
    }

    private static void CaptureBaselinesIfNeeded()
    {
        if (nativeScreenWidth <= 0 || nativeScreenHeight <= 0)
        {
#if !UNITY_EDITOR && !UNITY_WEBGL
            int sysW = Display.main != null ? Display.main.systemWidth : 0;
            int sysH = Display.main != null ? Display.main.systemHeight : 0;
            if (sysW >= 320 && sysH >= 240)
            {
                nativeScreenWidth = sysW;
                nativeScreenHeight = sysH;
            }
            else
            {
                Resolution cur = Screen.currentResolution;
                nativeScreenWidth = Mathf.Max(320, cur.width > 0 ? cur.width : Screen.width);
                nativeScreenHeight = Mathf.Max(240, cur.height > 0 ? cur.height : Screen.height);
            }
#else
            nativeScreenWidth = Mathf.Max(320, Screen.width);
            nativeScreenHeight = Mathf.Max(240, Screen.height);
#endif
        }

        if (!hasCapturedBaselines)
        {
            hasCapturedBaselines = true;

            baseQsShadows = QualitySettings.shadows;
            baseQsShadowRes = QualitySettings.shadowResolution;
            baseQsShadowDist = QualitySettings.shadowDistance;
            baseQsShadowCascades = QualitySettings.shadowCascades;
            baseQsShadowmaskMode = QualitySettings.shadowmaskMode;
            baseQsAA = QualitySettings.antiAliasing;
            baseQsMipLimit = QualitySettings.globalTextureMipmapLimit;
            baseQsAniso = QualitySettings.anisotropicFiltering;
            baseQsLodBias = QualitySettings.lodBias;
            baseQsSkinWeights = QualitySettings.skinWeights;
            baseQsRealtimeProbes = QualitySettings.realtimeReflectionProbes;
            baseQsSoftVeg = QualitySettings.softVegetation;
            baseQsSoftParticles = QualitySettings.softParticles;
            baseQsParticleBudget = QualitySettings.particleRaycastBudget;
        }

        UniversalRenderPipelineAsset urp = GetActiveUrpAsset();
        if (urp != null && baselineUrpAsset != urp)
        {
            baselineUrpAsset = urp;
            baseUrpRenderScale = urp.renderScale;
            baseUrpUpscalingFilter = urp.upscalingFilter;
            baseUrpMsaa = urp.msaaSampleCount;
            baseUrpShadowDist = urp.shadowDistance;
            baseUrpShadowCascades = urp.shadowCascadeCount;
            baseUrpOpaqueTex = urp.supportsCameraOpaqueTexture;
            baseUrpDepthTex = urp.supportsCameraDepthTexture;

            Type urpType = urp.GetType();
            fiMainLightShadows = urpType.GetField("m_MainLightShadowsSupported", AllInstanceFlags);
            fiMainLightShadowRes = urpType.GetField("m_MainLightShadowmapResolution", AllInstanceFlags);
            fiAddLightShadows = urpType.GetField("m_AdditionalLightShadowsSupported", AllInstanceFlags);
            fiAddLightShadowRes = urpType.GetField("m_AdditionalLightsShadowmapResolution", AllInstanceFlags);
            fiSoftShadows = urpType.GetField("m_SoftShadowsSupported", AllInstanceFlags);
            fiAnyShadows = urpType.GetField("m_AnyShadowsSupported", AllInstanceFlags);
            fiRendererDataList = urpType.GetField("m_RendererDataList", AllInstanceFlags);

            baseMainLightShadowsObj = fiMainLightShadows != null ? fiMainLightShadows.GetValue(urp) : null;
            baseMainLightShadowResObj = fiMainLightShadowRes != null ? fiMainLightShadowRes.GetValue(urp) : null;
            baseAddLightShadowsObj = fiAddLightShadows != null ? fiAddLightShadows.GetValue(urp) : null;
            baseAddLightShadowResObj = fiAddLightShadowRes != null ? fiAddLightShadowRes.GetValue(urp) : null;
            baseSoftShadowsObj = fiSoftShadows != null ? fiSoftShadows.GetValue(urp) : null;
            baseAnyShadowsObj = fiAnyShadows != null ? fiAnyShadows.GetValue(urp) : null;

            hasCapturedSsao = false;
        }

        if (!hasCapturedSsao && urp != null)
        {
            hasCapturedSsao = true;
            ssaoBaselines.Clear();
            decalBaselines.Clear();
            ditheringBaselines.Clear();
            DiscoverSsaoFeatures(urp);
            pixelationBaselines.Clear();
            DiscoverPixelationFeatures(urp);
        }
    }

    private static void HealRendererData(UniversalRendererData urd)
    {
        if (urd == null) return;

        int uiLayer = LayerMask.NameToLayer("UI");
        if (uiLayer < 0) uiLayer = 5;
        int uiMask = 1 << uiLayer;
        bool changed = false;

        if ((((int)urd.opaqueLayerMask) & uiMask) == 0)
        {
            urd.opaqueLayerMask = (LayerMask)(-1);
            changed = true;
        }

        if ((((int)urd.transparentLayerMask) & uiMask) == 0)
        {
            urd.transparentLayerMask = (LayerMask)(-1);
            changed = true;
        }

        if (urd.rendererFeatures != null)
        {
            for (int f = urd.rendererFeatures.Count - 1; f >= 0; f--)
            {
                ScriptableRendererFeature feat = urd.rendererFeatures[f];
                if (feat != null && string.Equals(feat.name, "CrispUIAfterPixelation", StringComparison.Ordinal))
                {
                    urd.rendererFeatures.RemoveAt(f);
#if UNITY_EDITOR
                    UnityEngine.Object.DestroyImmediate(feat, false);
#else
                    UnityEngine.Object.Destroy(feat);
#endif
                    changed = true;
                }
            }
        }

        if (changed)
        {
            urd.SetDirty();
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                UnityEditor.EditorUtility.SetDirty(urd);
            }
#endif
        }
    }

    private static void HealPipelineRenderers(UniversalRenderPipelineAsset urp)
    {
        if (urp == null || fiRendererDataList == null) return;

        ScriptableRendererData[] dataList = fiRendererDataList.GetValue(urp) as ScriptableRendererData[];
        if (dataList == null) return;

        for (int d = 0; d < dataList.Length; d++)
        {
            UniversalRendererData urd = dataList[d] as UniversalRendererData;
            if (urd != null)
            {
                HealRendererData(urd);
            }
        }
    }

    private static void DiscoverPixelationFeatures(UniversalRenderPipelineAsset urp)
    {
        if (urp == null || fiRendererDataList == null) return;

        ScriptableRendererData[] dataList = fiRendererDataList.GetValue(urp) as ScriptableRendererData[];
        if (dataList == null) return;

        for (int d = 0; d < dataList.Length; d++)
        {
            ScriptableRendererData data = dataList[d];
            if (data == null || data.rendererFeatures == null) continue;
            if (!string.IsNullOrEmpty(data.name) && data.name.IndexOf("dvdlogo", StringComparison.OrdinalIgnoreCase) >= 0)
                continue;

            UniversalRendererData urd = data as UniversalRendererData;
            HealRendererData(urd);

            for (int f = 0; f < data.rendererFeatures.Count; f++)
            {
                ScriptableRendererFeature feat = data.rendererFeatures[f];
                if (feat == null) continue;

                string typeName = feat.GetType().Name;
                if (typeName.IndexOf("Pixelation", StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                FieldInfo settingsField = feat.GetType().GetField("settings", AllInstanceFlags);
                object settingsObj = settingsField != null ? settingsField.GetValue(feat) : null;
                FieldInfo resolutionField = settingsObj != null ? settingsObj.GetType().GetField("resolution", AllInstanceFlags) : null;
                FieldInfo renderEventField = settingsObj != null ? settingsObj.GetType().GetField("renderEvent", AllInstanceFlags) : null;
                FieldInfo effectMatField = settingsObj != null ? settingsObj.GetType().GetField("effectMaterial", AllInstanceFlags) : null;

                int baseRes = 440;
                if (settingsObj != null && resolutionField != null && resolutionField.FieldType == typeof(int))
                {
                    baseRes = (int)resolutionField.GetValue(settingsObj);
                }

                RenderPassEvent baseRenderEvent = RenderPassEvent.BeforeRenderingTransparents;
                if (settingsObj != null && renderEventField != null && renderEventField.FieldType == typeof(RenderPassEvent))
                {
                    baseRenderEvent = (RenderPassEvent)renderEventField.GetValue(settingsObj);
                }

                Material effectMat = null;
                if (settingsObj != null && effectMatField != null)
                {
                    effectMat = effectMatField.GetValue(settingsObj) as Material;
                }
                if (effectMat == null)
                {
                    FieldInfo privMatField = feat.GetType().GetField("_effectMaterial", AllInstanceFlags);
                    if (privMatField != null) effectMat = privMatField.GetValue(feat) as Material;
                }

                float basePixelSize = 1f / Mathf.Max(1, baseRes);
                if (effectMat != null && effectMat.HasProperty("_PixelSize"))
                {
                    basePixelSize = effectMat.GetFloat("_PixelSize");
                }

                pixelationBaselines.Add(new PixelationBaseline
                {
                    feature = feat,
                    wasActive = feat.isActive,
                    settingsObj = settingsObj,
                    resolutionField = resolutionField,
                    baseResolution = baseRes,
                    renderEventField = renderEventField,
                    baseRenderEvent = baseRenderEvent,
                    effectMaterialField = effectMatField,
                    effectMaterial = effectMat,
                    basePixelSize = basePixelSize
                });
            }
        }
    }

    private static void DiscoverSsaoFeatures(UniversalRenderPipelineAsset urp)
    {
        if (urp == null || fiRendererDataList == null) return;

        ScriptableRendererData[] dataList = fiRendererDataList.GetValue(urp) as ScriptableRendererData[];
        if (dataList == null) return;

        for (int d = 0; d < dataList.Length; d++)
        {
            ScriptableRendererData data = dataList[d];
            if (data == null || data.rendererFeatures == null) continue;

            for (int f = 0; f < data.rendererFeatures.Count; f++)
            {
                ScriptableRendererFeature feat = data.rendererFeatures[f];
                if (feat == null) continue;

                string typeName = feat.GetType().Name;
                if (typeName.IndexOf("DecalRendererFeature", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    decalBaselines.Add(new FeatureActiveBaseline
                    {
                        feature = feat,
                        wasActive = feat.isActive
                    });
                    continue;
                }

                if (typeName.IndexOf("FullScreenPass", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    bool isDither = !string.IsNullOrEmpty(feat.name) &&
                                    feat.name.IndexOf("Dither", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!isDither)
                    {
                        FieldInfo passMatFi = feat.GetType().GetField("passMaterial", AllInstanceFlags);
                        Material passMat = passMatFi != null ? passMatFi.GetValue(feat) as Material : null;
                        if (passMat != null &&
                            ((passMat.name != null && passMat.name.IndexOf("Dither", StringComparison.OrdinalIgnoreCase) >= 0) ||
                             (passMat.shader != null && passMat.shader.name != null && passMat.shader.name.IndexOf("Dither", StringComparison.OrdinalIgnoreCase) >= 0)))
                        {
                            isDither = true;
                        }
                    }

                    if (isDither)
                    {
                        ditheringBaselines.Add(new FeatureActiveBaseline
                        {
                            feature = feat,
                            wasActive = feat.isActive
                        });
                    }
                    continue;
                }

                if (typeName.IndexOf("ScreenSpaceAmbientOcclusion", StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                FieldInfo settingsField = feat.GetType().GetField("m_Settings", AllInstanceFlags);
                object settingsObj = settingsField != null ? settingsField.GetValue(feat) : null;
                FieldInfo downsampleField = settingsObj != null ? settingsObj.GetType().GetField("Downsample", AllInstanceFlags) : null;
                FieldInfo intensityField = settingsObj != null ? settingsObj.GetType().GetField("Intensity", AllInstanceFlags) : null;
                bool wasDownsampled = false;
                if (settingsObj != null && downsampleField != null && downsampleField.FieldType == typeof(bool))
                {
                    wasDownsampled = (bool)downsampleField.GetValue(settingsObj);
                }
                float baseIntensity = 3.0f;
                if (settingsObj != null && intensityField != null && intensityField.FieldType == typeof(float))
                {
                    baseIntensity = (float)intensityField.GetValue(settingsObj);
                }

                ssaoBaselines.Add(new SsaoBaseline
                {
                    feature = feat,
                    wasActive = feat.isActive,
                    settingsObj = settingsObj,
                    downsampleField = downsampleField,
                    wasDownsampled = wasDownsampled,
                    intensityField = intensityField,
                    baseIntensity = baseIntensity
                });
            }
        }
    }

    private static void SetReflectionValue(object target, FieldInfo fi, object val)
    {
        if (target == null || fi == null || val == null) return;
        try
        {
            if (fi.FieldType.IsEnum && !(val.GetType().IsEnum))
            {
                fi.SetValue(target, Enum.ToObject(fi.FieldType, Convert.ToInt32(val)));
            }
            else
            {
                fi.SetValue(target, val);
            }
        }
        catch { }
    }

    private static int GetBaselineInt(object boxedVal, int fallback)
    {
        if (boxedVal == null) return fallback;
        try { return Convert.ToInt32(boxedVal); }
        catch { return fallback; }
    }

    public static void ApplyResolutionLevel(int level)
    {
        level = Mathf.Clamp(level, MinResolutionLevel, MaxResolutionLevel);
        CaptureBaselinesIfNeeded();

        // Resolution / Render Scale per tier (keep TV RenderTexture resolution untouched)
        float targetCombinedScale;
        switch (level)
        {
            case 0: targetCombinedScale = 0.40f; break;
            case 1: targetCombinedScale = 0.55f; break;
            case 2: targetCombinedScale = 0.70f; break;
            case 3: targetCombinedScale = 0.85f; break;
            default: targetCombinedScale = baseUrpRenderScale; break;
        }

        float urpRenderScale;
#if !UNITY_EDITOR && !UNITY_WEBGL
        if (Screen.fullScreenMode != FullScreenMode.Windowed && nativeScreenWidth > 0 && nativeScreenHeight > 0)
        {
            float displayResScale;
            if (level >= 4)
            {
                displayResScale = 1.0f;
                urpRenderScale = baseUrpRenderScale;
            }
            else
            {
                displayResScale = Mathf.Sqrt(targetCombinedScale);
                urpRenderScale = Mathf.Clamp(targetCombinedScale / displayResScale, 0.35f, 1.0f);
            }

            int targetW = Mathf.Max(320, Mathf.RoundToInt(nativeScreenWidth * displayResScale));
            int targetH = Mathf.Max(240, Mathf.RoundToInt(nativeScreenHeight * displayResScale));
            if (Screen.width != targetW || Screen.height != targetH)
            {
                Screen.SetResolution(targetW, targetH, Screen.fullScreenMode);
            }
        }
        else
        {
            urpRenderScale = targetCombinedScale;
        }
#else
        urpRenderScale = targetCombinedScale;
#endif
        activeUrpRenderScale = urpRenderScale;

        UniversalRenderPipelineAsset urp = GetActiveUrpAsset();
        if (urp != null)
        {
            urp.renderScale = urpRenderScale;
            urp.upscalingFilter = level >= 4 ? baseUrpUpscalingFilter : UpscalingFilterSelection.Linear;
        }
    }

    public static void ApplyDrawnShaderEnabled(bool enabled)
    {
        DrawnShaderRuntime.SetActive(enabled);
    }

    public static void ApplyPixelationEnabled(bool enabled)
    {
        CaptureBaselinesIfNeeded();
        HealPipelineRenderers(GetActiveUrpAsset());

        for (int i = 0; i < pixelationBaselines.Count; i++)
        {
            PixelationBaseline p = pixelationBaselines[i];
            if (p.feature == null) continue;

            if (enabled)
            {
                const int targetRes = 440;
                if (p.settingsObj != null && p.resolutionField != null)
                {
                    try { p.resolutionField.SetValue(p.settingsObj, targetRes); } catch { }
                }

                bool renderEventChanged = false;
                if (p.settingsObj != null && p.renderEventField != null && p.renderEventField.FieldType == typeof(RenderPassEvent))
                {
                    try
                    {
                        RenderPassEvent curEvent = (RenderPassEvent)p.renderEventField.GetValue(p.settingsObj);
                        if (curEvent != RenderPassEvent.BeforeRenderingTransparents)
                        {
                            p.renderEventField.SetValue(p.settingsObj, RenderPassEvent.BeforeRenderingTransparents);
                            renderEventChanged = true;
                        }
                    }
                    catch { }
                }

                if (p.effectMaterial != null && p.effectMaterial.HasProperty("_PixelSize"))
                {
                    p.effectMaterial.SetFloat("_PixelSize", 1f / targetRes);
                }

                if (renderEventChanged)
                {
                    p.feature.Create();
                }
                else
                {
                    MethodInfo setMatProps = p.feature.GetType().GetMethod("SetMaterialProperties", AllInstanceFlags);
                    if (setMatProps != null)
                    {
                        try { setMatProps.Invoke(p.feature, null); } catch { }
                    }
                }

                p.feature.SetActive(true);
            }
            else
            {
                p.feature.SetActive(false);
            }
        }
    }

    public static void ApplyQualityLevel(int level)
    {
        level = Mathf.Clamp(level, MinQualityLevel, MaxQualityLevel);
        CaptureBaselinesIfNeeded();

        Shader.SetGlobalFloat(DrawnShaderFastModeId, level <= 2 ? 1f : 0f);

        // 1. QualitySettings globals (Resolution/RenderScale handled separately by ApplyResolutionLevel)
        if (level >= 4)
        {
            QualitySettings.shadows = baseQsShadows;
            QualitySettings.shadowResolution = baseQsShadowRes;
            QualitySettings.shadowDistance = baseQsShadowDist;
            QualitySettings.shadowCascades = baseQsShadowCascades;
            QualitySettings.shadowmaskMode = baseQsShadowmaskMode;
            QualitySettings.antiAliasing = baseQsAA;
            QualitySettings.globalTextureMipmapLimit = baseQsMipLimit;
            QualitySettings.anisotropicFiltering = baseQsAniso;
            QualitySettings.lodBias = baseQsLodBias;
            QualitySettings.skinWeights = baseQsSkinWeights;
            QualitySettings.realtimeReflectionProbes = baseQsRealtimeProbes;
            QualitySettings.softVegetation = baseQsSoftVeg;
            QualitySettings.softParticles = baseQsSoftParticles;
            QualitySettings.particleRaycastBudget = baseQsParticleBudget;
        }
        else if (level == 3)
        {
            QualitySettings.shadows = baseQsShadows;
            QualitySettings.shadowResolution = UnityEngine.ShadowResolution.High;
            QualitySettings.shadowDistance = baseQsShadowDist;
            QualitySettings.shadowCascades = Mathf.Min(Mathf.Max(1, baseQsShadowCascades), 2);
            QualitySettings.shadowmaskMode = baseQsShadowmaskMode;
            QualitySettings.antiAliasing = Mathf.Min(baseQsAA, 2);
            QualitySettings.globalTextureMipmapLimit = 0;
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
            QualitySettings.lodBias = 1.6f;
            QualitySettings.skinWeights = SkinWeights.FourBones;
            QualitySettings.realtimeReflectionProbes = baseQsRealtimeProbes;
            QualitySettings.softVegetation = baseQsSoftVeg;
            QualitySettings.softParticles = baseQsSoftParticles;
            QualitySettings.particleRaycastBudget = 192;
        }
        else if (level == 2)
        {
            QualitySettings.shadows = UnityEngine.ShadowQuality.HardOnly;
            QualitySettings.shadowResolution = UnityEngine.ShadowResolution.Medium;
            QualitySettings.shadowDistance = Mathf.Min(baseQsShadowDist, 18f);
            QualitySettings.shadowCascades = 1;
            QualitySettings.shadowmaskMode = ShadowmaskMode.Shadowmask;
            QualitySettings.antiAliasing = 0;
            QualitySettings.globalTextureMipmapLimit = 0;
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.Enable;
            QualitySettings.lodBias = 1.2f;
            QualitySettings.skinWeights = SkinWeights.TwoBones;
            QualitySettings.realtimeReflectionProbes = false;
            QualitySettings.softVegetation = false;
            QualitySettings.softParticles = false;
            QualitySettings.particleRaycastBudget = 96;
        }
        else if (level == 1)
        {
            QualitySettings.shadows = UnityEngine.ShadowQuality.HardOnly;
            QualitySettings.shadowResolution = UnityEngine.ShadowResolution.Low;
            QualitySettings.shadowDistance = 0f;
            QualitySettings.shadowCascades = 1;
            QualitySettings.shadowmaskMode = ShadowmaskMode.Shadowmask;
            QualitySettings.antiAliasing = 0;
            QualitySettings.globalTextureMipmapLimit = 0;
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.Disable;
            QualitySettings.lodBias = 0.85f;
            QualitySettings.skinWeights = SkinWeights.TwoBones;
            QualitySettings.realtimeReflectionProbes = false;
            QualitySettings.softVegetation = false;
            QualitySettings.softParticles = false;
            QualitySettings.particleRaycastBudget = 32;
        }
        else
        {
            QualitySettings.shadows = UnityEngine.ShadowQuality.HardOnly;
            QualitySettings.shadowResolution = UnityEngine.ShadowResolution.Low;
            QualitySettings.shadowDistance = 0f;
            QualitySettings.shadowCascades = 1;
            QualitySettings.shadowmaskMode = ShadowmaskMode.Shadowmask;
            QualitySettings.antiAliasing = 0;
            QualitySettings.globalTextureMipmapLimit = 1;
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.Disable;
            QualitySettings.lodBias = 0.55f;
            QualitySettings.skinWeights = SkinWeights.OneBone;
            QualitySettings.realtimeReflectionProbes = false;
            QualitySettings.softVegetation = false;
            QualitySettings.softParticles = false;
            QualitySettings.particleRaycastBudget = 8;
        }

        // 3. UniversalRenderPipelineAsset settings (do not overwrite upscalingFilter controlled by ApplyResolutionLevel)
        UniversalRenderPipelineAsset urp = GetActiveUrpAsset();
        if (urp != null)
        {
            // Zero shaders sample _CameraOpaqueTexture; disable across all tiers
            urp.supportsCameraOpaqueTexture = false;
            // Depth prepass/copy only needed when SSAO or soft particles are active (Tier >= 2)
            urp.supportsCameraDepthTexture = level >= 2 && baseUrpDepthTex;

            if (level >= 4)
            {
                urp.msaaSampleCount = baseUrpMsaa;
                urp.shadowDistance = baseUrpShadowDist;
                urp.shadowCascadeCount = baseUrpShadowCascades;

                SetReflectionValue(urp, fiMainLightShadows, baseMainLightShadowsObj);
                SetReflectionValue(urp, fiMainLightShadowRes, baseMainLightShadowResObj);
                SetReflectionValue(urp, fiAddLightShadows, baseAddLightShadowsObj);
                SetReflectionValue(urp, fiAddLightShadowRes, baseAddLightShadowResObj);
                SetReflectionValue(urp, fiSoftShadows, baseSoftShadowsObj);
                SetReflectionValue(urp, fiAnyShadows, baseAnyShadowsObj);
            }
            else if (level == 3)
            {
                urp.msaaSampleCount = Mathf.Min(baseUrpMsaa, 2);
                urp.shadowDistance = baseUrpShadowDist;
                urp.shadowCascadeCount = Mathf.Min(Mathf.Max(1, baseUrpShadowCascades), 2);

                int baseMainRes = GetBaselineInt(baseMainLightShadowResObj, 512);
                int baseAddRes = GetBaselineInt(baseAddLightShadowResObj, 4096);
                bool mainShadowsOn = baseMainLightShadowsObj is bool bMain ? bMain : true;
                bool addShadowsOn = baseAddLightShadowsObj is bool bAdd ? bAdd : true;

                SetReflectionValue(urp, fiMainLightShadows, mainShadowsOn);
                SetReflectionValue(urp, fiMainLightShadowRes, baseMainRes);
                SetReflectionValue(urp, fiAddLightShadows, addShadowsOn);
                SetReflectionValue(urp, fiAddLightShadowRes, baseAddRes);
                SetReflectionValue(urp, fiSoftShadows, false);
                SetReflectionValue(urp, fiAnyShadows, mainShadowsOn || addShadowsOn);
            }
            else if (level == 2)
            {
                urp.msaaSampleCount = 1;
                urp.shadowDistance = Mathf.Min(baseUrpShadowDist, 18f);
                urp.shadowCascadeCount = 1;

                int baseMainRes = GetBaselineInt(baseMainLightShadowResObj, 512);
                bool mainShadowsOn = baseMainLightShadowsObj is bool bMain ? bMain : true;

                SetReflectionValue(urp, fiMainLightShadows, mainShadowsOn);
                SetReflectionValue(urp, fiMainLightShadowRes, Mathf.Min(baseMainRes, 512));
                SetReflectionValue(urp, fiAddLightShadows, false);
                SetReflectionValue(urp, fiAddLightShadowRes, 512);
                SetReflectionValue(urp, fiSoftShadows, false);
                SetReflectionValue(urp, fiAnyShadows, mainShadowsOn);
            }
            else
            {
                // Disable realtime shadowmap passes while keeping Light.shadows = Hard on Mixed lights so SHADOWS_SHADOWMASK stays active
                urp.msaaSampleCount = 1;
                urp.shadowDistance = 0f;
                urp.shadowCascadeCount = 1;

                SetReflectionValue(urp, fiMainLightShadows, false);
                SetReflectionValue(urp, fiMainLightShadowRes, 256);
                SetReflectionValue(urp, fiAddLightShadows, false);
                SetReflectionValue(urp, fiAddLightShadowRes, 256);
                SetReflectionValue(urp, fiSoftShadows, false);
                SetReflectionValue(urp, fiAnyShadows, false);
            }
        }

        // 4. SSAO feature downsampling / toggling (compensate intensity when downsampled so AO blur never darkens the room)
        for (int i = 0; i < ssaoBaselines.Count; i++)
        {
            SsaoBaseline b = ssaoBaselines[i];
            if (b.feature == null) continue;

            if (level >= 3)
            {
                b.feature.SetActive(b.wasActive);
                if (b.settingsObj != null && b.downsampleField != null)
                {
                    try { b.downsampleField.SetValue(b.settingsObj, b.wasDownsampled); } catch { }
                }
                if (b.settingsObj != null && b.intensityField != null)
                {
                    try { b.intensityField.SetValue(b.settingsObj, b.baseIntensity); } catch { }
                }
            }
            else if (level == 2)
            {
                b.feature.SetActive(b.wasActive);
                if (b.settingsObj != null && b.downsampleField != null)
                {
                    try { b.downsampleField.SetValue(b.settingsObj, true); } catch { }
                }
                if (b.settingsObj != null && b.intensityField != null)
                {
                    try { b.intensityField.SetValue(b.settingsObj, b.baseIntensity * 0.62f); } catch { }
                }
            }
            else
            {
                b.feature.SetActive(false);
            }
        }

        // Disable unused DecalRendererFeature across all tiers (zero DecalProjectors exist in project)
        for (int i = 0; i < decalBaselines.Count; i++)
        {
            FeatureActiveBaseline b = decalBaselines[i];
            if (b.feature != null && b.feature.isActive)
            {
                b.feature.SetActive(false);
            }
        }

        // Disable Dithering fullscreen pass on Tier 0-1 (low-end / no-GPU WebGL); preserve URP_CRT everywhere
        for (int i = 0; i < ditheringBaselines.Count; i++)
        {
            FeatureActiveBaseline b = ditheringBaselines[i];
            if (b.feature != null)
            {
                b.feature.SetActive(level >= 2 ? b.wasActive : false);
            }
        }

        // Adjust runtime Volume post-processing tiers without mutating sharedProfile assets
        ApplyVolumeQualityTier(level);

        // 5. Scene Lights
        Light[] lights = UnityEngine.Object.FindObjectsOfType<Light>(true);
        for (int i = 0; i < lights.Length; i++)
        {
            Light l = lights[i];
            if (l == null) continue;
            int id = l.GetInstanceID();
            if (!originalLightShadows.TryGetValue(id, out LightShadows origShadow))
            {
                origShadow = l.shadows;
                originalLightShadows[id] = origShadow;
            }

            if (origShadow == LightShadows.None) continue;
            bool keepShadowsForShadowmask = l.bakingOutput.lightmapBakeType == LightmapBakeType.Mixed || l.bakingOutput.isBaked;
            if (level >= 3)
            {
                l.shadows = origShadow;
            }
            else if (level >= 1 || keepShadowsForShadowmask)
            {
                l.shadows = LightShadows.Hard;
            }
            else
            {
                l.shadows = LightShadows.None;
            }
        }

        // 6. Scene Cameras (MSAA + URP Antialiasing)
        Camera[] cameras = UnityEngine.Object.FindObjectsOfType<Camera>(true);
        for (int i = 0; i < cameras.Length; i++)
        {
            Camera cam = cameras[i];
            if (cam == null) continue;
            int id = cam.GetInstanceID();

            if (!originalCamAllowMSAA.TryGetValue(id, out bool origAllowMsaa))
            {
                origAllowMsaa = cam.allowMSAA;
                originalCamAllowMSAA[id] = origAllowMsaa;
            }
            cam.allowMSAA = level >= 3 && origAllowMsaa;

            UniversalAdditionalCameraData uacd = cam.GetComponent<UniversalAdditionalCameraData>();
            if (uacd != null)
            {
                if (!originalCamAA.TryGetValue(id, out AntialiasingMode origAA))
                {
                    origAA = uacd.antialiasing;
                    originalCamAA[id] = origAA;
                }
                if (!originalCamAAQuality.TryGetValue(id, out AntialiasingQuality origAAQ))
                {
                    origAAQ = uacd.antialiasingQuality;
                    originalCamAAQuality[id] = origAAQ;
                }

                if (level >= 4)
                {
                    uacd.antialiasing = origAA;
                    uacd.antialiasingQuality = origAAQ;
                }
                else if (level == 3)
                {
                    uacd.antialiasing = origAA;
                    uacd.antialiasingQuality = origAAQ > AntialiasingQuality.Medium ? AntialiasingQuality.Medium : origAAQ;
                }
                else if (level == 2)
                {
                    uacd.antialiasing = origAA != AntialiasingMode.None ? AntialiasingMode.FastApproximateAntialiasing : AntialiasingMode.None;
                    uacd.antialiasingQuality = AntialiasingQuality.Low;
                }
                else
                {
                    uacd.antialiasing = AntialiasingMode.None;
                }
            }
        }

        // 7. TV RenderTexture scale on DVDLogoBouncer (keep native 1.0x so Resolution slider only scales Main Camera once)
        const float tvMult = 1.0f;
        DVDLogoBouncer[] bouncers = UnityEngine.Object.FindObjectsOfType<DVDLogoBouncer>(true);
        for (int i = 0; i < bouncers.Length; i++)
        {
            DVDLogoBouncer b = bouncers[i];
            if (b == null) continue;
            int id = b.GetInstanceID();
            if (!originalTvResScale.TryGetValue(id, out float origScale))
            {
                origScale = b.resolutionScale;
                originalTvResScale[id] = origScale;
            }

            b.SetQualityResolutionMultiplier(tvMult);
        }

        // 8. Protect baked lightmaps and shadowmasks from globalTextureMipmapLimit dark UV gutter bleed
        ProtectBakedLightmapsFromMipmapLimit();
    }

    private static void ApplyVolumeQualityTier(int level)
    {
        if (!Application.isPlaying) return;

        Volume[] volumes = UnityEngine.Object.FindObjectsOfType<Volume>(true);
        for (int i = 0; i < volumes.Length; i++)
        {
            Volume vol = volumes[i];
            if (vol == null) continue;

            VolumeProfile shared = vol.sharedProfile;
            if (shared == null) continue;

            int sharedId = shared.GetInstanceID();
            if (!volumeProfileBaselines.TryGetValue(sharedId, out VolumeProfileBaseline baseline))
            {
                baseline = default;
                if (shared.TryGet(out Bloom sharedBloom))
                {
                    baseline.hasBloom = true;
                    baseline.bloomActive = sharedBloom.active;
                    baseline.bloomDownscale = sharedBloom.downscale.value;
                    baseline.bloomHighQuality = sharedBloom.highQualityFiltering.value;
                    baseline.bloomMaxIterations = sharedBloom.maxIterations.value;
                }
                if (shared.TryGet(out FilmGrain sharedGrain))
                {
                    baseline.hasFilmGrain = true;
                    baseline.filmGrainActive = sharedGrain.active;
                }
                if (shared.TryGet(out ChromaticAberration sharedCa))
                {
                    baseline.hasChromaticAberration = true;
                    baseline.chromaticAberrationActive = sharedCa.active;
                }
                volumeProfileBaselines[sharedId] = baseline;
            }

            if (!baseline.hasBloom && !baseline.hasFilmGrain && !baseline.hasChromaticAberration)
                continue;

            VolumeProfile runtimeProfile = vol.profile;
            if (runtimeProfile == null) continue;

            if (baseline.hasBloom && runtimeProfile.TryGet(out Bloom bloom))
            {
                if (level >= 4)
                {
                    bloom.active = baseline.bloomActive;
                    bloom.downscale.value = baseline.bloomDownscale;
                    bloom.highQualityFiltering.value = baseline.bloomHighQuality;
                    bloom.maxIterations.value = baseline.bloomMaxIterations;
                }
                else if (level == 3)
                {
                    bloom.active = baseline.bloomActive;
                    bloom.downscale.value = BloomDownscaleMode.Quarter;
                    bloom.highQualityFiltering.value = false;
                    bloom.maxIterations.value = Mathf.Min(baseline.bloomMaxIterations, 5);
                }
                else if (level == 2)
                {
                    bloom.active = baseline.bloomActive;
                    bloom.downscale.value = BloomDownscaleMode.Quarter;
                    bloom.highQualityFiltering.value = false;
                    bloom.maxIterations.value = Mathf.Min(baseline.bloomMaxIterations, 4);
                }
                else
                {
                    bloom.active = false;
                }
            }

            if (baseline.hasFilmGrain && runtimeProfile.TryGet(out FilmGrain grain))
            {
                grain.active = level >= 3 && baseline.filmGrainActive;
            }

            if (baseline.hasChromaticAberration && runtimeProfile.TryGet(out ChromaticAberration ca))
            {
                ca.active = level >= 2 && baseline.chromaticAberrationActive;
            }
        }
    }

    public static IEnumerator RunStartupBenchmarkCoroutine(Action<float> onProgress = null)
    {
        if (hasRunSessionBenchmark || PlayerPrefs.GetInt(AutoBenchmarkVersionPrefKey, 0) >= CurrentAutoBenchmarkVersion)
        {
            hasRunSessionBenchmark = true;
            onProgress?.Invoke(1f);
            yield break;
        }

        hasRunSessionBenchmark = true;
        EvaluateHardwareCeilings(out bool isSoftwareOrNoGpu, out int maxQuality, out int maxResolution, out bool recommendDrawn);

        if (isSoftwareOrNoGpu)
        {
            ApplyBenchmarkRecommendation(0, 0, false);
            onProgress?.Invoke(1f);
            yield break;
        }

        const int WarmupFrames = 2;
        const int MeasureFrames = 12;
        const int TotalFrames = WarmupFrames + MeasureFrames;
        const int PassesPerFrame = 8;

        int probeW = Mathf.Clamp(Screen.width, 640, 1280);
        int probeH = Mathf.Clamp(Screen.height, 360, 720);

        RenderTexture rtA = null;
        RenderTexture rtB = null;
        Material probeMat = null;

        try
        {
            rtA = RenderTexture.GetTemporary(probeW, probeH, 0, RenderTextureFormat.Default);
            rtB = RenderTexture.GetTemporary(probeW, probeH, 0, RenderTextureFormat.Default);

            Shader crtShader = Shader.Find("Hidden/Custom/URP_CRT");
            if (crtShader != null)
            {
                probeMat = new Material(crtShader);
                probeMat.hideFlags = HideFlags.HideAndDontSave;
            }
        }
        catch
        {
            CleanupBenchmarkResources(rtA, rtB, probeMat);
            ApplyBenchmarkRecommendation(
                Mathf.Min(2, maxQuality),
                Mathf.Min(2, maxResolution),
                recommendDrawn);
            onProgress?.Invoke(1f);
            yield break;
        }

        List<double> frameSamples = new List<double>(MeasureFrames);
        Stopwatch frameSw = new Stopwatch();
        int slowStreak = 0;

        for (int frame = 0; frame < TotalFrames; frame++)
        {
            frameSw.Restart();
            RunProbePasses(rtA, rtB, probeMat, PassesPerFrame);

            onProgress?.Invoke((float)(frame + 1) / TotalFrames);
            yield return null;

            frameSw.Stop();
            double elapsedMs = frameSw.Elapsed.TotalMilliseconds;

            if (frame >= WarmupFrames)
            {
                frameSamples.Add(elapsedMs);
                if (elapsedMs > 48.0)
                {
                    slowStreak++;
                    if (slowStreak >= 2)
                    {
                        break;
                    }
                }
                else
                {
                    slowStreak = 0;
                }
            }
        }

        CleanupBenchmarkResources(rtA, rtB, probeMat);

        double medianMs = 20.0;
        if (frameSamples.Count > 0)
        {
            frameSamples.Sort();
            medianMs = frameSamples[frameSamples.Count / 2];
        }

        int chosenQuality;
        int chosenResolution;
        bool chosenDrawn;

        if (medianMs >= 42.0)
        {
            chosenQuality = 0;
            chosenResolution = 0;
            chosenDrawn = false;
        }
        else if (medianMs >= 27.0)
        {
            chosenQuality = 1;
            chosenResolution = 1;
            chosenDrawn = false;
        }
        else if (medianMs >= 20.0)
        {
            chosenQuality = 2;
            chosenResolution = 2;
            chosenDrawn = true;
        }
        else if (medianMs >= 18.0)
        {
            chosenQuality = 3;
            chosenResolution = 3;
            chosenDrawn = true;
        }
        else
        {
            chosenQuality = 4;
            chosenResolution = 4;
            chosenDrawn = true;
        }

        chosenQuality = Mathf.Clamp(chosenQuality, MinQualityLevel, maxQuality);
        chosenResolution = Mathf.Clamp(chosenResolution, MinResolutionLevel, maxResolution);
        if (!recommendDrawn && chosenQuality <= 1)
        {
            chosenDrawn = false;
        }

        ApplyBenchmarkRecommendation(chosenQuality, chosenResolution, chosenDrawn);
        onProgress?.Invoke(1f);
    }

    private static void RunProbePasses(RenderTexture rtA, RenderTexture rtB, Material probeMat, int passes)
    {
        if (rtA == null || rtB == null) return;
        try
        {
            if (probeMat != null)
            {
                Shader.SetGlobalFloat("_GlobalACESAmount", 0.72f);
                Shader.SetGlobalFloat("_GlobalACESExposure", -0.69f);
                Shader.SetGlobalFloat("_GlobalACESContrast", 1.11f);
                Shader.SetGlobalFloat("_GlobalACESSaturation", 1.32f);
            }

            for (int p = 0; p < passes; p++)
            {
                RenderTexture src = (p & 1) == 0 ? rtA : rtB;
                RenderTexture dst = (p & 1) == 0 ? rtB : rtA;
                if (probeMat != null)
                {
                    Graphics.Blit(src, dst, probeMat);
                }
                else
                {
                    Graphics.Blit(src, dst);
                }
            }
        }
        catch { }
        finally
        {
            if (probeMat != null)
            {
                AdjustableACESEffect.ResetGlobalACESUniformsIfUnused();
            }
        }
    }

    private static void CleanupBenchmarkResources(RenderTexture rtA, RenderTexture rtB, Material probeMat)
    {
        if (rtA != null) RenderTexture.ReleaseTemporary(rtA);
        if (rtB != null) RenderTexture.ReleaseTemporary(rtB);
        if (probeMat != null) UnityEngine.Object.Destroy(probeMat);
        AdjustableACESEffect.ResetGlobalACESUniformsIfUnused();
    }

    private static void ApplyBenchmarkRecommendation(int quality, int resolution, bool drawnShader)
    {
        SetQualityLevel(quality);
        SetResolutionLevel(resolution);
        SetDrawnShaderEnabled(drawnShader);

        PlayerPrefs.SetInt(AutoBenchmarkVersionPrefKey, CurrentAutoBenchmarkVersion);
        PlayerPrefs.Save();
    }

    private static void EvaluateHardwareCeilings(out bool isSoftwareOrNoGpu, out int maxQuality, out int maxResolution, out bool recommendDrawn)
    {
        string gpuName = (SystemInfo.graphicsDeviceName ?? string.Empty).ToLowerInvariant();
        string gpuVendor = (SystemInfo.graphicsDeviceVendor ?? string.Empty).ToLowerInvariant();
        int cpuThreads = SystemInfo.processorCount;
        int vramMB = SystemInfo.graphicsMemorySize;

        isSoftwareOrNoGpu =
            SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null ||
            gpuName.Contains("swiftshader") ||
            gpuName.Contains("llvmpipe") ||
            gpuName.Contains("softpipe") ||
            gpuName.Contains("microsoft basic render") ||
            gpuName.Contains("basic render driver") ||
            gpuName.Contains("gdi generic") ||
            gpuName.Contains("warp") ||
            gpuName.Contains("mesa offscreen") ||
            gpuVendor.Contains("swiftshader") ||
            (gpuName.Contains("software") && !gpuName.Contains("nvidia") && !gpuName.Contains("radeon") && !gpuName.Contains("geforce"));

        if (isSoftwareOrNoGpu)
        {
            maxQuality = 0;
            maxResolution = 0;
            recommendDrawn = false;
            return;
        }

        bool isLowEndOrIntegrated =
            Application.isMobilePlatform ||
            gpuName.Contains("intel(r) uhd") ||
            gpuName.Contains("intel uhd") ||
            gpuName.Contains("intel(r) hd") ||
            gpuName.Contains("intel hd") ||
            gpuName.Contains("hd graphics") ||
            gpuName.Contains("uhd graphics") ||
            gpuName.Contains("iris") ||
            gpuName.Contains("mali") ||
            gpuName.Contains("adreno") ||
            gpuName.Contains("powervr") ||
            gpuName.Contains("apple gpu") ||
            gpuName.Contains("apple a") ||
            gpuName.Contains("radeon(tm) vega") ||
            gpuName.Contains("radeon graphics") ||
            gpuName.Contains("vega ") ||
            gpuName.Contains("mx1") ||
            gpuName.Contains("mx2") ||
            gpuName.Contains("virgl") ||
            gpuName.Contains("vmware") ||
            cpuThreads <= 4 ||
            (vramMB > 0 && vramMB <= 512);

        if (isLowEndOrIntegrated)
        {
            maxQuality = 2;
            maxResolution = (Screen.width * Screen.height > 2500000 || Application.isMobilePlatform) ? 2 : 3;
            recommendDrawn = true;
            return;
        }

        maxQuality = MaxQualityLevel;
        maxResolution = MaxResolutionLevel;
        recommendDrawn = true;
    }

    private static void ProtectBakedLightmapsFromMipmapLimit()
    {
        LightmapData[] maps = LightmapSettings.lightmaps;
        if (maps == null) return;

        for (int i = 0; i < maps.Length; i++)
        {
            LightmapData d = maps[i];
            if (d == null) continue;
            if (d.lightmapColor != null && d.lightmapColor.isReadable) d.lightmapColor.ignoreMipmapLimit = true;
            if (d.lightmapDir != null && d.lightmapDir.isReadable) d.lightmapDir.ignoreMipmapLimit = true;
            if (d.shadowMask != null && d.shadowMask.isReadable) d.shadowMask.ignoreMipmapLimit = true;
        }
    }
}
