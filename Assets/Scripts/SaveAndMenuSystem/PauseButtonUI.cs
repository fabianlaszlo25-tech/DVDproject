using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// HUD Pause button under the player controller's overlay canvas ("croper").
/// Uses the exact same hover scale/alpha animation and mathematical hitbox logic as MovementArrowUI,
/// driven by GridCrawlerController's raycast/virtual cursor (virtualMousePos).
/// </summary>
[DefaultExecutionOrder(-50)]
[RequireComponent(typeof(Image), typeof(RectTransform))]
public class PauseButtonUI : MonoBehaviour
{
    public GridCrawlerController controller;
    public PauseManager pauseManager;

    [Header("Hover Settings")]
    public float defaultAlpha = 0.2f;
    public float hoverAlpha = 0.8f;
    public float hoverScale = 1.2f;

    [Header("Hitbox Tuning")]
    [Tooltip("Expands the clickable area outward (in local pixels).")]
    public Vector2 hitboxPadding = new Vector2(30f, 30f);
    [Tooltip("Shifts the center of the clickable area if it feels offset.")]
    public Vector2 hitboxOffset = Vector2.zero;

    private RectTransform _rect;
    public RectTransform Rect
    {
        get
        {
            if (_rect == null) _rect = GetComponent<RectTransform>();
            return _rect;
        }
    }
    private Image img;
    private Vector3 baseScale = Vector3.one;
    private Vector3 targetScale = Vector3.one;
    private float targetAlpha;
    private bool isCurrentlyHovered = false;

    private bool hasAppliedTopRightHudPlacement = false;

    private void Awake()
    {
        _rect = GetComponent<RectTransform>();
        img = GetComponent<Image>();

        baseScale = transform.localScale;
        targetScale = baseScale;

        if (controller == null) controller = GridCrawlerController.Instance != null ? GridCrawlerController.Instance : FindObjectOfType<GridCrawlerController>(true);
        if (pauseManager == null) pauseManager = FindObjectOfType<PauseManager>(true);

        ApplyTopRightHudPlacement();

        targetAlpha = defaultAlpha;
        SetAlpha(targetAlpha);
    }

    private void Start()
    {
        ApplyTopRightHudPlacement();
    }

    private void ApplyTopRightHudPlacement()
    {
        if (hasAppliedTopRightHudPlacement || Rect == null) return;
        bool isTopHudElement = Rect.anchorMin.y > 0.8f ||
            (transform.parent != null && transform.parent.name.IndexOf("croper", System.StringComparison.OrdinalIgnoreCase) >= 0);
        if (!isTopHudElement) return;

        hasAppliedTopRightHudPlacement = true;

        Rect.anchorMin = new Vector2(1f, 1f);
        Rect.anchorMax = new Vector2(1f, 1f);
        Rect.pivot = new Vector2(0.5f, 0.5f);
        Rect.anchoredPosition = new Vector2(-28f, -28f);
    }

    private void Update()
    {
        if (img == null) img = GetComponent<Image>();
        if (controller == null && GridCrawlerController.Instance != null) controller = GridCrawlerController.Instance;

        // If controller is missing or disabled, provide fallback hit-testing
        if (controller == null || !controller.enabled)
        {
            isCurrentlyHovered = false;

            if ((pauseManager == null || !pauseManager.IsPaused))
            {
                Vector2 virtualCursorPos = GetCurrentVirtualMousePos();
                Camera uiCam = GetUICamera();

                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(Rect, virtualCursorPos, uiCam, out Vector2 localPoint))
                {
                    if (CheckHitbox(localPoint))
                    {
                        isCurrentlyHovered = true;
                    }
                }
            }

            SetHoverState(isCurrentlyHovered);

            if (isCurrentlyHovered && WasLeftMousePressedThisFrame())
            {
                isCurrentlyHovered = false;
                SetHoverState(false);
                TriggerAction();
            }
        }

