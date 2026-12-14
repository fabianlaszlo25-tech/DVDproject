using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TMPro;
#if UNITY_EDITOR
using UnityEditor;
#endif

public class SlotMachineVisuals : MonoBehaviour
{
    [Header("Mechanical Pivots")]
    public Transform leverPivot;
    public Transform[] reelPivots = new Transform[3];
    public Transform coinTrayAnchor;

    [Header("Marquee & Beacon Lights")]
    public MeshRenderer jackpotBeaconRenderer;
    public List<MeshRenderer> marqueeBulbRenderers = new List<MeshRenderer>();
    public List<MeshRenderer> streakLampRenderers = new List<MeshRenderer>();

    [Header("3D Text Displays")]
    public TMP_Text marqueeTitleText;
    public TMP_Text paytableText;
    public TMP_Text statusText;
    public TMP_Text balanceText;
    public TMP_Text betText;
    public TMP_Text winText;
    public TMP_FontAsset optionalFontAsset;

    [Header("Materials & Colors")]
    public Material baseCubeMaterial;
    public Material goldCoinMaterial;
    public Material pictCherryRedMat;
    public Material pictLeafGreenMat;
    public Material pictBellGoldMat;
    public Material pictStarCyanMat;
    public Material pictSevenRedMat;
    public Material pictBronzeDarkMat;
    public Material pictObsidianMat;
    public Material reelDividerMat;
    public float reelSymbolRadius = 0.120f;

