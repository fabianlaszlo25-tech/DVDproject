using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TMPro;

public class PlinkoVisuals : MonoBehaviour
{
    public const int PegRows = PlinkoLogicEngine.RowCount;
    public const int SlotCount = PlinkoLogicEngine.SlotCount;
    public const int TotalPegCount = (PegRows * (PegRows + 1)) / 2;
    public const float PegSpacingX = 0.082f;
    public const float PegSpacingY = 0.072f;
    public const float TopRowY = 1.56f;
    public const float BoardFrontZ = 0.018f;
    public const float SlotBinY = 0.962f;
    public const float DropStartY = 1.655f;

    [Header("Board Containers & Ball Template")]
    public Transform pegsContainer;
    public Transform binsContainer;
    public Transform ballTransform;
    public MeshRenderer ballRenderer;

    [Header("3D Text Displays")]
    public TMP_Text marqueeTitleText;
    public TMP_Text statusText;
    public TMP_Text balanceText;
    public TMP_Text betText;
    public TMP_Text riskText;
    public TMP_Text lastPayoutText;
    public TMP_FontAsset optionalFontAsset;

    [Header("Materials")]
    public Material pegBaseMaterial;
    public Material binBaseMaterial;
    public Material ballMaterial;

    private readonly List<MeshRenderer> pegRenderers = new List<MeshRenderer>();
    private readonly List<MeshRenderer> binRenderers = new List<MeshRenderer>();
    private readonly List<Color> binBaseColors = new List<Color>();
    private readonly List<TMP_Text> binMultiplierTexts = new List<TMP_Text>();
    private readonly List<GameObject> activeBalls = new List<GameObject>();

    private readonly float[] pegFlashUntil = new float[TotalPegCount];
    private readonly bool[] pegWasFlashing = new bool[TotalPegCount];
    private readonly float[] binFlashUntil = new float[SlotCount];
    private readonly bool[] binFlashPositive = new bool[SlotCount];
    private readonly bool[] binWasFlashing = new bool[SlotCount];

    private MaterialPropertyBlock propBlock;
    private bool boardBuilt;
    private PlinkoRiskLevel? appliedRisk;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int LegacyColorId = Shader.PropertyToID("_Color");
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    private static readonly Color PegIdleColor = new Color(0.84f, 0.66f, 0.24f, 1f);
    private static readonly Color PegFlashColor = new Color(1.00f, 0.93f, 0.56f, 1f);

    private void Awake()
    {
        propBlock = new MaterialPropertyBlock();
        TMP_FontAsset crispFont = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
        if (crispFont != null)
        {
            optionalFontAsset = crispFont;
        }
        else if (optionalFontAsset == null && statusText != null && statusText.font != null)
        {
            optionalFontAsset = statusText.font;
        }

        BuildBoardElementsIfNeeded();
    }

    private void Update()
    {
        float now = Time.time;

        for (int i = 0; i < pegRenderers.Count && i < TotalPegCount; i++)
        {
            MeshRenderer mr = pegRenderers[i];
            if (mr == null) continue;

            if (now < pegFlashUntil[i])
            {
                if (!pegWasFlashing[i])
                {
                    pegWasFlashing[i] = true;
                    SetRendererColor(mr, PegFlashColor, PegFlashColor * 0.55f);
                }
            }
            else if (pegWasFlashing[i])
            {
                pegWasFlashing[i] = false;
                SetRendererColor(mr, PegIdleColor, Color.black);
            }
        }

        for (int b = 0; b < binRenderers.Count && b < SlotCount; b++)
        {
            MeshRenderer mr = binRenderers[b];
            if (mr == null) continue;

            if (now < binFlashUntil[b])
            {
                binWasFlashing[b] = true;
                float rem = binFlashUntil[b] - now;
                bool pulseOn = Mathf.Sin(rem * 28f) > 0f;
                Color baseCol = b < binBaseColors.Count ? binBaseColors[b] : Color.gray;
                Color flashCol = binFlashPositive[b]
                    ? new Color(1.0f, 0.85f, 0.25f, 1f)
                    : new Color(0.58f, 0.22f, 0.22f, 1f);

                if (pulseOn)
                {
                    SetRendererColor(mr, flashCol, flashCol * 0.45f);
                }
                else
                {
                    SetRendererColor(mr, baseCol, Color.black);
                }
            }
            else if (binWasFlashing[b])
            {
                binWasFlashing[b] = false;
                Color baseCol = b < binBaseColors.Count ? binBaseColors[b] : Color.gray;
                SetRendererColor(mr, baseCol, Color.black);
            }
        }
    }

