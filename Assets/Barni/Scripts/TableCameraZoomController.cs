using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
#if UNITY_EDITOR
using UnityEditor;
#endif
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Provides an automatic, smooth "table zoom" camera mode for 3D bar mini-games (Blackjack & Roulette).
/// Gently tilts the camera toward the tabletop with a comfortable FOV so the entire table and all 3D text
/// are clearly readable without over-zooming, and automatically zooms back out when the player clicks
/// LEAVE TABLE or moves/turns away.
/// </summary>
public class TableCameraZoomController : MonoBehaviour
{
    [Header("Scene Camera References")]
    public SmoothCameraFollow smoothCamera;
    public Camera targetCamera;
    public GridCrawlerController playerController;
    public Transform zoomAnchor;

    [Header("Zoom Framing Settings (Table-Local Space)")]
    [Tooltip("Desired actual camera eye position in table-local space when seated at the table.")]
    public Vector3 localZoomPosition = new Vector3(0f, 1.70f, -1.06f);
    [Tooltip("Downward pitch angle (degrees) looking over the tabletop when seated.")]
    public float zoomPitchAngle = 36f;
    [Tooltip("Camera Field of View while seated at the table.")]
    public float zoomedFieldOfView = 60f;
    [Tooltip("Allow mouse scroll wheel to fine-tune zoom FOV while seated at the table.")]
    public bool allowScrollWheelZoom = false;
    public float minScrollFieldOfView = 48f;
    public float maxScrollFieldOfView = 68f;
    [Tooltip("Horizontal mouse-edge look angle while seated so the full table stays comfortably in view.")]
    public float zoomedMaxHorizontalLook = 8f;
    [Tooltip("Vertical mouse-edge look angle while seated so the full table stays comfortably in view.")]
    public float zoomedMaxVerticalLook = 7f;
    [Tooltip("Interpolation speed for FOV and look-limit transitions.")]
    public float fovTransitionSpeed = 7.5f;

    [Header("Auto-Zoom Behavior")]
    [Tooltip("Enables elevated tabletop view when seated at Blackjack or Roulette.")]
    public bool enableTableZoom = true;
    [Tooltip("If true, zooms automatically on approach; keep false so only clicking the table elevates the camera.")]
    public bool enableAutoZoomOnApproach = false;
    public float triggerHorizontalDistance = 1.42f;
    public float triggerFacingAngle = 35f;
    [Tooltip("If true, hides screen-edge MovementArrowUI hitboxes while seated so edge clicks hit table buttons.")]
    public bool suppressTurnArrowsWhileZoomed = true;
    [Tooltip("Distance threshold beyond which the camera automatically returns to standing view.")]
    public float maxSessionDistance = 3.2f;
    [Tooltip("Disables noisy retro pixelation/dithering/grain post-processing while seated at the table so 3D text stays crisp.")]
    public bool disableNoisePostProcessWhileSeated = true;

    public bool IsZoomedIn { get; private set; }

    private Transform originalCameraTarget;
    private float originalFieldOfView = 65f;
    private float originalMaxHorizontalLook = 45f;
    private float originalMaxVerticalLook = 45f;
    private bool hasCapturedOriginals;
    private float currentTargetZoomFov;
    private bool suppressAutoZoomUntilPlayerMoves;
    private Vector3 suppressedAtPlayerPos;

    private Vector3 seatedPlayerForward;
    private bool hasRecordedSeatedForward;

    private static TableCameraZoomController activeZoomController;

    private class SavedArrowState
    {
        public MovementArrowUI arrow;
        public Vector2 originalPadding;
        public bool wasActive;
    }

    private readonly List<SavedArrowState> suppressedArrows = new List<SavedArrowState>();

    private void Awake()
    {
        // Upgrade older scene settings to proper eye-compensated tabletop framing
        if (zoomPitchAngle < 32f || zoomedMaxHorizontalLook > 15f || localZoomPosition.z < -1.15f || zoomedFieldOfView > 62f)
        {
            localZoomPosition = new Vector3(0f, 1.70f, -1.06f);
            zoomPitchAngle = 36f;
            zoomedFieldOfView = 60f;
            zoomedMaxHorizontalLook = 8f;
            zoomedMaxVerticalLook = 7f;
            allowScrollWheelZoom = false;
            maxSessionDistance = 3.2f;
        }

        currentTargetZoomFov = zoomedFieldOfView;
        EnsureReferences();
        EnsureZoomAnchor();
    }