    private readonly float[] currentReelAngles = new float[3];
    private readonly List<GameObject> spawnedCoins = new List<GameObject>();
    private Material runtimeMat;
    private MaterialPropertyBlock propBlock;
    private static readonly Dictionary<string, Material> cachedRuntimePictMats = new Dictionary<string, Material>();
    private bool reelsBuilt;
    private float celebrationEndTime;
    private bool celebrationIsJackpot;
    private float leverTiltAngle;
    private int currentWinStreak;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int LegacyColorId = Shader.PropertyToID("_Color");
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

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
        EnsureRuntimeMaterial();
        BuildReelDrumSymbolsIfNeeded();
    }

    private void Update()
    {
        UpdateMarqueeLights();
    }

    private void EnsureRuntimeMaterial()
    {
        if (runtimeMat != null) return;
        if (baseCubeMaterial != null)
        {
            runtimeMat = new Material(baseCubeMaterial);
            return;
        }
        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        if (sh == null) sh = Shader.Find("Universal Render Pipeline/Simple Lit");
        if (sh == null) sh = Shader.Find("Standard");
        if (sh != null) runtimeMat = new Material(sh);
    }

    private static void DestroySafe(Object obj)
    {
        if (obj == null) return;
        if (Application.isPlaying) Destroy(obj);
        else DestroyImmediate(obj);
    }

    public void EnsurePictogramMaterialsLoaded()
    {
#if UNITY_EDITOR
        if (pictCherryRedMat == null) pictCherryRedMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Barni/Materials/Pict_CherryRed.mat");
        if (pictLeafGreenMat == null) pictLeafGreenMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Barni/Materials/Pict_LeafGreen.mat");
        if (pictBellGoldMat == null) pictBellGoldMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Barni/Materials/Pict_BellGold.mat");
        if (pictStarCyanMat == null) pictStarCyanMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Barni/Materials/Pict_StarCyan.mat");
        if (pictSevenRedMat == null) pictSevenRedMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Barni/Materials/Pict_SevenRed.mat");
        if (pictBronzeDarkMat == null) pictBronzeDarkMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Barni/Materials/Pict_BronzeDark.mat");
        if (pictObsidianMat == null) pictObsidianMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Barni/Materials/Casino_PlaqueDark.mat");
#endif
    }

    public void BuildReelDrumSymbolsIfNeeded()
    {
        if (reelsBuilt || reelPivots == null) return;
        reelsBuilt = true;
        EnsureRuntimeMaterial();
        EnsurePictogramMaterialsLoaded();

        if (optionalFontAsset == null || (optionalFontAsset.name != null && optionalFontAsset.name.Contains("IMPACT")))
        {
            TMP_FontAsset crispFont = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
            if (crispFont != null) optionalFontAsset = crispFont;
        }

        Material dividerMat = ResolveNamedColorMaterial(pictBronzeDarkMat, "DividerWarmGray", new Color(0.68f, 0.62f, 0.50f, 1f), Color.black, 0f, 0.25f, runtimeMat);

        int stopCount = SlotMachineLogicEngine.ReelStrip.Length; // 10 stops (36 deg each)
        float stepDeg = 360f / stopCount;

        for (int r = 0; r < reelPivots.Length; r++)
        {
            Transform pivot = reelPivots[r];
            if (pivot == null) continue;

            // Remove old v1 / v2 / v3 facets if present so reels upgrade cleanly to persistent V4 non-overlapping pictograms
            for (int c = pivot.childCount - 1; c >= 0; c--)
            {
                Transform ch = pivot.GetChild(c);
                if (ch.name.StartsWith("ReelSymbolFacet_") && !ch.name.StartsWith("ReelSymbolFacet_V4_"))
                {
                    DestroySafe(ch.gameObject);
                }
            }

            bool hasExistingFacets = pivot.Find("ReelSymbolFacet_V4_0") != null;
            if (!hasExistingFacets)
            {
                for (int i = 0; i < stopCount; i++)
                {
                    SlotSymbol sym = SlotMachineLogicEngine.ReelStrip[i];
                    float thetaDeg = i * stepDeg;
                    float thetaRad = thetaDeg * Mathf.Deg2Rad;

                    GameObject facet = new GameObject($"ReelSymbolFacet_V4_{i}");
                    facet.transform.SetParent(pivot, false);
                    facet.transform.localPosition = new Vector3(0f, Mathf.Sin(thetaRad) * reelSymbolRadius, -Mathf.Cos(thetaRad) * reelSymbolRadius);
                    facet.transform.localRotation = Quaternion.Euler(thetaDeg, 0f, 0f);
                    facet.transform.localScale = Vector3.one;

                    // Subtle divider line between reel stops (real material, no MaterialPropertyBlock)
                    GameObject divider = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    divider.name = "DividerLine";
                    DestroySafe(divider.GetComponent<Collider>());
                    divider.transform.SetParent(facet.transform, false);
                    divider.transform.localPosition = new Vector3(0f, 0.034f, -0.002f);
                    divider.transform.localScale = new Vector3(0.145f, 0.0025f, 0.003f);
                    MeshRenderer divMr = divider.GetComponent<MeshRenderer>();
                    if (divMr != null && dividerMat != null) divMr.sharedMaterial = dividerMat;

                    // 3D Pictogram centered on the ivory reel stop with persistent materials
                    CreateSymbolPictogram3D(facet.transform, sym, 1.35f, optionalFontAsset, runtimeMat, this);
                }
            }

            // Initialize starting stop to index 0 (Lucky 7) facing player (-Z)
            currentReelAngles[r] = 0f;
            pivot.localRotation = Quaternion.identity;
        }
    }

    private static Material ResolveNamedColorMaterial(
        Material persistentAsset, string cacheKey, Color baseCol, Color emCol, float metallic, float smoothness, Material fallbackTemplate)
    {
        if (persistentAsset != null) return persistentAsset;

        if (cachedRuntimePictMats.TryGetValue(cacheKey, out Material cached) && cached != null)
        {
            return cached;
        }

        Material mat = null;
        if (fallbackTemplate != null)
        {
            mat = new Material(fallbackTemplate);
        }
        else
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Lit");
            if (sh == null) sh = Shader.Find("Universal Render Pipeline/Simple Lit");
            if (sh == null) sh = Shader.Find("Standard");
            if (sh != null) mat = new Material(sh);
        }

        if (mat != null)
        {
            mat.name = $"RuntimePict_{cacheKey}";
            mat.color = baseCol;
            if (mat.HasProperty(BaseColorId)) mat.SetColor(BaseColorId, baseCol);
            if (mat.HasProperty(LegacyColorId)) mat.SetColor(LegacyColorId, baseCol);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (emCol.maxColorComponent > 0.001f)
            {
                mat.EnableKeyword("_EMISSION");
                if (mat.HasProperty(EmissionColorId)) mat.SetColor(EmissionColorId, emCol);
            }
            cachedRuntimePictMats[cacheKey] = mat;
        }

        return mat;
    }

    /// <summary>
    /// Builds a clean 3D miniature pictogram (Cherry, Bell, Star, BAR, or Seven) facing -Z
    /// using real persistent shared materials so colors remain vivid in Edit Mode, Scene Save, and Play Mode.
    /// </summary>
    public static GameObject CreateSymbolPictogram3D(
        Transform parent, SlotSymbol sym, float uniformScale, TMP_FontAsset font, Material sharedMat, SlotMachineVisuals visualsRef = null)
    {
        if (visualsRef != null)
        {
            visualsRef.EnsurePictogramMaterialsLoaded();
        }

        GameObject root = new GameObject($"Pictogram_{sym}");
        root.transform.SetParent(parent, false);
        root.transform.localPosition = Vector3.zero;
        root.transform.localRotation = Quaternion.identity;
        root.transform.localScale = Vector3.one * uniformScale;

        void AddPart(PrimitiveType shape, string partName, Vector3 pos, Vector3 euler, Vector3 scale, Material partMat)
        {
            GameObject go = GameObject.CreatePrimitive(shape);
            go.name = partName;
            Collider col = go.GetComponent<Collider>();
            if (col != null) DestroySafe(col);
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = scale;

            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (mr != null && partMat != null)
            {
                mr.sharedMaterial = partMat;
            }
        }

        switch (sym)
        {
            case SlotSymbol.Cherry:
            {
                Material matBerry = ResolveNamedColorMaterial(visualsRef != null ? visualsRef.pictCherryRedMat : null, "CherryRed", new Color(0.90f, 0.05f, 0.14f, 1f), new Color(0.24f, 0.01f, 0.03f, 1f), 0.10f, 0.88f, sharedMat);
                Material matLeaf = ResolveNamedColorMaterial(visualsRef != null ? visualsRef.pictLeafGreenMat : null, "LeafGreen", new Color(0.14f, 0.66f, 0.20f, 1f), new Color(0.03f, 0.16f, 0.04f, 1f), 0f, 0.55f, sharedMat);
                AddPart(PrimitiveType.Sphere, "CherryL", new Vector3(-0.014f, -0.012f, -0.004f), Vector3.zero, new Vector3(0.024f, 0.024f, 0.020f), matBerry);
                AddPart(PrimitiveType.Sphere, "CherryR", new Vector3(0.014f, -0.014f, -0.004f), Vector3.zero, new Vector3(0.024f, 0.024f, 0.020f), matBerry);
                AddPart(PrimitiveType.Cylinder, "StemL", new Vector3(-0.0065f, 0.008f, -0.002f), new Vector3(0f, 0f, -24f), new Vector3(0.0042f, 0.016f, 0.0042f), matLeaf);
                AddPart(PrimitiveType.Cylinder, "StemR", new Vector3(0.0065f, 0.007f, -0.002f), new Vector3(0f, 0f, 24f), new Vector3(0.0042f, 0.016f, 0.0042f), matLeaf);
                AddPart(PrimitiveType.Cube, "Leaf", new Vector3(0.010f, 0.022f, -0.003f), new Vector3(0f, 0f, -28f), new Vector3(0.018f, 0.008f, 0.005f), matLeaf);
                break;
            }
            case SlotSymbol.Bell:
            {
                Material matGold = ResolveNamedColorMaterial(visualsRef != null ? visualsRef.pictBellGoldMat : null, "BellGold", new Color(0.98f, 0.78f, 0.14f, 1f), new Color(0.26f, 0.19f, 0.02f, 1f), 0.72f, 0.85f, sharedMat);
                Material matBronze = ResolveNamedColorMaterial(visualsRef != null ? visualsRef.pictBronzeDarkMat : null, "BronzeDark", new Color(0.24f, 0.14f, 0.05f, 1f), Color.black, 0.55f, 0.55f, sharedMat);
                AddPart(PrimitiveType.Cylinder, "BellSkirt", new Vector3(0f, -0.011f, -0.003f), Vector3.zero, new Vector3(0.044f, 0.0085f, 0.014f), matGold);
                AddPart(PrimitiveType.Cylinder, "BellBody", new Vector3(0f, 0.001f, -0.003f), Vector3.zero, new Vector3(0.032f, 0.011f, 0.014f), matGold);
                AddPart(PrimitiveType.Sphere, "BellDome", new Vector3(0f, 0.012f, -0.003f), Vector3.zero, new Vector3(0.026f, 0.020f, 0.014f), matGold);
                AddPart(PrimitiveType.Sphere, "BellLoop", new Vector3(0f, 0.023f, -0.003f), Vector3.zero, new Vector3(0.009f, 0.009f, 0.009f), matGold);
                AddPart(PrimitiveType.Sphere, "BellClapper", new Vector3(0f, -0.020f, -0.004f), Vector3.zero, new Vector3(0.011f, 0.011f, 0.011f), matBronze);
                break;
            }
            case SlotSymbol.Star:
            {
                Material matGold = ResolveNamedColorMaterial(visualsRef != null ? visualsRef.pictBellGoldMat : null, "BellGold", new Color(0.98f, 0.78f, 0.14f, 1f), new Color(0.26f, 0.19f, 0.02f, 1f), 0.72f, 0.85f, sharedMat);
                Material matCyan = ResolveNamedColorMaterial(visualsRef != null ? visualsRef.pictStarCyanMat : null, "StarCyan", new Color(0.25f, 0.90f, 1.0f, 1f), new Color(0.20f, 0.68f, 0.88f, 1f), 0.15f, 0.92f, sharedMat);
                AddPart(PrimitiveType.Cube, "StarSqA", new Vector3(0f, 0f, -0.003f), Vector3.zero, new Vector3(0.035f, 0.035f, 0.005f), matGold);
                AddPart(PrimitiveType.Cube, "StarSqB", new Vector3(0f, 0f, -0.006f), new Vector3(0f, 0f, 45f), new Vector3(0.035f, 0.035f, 0.005f), matGold);
                AddPart(PrimitiveType.Sphere, "StarGem", new Vector3(0f, 0f, -0.010f), Vector3.zero, new Vector3(0.015f, 0.015f, 0.008f), matCyan);
                break;
            }
            case SlotSymbol.Bar:
            {
                Material matGold = ResolveNamedColorMaterial(visualsRef != null ? visualsRef.pictBellGoldMat : null, "BellGold", new Color(0.98f, 0.78f, 0.14f, 1f), new Color(0.26f, 0.19f, 0.02f, 1f), 0.72f, 0.85f, sharedMat);
                Material matDark = ResolveNamedColorMaterial(visualsRef != null ? visualsRef.pictObsidianMat : null, "ObsidianDark", new Color(0.05f, 0.06f, 0.08f, 1f), Color.black, 0.15f, 0.32f, sharedMat);
                AddPart(PrimitiveType.Cube, "BarFrame", new Vector3(0f, 0f, -0.002f), Vector3.zero, new Vector3(0.066f, 0.032f, 0.004f), matGold);
                AddPart(PrimitiveType.Cube, "BarPlate", new Vector3(0f, 0f, -0.0065f), Vector3.zero, new Vector3(0.058f, 0.024f, 0.004f), matDark);

                GameObject txtGo = new GameObject("BarLabel");
                txtGo.transform.SetParent(root.transform, false);
                RectTransform rt = txtGo.AddComponent<RectTransform>();
                rt.localPosition = new Vector3(0f, 0f, -0.0125f);
                rt.localRotation = Quaternion.identity;
                rt.localScale = Vector3.one;
                rt.sizeDelta = new Vector2(0.08f, 0.03f);

                TextMeshPro tmp = txtGo.AddComponent<TextMeshPro>();
                if (font != null) tmp.font = font;
                tmp.text = "BAR";
                tmp.fontSize = 0.20f;
                tmp.fontStyle = FontStyles.Bold;
                tmp.color = new Color(1.0f, 0.90f, 0.42f, 1f);
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.textWrappingMode = TextWrappingModes.NoWrap;
                tmp.overflowMode = TextOverflowModes.Overflow;
                break;
            }
            case SlotSymbol.Seven:
            default:
            {
                Material matRed = ResolveNamedColorMaterial(visualsRef != null ? visualsRef.pictSevenRedMat : null, "SevenRed", new Color(0.96f, 0.07f, 0.10f, 1f), new Color(0.34f, 0.02f, 0.02f, 1f), 0.18f, 0.86f, sharedMat);
                Material matGold = ResolveNamedColorMaterial(visualsRef != null ? visualsRef.pictBellGoldMat : null, "BellGold", new Color(0.98f, 0.78f, 0.14f, 1f), new Color(0.26f, 0.19f, 0.02f, 1f), 0.72f, 0.85f, sharedMat);
                AddPart(PrimitiveType.Cube, "SevenBackTop", new Vector3(0f, 0.017f, -0.0035f), Vector3.zero, new Vector3(0.044f, 0.013f, 0.004f), matGold);
                AddPart(PrimitiveType.Cube, "SevenBackLeg", new Vector3(0.002f, -0.002f, -0.0025f), new Vector3(0f, 0f, -24f), new Vector3(0.015f, 0.046f, 0.004f), matGold);
                AddPart(PrimitiveType.Cube, "SevenTop", new Vector3(0f, 0.017f, -0.0085f), Vector3.zero, new Vector3(0.039f, 0.0095f, 0.004f), matRed);
                AddPart(PrimitiveType.Cube, "SevenSerif", new Vector3(-0.016f, 0.013f, -0.0095f), Vector3.zero, new Vector3(0.0075f, 0.011f, 0.004f), matGold);
                AddPart(PrimitiveType.Cube, "SevenLeg", new Vector3(0.002f, -0.002f, -0.0070f), new Vector3(0f, 0f, -24f), new Vector3(0.0105f, 0.042f, 0.004f), matRed);
                break;
            }
        }

        return root;
    }

    public static Color GetColorForSymbol(SlotSymbol sym)
    {
        switch (sym)
        {
            case SlotSymbol.Seven: return new Color(0.88f, 0.10f, 0.12f, 1f);
            case SlotSymbol.Bar: return new Color(0.12f, 0.14f, 0.18f, 1f);
            case SlotSymbol.Bell: return new Color(0.86f, 0.62f, 0.06f, 1f);
            case SlotSymbol.Star: return new Color(0.14f, 0.42f, 0.85f, 1f);
            case SlotSymbol.Cherry: return new Color(0.76f, 0.10f, 0.26f, 1f);
            default: return Color.black;
        }
    }

    public void ClearCoinTray()
    {
        for (int i = 0; i < spawnedCoins.Count; i++)
        {
            if (spawnedCoins[i] != null)
            {
                DestroySafe(spawnedCoins[i]);
            }
        }
        spawnedCoins.Clear();
    }

    public void SetWinStreak(int streak)
    {
        currentWinStreak = Mathf.Max(0, streak);
    }

    public IEnumerator PlayLeverPullRoutine()
    {
        CasinoSoundEffects.PlayLeverPull();
        if (leverPivot == null) yield break;

        float downDuration = 0.14f;
        float holdDuration = 0.08f;
        float returnDuration = 0.26f;

        float t = 0f;
        while (t < downDuration)
        {
            t += Time.deltaTime;
            float p = Mathf.Clamp01(t / downDuration);
            float eased = p * (2f - p);
            leverTiltAngle = Mathf.Lerp(0f, -64f, eased);
            leverPivot.localRotation = Quaternion.Euler(leverTiltAngle, 0f, 0f);
            yield return null;
        }

        yield return new WaitForSeconds(holdDuration);

        t = 0f;
        while (t < returnDuration)
        {
            t += Time.deltaTime;
            float p = Mathf.Clamp01(t / returnDuration);
            // Smooth spring-back with slight overshoot
            float eased = 1f - Mathf.Pow(1f - p, 3f);
            float wobble = Mathf.Sin(p * Mathf.PI) * 5f;
            leverTiltAngle = Mathf.Lerp(-64f, 0f, eased) + wobble * (1f - p);
            leverPivot.localRotation = Quaternion.Euler(leverTiltAngle, 0f, 0f);
            yield return null;
        }

        leverTiltAngle = 0f;
        leverPivot.localRotation = Quaternion.identity;
    }

    public IEnumerator SpinReelsAnimatedRoutine(SlotSymbol r0, SlotSymbol r1, SlotSymbol r2)
    {
        BuildReelDrumSymbolsIfNeeded();
        ClearCoinTray();
        celebrationEndTime = 0f;

        SlotSymbol[] targets = { r0, r1, r2 };
        float[] durations = { 1.15f, 1.70f, 2.28f };
        int[] extraTurns = { 4, 6, 8 };

        float[] startAngles = new float[3];
        float[] targetAngles = new float[3];

        float stepDeg = 360f / SlotMachineLogicEngine.ReelStrip.Length;
        for (int r = 0; r < 3; r++)
        {
            startAngles[r] = currentReelAngles[r];
            int stopIndex = FindRandomStopIndexForSymbol(targets[r]);
            // Facet at theta = stopIndex * 36 aligns with -Z front window when reelPivot X angle = -stopIndex * 36
            float desiredMod = -stopIndex * stepDeg;
            float currentMod = Mathf.Repeat(startAngles[r], 360f);
            float deltaWithinTurn = Mathf.DeltaAngle(currentMod, desiredMod);
            if (deltaWithinTurn > 0f) deltaWithinTurn -= 360f; // Always spin downward
            targetAngles[r] = startAngles[r] + deltaWithinTurn - extraTurns[r] * 360f;
        }

        float maxDuration = durations[2];
        float elapsed = 0f;
        float lastTickSound = -1f;
        bool[] reelStopped = new bool[3];

        while (elapsed < maxDuration)
        {
            elapsed += Time.deltaTime;
            if (elapsed - lastTickSound >= 0.075f)
            {
                lastTickSound = elapsed;
                CasinoSoundEffects.PlayReelTick();
            }

            for (int r = 0; r < 3; r++)
            {
                if (reelPivots[r] == null) continue;
                float p = Mathf.Clamp01(elapsed / durations[r]);
                // Cubic ease-out with subtle mechanical detent bounce at end
                float ease = 1f - Mathf.Pow(1f - p, 3f);
                float settleBounce = p > 0.85f ? Mathf.Sin((p - 0.85f) / 0.15f * Mathf.PI) * -3.5f * (1f - p) : 0f;
                float angle = Mathf.Lerp(startAngles[r], targetAngles[r], ease) + settleBounce;
                currentReelAngles[r] = angle;
                reelPivots[r].localRotation = Quaternion.Euler(angle, 0f, 0f);

                if (!reelStopped[r] && elapsed >= durations[r])
                {
                    reelStopped[r] = true;
                    CasinoSoundEffects.PlayReelStop(r);
                }
            }
            yield return null;
        }

        for (int r = 0; r < 3; r++)
        {
            if (!reelStopped[r])
            {
                reelStopped[r] = true;
                CasinoSoundEffects.PlayReelStop(r);
            }
            currentReelAngles[r] = Mathf.Repeat(targetAngles[r], 360f);
            if (reelPivots[r] != null)
            {
                reelPivots[r].localRotation = Quaternion.Euler(currentReelAngles[r], 0f, 0f);
            }
        }
    }

    private int FindRandomStopIndexForSymbol(SlotSymbol sym)
    {
        List<int> matches = new List<int>();
        for (int i = 0; i < SlotMachineLogicEngine.ReelStrip.Length; i++)
        {
            if (SlotMachineLogicEngine.ReelStrip[i] == sym) matches.Add(i);
        }
        return matches.Count > 0 ? matches[Random.Range(0, matches.Count)] : 0;
    }

    public void PlayWinCelebration(SlotSpinResult result)
    {
        if (result.Multiplier <= 0) return;

        celebrationIsJackpot = result.IsJackpot;
        celebrationEndTime = Time.time + (result.IsJackpot ? 4.5f : 2.2f);

        if (result.IsJackpot)
        {
            CasinoSoundEffects.PlayJackpotFanfare();
        }
        else if (result.IsWin)
        {
            CasinoSoundEffects.PlayWinChime();
            CasinoSoundEffects.PlayCoinJingle();
        }
        else if (result.IsPush)
        {
            CasinoSoundEffects.PlayButtonClick();
        }

        int coinCount = result.IsJackpot ? 16 : (result.Multiplier >= 4 ? 10 : (result.Multiplier >= 2 ? 6 : 3));
        SpawnTrayCoins(coinCount);
    }

    private void SpawnTrayCoins(int count)
    {
        ClearCoinTray();
        if (coinTrayAnchor == null) return;
        EnsureRuntimeMaterial();

        for (int i = 0; i < count; i++)
        {
            GameObject coin = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            coin.name = $"TrayCoin_{i}";
            DestroySafe(coin.GetComponent<Collider>());
            coin.transform.SetParent(coinTrayAnchor, false);

            int stackCol = i % 5;
            int stackHeight = i / 5;
            float xOff = (stackCol - 2) * 0.055f + Random.Range(-0.008f, 0.008f);
            float yOff = 0.006f + stackHeight * 0.010f;
            float zOff = Random.Range(-0.025f, 0.025f);

            coin.transform.localPosition = new Vector3(xOff, yOff, zOff);
            coin.transform.localRotation = Quaternion.Euler(Random.Range(-4f, 4f), Random.Range(0f, 360f), Random.Range(-4f, 4f));
            coin.transform.localScale = new Vector3(0.034f, 0.0045f, 0.034f);

            MeshRenderer mr = coin.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                if (goldCoinMaterial != null)
                {
                    mr.sharedMaterial = goldCoinMaterial;
                }
                else
                {
                    ApplyRendererColor(mr, new Color(0.95f, 0.76f, 0.18f, 1f), new Color(0.18f, 0.12f, 0.01f, 1f));
                }
            }

            spawnedCoins.Add(coin);
        }
    }

    public void RefreshDisplays(SlotMachineLogicEngine engine, decimal balance, string statusBanner)
    {
        if (balanceText != null)
        {
            balanceText.text = $"BAL: ${FormatWholeOrDecimal(balance)}";
        }
        if (betText != null && engine != null)
        {
            betText.text = $"BET: ${engine.CurrentBet:N0}";
        }
        if (winText != null && engine != null)
        {
            decimal winAmt = engine.State == SlotGameState.RoundOver ? engine.LastResult.TotalPayout : 0m;
            winText.text = $"WIN: ${FormatWholeOrDecimal(winAmt)}";
            winText.color = winAmt > 0m
                ? new Color(0.42f, 1f, 0.56f, 1f)
                : new Color(1f, 0.86f, 0.36f, 1f);
        }
        if (statusText != null && !string.IsNullOrEmpty(statusBanner))
        {
            statusText.text = statusBanner;
        }
    }

    private static string FormatWholeOrDecimal(decimal val)
    {
        return (val % 1m == 0m) ? $"{val:N0}" : $"{val:N2}";
    }

    private void UpdateMarqueeLights()
    {
        bool celebrating = Time.time < celebrationEndTime;
        float t = Time.unscaledTime;

        if (jackpotBeaconRenderer != null)
        {
            float pulse = celebrating
                ? (Mathf.Sin(t * (celebrationIsJackpot ? 18f : 10f)) * 0.5f + 0.5f)
                : (Mathf.Sin(t * 2.2f) * 0.15f + 0.35f);
            Color baseC = celebrationIsJackpot && celebrating ? new Color(1f, 0.25f, 0.15f, 1f) : new Color(1f, 0.76f, 0.18f, 1f);
            Color em = baseC * (celebrating ? (0.4f + pulse * 2.2f) : (0.18f + pulse * 0.45f));
            ApplyPropertyColor(jackpotBeaconRenderer, baseC, em);
        }

        if (marqueeBulbRenderers != null)
        {
            for (int i = 0; i < marqueeBulbRenderers.Count; i++)
            {
                MeshRenderer bulb = marqueeBulbRenderers[i];
                if (bulb == null) continue;

                float phase = t * (celebrating ? 14f : 3.5f) - i * 0.65f;
                float glow = Mathf.Sin(phase) * 0.5f + 0.5f;
                Color c = celebrating && celebrationIsJackpot && (i % 2 == 0)
                    ? new Color(1f, 0.25f, 0.2f, 1f)
                    : new Color(1f, 0.84f, 0.28f, 1f);
                ApplyPropertyColor(bulb, c, c * (celebrating ? (0.3f + glow * 1.8f) : (0.12f + glow * 0.55f)));
            }
        }

        if (streakLampRenderers != null && streakLampRenderers.Count > 0)
        {
            for (int i = 0; i < streakLampRenderers.Count; i++)
            {
                MeshRenderer lamp = streakLampRenderers[i];
                if (lamp == null) continue;

                bool lit = i < currentWinStreak;
                if (!lit)
                {
                    ApplyPropertyColor(lamp, new Color(0.08f, 0.08f, 0.10f, 1f), Color.black);
                }
                else if (currentWinStreak >= 3)
                {
                    float pulse = Mathf.Sin(t * 7f - i * 0.5f) * 0.35f + 0.65f;
                    Color amber = new Color(1.0f, 0.72f, 0.16f, 1f);
                    ApplyPropertyColor(lamp, amber, amber * (0.45f + pulse * 0.9f));
                }
                else
                {
                    Color emeraldGold = i == 0 ? new Color(0.24f, 0.85f, 0.44f, 1f) : new Color(0.92f, 0.78f, 0.22f, 1f);
                    ApplyPropertyColor(lamp, emeraldGold, emeraldGold * 0.55f);
                }
            }
        }
    }

    private void ApplyRendererColor(MeshRenderer mr, Color baseColor, Color emission)
    {
        if (mr == null) return;
        if (runtimeMat != null) mr.sharedMaterial = runtimeMat;
        ApplyPropertyColor(mr, baseColor, emission);
    }

    private void ApplyPropertyColor(MeshRenderer mr, Color baseColor, Color emission)
    {
        if (mr == null) return;
        if (propBlock == null) propBlock = new MaterialPropertyBlock();
        mr.GetPropertyBlock(propBlock);
        propBlock.SetColor(BaseColorId, baseColor);
        propBlock.SetColor(LegacyColorId, baseColor);
        propBlock.SetColor(EmissionColorId, emission);
        mr.SetPropertyBlock(propBlock);
    }
}