    private void OnDisable()
    {
        CleanupAllActiveBalls();
    }

    private void OnDestroy()
    {
        CleanupAllActiveBalls();
    }

    private void CleanupAllActiveBalls()
    {
        for (int i = activeBalls.Count - 1; i >= 0; i--)
        {
            if (activeBalls[i] != null)
            {
                DestroySafe(activeBalls[i]);
            }
        }
        activeBalls.Clear();
    }

    public static Vector3 GetPegLocalPosition(int row, int col)
    {
        float x = (col - row * 0.5f) * PegSpacingX;
        float y = TopRowY - row * PegSpacingY;
        return new Vector3(x, y, BoardFrontZ);
    }

    public static Vector3 GetBinLocalPosition(int binIndex)
    {
        float x = (binIndex - (SlotCount - 1) * 0.5f) * PegSpacingX;
        return new Vector3(x, SlotBinY, 0.026f);
    }

    public void BuildBoardElementsIfNeeded()
    {
        if (boardBuilt) return;

        if (pegsContainer == null)
        {
            Transform found = transform.Find("Plinko_Pegs");
            if (found != null) pegsContainer = found;
        }
        if (binsContainer == null)
        {
            Transform found = transform.Find("Plinko_Bins");
            if (found != null) binsContainer = found;
        }

        if (pegsContainer == null)
        {
            GameObject go = new GameObject("Plinko_Pegs");
            go.transform.SetParent(transform, false);
            pegsContainer = go.transform;
        }
        if (binsContainer == null)
        {
            GameObject go = new GameObject("Plinko_Bins");
            go.transform.SetParent(transform, false);
            binsContainer = go.transform;
        }

        EnsurePegsBuilt();
        EnsureBinsBuilt();
        EnsureBallBuilt();

        boardBuilt = true;
    }

    private void EnsurePegsBuilt()
    {
        pegRenderers.Clear();
        bool needCreate = pegsContainer.childCount < TotalPegCount;
        if (needCreate)
        {
            for (int i = pegsContainer.childCount - 1; i >= 0; i--)
            {
                DestroySafe(pegsContainer.GetChild(i).gameObject);
            }

            for (int row = 0; row < PegRows; row++)
            {
                for (int col = 0; col <= row; col++)
                {
                    Vector3 pos = GetPegLocalPosition(row, col);

                    GameObject peg = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    peg.name = $"Peg_{row}_{col}";
                    peg.transform.SetParent(pegsContainer, false);
                    peg.transform.localPosition = new Vector3(pos.x, pos.y, 0.024f);
                    peg.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                    peg.transform.localScale = new Vector3(0.018f, 0.021f, 0.018f);
                    DestroyColliderSafe(peg);

                    MeshRenderer mr = peg.GetComponent<MeshRenderer>();
                    if (mr != null && pegBaseMaterial != null) mr.sharedMaterial = pegBaseMaterial;
                    pegRenderers.Add(mr);

                    GameObject cap = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    cap.name = "Cap";
                    cap.transform.SetParent(peg.transform, false);
                    cap.transform.localPosition = new Vector3(0f, -0.95f, 0f);
                    cap.transform.localRotation = Quaternion.identity;
                    cap.transform.localScale = new Vector3(1.28f, 0.14f, 1.28f);
                    DestroyColliderSafe(cap);
                    MeshRenderer capMr = cap.GetComponent<MeshRenderer>();
                    if (capMr != null && pegBaseMaterial != null) capMr.sharedMaterial = pegBaseMaterial;
                }
            }
        }
        else
        {
            for (int row = 0; row < PegRows; row++)
            {
                for (int col = 0; col <= row; col++)
                {
                    Transform pTr = pegsContainer.Find($"Peg_{row}_{col}");
                    pegRenderers.Add(pTr != null ? pTr.GetComponent<MeshRenderer>() : null);
                }
            }
        }
    }