    private void EnsureReferences()
    {
        if (playerController == null)
        {
            playerController = FindFirstObjectByType<GridCrawlerController>();
        }

        if (smoothCamera == null)
        {
            if (playerController != null && playerController.cameraScript != null)
            {
                smoothCamera = playerController.cameraScript;
            }
            else
            {
                smoothCamera = FindFirstObjectByType<SmoothCameraFollow>();
            }
        }

        if (targetCamera == null)
        {
            if (smoothCamera != null)
            {
                targetCamera = smoothCamera.GetComponent<Camera>();
                if (targetCamera == null)
                {
                    targetCamera = smoothCamera.GetComponentInChildren<Camera>();
                }
            }

            if (targetCamera == null)
            {
                targetCamera = Camera.main;
            }
        }
    }

    private void EnsureZoomAnchor()
    {
        if (zoomAnchor == null)
        {
            Transform existing = transform.Find("CameraZoomAnchor");
            if (existing != null)
            {
                zoomAnchor = existing;
            }
            else
            {
                GameObject anchorObj = new GameObject("CameraZoomAnchor");
                anchorObj.transform.SetParent(transform, false);
                zoomAnchor = anchorObj.transform;
            }
        }

        UpdateZoomAnchorTransform();
    }

    private void UpdateZoomAnchorTransform()
    {
        if (zoomAnchor == null) return;
        Vector3 followOffset = smoothCamera != null ? smoothCamera.offset : Vector3.zero;
        Vector3 desiredWorldEyePos = transform.TransformPoint(localZoomPosition);
        zoomAnchor.position = desiredWorldEyePos - followOffset;
        zoomAnchor.rotation = transform.rotation * Quaternion.Euler(zoomPitchAngle, 0f, 0f);
        zoomAnchor.localScale = Vector3.one;
    }

    private void CaptureOriginalCameraSettingsIfNeeded()
    {
        EnsureReferences();
        if (hasCapturedOriginals) return;

        if (smoothCamera != null && smoothCamera.target != null)
        {
            originalCameraTarget = smoothCamera.target;
            originalMaxHorizontalLook = smoothCamera.maxHorizontalLook;
            originalMaxVerticalLook = smoothCamera.maxVerticalLook;
        }

        if (targetCamera != null)
        {
            originalFieldOfView = targetCamera.fieldOfView;
        }

        hasCapturedOriginals = true;
    }

    public void RequestSessionZoomIn()
    {
        if (!enableTableZoom) return;
        suppressAutoZoomUntilPlayerMoves = false;
        ZoomIn();
    }

    public void RequestSessionZoomOutAndSuppressAuto()
    {
        suppressAutoZoomUntilPlayerMoves = true;
        if (playerController != null)
        {
            suppressedAtPlayerPos = playerController.transform.position;
            seatedPlayerForward = playerController.transform.forward;
            hasRecordedSeatedForward = true;
        }
        ZoomOut();
    }

    public void ZoomIn()
    {
        if (!enableTableZoom) return;
        EnsureReferences();
        EnsureZoomAnchor();

        if (activeZoomController != null && activeZoomController != this && activeZoomController.IsZoomedIn)
        {
            activeZoomController.ZoomOut();
        }

        CaptureOriginalCameraSettingsIfNeeded();

        UpdateZoomAnchorTransform();
        currentTargetZoomFov = zoomedFieldOfView;

        if (smoothCamera != null && zoomAnchor != null)
        {
            if (smoothCamera.target != zoomAnchor && smoothCamera.target != null)
            {
                originalCameraTarget = smoothCamera.target;
            }
            smoothCamera.target = zoomAnchor;
        }

        if (playerController != null)
        {
            seatedPlayerForward = playerController.transform.forward;
            hasRecordedSeatedForward = true;
        }

        if (!IsZoomedIn)
        {
            IsZoomedIn = true;
            activeZoomController = this;
            if (suppressTurnArrowsWhileZoomed)
            {
                SuppressNavigationArrows();
            }
            if (disableNoisePostProcessWhileSeated)
            {
                CasinoReadabilityPostProcessOverride.RequestCleanView(this);
            }
        }
    }

    public void ZoomOut()
    {
        if (!IsZoomedIn) return;
        IsZoomedIn = false;

        if (activeZoomController == this)
        {
            activeZoomController = null;
        }

        RestoreOriginalCameraTarget();
        RestoreNavigationArrows();
        CasinoReadabilityPostProcessOverride.ReleaseCleanView(this);
    }

    private void RestoreOriginalCameraTarget()
    {
        if (smoothCamera != null)
        {
            if (originalCameraTarget != null)
            {
                smoothCamera.target = originalCameraTarget;
            }
            smoothCamera.maxHorizontalLook = originalMaxHorizontalLook;
            smoothCamera.maxVerticalLook = originalMaxVerticalLook;
        }
    }

