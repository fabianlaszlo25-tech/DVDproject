using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;

public class GridCrawlerController : MonoBehaviour
{
    [Header("Dependencies")]
    public GridManager gridManager;
    public SmoothCameraFollow cameraScript;

    [Header("Movement Settings")]
    public float moveDuration = 0.3f;
    public float rotateDuration = 0.25f;
    public float bumpDuration = 0.2f;
    public float bumpDistance = 0.3f;
    public float postActionCooldown = 0.05f;

    [Header("UI Constraints")]
    public RectTransform cropPanel;

    [Header("Crosshair Settings")]
    public RectTransform crosshairContainer;
    public Image defaultCrosshairImg;
    public Image interactCrosshairImg;

    public static readonly Vector2 DefaultCursorHotspotPivot = new Vector2(0.03f, 0.975f);
    public static readonly Vector2 InteractCursorHotspotPivot = new Vector2(0.4285f, 0.850f);

    [Header("Interactable Text Settings")]
    public TextMeshProUGUI interactTextUI;
    [Tooltip("Underlay shadow text for crisp readability against any background.")]
    public TextMeshProUGUI interactTextShadowUI;
    public float interactReach = 3.2f;

    [Header("HUD Pause Button")]
    [Tooltip("The pause button in the HUD overlay (auto-found if not assigned).")]
    public PauseButtonUI hudPauseButton;

    [Header("Mouse Sensitivity")]
    [Tooltip("Mouse sensitivity multiplier for cursor movement (governed globally by settings).")]
    public float mouseSensitivity = 1.0f;

    [Header("Arcade / Static Mode")]
    [Tooltip("Disables all WASD/Arrow/Scroll movement, turning, grid snapping, movement arrows, and camera snapping (used in 07Arcade).")]
    public bool disableMovement = false;
    [Tooltip("Disables trash swipe clearing and the Editor 'P' phone-ring shortcut (used in 07Arcade).")]
    public bool disableTrashAndPhoneShortcuts = false;

    [HideInInspector] public Vector2 virtualMousePos;
    [HideInInspector] public bool isInTVFocusMode = false;

    private bool isActing = false;
    public bool IsActing => isActing;
    private float interactClickCooldown = 0f;

    public void SuppressInteractionsFor(float seconds)
    {
        interactClickCooldown = Mathf.Max(interactClickCooldown, seconds);
    }

    public static GridCrawlerController Instance { get; private set; }

    /// <summary>When true the player can't move or look around. Reset automatically when a new scene/player loads.</summary>
    public static bool InputFrozen = false;