    private void EnsureBinsBuilt()
    {
        binRenderers.Clear();
        binMultiplierTexts.Clear();
        binBaseColors.Clear();

        if (binsContainer.childCount < SlotCount * 2)
        {
            for (int i = binsContainer.childCount - 1; i >= 0; i--)
            {
                DestroySafe(binsContainer.GetChild(i).gameObject);
            }

            for (int d = 0; d <= SlotCount; d++)
            {
                float dx = (d - SlotCount * 0.5f) * PegSpacingX;
                GameObject fin = GameObject.CreatePrimitive(PrimitiveType.Cube);
                fin.name = $"BinDivider_{d}";
                fin.transform.SetParent(binsContainer, false);
                fin.transform.localPosition = new Vector3(dx, SlotBinY + 0.006f, 0.025f);
                fin.transform.localRotation = Quaternion.identity;
                fin.transform.localScale = new Vector3(0.007f, 0.088f, 0.042f);
                DestroyColliderSafe(fin);
                MeshRenderer fmr = fin.GetComponent<MeshRenderer>();
                if (fmr != null && pegBaseMaterial != null) fmr.sharedMaterial = pegBaseMaterial;
            }

            for (int b = 0; b < SlotCount; b++)
            {
                Vector3 pos = GetBinLocalPosition(b);
                GameObject bin = GameObject.CreatePrimitive(PrimitiveType.Cube);
                bin.name = $"Bin_{b}";
                bin.transform.SetParent(binsContainer, false);
                bin.transform.localPosition = pos;
                bin.transform.localRotation = Quaternion.identity;
                bin.transform.localScale = new Vector3(0.072f, 0.072f, 0.026f);
                DestroyColliderSafe(bin);

                MeshRenderer mr = bin.GetComponent<MeshRenderer>();
                if (mr != null && binBaseMaterial != null) mr.sharedMaterial = binBaseMaterial;
                binRenderers.Add(mr);
                binBaseColors.Add(new Color(0.2f, 0.2f, 0.22f, 1f));

                GameObject lblGo = new GameObject($"BinLabel_{b}");
                lblGo.transform.SetParent(binsContainer, false);
                RectTransform rt = lblGo.AddComponent<RectTransform>();
                rt.localPosition = new Vector3(pos.x, pos.y, 0.009f);
                rt.localRotation = Quaternion.identity;
                rt.localScale = Vector3.one;
                rt.sizeDelta = new Vector2(0.085f, 0.065f);

                TextMeshPro tmp = lblGo.AddComponent<TextMeshPro>();
                if (optionalFontAsset != null) tmp.font = optionalFontAsset;
                tmp.fontStyle = FontStyles.Bold;
                tmp.fontSize = 0.21f;
                tmp.characterSpacing = 0.5f;
                tmp.color = Color.white;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.textWrappingMode = TextWrappingModes.NoWrap;
                tmp.overflowMode = TextOverflowModes.Overflow;
                binMultiplierTexts.Add(tmp);
            }
        }
        else
        {
            for (int b = 0; b < SlotCount; b++)
            {
                Transform bTr = binsContainer.Find($"Bin_{b}");
                Transform lTr = binsContainer.Find($"BinLabel_{b}");
                binRenderers.Add(bTr != null ? bTr.GetComponent<MeshRenderer>() : null);
                binMultiplierTexts.Add(lTr != null ? lTr.GetComponent<TMP_Text>() : null);
                binBaseColors.Add(new Color(0.2f, 0.2f, 0.22f, 1f));
            }
        }
    }

    private void EnsureBallBuilt()
    {
        if (ballTransform == null)
        {
            Transform found = transform.Find("Plinko_Ball");
            if (found != null) ballTransform = found;
        }

        if (ballTransform == null)
        {
            GameObject ballGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ballGo.name = "Plinko_Ball";
            ballGo.transform.SetParent(transform, false);
            ballGo.transform.localPosition = new Vector3(0f, DropStartY, BoardFrontZ);
            ballGo.transform.localScale = new Vector3(0.036f, 0.036f, 0.026f);
            DestroyColliderSafe(ballGo);
            ballTransform = ballGo.transform;
        }

        ballRenderer = ballTransform.GetComponent<MeshRenderer>();
        if (ballRenderer != null)
        {
            if (ballMaterial != null) ballRenderer.sharedMaterial = ballMaterial;
            SetRendererColor(ballRenderer, new Color(0.98f, 0.86f, 0.42f, 1f), new Color(0.45f, 0.34f, 0.08f, 1f));
        }

        // Hidden template; live drops spawn independent ball instances so multiple balls fall concurrently
        ballTransform.gameObject.SetActive(false);
    }

