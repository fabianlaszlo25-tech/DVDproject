using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// Global runtime Quality manager driven by the stepped "Quality" slider in Main Menu & Pause Menu.
/// Preserves 100% of authored visuals at ULTRA (tier 4, default) and scales down:
/// - Combined screen resolution / URP renderScale / TV RenderTexture resolutionScale
/// - Shadow quality, cascades, distance, soft shadows, and shadowmap resolutions
/// - MSAA & camera post anti-aliasing
/// - SSAO half-res downsampling / toggle
/// - Texture mipmap limit, anisotropic filtering, LOD bias, skin weights, reflection probes, soft particles, and particle raycast budget
/// </summary>
public static class GlobalQualitySettings
{
    public const string QualityPrefKey = "Settings_QualityLevel";

    public const int MinQualityLevel = 0; // VERY LOW
    public const int MaxQualityLevel = 4; // ULTRA
    public const int DefaultQualityLevel = 4;

    private static int cachedQualityLevel = -1;
    private static bool hasSubscribedEvents = false;
    private static bool hasCapturedBaselines = false;

    // Native resolution captured before any Screen.SetResolution call
    private static int nativeScreenWidth = 0;
    private static int nativeScreenHeight = 0;

    // Captured QualitySettings baselines
    private static UnityEngine.ShadowQuality baseQsShadows;
    private static UnityEngine.ShadowResolution baseQsShadowRes;
    private static float baseQsShadowDist;
    private static int baseQsShadowCascades;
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
    private static UpscalingFilterSelection baseUrpUpscalingFilter = UpscalingFilterSelection.Auto;
    private static int baseUrpMsaa = 1;
    private static float baseUrpShadowDist = 50f;
    private static int baseUrpShadowCascades = 2;

    // Reflection fields for non-public URP shadow settings
    private static readonly BindingFlags AllInstanceFlags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private static FieldInfo fiMainLightShadows;
    private static FieldInfo fiMainLightShadowRes;
    private static FieldInfo fiAddLightShadows;
    private static FieldInfo fiAddLightShadowRes;
    private static FieldInfo fiSoftShadows;
    private static FieldInfo fiRendererDataList;

    private static object baseMainLightShadowsObj;
    private static object baseMainLightShadowResObj;
    private static object baseAddLightShadowsObj;
    private static object baseAddLightShadowResObj;
    private static object baseSoftShadowsObj;

    // Captured SSAO baselines across ScriptableRendererData assets
    private struct SsaoBaseline
    {
        public ScriptableRendererFeature feature;
        public bool wasActive;
        public object settingsObj;
        public FieldInfo downsampleField;
        public bool wasDownsampled;
    }

    private static readonly List<SsaoBaseline> ssaoBaselines = new List<SsaoBaseline>();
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

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void InitializeAfterSceneLoad()
    {
        EnsureEventSubscriptions();
        CaptureBaselinesIfNeeded();
        ApplyQualityLevel(QualityLevel);
    }

    public static void EnsureEventSubscriptions()
    {
        if (hasSubscribedEvents) return;
        hasSubscribedEvents = true;

        SceneManager.sceneLoaded += OnSceneLoaded;

#if UNITY_EDITOR
        UnityEditor.EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
#endif
    }

#if UNITY_EDITOR
    private static void OnPlayModeStateChanged(UnityEditor.PlayModeStateChange state)
    {
        if (state == UnityEditor.PlayModeStateChange.ExitingPlayMode || state == UnityEditor.PlayModeStateChange.EnteredEditMode)
        {
            RestoreAssetBaselinesForEditorExit();
            originalLightShadows.Clear();
            originalCamAllowMSAA.Clear();
            originalCamAA.Clear();
            originalCamAAQuality.Clear();
            originalTvResScale.Clear();
        }
    }