    private void Update()
    {
        if (!enableTableZoom) return;
        EnsureReferences();

        if (IsZoomedIn)
        {
            UpdateZoomAnchorTransform();

            if (allowScrollWheelZoom)
            {
                float scrollDelta = GetMouseScrollDeltaY();
                if (Mathf.Abs(scrollDelta) > 0.01f)
                {
                    currentTargetZoomFov = Mathf.Clamp(
                        currentTargetZoomFov - scrollDelta * 2.2f,
                        minScrollFieldOfView,
                        maxScrollFieldOfView);
                }
            }

            // Automatically zoom out if the player walks away or rotates away from the table
            if (playerController != null)
            {
                Vector3 playerFlat = new Vector3(playerController.transform.position.x, 0f, playerController.transform.position.z);
                Vector3 tableFlat = new Vector3(transform.position.x, 0f, transform.position.z);
                float flatDist = Vector3.Distance(playerFlat, tableFlat);

                bool movedTooFar = flatDist > maxSessionDistance;
                bool turnedAway = false;
                if (hasRecordedSeatedForward)
                {
                    float angle = Vector3.Angle(playerController.transform.forward, seatedPlayerForward);
                    if (angle > 55f)
                    {
                        turnedAway = true;
                    }
                }

                if (movedTooFar || turnedAway)
                {
                    ZoomOut();
                    return;
                }
            }

            if (targetCamera != null)
            {
                targetCamera.fieldOfView = Mathf.Lerp(targetCamera.fieldOfView, currentTargetZoomFov, Time.deltaTime * fovTransitionSpeed);
            }

            if (smoothCamera != null)
            {
                smoothCamera.maxHorizontalLook = Mathf.Lerp(smoothCamera.maxHorizontalLook, zoomedMaxHorizontalLook, Time.deltaTime * fovTransitionSpeed);
                smoothCamera.maxVerticalLook = Mathf.Lerp(smoothCamera.maxVerticalLook, zoomedMaxVerticalLook, Time.deltaTime * fovTransitionSpeed);
            }
        }
        else
        {
            if (enableAutoZoomOnApproach && playerController != null)
            {
                Vector3 playerFlat = new Vector3(playerController.transform.position.x, 0f, playerController.transform.position.z);
                Vector3 tableFlat = new Vector3(transform.position.x, 0f, transform.position.z);
                float flatDist = Vector3.Distance(playerFlat, tableFlat);

                if (suppressAutoZoomUntilPlayerMoves)
                {
                    float movedSinceSuppress = Vector3.Distance(playerController.transform.position, suppressedAtPlayerPos);
                    float turnedSinceSuppress = hasRecordedSeatedForward
                        ? Vector3.Angle(playerController.transform.forward, seatedPlayerForward)
                        : 0f;
                    if (movedSinceSuppress > 0.35f || turnedSinceSuppress > 45f)
                    {
                        suppressAutoZoomUntilPlayerMoves = false;
                    }
                }

                if (!suppressAutoZoomUntilPlayerMoves && flatDist <= triggerHorizontalDistance)
                {
                    Vector3 toTableDir = (tableFlat - playerFlat).normalized;
                    float facingAngle = Vector3.Angle(playerController.transform.forward, toTableDir);
                    if (facingAngle <= triggerFacingAngle && (activeZoomController == null || !activeZoomController.IsZoomedIn))
                    {
                        ZoomIn();
                        return;
                    }
                }
            }

            if (hasCapturedOriginals && targetCamera != null && Mathf.Abs(targetCamera.fieldOfView - originalFieldOfView) > 0.05f)
            {
                targetCamera.fieldOfView = Mathf.Lerp(targetCamera.fieldOfView, originalFieldOfView, Time.deltaTime * fovTransitionSpeed);
                if (Mathf.Abs(targetCamera.fieldOfView - originalFieldOfView) <= 0.08f)
                {
                    targetCamera.fieldOfView = originalFieldOfView;
                }
            }
        }
    }

    private float GetMouseScrollDeltaY()
    {
#if ENABLE_INPUT_SYSTEM
        if (Mouse.current != null)
        {
            float val = Mouse.current.scroll.ReadValue().y;
            if (Mathf.Abs(val) > 10f) val /= 120f;
            return val;
        }
#endif
        return Input.mouseScrollDelta.y;
    }