    private Camera cachedMainCamera;
    private Camera cachedCameraScriptCamera;
    private Canvas cachedRootCanvas;
    private Camera cachedUiCamera;
    private bool searchedPauseButton = false;
    private readonly RaycastHit[] interactRayHits = new RaycastHit[32];
    private readonly Dictionary<int, InteractableObject> colliderInteractableCache = new Dictionary<int, InteractableObject>();
    private readonly Dictionary<int, TrashItem> colliderTrashCache = new Dictionary<int, TrashItem>();

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        InputFrozen = false;
    }

    private InputAction moveAction;
    private Vector3 textTargetScale = Vector3.zero;
    private MovementArrowUI[] allArrows;

    private Vector2 virtualCursorLocalPos;
    private bool hasInitializedVirtualMouse = false;
    private bool wasUsingCropPanel = false;

    private enum CrosshairMode { Default, Interact, Hidden }

    void Awake()
    {
        Instance = this;
        moveAction = new InputAction("Move", InputActionType.Value);
        moveAction.AddCompositeBinding("Dpad")
            .With("Up", "<Keyboard>/w").With("Up", "<Keyboard>/upArrow")
            .With("Down", "<Keyboard>/s").With("Down", "<Keyboard>/downArrow")
            .With("Left", "<Keyboard>/a").With("Left", "<Keyboard>/leftArrow")
            .With("Right", "<Keyboard>/d").With("Right", "<Keyboard>/rightArrow");

        if (interactTextUI != null) interactTextUI.transform.localScale = Vector3.zero;
        AlignCrosshairHotspots();
        SetCrosshairState(CrosshairMode.Default);

        allArrows = FindObjectsOfType<MovementArrowUI>();
        if (hudPauseButton == null) hudPauseButton = FindObjectOfType<PauseButtonUI>(true);
        searchedPauseButton = true;

        SetupInteractTextOutline();
    }

    void Start()
    {
        AlignCrosshairHotspots();
        mouseSensitivity = GlobalAudioSettings.MouseSensitivity;

        if (disableMovement && allArrows != null)
        {
            foreach (var arrow in allArrows)
            {
                if (arrow != null) arrow.gameObject.SetActive(false);
            }
        }

        if (!disableMovement)
        {
            if (gridManager != null)
            {
                transform.position = gridManager.GetClosestNodePosition(transform.position);
            }
            if (cameraScript == null) cameraScript = FindObjectOfType<SmoothCameraFollow>();
            if (cameraScript != null && cameraScript.enabled)
            {
                cameraScript.SnapToTargetImmediate();
            }
        }
    }

    void OnEnable()
    {
        moveAction.Enable();
        mouseSensitivity = GlobalAudioSettings.MouseSensitivity;
    }

    void OnDisable() => moveAction.Disable();

    /// <summary>
    /// Locks/unlocks player movement and rotation for TV Focus Mode while keeping virtual cursor active.
    /// </summary>
    public void SetTVFocusMode(bool active)
    {
        isInTVFocusMode = active;
        isActing = active;
        ResetAllArrows();

        if (allArrows != null)
        {
            bool showArrows = !active && !disableMovement;
            foreach (var arrow in allArrows)
            {
                if (arrow != null) arrow.gameObject.SetActive(showArrows);
            }
        }

        if (!active)
        {
            SetCrosshairModeState(CrosshairMode.Default);
            textTargetScale = Vector3.zero;
            if (interactTextUI != null) interactTextUI.text = "";
        }
    }

    /// <summary>
    /// Updates standard 2D crosshair state and hover text when controlled by TVFocusController.
    /// </summary>
    public void SetFocusCursorVisuals(bool showStandardReticle, bool useInteractReticle, string hoverText)
    {
        if (!showStandardReticle)
        {
            SetCrosshairModeState(CrosshairMode.Hidden);
            textTargetScale = Vector3.zero;
            if (interactTextUI != null) interactTextUI.text = "";
        }
        else
        {
            SetCrosshairModeState(useInteractReticle ? CrosshairMode.Interact : CrosshairMode.Default);
            if (interactTextUI != null)
            {
                interactTextUI.text = hoverText ?? "";
                textTargetScale = string.IsNullOrEmpty(hoverText) ? Vector3.zero : Vector3.one;
            }
        }
    }

    void Update()
    {
#if UNITY_EDITOR
        if (!disableTrashAndPhoneShortcuts && Keyboard.current != null && Keyboard.current.pKey.wasPressedThisFrame)
        {
            Story.KitchenPhone phone = Story.KitchenPhone.EnsureInstanceInScene();
            if (phone != null)
            {
                Debug.Log("[GridCrawlerController] 'P' pressed in Editor: Telephone is now ringing! Walk over to the desk phone to answer it.");
                phone.ForceRingPhoneInEditor();
                return;
            }
        }
#endif

        if (interactClickCooldown > 0f)
        {
            interactClickCooldown = Mathf.Max(0f, interactClickCooldown - Time.unscaledDeltaTime);
        }

        if (!PauseManager.IsGamePaused)
        {
            if (Cursor.lockState != CursorLockMode.Locked) Cursor.lockState = CursorLockMode.Locked;
            if (Cursor.visible) Cursor.visible = false;
        }

        CalculateVirtualMousePosition();

        // Frozen (e.g. during fullscreen shop, phone UI, or hallucinations): virtual cursor still updates, but no room movement/raycasts
        if (InputFrozen) return;

        HandleCursorAndInteractions();
        if (!disableTrashAndPhoneShortcuts)
        {
            HandleTrashSwipeClearing();
        }

        if (disableMovement || isActing || isInTVFocusMode) return;
        HandleMovementInputs();
    }

    public static Vector2 GetActiveVirtualScreenPos()
    {
        GridCrawlerController inst = Instance != null ? Instance : FindObjectOfType<GridCrawlerController>();
        if (inst != null)
        {
            return inst.virtualMousePos;
        }
        return new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
    }

    private Camera GetActiveGameplayCamera()
    {
        if (cameraScript != null)
        {
            if (cachedCameraScriptCamera == null)
            {
                cachedCameraScriptCamera = cameraScript.GetComponent<Camera>();
            }
            if (cachedCameraScriptCamera != null) return cachedCameraScriptCamera;
        }
        if (cachedMainCamera == null) cachedMainCamera = Camera.main;
        return cachedMainCamera;
    }

    private Camera GetUiCamera()
    {
        if (cachedRootCanvas == null)
        {
            if (cropPanel != null) cachedRootCanvas = cropPanel.GetComponentInParent<Canvas>();
            else if (crosshairContainer != null) cachedRootCanvas = crosshairContainer.GetComponentInParent<Canvas>();
        }
        if (cachedRootCanvas != null && cachedRootCanvas.worldCamera != null)
        {
            return cachedRootCanvas.worldCamera;
        }
        if (cachedUiCamera == null) cachedUiCamera = Camera.main;
        return cachedUiCamera;
    }

    private InteractableObject GetCachedInteractable(Collider col)
    {
        if (col == null) return null;
        int colId = col.GetInstanceID();
        if (colliderInteractableCache.TryGetValue(colId, out InteractableObject cached) && cached != null)
        {
            return cached;
        }

        InteractableObject io = col.GetComponentInParent<InteractableObject>();
        if (io == null) io = col.GetComponent<InteractableObject>();
        if (io == null) io = col.GetComponentInChildren<InteractableObject>();

        if (io != null)
        {
            colliderInteractableCache[colId] = io;
        }
        return io;
    }

    private TrashItem GetCachedTrashItem(Collider col)
    {
        if (col == null) return null;
        int colId = col.GetInstanceID();
        if (colliderTrashCache.TryGetValue(colId, out TrashItem cached) && cached != null)
        {
            return cached;
        }

        TrashItem trash = col.GetComponentInParent<TrashItem>();
        if (trash != null)
        {
            colliderTrashCache[colId] = trash;
        }
        return trash;
    }

    private void AlignCrosshairHotspots()
    {
        if (defaultCrosshairImg != null)
        {
            defaultCrosshairImg.rectTransform.pivot = DefaultCursorHotspotPivot;
            defaultCrosshairImg.rectTransform.anchoredPosition = Vector2.zero;
        }
        if (interactCrosshairImg != null)
        {
            interactCrosshairImg.rectTransform.pivot = InteractCursorHotspotPivot;
            interactCrosshairImg.rectTransform.anchoredPosition = Vector2.zero;
        }
    }

    public void SetHudCropPanelVisible(bool visible)
    {
        if (cropPanel != null && cropPanel.gameObject.activeSelf != visible)
        {
            cropPanel.gameObject.SetActive(visible);
        }
    }

    public void RecenterVirtualCursor()
    {
        Vector2 screenCenter = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        if (cropPanel != null && cropPanel.gameObject.activeInHierarchy)
        {
            if (cachedRootCanvas == null) cachedRootCanvas = cropPanel.GetComponentInParent<Canvas>();
            Camera uiCam = cachedRootCanvas != null ? cachedRootCanvas.worldCamera : null;
            virtualCursorLocalPos = cropPanel.rect.center;
            Vector3 centerWorld = cropPanel.TransformPoint(virtualCursorLocalPos);
            virtualMousePos = RectTransformUtility.WorldToScreenPoint(uiCam, centerWorld);
            wasUsingCropPanel = true;
        }
        else
        {
            virtualCursorLocalPos = Vector2.zero;
            virtualMousePos = screenCenter;
            wasUsingCropPanel = false;
        }
        hasInitializedVirtualMouse = true;

        if (crosshairContainer != null && crosshairContainer.parent != null)
        {
            Camera uiCam = GetUiCamera();
            RectTransformUtility.ScreenPointToLocalPointInRectangle(
                crosshairContainer.parent as RectTransform,
                virtualMousePos,
                uiCam,
                out Vector2 localPoint);
            crosshairContainer.localPosition = localPoint;
        }
    }

    private void CalculateVirtualMousePosition()
    {
        if (PauseManager.IsGamePaused) return;

        // When InputFrozen is active (e.g. during Fullscreen Upgrade Shop, Phone Call UI, or Ending Evaluation),
        // or when cropPanel is hidden, update virtualMousePos directly in full screen coordinates so UI swiping
        // and button clicking work smoothly across the entire 1920x1080 screen regardless of camera FOV or cropPanel!
        if (!InputFrozen && cropPanel != null && cropPanel.gameObject.activeInHierarchy)
        {
            if (cachedRootCanvas == null) cachedRootCanvas = cropPanel.GetComponentInParent<Canvas>();
            Camera uiCam = cachedRootCanvas != null ? cachedRootCanvas.worldCamera : null;
            Rect rect = cropPanel.rect;

            if (!hasInitializedVirtualMouse)
            {
                Vector2 initialMouse = Mouse.current != null ? Mouse.current.position.ReadValue() : new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
                RectTransformUtility.ScreenPointToLocalPointInRectangle(cropPanel, initialMouse, uiCam, out virtualCursorLocalPos);
                virtualCursorLocalPos.x = Mathf.Clamp(virtualCursorLocalPos.x, rect.xMin, rect.xMax);
                virtualCursorLocalPos.y = Mathf.Clamp(virtualCursorLocalPos.y, rect.yMin, rect.yMax);
                hasInitializedVirtualMouse = true;
            }
            else if (!wasUsingCropPanel)
            {
                RectTransformUtility.ScreenPointToLocalPointInRectangle(cropPanel, virtualMousePos, uiCam, out virtualCursorLocalPos);
                virtualCursorLocalPos.x = Mathf.Clamp(virtualCursorLocalPos.x, rect.xMin, rect.xMax);
                virtualCursorLocalPos.y = Mathf.Clamp(virtualCursorLocalPos.y, rect.yMin, rect.yMax);
            }
            wasUsingCropPanel = true;

            Vector2 delta = Mouse.current != null ? Mouse.current.delta.ReadValue() : new Vector2(Input.GetAxisRaw("Mouse X") * 12f, Input.GetAxisRaw("Mouse Y") * 12f);
            virtualCursorLocalPos += delta * mouseSensitivity;

            virtualCursorLocalPos.x = Mathf.Clamp(virtualCursorLocalPos.x, rect.xMin, rect.xMax);
            virtualCursorLocalPos.y = Mathf.Clamp(virtualCursorLocalPos.y, rect.yMin, rect.yMax);

            Vector3 clampedWorld = cropPanel.TransformPoint(virtualCursorLocalPos);
            virtualMousePos = RectTransformUtility.WorldToScreenPoint(uiCam, clampedWorld);
        }
        else
        {
            wasUsingCropPanel = false;
            if (!hasInitializedVirtualMouse || virtualMousePos.sqrMagnitude < 1f)
            {
                virtualMousePos = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
                hasInitializedVirtualMouse = true;
            }

            Vector2 delta = Mouse.current != null ? Mouse.current.delta.ReadValue() : new Vector2(Input.GetAxisRaw("Mouse X") * 12f, Input.GetAxisRaw("Mouse Y") * 12f);
            virtualMousePos += delta * mouseSensitivity;
            virtualMousePos.x = Mathf.Clamp(virtualMousePos.x, 0f, Screen.width);
            virtualMousePos.y = Mathf.Clamp(virtualMousePos.y, 0f, Screen.height);
        }
    }

    private void HandleCursorAndInteractions()
    {
        Camera cam = GetActiveGameplayCamera();
        if (cam == null) return;
        Camera uiCam = GetUiCamera();

        if (crosshairContainer != null && crosshairContainer.parent != null)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(
                crosshairContainer.parent as RectTransform,
                virtualMousePos,
                uiCam,
                out Vector2 localPoint);
            crosshairContainer.localPosition = localPoint;
        }

        if (interactTextUI != null)
        {
            Vector3 target = textTargetScale.sqrMagnitude < 0.01f ? Vector3.one * 0.0001f : textTargetScale;
            if ((interactTextUI.transform.localScale - target).sqrMagnitude > 0.0001f)
            {
                interactTextUI.transform.localScale = Vector3.Lerp(interactTextUI.transform.localScale, target, Time.deltaTime * 15f);
                if ((interactTextUI.transform.localScale - target).sqrMagnitude <= 0.0001f)
                {
                    interactTextUI.transform.localScale = target;
                }
            }
        }

        ResetAllArrows();

        if (hudPauseButton == null && !searchedPauseButton)
        {
            hudPauseButton = FindObjectOfType<PauseButtonUI>(true);
            searchedPauseButton = true;
        }

        if (hudPauseButton != null && hudPauseButton.gameObject.activeInHierarchy)
        {
            RectTransform pauseRect = hudPauseButton.Rect;
            if (pauseRect != null && RectTransformUtility.ScreenPointToLocalPointInRectangle(pauseRect, virtualMousePos, uiCam, out Vector2 pauseLocalPoint))
            {
                if (hudPauseButton.CheckHitbox(pauseLocalPoint))
                {
                    textTargetScale = Vector3.zero;
                    SetCrosshairModeState(CrosshairMode.Hidden); // Hide entirely while on pause button
                    hudPauseButton.SetHoverState(true);
                    if (TVFocusController.Instance != null)
                    {
                        TVFocusController.Instance.HideScreenReticle();
                    }

                    if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
                    {
                        hudPauseButton.TriggerAction();
                    }
                    return;
                }
            }
            hudPauseButton.SetHoverState(false);
        }

        // Delegate to WorldSpaceUpgradeMenu when zoomed into an upgrade station
        if (WorldSpaceUpgradeMenu.ActiveMenu != null && WorldSpaceUpgradeMenu.ActiveMenu.IsMenuOpen)
        {
            WorldSpaceUpgradeMenu.ActiveMenu.HandleMenuCursorAndInput(cam);
            return;
        }

        // Delegate to TVFocusController when in TV Focus Mode
        if (isInTVFocusMode && TVFocusController.Instance != null)
        {
            TVFocusController.Instance.HandleFocusCursorAndInput(cam);
            return;
        }

        MovementArrowUI hoveredArrow = null;
        foreach (var arrow in allArrows)
        {
            if (arrow == null || !arrow.gameObject.activeInHierarchy || arrow.Rect == null) continue;

            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(arrow.Rect, virtualMousePos, uiCam, out Vector2 arrowLocalPoint))
            {
                if (arrow.CheckHitbox(arrowLocalPoint))
                {
                    hoveredArrow = arrow;
                    break;
                }
            }
        }

        if (hoveredArrow != null)
        {
            textTargetScale = Vector3.zero;
            SetCrosshairModeState(CrosshairMode.Hidden); // Hide entirely while on arrows
            hoveredArrow.SetHoverState(true);

            if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
            {
                hoveredArrow.TriggerAction();
            }
            return;
        }

        if (interactClickCooldown > 0f || (cameraScript != null && cameraScript.IsExitingFocusTransition))
        {
            SetCrosshairModeState(CrosshairMode.Default);
            textTargetScale = Vector3.zero;
            return;
        }

        Ray ray = cam.ScreenPointToRay(virtualMousePos);

        if (TryFindHoveredInteractable(ray, out InteractableObject interactObj, out RaycastHit hit))
        {
            SetCrosshairModeState(CrosshairMode.Interact); // Show interact sprite for 3D objects

            TrashItem trash = GetCachedTrashItem(hit.collider);
            if (interactTextUI != null)
            {
                string nextInteractText = (trash != null && BarManager.Instance != null && !BarManager.Instance.CanCleanTrash)
                    ? "Too filthy to clean! Shower first"
                    : interactObj.hoverText;

                if (!string.Equals(interactTextUI.text, nextInteractText, System.StringComparison.Ordinal))
                {
                    interactTextUI.text = nextInteractText;
                }
                textTargetScale = interactObj.hideHoverText ? Vector3.zero : Vector3.one;
            }

            if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
            {
                if (trash != null && BarManager.Instance != null && !BarManager.Instance.CanCleanTrash)
                {
                    return;
                }
                interactObj.onClick?.Invoke();
            }
            return;
        }

        SetCrosshairModeState(CrosshairMode.Default); // Revert to standard dot
        textTargetScale = Vector3.zero;
    }

    private bool TryFindHoveredInteractable(Ray ray, out InteractableObject bestInteractable, out RaycastHit bestHit)
    {
        bestInteractable = null;
        bestHit = default;
        float bestDist = float.MaxValue;

        // 1. Priority check: if the KitchenPhone is ringing and the player aims at it within kitchen range,
        // never let walls, counters, or reach limits block answering the phone!
        if (Story.KitchenPhone.Instance != null && Story.KitchenPhone.Instance.IsRinging)
        {
            Bounds phoneBounds = Story.KitchenPhone.Instance.GetPhoneWorldBounds();
            phoneBounds.Expand(0.03f);
            if (phoneBounds.IntersectRay(ray, out float phoneDist) && phoneDist <= Mathf.Max(interactReach * 1.35f, 4.2f))
            {
                InteractableObject phoneIo = Story.KitchenPhone.Instance.GetPrimaryInteractable();
                if (phoneIo != null)
                {
                    bestInteractable = phoneIo;
                    bestDist = phoneDist;
                }
            }
        }

        // 2. Non-allocating raycast through the scene so non-interactable colliders (walls/counters/zones) never occlude an InteractableObject behind them
        int hitCount = Physics.RaycastNonAlloc(ray, interactRayHits, interactReach, ~0, QueryTriggerInteraction.Collide);
        for (int i = 0; i < hitCount; i++)
        {
            Collider col = interactRayHits[i].collider;
            if (col == null || !col.enabled || col.transform.lossyScale.sqrMagnitude < 0.000001f) continue;

            InteractableObject io = GetCachedInteractable(col);

            if (io != null && io.enabled && interactRayHits[i].distance < bestDist)
            {
                bestDist = interactRayHits[i].distance;
                bestInteractable = io;
                bestHit = interactRayHits[i];
            }
        }

        return bestInteractable != null;
    }

    /// <summary>While left click is held, anything trash under the cursor is cleared instantly (swipe cleaning).</summary>
    private void HandleTrashSwipeClearing()
    {
        if (isInTVFocusMode || PauseManager.IsGamePaused || interactClickCooldown > 0f || (cameraScript != null && cameraScript.IsExitingFocusTransition)) return;
        if (Mouse.current == null || !Mouse.current.leftButton.isPressed) return;

        // Cannot clean trash if at max dirtiness
        if (BarManager.Instance != null && !BarManager.Instance.CanCleanTrash) return;

        Camera cam = GetActiveGameplayCamera();
        if (cam == null) return;

        Ray ray = cam.ScreenPointToRay(virtualMousePos);
        if (Physics.Raycast(ray, out RaycastHit hit, interactReach))
        {
            TrashItem trash = GetCachedTrashItem(hit.collider);
            if (trash != null && !trash.IsClearedOrPoofing) trash.SwipeClear();
        }
    }

    private void SetCrosshairState(CrosshairMode mode)
    {
        SetCrosshairModeState(mode);
    }

    private void SetCrosshairModeState(CrosshairMode mode)
    {
        if (defaultCrosshairImg != null) defaultCrosshairImg.enabled = (mode == CrosshairMode.Default);
        if (interactCrosshairImg != null) interactCrosshairImg.enabled = (mode == CrosshairMode.Interact);
    }

    private void ResetAllArrows()
    {
        if (allArrows == null) return;
        foreach (var arrow in allArrows)
        {
            if (arrow != null) arrow.SetHoverState(false);
        }
    }

    private void HandleMovementInputs()
    {
        Vector2 input = moveAction.ReadValue<Vector2>();
        float scroll = Mouse.current != null ? Mouse.current.scroll.ReadValue().y : 0f;

        if (input.sqrMagnitude > 0 || Mathf.Abs(scroll) > 0.01f)
        {
            if (input.y > 0.5f || scroll > 0f) Action_MoveForward();
            else if (input.y < -0.5f || scroll < 0f) Action_TurnAround();
            else if (input.x > 0.5f) UI_TurnRight();
            else if (input.x < -0.5f) UI_TurnLeft();
        }
    }

    public void Action_MoveForward() { if (!disableMovement && !isActing && !isInTVFocusMode && gridManager != null) StartCoroutine(PerformMove(transform.forward, gridManager.GetValidMovePosition(transform.position, transform.forward))); }
    public void Action_TurnAround() { if (!disableMovement && !isActing && !isInTVFocusMode) StartCoroutine(PerformTurn(180f)); }
    public void UI_TurnRight() { if (!disableMovement && !isActing && !isInTVFocusMode) StartCoroutine(PerformTurn(90f)); }
    public void UI_TurnLeft() { if (!disableMovement && !isActing && !isInTVFocusMode) StartCoroutine(PerformTurn(-90f)); }

    private IEnumerator PerformMove(Vector3 targetDirection, Vector3? targetPos)
    {
        isActing = true;

        if (targetPos.HasValue)
        {
            Vector3 startPos = transform.position;
            float elapsed = 0f;
            while (elapsed < moveDuration)
            {
                float t = Mathf.SmoothStep(0f, 1f, elapsed / moveDuration);
                transform.position = Vector3.Lerp(startPos, targetPos.Value, t);
                elapsed += Time.deltaTime;
                yield return null;
            }
            transform.position = targetPos.Value;
            if (BarManager.Instance != null) BarManager.Instance.AddTiredness(0.8f); // forward step
        }
        else
        {
            Vector3 startPos = transform.position;
            Vector3 bumpPos = startPos + (targetDirection * bumpDistance);
            float elapsed = 0f;
            float halfBump = bumpDuration / 2f;

            while (elapsed < halfBump)
            {
                float t = Mathf.SmoothStep(0f, 1f, elapsed / halfBump);
                transform.position = Vector3.Lerp(startPos, bumpPos, t);
                elapsed += Time.deltaTime;
                yield return null;
            }

            elapsed = 0f;
            while (elapsed < halfBump)
            {
                float t = Mathf.SmoothStep(0f, 1f, elapsed / halfBump);
                transform.position = Vector3.Lerp(bumpPos, startPos, t);
                elapsed += Time.deltaTime;
                yield return null;
            }
            transform.position = startPos;
        }

        yield return new WaitForSeconds(postActionCooldown);
        if (!isInTVFocusMode) isActing = false;
    }

    private IEnumerator PerformTurn(float angle)
    {
        isActing = true;
        if (cameraScript != null) cameraScript.isAutoCentering = true;

        Quaternion startRot = transform.rotation;
        Quaternion targetRot = startRot * Quaternion.Euler(0f, angle, 0f);
        float elapsed = 0f;

        while (elapsed < rotateDuration)
        {
            float t = Mathf.SmoothStep(0f, 1f, elapsed / rotateDuration);
            transform.rotation = Quaternion.Slerp(startRot, targetRot, t);
            elapsed += Time.deltaTime;
            yield return null;
        }
        transform.rotation = targetRot;
        if (BarManager.Instance != null) BarManager.Instance.AddTiredness(0.3f); // turn

        if (cameraScript != null) cameraScript.isAutoCentering = false;
        yield return new WaitForSeconds(postActionCooldown);
        if (!isInTVFocusMode) isActing = false;
    }

    private void SetupInteractTextOutline()
    {
        if (interactTextUI == null) return;

        // Clean up any old duplicate shadow child if it existed from previous versions
        Transform oldShadow = interactTextUI.transform.Find("Text_Shadow");
        if (oldShadow != null)
        {
            Destroy(oldShadow.gameObject);
        }

        // Apply true Signed Distance Field (SDF) per-glyph solid black outward outline
        Material mat = interactTextUI.fontMaterial;
        if (mat != null)
        {
            mat.SetFloat(ShaderUtilities.ID_FaceDilate, 0.05f);

            mat.EnableKeyword("OUTLINE_ON");
            mat.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.28f);
            mat.SetColor(ShaderUtilities.ID_OutlineColor, Color.black);
            mat.SetFloat(ShaderUtilities.ID_OutlineSoftness, 0.02f);

            mat.EnableKeyword("UNDERLAY_ON");
            mat.SetColor(ShaderUtilities.ID_UnderlayColor, Color.black);
            mat.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0f);
            mat.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, 0f);
            mat.SetFloat(ShaderUtilities.ID_UnderlayDilate, 0.28f);
            mat.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.02f);

            interactTextUI.UpdateMeshPadding();
        }
    }
}
