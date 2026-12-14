using System.Collections;
using UnityEngine;
using TMPro;

[RequireComponent(typeof(InteractableObject))]
[RequireComponent(typeof(Collider))]
public class SlotMachineInteractiveElement : MonoBehaviour
{
    public enum SlotActionType
    {
        PullLever = 0,
        SpinButton = 1,
        BetDecrease = 2,
        BetIncrease = 3,
        BetMin = 4,
        BetMax = 5
    }

    [Header("Action Configuration")]
    public SlotMachineGameController gameController;
    public SlotActionType actionType = SlotActionType.SpinButton;

    [Header("Labels & Hover Prompt")]
    public string activeHoverPrompt = "Spin";
    public TMP_Text labelText;

    [Header("Visual Feedback")]
    public MeshRenderer primaryRenderer;
    public Color activeColor = Color.white;
    public Color disabledColor = new Color(0.28f, 0.28f, 0.31f, 1f);
    public bool animatePositionAndScale = true;
    public float hoverScaleMultiplier = 1.08f;
    public float hoverLiftOffset = 0.008f;
    public float clickPressDepth = 0.008f;
    public float transitionSpeed = 15f;
    public float clickCooldown = 0.16f;

    private InteractableObject interactable;
    private Collider elementCollider;
    private InteractVisualizer interactVisualizer;
    private GridCrawlerController crawlerController;

    private Vector3 initialLocalPos;
    private Vector3 initialLocalScale;
    private Vector3 initialLabelLocalPos;
    private bool hasExternalLabel;
    private bool isElementEnabled = true;
    private bool isPressAnimating;
    private float lastTriggerTime = -10f;
    private MaterialPropertyBlock propBlock;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int LegacyColorId = Shader.PropertyToID("_Color");
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    private void Awake()
    {
        interactable = GetComponent<InteractableObject>();
        elementCollider = GetComponent<Collider>();
        interactVisualizer = GetComponent<InteractVisualizer>();
        if (primaryRenderer == null) primaryRenderer = GetComponent<MeshRenderer>();

        if (actionType == SlotActionType.PullLever)
        {
            // Lever rotation is driven by SlotMachineVisuals on the parent pivot
            animatePositionAndScale = false;
        }

        EnsureUniformLabelHierarchyAndCaptureState();
        propBlock = new MaterialPropertyBlock();

        if (interactable != null)
        {
            if (!string.IsNullOrEmpty(activeHoverPrompt))
            {
                interactable.hoverText = activeHoverPrompt;
            }
            interactable.onClick.RemoveListener(TriggerElement);
            interactable.onClick.AddListener(TriggerElement);
        }
    }

    private void Start()
    {
        if (gameController == null)
        {
            gameController = GetComponentInParent<SlotMachineGameController>();
        }
        if (crawlerController == null)
        {
            crawlerController = FindFirstObjectByType<GridCrawlerController>();
        }

        ApplyColorState(false, false);
    }

    public void EnsureUniformLabelHierarchyAndCaptureState()
    {
        initialLocalPos = transform.localPosition;
        initialLocalScale = transform.localScale;

        if (labelText != null && labelText.transform.parent != transform)
        {
            hasExternalLabel = true;
            initialLabelLocalPos = labelText.transform.localPosition;
        }
    }

    private void Update()
    {
        bool targeted = IsCurrentlyTargetedByPointer();

        if (interactVisualizer != null)
        {
            interactVisualizer.SetIntensity(targeted && isElementEnabled ? 1f : 0f);
        }

        if (!isPressAnimating)
        {
            if (animatePositionAndScale)
            {
                Vector3 targetPos = initialLocalPos + (targeted && isElementEnabled ? new Vector3(0f, hoverLiftOffset, 0f) : Vector3.zero);
                Vector3 targetScale = initialLocalScale * (targeted && isElementEnabled ? hoverScaleMultiplier : 1f);

                transform.localPosition = Vector3.Lerp(transform.localPosition, targetPos, Time.unscaledDeltaTime * transitionSpeed);
                transform.localScale = Vector3.Lerp(transform.localScale, targetScale, Time.unscaledDeltaTime * transitionSpeed);
                SyncExternalLabelPosition();
            }

            ApplyColorState(targeted && isElementEnabled, false);
        }
    }

    private void SyncExternalLabelPosition()
    {
        if (hasExternalLabel && labelText != null)
        {
            Vector3 delta = transform.localPosition - initialLocalPos;
            labelText.transform.localPosition = initialLabelLocalPos + delta;
        }
    }