    private void OnDisable()
    {
        if (IsZoomedIn)
        {
            IsZoomedIn = false;
            if (activeZoomController == this)
            {
                activeZoomController = null;
            }
            RestoreOriginalCameraTarget();
            if (targetCamera != null && hasCapturedOriginals)
            {
                targetCamera.fieldOfView = originalFieldOfView;
            }
            RestoreNavigationArrows();
        }
        CasinoReadabilityPostProcessOverride.ReleaseCleanView(this);
    }

    private void OnDestroy()
    {
        CasinoReadabilityPostProcessOverride.ReleaseCleanView(this);
    }

    private void SuppressNavigationArrows()
    {
        suppressedArrows.Clear();
        MovementArrowUI[] arrows = FindObjectsByType<MovementArrowUI>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < arrows.Length; i++)
        {
            MovementArrowUI arrow = arrows[i];
            if (arrow == null) continue;

            suppressedArrows.Add(new SavedArrowState
            {
                arrow = arrow,
                originalPadding = arrow.hitboxPadding,
                wasActive = arrow.gameObject.activeSelf
            });

            arrow.hitboxPadding = new Vector2(-10000f, -10000f);
            arrow.SetHoverState(false);
            arrow.gameObject.SetActive(false);
        }
    }

    private void RestoreNavigationArrows()
    {
        for (int i = 0; i < suppressedArrows.Count; i++)
        {
            SavedArrowState saved = suppressedArrows[i];
            if (saved != null && saved.arrow != null)
            {
                saved.arrow.hitboxPadding = saved.originalPadding;
                saved.arrow.gameObject.SetActive(saved.wasActive);
                saved.arrow.SetHoverState(false);
            }
        }
        suppressedArrows.Clear();
    }
}

/// <summary>
/// Ref-counted runtime-only clarity override that disables heavy pixelation/dithering renderer features
/// and dampens FilmGrain / ChromaticAberration / excessive Bloom only while the player is seated at
/// Blackjack/Roulette or standing directly in front of the Slot Machine. Never modifies disk assets.
/// </summary>
public static class CasinoReadabilityPostProcessOverride
{
    private static readonly HashSet<UnityEngine.Object> activeRequesters = new HashSet<UnityEngine.Object>();
    private static readonly Dictionary<ScriptableRendererFeature, bool> savedFeatureStates = new Dictionary<ScriptableRendererFeature, bool>();

    private static GameObject clarityVolumeGo;
    private static Volume clarityVolume;
    private static VolumeProfile clarityProfile;
    private static bool hooksRegistered;

    public static void RequestCleanView(UnityEngine.Object requester)
    {
        if (requester == null) return;
        EnsureLifecycleHooks();
        PruneDestroyedRequesters();
        activeRequesters.Add(requester);
        ApplyCleanViewState(true);
    }

    public static void ReleaseCleanView(UnityEngine.Object requester)
    {
        if (requester != null)
        {
            activeRequesters.Remove(requester);
        }
        PruneDestroyedRequesters();
        if (activeRequesters.Count == 0)
        {
            ApplyCleanViewState(false);
        }
    }

    public static void ForceRestoreAll()
    {
        activeRequesters.Clear();

        foreach (KeyValuePair<ScriptableRendererFeature, bool> kvp in savedFeatureStates)
        {
            if (kvp.Key != null)
            {
                kvp.Key.SetActive(kvp.Value);
            }
        }
        savedFeatureStates.Clear();

        if (clarityVolumeGo != null)
        {
            DestroyObjectSafe(clarityVolumeGo);
            clarityVolumeGo = null;
            clarityVolume = null;
        }
        if (clarityProfile != null)
        {
            DestroyObjectSafe(clarityProfile);
            clarityProfile = null;
        }
    }

    private static void PruneDestroyedRequesters()
    {
        if (activeRequesters.Count == 0) return;
        activeRequesters.RemoveWhere(r => r == null);
    }

    private static void EnsureLifecycleHooks()
    {
        if (hooksRegistered) return;
        hooksRegistered = true;

        Application.quitting += ForceRestoreAll;
        SceneManager.sceneUnloaded += _ => ForceRestoreAll();
#if UNITY_EDITOR
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
#endif
    }

#if UNITY_EDITOR
    private static void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingPlayMode || state == PlayModeStateChange.EnteredEditMode)
        {
            ForceRestoreAll();
        }
    }
