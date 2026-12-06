using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

public class WorldSpaceUpgradeMenu : MonoBehaviour
{
    public static WorldSpaceUpgradeMenu ActiveMenu { get; private set; }
    public static bool IsFullscreenShopOpen => ActiveMenu != null && ActiveMenu.IsMenuOpen;

    public static WorldSpaceUpgradeMenu FindBestMenuInstance()
    {
        if (ActiveMenu != null && ActiveMenu.gameObject.activeInHierarchy)
        {
            return ActiveMenu;
        }

        string activeScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        WorldSpaceUpgradeMenu[] activeMenus = FindObjectsByType<WorldSpaceUpgradeMenu>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        WorldSpaceUpgradeMenu fallback = null;
        for (int i = 0; i < activeMenus.Length; i++)
        {
            WorldSpaceUpgradeMenu m = activeMenus[i];
            if (m == null) continue;
            if (string.IsNullOrEmpty(activeScene) || m.gameObject.scene.name == activeScene) return m;
            if (fallback == null) fallback = m;
        }
        if (fallback != null) return fallback;

        WorldSpaceUpgradeMenu[] allMenus = FindObjectsByType<WorldSpaceUpgradeMenu>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        WorldSpaceUpgradeMenu best = null;
        for (int i = 0; i < allMenus.Length; i++)
        {
            WorldSpaceUpgradeMenu m = allMenus[i];
            if (m == null) continue;
            if (string.IsNullOrEmpty(activeScene) || m.gameObject.scene.name == activeScene)
            {
                best = m;
                break;
            }
            if (best == null) best = m;
        }

        if (best != null && !best.gameObject.activeSelf)
        {
            best.gameObject.SetActive(true);
        }
        return best;
    }

    public float openTransitionSpeed = 10f;
    public float closeTransitionSpeed = 25f;
    public float slideAnimationDuration = 0.3f;

    public Vector3 slideAxis = new Vector3(1, 0, 0);
    public float slideDistance = 100f;

    [Header("Player Specific Fix")]
    public bool isPlayerMenu = false;
    [Tooltip("Adds this position to the model as it scales to 0, masking the bottom pivot issue.")]
    public Vector3 playerSlideOffset = Vector3.zero;

    [Header("Audio")]
    public AudioSource audioSource;
    public AudioClip openSound;
    public AudioClip closeSound;
    public AudioClip clickSound;
    public AudioClip buySound;
    public AudioClip equipSound;
    public AudioClip cantAffordSound;

    [Header("UI Visuals (Legacy WorldSpace References)")]
    public TextMeshProUGUI titleText;
    public TextMeshProUGUI statsText;
    public TextMeshProUGUI priceText;
    public TextMeshProUGUI buyButtonText;
    public Image buyButtonImage;
    public Image nextButtonImage;
    public Image prevButtonImage;

    [Header("Hitboxes (Legacy WorldSpace References)")]
    public InteractableObject buyInteractable;
    public InteractableObject nextInteractable;
    public InteractableObject prevInteractable;
    public InteractableObject closeInteractable;

    [Header("Legacy Tab Navigation Fields (Kept for Scene Compatibility)")]
    public Button dvdTabButton;
    public Button playerTabButton;
    public Button remoteTabButton;
    public InteractableObject dvdTabInteractable;
    public InteractableObject playerTabInteractable;
    public InteractableObject remoteTabInteractable;
    public Color activeTabColor = new Color(1f, 0.88f, 0.32f, 1f);
    public Color inactiveTabColor = new Color(0.68f, 0.66f, 0.64f, 0.92f);

    public List<GameObject> objectsToDisable = new List<GameObject>();
    public bool IsMenuOpen { get; private set; } = false;
    public bool IsForcedPurchaseMode { get; private set; } = false;

    public Transform previewAnchor;
    public float animationDuration = 0.8f;

    [Header("Colors")]
    public Color canAffordColor = Color.white;
    public Color cannotAffordColor = Color.red;
    public Color equippedColor = Color.gray;
    public Color ownedColor = Color.white;
    public Color enabledCycleColor = Color.white;
    public Color disabledCycleColor = new Color(0.5f, 0.5f, 0.5f, 0.5f);

    [Header("Zoom-In World-Space Upgrade Framing")]
    public float shopZoomDuration = 0.32f;
    public float shopZoomTargetFOV = 38f;

    private UpgradePath currentPath;
    private UpgradeCategory currentCategory = UpgradeCategory.SpeedMultiplier;
    private Transform currentStationAnchor;
    private int viewingIndex = 0;

    // Runtime World-Space Scrollable Upgrade Menu UI
    private Canvas worldMenuCanvas;
    private RectTransform worldMenuCanvasRect;
    private CanvasGroup worldMenuCanvasGroup;
    private RectTransform menuPanelRect;
    private TextMeshProUGUI headerCategoryTitleText;
    private TextMeshProUGUI headerCategorySubtitleText;
    private TextMeshProUGUI headerWalletText;
    private Button headerCloseButton;
    private Image headerCloseButtonImg;

    private ScrollRect catalogScrollRect;
    private RectTransform scrollViewportRect;
    private RectTransform scrollContentRect;
    private RectTransform scrollbarTrackRect;
    private RectTransform scrollbarThumbRect;
    private Button scrollUpButton;
    private Button scrollDownButton;

    private readonly List<TierRowWidgets> tierRows = new List<TierRowWidgets>();
    private readonly Dictionary<UpgradeCategory, float> savedScrollPositions = new Dictionary<UpgradeCategory, float>();
    private static readonly Dictionary<string, Sprite> cachedStaticThumbnails = new Dictionary<string, Sprite>();
    private static Sprite whiteFallbackSprite;

    private Camera boundPlayerCamera;
    private SmoothCameraFollow cachedCameraFollow;
    private GridCrawlerController cachedPlayerController;
    private bool isTransitioning = false;
    private bool isDraggingScrollbar = false;
    private bool isDraggingContent = false;
    private float dragStartScreenY = 0f;
    private float dragStartNormalizedPos = 1f;
    private float openInputCooldown = 0f;
    private int lastHandledFrame = -1;
    private Coroutine activeTransitionRoutine;

    private class TierRowWidgets
    {
        public GameObject rootObj;
        public RectTransform rowRect;
        public Image bgImage;
        public Image leftAccentImage;
        public Image iconFrameImage;
        public Image iconImage;
        public TextMeshProUGUI nameText;
        public TextMeshProUGUI descText;
        public Button actionButton;
        public RectTransform actionButtonRect;
        public Image actionButtonImage;
        public TextMeshProUGUI actionButtonLabel;
        public int tierIndex;
    }

    private void Awake()
    {
        transform.localScale = Vector3.zero;
        ToggleAllHitboxes(false);
    }

    private void OnDestroy()
    {
        if (ActiveMenu == this)
        {
            ActiveMenu = null;
        }
        if (worldMenuCanvas != null)
        {
            Destroy(worldMenuCanvas.gameObject);
        }
    }

    public void EnsureUnifiedTabsExist() { }
    public void WireTabEvents() { }

    public Canvas EnsureFullscreenShopCanvasBuilt()
    {
        EnsureWorldMenuBuilt();
        return worldMenuCanvas;
    }

    private void Update()
    {
        if (transform.localScale != Vector3.zero)
        {
            transform.localScale = Vector3.zero;
        }

        if (!IsMenuOpen) return;

        if (openInputCooldown > 0f)
        {
            openInputCooldown -= Time.unscaledDeltaTime;
        }
    }

    private void LateUpdate()
    {
        if (!IsMenuOpen) return;

        // Fallback input only if GridCrawlerController is missing or disabled (avoids same-frame click bleed-through on exit)
        if (Time.frameCount != lastHandledFrame && (cachedPlayerController == null || !cachedPlayerController.enabled))
        {
            Camera cam = ResolveMainPlayerCamera();
            if (cam != null)
            {
                HandleMenuCursorAndInput(cam);
            }
        }
    }

    // =========================================================================
    // PUBLIC ENTRY POINTS
    // =========================================================================

    public void OpenMenuForPath(int pathIndex)
    {
        if (UpgradeManager.Instance == null) return;
        UpgradeManager.Instance.EnsureRemoteUpgradePath();
        int safeIdx = Mathf.Clamp(pathIndex, 0, Mathf.Max(0, UpgradeManager.Instance.upgradePaths.Count - 1));
        UpgradePath p = UpgradeManager.Instance.upgradePaths[safeIdx];
        if (p != null)
        {
            OpenMenuForCategory(p.category, null);
        }
    }

    private void SaveCurrentScrollPosition()
    {
        if (IsMenuOpen && catalogScrollRect != null)
        {
            savedScrollPositions[currentCategory] = Mathf.Clamp01(catalogScrollRect.verticalNormalizedPosition);
        }
    }

    public void OpenMenuForCategory(UpgradeCategory category, Transform stationAnchor = null)
    {
        if (UpgradeManager.Instance == null) return;
        SaveCurrentScrollPosition();
        UpgradeManager.Instance.EnsureRemoteUpgradePath();
        UpgradePath path = UpgradeManager.Instance.GetPathByCategory(category);
        if (path == null) return;

        currentCategory = category;
        currentStationAnchor = stationAnchor;
        OpenMenu(path);
    }

    public void OpenMenu(UpgradePath path)
    {
        if (isTransitioning || path == null || PauseManager.IsGamePaused) return;

        if (!gameObject.activeInHierarchy)
        {
            WorldSpaceUpgradeMenu activeAlt = FindBestMenuInstance();
            if (activeAlt != null && activeAlt != this)
            {
                activeAlt.currentStationAnchor = currentStationAnchor;
                activeAlt.OpenMenu(path);
                return;
            }
            gameObject.SetActive(true);
        }

        if (UpgradeManager.Instance != null)
        {
            UpgradeManager.Instance.EnsureRemoteUpgradePath();
        }

        if (ActiveMenu != null && ActiveMenu != this)
        {
            ActiveMenu.CloseMenuImmediate();
        }
        ActiveMenu = this;

        if (TVFocusController.Instance != null && TVFocusController.Instance.IsInFocusMode)
        {
            TVFocusController.Instance.PutDownCurrentTool();
        }

        currentPath = path;
        currentCategory = path.category;
        isPlayerMenu = (currentCategory == UpgradeCategory.SpeedMultiplier);
        viewingIndex = Mathf.Clamp(path.equippedIndex, 0, Mathf.Max(0, path.tiers.Count - 1));
        openInputCooldown = 0.14f;
        isDraggingScrollbar = false;
        isDraggingContent = false;

        transform.localScale = Vector3.zero;
        ToggleAllHitboxes(false);

        EnsureWorldMenuBuilt();

        if (!IsMenuOpen)
        {
            IsMenuOpen = true;
            if (audioSource != null && openSound != null) audioSource.PlayOneShot(openSound);
            if (objectsToDisable != null)
            {
                for (int i = 0; i < objectsToDisable.Count; i++)
                {
                    if (objectsToDisable[i] != null) objectsToDisable[i].SetActive(false);
                }
            }

            EnterZoomStationFocus();

            if (activeTransitionRoutine != null) StopCoroutine(activeTransitionRoutine);
            activeTransitionRoutine = StartCoroutine(OpenMenuFadeRoutine());
        }
        else
        {
            RebuildTierRows();
            RefreshCurrentCategoryView();
        }
    }

