using UnityEngine;
using TMPro;

[RequireComponent(typeof(TextMeshProUGUI))]
public class MoneyPopup : MonoBehaviour
{
    private TextMeshProUGUI textMesh;
    private RectTransform rectTransform;

    [Header("Movement Settings")]
    public float totalDuration = 1.0f;
    public Vector2 floatOffset = new Vector2(0f, 100f);

    [Header("Scale Values")]
    [Tooltip("How big it gets at the peak of the initial pop")]
    public float peakScale = 1.2f;
    [Tooltip("The normal size it settles to after the pop")]
    public float normalScale = 1.0f;

    [Header("Timing Phases (Fractions of Total Duration)")]
    [Tooltip("Fraction of time spent scaling up from 0 to Peak (e.g. 0.15 = 15%)")]
    public float popInFraction = 0.15f;
    [Tooltip("Fraction of time spent dropping from Peak to Normal Scale")]
    public float settleFraction = 0.15f;
    [Tooltip("Fraction of time spent shrinking to 0 and fading out at the very end")]
    public float fadeOutFraction = 0.30f;

    private bool isAnimating = false;
    private float timer = 0f;
    private Vector2 startPos;
    private Vector2 endPos;
    private Color baseColor = Color.white;

    private void EnsureReferences()
    {
        if (textMesh == null) textMesh = GetComponent<TextMeshProUGUI>();
        if (textMesh == null) textMesh = GetComponentInChildren<TextMeshProUGUI>(true);
        if (rectTransform == null) rectTransform = GetComponent<RectTransform>();
    }

    private void Awake()
    {
        EnsureReferences();
        // Lock starting positions to the parent canvas anchor point
        if (rectTransform != null)
        {
            rectTransform.anchoredPosition = Vector2.zero;
            rectTransform.localScale = Vector3.zero;
        }
    }

    public void AnimatePopup(double amount)
    {
        EnsureReferences();
        if (!gameObject.activeInHierarchy || textMesh == null || rectTransform == null)
        {
            Destroy(gameObject);
            return;
        }

        textMesh.text = amount >= 0.0 ? "+" + CurrencyFormatter.Format(amount) : "-" + CurrencyFormatter.Format(-amount);

        rectTransform.anchoredPosition = Vector2.zero;
        rectTransform.localScale = Vector3.zero;

        startPos = rectTransform.anchoredPosition;
        endPos = startPos + floatOffset;
        baseColor = textMesh.color;
        baseColor.a = 1f;
        timer = 0f;
        isAnimating = true;

        Color c = baseColor;
        c.a = 0f;
        textMesh.color = c;
    }

    private void OnDisable()
    {
        if (isAnimating)
        {
            isAnimating = false;
            Destroy(gameObject);
        }
    }

    private void Update()
    {
        if (!isAnimating) return;

        if (textMesh == null || rectTransform == null)
        {
            isAnimating = false;
            Destroy(gameObject);
            return;
        }

        timer += Time.deltaTime;
        float safeDur = Mathf.Max(0.05f, totalDuration);

        if (timer >= safeDur)
        {
            isAnimating = false;
            Destroy(gameObject);
            return;
        }

        float normalizedTime = Mathf.Clamp01(timer / safeDur);
        rectTransform.anchoredPosition = Vector2.Lerp(startPos, endPos, normalizedTime);

        float popInTime = Mathf.Max(0.001f, safeDur * Mathf.Clamp01(popInFraction));
        float settleTime = Mathf.Max(0.001f, safeDur * Mathf.Clamp01(settleFraction));
        float fadeTime = Mathf.Max(0.001f, safeDur * Mathf.Clamp01(fadeOutFraction));
        float hangTime = Mathf.Max(0f, safeDur - (popInTime + settleTime + fadeTime));

        float currentScale;
        float currentAlpha;

        if (timer < popInTime)
        {
            float t = Mathf.Clamp01(timer / popInTime);
            currentScale = Mathf.Lerp(0f, peakScale, t);
            currentAlpha = Mathf.Lerp(0f, 1f, t);
        }
        else if (timer < popInTime + settleTime)
        {
            float t = Mathf.Clamp01((timer - popInTime) / settleTime);
            currentScale = Mathf.Lerp(peakScale, normalScale, t);
            currentAlpha = 1f;
        }
        else if (timer < popInTime + settleTime + hangTime)
        {
            currentScale = normalScale;
            currentAlpha = 1f;
        }
        else
        {
            float t = Mathf.Clamp01((timer - (popInTime + settleTime + hangTime)) / fadeTime);
            currentScale = Mathf.Lerp(normalScale, 0f, t);
            currentAlpha = Mathf.Lerp(1f, 0f, t);
        }

        rectTransform.localScale = Vector3.one * currentScale;
        Color c = baseColor;
        c.a = currentAlpha;
        textMesh.color = c;
    }
}