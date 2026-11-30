using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Runtime & WebGL controller for the Drawn Shader ("Custom/DrawnShader").
/// Can be called from any script (DrawnShaderRuntime.SetActive(false)) or dropped onto
/// a scene GameObject to toggle the Drawn Shader off automatically on WebGL if desired.
/// Also provides a lightweight helper so dynamically spawned prefabs (like TrashItem)
/// always receive the Drawn Shader overlay material when active, while permanently
/// excluding TV screen contents (DVD logos, background video, minigames, CRT screen).
/// </summary>
public class DrawnShaderRuntime : MonoBehaviour
{
    public const string SHADER_NAME = "Custom/DrawnShader";
    private static readonly int GlobalDisabledPropId = Shader.PropertyToID("_DrawnShaderGlobalDisabled");

    [Header("Runtime & WebGL Toggle")]
    [Tooltip("If true, the Drawn Shader is active at runtime.")]
    public bool drawnShaderActive = true;

    [Tooltip("If checked, automatically disables the Drawn Shader when running in a WebGL build.")]
    public bool autoDisableOnWebGL = false;

    public static bool IsActive { get; private set; } = true;

    private static Material _cachedRuntimeMaterial;
    private static bool _searchedRuntimeMaterial;
    private static bool _sceneHookRegistered;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void ResetOnLoad()
    {
        _cachedRuntimeMaterial = null;
        _searchedRuntimeMaterial = false;
        SetActive(GlobalQualitySettings.DrawnShaderEnabled);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void InitAfterSceneLoad()
    {
        if (!_sceneHookRegistered)
        {
            _sceneHookRegistered = true;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }
        SetActive(GlobalQualitySettings.DrawnShaderEnabled);
        StripFromExcludedInActiveScene();
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        _cachedRuntimeMaterial = null;
        _searchedRuntimeMaterial = false;
        SetActive(GlobalQualitySettings.DrawnShaderEnabled);
        StripFromExcludedInActiveScene();
    }

    public static void SetActive(bool active)
    {
        IsActive = active;
        Shader.SetGlobalFloat(GlobalDisabledPropId, active ? 0.0f : 1.0f);
        if (active)
        {
            StripFromExcludedInActiveScene();
        }
    }

    public static void Toggle()
    {
        SetActive(!IsActive);
    }

    public static bool IsPermanentlyExcluded(Renderer r)
    {
        if (r == null)
            return true;

        if (r.GetComponentInParent<DVDLogoBouncer>(true) != null)
            return true;
        if (r.GetComponentInParent<TVMinigameController>(true) != null)
            return true;
        if (r.GetComponentInParent<ScreenBumper>(true) != null)
            return true;

        bool hasTvAncestor = false;
        bool isSelfNamedScreen = string.Equals(r.gameObject.name, "screen", System.StringComparison.OrdinalIgnoreCase);

        Transform cur = r.transform;
        while (cur != null)
        {
            string n = cur.name;
            if (!string.IsNullOrEmpty(n))
            {
                if (n.IndexOf("DVDLogo", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("bgvideo", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("TVScreen", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("ScreenReticle", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("ScreenStatic", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("DustOverlay", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Minigame", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }

                if (cur != r.transform &&
                    (n.IndexOf("Televisor", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                     n.IndexOf("DVDSetup", System.StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    hasTvAncestor = true;
                }
            }
            cur = cur.parent;
        }

        if (isSelfNamedScreen && hasTvAncestor)
            return true;

        Material[] mats = r.sharedMaterials;
        if (mats != null)
        {
            for (int i = 0; i < mats.Length; i++)
            {
                Material m = mats[i];
                if (m == null || IsDrawnMaterial(m)) continue;

                string sname = m.shader != null ? m.shader.name : string.Empty;
                if (!string.IsNullOrEmpty(sname) &&
                    (sname.IndexOf("URP_CRT", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                     sname.IndexOf("CRT", System.StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    return true;
                }

                if ((m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap") is RenderTexture) ||
                    (m.HasProperty("_MainTex") && m.GetTexture("_MainTex") is RenderTexture))
                {
                    return true;
                }
            }
        }

        return false;
    }

    public static void StripFromExcludedInActiveScene()
    {
        if (!Application.isPlaying)
            return;

        Renderer[] renderers = FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (r == null || !IsPermanentlyExcluded(r))
                continue;

            Material[] mats = r.sharedMaterials;
            if (mats == null || mats.Length == 0)
                continue;

            bool hasDrawn = false;
            List<Material> kept = null;
            for (int m = 0; m < mats.Length; m++)
            {
                if (IsDrawnMaterial(mats[m]))
                {
                    hasDrawn = true;
                }
                else if (mats[m] != null)
                {
                    if (kept == null) kept = new List<Material>(mats.Length);
                    kept.Add(mats[m]);
                }
            }

            // Only strip DrawnShader if at least 1 valid non-Drawn base material remains (prevents black materials).
            if (hasDrawn && kept != null && kept.Count > 0)
            {
                r.sharedMaterials = kept.ToArray();
            }
        }
    }

    /// <summary>
    /// Ensures all eligible MeshRenderers/SkinnedMeshRenderers under <paramref name="root"/>
    /// have the active DrawnShader overlay material appended if the scene is using DrawnShader.
    /// Respects WebGL stripping (if no scene object uses DrawnShader, does nothing) and permanent exclusions.
    /// </summary>
    public static void EnsureAppliedTo(GameObject root)
    {
        if (!IsActive || root == null)
            return;

        Material drawnMat = GetRuntimeDrawnMaterial();
        if (drawnMat == null)
            return;

        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (r == null || !(r is MeshRenderer || r is SkinnedMeshRenderer))
                continue;
            if (r.gameObject.name.StartsWith("Glow_") || IsPermanentlyExcluded(r))
                continue;

            Material[] mats = r.sharedMaterials;
            if (mats == null || mats.Length == 0)
                continue;

            bool alreadyHas = false;
            bool hasOpaqueBase = false;
            for (int m = 0; m < mats.Length; m++)
            {
                if (IsDrawnMaterial(mats[m]))
                {
                    alreadyHas = true;
                    break;
                }
                if (mats[m] != null && mats[m].renderQueue < 2500)
                {
                    hasOpaqueBase = true;
                }
            }

            if (alreadyHas || !hasOpaqueBase)
                continue;

            Material[] updated = new Material[mats.Length + 1];
            for (int m = 0; m < mats.Length; m++)
                updated[m] = mats[m];
            updated[mats.Length] = drawnMat;
            r.sharedMaterials = updated;
        }
    }

    private static Material GetRuntimeDrawnMaterial()
    {
        if (_cachedRuntimeMaterial != null)
            return _cachedRuntimeMaterial;
        if (_searchedRuntimeMaterial)
            return null;

        _searchedRuntimeMaterial = true;

        // Discover the DrawnShader material already referenced by active scene renderers.
        // If DrawnShader was stripped for WebGL, none will be found and spawned prefabs stay stripped too.
        Renderer[] sceneRenderers = FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < sceneRenderers.Length; i++)
        {
            Renderer r = sceneRenderers[i];
            if (r == null || IsPermanentlyExcluded(r)) continue;
            Material[] mats = r.sharedMaterials;
            if (mats == null) continue;
            for (int m = 0; m < mats.Length; m++)
            {
                if (IsDrawnMaterial(mats[m]))
                {
                    _cachedRuntimeMaterial = mats[m];
                    return _cachedRuntimeMaterial;
                }
            }
        }

        return null;
    }

    private static bool IsDrawnMaterial(Material m)
    {
        return m != null && m.shader != null && m.shader.name == SHADER_NAME;
    }

    private void Awake()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        if (autoDisableOnWebGL && !PlayerPrefs.HasKey(GlobalQualitySettings.DrawnShaderPrefKey))
        {
            GlobalQualitySettings.SetDrawnShaderEnabled(false);
        }
#endif
        drawnShaderActive = GlobalQualitySettings.DrawnShaderEnabled;
        SetActive(drawnShaderActive);
    }

    private void OnValidate()
    {
        if (!Application.isPlaying)
        {
            SetActive(drawnShaderActive);
        }
    }
}