        // Exact same hover scale & alpha lerp animation as MovementArrowUI (guarded to avoid dirtying canvas when settled)
        if ((transform.localScale - targetScale).sqrMagnitude > 0.0001f)
        {
            transform.localScale = Vector3.Lerp(transform.localScale, targetScale, Time.deltaTime * 12f);
            if ((transform.localScale - targetScale).sqrMagnitude <= 0.0001f)
            {
                transform.localScale = targetScale;
            }
        }

        if (img != null)
        {
            Color c = img.color;
            if (Mathf.Abs(c.a - targetAlpha) > 0.001f)
            {
                c.a = Mathf.Lerp(c.a, targetAlpha, Time.deltaTime * 12f);
                if (Mathf.Abs(c.a - targetAlpha) <= 0.001f)
                {
                    c.a = targetAlpha;
                }
                img.color = c;
            }
        }
    }

    private void LateUpdate()
    {
        // Hide the in-game crosshair dot/interact sprite while hovering the pause button,
        // matching GridCrawlerController's behavior when hovering the left/right MovementArrowUI buttons.
        if (isCurrentlyHovered && (pauseManager == null || !pauseManager.IsPaused) && controller != null && controller.enabled)
        {
            if (controller.defaultCrosshairImg != null) controller.defaultCrosshairImg.enabled = false;
            if (controller.interactCrosshairImg != null) controller.interactCrosshairImg.enabled = false;
            if (controller.interactTextUI != null) controller.interactTextUI.transform.localScale = Vector3.zero;
        }
    }

    // Custom mathematical hitbox that applies padding and offsets (identical to MovementArrowUI)
    public bool CheckHitbox(Vector2 localPoint)
    {
        Rect r = Rect.rect;

        r.position += hitboxOffset;

        r.xMin -= hitboxPadding.x;
        r.xMax += hitboxPadding.x;
        r.yMin -= hitboxPadding.y;
        r.yMax += hitboxPadding.y;

        return r.Contains(localPoint);
    }

    public void SetHoverState(bool isHovering)
    {
        isCurrentlyHovered = isHovering;
        targetScale = isHovering ? baseScale * hoverScale : baseScale;
        targetAlpha = isHovering ? hoverAlpha : defaultAlpha;
    }

    public void TriggerAction()
    {
        if (pauseManager == null) pauseManager = FindObjectOfType<PauseManager>(true);
        if (pauseManager != null)
        {
            pauseManager.PauseGame();
        }
    }

    private Vector2 GetCurrentVirtualMousePos()
    {
        if (controller != null && controller.virtualMousePos != Vector2.zero)
        {
            return controller.virtualMousePos;
        }

        Vector2 rawMouse = Vector2.zero;
        if (Mouse.current != null)
        {
            rawMouse = Mouse.current.position.ReadValue();
        }
        else
        {
            try
            {
                rawMouse = Input.mousePosition;
            }
            catch
            {
                rawMouse = Vector2.zero;
            }
        }

        return rawMouse;
    }

    private Camera GetUICamera()
    {
        Canvas parentCanvas = GetComponentInParent<Canvas>();
        if (parentCanvas != null && parentCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
        {
            if (parentCanvas.worldCamera != null) return parentCanvas.worldCamera;
            Canvas root = parentCanvas.rootCanvas;
            if (root != null && root.worldCamera != null) return root.worldCamera;
            return Camera.main;
        }
        return null;
    }

    private static bool WasLeftMousePressedThisFrame()
    {
        if (Mouse.current != null)
        {
            return Mouse.current.leftButton.wasPressedThisFrame;
        }

        try
        {
            return Input.GetMouseButtonDown(0);
        }
        catch
        {
            return false;
        }
    }

    private void SetAlpha(float alpha)
    {
        if (img == null) img = GetComponent<Image>();
        if (img == null) return;
        Color c = img.color;
        c.a = alpha;
        img.color = c;
    }
}