    private GameObject SpawnDynamicBall(PlinkoRiskLevel risk, float zJitter)
    {
        GameObject ballGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        ballGo.name = "Plinko_Ball_Active";
        ballGo.transform.SetParent(transform, false);
        ballGo.transform.localPosition = new Vector3(0f, DropStartY, BoardFrontZ + zJitter);
        ballGo.transform.localScale = new Vector3(0.036f, 0.036f, 0.026f);
        DestroyColliderSafe(ballGo);

        MeshRenderer mr = ballGo.GetComponent<MeshRenderer>();
        if (mr != null)
        {
            if (ballMaterial != null) mr.sharedMaterial = ballMaterial;

            Color tint;
            Color em;
            switch (risk)
            {
                case PlinkoRiskLevel.Low:
                    tint = new Color(0.96f, 0.94f, 0.82f, 1f);
                    em = new Color(0.28f, 0.36f, 0.22f, 1f);
                    break;
                case PlinkoRiskLevel.High:
                    tint = new Color(1.00f, 0.56f, 0.24f, 1f);
                    em = new Color(0.55f, 0.22f, 0.06f, 1f);
                    break;
                default:
                    tint = new Color(0.98f, 0.86f, 0.42f, 1f);
                    em = new Color(0.45f, 0.34f, 0.08f, 1f);
                    break;
            }
            SetRendererColor(mr, tint, em);
        }

        activeBalls.Add(ballGo);
        return ballGo;
    }

    public void RefreshRiskMultipliers(PlinkoRiskLevel risk)
    {
        BuildBoardElementsIfNeeded();
        appliedRisk = risk;
        decimal[] mults = PlinkoLogicEngine.GetMultipliers(risk);

        for (int b = 0; b < SlotCount && b < mults.Length; b++)
        {
            decimal m = mults[b];
            Color binColor = GetBinTierColor(m);
            if (b < binBaseColors.Count)
            {
                binBaseColors[b] = binColor;
            }

            if (b < binRenderers.Count && binRenderers[b] != null && !binWasFlashing[b])
            {
                SetRendererColor(binRenderers[b], binColor, Color.black);
            }

            if (b < binMultiplierTexts.Count && binMultiplierTexts[b] != null)
            {
                binMultiplierTexts[b].text = m >= 10m ? $"{m:0}x" : $"{m:0.#}x";
                binMultiplierTexts[b].color = m >= 3.0m
                    ? new Color(1.0f, 0.94f, 0.56f, 1f)
                    : (m >= 1.0m ? Color.white : new Color(0.84f, 0.86f, 0.90f, 1f));
            }
        }
    }

    public void RefreshDisplays(PlinkoLogicEngine engine, decimal balance, string statusMessage)
    {
        if (engine == null) return;
        if (!appliedRisk.HasValue || appliedRisk.Value != engine.RiskLevel)
        {
            RefreshRiskMultipliers(engine.RiskLevel);
        }

        if (balanceText != null)
        {
            balanceText.text = $"BAL: ${balance:N2}";
        }
        if (betText != null)
        {
            betText.text = $"BET: ${engine.CurrentBet:N0}";
        }
        if (riskText != null)
        {
            riskText.text = $"RISK: {PlinkoLogicEngine.GetRiskLabel(engine.RiskLevel)}";
        }
        if (statusText != null && !string.IsNullOrEmpty(statusMessage))
        {
            statusText.text = statusMessage;
        }
        if (lastPayoutText != null)
        {
            if (engine.HasLastResult)
            {
                PlinkoDropResult last = engine.LastResult;
                lastPayoutText.text = $"LAST: {last.Multiplier:0.#}x (${last.TotalPayout:N2})";
            }
            else
            {
                lastPayoutText.text = "LAST: --";
            }
        }
    }