    public void CloseMenu()
    {
        if (!IsMenuOpen) return;
        SaveCurrentScrollPosition();

        if (activeTransitionRoutine != null)
        {
            StopCoroutine(activeTransitionRoutine);
            activeTransitionRoutine = null;
        }
        isTransitioning = false;

        if (audioSource != null && closeSound != null) audioSource.PlayOneShot(closeSound);

        if (!gameObject.activeInHierarchy)
        {
            CloseMenuImmediate();
            return;
        }

        activeTransitionRoutine = StartCoroutine(CloseMenuFadeRoutine());
    }

    private void CloseMenuImmediate()
    {
        SaveCurrentScrollPosition();
        if (activeTransitionRoutine != null)
        {
            StopCoroutine(activeTransitionRoutine);
            activeTransitionRoutine = null;
        }

        IsMenuOpen = false;
        isTransitioning = false;
        isDraggingScrollbar = false;
        isDraggingContent = false;
        if (ActiveMenu == this) ActiveMenu = null;

        if (worldMenuCanvas != null) worldMenuCanvas.gameObject.SetActive(false);

        RestoreExplorationFromFocus(immediate: true);

        if (objectsToDisable != null)
        {
            for (int i = 0; i < objectsToDisable.Count; i++)
            {
                if (objectsToDisable[i] != null) objectsToDisable[i].SetActive(true);
            }
        }
    }

    public bool IsTransitioning => isTransitioning;

    public void SetForcedTutorialPurchaseMode(bool forced)
    {
        IsForcedPurchaseMode = forced;
        if (headerCloseButton != null)
        {
            headerCloseButton.gameObject.SetActive(!forced);
        }
    }

    public void TransitionToCategorySmooth(UpgradeCategory category, Transform stationAnchor = null)
    {
        if (!IsMenuOpen)
        {
            OpenMenuForCategory(category, stationAnchor);
            return;
        }

        if (UpgradeManager.Instance == null) return;
        UpgradeManager.Instance.EnsureRemoteUpgradePath();
        UpgradePath targetPath = UpgradeManager.Instance.GetPathByCategory(category);
        if (targetPath == null) return;

        if (activeTransitionRoutine != null)
        {
            StopCoroutine(activeTransitionRoutine);
            activeTransitionRoutine = null;
        }

        activeTransitionRoutine = StartCoroutine(SmoothSwitchCategoryRoutine(targetPath, category, stationAnchor));
    }

    public void SelectDvdTab() => SwitchToCategoryTab(UpgradeCategory.MoneyMultiplier);
    public void SelectPlayerTab() => SwitchToCategoryTab(UpgradeCategory.SpeedMultiplier);
    public void SelectRemoteTab() => SwitchToCategoryTab(UpgradeCategory.RemoteUpgrade);

    public void SwitchToCategoryTab(UpgradeCategory category)
    {
        if (isTransitioning || UpgradeManager.Instance == null) return;
        UpgradeManager.Instance.EnsureRemoteUpgradePath();
        UpgradePath targetPath = UpgradeManager.Instance.GetPathByCategory(category);
        if (targetPath == null) return;

        if (currentPath != targetPath)
        {
            currentPath = targetPath;
            currentCategory = category;
            isPlayerMenu = (category == UpgradeCategory.SpeedMultiplier);
            viewingIndex = Mathf.Clamp(targetPath.equippedIndex, 0, Mathf.Max(0, targetPath.tiers.Count - 1));
            if (IsMenuOpen)
            {
                EnterZoomStationFocus();
                RebuildTierRows();
                RefreshCurrentCategoryView();
            }
            else
            {
                OpenMenuForCategory(category, null);
            }
        }
    }

    public void OnBuyClicked()
    {
        OnTierRowActionClicked(viewingIndex);
    }

    public void RefreshCurrentCategoryView()
    {
        RefreshLiveRowStates();
    }

    // =========================================================================
    // CAMERA FOCUS FRAMING (3D OBJECT AT BOTTOM, SCROLLABLE MENU ABOVE)
    // =========================================================================

    private void EnterZoomStationFocus()
    {
        boundPlayerCamera = ResolveMainPlayerCamera();
        cachedCameraFollow = boundPlayerCamera != null
            ? boundPlayerCamera.GetComponent<SmoothCameraFollow>()
            : FindObjectOfType<SmoothCameraFollow>(true);
        cachedPlayerController = FindObjectOfType<GridCrawlerController>(true);

        if (cachedPlayerController != null)
        {
            cachedPlayerController.SetTVFocusMode(true);
            cachedPlayerController.SetHudCropPanelVisible(true);
        }

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        CrtPostProcessManager.SetGameplayCrtActive();

        ComputeStationFocusPose(
            out Vector3 focusCamPos,
            out Quaternion focusCamRot,
            out float focusFOV,
            out Vector3 menuWorldPos,
            out Quaternion menuWorldRot,
            out float menuWorldScale);

        if (cachedCameraFollow != null && cachedCameraFollow.enabled)
        {
            cachedCameraFollow.EnterFocusMode(focusCamPos, focusCamRot, focusFOV);
        }

        if (worldMenuCanvas != null && worldMenuCanvasRect != null)
        {
            worldMenuCanvas.renderMode = RenderMode.WorldSpace;
            worldMenuCanvas.worldCamera = boundPlayerCamera;
            worldMenuCanvas.sortingOrder = 5; // Under HUD (sortingOrder 10) so virtual crosshair & top-left money/pause stay crisp on top

            worldMenuCanvasRect.position = menuWorldPos;
            worldMenuCanvasRect.rotation = menuWorldRot;
            worldMenuCanvasRect.localScale = Vector3.one * menuWorldScale;
        }
    }

    private void ComputeStationFocusPose(
        out Vector3 focusCamPos,
        out Quaternion focusCamRot,
        out float focusFOV,
        out Vector3 menuWorldPos,
        out Quaternion menuWorldRot,
        out float menuWorldScale)
    {
        Bounds stationBounds = ResolveStationWorldBounds();
        Vector3 objCenter = stationBounds.center;

        // Approach horizontally from the player's viewing direction so walls/furniture never block the lens
        Vector3 camRefPos = boundPlayerCamera != null ? boundPlayerCamera.transform.position : (objCenter + new Vector3(0f, 1.2f, -1.5f));
        Vector3 toCamXZ = camRefPos - objCenter;
        toCamXZ.y = 0f;
        if (toCamXZ.sqrMagnitude < 0.01f)
        {
            toCamXZ = -Vector3.forward;
        }
        toCamXZ.Normalize();

        float maxHoriz = Mathf.Max(stationBounds.size.x, stationBounds.size.z);
        float maxExtent = Mathf.Clamp(Mathf.Max(maxHoriz, stationBounds.size.y), 0.16f, 0.55f);

        focusFOV = Mathf.Clamp(shopZoomTargetFOV, 32f, 46f);
        float dist = Mathf.Clamp(maxExtent * 2.55f, 0.68f, 1.22f);

        // Pitch uniformly onto desk/shelf/floor stations so all 3 upgrade menus feel 100% consistent
        float pitchRad = 14.5f * Mathf.Deg2Rad;
        Vector3 lookDir = (-toCamXZ * Mathf.Cos(pitchRad) - Vector3.up * Mathf.Sin(pitchRad)).normalized;
        focusCamRot = Quaternion.LookRotation(lookDir, Vector3.up);

        float frustumH = 2f * dist * Mathf.Tan(focusFOV * 0.5f * Mathf.Deg2Rad);

        // Aim camera slightly ABOVE the object center so the physical 3D object sits in the bottom ~28% of the frame,
        // well above the 13% bottom vignette & stat bars, while the scrollable list fills the upper ~54% safely inside the 87% top crop bar.
        Vector3 camUp = focusCamRot * Vector3.up;
        Vector3 aimPoint = objCenter + camUp * (frustumH * 0.215f);
        focusCamPos = aimPoint - lookDir * dist;

        // Place World-Space menu floating cleanly just above the physical object, shifted slightly toward the camera
        // so background walls/furniture never z-clip the UI panel.
        float panelDist = dist * 0.84f;
        float panelFrustumH = 2f * panelDist * Mathf.Tan(focusFOV * 0.5f * Mathf.Deg2Rad);
        menuWorldPos = focusCamPos + lookDir * panelDist + camUp * (panelFrustumH * 0.105f);
        menuWorldRot = focusCamRot;
        menuWorldScale = (panelFrustumH * 0.54f) / 560f;
    }

    private Bounds ResolveStationWorldBounds()
    {
        if (UpgradeManager.Instance != null && currentPath != null &&
            UpgradeManager.Instance.TryGetPathVisualBounds(currentPath, out Bounds visualBounds))
        {
            return visualBounds;
        }

        if (currentStationAnchor != null)
        {
            Collider col = currentStationAnchor.GetComponent<Collider>();
            if (col != null) return col.bounds;
            Renderer r = currentStationAnchor.GetComponentInChildren<Renderer>(true);
            if (r != null) return r.bounds;
            return new Bounds(currentStationAnchor.position, new Vector3(0.32f, 0.16f, 0.32f));
        }

        if (currentCategory == UpgradeCategory.MoneyMultiplier)
        {
            return new Bounds(new Vector3(-0.08f, 0.93f, -3.09f), new Vector3(0.28f, 0.16f, 0.28f));
        }
        if (currentCategory == UpgradeCategory.RemoteUpgrade)
        {
            return new Bounds(new Vector3(1.71f, 1.08f, -3.45f), new Vector3(0.18f, 0.08f, 0.22f));
        }
        return new Bounds(new Vector3(1.29f, 0.29f, -2.60f), new Vector3(0.36f, 0.14f, 0.32f));
    }