    private static void RestoreAssetBaselinesForEditorExit()
    {
        if (baselineUrpAsset != null && hasCapturedBaselines)
        {
            baselineUrpAsset.renderScale = baseUrpRenderScale;
            activeUrpRenderScale = baseUrpRenderScale;
            baselineUrpAsset.upscalingFilter = baseUrpUpscalingFilter;
            baselineUrpAsset.msaaSampleCount = baseUrpMsaa;
            baselineUrpAsset.shadowDistance = baseUrpShadowDist;
            baselineUrpAsset.shadowCascadeCount = baseUrpShadowCascades;

            SetReflectionValue(baselineUrpAsset, fiMainLightShadows, baseMainLightShadowsObj);
            SetReflectionValue(baselineUrpAsset, fiMainLightShadowRes, baseMainLightShadowResObj);
            SetReflectionValue(baselineUrpAsset, fiAddLightShadows, baseAddLightShadowsObj);
            SetReflectionValue(baselineUrpAsset, fiAddLightShadowRes, baseAddLightShadowResObj);
            SetReflectionValue(baselineUrpAsset, fiSoftShadows, baseSoftShadowsObj);
        }

        for (int i = 0; i < ssaoBaselines.Count; i++)
        {
            SsaoBaseline b = ssaoBaselines[i];
            if (b.feature == null) continue;
            b.feature.SetActive(b.wasActive);
            if (b.settingsObj != null && b.downsampleField != null)
            {
                try { b.downsampleField.SetValue(b.settingsObj, b.wasDownsampled); } catch { }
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

        CaptureBaselinesIfNeeded();
        ApplyQualityLevel(QualityLevel);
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

    public static void ApplyLoadedSettings()
    {
        EnsureEventSubscriptions();
        CaptureBaselinesIfNeeded();
        ApplyQualityLevel(QualityLevel);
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
        int screenW = Mathf.Max(64, Screen.width);
        int screenH = Mathf.Max(64, Screen.height);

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

            Type urpType = urp.GetType();
            fiMainLightShadows = urpType.GetField("m_MainLightShadowsSupported", AllInstanceFlags);
            fiMainLightShadowRes = urpType.GetField("m_MainLightShadowmapResolution", AllInstanceFlags);
            fiAddLightShadows = urpType.GetField("m_AdditionalLightShadowsSupported", AllInstanceFlags);
            fiAddLightShadowRes = urpType.GetField("m_AdditionalLightsShadowmapResolution", AllInstanceFlags);
            fiSoftShadows = urpType.GetField("m_SoftShadowsSupported", AllInstanceFlags);
            fiRendererDataList = urpType.GetField("m_RendererDataList", AllInstanceFlags);

            baseMainLightShadowsObj = fiMainLightShadows != null ? fiMainLightShadows.GetValue(urp) : null;
            baseMainLightShadowResObj = fiMainLightShadowRes != null ? fiMainLightShadowRes.GetValue(urp) : null;
            baseAddLightShadowsObj = fiAddLightShadows != null ? fiAddLightShadows.GetValue(urp) : null;
            baseAddLightShadowResObj = fiAddLightShadowRes != null ? fiAddLightShadowRes.GetValue(urp) : null;
            baseSoftShadowsObj = fiSoftShadows != null ? fiSoftShadows.GetValue(urp) : null;

            hasCapturedSsao = false;
        }

        if (!hasCapturedSsao && urp != null)
        {
            hasCapturedSsao = true;
            ssaoBaselines.Clear();
            DiscoverSsaoFeatures(urp);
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
                if (typeName.IndexOf("ScreenSpaceAmbientOcclusion", StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                FieldInfo settingsField = feat.GetType().GetField("m_Settings", AllInstanceFlags);
                object settingsObj = settingsField != null ? settingsField.GetValue(feat) : null;
                FieldInfo downsampleField = settingsObj != null ? settingsObj.GetType().GetField("Downsample", AllInstanceFlags) : null;
                bool wasDownsampled = false;
                if (settingsObj != null && downsampleField != null && downsampleField.FieldType == typeof(bool))
                {
                    wasDownsampled = (bool)downsampleField.GetValue(settingsObj);
                }

                ssaoBaselines.Add(new SsaoBaseline
                {
                    feature = feat,
                    wasActive = feat.isActive,
                    settingsObj = settingsObj,
                    downsampleField = downsampleField,
                    wasDownsampled = wasDownsampled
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

    public static void ApplyQualityLevel(int level)
    {
        level = Mathf.Clamp(level, MinQualityLevel, MaxQualityLevel);
        CaptureBaselinesIfNeeded();

        // 1. Resolution / Render Scale / TV RenderTexture multiplier per tier
        float targetCombinedScale;
        float tvResMultiplier;

        switch (level)
        {
            case 0: // VERY LOW
                targetCombinedScale = 0.50f;
                tvResMultiplier = 0.45f;
                break;
            case 1: // LOW
                targetCombinedScale = 0.62f;
                tvResMultiplier = 0.58f;
                break;
            case 2: // MEDIUM
                targetCombinedScale = 0.75f;
                tvResMultiplier = 0.72f;
                break;
            case 3: // HIGH
                targetCombinedScale = 0.88f;
                tvResMultiplier = 0.85f;
                break;
            default: // 4 = ULTRA (exact authored baseline)
                targetCombinedScale = baseUrpRenderScale;
                tvResMultiplier = 1.0f;
                break;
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
                urpRenderScale = Mathf.Clamp(targetCombinedScale / displayResScale, 0.5f, 1.0f);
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

        // 2. QualitySettings globals
        if (level >= 4)
        {
            QualitySettings.shadows = baseQsShadows;
            QualitySettings.shadowResolution = baseQsShadowRes;
            QualitySettings.shadowDistance = baseQsShadowDist;
            QualitySettings.shadowCascades = baseQsShadowCascades;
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
        else
        {
            QualitySettings.shadows = level >= 3 ? UnityEngine.ShadowQuality.All : (level >= 1 ? UnityEngine.ShadowQuality.HardOnly : UnityEngine.ShadowQuality.Disable);
            QualitySettings.shadowResolution = level == 3 ? UnityEngine.ShadowResolution.High
                : (level == 2 ? UnityEngine.ShadowResolution.Medium : UnityEngine.ShadowResolution.Low);
            QualitySettings.shadowDistance = level == 3 ? 38f : (level == 2 ? 26f : (level == 1 ? 16f : 0f));
            QualitySettings.shadowCascades = level == 3 ? Mathf.Min(Mathf.Max(1, baseQsShadowCascades), 2) : (level >= 1 ? 1 : 0);
            QualitySettings.antiAliasing = level == 3 ? Mathf.Min(baseQsAA, 2) : 0;
            QualitySettings.globalTextureMipmapLimit = level >= 2 ? 0 : (level == 1 ? 1 : 2);
            QualitySettings.anisotropicFiltering = level >= 3 ? AnisotropicFiltering.ForceEnable
                : (level == 2 ? AnisotropicFiltering.Enable : AnisotropicFiltering.Disable);
            QualitySettings.lodBias = level == 3 ? 1.6f : (level == 2 ? 1.25f : (level == 1 ? 0.9f : 0.65f));
            QualitySettings.skinWeights = level >= 3 ? SkinWeights.FourBones : (level >= 1 ? SkinWeights.TwoBones : SkinWeights.OneBone);
            QualitySettings.realtimeReflectionProbes = level >= 2;
            QualitySettings.softVegetation = level >= 3;
            QualitySettings.softParticles = level >= 3 && baseQsSoftParticles;
            QualitySettings.particleRaycastBudget = level == 3 ? 192 : (level == 2 ? 128 : (level == 1 ? 64 : 16));
        }

        // 3. UniversalRenderPipelineAsset settings
        UniversalRenderPipelineAsset urp = GetActiveUrpAsset();
        if (urp != null)
        {
            urp.renderScale = urpRenderScale;
            urp.upscalingFilter = level >= 4 ? baseUrpUpscalingFilter : UpscalingFilterSelection.Linear;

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
            }
            else
            {
                urp.msaaSampleCount = level == 3 ? Mathf.Min(baseUrpMsaa, 2) : 1;
                urp.shadowDistance = QualitySettings.shadowDistance;
                urp.shadowCascadeCount = level == 3 ? Mathf.Min(Mathf.Max(1, baseUrpShadowCascades), 2) : 1;

                int baseMainRes = GetBaselineInt(baseMainLightShadowResObj, 512);
                int baseAddRes = GetBaselineInt(baseAddLightShadowResObj, 4096);

                SetReflectionValue(urp, fiMainLightShadows, level >= 1);
                SetReflectionValue(urp, fiMainLightShadowRes, level == 3 ? baseMainRes : (level == 2 ? Mathf.Min(baseMainRes, 512) : 256));
                SetReflectionValue(urp, fiAddLightShadows, level >= 1);
                SetReflectionValue(urp, fiAddLightShadowRes, level == 3 ? Mathf.Min(baseAddRes, 2048)
                    : (level == 2 ? Mathf.Min(baseAddRes, 1024) : (level == 1 ? 512 : 256)));
                SetReflectionValue(urp, fiSoftShadows, level >= 3 ? baseSoftShadowsObj : false);
            }
        }

        // 4. SSAO feature downsampling / toggling
        for (int i = 0; i < ssaoBaselines.Count; i++)
        {
            SsaoBaseline b = ssaoBaselines[i];
            if (b.feature == null) continue;

            if (level >= 4)
            {
                b.feature.SetActive(b.wasActive);
                if (b.settingsObj != null && b.downsampleField != null)
                {
                    try { b.downsampleField.SetValue(b.settingsObj, b.wasDownsampled); } catch { }
                }
            }
            else if (level >= 2)
            {
                b.feature.SetActive(b.wasActive);
                if (b.settingsObj != null && b.downsampleField != null)
                {
                    try { b.downsampleField.SetValue(b.settingsObj, true); } catch { }
                }
            }
            else
            {
                b.feature.SetActive(false);
            }
        }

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
            l.shadows = level >= 3 ? origShadow : (level >= 1 ? LightShadows.Hard : LightShadows.None);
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

        // 7. TV RenderTexture scale on DVDLogoBouncer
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

            b.SetQualityResolutionMultiplier(tvResMultiplier);
        }
    }
}