    public IEnumerator AnimateBallDropRoutine(PlinkoDropResult result, Action<int> onPegHit, Action onCompleted)
    {
        BuildBoardElementsIfNeeded();
        if (!appliedRisk.HasValue || appliedRisk.Value != result.RiskLevel)
        {
            RefreshRiskMultipliers(result.RiskLevel);
        }

        float zJitter = UnityEngine.Random.Range(-0.0045f, 0.0045f);
        float speedScale = UnityEngine.Random.Range(0.93f, 1.07f);
        GameObject liveBall = SpawnDynamicBall(result.RiskLevel, zJitter);
        Transform activeTr = liveBall != null ? liveBall.transform : null;

        if (activeTr == null)
        {
            onCompleted?.Invoke();
            yield break;
        }

        Vector3 startPos = new Vector3(0f, DropStartY, BoardFrontZ + zJitter);
        Vector3 row0Peg = GetPegLocalPosition(0, 0) + new Vector3(0f, 0.026f, zJitter);
        activeTr.localPosition = startPos;

        yield return LerpArcRoutine(activeTr, startPos, row0Peg, 0.008f, 0.13f * speedScale);

        int col = 0;
        for (int row = 0; row < PegRows; row++)
        {
            onPegHit?.Invoke(row);
            FlashPeg(row, col);

            bool goRight = result.WentRightSteps != null && row < result.WentRightSteps.Length && result.WentRightSteps[row];
            Vector3 fromPos = GetPegLocalPosition(row, col) + new Vector3(0f, 0.025f, zJitter);

            if (goRight) col++;

            Vector3 toPos = row < PegRows - 1
                ? GetPegLocalPosition(row + 1, col) + new Vector3(0f, 0.025f, zJitter)
                : GetBinLocalPosition(result.LandingSlotIndex) + new Vector3(0f, 0.036f, BoardFrontZ - 0.026f + zJitter);

            float stepDuration = (row < PegRows - 1 ? 0.155f : 0.18f) * speedScale;
            float arcHeight = row < PegRows - 1 ? 0.024f : 0.028f;
            yield return LerpArcRoutine(activeTr, fromPos, toPos, arcHeight, stepDuration);
        }

        Vector3 settledPos = GetBinLocalPosition(result.LandingSlotIndex) + new Vector3(0f, -0.002f, BoardFrontZ - 0.026f + zJitter);
        yield return LerpArcRoutine(activeTr, activeTr.localPosition, settledPos, 0.005f, 0.09f);

        TriggerBinFlash(result.LandingSlotIndex, result.NetProfit >= 0m);
        onCompleted?.Invoke();

        yield return new WaitForSeconds(0.42f);

        activeBalls.Remove(liveBall);
        DestroySafe(liveBall);
    }

    private static IEnumerator LerpArcRoutine(Transform targetBall, Vector3 from, Vector3 to, float arcHeight, float duration)
    {
        float elapsed = 0f;
        while (elapsed < duration)
        {
            if (targetBall == null) yield break;
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float easeX = Mathf.SmoothStep(0f, 1f, t);
            Vector3 pos = new Vector3(
                Mathf.Lerp(from.x, to.x, easeX),
                Mathf.Lerp(from.y, to.y, t * t * 0.65f + t * 0.35f) + arcHeight * 4f * t * (1f - t),
                Mathf.Lerp(from.z, to.z, t));
            targetBall.localPosition = pos;
            yield return null;
        }
        if (targetBall != null)
        {
            targetBall.localPosition = to;
        }
    }

    private void FlashPeg(int row, int col)
    {
        int idx = (row * (row + 1)) / 2 + col;
        if (idx >= 0 && idx < pegRenderers.Count && idx < TotalPegCount && pegRenderers[idx] != null)
        {
            pegFlashUntil[idx] = Time.time + 0.16f;
            if (!pegWasFlashing[idx])
            {
                pegWasFlashing[idx] = true;
                SetRendererColor(pegRenderers[idx], PegFlashColor, PegFlashColor * 0.55f);
            }
        }
    }

    private void TriggerBinFlash(int binIndex, bool isPositive)
    {
        if (binIndex < 0 || binIndex >= SlotCount || binIndex >= binRenderers.Count) return;
        binFlashUntil[binIndex] = Time.time + 0.65f;
        binFlashPositive[binIndex] = isPositive;
    }

    private static Color GetBinTierColor(decimal multiplier)
    {
        if (multiplier >= 10m) return new Color(0.68f, 0.10f, 0.12f, 1f);
        if (multiplier >= 3m) return new Color(0.76f, 0.44f, 0.08f, 1f);
        if (multiplier >= 1.1m) return new Color(0.08f, 0.42f, 0.18f, 1f);
        return new Color(0.18f, 0.20f, 0.24f, 1f);
    }

    private void SetRendererColor(MeshRenderer mr, Color baseCol, Color emissionCol)
    {
        if (mr == null) return;
        if (propBlock == null) propBlock = new MaterialPropertyBlock();
        mr.GetPropertyBlock(propBlock);
        propBlock.SetColor(BaseColorId, baseCol);
        propBlock.SetColor(LegacyColorId, baseCol);
        propBlock.SetColor(EmissionColorId, emissionCol);
        mr.SetPropertyBlock(propBlock);
    }

    private static void DestroySafe(UnityEngine.Object obj)
    {
        if (obj == null) return;
        if (Application.isPlaying) Destroy(obj);
        else DestroyImmediate(obj);
    }

    private static void DestroyColliderSafe(GameObject go)
    {
        if (go == null) return;
        Collider col = go.GetComponent<Collider>();
        if (col != null) DestroySafe(col);
    }
}