    private void RestoreExplorationFromFocus(bool immediate)
    {
        if (cachedCameraFollow != null && cachedCameraFollow.enabled)
        {
            cachedCameraFollow.ExitFocusMode(immediate ? 0f : 0.30f);
        }

        if (cachedPlayerController != null)
        {
            cachedPlayerController.SetTVFocusMode(false);
            cachedPlayerController.SuppressInteractionsFor(0.35f);
        }

        if (!PauseManager.IsGamePaused)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
        CrtPostProcessManager.SetGameplayCrtActive();
    }

    private void TryRebuildAndRefreshRows()
    {
        try
        {
            RebuildTierRows();
            RefreshLiveRowStates();
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[WorldSpaceUpgradeMenu] Failed rebuilding tier rows: {ex.Message}");
        }
    }

    private IEnumerator OpenMenuFadeRoutine()
    {
        isTransitioning = true;
        try
        {
            if (worldMenuCanvas != null)
            {
                worldMenuCanvas.gameObject.SetActive(true);
            }
            if (headerCloseButton != null)
            {
                headerCloseButton.gameObject.SetActive(!IsForcedPurchaseMode);
            }

            TryRebuildAndRefreshRows();

            float dur = Mathf.Max(0.14f, shopZoomDuration * 0.72f);
            float elapsed = 0f;
            if (worldMenuCanvasGroup != null) worldMenuCanvasGroup.alpha = 0f;
            if (menuPanelRect != null) menuPanelRect.localScale = new Vector3(0.92f, 0.92f, 1f);

            while (elapsed < dur)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / dur);
                float smooth = t * t * (3f - 2f * t);
                if (worldMenuCanvasGroup != null) worldMenuCanvasGroup.alpha = smooth;
                if (menuPanelRect != null)
                {
                    float s = Mathf.Lerp(0.92f, 1f, smooth);
                    menuPanelRect.localScale = new Vector3(s, s, 1f);
                }
                yield return null;
            }