    private bool IsCurrentlyTargetedByPointer()
    {
        if (!isElementEnabled || elementCollider == null || !elementCollider.enabled || interactable == null)
        {
            return false;
        }

        if (crawlerController == null)
        {
            crawlerController = FindFirstObjectByType<GridCrawlerController>();
            if (crawlerController == null) return false;
        }

        bool crosshairActive = crawlerController.interactCrosshairImg != null && crawlerController.interactCrosshairImg.enabled;
        if (!crosshairActive || crawlerController.interactTextUI == null)
        {
            return false;
        }

        return string.Equals(crawlerController.interactTextUI.text, interactable.hoverText, System.StringComparison.Ordinal);
    }

    public void SetElementEnabled(bool enabledState, string updatedHoverPrompt = null, string updatedLabel = null)
    {
        isElementEnabled = enabledState;

        if (elementCollider != null)
        {
            elementCollider.enabled = enabledState;
        }

        if (interactable != null && !string.IsNullOrEmpty(updatedHoverPrompt))
        {
            activeHoverPrompt = updatedHoverPrompt;
            interactable.hoverText = updatedHoverPrompt;
        }

        if (labelText != null && !string.IsNullOrEmpty(updatedLabel))
        {
            labelText.text = updatedLabel;
        }

        if (!enabledState && interactVisualizer != null)
        {
            interactVisualizer.SetIntensity(0f);
        }

        ApplyColorState(false, false);
    }

    public void TriggerElement()
    {
        if (!isElementEnabled) return;

        float now = Time.unscaledTime;
        if (now - lastTriggerTime < clickCooldown)
        {
            return;
        }
        lastTriggerTime = now;

        if (gameObject.activeInHierarchy && animatePositionAndScale)
        {
            StopAllCoroutines();
            StartCoroutine(ClickFeedbackRoutine());
        }

        if (gameController == null)
        {
            gameController = GetComponentInParent<SlotMachineGameController>();
        }

        if (gameController != null)
        {
            gameController.OnInteractiveElementClicked(this);
        }
    }

    private IEnumerator ClickFeedbackRoutine()
    {
        isPressAnimating = true;
        Vector3 pressedPos = initialLocalPos - new Vector3(0f, clickPressDepth, 0f);
        Vector3 pressedScale = initialLocalScale * 0.94f;

        ApplyColorState(true, true);

        float elapsed = 0f;
        const float halfDuration = 0.055f;
        while (elapsed < halfDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / halfDuration);
            transform.localPosition = Vector3.Lerp(initialLocalPos, pressedPos, t);
            transform.localScale = Vector3.Lerp(initialLocalScale, pressedScale, t);
            SyncExternalLabelPosition();
            yield return null;
        }

        elapsed = 0f;
        while (elapsed < halfDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / halfDuration);
            transform.localPosition = Vector3.Lerp(pressedPos, initialLocalPos, t);
            transform.localScale = Vector3.Lerp(pressedScale, initialLocalScale, t);
            SyncExternalLabelPosition();
            yield return null;
        }

        transform.localPosition = initialLocalPos;
        transform.localScale = initialLocalScale;
        SyncExternalLabelPosition();
        isPressAnimating = false;
    }

    private void ApplyColorState(bool isHovered, bool isPressed)
    {
        if (primaryRenderer == null) return;
        if (propBlock == null) propBlock = new MaterialPropertyBlock();

        Color baseCol = isElementEnabled ? activeColor : disabledColor;
        if (isPressed)
        {
            baseCol = Color.Lerp(baseCol, Color.white, 0.45f);
        }
        else if (isHovered)
        {
            baseCol = Color.Lerp(baseCol, Color.white, 0.25f);
        }

        Color emission = isElementEnabled
            ? (isPressed ? baseCol * 0.85f : (isHovered ? baseCol * 0.45f : baseCol * 0.12f))
            : Color.black;

        primaryRenderer.GetPropertyBlock(propBlock);
        propBlock.SetColor(BaseColorId, baseCol);
        propBlock.SetColor(LegacyColorId, baseCol);
        propBlock.SetColor(EmissionColorId, emission);
        primaryRenderer.SetPropertyBlock(propBlock);

        if (labelText != null)
        {
            labelText.alpha = isElementEnabled ? 1f : 0.4f;
        }
    }
}