#endif

    private static void ApplyCleanViewState(bool cleanActive)
    {
        if (cleanActive)
        {
            List<ScriptableRendererFeature> features = CollectNoiseRendererFeatures();
            for (int i = 0; i < features.Count; i++)
            {
                ScriptableRendererFeature f = features[i];
                if (f == null) continue;
                if (!savedFeatureStates.ContainsKey(f))
                {
                    savedFeatureStates[f] = f.isActive;
                }
                if (f.isActive)
                {
                    f.SetActive(false);
                }
            }

            EnsureRuntimeClarityVolume();
            if (clarityVolume != null)
            {
                clarityVolume.weight = 1f;
            }
        }
        else
        {
            foreach (KeyValuePair<ScriptableRendererFeature, bool> kvp in savedFeatureStates)
            {
                if (kvp.Key != null)
                {
                    kvp.Key.SetActive(kvp.Value);
                }
            }
            savedFeatureStates.Clear();

            if (clarityVolume != null)
            {
                clarityVolume.weight = 0f;
            }
        }
    }

    private static List<ScriptableRendererFeature> CollectNoiseRendererFeatures()
    {
        List<ScriptableRendererFeature> result = new List<ScriptableRendererFeature>();
        HashSet<ScriptableRendererFeature> seen = new HashSet<ScriptableRendererFeature>();

        RenderPipelineAsset pipeline = QualitySettings.renderPipeline != null
            ? QualitySettings.renderPipeline
            : GraphicsSettings.currentRenderPipeline;

        if (pipeline != null)
        {
            FieldInfo listField = pipeline.GetType().GetField("m_RendererDataList", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (listField != null && listField.GetValue(pipeline) is ScriptableRendererData[] dataList)
            {
                for (int i = 0; i < dataList.Length; i++)
                {
                    ScriptableRendererData data = dataList[i];
                    if (data == null || data.rendererFeatures == null) continue;
                    for (int j = 0; j < data.rendererFeatures.Count; j++)
                    {
                        ScriptableRendererFeature f = data.rendererFeatures[j];
                        if (f != null && IsNoiseOrPixelationFeature(f) && seen.Add(f))
                        {
                            result.Add(f);
                        }
                    }
                }
            }
        }

        ScriptableRendererFeature[] loadedFeatures = Resources.FindObjectsOfTypeAll<ScriptableRendererFeature>();
        for (int i = 0; i < loadedFeatures.Length; i++)
        {
            ScriptableRendererFeature f = loadedFeatures[i];
            if (f != null && IsNoiseOrPixelationFeature(f) && seen.Add(f))
            {
                result.Add(f);
            }
        }

        return result;
    }

    private static bool IsNoiseOrPixelationFeature(ScriptableRendererFeature feature)
    {
        if (feature == null) return false;
        string objName = string.IsNullOrEmpty(feature.name) ? string.Empty : feature.name.ToLowerInvariant();
        string typeName = feature.GetType().Name.ToLowerInvariant();
        return objName.Contains("pixelation") || typeName.Contains("pixelation") ||
               objName.Contains("dither") || typeName.Contains("dither");
    }

    private static void EnsureRuntimeClarityVolume()
    {
        if (clarityVolumeGo == null)
        {
            clarityVolumeGo = new GameObject("CasinoReadabilityVolume_Runtime");
            clarityVolumeGo.hideFlags = HideFlags.DontSave;
            if (Application.isPlaying)
            {
                UnityEngine.Object.DontDestroyOnLoad(clarityVolumeGo);
            }

            clarityVolume = clarityVolumeGo.AddComponent<Volume>();
            clarityVolume.isGlobal = true;
            clarityVolume.priority = 500f;
            clarityVolume.weight = 1f;
        }

        if (clarityProfile == null)
        {
            clarityProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            clarityProfile.name = "CasinoReadabilityProfile_Runtime";
            clarityProfile.hideFlags = HideFlags.DontSave;

            FilmGrain grain = clarityProfile.Add<FilmGrain>(false);
            grain.active = true;
            grain.intensity.Override(0f);

            ChromaticAberration chromatic = clarityProfile.Add<ChromaticAberration>(false);
            chromatic.active = true;
            chromatic.intensity.Override(0f);

            Bloom bloom = clarityProfile.Add<Bloom>(false);
            bloom.active = true;
            bloom.intensity.Override(0.22f);
            bloom.threshold.Override(1.15f);

            if (clarityVolume != null)
            {
                clarityVolume.sharedProfile = clarityProfile;
            }
        }
    }

    private static void DestroyObjectSafe(UnityEngine.Object obj)
    {
        if (obj == null) return;
        if (Application.isPlaying)
        {
            UnityEngine.Object.Destroy(obj);
        }
        else
        {
            UnityEngine.Object.DestroyImmediate(obj);
        }
    }
}