            if (worldMenuCanvasGroup != null) worldMenuCanvasGroup.alpha = 1f;
            if (menuPanelRect != null) menuPanelRect.localScale = Vector3.one;
        }
        finally
        {
            isTransitioning = false;
            activeTransitionRoutine = null;
        }
    }

    private IEnumerator SmoothSwitchCategoryRoutine(UpgradePath targetPath, UpgradeCategory category, Transform stationAnchor)
    {
        isTransitioning = true;
        openInputCooldown = 0.25f;
        isDraggingScrollbar = false;
        isDraggingContent = false;
        try
        {
            float fadeOutDur = 0.15f;
            float elapsed = 0f;
            float startAlpha = worldMenuCanvasGroup != null ? worldMenuCanvasGroup.alpha : 1f;
            while (elapsed < fadeOutDur)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / fadeOutDur);
                float smooth = t * t * (3f - 2f * t);
                if (worldMenuCanvasGroup != null) worldMenuCanvasGroup.alpha = Mathf.Lerp(startAlpha, 0f, smooth);
                if (menuPanelRect != null)
                {
                    float s = Mathf.Lerp(1f, 0.94f, smooth);
                    menuPanelRect.localScale = new Vector3(s, s, 1f);
                }
                yield return null;
            }

            currentPath = targetPath;
            currentCategory = category;
            currentStationAnchor = stationAnchor;
            isPlayerMenu = (category == UpgradeCategory.SpeedMultiplier);
            viewingIndex = Mathf.Clamp(targetPath.equippedIndex, 0, Mathf.Max(0, targetPath.tiers.Count - 1));

            if (headerCloseButton != null)
            {
                headerCloseButton.gameObject.SetActive(!IsForcedPurchaseMode);
            }

            EnterZoomStationFocus();
            TryRebuildAndRefreshRows();

            if (worldMenuCanvasGroup != null) worldMenuCanvasGroup.alpha = 0f;
            if (menuPanelRect != null) menuPanelRect.localScale = new Vector3(0.94f, 0.94f, 1f);

            yield return new WaitForSecondsRealtime(0.18f);

            float fadeInDur = 0.20f;
            elapsed = 0f;
            while (elapsed < fadeInDur)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / fadeInDur);
                float smooth = t * t * (3f - 2f * t);
                if (worldMenuCanvasGroup != null) worldMenuCanvasGroup.alpha = smooth;
                if (menuPanelRect != null)
                {
                    float s = Mathf.Lerp(0.94f, 1f, smooth);
                    menuPanelRect.localScale = new Vector3(s, s, 1f);
                }
                yield return null;
            }

            if (worldMenuCanvasGroup != null) worldMenuCanvasGroup.alpha = 1f;
            if (menuPanelRect != null) menuPanelRect.localScale = Vector3.one;
        }
        finally
        {
            isTransitioning = false;
            activeTransitionRoutine = null;
        }
    }

    private IEnumerator CloseMenuFadeRoutine()
    {
        isTransitioning = true;
        try
        {
            IsMenuOpen = false;
            if (ActiveMenu == this) ActiveMenu = null;

            RestoreExplorationFromFocus(immediate: false);

            float dur = Mathf.Max(0.12f, shopZoomDuration * 0.55f);
            float elapsed = 0f;
            float startAlpha = worldMenuCanvasGroup != null ? worldMenuCanvasGroup.alpha : 1f;

            while (elapsed < dur)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / dur);
                float smooth = t * t * (3f - 2f * t);
                if (worldMenuCanvasGroup != null) worldMenuCanvasGroup.alpha = Mathf.Lerp(startAlpha, 0f, smooth);
                if (menuPanelRect != null)
                {
                    float s = Mathf.Lerp(1f, 0.92f, smooth);
                    menuPanelRect.localScale = new Vector3(s, s, 1f);
                }
                yield return null;
            }

            if (worldMenuCanvas != null) worldMenuCanvas.gameObject.SetActive(false);

            if (objectsToDisable != null)
            {
                for (int i = 0; i < objectsToDisable.Count; i++)
                {
                    if (objectsToDisable[i] != null) objectsToDisable[i].SetActive(true);
                }
            }
        }
        finally
        {
            isTransitioning = false;
            activeTransitionRoutine = null;
        }
    }

    // =========================================================================
    // VIRTUAL CURSOR INPUT, SCROLLING & CLICK-OUTSIDE EXIT
    // =========================================================================

    public void HandleMenuCursorAndInput(Camera cam)
    {
        lastHandledFrame = Time.frameCount;
        if (!IsMenuOpen || worldMenuCanvas == null || PauseManager.IsGamePaused) return;
        if (cam == null) cam = boundPlayerCamera != null ? boundPlayerCamera : ResolveMainPlayerCamera();
        if (cam == null) return;

        Vector2 vPos = GridCrawlerController.GetActiveVirtualScreenPos();

        bool escPressed = false;
        bool rightClicked = false;
        bool leftClicked = false;
        bool leftHeld = false;
        float scrollWheelY = 0f;

        try
        {
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) escPressed = true;
            if (Mouse.current != null)
            {
                rightClicked = Mouse.current.rightButton.wasPressedThisFrame;
                leftClicked = Mouse.current.leftButton.wasPressedThisFrame;
                leftHeld = Mouse.current.leftButton.isPressed;
                scrollWheelY = Mouse.current.scroll.ReadValue().y;
            }
        }
        catch { }

        if (Mathf.Abs(scrollWheelY) < 0.01f)
        {
            try { scrollWheelY = Input.mouseScrollDelta.y * 120f; } catch { }
        }

        if (!IsForcedPurchaseMode && openInputCooldown <= 0f && (escPressed || rightClicked))
        {
            CloseMenu();
            return;
        }

        // Handle scroll wheel over panel
        bool isInsideMenu = menuPanelRect != null && RectTransformUtility.RectangleContainsScreenPoint(menuPanelRect, vPos, cam);
        if (Mathf.Abs(scrollWheelY) > 0.01f && catalogScrollRect != null && isInsideMenu)
        {
            ApplyScrollStep(scrollWheelY);
        }

        // Scrollbar drag or content drag
        if (!leftHeld)
        {
            isDraggingScrollbar = false;
            isDraggingContent = false;
        }
        else
        {
            if (isDraggingScrollbar && scrollbarTrackRect != null && catalogScrollRect != null)
            {
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(scrollbarTrackRect, vPos, cam, out Vector2 trackPt))
                {
                    Rect tr = scrollbarTrackRect.rect;
                    float norm = Mathf.InverseLerp(tr.yMin + 14f, tr.yMax - 14f, trackPt.y);
                    catalogScrollRect.verticalNormalizedPosition = Mathf.Clamp01(norm);
                }
            }
            else if (isDraggingContent && catalogScrollRect != null && scrollContentRect != null && scrollViewportRect != null)
            {
                float deltaScreenY = vPos.y - dragStartScreenY;
                float scrollableH = Mathf.Max(1f, scrollContentRect.rect.height - scrollViewportRect.rect.height);
                if (scrollableH > 1f)
                {
                    float normDelta = -deltaScreenY / Mathf.Max(160f, scrollableH * 0.65f);
                    catalogScrollRect.verticalNormalizedPosition = Mathf.Clamp01(dragStartNormalizedPos + normDelta);
                }
            }
        }

        UpdateScrollbarThumbVisual();

        if (!isTransitioning && currentPath != null)
        {
            RefreshLiveRowStates();
        }

        bool isInsideViewport = scrollViewportRect != null && RectTransformUtility.RectangleContainsScreenPoint(scrollViewportRect, vPos, cam);
        bool hoveringClose = !IsForcedPurchaseMode && headerCloseButton != null && headerCloseButton.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(headerCloseButton.GetComponent<RectTransform>(), vPos, cam);
        bool hoveringScrollUp = scrollUpButton != null && scrollUpButton.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(scrollUpButton.GetComponent<RectTransform>(), vPos, cam);
        bool hoveringScrollDown = scrollDownButton != null && scrollDownButton.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(scrollDownButton.GetComponent<RectTransform>(), vPos, cam);
        bool hoveringScrollbar = scrollbarTrackRect != null && scrollbarTrackRect.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(scrollbarTrackRect, vPos, cam);

        int hoveredActionTier = -1;
        string hoverHint = "";

        if (isInsideViewport)
        {
            for (int i = 0; i < tierRows.Count; i++)
            {
                TierRowWidgets row = tierRows[i];
                if (row == null || row.actionButtonRect == null || !row.rootObj.activeInHierarchy) continue;

                if (RectTransformUtility.RectangleContainsScreenPoint(row.actionButtonRect, vPos, cam))
                {
                    if (row.actionButton != null && row.actionButton.interactable)
                    {
                        hoveredActionTier = row.tierIndex;
                    }
                    break;
                }
            }
        }

        bool hoveringInteractive = hoveringClose || hoveringScrollUp || hoveringScrollDown || hoveringScrollbar || hoveredActionTier >= 0;
        if (!isInsideMenu && !IsForcedPurchaseMode)
        {
            hoverHint = "Exit";
            hoveringInteractive = true;
        }

        if (cachedPlayerController != null)
        {
            cachedPlayerController.SetFocusCursorVisuals(true, hoveringInteractive, hoverHint);
        }

        if (isTransitioning || openInputCooldown > 0f || !leftClicked) return;

        if (!isInsideMenu)
        {
            if (!IsForcedPurchaseMode) CloseMenu();
            return;
        }

        if (hoveringClose)
        {
            CloseMenu();
            return;
        }

        if (hoveringScrollUp)
        {
            ApplyScrollStep(160f);
            if (audioSource != null && clickSound != null) audioSource.PlayOneShot(clickSound, 0.55f);
            return;
        }

        if (hoveringScrollDown)
        {
            ApplyScrollStep(-160f);
            if (audioSource != null && clickSound != null) audioSource.PlayOneShot(clickSound, 0.55f);
            return;
        }

        if (hoveringScrollbar)
        {
            isDraggingScrollbar = true;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(scrollbarTrackRect, vPos, cam, out Vector2 trackPt))
            {
                Rect tr = scrollbarTrackRect.rect;
                catalogScrollRect.verticalNormalizedPosition = Mathf.Clamp01(Mathf.InverseLerp(tr.yMin + 14f, tr.yMax - 14f, trackPt.y));
                UpdateScrollbarThumbVisual();
            }
            return;
        }

        if (hoveredActionTier >= 0)
        {
            OnTierRowActionClicked(hoveredActionTier);
            return;
        }

        if (isInsideViewport && catalogScrollRect != null)
        {
            isDraggingContent = true;
            dragStartScreenY = vPos.y;
            dragStartNormalizedPos = catalogScrollRect.verticalNormalizedPosition;
        }
    }

    private void ApplyScrollStep(float wheelDelta)
    {
        if (catalogScrollRect == null || scrollContentRect == null || scrollViewportRect == null) return;
        float scrollableH = scrollContentRect.rect.height - scrollViewportRect.rect.height;
        if (scrollableH <= 1f)
        {
            catalogScrollRect.verticalNormalizedPosition = 1f;
            return;
        }

        float notches = Mathf.Clamp(Mathf.Abs(wheelDelta) / 120f, 0.35f, 3f) * Mathf.Sign(wheelDelta);
        float deltaNorm = (notches * 115f) / scrollableH;
        catalogScrollRect.verticalNormalizedPosition = Mathf.Clamp01(catalogScrollRect.verticalNormalizedPosition + deltaNorm);
        UpdateScrollbarThumbVisual();
    }

    private void UpdateScrollbarThumbVisual()
    {
        if (scrollbarTrackRect == null || scrollbarThumbRect == null || scrollContentRect == null || scrollViewportRect == null || catalogScrollRect == null)
            return;

        float contentH = scrollContentRect.rect.height;
        float viewportH = scrollViewportRect.rect.height;
        bool needsScroll = contentH > viewportH + 4f;

        scrollbarTrackRect.gameObject.SetActive(needsScroll);
        if (scrollUpButton != null) scrollUpButton.gameObject.SetActive(needsScroll);
        if (scrollDownButton != null) scrollDownButton.gameObject.SetActive(needsScroll);
        if (!needsScroll) return;

        float ratio = Mathf.Clamp(viewportH / Mathf.Max(1f, contentH), 0.14f, 1f);
        float trackH = Mathf.Max(40f, scrollbarTrackRect.rect.height - 8f);
        float thumbH = Mathf.Max(26f, trackH * ratio);
        float travel = Mathf.Max(0f, trackH - thumbH);
        float norm = Mathf.Clamp01(catalogScrollRect.verticalNormalizedPosition);
        SaveCurrentScrollPosition();

        scrollbarThumbRect.sizeDelta = new Vector2(10f, thumbH);
        scrollbarThumbRect.anchoredPosition = new Vector2(0f, 4f + norm * travel);
    }

    // =========================================================================
    // BUY / EQUIP ACTIONS & LIVE ROW UPDATES
    // =========================================================================

    public void OnTierRowActionClicked(int tierIndex)
    {
        if (isTransitioning || currentPath == null || UpgradeManager.Instance == null) return;
        if (currentPath.tiers == null || tierIndex < 0 || tierIndex >= currentPath.tiers.Count) return;

        viewingIndex = tierIndex;

        if (!UpgradeManager.Instance.IsTierAvailableToBuy(currentPath, tierIndex))
        {
            if (audioSource != null && cantAffordSound != null) audioSource.PlayOneShot(cantAffordSound);
            else if (audioSource != null && clickSound != null) audioSource.PlayOneShot(clickSound, 0.5f);
            return;
        }

        bool isOwned = currentPath.unlockedIndices != null && currentPath.unlockedIndices.Contains(tierIndex);
        if (isOwned)
        {
            if (currentPath.equippedIndex != tierIndex)
            {
                if (audioSource != null && equipSound != null) audioSource.PlayOneShot(equipSound);
                UpgradeManager.Instance.FinalizeEquip(currentPath, tierIndex);
                RefreshLiveRowStates();
            }
            return;
        }

        if (UpgradeManager.Instance.TryPurchaseUpgrade(currentPath, tierIndex))
        {
            if (audioSource != null && buySound != null) audioSource.PlayOneShot(buySound);
            UpgradeManager.Instance.FinalizeEquip(currentPath, tierIndex);
            RefreshLiveRowStates();
        }
        else
        {
            if (audioSource != null && cantAffordSound != null) audioSource.PlayOneShot(cantAffordSound);
            else if (audioSource != null && clickSound != null) audioSource.PlayOneShot(clickSound, 0.6f);
        }
    }

    private void RebuildTierRows()
    {
        if (scrollContentRect == null || currentPath == null || currentPath.tiers == null) return;

        for (int i = 0; i < tierRows.Count; i++)
        {
            if (tierRows[i] != null && tierRows[i].rootObj != null)
            {
                Destroy(tierRows[i].rootObj);
            }
        }
        tierRows.Clear();

        UpdateCategoryHeaderLabels();

        TMP_FontAsset sharedFont = ResolveSharedTMPFont();
        Sprite whiteSpr = GetWhiteSprite();

        for (int i = 0; i < currentPath.tiers.Count; i++)
        {
            UpgradeTier tier = currentPath.tiers[i];
            if (tier == null) continue;

            int capturedIdx = i;
            GameObject rowObj = CreateUIPanel($"TierRow_{i}", scrollContentRect, new Color(0.08f, 0.12f, 0.17f, 0.94f));
            RectTransform rowRT = rowObj.GetComponent<RectTransform>();
            rowRT.sizeDelta = new Vector2(0f, 128f);

            LayoutElement rowLE = rowObj.AddComponent<LayoutElement>();
            rowLE.preferredHeight = 128f;
            rowLE.minHeight = 128f;

            Image rowBg = rowObj.GetComponent<Image>();
            rowBg.sprite = whiteSpr;
            rowBg.maskable = true;
            rowBg.raycastTarget = false;

            // Left accent bar
            GameObject accentObj = CreateUIPanel("Accent", rowObj.transform, new Color(0.28f, 0.72f, 0.88f, 0.9f));
            RectTransform accentRT = accentObj.GetComponent<RectTransform>();
            accentRT.anchorMin = new Vector2(0f, 0f);
            accentRT.anchorMax = new Vector2(0f, 1f);
            accentRT.pivot = new Vector2(0f, 0.5f);
            accentRT.sizeDelta = new Vector2(6f, 0f);
            accentRT.anchoredPosition = Vector2.zero;
            Image accentImg = accentObj.GetComponent<Image>();
            accentImg.sprite = whiteSpr;
            accentImg.maskable = true;
            accentImg.raycastTarget = false;

            // Static 3D model preview icon frame (large, bright studio backdrop for crisp readability!)
            GameObject iconBorderObj = CreateUIPanel("IconBorder", rowObj.transform, new Color(0.36f, 0.56f, 0.72f, 0.65f));
            RectTransform iconBorderRT = iconBorderObj.GetComponent<RectTransform>();
            iconBorderRT.anchorMin = new Vector2(0f, 0.5f);
            iconBorderRT.anchorMax = new Vector2(0f, 0.5f);
            iconBorderRT.pivot = new Vector2(0f, 0.5f);
            iconBorderRT.sizeDelta = new Vector2(114f, 114f);
            iconBorderRT.anchoredPosition = new Vector2(12f, 0f);
            Image iconBorderImg = iconBorderObj.GetComponent<Image>();
            iconBorderImg.sprite = whiteSpr;
            iconBorderImg.maskable = true;
            iconBorderImg.raycastTarget = false;

            GameObject iconFrameObj = CreateUIPanel("IconFrame", iconBorderObj.transform, new Color(0.22f, 0.29f, 0.37f, 0.98f));
            RectTransform iconFrameRT = iconFrameObj.GetComponent<RectTransform>();
            iconFrameRT.anchorMin = Vector2.zero;
            iconFrameRT.anchorMax = Vector2.one;
            iconFrameRT.offsetMin = new Vector2(2f, 2f);
            iconFrameRT.offsetMax = new Vector2(-2f, -2f);
            Image iconFrameImg = iconFrameObj.GetComponent<Image>();
            iconFrameImg.sprite = whiteSpr;
            iconFrameImg.maskable = true;
            iconFrameImg.raycastTarget = false;

            GameObject iconImgObj = new GameObject("StaticModelIcon", typeof(RectTransform), typeof(Image));
            iconImgObj.layer = rowObj.layer;
            iconImgObj.transform.SetParent(iconFrameObj.transform, false);
            RectTransform iconImgRT = iconImgObj.GetComponent<RectTransform>();
            iconImgRT.anchorMin = new Vector2(0.03f, 0.03f);
            iconImgRT.anchorMax = new Vector2(0.97f, 0.97f);
            iconImgRT.offsetMin = Vector2.zero;
            iconImgRT.offsetMax = Vector2.zero;
            Image iconImg = iconImgObj.GetComponent<Image>();
            iconImg.preserveAspect = true;
            iconImg.maskable = true;
            iconImg.raycastTarget = false;

            Sprite thumb = GetOrRenderStaticTierThumbnail(currentPath.category, i, tier);
            if (thumb != null)
            {
                iconImg.sprite = thumb;
            }
            else
            {
                iconImg.sprite = whiteSpr;
            }

            // Tier Name & Stats text
            TextMeshProUGUI nameTMP = CreateUIText(
                "TierName",
                rowObj.transform,
                tier.tierName.ToUpperInvariant(),
                24f,
                FontStyles.Bold,
                TextAlignmentOptions.Left,
                Color.white,
                sharedFont);
            nameTMP.maskable = true;
            RectTransform nameRT = nameTMP.rectTransform;
            nameRT.anchorMin = new Vector2(0f, 0.52f);
            nameRT.anchorMax = new Vector2(1f, 0.95f);
            nameRT.offsetMin = new Vector2(138f, 0f);
            nameRT.offsetMax = new Vector2(-226f, -6f);

            TextMeshProUGUI descTMP = CreateUIText(
                "TierDesc",
                rowObj.transform,
                BuildTierStatDescription(currentPath.category, tier),
                18f,
                FontStyles.Normal,
                TextAlignmentOptions.Left,
                new Color(0.76f, 0.85f, 0.92f, 0.95f),
                sharedFont);
            descTMP.maskable = true;
            descTMP.textWrappingMode = TextWrappingModes.Normal;
            descTMP.enableAutoSizing = true;
            descTMP.fontSizeMin = 14f;
            descTMP.fontSizeMax = 18f;
            RectTransform descRT = descTMP.rectTransform;
            descRT.anchorMin = new Vector2(0f, 0.06f);
            descRT.anchorMax = new Vector2(1f, 0.52f);
            descRT.offsetMin = new Vector2(138f, 6f);
            descRT.offsetMax = new Vector2(-226f, 0f);

            // Right Action Button ([ BUY & EQUIP ] / [ EQUIP ] / [ EQUIPPED ] / [ LOCKED ])
            Button actionBtn = CreateUIButton(
                "ActionBtn",
                rowObj.transform,
                "LOCKED",
                18f,
                new Color(0.20f, 0.24f, 0.28f, 0.9f),
                Color.white,
                sharedFont,
                out Image actionBtnImg,
                out TextMeshProUGUI actionBtnLabel);
            actionBtnImg.sprite = whiteSpr;
            actionBtnImg.maskable = true;
            actionBtnLabel.maskable = true;
            actionBtnLabel.enableAutoSizing = true;
            actionBtnLabel.fontSizeMin = 12f;
            actionBtnLabel.fontSizeMax = 19f;
            RectTransform actionRT = actionBtn.GetComponent<RectTransform>();
            actionRT.anchorMin = new Vector2(1f, 0.5f);
            actionRT.anchorMax = new Vector2(1f, 0.5f);
            actionRT.pivot = new Vector2(1f, 0.5f);
            actionRT.sizeDelta = new Vector2(204f, 76f);
            actionRT.anchoredPosition = new Vector2(-12f, 0f);
            actionBtn.onClick.AddListener(() => OnTierRowActionClicked(capturedIdx));

            tierRows.Add(new TierRowWidgets
            {
                rootObj = rowObj,
                rowRect = rowRT,
                bgImage = rowBg,
                leftAccentImage = accentImg,
                iconFrameImage = iconFrameImg,
                iconImage = iconImg,
                nameText = nameTMP,
                descText = descTMP,
                actionButton = actionBtn,
                actionButtonRect = actionRT,
                actionButtonImage = actionBtnImg,
                actionButtonLabel = actionBtnLabel,
                tierIndex = i
            });
        }

        Canvas.ForceUpdateCanvases();
        if (scrollContentRect != null) LayoutRebuilder.ForceRebuildLayoutImmediate(scrollContentRect);

        // Restore the player's last scroll position for this category, or start cleanly at the top (1f)
        if (catalogScrollRect != null)
        {
            float targetNorm = savedScrollPositions.TryGetValue(currentCategory, out float savedNorm)
                ? Mathf.Clamp01(savedNorm)
                : 1f;
            catalogScrollRect.verticalNormalizedPosition = targetNorm;
        }
        UpdateScrollbarThumbVisual();
    }

    private void UpdateCategoryHeaderLabels()
    {
        if (headerCategoryTitleText != null)
        {
            switch (currentCategory)
            {
                case UpgradeCategory.SpeedMultiplier:
                    headerCategoryTitleText.text = "DVD PLAYERS";
                    break;
                case UpgradeCategory.MoneyMultiplier:
                    headerCategoryTitleText.text = "DVD DISCS";
                    break;
                case UpgradeCategory.RemoteUpgrade:
                    headerCategoryTitleText.text = "TV REMOTES";
                    break;
            }
        }

        if (headerCategorySubtitleText != null)
        {
            switch (currentCategory)
            {
                case UpgradeCategory.SpeedMultiplier:
                    headerCategorySubtitleText.text = "Upgrades Bounce Speed & Physical Player Deck";
                    break;
                case UpgradeCategory.MoneyMultiplier:
                    headerCategorySubtitleText.text = "Upgrades Bounce Payout & TV Screen Video";
                    break;
                case UpgradeCategory.RemoteUpgrade:
                    headerCategorySubtitleText.text = "Upgrades Screen Abilities & Remote Minigames";
                    break;
            }
        }
    }

    private string BuildTierStatDescription(UpgradeCategory category, UpgradeTier tier)
    {
        if (tier == null) return "";
        if (category == UpgradeCategory.MoneyMultiplier)
        {
            double baseEdge = (UpgradeManager.Instance != null && UpgradeManager.Instance.bouncer != null)
                ? UpgradeManager.Instance.bouncer.edgeReward
                : 0.1;
            double bounceMoney = baseEdge * (double)tier.multiplierValue;
            return $"{CurrencyFormatter.Format(bounceMoney)} / bounce  ({CurrencyFormatter.FormatMultiplier(tier.multiplierValue)})";
        }
        if (category == UpgradeCategory.SpeedMultiplier)
        {
            double cashMult = tier.exactCashMultiplier > 1.0 ? tier.exactCashMultiplier : 1.0;
            return $"Speed: x{tier.multiplierValue:0.##} | Cash: {CurrencyFormatter.FormatMultiplier(cashMult)}";
        }
        double remoteMult = tier.exactCashMultiplier > 1.0 ? tier.exactCashMultiplier : 1.0;
        string baseDesc = !string.IsNullOrEmpty(tier.customDescription) ? tier.customDescription : "Special TV Remote Mode";
        return remoteMult > 1.0
            ? $"{baseDesc} | Active Cash: {CurrencyFormatter.FormatMultiplier(remoteMult)}"
            : baseDesc;
    }

    private void RefreshLiveRowStates()
    {
        if (currentPath == null || currentPath.tiers == null) return;

        double wallet = (UpgradeManager.Instance != null && UpgradeManager.Instance.bouncer != null)
            ? UpgradeManager.Instance.bouncer.currentMoney
            : 0.0;

        if (headerWalletText != null)
        {
            headerWalletText.text = CurrencyFormatter.Format(wallet);
        }

        for (int i = 0; i < tierRows.Count; i++)
        {
            TierRowWidgets row = tierRows[i];
            if (row == null || row.tierIndex < 0 || row.tierIndex >= currentPath.tiers.Count) continue;

            UpgradeTier tier = currentPath.tiers[row.tierIndex];
            bool isAvailable = UpgradeManager.Instance == null || UpgradeManager.Instance.IsTierAvailableToBuy(currentPath, row.tierIndex);
            bool isOwned = currentPath.unlockedIndices != null && currentPath.unlockedIndices.Contains(row.tierIndex);
            bool isEquipped = currentPath.equippedIndex == row.tierIndex;
            double cost = UpgradeManager.Instance != null ? UpgradeManager.Instance.GetTierCost(tier) : (double)tier.cost;
            bool canAfford = wallet >= cost;

            if (!isAvailable)
            {
                // Locked: dim icon frame AND redact tier name + description
                row.bgImage.color = new Color(0.06f, 0.08f, 0.11f, 0.86f);
                row.leftAccentImage.color = new Color(0.28f, 0.30f, 0.33f, 0.55f);
                row.iconFrameImage.color = new Color(0.11f, 0.14f, 0.18f, 0.92f);
                row.iconImage.color = new Color(0.24f, 0.27f, 0.32f, 0.65f);
                row.nameText.color = new Color(0.45f, 0.48f, 0.52f, 0.65f);
                row.nameText.text = "??????????";
                row.descText.color = new Color(0.38f, 0.40f, 0.44f, 0.60f);
                row.descText.text = "Wait for Unknown Number call";

                row.actionButton.interactable = false;
                row.actionButtonImage.color = new Color(0.18f, 0.20f, 0.23f, 0.85f);
                row.actionButtonLabel.color = new Color(0.55f, 0.58f, 0.62f, 0.80f);
                row.actionButtonLabel.text = "LOCKED";
            }
            else if (isEquipped)
            {
                row.bgImage.color = new Color(0.11f, 0.23f, 0.31f, 0.96f);
                row.leftAccentImage.color = new Color(0.32f, 0.94f, 1.0f, 1.0f);
                row.iconFrameImage.color = new Color(0.24f, 0.38f, 0.48f, 0.98f);
                row.iconImage.color = Color.white;
                row.nameText.color = new Color(0.62f, 0.96f, 1.0f, 1.0f);
                row.nameText.text = tier.tierName.ToUpperInvariant();
                row.descText.color = new Color(0.84f, 0.94f, 0.98f, 0.95f);
                row.descText.text = BuildTierStatDescription(currentPath.category, tier);

                row.actionButton.interactable = false;
                row.actionButtonImage.color = new Color(0.14f, 0.40f, 0.50f, 0.95f);
                row.actionButtonLabel.color = new Color(0.75f, 0.98f, 1.0f, 1.0f);
                row.actionButtonLabel.text = "EQUIPPED";
            }
            else if (isOwned)
            {
                row.bgImage.color = new Color(0.09f, 0.15f, 0.22f, 0.95f);
                row.leftAccentImage.color = new Color(0.32f, 0.86f, 0.54f, 1.0f);
                row.iconFrameImage.color = new Color(0.22f, 0.29f, 0.37f, 0.98f);
                row.iconImage.color = Color.white;
                row.nameText.color = Color.white;
                row.nameText.text = tier.tierName.ToUpperInvariant();
                row.descText.color = new Color(0.76f, 0.86f, 0.92f, 0.95f);
                row.descText.text = BuildTierStatDescription(currentPath.category, tier);

                row.actionButton.interactable = true;
                row.actionButtonImage.color = new Color(0.18f, 0.64f, 0.86f, 1.0f);
                row.actionButtonLabel.color = Color.white;
                row.actionButtonLabel.text = "EQUIP";
            }
            else
            {
                row.bgImage.color = new Color(0.09f, 0.13f, 0.19f, 0.95f);
                row.leftAccentImage.color = canAfford
                    ? new Color(1.0f, 0.82f, 0.26f, 1.0f)
                    : new Color(0.60f, 0.24f, 0.24f, 0.88f);
                row.iconFrameImage.color = new Color(0.24f, 0.30f, 0.38f, 0.98f);
                row.iconImage.color = Color.white;
                row.nameText.color = Color.white;
                row.nameText.text = tier.tierName.ToUpperInvariant();
                row.descText.color = new Color(0.76f, 0.86f, 0.92f, 0.95f);
                row.descText.text = BuildTierStatDescription(currentPath.category, tier);

                row.actionButton.interactable = true;
                if (canAfford)
                {
                    row.actionButtonImage.color = new Color(0.18f, 0.72f, 0.40f, 1.0f);
                    row.actionButtonLabel.color = Color.white;
                    row.actionButtonLabel.text = $"BUY {CurrencyFormatter.Format(cost)}";
                }
                else
                {
                    row.actionButtonImage.color = new Color(0.42f, 0.16f, 0.18f, 0.92f);
                    row.actionButtonLabel.color = new Color(1.0f, 0.80f, 0.80f, 0.95f);
                    row.actionButtonLabel.text = $"BUY {CurrencyFormatter.Format(cost)}";
                }
            }
        }
    }

    // =========================================================================
    // STATIC (NON-ANIMATED) 3D MODEL PREVIEW ICON SNAPSHOT RENDERER
    // =========================================================================

    public static void ClearThumbnailCache()
    {
        cachedStaticThumbnails.Clear();
    }

    private Sprite GetOrRenderStaticTierThumbnail(UpgradeCategory category, int tierIdx, UpgradeTier tier)
    {
        if (tier == null) return null;
        string cacheKey = $"{category}_{tierIdx}_{tier.tierName}";
        if (cachedStaticThumbnails.TryGetValue(cacheKey, out Sprite cached) && cached != null)
        {
            return cached;
        }

        GameObject sourceObj = ResolvePreviewSourceObject(category, tier);
        if (sourceObj == null) return null;

        Sprite generated = RenderStaticModelThumbnail(category, tier, sourceObj);
        if (generated != null)
        {
            cachedStaticThumbnails[cacheKey] = generated;
        }
        return generated;
    }

    private GameObject ResolvePreviewSourceObject(UpgradeCategory category, UpgradeTier tier)
    {
        if (tier == null) return null;

        if (category == UpgradeCategory.RemoteUpgrade)
        {
            if (tier.previewPrefab != null && tier.previewPrefab.name != "remote") return tier.previewPrefab;
            if (tier.worldGameObject != null && tier.worldGameObject.name != "remote") return tier.worldGameObject;
            GameObject foundRemote = UpgradeManager.FindRemoteVisualObjectInScene();
            if (foundRemote != null) return foundRemote;
        }

        if (tier.previewPrefab != null) return tier.previewPrefab;
        if (tier.worldGameObject != null) return tier.worldGameObject;

        if (currentPath != null && currentPath.tiers != null && currentPath.tiers.Count > 0 && currentPath.tiers[0] != null)
        {
            if (currentPath.tiers[0].previewPrefab != null) return currentPath.tiers[0].previewPrefab;
            if (currentPath.tiers[0].worldGameObject != null) return currentPath.tiers[0].worldGameObject;
        }

        return null;
    }

    private static Sprite RenderStaticModelThumbnail(UpgradeCategory category, UpgradeTier tier, GameObject sourceObj)
    {
        const int thumbSize = 384;
        const int previewLayer = 31;

        GameObject tempRoot = null;
        RenderTexture rt = null;
        Camera cam = null;
        RenderTexture prevActive = RenderTexture.active;

        // Preserve global RenderSettings so studio thumbnail lighting never affects gameplay room
        UnityEngine.Rendering.AmbientMode prevAmbientMode = RenderSettings.ambientMode;
        Color prevAmbientLight = RenderSettings.ambientLight;
        float prevAmbientIntensity = RenderSettings.ambientIntensity;
        bool prevFog = RenderSettings.fog;

        try
        {
            tempRoot = new GameObject("TempThumbnailRenderRoot");
            tempRoot.transform.position = new Vector3(0f, -850f, 0f);

            GameObject pivot = new GameObject("ModelPivot");
            pivot.transform.SetParent(tempRoot.transform, false);
            pivot.transform.localPosition = Vector3.zero;
            pivot.transform.localRotation = Quaternion.identity;

            GameObject model = Instantiate(sourceObj, pivot.transform);
            model.SetActive(true);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;

            // Preserve relative local scale of prefab root without inheriting zero scale
            if (model.transform.localScale.sqrMagnitude < 0.0001f)
            {
                model.transform.localScale = Vector3.one;
            }

            // Strip components that could trigger side effects in the temporary clone
            MonoBehaviour[] scripts = model.GetComponentsInChildren<MonoBehaviour>(true);
            for (int i = 0; i < scripts.Length; i++)
            {
                if (scripts[i] != null) DestroyImmediate(scripts[i]);
            }
            Collider[] cols = model.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++)
            {
                if (cols[i] != null) DestroyImmediate(cols[i]);
            }
            Animator[] anims = model.GetComponentsInChildren<Animator>(true);
            for (int i = 0; i < anims.Length; i++)
            {
                if (anims[i] != null) DestroyImmediate(anims[i]);
            }
            ParticleSystem[] pss = model.GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < pss.Length; i++)
            {
                if (pss[i] != null) DestroyImmediate(pss[i].gameObject);
            }
            AudioSource[] auds = model.GetComponentsInChildren<AudioSource>(true);
            for (int i = 0; i < auds.Length; i++)
            {
                if (auds[i] != null) DestroyImmediate(auds[i]);
            }

            // ONLY strip siblings when source was the legacy scene container named "remote" with RemoteControlTV_* children!
            // Never strip sub-meshes of multi-part Remote prefabs!
            bool isLegacyRemoteContainer = string.Equals(sourceObj.name, "remote", StringComparison.OrdinalIgnoreCase);
            if (!isLegacyRemoteContainer && category == UpgradeCategory.RemoteUpgrade)
            {
                for (int i = 0; i < model.transform.childCount; i++)
                {
                    Transform ch = model.transform.GetChild(i);
                    if (ch != null && ch.name.StartsWith("RemoteControlTV", StringComparison.OrdinalIgnoreCase))
                    {
                        isLegacyRemoteContainer = true;
                        break;
                    }
                }
            }
            if (isLegacyRemoteContainer && model.transform.childCount > 1)
            {
                MeshRenderer rootMr = model.GetComponent<MeshRenderer>();
                if (rootMr != null) rootMr.enabled = false;
                bool keptOne = false;
                for (int i = model.transform.childCount - 1; i >= 0; i--)
                {
                    Transform ch = model.transform.GetChild(i);
                    if (ch == null) continue;
                    if (!keptOne && ch.GetComponentInChildren<MeshRenderer>(true) != null)
                    {
                        ch.gameObject.SetActive(true);
                        keptOne = true;
                    }
                    else
                    {
                        DestroyImmediate(ch.gameObject);
                    }
                }
            }

            // Collect all mesh renderers and put onto temp layer 31
            Renderer[] rends = model.GetComponentsInChildren<Renderer>(true);
            List<Renderer> validRends = new List<Renderer>();
            for (int i = 0; i < rends.Length; i++)
            {
                Renderer r = rends[i];
                if (r == null) continue;
                if (!(r is MeshRenderer || r is SkinnedMeshRenderer))
                {
                    r.enabled = false;
                    continue;
                }
                if (r.gameObject == model && model.transform.childCount > 0 && !r.enabled)
                {
                    continue;
                }
                r.gameObject.SetActive(true);
                r.enabled = true;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;

                // Strip Custom/DrawnShader overlay from thumbnail clones for crisp icon rendering
                Material[] sm = r.sharedMaterials;
                if (sm != null && sm.Length > 1)
                {
                    List<Material> cleanMats = null;
                    for (int mi = 0; mi < sm.Length; mi++)
                    {
                        Material m = sm[mi];
                        if (m != null && m.shader != null && m.shader.name == "Custom/DrawnShader")
                        {
                            if (cleanMats == null)
                            {
                                cleanMats = new List<Material>(sm.Length - 1);
                                for (int k = 0; k < mi; k++) cleanMats.Add(sm[k]);
                            }
                        }
                        else if (cleanMats != null)
                        {
                            cleanMats.Add(m);
                        }
                    }
                    if (cleanMats != null && cleanMats.Count > 0)
                    {
                        r.sharedMaterials = cleanMats.ToArray();
                    }
                }

                validRends.Add(r);
            }

            SetLayerRecursively(pivot, previewLayer);

            if (validRends.Count == 0)
            {
                return null;
            }

            Bounds b = validRends[0].bounds;
            for (int i = 1; i < validRends.Count; i++) b.Encapsulate(validRends[i].bounds);

            // Normalize oversized/tiny prefabs (e.g. disc/remote scale) to unit size before framing
            float initialMaxDim = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
            if (initialMaxDim > 0.0001f)
            {
                model.transform.localScale *= (1.0f / initialMaxDim);
                b = validRends[0].bounds;
                for (int i = 1; i < validRends.Count; i++) b.Encapsulate(validRends[i].bounds);
            }

            // Center unrotated model bounds onto pivot origin
            model.transform.position += (pivot.transform.position - b.center);

            // Apply consistent, high-visibility 3/4 hero angles tailored per category (Camera at -Z looking +Z)
            Quaternion staticRot;
            if (category == UpgradeCategory.MoneyMultiplier)
            {
                // Auto-detect thinnest disc axis so the flat label face always presents cleanly 3/4 to camera
                Vector3 sz = b.size;
                if (sz.y <= sz.x && sz.y <= sz.z)
                    staticRot = Quaternion.Euler(-66f, 0f, -14f);
                else if (sz.x <= sz.y && sz.x <= sz.z)
                    staticRot = Quaternion.Euler(-14f, -68f, 0f);
                else
                    staticRot = Quaternion.Euler(-18f, 22f, 0f);
            }
            else if (category == UpgradeCategory.SpeedMultiplier)
            {
                // DVD Players: front +Z, top +Y -> rotate Y by 150deg so front faces -Z camera, tilt X -22deg to show top controls!
                staticRot = Quaternion.Euler(-22f, 0f, 0f) * Quaternion.Euler(0f, 150f, 0f);
            }
            else
            {
                // TV Remotes: buttons +Y, IR tip +Z -> tilt X -66deg so button face aims toward camera + diagonal roll -26deg!
                staticRot = Quaternion.Euler(0f, 0f, -26f) * Quaternion.Euler(-66f, 0f, 0f) * Quaternion.Euler(0f, 16f, 0f);
            }

            pivot.transform.rotation = staticRot;

            Bounds rotBounds = validRends[0].bounds;
            for (int i = 1; i < validRends.Count; i++) rotBounds.Encapsulate(validRends[i].bounds);

            float maxHalfExtent = Mathf.Max(0.01f, Mathf.Max(rotBounds.extents.x, rotBounds.extents.y));
            float camDist = Mathf.Max(0.5f, rotBounds.extents.z + maxHalfExtent * 3.0f);

            GameObject camObj = new GameObject("ThumbnailCam");
            camObj.transform.SetParent(tempRoot.transform, false);
            camObj.transform.position = rotBounds.center - Vector3.forward * camDist;
            camObj.transform.rotation = Quaternion.identity;

            cam = camObj.AddComponent<Camera>();
            cam.enabled = false;
            cam.orthographic = true;
            cam.orthographicSize = maxHalfExtent * 1.04f;
            cam.nearClipPlane = 0.02f;
            cam.farClipPlane = Mathf.Max(20f, camDist * 4f);
            cam.aspect = 1f;
            cam.cullingMask = (1 << previewLayer);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.allowMSAA = false;

            UniversalAdditionalCameraData uacd = camObj.AddComponent<UniversalAdditionalCameraData>();
            if (uacd != null) uacd.renderPostProcessing = false;

            // Bright 3-point studio lighting scoped strictly to previewLayer
            GameObject keyLightObj = new GameObject("ThumbnailKeyLight");
            keyLightObj.transform.SetParent(tempRoot.transform, false);
            keyLightObj.transform.rotation = Quaternion.Euler(28f, -32f, 0f);
            Light keyLight = keyLightObj.AddComponent<Light>();
            keyLight.type = LightType.Directional;
            keyLight.intensity = 1.85f;
            keyLight.color = new Color(1.0f, 0.98f, 0.95f, 1f);
            keyLight.shadows = LightShadows.None;
            keyLight.cullingMask = (1 << previewLayer);

            GameObject fillLightObj = new GameObject("ThumbnailFillLight");
            fillLightObj.transform.SetParent(tempRoot.transform, false);
            fillLightObj.transform.rotation = Quaternion.Euler(-12f, 138f, 0f);
            Light fillLight = fillLightObj.AddComponent<Light>();
            fillLight.type = LightType.Directional;
            fillLight.intensity = 1.05f;
            fillLight.color = new Color(0.88f, 0.94f, 1.0f, 1f);
            fillLight.shadows = LightShadows.None;
            fillLight.cullingMask = (1 << previewLayer);

            GameObject frontBounceObj = new GameObject("ThumbnailFrontBounceLight");
            frontBounceObj.transform.SetParent(tempRoot.transform, false);
            frontBounceObj.transform.rotation = Quaternion.Euler(8f, 0f, 0f);
            Light frontBounce = frontBounceObj.AddComponent<Light>();
            frontBounce.type = LightType.Directional;
            frontBounce.intensity = 0.95f;
            frontBounce.color = Color.white;
            frontBounce.shadows = LightShadows.None;
            frontBounce.cullingMask = (1 << previewLayer);

            rt = RenderTexture.GetTemporary(
                thumbSize,
                thumbSize,
                24,
                RenderTextureFormat.ARGB32,
                RenderTextureReadWrite.sRGB);

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.72f, 0.76f, 0.82f, 1f);
            RenderSettings.ambientIntensity = 1.45f;
            RenderSettings.fog = false;

            cam.targetTexture = rt;
            cam.Render();

            RenderTexture.active = rt;
            Texture2D tex = new Texture2D(thumbSize, thumbSize, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.ReadPixels(new Rect(0, 0, thumbSize, thumbSize), 0, 0);
            tex.Apply(false, true);

            return Sprite.Create(tex, new Rect(0, 0, thumbSize, thumbSize), new Vector2(0.5f, 0.5f), 100f);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[WorldSpaceUpgradeMenu] Thumbnail render failed for {tier?.tierName}: {ex.Message}");
            return null;
        }
        finally
        {
            RenderSettings.ambientMode = prevAmbientMode;
            RenderSettings.ambientLight = prevAmbientLight;
            RenderSettings.ambientIntensity = prevAmbientIntensity;
            RenderSettings.fog = prevFog;

            if (cam != null) cam.targetTexture = null;
            RenderTexture.active = prevActive;
            if (rt != null) RenderTexture.ReleaseTemporary(rt);
            if (tempRoot != null) DestroyImmediate(tempRoot);
        }
    }

    // =========================================================================
    // RUNTIME WORLD-SPACE CANVAS CONSTRUCTION
    // =========================================================================

    private void EnsureWorldMenuBuilt()
    {
        if (Application.isPlaying && EventSystem.current == null)
        {
            new GameObject("EventSystem", typeof(EventSystem), typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));
        }

        if (worldMenuCanvas != null) return;

        int uiLayer = LayerMask.NameToLayer("UI");
        if (uiLayer < 0) uiLayer = 5;

        GameObject canvasObj = new GameObject("WorldSpaceStationMenuCanvas");
        canvasObj.layer = uiLayer;

        worldMenuCanvas = canvasObj.AddComponent<Canvas>();
        worldMenuCanvas.renderMode = RenderMode.WorldSpace;
        worldMenuCanvas.sortingOrder = 5;
        worldMenuCanvas.worldCamera = ResolveMainPlayerCamera();

        worldMenuCanvasRect = canvasObj.GetComponent<RectTransform>();
        worldMenuCanvasRect.sizeDelta = new Vector2(960f, 560f);
        worldMenuCanvasRect.pivot = new Vector2(0.5f, 0.5f);

        GraphicRaycaster gr = canvasObj.AddComponent<GraphicRaycaster>();
        gr.blockingObjects = GraphicRaycaster.BlockingObjects.None;
        gr.ignoreReversedGraphics = true;

        worldMenuCanvasGroup = canvasObj.AddComponent<CanvasGroup>();
        worldMenuCanvasGroup.blocksRaycasts = true;
        worldMenuCanvasGroup.interactable = true;

        TMP_FontAsset sharedFont = ResolveSharedTMPFont();
        Sprite whiteSpr = GetWhiteSprite();

        // Outer border frame
        GameObject panelBorder = CreateUIPanel("MenuOuterBorder", canvasObj.transform, new Color(0.22f, 0.72f, 0.88f, 0.85f));
        menuPanelRect = panelBorder.GetComponent<RectTransform>();
        StretchFull(menuPanelRect);
        menuPanelRect.pivot = new Vector2(0.5f, 0.5f);
        menuPanelRect.localScale = Vector3.one;
        Image borderImg = panelBorder.GetComponent<Image>();
        borderImg.sprite = whiteSpr;
        borderImg.raycastTarget = true;

        // Inner CRT Glass Body
        GameObject panelBody = CreateUIPanel("MenuInnerBody", panelBorder.transform, new Color(0.04f, 0.06f, 0.09f, 0.90f));
        RectTransform bodyRT = panelBody.GetComponent<RectTransform>();
        bodyRT.anchorMin = Vector2.zero;
        bodyRT.anchorMax = Vector2.one;
        bodyRT.offsetMin = new Vector2(4f, 4f);
        bodyRT.offsetMax = new Vector2(-4f, -4f);
        Image bodyImg = panelBody.GetComponent<Image>();
        bodyImg.sprite = whiteSpr;
        bodyImg.raycastTarget = false;

        // Header Bar
        GameObject headerPanel = CreateUIPanel("HeaderBar", panelBody.transform, new Color(0.07f, 0.11f, 0.16f, 0.96f));
        RectTransform headerRT = headerPanel.GetComponent<RectTransform>();
        headerRT.anchorMin = new Vector2(0f, 1f);
        headerRT.anchorMax = new Vector2(1f, 1f);
        headerRT.pivot = new Vector2(0.5f, 1f);
        headerRT.sizeDelta = new Vector2(0f, 70f);
        headerRT.anchoredPosition = Vector2.zero;
        headerPanel.GetComponent<Image>().sprite = whiteSpr;

        headerCategoryTitleText = CreateUIText("CategoryTitle", headerPanel.transform, "UPGRADES", 30f, FontStyles.Bold, TextAlignmentOptions.Left, new Color(0.45f, 0.94f, 1.0f), sharedFont);
        RectTransform titleRT = headerCategoryTitleText.rectTransform;
        titleRT.anchorMin = new Vector2(0f, 0.45f);
        titleRT.anchorMax = new Vector2(0.62f, 0.96f);
        titleRT.offsetMin = new Vector2(20f, 0f);
        titleRT.offsetMax = new Vector2(0f, -4f);

        headerCategorySubtitleText = CreateUIText("CategorySubtitle", headerPanel.transform, "", 16f, FontStyles.Normal, TextAlignmentOptions.Left, new Color(0.74f, 0.85f, 0.94f, 0.92f), sharedFont);
        RectTransform subRT = headerCategorySubtitleText.rectTransform;
        subRT.anchorMin = new Vector2(0f, 0.04f);
        subRT.anchorMax = new Vector2(0.62f, 0.46f);
        subRT.offsetMin = new Vector2(20f, 2f);
        subRT.offsetMax = Vector2.zero;

        headerWalletText = CreateUIText("WalletText", headerPanel.transform, "$0", 28f, FontStyles.Bold, TextAlignmentOptions.Right, new Color(0.42f, 1.0f, 0.56f), sharedFont);
        RectTransform walRT = headerWalletText.rectTransform;
        walRT.anchorMin = new Vector2(0.62f, 0f);
        walRT.anchorMax = new Vector2(1f, 1f);
        walRT.offsetMin = new Vector2(0f, 4f);
        walRT.offsetMax = new Vector2(-74f, -4f);

        headerCloseButton = CreateUIButton("CloseBtn", headerPanel.transform, "X", 24f, new Color(0.46f, 0.14f, 0.18f, 0.96f), Color.white, sharedFont, out headerCloseButtonImg, out _);
        headerCloseButtonImg.sprite = whiteSpr;
        RectTransform closeRT = headerCloseButton.GetComponent<RectTransform>();
        closeRT.anchorMin = new Vector2(1f, 0.5f);
        closeRT.anchorMax = new Vector2(1f, 0.5f);
        closeRT.pivot = new Vector2(1f, 0.5f);
        closeRT.sizeDelta = new Vector2(48f, 46f);
        closeRT.anchoredPosition = new Vector2(-14f, 0f);
        headerCloseButton.onClick.AddListener(CloseMenu);

        // Scrollable Tier Area (leaves 28px right strip for scrollbar + ▲ / ▼ buttons)
        GameObject scrollArea = new GameObject("ScrollView", typeof(RectTransform), typeof(ScrollRect));
        scrollArea.layer = uiLayer;
        scrollArea.transform.SetParent(panelBody.transform, false);
        RectTransform scrollRT = scrollArea.GetComponent<RectTransform>();
        scrollRT.anchorMin = new Vector2(0f, 0f);
        scrollRT.anchorMax = new Vector2(1f, 1f);
        scrollRT.offsetMin = new Vector2(10f, 10f);
        scrollRT.offsetMax = new Vector2(-36f, -76f);

        catalogScrollRect = scrollArea.GetComponent<ScrollRect>();
        catalogScrollRect.horizontal = false;
        catalogScrollRect.vertical = true;
        catalogScrollRect.movementType = ScrollRect.MovementType.Clamped;
        catalogScrollRect.scrollSensitivity = 36f;

        GameObject viewportObj = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D), typeof(Image));
        viewportObj.layer = uiLayer;
        viewportObj.transform.SetParent(scrollArea.transform, false);
        scrollViewportRect = viewportObj.GetComponent<RectTransform>();
        StretchFull(scrollViewportRect);
        Image vpImg = viewportObj.GetComponent<Image>();
        vpImg.sprite = whiteSpr;
        vpImg.color = new Color(0f, 0f, 0f, 0.01f);
        vpImg.raycastTarget = false;

        GameObject contentObj = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        contentObj.layer = uiLayer;
        contentObj.transform.SetParent(viewportObj.transform, false);
        scrollContentRect = contentObj.GetComponent<RectTransform>();
        scrollContentRect.anchorMin = new Vector2(0f, 1f);
        scrollContentRect.anchorMax = new Vector2(1f, 1f);
        scrollContentRect.pivot = new Vector2(0.5f, 1f);
        scrollContentRect.anchoredPosition = Vector2.zero;
        scrollContentRect.sizeDelta = Vector2.zero;

        VerticalLayoutGroup vlg = contentObj.GetComponent<VerticalLayoutGroup>();
        vlg.spacing = 8f;
        vlg.padding = new RectOffset(4, 4, 4, 6);
        vlg.childAlignment = TextAnchor.UpperCenter;
        vlg.childControlWidth = true;
        vlg.childControlHeight = false;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        ContentSizeFitter csf = contentObj.GetComponent<ContentSizeFitter>();
        csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        catalogScrollRect.viewport = scrollViewportRect;
        catalogScrollRect.content = scrollContentRect;

        // Right-side Scrollbar Track + Up/Down buttons
        scrollUpButton = CreateUIButton("ScrollUpBtn", panelBody.transform, "\u25B2", 14f, new Color(0.14f, 0.22f, 0.30f, 0.95f), new Color(0.75f, 0.94f, 1f), sharedFont, out Image upImg, out _);
        upImg.sprite = whiteSpr;
        RectTransform upRT = scrollUpButton.GetComponent<RectTransform>();
        upRT.anchorMin = new Vector2(1f, 1f);
        upRT.anchorMax = new Vector2(1f, 1f);
        upRT.pivot = new Vector2(1f, 1f);
        upRT.sizeDelta = new Vector2(22f, 24f);
        upRT.anchoredPosition = new Vector2(-8f, -78f);
        scrollUpButton.onClick.AddListener(() => ApplyScrollStep(160f));

        scrollDownButton = CreateUIButton("ScrollDownBtn", panelBody.transform, "\u25BC", 14f, new Color(0.14f, 0.22f, 0.30f, 0.95f), new Color(0.75f, 0.94f, 1f), sharedFont, out Image dnImg, out _);
        dnImg.sprite = whiteSpr;
        RectTransform dnRT = scrollDownButton.GetComponent<RectTransform>();
        dnRT.anchorMin = new Vector2(1f, 0f);
        dnRT.anchorMax = new Vector2(1f, 0f);
        dnRT.pivot = new Vector2(1f, 0f);
        dnRT.sizeDelta = new Vector2(22f, 24f);
        dnRT.anchoredPosition = new Vector2(-8f, 12f);
        scrollDownButton.onClick.AddListener(() => ApplyScrollStep(-160f));

        GameObject trackObj = CreateUIPanel("ScrollbarTrack", panelBody.transform, new Color(0.08f, 0.12f, 0.17f, 0.95f));
        scrollbarTrackRect = trackObj.GetComponent<RectTransform>();
        scrollbarTrackRect.anchorMin = new Vector2(1f, 0f);
        scrollbarTrackRect.anchorMax = new Vector2(1f, 1f);
        scrollbarTrackRect.pivot = new Vector2(1f, 0.5f);
        scrollbarTrackRect.offsetMin = new Vector2(-26f, 40f);
        scrollbarTrackRect.offsetMax = new Vector2(-12f, -106f);
        trackObj.GetComponent<Image>().sprite = whiteSpr;

        GameObject thumbObj = CreateUIPanel("ScrollbarThumb", trackObj.transform, new Color(0.32f, 0.80f, 0.96f, 0.95f));
        scrollbarThumbRect = thumbObj.GetComponent<RectTransform>();
        scrollbarThumbRect.anchorMin = new Vector2(0.5f, 0f);
        scrollbarThumbRect.anchorMax = new Vector2(0.5f, 0f);
        scrollbarThumbRect.pivot = new Vector2(0.5f, 0f);
        scrollbarThumbRect.sizeDelta = new Vector2(10f, 80f);
        scrollbarThumbRect.anchoredPosition = new Vector2(0f, 4f);
        thumbObj.GetComponent<Image>().sprite = whiteSpr;

        canvasObj.SetActive(false);
    }

    private Camera ResolveMainPlayerCamera()
    {
        SmoothCameraFollow scf = FindObjectOfType<SmoothCameraFollow>(true);
        if (scf != null)
        {
            Camera c = scf.GetComponent<Camera>();
            if (c != null && c.targetTexture == null) return c;
        }
        GridCrawlerController crawler = FindObjectOfType<GridCrawlerController>(true);
        if (crawler != null && crawler.cameraScript != null)
        {
            Camera c = crawler.cameraScript.GetComponent<Camera>();
            if (c != null && c.targetTexture == null) return c;
        }
        if (Camera.main != null && Camera.main.targetTexture == null) return Camera.main;
        Camera[] allCams = FindObjectsOfType<Camera>(true);
        for (int i = 0; i < allCams.Length; i++)
        {
            if (allCams[i] != null && allCams[i].targetTexture == null) return allCams[i];
        }
        return null;
    }

    private TMP_FontAsset ResolveSharedTMPFont()
    {
        if (titleText != null && titleText.font != null) return titleText.font;
        if (UpgradeManager.Instance != null && UpgradeManager.Instance.bouncer != null &&
            UpgradeManager.Instance.bouncer.totalMoneyText != null &&
            UpgradeManager.Instance.bouncer.totalMoneyText.font != null)
        {
            return UpgradeManager.Instance.bouncer.totalMoneyText.font;
        }
        return TMP_Settings.defaultFontAsset;
    }

    private static Sprite GetWhiteSprite()
    {
        if (whiteFallbackSprite == null)
        {
            Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            Color[] cols = new Color[] { Color.white, Color.white, Color.white, Color.white };
            tex.SetPixels(cols);
            tex.Apply(false, true);
            whiteFallbackSprite = Sprite.Create(tex, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f));
        }
        return whiteFallbackSprite;
    }

    private static GameObject CreateUIPanel(string name, Transform parent, Color bgColor)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        Image img = go.GetComponent<Image>();
        img.color = bgColor;
        img.raycastTarget = false;
        return go;
    }

    private static TextMeshProUGUI CreateUIText(
        string name,
        Transform parent,
        string content,
        float fontSize,
        FontStyles style,
        TextAlignmentOptions align,
        Color color,
        TMP_FontAsset font)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
        if (font != null) tmp.font = font;
        tmp.text = content;
        tmp.fontSize = fontSize;
        tmp.fontStyle = style;
        tmp.alignment = align;
        tmp.color = color;
        tmp.raycastTarget = false;
        return tmp;
    }

    private static Button CreateUIButton(
        string name,
        Transform parent,
        string label,
        float fontSize,
        Color bgColor,
        Color textColor,
        TMP_FontAsset font,
        out Image bgImg,
        out TextMeshProUGUI txtComp)
    {
        GameObject go = CreateUIPanel(name, parent, bgColor);
        bgImg = go.GetComponent<Image>();
        bgImg.raycastTarget = true;
        Button btn = go.AddComponent<Button>();
        btn.targetGraphic = bgImg;

        txtComp = CreateUIText("Label", go.transform, label, fontSize, FontStyles.Bold, TextAlignmentOptions.Center, textColor, font);
        StretchFull(txtComp.GetComponent<RectTransform>());
        return btn;
    }

    private static void StretchFull(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    private static void SetLayerRecursively(GameObject go, int layer)
    {
        if (go == null) return;
        go.layer = layer;
        foreach (Transform child in go.transform)
        {
            if (child != null) SetLayerRecursively(child.gameObject, layer);
        }
    }

    private void ToggleAllHitboxes(bool state)
    {
        InteractableObject[] legacyFields = new InteractableObject[]
        {
            buyInteractable,
            nextInteractable,
            prevInteractable,
            closeInteractable,
            dvdTabInteractable,
            playerTabInteractable,
            remoteTabInteractable
        };
        for (int i = 0; i < legacyFields.Length; i++)
        {
            InteractableObject io = legacyFields[i];
            if (io == null) continue;
            io.enabled = state;
            Collider c = io.GetComponent<Collider>();
            if (c != null) c.enabled = state;
        }

        Collider[] childCols = GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < childCols.Length; i++)
        {
            if (childCols[i] != null) childCols[i].enabled = state;
        }

        InteractableObject[] childIos = GetComponentsInChildren<InteractableObject>(true);
        for (int i = 0; i < childIos.Length; i++)
        {
            if (childIos[i] != null) childIos[i].enabled = state;
        }
    }
}
