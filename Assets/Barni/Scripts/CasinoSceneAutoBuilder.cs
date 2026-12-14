using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using TMPro;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

/// <summary>
/// Automatically ensures Blackjack (BlackjackTableSetup), Roulette (RouletteTableSetup), and the retro
/// One-Armed Bandit Slot Machine (SlotMachineSetup) are constructed and configured in BarGameBarni.
/// Runs automatically in the Unity Editor on script reload / scene open and at runtime after scene load.
/// </summary>
#if UNITY_EDITOR
[InitializeOnLoad]
#endif
public static class CasinoSceneAutoBuilder
{
    private const int CurrentSlotSetupVersion = 1;

#if UNITY_EDITOR
    static CasinoSceneAutoBuilder()
    {
        EditorApplication.delayCall += OnEditorDelayCall;
        EditorSceneManager.sceneOpened += OnEditorSceneOpened;
    }

    private static void OnEditorSceneOpened(Scene scene, OpenSceneMode mode)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        EnsureCasinoTablesInActiveScene(saveInEditor: true);
    }

    private static void OnEditorDelayCall()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        EnsureCasinoTablesInActiveScene(saveInEditor: true);
    }

    [MenuItem("Tools/Casino/Setup All Casino Games (Blackjack, Roulette, Slots, Plinko)")]
    public static void MenuSetupCasinoTables()
    {
        EnsureCasinoTablesInActiveScene(saveInEditor: true);
    }
#endif

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void OnRuntimeSceneLoaded()
    {
        EnsureCasinoTablesInActiveScene(saveInEditor: false);
    }

    public static void EnsureCasinoTablesInActiveScene(bool saveInEditor)
    {
        Scene activeScene = SceneManager.GetActiveScene();
        if (!activeScene.IsValid() || !activeScene.isLoaded) return;

        // Only run in BarGameBarni (or any scene containing BlackjackTableSetup)
        GameObject bjRoot = GameObject.Find("BlackjackTableSetup");
        if (bjRoot == null && activeScene.name != "BarGameBarni") return;

        bool sceneModified = false;

        if (bjRoot != null)
        {
            if (UpgradeBlackjackTableSetup(bjRoot))
            {
                sceneModified = true;
            }
        }

        GameObject rlRoot = GameObject.Find("RouletteTableSetup");
        if (rlRoot == null)
        {
            rlRoot = BuildRouletteTableSetup(bjRoot);
            if (rlRoot != null)
            {
                sceneModified = true;
            }
        }
        else
        {
            if (UpgradeExistingRouletteTableSetup(rlRoot, bjRoot))
            {
                sceneModified = true;
            }
        }

        GameObject slotRoot = GameObject.Find("SlotMachineSetup");
        if (slotRoot == null)
        {
            slotRoot = BuildSlotMachineSetup(bjRoot);
            if (slotRoot != null)
            {
                sceneModified = true;
            }
        }
        else
        {
            if (UpgradeExistingSlotMachineSetup(slotRoot, bjRoot))
            {
                sceneModified = true;
            }
        }

        GameObject plinkoRoot = GameObject.Find("PlinkoMachineSetup");
        if (plinkoRoot == null)
        {
            plinkoRoot = BuildPlinkoMachineSetup(bjRoot);
            if (plinkoRoot != null)
            {
                sceneModified = true;
            }
        }
        else
        {
            if (UpgradeExistingPlinkoMachineSetup(plinkoRoot, bjRoot))
            {
                sceneModified = true;
            }
        }

        if (EnsureCasinoAtmosphereDecor(bjRoot))
        {
            sceneModified = true;
        }

#if UNITY_EDITOR
        if (saveInEditor && sceneModified && !Application.isPlaying)
        {
            EditorSceneManager.MarkSceneDirty(activeScene);
            EditorSceneManager.SaveScene(activeScene);
            Debug.Log("[CasinoSceneAutoBuilder] Updated BlackjackTableSetup, RouletteTableSetup, SlotMachineSetup, and PlinkoMachineSetup in BarGameBarni.unity.");
        }
#endif
    }

    private static bool UpgradeBlackjackTableSetup(GameObject bjRoot)
    {
        bool changed = false;

        BlackjackGameController controller = bjRoot.GetComponent<BlackjackGameController>();
        BlackjackTableVisuals visuals = bjRoot.GetComponent<BlackjackTableVisuals>();
        BlackjackBalanceManager balanceMgr = bjRoot.GetComponent<BlackjackBalanceManager>();
        TableCameraZoomController zoom = bjRoot.GetComponent<TableCameraZoomController>();

        if (zoom == null)
        {
            zoom = bjRoot.AddComponent<TableCameraZoomController>();
            changed = true;
        }

        // Initial orthogonal grid placement ONLY if BJ_V3_Layout marker is missing; never snap back user-moved tables!
        Vector3 defaultBjPos = new Vector3(1.75f, 4.52f, 10.75f);
        if (bjRoot.transform.Find("BJ_V3_Layout") == null)
        {
            bjRoot.transform.position = defaultBjPos;
            bjRoot.transform.rotation = Quaternion.identity;
            GameObject v3 = new GameObject("BJ_V3_Layout");
            v3.transform.SetParent(bjRoot.transform, false);
            changed = true;
        }

        // Configure elevated seated camera view (compensating for SmoothCameraFollow.offset in Transform space)
        Vector3 desiredZoomPos = new Vector3(0f, 1.70f, -1.06f);
        if (!zoom.enableTableZoom ||
            zoom.enableAutoZoomOnApproach ||
            zoom.allowScrollWheelZoom ||
            Vector3.Distance(zoom.localZoomPosition, desiredZoomPos) > 0.02f ||
            Mathf.Abs(zoom.zoomPitchAngle - 36f) > 0.5f ||
            Mathf.Abs(zoom.zoomedFieldOfView - 60f) > 0.5f ||
            zoom.zoomedMaxHorizontalLook > 15f)
        {
            ConfigureSeatedZoomSettings(zoom, desiredZoomPos);
            changed = true;
        }

        if (EnsureSeatedZoomAnchor(bjRoot.transform, zoom))
        {
            changed = true;
        }

        if (controller != null && controller.cameraZoomController != zoom)
        {
            controller.cameraZoomController = zoom;
            changed = true;
        }

        // Dedicated moody warm tungsten overhead Spot Light over the Blackjack table
        Transform bjSpotTr = bjRoot.transform.Find("TableOverheadSpotLight");
        if (bjSpotTr == null)
        {
            CreateAtmosphericSpotLight(
                bjRoot.transform, "TableOverheadSpotLight",
                new Vector3(0f, 2.18f, 0.05f), new Vector3(88f, 0f, 0f),
                new Color(1.0f, 0.86f, 0.64f, 1f), 5.2f, 5.5f, 68f, 32f);
            changed = true;
        }
        else
        {
            Light bjSpot = bjSpotTr.GetComponent<Light>();
            if (bjSpot != null && bjSpot.intensity > 6f)
            {
                bjSpot.intensity = 5.2f;
                changed = true;
            }
        }

        // Ensure all text on BlackjackTableSetup uses crisp LiberationSans SDF and uniform scale
        TMP_FontAsset crispFont = GetReadableCasinoFont(bjRoot);
        if (crispFont != null)
        {
            TMP_Text[] allTexts = bjRoot.GetComponentsInChildren<TMP_Text>(true);
            for (int i = 0; i < allTexts.Length; i++)
            {
                if (allTexts[i] != null && allTexts[i].font != crispFont)
                {
                    allTexts[i].font = crispFont;
                    allTexts[i].fontStyle = FontStyles.Bold;
                    allTexts[i].characterSpacing = 1.2f;
                    changed = true;
                }
            }
        }

        // Ensure all BlackjackInteractiveElement labels are unparented to uniform (1,1,1) root scale
        BlackjackInteractiveElement[] elements = bjRoot.GetComponentsInChildren<BlackjackInteractiveElement>(true);
        for (int i = 0; i < elements.Length; i++)
        {
            BlackjackInteractiveElement elem = elements[i];
            if (elem == null) continue;
            if (elem.labelText != null && elem.labelText.transform.parent == elem.transform)
            {
                changed = true;
            }
            elem.EnsureUniformLabelHierarchyAndCaptureState();
        }

        // Ensure Button_LeaveTable exists on BlackjackTableSetup
        if (controller != null && controller.leaveTableButton == null)
        {
            Transform existingLeave = bjRoot.transform.Find("Button_LeaveTable");
            if (existingLeave != null)
            {
                controller.leaveTableButton = existingLeave.GetComponent<BlackjackInteractiveElement>();
            }
            else
            {
                Material matClear = LoadOrFindMaterial("BJ_BtnClear_Slate", bjRoot, "Button_ClearBet");
                controller.leaveTableButton = CreateBlackjackInteractiveCube(
                    bjRoot.transform,
                    "Button_LeaveTable",
                    new Vector3(0.56f, 0.855f, -0.35f),
                    new Vector3(0.14f, 0.036f, 0.09f),
                    matClear,
                    new Color(0.55f, 0.22f, 0.22f, 1f),
                    BlackjackInteractiveElement.ElementActionType.LeaveTable,
                    0f,
                    "Leave Blackjack Table",
                    "LEAVE\nTABLE",
                    0.25f,
                    crispFont,
                    controller);
            }
            changed = true;
        }

        // Add/Upgrade speakeasy V6 visual decor & 3D Discard Tray + bleak dive-bar table props
        if (bjRoot.transform.Find("BJ_V6_Decor") == null)
        {
            Transform oldDecorV2 = bjRoot.transform.Find("BJ_V2_Decor");
            if (oldDecorV2 != null) Object.DestroyImmediate(oldDecorV2.gameObject);
            Transform oldDecorV4 = bjRoot.transform.Find("BJ_V4_Decor");
            if (oldDecorV4 != null) Object.DestroyImmediate(oldDecorV4.gameObject);
            Transform oldDecorV5 = bjRoot.transform.Find("BJ_V5_Decor");
            if (oldDecorV5 != null) Object.DestroyImmediate(oldDecorV5.gameObject);

            // Separate coplanar corners/tops on existing static Blackjack cubes
            SetChildTransform(bjRoot.transform, "RailLeftCube", new Vector3(-0.72f, 0.832f, 0f), new Vector3(0.08f, 0.062f, 0.80f));
            SetChildTransform(bjRoot.transform, "RailRightCube", new Vector3(0.72f, 0.832f, 0f), new Vector3(0.08f, 0.062f, 0.80f));
            SetChildTransform(bjRoot.transform, "RailBackCube", new Vector3(0f, 0.836f, 0.44f), new Vector3(1.52f, 0.070f, 0.08f));
            SetChildTransform(bjRoot.transform, "DealerAreaZoneCube", new Vector3(0f, 0.819f, 0.18f), new Vector3(0.86f, 0.008f, 0.23f));
            SetChildTransform(bjRoot.transform, "PlayerAreaZoneCube", new Vector3(0f, 0.819f, -0.09f), new Vector3(0.86f, 0.008f, 0.23f));
            SetChildTransform(bjRoot.transform, "ZoneDividerTrimCube", new Vector3(0f, 0.820f, 0.045f), new Vector3(0.90f, 0.010f, 0.015f));
            SetChildTransform(bjRoot.transform, "BettingPotBaseCube", new Vector3(-0.52f, 0.821f, -0.08f), new Vector3(0.16f, 0.012f, 0.16f));
            SetChildPositionOnly(bjRoot.transform, "DealerCardsAnchor", new Vector3(0f, 0.831f, 0.18f));
            SetChildPositionOnly(bjRoot.transform, "PlayerCardsAnchor", new Vector3(0f, 0.831f, -0.09f));
            SetChildPositionOnly(bjRoot.transform, "BetStackAnchor", new Vector3(-0.52f, 0.831f, -0.08f));

            Material matWood = LoadOrFindMaterial("BJ_TableWood", bjRoot, "TablePedestal");
            Material matFelt = LoadOrFindMaterial("BJ_TableFeltGreen", bjRoot, "TableFeltSurface");
            Material matGold = LoadOrFindMaterial("BJ_GoldTrimMat", bjRoot, "DealerCardZoneTrim");
            Material matLeather = LoadOrCreateColoredMaterial("Casino_LeatherBurgundy", matWood, new Color(0.26f, 0.055f, 0.065f, 1f));
            Material matPlaque = LoadOrCreateColoredMaterial("Casino_PlaqueDark", matWood, new Color(0.05f, 0.06f, 0.08f, 1f));
            EnforceMatteReadableMaterial(matPlaque);
            Material matLampGlow = LoadOrCreateColoredMaterial("Casino_LampGlow", matGold, new Color(1.0f, 0.86f, 0.48f, 1f));

            GameObject decorRoot = new GameObject("BJ_V6_Decor");
            decorRoot.transform.SetParent(bjRoot.transform, false);

            // Padded burgundy leather armrests around front, left, right rails
            CreatePrimitiveShape(decorRoot.transform, PrimitiveType.Cylinder, "Armrest_Front", new Vector3(0f, 0.855f, -0.435f), new Vector3(0f, 0f, 90f), new Vector3(0.052f, 0.74f, 0.052f), matLeather, false);
            CreatePrimitiveShape(decorRoot.transform, PrimitiveType.Cylinder, "Armrest_Left", new Vector3(-0.735f, 0.855f, 0.02f), new Vector3(90f, 0f, 0f), new Vector3(0.052f, 0.46f, 0.052f), matLeather, false);
            CreatePrimitiveShape(decorRoot.transform, PrimitiveType.Cylinder, "Armrest_Right", new Vector3(0.735f, 0.855f, 0.02f), new Vector3(90f, 0f, 0f), new Vector3(0.052f, 0.46f, 0.052f), matLeather, false);

            // Polished antique brass footrail near base
            CreatePrimitiveShape(decorRoot.transform, PrimitiveType.Cylinder, "Brass_Footrail", new Vector3(0f, 0.14f, -0.28f), new Vector3(0f, 0f, 90f), new Vector3(0.036f, 0.56f, 0.036f), matGold, false);

            // Overhead Vintage Brass Banker's Lamp above Backboard
            CreatePrimitiveShape(decorRoot.transform, PrimitiveType.Cylinder, "LampPost_L", new Vector3(-0.28f, 1.245f, 0.42f), Vector3.zero, new Vector3(0.018f, 0.065f, 0.018f), matGold, false);
            CreatePrimitiveShape(decorRoot.transform, PrimitiveType.Cylinder, "LampPost_R", new Vector3(0.28f, 1.245f, 0.42f), Vector3.zero, new Vector3(0.018f, 0.065f, 0.018f), matGold, false);
            CreatePrimitiveShape(decorRoot.transform, PrimitiveType.Cube, "LampShade", new Vector3(0f, 1.31f, 0.39f), new Vector3(18f, 0f, 0f), new Vector3(0.72f, 0.042f, 0.12f), matFelt, false);
            CreatePrimitiveShape(decorRoot.transform, PrimitiveType.Cube, "LampGlowTube", new Vector3(0f, 1.280f, 0.382f), new Vector3(18f, 0f, 0f), new Vector3(0.64f, 0.014f, 0.055f), matLampGlow, false);

            // 3D Card Discard Tray on right-side felt
            CreatePrimitiveShape(decorRoot.transform, PrimitiveType.Cube, "DiscardTray_Base", new Vector3(0.555f, 0.822f, -0.08f), Vector3.zero, new Vector3(0.14f, 0.012f, 0.19f), matWood, false);
            CreatePrimitiveShape(decorRoot.transform, PrimitiveType.Cube, "DiscardTray_WallL", new Vector3(0.488f, 0.850f, -0.08f), Vector3.zero, new Vector3(0.008f, 0.044f, 0.19f), matGold, false);
            CreatePrimitiveShape(decorRoot.transform, PrimitiveType.Cube, "DiscardTray_WallR", new Vector3(0.622f, 0.850f, -0.08f), Vector3.zero, new Vector3(0.008f, 0.044f, 0.19f), matGold, false);
            CreatePrimitiveShape(decorRoot.transform, PrimitiveType.Cube, "DiscardTray_WallBack", new Vector3(0.555f, 0.850f, 0.011f), Vector3.zero, new Vector3(0.126f, 0.044f, 0.008f), matGold, false);

            GameObject discardAnchor = new GameObject("DiscardTrayAnchor");
            discardAnchor.transform.SetParent(decorRoot.transform, false);
            discardAnchor.transform.localPosition = new Vector3(0.555f, 0.829f, -0.08f);
            if (visuals != null)
            {
                visuals.discardTrayAnchor = discardAnchor.transform;
            }

            // Bleak dive-bar corner rail props (ashtray & half-empty whiskey glass)
            CreateTableProp_Ashtray(decorRoot.transform, new Vector3(-0.675f, 0.872f, 0.435f), matGold, matPlaque);
            CreateTableProp_WhiskeyGlass(decorRoot.transform, new Vector3(0.675f, 0.872f, 0.435f), matPlaque);

            // High-contrast dark obsidian backing plaques behind table readouts (enlarged for bold crisp text)
            CreateTextPlaque(decorRoot.transform, "Plaque_Backboard", new Vector3(0f, 1.075f, 0.388f), Vector3.zero, new Vector2(1.24f, 0.22f), matPlaque, matGold);
            CreateTextPlaque(decorRoot.transform, "Plaque_Balance", new Vector3(-0.52f, 0.900f, 0.185f), new Vector3(34f, 6f, 0f), new Vector2(0.34f, 0.13f), matPlaque, matGold);
            CreateTextPlaque(decorRoot.transform, "Plaque_Bet", new Vector3(-0.52f, 0.892f, -0.215f), new Vector3(36f, 6f, 0f), new Vector2(0.32f, 0.12f), matPlaque, matGold);
            CreateTextPlaque(decorRoot.transform, "Plaque_DealerScore", new Vector3(0f, 0.884f, 0.340f), new Vector3(36f, 0f, 0f), new Vector2(0.54f, 0.095f), matPlaque, matGold);
            CreateTextPlaque(decorRoot.transform, "Plaque_PlayerScore", new Vector3(0f, 0.884f, -0.228f), new Vector3(36f, 0f, 0f), new Vector2(0.54f, 0.095f), matPlaque, matGold);

            changed = true;
        }
        else if (visuals != null && visuals.discardTrayAnchor == null)
        {
            Transform v6 = bjRoot.transform.Find("BJ_V6_Decor");
            Transform anchor = v6 != null ? v6.Find("DiscardTrayAnchor") : null;
            if (anchor != null)
            {
                visuals.discardTrayAnchor = anchor;
                changed = true;
            }
        }

        if (visuals != null)
        {
            if (crispFont != null) visuals.optionalFontAsset = crispFont;
            visuals.EnsureReadableTextDisplayTransforms();
        }

        return changed;
    }

    private static bool UpgradeExistingRouletteTableSetup(GameObject rlRoot, GameObject bjRoot)
    {
        if (rlRoot == null) return false;
        if (rlRoot.transform.Find("RouletteSetup_V8") == null)
        {
            Vector3 savedPos = rlRoot.transform.position;
            Quaternion savedRot = rlRoot.transform.rotation;
            Object.DestroyImmediate(rlRoot);
            GameObject rebuilt = BuildRouletteTableSetup(bjRoot);
            if (rebuilt != null)
            {
                rebuilt.transform.position = savedPos;
                rebuilt.transform.rotation = savedRot;
                EnsureSeatedZoomAnchor(rebuilt.transform, rebuilt.GetComponent<TableCameraZoomController>());
            }
            return true;
        }

        TableCameraZoomController zoom = rlRoot.GetComponent<TableCameraZoomController>();
        Vector3 desiredZoomPos = new Vector3(0f, 1.70f, -1.06f);
        if (zoom != null)
        {
            bool updated = false;
            if (!zoom.enableTableZoom || zoom.enableAutoZoomOnApproach || zoom.allowScrollWheelZoom ||
                Vector3.Distance(zoom.localZoomPosition, desiredZoomPos) > 0.02f ||
                Mathf.Abs(zoom.zoomPitchAngle - 36f) > 0.5f ||
                Mathf.Abs(zoom.zoomedFieldOfView - 60f) > 0.5f ||
                zoom.zoomedMaxHorizontalLook > 15f)
            {
                ConfigureSeatedZoomSettings(zoom, desiredZoomPos);
                updated = true;
            }
            if (EnsureSeatedZoomAnchor(rlRoot.transform, zoom))
            {
                updated = true;
            }
            return updated;
        }
        return false;
    }

    private static GameObject BuildRouletteTableSetup(GameObject bjRoot)
    {
        TMP_FontAsset font = GetReadableCasinoFont(bjRoot);
        Material matWood = LoadOrFindMaterial("BJ_TableWood", bjRoot, "TablePedestal");
        Material matFelt = LoadOrFindMaterial("BJ_TableFeltGreen", bjRoot, "TableFeltSurface");
        Material matGold = LoadOrFindMaterial("BJ_GoldTrimMat", bjRoot, "DealerCardZoneTrim");
        Material matCardWhite = LoadOrFindMaterial("BJ_CardBaseMat", bjRoot, null);
        Material matChip1 = LoadOrFindMaterial("BJ_Chip1_White", bjRoot, "Chip_1");
        Material matChip5 = LoadOrFindMaterial("BJ_Chip5_Red", bjRoot, "Chip_5");
        Material matChip10 = LoadOrFindMaterial("BJ_Chip10_Blue", bjRoot, "Chip_10");
        Material matChip25 = LoadOrFindMaterial("BJ_Chip25_Green", bjRoot, "Chip_25");
        Material matChip50 = LoadOrFindMaterial("BJ_Chip50_Gold", bjRoot, "Chip_50");
        Material matBtnDeal = LoadOrFindMaterial("BJ_BtnDeal_Gold", bjRoot, "Button_Deal");
        Material matBtnClear = LoadOrFindMaterial("BJ_BtnClear_Slate", bjRoot, "Button_ClearBet");
        Material matRed = LoadOrCreateColoredMaterial("BJ_RouletteRed", matCardWhite, new Color(0.76f, 0.12f, 0.14f, 1f));
        Material matBlack = LoadOrCreateColoredMaterial("BJ_RouletteBlack", matCardWhite, new Color(0.11f, 0.12f, 0.16f, 1f));
        Material matGreen = LoadOrCreateColoredMaterial("BJ_RouletteGreen", matCardWhite, new Color(0.08f, 0.48f, 0.22f, 1f));
        Material matLeather = LoadOrCreateColoredMaterial("Casino_LeatherBurgundy", matWood, new Color(0.26f, 0.055f, 0.065f, 1f));
        Material matPlaque = LoadOrCreateColoredMaterial("Casino_PlaqueDark", matWood, new Color(0.05f, 0.06f, 0.08f, 1f));
        Material matLampGlow = LoadOrCreateColoredMaterial("Casino_LampGlow", matGold, new Color(1.0f, 0.86f, 0.48f, 1f));

        EnforceMatteReadableMaterial(matPlaque);
        EnforceMatteReadableMaterial(matChip1);
        EnforceMatteReadableMaterial(matChip5);
        EnforceMatteReadableMaterial(matChip10);
        EnforceMatteReadableMaterial(matChip25);
        EnforceMatteReadableMaterial(matChip50);
        EnforceMatteReadableMaterial(matBtnDeal);
        EnforceMatteReadableMaterial(matBtnClear);
        EnforceMatteReadableMaterial(matRed);
        EnforceMatteReadableMaterial(matBlack);
        EnforceMatteReadableMaterial(matGreen);

        // Pushed neatly along North side in front of Cube (10) (-2.75, 4.52, 9.50)
        GameObject root = new GameObject("RouletteTableSetup");
        root.transform.position = new Vector3(-2.75f, 4.52f, 10.75f);
        root.transform.rotation = Quaternion.identity;
        root.transform.localScale = Vector3.one;

        BlackjackBalanceManager sharedBalance = null;
        if (bjRoot != null)
        {
            sharedBalance = bjRoot.GetComponent<BlackjackBalanceManager>();
        }
        if (sharedBalance == null)
        {
            sharedBalance = root.AddComponent<BlackjackBalanceManager>();
        }

        RouletteTableVisuals visuals = root.AddComponent<RouletteTableVisuals>();
        RouletteGameController controller = root.AddComponent<RouletteGameController>();
        TableCameraZoomController zoom = root.AddComponent<TableCameraZoomController>();
        ConfigureSeatedZoomSettings(zoom, new Vector3(0f, 1.70f, -1.06f));
        EnsureSeatedZoomAnchor(root.transform, zoom);

        GameObject rlVersionMarker = new GameObject("RouletteSetup_V8");
        rlVersionMarker.transform.SetParent(root.transform, false);

        CreateAtmosphericSpotLight(
            root.transform, "TableOverheadSpotLight",
            new Vector3(-0.26f, 2.20f, 0.05f), new Vector3(88f, 0f, 0f),
            new Color(1.0f, 0.86f, 0.66f, 1f), 3.2f, 5.0f, 74f, 40f);

        // 1. Speakeasy Table Structure (Walnut Mahogany, Dark Emerald Baize, Burgundy Leather Armrests, Brass Footrail)
        CreateStaticCube(root.transform, "TablePedestal", new Vector3(0f, 0.39f, 0f), new Vector3(1.18f, 0.78f, 0.74f), matWood, true);
        CreateStaticCube(root.transform, "TableTopBase", new Vector3(0f, 0.80f, 0f), new Vector3(1.72f, 0.06f, 1.02f), matWood, true);
        CreateStaticCube(root.transform, "TableFeltSurface", new Vector3(0f, 0.836f, 0f), new Vector3(1.60f, 0.012f, 0.90f), matFelt, false);

        CreateStaticCube(root.transform, "Rail_North_Backboard", new Vector3(0f, 1.12f, 0.485f), new Vector3(1.72f, 0.56f, 0.05f), matWood, false);
        CreateStaticCube(root.transform, "Rail_North_GoldTrim", new Vector3(0f, 1.38f, 0.450f), new Vector3(1.66f, 0.025f, 0.016f), matGold, false);
        CreateStaticCube(root.transform, "Rail_South_Front", new Vector3(0f, 0.858f, -0.485f), new Vector3(1.72f, 0.052f, 0.05f), matWood, false);
        CreateStaticCube(root.transform, "Rail_West_Left", new Vector3(-0.835f, 0.858f, 0f), new Vector3(0.05f, 0.052f, 0.916f), matWood, false);
        CreateStaticCube(root.transform, "Rail_East_Right", new Vector3(0.835f, 0.858f, 0f), new Vector3(0.05f, 0.052f, 0.916f), matWood, false);

        // Padded Burgundy Leather Side & Front Armrests + Antique Brass Footrail
        CreatePrimitiveShape(root.transform, PrimitiveType.Cylinder, "Armrest_Left", new Vector3(-0.855f, 0.875f, 0f), new Vector3(90f, 0f, 0f), new Vector3(0.055f, 0.50f, 0.055f), matLeather, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cylinder, "Armrest_Right", new Vector3(0.855f, 0.875f, 0f), new Vector3(90f, 0f, 0f), new Vector3(0.055f, 0.50f, 0.055f), matLeather, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cylinder, "Armrest_Front", new Vector3(0f, 0.865f, -0.505f), new Vector3(0f, 0f, 90f), new Vector3(0.052f, 0.86f, 0.052f), matLeather, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cylinder, "Brass_Footrail", new Vector3(0f, 0.14f, -0.38f), new Vector3(0f, 0f, 90f), new Vector3(0.036f, 0.62f, 0.036f), matGold, false);

        // Overhead Vintage Banker's Lamp above Backboard
        CreatePrimitiveShape(root.transform, PrimitiveType.Cylinder, "LampPost_L", new Vector3(-0.34f, 1.43f, 0.46f), Vector3.zero, new Vector3(0.018f, 0.055f, 0.018f), matGold, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cylinder, "LampPost_R", new Vector3(0.34f, 1.43f, 0.46f), Vector3.zero, new Vector3(0.018f, 0.055f, 0.018f), matGold, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "LampShade", new Vector3(0f, 1.49f, 0.42f), new Vector3(18f, 0f, 0f), new Vector3(0.82f, 0.042f, 0.12f), matFelt, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "LampGlowTube", new Vector3(0f, 1.460f, 0.412f), new Vector3(18f, 0f, 0f), new Vector3(0.74f, 0.014f, 0.055f), matLampGlow, false);

        // 2. Circular Concentric 3D Roulette Wheel Basin (centered at X = -0.495, Z = 0.08, strictly non-overlapping heights)
        float wx = -0.495f;
        float wz = 0.08f;
        CreatePrimitiveShape(root.transform, PrimitiveType.Cylinder, "WheelOuterBowlRing", new Vector3(wx, 0.854f, wz), Vector3.zero, new Vector3(0.49f, 0.012f, 0.49f), matWood, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cylinder, "WheelGoldOuterLip", new Vector3(wx, 0.872f, wz), Vector3.zero, new Vector3(0.452f, 0.008f, 0.452f), matGold, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cylinder, "WheelInnerWell", new Vector3(wx, 0.885f, wz), Vector3.zero, new Vector3(0.405f, 0.007f, 0.405f), matBlack, false);
        for (int s = 0; s < 4; s++)
        {
            float rad = (s * 90f + 45f) * Mathf.Deg2Rad;
            Vector3 defPos = new Vector3(wx + Mathf.Sin(rad) * 0.212f, 0.898f, wz + Mathf.Cos(rad) * 0.212f);
            CreatePrimitiveShape(root.transform, PrimitiveType.Cube, $"WheelDeflector_{s}", defPos, new Vector3(0f, s * 90f + 45f, 0f), new Vector3(0.016f, 0.010f, 0.032f), matGold, false);
        }

        GameObject rotorPivotGo = new GameObject("WheelRotorPivot");
        rotorPivotGo.transform.SetParent(root.transform, false);
        rotorPivotGo.transform.localPosition = new Vector3(wx, 0.894f, wz);

        GameObject ballPivotGo = new GameObject("BallOrbitPivot");
        ballPivotGo.transform.SetParent(root.transform, false);
        ballPivotGo.transform.localPosition = new Vector3(wx, 0.904f, wz);

        visuals.wheelRotorPivot = rotorPivotGo.transform;
        visuals.ballOrbitPivot = ballPivotGo.transform;
        visuals.optionalFontAsset = font;
        visuals.baseCubeMaterial = matCardWhite;

        // 3. High-Contrast Obsidian Plaques & Enlarged LiberationSans 3D Text Displays
        CreateTextPlaque(root.transform, "Plaque_Backboard", new Vector3(0f, 1.18f, 0.426f), Vector3.zero, new Vector2(1.56f, 0.30f), matPlaque, matGold);
        visuals.statusBannerText = CreateTableTmpText(
            root.transform, "Text_StatusBanner", new Vector3(0f, 1.245f, 0.420f), Vector3.zero,
            "EUROPEAN ROULETTE - STRAIGHT PAYS 35 TO 1", 0.42f, new Color(1f, 0.90f, 0.32f, 1f), new Vector2(1.50f, 0.14f), font);

        visuals.actionPromptText = CreateTableTmpText(
            root.transform, "Text_ActionPrompt", new Vector3(0f, 1.115f, 0.420f), Vector3.zero,
            "SELECT CHIP ($1-$50), CLICK NUMBERS/OUTSIDE BETS, THEN SPIN", 0.28f, new Color(0.94f, 0.97f, 1f, 1f), new Vector2(1.50f, 0.12f), font);

        Vector3 balPlaquePos = new Vector3(-0.50f, 0.912f, 0.365f);
        Vector3 balPlaqueEuler = new Vector3(36f, 0f, 0f);
        CreateTextPlaque(root.transform, "Plaque_Balance", balPlaquePos, balPlaqueEuler, new Vector2(0.46f, 0.125f), matPlaque, matGold);
        visuals.balanceText = CreateTableTmpText(
            root.transform, "Text_Balance", ComputePlaqueTextPos(balPlaquePos, balPlaqueEuler, Vector2.zero), balPlaqueEuler,
            "BANKROLL: $100", 0.30f, new Color(0.45f, 1f, 0.58f, 1f), new Vector2(0.44f, 0.12f), font);

        Vector3 betPlaquePos = new Vector3(0.05f, 0.912f, 0.365f);
        Vector3 betPlaqueEuler = new Vector3(36f, 0f, 0f);
        CreateTextPlaque(root.transform, "Plaque_TotalBet", betPlaquePos, betPlaqueEuler, new Vector2(0.44f, 0.125f), matPlaque, matGold);
        visuals.totalBetText = CreateTableTmpText(
            root.transform, "Text_TotalBet", ComputePlaqueTextPos(betPlaquePos, betPlaqueEuler, Vector2.zero), betPlaqueEuler,
            "TOTAL BET: $0", 0.30f, new Color(1f, 0.88f, 0.34f, 1f), new Vector2(0.42f, 0.12f), font);

        Vector3 chipPlaquePos = new Vector3(0.54f, 0.912f, 0.365f);
        Vector3 chipPlaqueEuler = new Vector3(36f, 0f, 0f);
        CreateTextPlaque(root.transform, "Plaque_SelectedChip", chipPlaquePos, chipPlaqueEuler, new Vector2(0.36f, 0.125f), matPlaque, matGold);
        visuals.selectedChipText = CreateTableTmpText(
            root.transform, "Text_SelectedChip", ComputePlaqueTextPos(chipPlaquePos, chipPlaqueEuler, Vector2.zero), chipPlaqueEuler,
            "CHIP: $5", 0.30f, new Color(0.65f, 0.92f, 1f, 1f), new Vector2(0.34f, 0.12f), font);

        Vector3 resPlaquePos = new Vector3(-0.495f, 0.908f, -0.225f);
        Vector3 resPlaqueEuler = new Vector3(36f, 0f, 0f);
        CreateTextPlaque(root.transform, "Plaque_WheelResult", resPlaquePos, resPlaqueEuler, new Vector2(0.50f, 0.12f), matPlaque, matGold);
        visuals.wheelResultText = CreateTableTmpText(
            root.transform, "Text_WheelResult", ComputePlaqueTextPos(resPlaquePos, resPlaqueEuler, Vector2.zero), resPlaqueEuler,
            "LAST: --", 0.27f, Color.white, new Vector2(0.48f, 0.11f), font);

        // 4. Right-Side Inside & Outside Betting Grid (strictly above felt surface top 0.842, high-contrast palette)
        Color inkLight = new Color(0.98f, 0.97f, 0.94f, 1f);
        Color inkGold = new Color(1.0f, 0.93f, 0.58f, 1f);
        Color inkDark = new Color(0.05f, 0.05f, 0.07f, 1f);
        Color deepGreenTile = new Color(0.03f, 0.17f, 0.09f, 1f);
        Color deepZeroTile = new Color(0.03f, 0.24f, 0.11f, 1f);
        Color deepRedTile = new Color(0.66f, 0.10f, 0.12f, 1f);
        Color deepBlackTile = new Color(0.10f, 0.11f, 0.14f, 1f);

        List<RouletteInteractiveElement> boardSpots = new List<RouletteInteractiveElement>();

        // 0 (Deep Emerald Green with Champagne Gold text)
        boardSpots.Add(CreateRouletteInteractiveCube(
            root.transform, "Spot_Zero", new Vector3(-0.205f, 0.854f, 0.125f), new Vector3(0.058f, 0.018f, 0.256f),
            matGreen, deepZeroTile,
            RouletteInteractiveElement.RouletteActionType.PlaceBoardBet, 0f,
            RouletteBetType.StraightNumber, 0,
            "Bet Straight on 0 (Pays 35:1)", "0", 0.30f, inkGold, font, controller));

        // 36 Straight Numbers (12 columns x 3 rows)
        float gridStartX = -0.132f;
        float colStepX = 0.062f;
        float[] rowZ = { 0.036f, 0.125f, 0.214f }; // Row 1 (1,4..34), Row 2 (2,5..35), Row 3 (3,6..36)

        for (int col = 0; col < 12; col++)
        {
            for (int row = 0; row < 3; row++)
            {
                int num = col * 3 + (row + 1);
                float sx = gridStartX + col * colStepX;
                float sz = rowZ[row];
                bool isRed = RouletteLogicEngine.GetPocketColor(num) == RoulettePocketColor.Red;
                Material spotMat = isRed ? matRed : matBlack;
                Color spotCol = isRed ? deepRedTile : deepBlackTile;

                boardSpots.Add(CreateRouletteInteractiveCube(
                    root.transform, $"Spot_Num_{num}", new Vector3(sx, 0.854f, sz), new Vector3(0.056f, 0.018f, 0.082f),
                    spotMat, spotCol,
                    RouletteInteractiveElement.RouletteActionType.PlaceBoardBet, 0f,
                    RouletteBetType.StraightNumber, num,
                    $"Bet Straight on {num} ({(isRed ? "Red" : "Black")}, Pays 35:1)",
                    num.ToString(), 0.26f, inkLight, font, controller));
            }
        }

        // 3 Column Bets (2:1) on the right end of each row
        RouletteBetType[] colTypes = { RouletteBetType.Column1, RouletteBetType.Column2, RouletteBetType.Column3 };
        for (int row = 0; row < 3; row++)
        {
            boardSpots.Add(CreateRouletteInteractiveCube(
                root.transform, $"Spot_Column_{row + 1}", new Vector3(0.625f, 0.854f, rowZ[row]), new Vector3(0.072f, 0.018f, 0.082f),
                matGold, new Color(0.36f, 0.25f, 0.07f, 1f),
                RouletteInteractiveElement.RouletteActionType.PlaceBoardBet, 0f,
                colTypes[row], 0,
                $"Bet Column {row + 1} (Pays 2:1)", "2:1", 0.22f, inkLight, font, controller));
        }

        // 3 Dozen Bets (1ST 12, 2ND 12, 3RD 12)
        RouletteBetType[] dozenTypes = { RouletteBetType.Dozen1, RouletteBetType.Dozen2, RouletteBetType.Dozen3 };
        string[] dozenLabels = { "1ST 12", "2ND 12", "3RD 12" };
        float[] dozenX = { -0.039f, 0.209f, 0.457f };
        for (int d = 0; d < 3; d++)
        {
            boardSpots.Add(CreateRouletteInteractiveCube(
                root.transform, $"Spot_Dozen_{d + 1}", new Vector3(dozenX[d], 0.854f, -0.056f), new Vector3(0.238f, 0.018f, 0.076f),
                matFelt, deepGreenTile,
                RouletteInteractiveElement.RouletteActionType.PlaceBoardBet, 0f,
                dozenTypes[d], 0,
                $"Bet {dozenLabels[d]} (Pays 2:1)", dozenLabels[d], 0.24f, inkGold, font, controller));
        }

        // 6 Even-Money Outside Bets (1-18, EVEN, RED, BLACK, ODD, 19-36)
        RouletteBetType[] outsideTypes =
        {
            RouletteBetType.Low1To18,
            RouletteBetType.Even,
            RouletteBetType.Red,
            RouletteBetType.Black,
            RouletteBetType.Odd,
            RouletteBetType.High19To36
        };
        string[] outsideLabels = { "1-18", "EVEN", "RED", "BLACK", "ODD", "19-36" };
        Material[] outsideMats = { matFelt, matFelt, matRed, matBlack, matFelt, matFelt };
        Color[] outsideCols =
        {
            deepGreenTile,
            deepGreenTile,
            deepRedTile,
            deepBlackTile,
            deepGreenTile,
            deepGreenTile
        };
        Color[] outsideInks =
        {
            inkGold,
            inkGold,
            inkLight,
            inkLight,
            inkGold,
            inkGold
        };

        for (int o = 0; o < 6; o++)
        {
            float ox = -0.101f + o * 0.124f;
            boardSpots.Add(CreateRouletteInteractiveCube(
                root.transform, $"Spot_Outside_{outsideLabels[o]}", new Vector3(ox, 0.854f, -0.146f), new Vector3(0.116f, 0.018f, 0.078f),
                outsideMats[o], outsideCols[o],
                RouletteInteractiveElement.RouletteActionType.PlaceBoardBet, 0f,
                outsideTypes[o], 0,
                $"Bet {outsideLabels[o]} (Pays 1:1)", outsideLabels[o], 0.22f, outsideInks[o], font, controller));
        }

        // 5. Elevated Tilted Front Control Rail (strictly above felt surface, high-contrast chips & buttons)
        GameObject rlDeckPivot = new GameObject("RouletteControlDeckPivot");
        rlDeckPivot.transform.SetParent(root.transform, false);
        rlDeckPivot.transform.localPosition = new Vector3(0f, 0.878f, -0.365f);
        rlDeckPivot.transform.localRotation = Quaternion.Euler(-12f, 0f, 0f);

        CreatePrimitiveShape(rlDeckPivot.transform, PrimitiveType.Cube, "RouletteControlTrim", new Vector3(0f, -0.007f, 0f), Vector3.zero, new Vector3(1.50f, 0.014f, 0.145f), matPlaque, false);

        List<RouletteInteractiveElement> chipSelectors = new List<RouletteInteractiveElement>();
        int[] chipDenoms = { 1, 5, 10, 25, 50 };
        Material[] chipMats = { matChip1, matChip5, matChip10, matChip25, matChip50 };
        Color[] chipColors =
        {
            new Color(0.84f, 0.82f, 0.76f, 1f),
            new Color(0.64f, 0.10f, 0.12f, 1f),
            new Color(0.10f, 0.28f, 0.64f, 1f),
            new Color(0.04f, 0.28f, 0.13f, 1f),
            new Color(0.76f, 0.56f, 0.12f, 1f)
        };
        Color[] chipInks =
        {
            inkDark,
            inkLight,
            inkLight,
            inkGold,
            inkDark
        };

        for (int c = 0; c < 5; c++)
        {
            float cx = -0.54f + c * 0.125f;
            chipSelectors.Add(CreateRouletteInteractiveShape(
                rlDeckPivot.transform, PrimitiveType.Cylinder, $"ChipSelector_{chipDenoms[c]}",
                new Vector3(cx, 0.017f, 0f), new Vector3(0.092f, 0.014f, 0.092f),
                chipMats[c], chipColors[c],
                RouletteInteractiveElement.RouletteActionType.SelectChipDenomination, chipDenoms[c],
                RouletteBetType.StraightNumber, 0,
                $"Select ${chipDenoms[c]} Chip", $"${chipDenoms[c]}", 0.30f, 90f, chipInks[c], font, controller));
        }

        RouletteInteractiveElement clearBtn = CreateRouletteInteractiveShape(
            rlDeckPivot.transform, PrimitiveType.Cube, "Button_ClearBets",
            new Vector3(0.14f, 0.023f, 0f), new Vector3(0.15f, 0.040f, 0.095f),
            matBtnClear, new Color(0.46f, 0.20f, 0.05f, 1f),
            RouletteInteractiveElement.RouletteActionType.ClearBets, 0f,
            RouletteBetType.StraightNumber, 0,
            "Clear All Staged Bets", "CLEAR\nBETS", 0.25f, 90f, inkLight, font, controller);

        RouletteInteractiveElement spinBtn = CreateRouletteInteractiveShape(
            rlDeckPivot.transform, PrimitiveType.Cube, "Button_SpinWheel",
            new Vector3(0.35f, 0.025f, 0f), new Vector3(0.18f, 0.044f, 0.10f),
            matBtnDeal, new Color(0.04f, 0.28f, 0.13f, 1f),
            RouletteInteractiveElement.RouletteActionType.SpinOrNewRound, 0f,
            RouletteBetType.StraightNumber, 0,
            "Sit / Join Roulette Table", "JOIN\nTABLE", 0.26f, 90f, inkGold, font, controller);

        RouletteInteractiveElement leaveBtn = CreateRouletteInteractiveShape(
            rlDeckPivot.transform, PrimitiveType.Cube, "Button_LeaveTable",
            new Vector3(0.56f, 0.023f, 0f), new Vector3(0.15f, 0.040f, 0.095f),
            matBtnClear, new Color(0.46f, 0.09f, 0.10f, 1f),
            RouletteInteractiveElement.RouletteActionType.LeaveTable, 0f,
            RouletteBetType.StraightNumber, 0,
            "Leave Roulette Table", "LEAVE\nTABLE", 0.25f, 90f, inkLight, font, controller);

        controller.balanceManager = sharedBalance;
        controller.tableVisuals = visuals;
        controller.cameraZoomController = zoom;
        controller.chipSelectorElements = chipSelectors;
        controller.boardBetElements = boardSpots;
        controller.clearBetsButton = clearBtn;
        controller.spinButton = spinBtn;
        controller.leaveTableButton = leaveBtn;
        controller.playerController = Object.FindFirstObjectByType<GridCrawlerController>();
        controller.smoothCamera = Object.FindFirstObjectByType<SmoothCameraFollow>();

        visuals.BuildWheelPocketCubesIfNeeded();

        // Bleak dive-bar side rail props (ashtray & tipped shot glass)
        CreateTableProp_Ashtray(root.transform, new Vector3(-0.82f, 0.885f, 0.40f), matGold, matPlaque);
        CreateTableProp_ShotGlass(root.transform, new Vector3(0.82f, 0.896f, 0.40f), matPlaque);

        return root;
    }

    // =========================================================================
    // RETRO 3D ONE-ARMED BANDIT SLOT MACHINE BUILDER
    // =========================================================================

    private static bool UpgradeExistingSlotMachineSetup(GameObject slotRoot, GameObject bjRoot)
    {
        if (slotRoot == null) return false;
        if (slotRoot.transform.Find("SlotSetup_V7") == null)
        {
            Vector3 savedPos = slotRoot.transform.position;
            Quaternion savedRot = slotRoot.transform.rotation;
            Object.DestroyImmediate(slotRoot);
            GameObject rebuilt = BuildSlotMachineSetup(bjRoot);
            if (rebuilt != null)
            {
                rebuilt.transform.position = savedPos;
                rebuilt.transform.rotation = savedRot;
            }
            return true;
        }

        bool lightChanged = false;
        Transform slotSpotTr = slotRoot.transform.Find("SlotOverheadSpotLight");
        if (slotSpotTr != null)
        {
            Light slotSpot = slotSpotTr.GetComponent<Light>();
            if (slotSpot != null && slotSpot.intensity > 6.5f)
            {
                slotSpot.intensity = 5.5f;
                lightChanged = true;
            }
        }

        SlotMachineVisuals visuals = slotRoot.GetComponent<SlotMachineVisuals>();
        if (visuals != null)
        {
            visuals.BuildReelDrumSymbolsIfNeeded();
        }
        return lightChanged;
    }

    private static GameObject BuildSlotMachineSetup(GameObject bjRoot)
    {
        TMP_FontAsset font = GetReadableCasinoFont(bjRoot);
        Material matCardWhite = LoadOrFindMaterial("BJ_CardBaseMat", bjRoot, null);
        Material matWood = LoadOrFindMaterial("BJ_TableWood", bjRoot, "TablePedestal");
        Material matCabRed = LoadOrCreateColoredMaterial("Slot_CabinetRed", matCardWhite, new Color(0.48f, 0.06f, 0.08f, 1f));
        Material matChrome = LoadOrCreateColoredMaterial("Slot_Chrome", matCardWhite, new Color(0.86f, 0.88f, 0.92f, 1f));
        Material matDarkSteel = LoadOrCreateColoredMaterial("Slot_DarkSteel", matCardWhite, new Color(0.10f, 0.11f, 0.14f, 1f));
        Material matGold = LoadOrCreateColoredMaterial("Slot_GoldBrass", matCardWhite, new Color(0.82f, 0.62f, 0.20f, 1f));
        Material matReelPaper = LoadOrCreateColoredMaterial("Slot_ReelPaper", matCardWhite, new Color(0.97f, 0.95f, 0.88f, 1f));
        Material matKnobRed = LoadOrCreateColoredMaterial("Slot_KnobRed", matCardWhite, new Color(0.92f, 0.10f, 0.12f, 1f));
        Material matBeacon = LoadOrCreateColoredMaterial("Slot_BeaconAmber", matCardWhite, new Color(1.00f, 0.76f, 0.18f, 1f));
        Material matLeather = LoadOrCreateColoredMaterial("Casino_LeatherBurgundy", matWood, new Color(0.26f, 0.055f, 0.065f, 1f));
        Material matPlaque = LoadOrCreateColoredMaterial("Casino_PlaqueDark", matWood, new Color(0.05f, 0.06f, 0.08f, 1f));

        // Aligned flush in the North casino row between Roulette and Blackjack, facing Cube (8)
        GameObject root = new GameObject("SlotMachineSetup");
        root.transform.position = new Vector3(-0.50f, 4.52f, 10.90f);
        root.transform.rotation = Quaternion.identity;
        root.transform.localScale = Vector3.one;

        GameObject slotVersionMarker = new GameObject("SlotSetup_V7");
        slotVersionMarker.transform.SetParent(root.transform, false);

        CreateAtmosphericSpotLight(
            root.transform, "SlotOverheadSpotLight",
            new Vector3(0f, 2.20f, -0.58f), new Vector3(56f, 0f, 0f),
            new Color(1.0f, 0.82f, 0.56f, 1f), 5.5f, 5.0f, 62f, 28f);

        BlackjackBalanceManager sharedBalance = null;
        if (bjRoot != null)
        {
            sharedBalance = bjRoot.GetComponent<BlackjackBalanceManager>();
        }
        if (sharedBalance == null)
        {
            sharedBalance = Object.FindFirstObjectByType<BlackjackBalanceManager>();
        }
        if (sharedBalance == null)
        {
            sharedBalance = root.AddComponent<BlackjackBalanceManager>();
        }

        SlotMachineVisuals visuals = root.AddComponent<SlotMachineVisuals>();
        SlotMachineGameController controller = root.AddComponent<SlotMachineGameController>();
        visuals.optionalFontAsset = font;
        visuals.baseCubeMaterial = matCardWhite;
        visuals.goldCoinMaterial = matGold;
        visuals.pictCherryRedMat = LoadOrCreateColoredMaterial("Pict_CherryRed", matCardWhite, new Color(0.90f, 0.05f, 0.14f, 1f));
        visuals.pictLeafGreenMat = LoadOrCreateColoredMaterial("Pict_LeafGreen", matCardWhite, new Color(0.14f, 0.66f, 0.20f, 1f));
        visuals.pictBellGoldMat = LoadOrCreateColoredMaterial("Pict_BellGold", matCardWhite, new Color(0.98f, 0.78f, 0.14f, 1f));
        visuals.pictStarCyanMat = LoadOrCreateColoredMaterial("Pict_StarCyan", matCardWhite, new Color(0.25f, 0.90f, 1.0f, 1f));
        visuals.pictSevenRedMat = LoadOrCreateColoredMaterial("Pict_SevenRed", matCardWhite, new Color(0.96f, 0.07f, 0.10f, 1f));
        visuals.pictBronzeDarkMat = LoadOrCreateColoredMaterial("Pict_BronzeDark", matCardWhite, new Color(0.24f, 0.14f, 0.05f, 1f));
        visuals.pictObsidianMat = matPlaque;

        // 1. Weighted Retro Base Stand, Mahogany Side Panels, Waist Joinery & Chrome Coin Hopper Tray (Y = 0.00..0.81)
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Slot_PlinthBase", new Vector3(0f, 0.04f, 0f), Vector3.zero, new Vector3(0.86f, 0.08f, 0.64f), matDarkSteel, true);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Slot_LowerPedestal", new Vector3(0f, 0.42f, 0.02f), Vector3.zero, new Vector3(0.78f, 0.72f, 0.54f), matCabRed, true);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Slot_LowerWoodSideL", new Vector3(-0.398f, 0.42f, 0.02f), Vector3.zero, new Vector3(0.022f, 0.68f, 0.48f), matWood, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Slot_LowerWoodSideR", new Vector3(0.398f, 0.42f, 0.02f), Vector3.zero, new Vector3(0.022f, 0.68f, 0.48f), matWood, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Slot_WaistTrim", new Vector3(0f, 0.745f, -0.1625f), Vector3.zero, new Vector3(0.80f, 0.13f, 0.185f), matDarkSteel, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Slot_DeckSupportL", new Vector3(-0.38f, 0.62f, -0.29f), new Vector3(22f, 0f, 0f), new Vector3(0.048f, 0.22f, 0.16f), matWood, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Slot_DeckSupportR", new Vector3(0.38f, 0.62f, -0.29f), new Vector3(22f, 0f, 0f), new Vector3(0.048f, 0.22f, 0.16f), matWood, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Slot_FrontKickplate", new Vector3(0f, 0.23f, -0.255f), Vector3.zero, new Vector3(0.66f, 0.32f, 0.025f), matDarkSteel, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Slot_KickplateTrim", new Vector3(0f, 0.23f, -0.273f), Vector3.zero, new Vector3(0.68f, 0.02f, 0.008f), matGold, false);

        // Protruding Chrome Coin Payout Hopper Tray
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Slot_CoinTrayFloor", new Vector3(0f, 0.46f, -0.31f), Vector3.zero, new Vector3(0.56f, 0.028f, 0.14f), matChrome, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Slot_CoinTrayFrontLip", new Vector3(0f, 0.498f, -0.372f), Vector3.zero, new Vector3(0.56f, 0.048f, 0.024f), matChrome, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Slot_CoinTraySideL", new Vector3(-0.268f, 0.498f, -0.300f), Vector3.zero, new Vector3(0.024f, 0.048f, 0.120f), matChrome, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Slot_CoinTraySideR", new Vector3(0.268f, 0.498f, -0.300f), Vector3.zero, new Vector3(0.024f, 0.048f, 0.120f), matChrome, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Slot_CoinChute", new Vector3(0f, 0.54f, -0.252f), Vector3.zero, new Vector3(0.22f, 0.075f, 0.03f), matDarkSteel, false);

        GameObject trayAnchorGo = new GameObject("CoinTrayAnchor");
        trayAnchorGo.transform.SetParent(root.transform, false);
        trayAnchorGo.transform.localPosition = new Vector3(0f, 0.482f, -0.312f);
        visuals.coinTrayAnchor = trayAnchorGo.transform;

        // 2. Forward-Tilted Control Deck (-24 deg) so all 5 illuminated buttons sit cleanly ON TOP with zero Z-fighting
        GameObject controlDeck = new GameObject("ControlDeckPivot");
        controlDeck.transform.SetParent(root.transform, false);
        controlDeck.transform.localPosition = new Vector3(0f, 0.715f, -0.315f);
        controlDeck.transform.localRotation = Quaternion.Euler(-24f, 0f, 0f);

        CreatePrimitiveShape(controlDeck.transform, PrimitiveType.Cube, "Slot_ControlConsoleHousing", new Vector3(0f, -0.052f, 0.04f), Vector3.zero, new Vector3(0.84f, 0.09f, 0.34f), matDarkSteel, true);
        CreatePrimitiveShape(controlDeck.transform, PrimitiveType.Cube, "Slot_ControlDeckPlate", new Vector3(0f, -0.003f, 0f), Vector3.zero, new Vector3(0.80f, 0.008f, 0.20f), matChrome, false);
        CreatePrimitiveShape(controlDeck.transform, PrimitiveType.Cylinder, "Slot_FrontArmrestBolster", new Vector3(0f, -0.012f, -0.125f), new Vector3(0f, 0f, 90f), new Vector3(0.046f, 0.42f, 0.046f), matLeather, false);

        // 5 Chunky Illuminated Push-Buttons strictly above deck surface & bezel (localY = +0.026, zero clipping!)
        controller.betMinButton = CreateSlotButtonCube(
            controlDeck.transform, "Btn_SlotMin", new Vector3(-0.305f, 0.026f, 0f), new Vector3(0.095f, 0.042f, 0.10f),
            matPlaque, new Color(0.24f, 0.38f, 0.62f, 1f),
            SlotMachineInteractiveElement.SlotActionType.BetMin, "Set Min Bet ($1)", "MIN\n$1", 0.24f, font, controller);

        controller.betDecreaseButton = CreateSlotButtonCube(
            controlDeck.transform, "Btn_SlotBetDown", new Vector3(-0.180f, 0.026f, 0f), new Vector3(0.115f, 0.042f, 0.10f),
            matGold, new Color(0.88f, 0.44f, 0.12f, 1f),
            SlotMachineInteractiveElement.SlotActionType.BetDecrease, "Decrease Bet (-)", "- BET", 0.25f, font, controller);

        controller.betIncreaseButton = CreateSlotButtonCube(
            controlDeck.transform, "Btn_SlotBetUp", new Vector3(-0.045f, 0.026f, 0f), new Vector3(0.115f, 0.042f, 0.10f),
            matGold, new Color(0.94f, 0.74f, 0.16f, 1f),
            SlotMachineInteractiveElement.SlotActionType.BetIncrease, "Increase Bet (+)", "+ BET", 0.25f, font, controller);

        controller.betMaxButton = CreateSlotButtonCube(
            controlDeck.transform, "Btn_SlotMax", new Vector3(0.085f, 0.026f, 0f), new Vector3(0.095f, 0.042f, 0.10f),
            matPlaque, new Color(0.62f, 0.26f, 0.80f, 1f),
            SlotMachineInteractiveElement.SlotActionType.BetMax, "Set Max Bet ($10,000 cap)", "MAX", 0.26f, font, controller);

        controller.spinButton = CreateSlotButtonCube(
            controlDeck.transform, "Btn_SlotSpin", new Vector3(0.255f, 0.028f, 0f), new Vector3(0.175f, 0.046f, 0.11f),
            matCabRed, new Color(0.18f, 0.80f, 0.36f, 1f),
            SlotMachineInteractiveElement.SlotActionType.SpinButton, "Spin Reels", "SPIN", 0.30f, font, controller);

        // 3. Eye-Level 3-Reel Housing, Mahogany Inlays & Polished Chrome Window Bezel (Y = 0.72..1.61)
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Slot_UpperCabinetBack", new Vector3(0f, 1.165f, 0.04f), Vector3.zero, new Vector3(0.80f, 0.89f, 0.44f), matCabRed, true);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Slot_UpperWoodInlayL", new Vector3(-0.408f, 1.15f, 0.02f), Vector3.zero, new Vector3(0.014f, 0.78f, 0.38f), matWood, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Slot_UpperWoodInlayR", new Vector3(0.408f, 1.15f, 0.02f), Vector3.zero, new Vector3(0.014f, 0.78f, 0.38f), matWood, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Slot_SideTrimL", new Vector3(-0.419f, 1.15f, -0.02f), Vector3.zero, new Vector3(0.012f, 0.82f, 0.24f), matGold, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Slot_SideTrimR", new Vector3(0.419f, 1.15f, -0.02f), Vector3.zero, new Vector3(0.012f, 0.82f, 0.24f), matGold, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Slot_ReelBayRecess", new Vector3(0f, 1.075f, -0.175f), Vector3.zero, new Vector3(0.66f, 0.32f, 0.08f), matDarkSteel, false);

        // Chrome Bezel Frame around the 3 Reels (extended back to -0.175 so frame meets upper cabinet flush)
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Slot_WindowBezel_Top", new Vector3(0f, 1.245f, -0.2325f), Vector3.zero, new Vector3(0.72f, 0.036f, 0.115f), matChrome, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Slot_WindowBezel_Bot", new Vector3(0f, 0.905f, -0.2325f), Vector3.zero, new Vector3(0.72f, 0.036f, 0.115f), matChrome, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Slot_WindowBezel_L", new Vector3(-0.342f, 1.075f, -0.2325f), Vector3.zero, new Vector3(0.038f, 0.304f, 0.115f), matChrome, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Slot_WindowBezel_R", new Vector3(0.342f, 1.075f, -0.2325f), Vector3.zero, new Vector3(0.038f, 0.304f, 0.115f), matChrome, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Slot_ReelDivider_1", new Vector3(-0.105f, 1.075f, -0.255f), Vector3.zero, new Vector3(0.014f, 0.300f, 0.025f), matChrome, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Slot_ReelDivider_2", new Vector3(0.105f, 1.075f, -0.255f), Vector3.zero, new Vector3(0.014f, 0.300f, 0.025f), matChrome, false);

        // Red & Gold Center Payline Pointers
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Slot_PaylineArrow_L", new Vector3(-0.322f, 1.075f, -0.285f), new Vector3(0f, 0f, 45f), new Vector3(0.026f, 0.026f, 0.016f), matKnobRed, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Slot_PaylineArrow_R", new Vector3(0.322f, 1.075f, -0.285f), new Vector3(0f, 0f, 45f), new Vector3(0.026f, 0.026f, 0.016f), matKnobRed, false);

        // 5-Lamp Win-Streak Indicator Bar along the top Chrome Window Bezel
        visuals.streakLampRenderers = new List<MeshRenderer>();
        for (int s = 0; s < 5; s++)
        {
            float sx = -0.24f + s * 0.12f;
            CreatePrimitiveShape(root.transform, PrimitiveType.Cylinder, $"Slot_StreakBezel_{s}",
                new Vector3(sx, 1.245f, -0.288f), new Vector3(90f, 0f, 0f), new Vector3(0.032f, 0.006f, 0.032f), matDarkSteel, false);
            GameObject lamp = CreatePrimitiveShape(root.transform, PrimitiveType.Sphere, $"StreakLamp_{s}",
                new Vector3(sx, 1.245f, -0.296f), Vector3.zero, new Vector3(0.022f, 0.022f, 0.014f), matDarkSteel, false);
            visuals.streakLampRenderers.Add(lamp.GetComponent<MeshRenderer>());
        }

        // 3 Rotating Horizontal Reel Drums
        float[] reelXs = { -0.21f, 0f, 0.21f };
        visuals.reelPivots = new Transform[3];
        for (int r = 0; r < 3; r++)
        {
            GameObject pivotGo = new GameObject($"ReelPivot_{r}");
            pivotGo.transform.SetParent(root.transform, false);
            pivotGo.transform.localPosition = new Vector3(reelXs[r], 1.075f, -0.155f);
            visuals.reelPivots[r] = pivotGo.transform;

            CreatePrimitiveShape(pivotGo.transform, PrimitiveType.Cylinder, $"ReelDrum_{r}", Vector3.zero, new Vector3(0f, 0f, 90f), new Vector3(0.228f, 0.078f, 0.228f), matReelPaper, false);
            CreatePrimitiveShape(pivotGo.transform, PrimitiveType.Cylinder, $"ReelRimL_{r}", new Vector3(-0.079f, 0f, 0f), new Vector3(0f, 0f, 90f), new Vector3(0.236f, 0.005f, 0.236f), matGold, false);
            CreatePrimitiveShape(pivotGo.transform, PrimitiveType.Cylinder, $"ReelRimR_{r}", new Vector3(0.079f, 0f, 0f), new Vector3(0f, 0f, 90f), new Vector3(0.236f, 0.005f, 0.236f), matGold, false);
        }

        // Digital LED Counter Strip right below Reel Window (Y = 0.845, seated back into cabinet at -0.175, 12mm clearance to texts)
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Slot_DigitalDisplayPanel", new Vector3(0f, 0.845f, -0.2175f), Vector3.zero, new Vector3(0.70f, 0.082f, 0.085f), matPlaque, false);
        visuals.balanceText = CreateTableTmpText(
            root.transform, "Text_SlotBalance", new Vector3(-0.225f, 0.845f, -0.272f), Vector3.zero,
            "BAL: $100", 0.27f, new Color(0.45f, 1.0f, 0.58f, 1f), new Vector2(0.24f, 0.07f), font);
        visuals.betText = CreateTableTmpText(
            root.transform, "Text_SlotBet", new Vector3(0.0f, 0.845f, -0.272f), Vector3.zero,
            "BET: $10", 0.27f, new Color(1.0f, 0.90f, 0.35f, 1f), new Vector2(0.22f, 0.07f), font);
        visuals.winText = CreateTableTmpText(
            root.transform, "Text_SlotWin", new Vector3(0.225f, 0.845f, -0.272f), Vector3.zero,
            "WIN: $0", 0.27f, new Color(1.0f, 0.86f, 0.36f, 1f), new Vector2(0.24f, 0.07f), font);

        // 4. Upper Retro 3D Pictogram Paytable Lightbox, Marquee Bulbs & Crown Beacon (Y = 1.28..1.78)
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Slot_MarqueeFrame", new Vector3(0f, 1.44f, -0.2075f), Vector3.zero, new Vector3(0.76f, 0.33f, 0.065f), matGold, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Slot_MarqueeBacking", new Vector3(0f, 1.44f, -0.246f), Vector3.zero, new Vector3(0.71f, 0.28f, 0.010f), matPlaque, false);

        visuals.marqueeTitleText = CreateTableTmpText(
            root.transform, "Text_SlotTitle", new Vector3(0f, 1.545f, -0.262f), Vector3.zero,
            "LUCKY 777", 0.36f, new Color(1.0f, 0.88f, 0.22f, 1f), new Vector2(0.68f, 0.07f), font);

        // 3D Pictograms + Multipliers directly in the Paytable Lightbox (clear of -0.251 backing front face)
        SlotSymbol[] rowTopSyms = { SlotSymbol.Seven, SlotSymbol.Bar, SlotSymbol.Bell };
        string[] rowTopLabels = { "14x JACKPOT", "8x", "6x" };
        float[] rowTopXs = { -0.22f, 0.02f, 0.22f };
        for (int i = 0; i < 3; i++)
        {
            GameObject pAnchor = new GameObject($"PaytableIcon_Top_{i}");
            pAnchor.transform.SetParent(root.transform, false);
            pAnchor.transform.localPosition = new Vector3(rowTopXs[i] - 0.04f, 1.472f, -0.261f);
            SlotMachineVisuals.CreateSymbolPictogram3D(pAnchor.transform, rowTopSyms[i], 0.56f, font, matCardWhite, visuals);
            CreateTableTmpText(
                root.transform, $"PaytableVal_Top_{i}",
                new Vector3(rowTopXs[i] + 0.032f, 1.472f, -0.262f), Vector3.zero,
                rowTopLabels[i], 0.19f,
                i == 0 ? new Color(1.0f, 0.88f, 0.25f, 1f) : Color.white,
                new Vector2(0.16f, 0.05f), font);
        }

        SlotSymbol[] rowBotSyms = { SlotSymbol.Star, SlotSymbol.Cherry };
        string[] rowBotLabels = { "4x", "3x" };
        float[] rowBotXs = { -0.22f, -0.02f };
        for (int i = 0; i < 2; i++)
        {
            GameObject pAnchor = new GameObject($"PaytableIcon_Bot_{i}");
            pAnchor.transform.SetParent(root.transform, false);
            pAnchor.transform.localPosition = new Vector3(rowBotXs[i] - 0.035f, 1.398f, -0.261f);
            SlotMachineVisuals.CreateSymbolPictogram3D(pAnchor.transform, rowBotSyms[i], 0.56f, font, matCardWhite, visuals);
            CreateTableTmpText(
                root.transform, $"PaytableVal_Bot_{i}",
                new Vector3(rowBotXs[i] + 0.015f, 1.398f, -0.262f), Vector3.zero,
                rowBotLabels[i], 0.20f, Color.white, new Vector2(0.12f, 0.05f), font);
        }

        visuals.paytableText = CreateTableTmpText(
            root.transform, "Text_SlotPaytable", new Vector3(0.20f, 1.398f, -0.262f), Vector3.zero,
            "PAIR 7/CHERRY: 2x",
            0.18f, new Color(0.85f, 0.94f, 1.0f, 1f), new Vector2(0.26f, 0.05f), font);

        visuals.statusText = CreateTableTmpText(
            root.transform, "Text_SlotStatus", new Vector3(0f, 1.326f, -0.262f), Vector3.zero,
            "PULL LEVER OR PRESS SPIN!", 0.21f, new Color(0.45f, 1.0f, 0.62f, 1f), new Vector2(0.68f, 0.055f), font);

        // Arched Chrome Crown Topper + 7 Marquee Bulbs + Central Jackpot Beacon Dome (extended back flush to +0.26)
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Slot_CrownBase", new Vector3(0f, 1.62f, -0.005f), Vector3.zero, new Vector3(0.82f, 0.055f, 0.53f), matChrome, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Slot_CrownArch", new Vector3(0f, 1.662f, -0.12f), Vector3.zero, new Vector3(0.56f, 0.042f, 0.28f), matGold, false);

        visuals.marqueeBulbRenderers = new List<MeshRenderer>();
        for (int b = 0; b < 7; b++)
        {
            float bx = -0.30f + b * 0.10f;
            GameObject bulb = CreatePrimitiveShape(root.transform, PrimitiveType.Sphere, $"Slot_MarqueeBulb_{b}", new Vector3(bx, 1.62f, -0.275f), Vector3.zero, new Vector3(0.036f, 0.036f, 0.036f), matBeacon, false);
            visuals.marqueeBulbRenderers.Add(bulb.GetComponent<MeshRenderer>());
        }

        CreatePrimitiveShape(root.transform, PrimitiveType.Cylinder, "Slot_BeaconPedestal", new Vector3(0f, 1.698f, -0.12f), Vector3.zero, new Vector3(0.11f, 0.03f, 0.11f), matChrome, false);
        GameObject beaconDome = CreatePrimitiveShape(root.transform, PrimitiveType.Sphere, "Slot_JackpotBeacon", new Vector3(0f, 1.758f, -0.12f), Vector3.zero, new Vector3(0.115f, 0.135f, 0.115f), matBeacon, false);
        visuals.jackpotBeaconRenderer = beaconDome.GetComponent<MeshRenderer>();

        // 5. Right-Side Classic One-Armed Bandit Lever Assembly (X = +0.43, Y = 0.96, Z = -0.02)
        CreatePrimitiveShape(root.transform, PrimitiveType.Cylinder, "Slot_LeverGearboxMount", new Vector3(0.415f, 0.96f, -0.02f), new Vector3(0f, 0f, 90f), new Vector3(0.15f, 0.032f, 0.15f), matChrome, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cylinder, "Slot_LeverHubRing", new Vector3(0.445f, 0.96f, -0.02f), new Vector3(0f, 0f, 90f), new Vector3(0.10f, 0.02f, 0.10f), matGold, false);

        GameObject leverPivotGo = new GameObject("LeverPivot");
        leverPivotGo.transform.SetParent(root.transform, false);
        leverPivotGo.transform.localPosition = new Vector3(0.465f, 0.96f, -0.02f);
        visuals.leverPivot = leverPivotGo.transform;

        CreatePrimitiveShape(leverPivotGo.transform, PrimitiveType.Cylinder, "Slot_LeverAxle", new Vector3(0.02f, 0f, 0f), new Vector3(0f, 0f, 90f), new Vector3(0.036f, 0.03f, 0.036f), matChrome, false);
        CreatePrimitiveShape(leverPivotGo.transform, PrimitiveType.Cylinder, "Slot_LeverShaft", new Vector3(0.055f, 0.19f, -0.02f), new Vector3(-7f, 0f, 0f), new Vector3(0.028f, 0.195f, 0.028f), matChrome, false);

        GameObject knobGo = CreatePrimitiveShape(leverPivotGo.transform, PrimitiveType.Sphere, "Slot_LeverKnob", new Vector3(0.055f, 0.39f, -0.045f), Vector3.zero, new Vector3(0.105f, 0.105f, 0.105f), matKnobRed, true);
        SphereCollider oldSphereCol = knobGo.GetComponent<SphereCollider>();
        if (oldSphereCol != null) Object.DestroyImmediate(oldSphereCol);
        BoxCollider leverCol = knobGo.AddComponent<BoxCollider>();
        leverCol.center = new Vector3(0f, -0.08f, 0f);
        leverCol.size = new Vector3(1.65f, 3.2f, 1.65f);

        InteractableObject leverIo = knobGo.AddComponent<InteractableObject>();
        leverIo.hoverText = "Pull Lever - Spin ($10)";

        SlotMachineInteractiveElement leverElem = knobGo.AddComponent<SlotMachineInteractiveElement>();
        leverElem.gameController = controller;
        leverElem.actionType = SlotMachineInteractiveElement.SlotActionType.PullLever;
        leverElem.activeHoverPrompt = "Pull Lever - Spin ($10)";
        leverElem.primaryRenderer = knobGo.GetComponent<MeshRenderer>();
        leverElem.activeColor = new Color(0.92f, 0.12f, 0.14f, 1f);
        leverElem.animatePositionAndScale = false;

        controller.balanceManager = sharedBalance;
        controller.visuals = visuals;
        controller.leverElement = leverElem;

        visuals.BuildReelDrumSymbolsIfNeeded();

        return root;
    }

    // =========================================================================
    // VINTAGE 3D PLINKO CABINET BUILDER (East Wall Beside Cube (5))
    // =========================================================================

    private static bool UpgradeExistingPlinkoMachineSetup(GameObject plinkoRoot, GameObject bjRoot)
    {
        if (plinkoRoot == null) return false;
        if (plinkoRoot.transform.Find("PlinkoSetup_V3") == null)
        {
            Vector3 savedPos = plinkoRoot.transform.position;
            Quaternion savedRot = plinkoRoot.transform.rotation;
            Object.DestroyImmediate(plinkoRoot);
            GameObject rebuilt = BuildPlinkoMachineSetup(bjRoot);
            if (rebuilt != null)
            {
                rebuilt.transform.position = savedPos;
                rebuilt.transform.rotation = savedRot;
            }
            return true;
        }

        PlinkoVisuals visuals = plinkoRoot.GetComponent<PlinkoVisuals>();
        if (visuals != null)
        {
            visuals.BuildBoardElementsIfNeeded();
        }
        return false;
    }

    private static GameObject BuildPlinkoMachineSetup(GameObject bjRoot)
    {
        TMP_FontAsset font = GetReadableCasinoFont(bjRoot);
        Material matCardWhite = LoadOrFindMaterial("BJ_CardBaseMat", bjRoot, null);
        Material matWood = LoadOrFindMaterial("BJ_TableWood", bjRoot, "TablePedestal");
        Material matGold = LoadOrCreateColoredMaterial("Slot_GoldBrass", matCardWhite, new Color(0.82f, 0.62f, 0.20f, 1f));
        Material matDarkSteel = LoadOrCreateColoredMaterial("Slot_DarkSteel", matCardWhite, new Color(0.10f, 0.11f, 0.14f, 1f));
        Material matLeather = LoadOrCreateColoredMaterial("Casino_LeatherBurgundy", matWood, new Color(0.26f, 0.055f, 0.065f, 1f));
        Material matPlaque = LoadOrCreateColoredMaterial("Casino_PlaqueDark", matWood, new Color(0.05f, 0.06f, 0.08f, 1f));
        Material matBoardFelt = LoadOrCreateColoredMaterial("Plinko_BoardFelt", matPlaque, new Color(0.06f, 0.08f, 0.11f, 1f));
        Material matCabRed = LoadOrCreateColoredMaterial("Slot_CabinetRed", matCardWhite, new Color(0.48f, 0.06f, 0.08f, 1f));
        Material matBtnMatte = LoadOrCreateColoredMaterial("Plinko_BtnMatte", matPlaque, new Color(0.22f, 0.24f, 0.28f, 1f));
        Material matBinMatte = LoadOrCreateColoredMaterial("Plinko_BinMatte", matPlaque, new Color(0.20f, 0.22f, 0.26f, 1f));

        EnforceMatteReadableMaterial(matPlaque);
        EnforceMatteReadableMaterial(matBoardFelt);
        EnforceMatteReadableMaterial(matBtnMatte);
        EnforceMatteReadableMaterial(matBinMatte);

        // Flush against East wall fixture (X = 5.49) to the right of Cube (5) (2nd grid from entrance at Z = 7.25)
        GameObject root = new GameObject("PlinkoMachineSetup");
        root.transform.position = new Vector3(5.30f, 4.52f, 7.25f);
        root.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
        root.transform.localScale = Vector3.one;

        GameObject plinkoVersionMarker = new GameObject("PlinkoSetup_V3");
        plinkoVersionMarker.transform.SetParent(root.transform, false);

        CreateAtmosphericSpotLight(
            root.transform, "PlinkoOverheadSpotLight",
            new Vector3(0f, 2.32f, -0.58f), new Vector3(56f, 0f, 0f),
            new Color(1.0f, 0.85f, 0.60f, 1f), 4.6f, 4.2f, 62f, 28f);

        BlackjackBalanceManager sharedBalance = null;
        if (bjRoot != null)
        {
            sharedBalance = bjRoot.GetComponent<BlackjackBalanceManager>();
        }
        if (sharedBalance == null)
        {
            sharedBalance = Object.FindFirstObjectByType<BlackjackBalanceManager>();
        }
        if (sharedBalance == null)
        {
            sharedBalance = root.AddComponent<BlackjackBalanceManager>();
        }

        PlinkoVisuals visuals = root.AddComponent<PlinkoVisuals>();
        PlinkoGameController controller = root.AddComponent<PlinkoGameController>();
        visuals.optionalFontAsset = font;
        visuals.pegBaseMaterial = matGold;
        visuals.binBaseMaterial = matBinMatte;
        visuals.ballMaterial = matGold;

        // 1. Continuous Floor-to-Crown Cabinet Chassis + Lower Pedestal & Ball Return Hopper (Y = 0.00..2.12, maxZ <= 0.18)
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Plinko_PlinthBase", new Vector3(0f, 0.04f, 0.00f), Vector3.zero, new Vector3(0.88f, 0.08f, 0.36f), matDarkSteel, true);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Plinko_LowerCabinet", new Vector3(0f, 0.48f, 0.02f), Vector3.zero, new Vector3(0.84f, 0.84f, 0.32f), matWood, true);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Plinko_SideWallL", new Vector3(-0.422f, 1.465f, 0.070f), Vector3.zero, new Vector3(0.044f, 1.21f, 0.220f), matWood, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Plinko_SideWallR", new Vector3(0.422f, 1.465f, 0.070f), Vector3.zero, new Vector3(0.044f, 1.21f, 0.220f), matWood, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Plinko_FullBackPanel", new Vector3(0f, 1.075f, 0.165f), Vector3.zero, new Vector3(0.86f, 1.99f, 0.030f), matWood, true);

        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Plinko_FrontKickplate", new Vector3(0f, 0.24f, -0.145f), Vector3.zero, new Vector3(0.64f, 0.34f, 0.020f), matDarkSteel, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Plinko_KickplateTrim", new Vector3(0f, 0.24f, -0.158f), Vector3.zero, new Vector3(0.66f, 0.020f, 0.008f), matGold, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Plinko_CornerPilasterL", new Vector3(-0.375f, 0.47f, -0.146f), Vector3.zero, new Vector3(0.032f, 0.78f, 0.026f), matGold, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Plinko_CornerPilasterR", new Vector3(0.375f, 0.47f, -0.146f), Vector3.zero, new Vector3(0.032f, 0.78f, 0.026f), matGold, false);

        // Front Corbel Support Brackets & Apron tying Control Deck into Lower Cabinet & Pegboard
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Plinko_DeckSupportL", new Vector3(-0.36f, 0.66f, -0.18f), new Vector3(26f, 0f, 0f), new Vector3(0.045f, 0.18f, 0.16f), matWood, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Plinko_DeckSupportR", new Vector3(0.36f, 0.66f, -0.18f), new Vector3(26f, 0f, 0f), new Vector3(0.045f, 0.18f, 0.16f), matWood, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Plinko_DeckApron", new Vector3(0f, 0.66f, -0.145f), Vector3.zero, new Vector3(0.76f, 0.18f, 0.04f), matDarkSteel, false);

        // Decorative Lower Ball Catch Hopper Tray
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Plinko_ReturnTrayFloor", new Vector3(0f, 0.45f, -0.20f), Vector3.zero, new Vector3(0.46f, 0.024f, 0.11f), matDarkSteel, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Plinko_ReturnTrayFront", new Vector3(0f, 0.482f, -0.248f), Vector3.zero, new Vector3(0.46f, 0.042f, 0.018f), matGold, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Plinko_ReturnTraySideL", new Vector3(-0.221f, 0.482f, -0.195f), Vector3.zero, new Vector3(0.018f, 0.042f, 0.092f), matGold, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Plinko_ReturnTraySideR", new Vector3(0.221f, 0.482f, -0.195f), Vector3.zero, new Vector3(0.018f, 0.042f, 0.092f), matGold, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Plinko_ReturnChuteArch", new Vector3(0f, 0.525f, -0.148f), Vector3.zero, new Vector3(0.18f, 0.075f, 0.024f), matDarkSteel, false);

        // 2. Forward-Tilted Ergonomic Control Deck (-22 deg) with 6 Interactive Push-Buttons (Y = 0.75)
        GameObject controlDeck = new GameObject("Plinko_ControlDeckPivot");
        controlDeck.transform.SetParent(root.transform, false);
        controlDeck.transform.localPosition = new Vector3(0f, 0.745f, -0.21f);
        controlDeck.transform.localRotation = Quaternion.Euler(-22f, 0f, 0f);

        CreatePrimitiveShape(controlDeck.transform, PrimitiveType.Cube, "Plinko_ControlHousing", new Vector3(0f, -0.046f, 0.03f), Vector3.zero, new Vector3(0.86f, 0.082f, 0.28f), matDarkSteel, true);
        CreatePrimitiveShape(controlDeck.transform, PrimitiveType.Cube, "Plinko_ControlDeckPlate", new Vector3(0f, -0.003f, 0f), Vector3.zero, new Vector3(0.82f, 0.008f, 0.175f), matPlaque, false);
        CreatePrimitiveShape(controlDeck.transform, PrimitiveType.Cylinder, "Plinko_FrontBolster", new Vector3(0f, -0.010f, -0.102f), new Vector3(0f, 0f, 90f), new Vector3(0.042f, 0.42f, 0.042f), matLeather, false);

        controller.betMinButton = CreatePlinkoButtonCube(
            controlDeck.transform, "Btn_PlinkoMin", new Vector3(-0.325f, 0.025f, 0f), new Vector3(0.092f, 0.040f, 0.095f),
            matBtnMatte, new Color(0.24f, 0.38f, 0.62f, 1f),
            PlinkoInteractiveElement.PlinkoActionType.BetMin, "Set Min Bet ($1)", "MIN\n$1", 0.22f, font, controller);

        controller.betDecreaseButton = CreatePlinkoButtonCube(
            controlDeck.transform, "Btn_PlinkoBetDown", new Vector3(-0.215f, 0.025f, 0f), new Vector3(0.096f, 0.040f, 0.095f),
            matBtnMatte, new Color(0.82f, 0.42f, 0.12f, 1f),
            PlinkoInteractiveElement.PlinkoActionType.BetDecrease, "Decrease Bet (-)", "- BET", 0.22f, font, controller);

        controller.betIncreaseButton = CreatePlinkoButtonCube(
            controlDeck.transform, "Btn_PlinkoBetUp", new Vector3(-0.102f, 0.025f, 0f), new Vector3(0.096f, 0.040f, 0.095f),
            matBtnMatte, new Color(0.90f, 0.70f, 0.16f, 1f),
            PlinkoInteractiveElement.PlinkoActionType.BetIncrease, "Increase Bet (+)", "+ BET", 0.22f, font, controller);

        controller.betMaxButton = CreatePlinkoButtonCube(
            controlDeck.transform, "Btn_PlinkoMax", new Vector3(0.008f, 0.025f, 0f), new Vector3(0.092f, 0.040f, 0.095f),
            matBtnMatte, new Color(0.56f, 0.24f, 0.74f, 1f),
            PlinkoInteractiveElement.PlinkoActionType.BetMax, "Set Max Bet ($10,000 cap)", "MAX", 0.23f, font, controller);

        controller.riskButton = CreatePlinkoButtonCube(
            controlDeck.transform, "Btn_PlinkoRisk", new Vector3(0.138f, 0.025f, 0f), new Vector3(0.118f, 0.040f, 0.095f),
            matBtnMatte, new Color(0.76f, 0.24f, 0.14f, 1f),
            PlinkoInteractiveElement.PlinkoActionType.CycleRisk, "Cycle Plinko Risk (LOW / MED / HIGH)", "RISK\nMED", 0.21f, font, controller);

        controller.dropButton = CreatePlinkoButtonCube(
            controlDeck.transform, "Btn_PlinkoDrop", new Vector3(0.298f, 0.027f, 0f), new Vector3(0.156f, 0.044f, 0.105f),
            matBtnMatte, new Color(0.14f, 0.72f, 0.34f, 1f),
            PlinkoInteractiveElement.PlinkoActionType.DropBall, "Drop Plinko Ball ($5)", "DROP", 0.27f, font, controller);

        // 3. Walnut & Dark Velvet Peg Board Housing + Top Dispenser Funnel (Y = 0.86..1.74)
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Plinko_BoardCabinetBack", new Vector3(0f, 1.30f, 0.115f), Vector3.zero, new Vector3(0.84f, 0.88f, 0.130f), matWood, true);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Plinko_BoardFeltBack", new Vector3(0f, 1.30f, 0.042f), Vector3.zero, new Vector3(0.74f, 0.78f, 0.014f), matBoardFelt, false);

        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Plinko_FrameLeft", new Vector3(-0.395f, 1.30f, 0.020f), Vector3.zero, new Vector3(0.050f, 0.86f, 0.064f), matWood, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Plinko_FrameRight", new Vector3(0.395f, 1.30f, 0.020f), Vector3.zero, new Vector3(0.050f, 0.86f, 0.064f), matWood, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Plinko_FrameBottom", new Vector3(0f, 0.892f, 0.020f), Vector3.zero, new Vector3(0.84f, 0.046f, 0.064f), matWood, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Plinko_FrameTop", new Vector3(0f, 1.708f, 0.020f), Vector3.zero, new Vector3(0.84f, 0.046f, 0.064f), matWood, false);

        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Plinko_BrassTrimLeft", new Vector3(-0.366f, 1.30f, 0.014f), Vector3.zero, new Vector3(0.008f, 0.77f, 0.028f), matGold, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Plinko_BrassTrimRight", new Vector3(0.366f, 1.30f, 0.014f), Vector3.zero, new Vector3(0.008f, 0.77f, 0.028f), matGold, false);

        // Angled Top Guide Rails Funneling Toward Row 0 Peg
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Plinko_GuideRailL", new Vector3(-0.225f, 1.545f, 0.024f), new Vector3(0f, 0f, -44f), new Vector3(0.30f, 0.020f, 0.036f), matWood, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Plinko_GuideRailR", new Vector3(0.225f, 1.545f, 0.024f), new Vector3(0f, 0f, 44f), new Vector3(0.30f, 0.020f, 0.036f), matWood, false);

        // Top Brass Dispenser Hopper over Center Peg (0,0)
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Plinko_DispenserHood", new Vector3(0f, 1.668f, 0.016f), Vector3.zero, new Vector3(0.115f, 0.038f, 0.044f), matGold, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cylinder, "Plinko_DispenserNozzle", new Vector3(0f, 1.644f, 0.018f), Vector3.zero, new Vector3(0.056f, 0.014f, 0.056f), matDarkSteel, false);

        // 4. Stepped Walnut & Brass Crown Marquee Header + Crisp HUD Display Plaque (Y = 1.72..2.12, maxZ <= 0.18)
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Plinko_MarqueeHousing", new Vector3(0f, 1.895f, 0.072f), Vector3.zero, new Vector3(0.86f, 0.35f, 0.216f), matWood, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Plinko_MarqueeGoldBorder", new Vector3(0f, 1.895f, -0.044f), Vector3.zero, new Vector3(0.82f, 0.29f, 0.016f), matGold, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Plinko_MarqueeBacking", new Vector3(0f, 1.895f, -0.056f), Vector3.zero, new Vector3(0.77f, 0.24f, 0.008f), matPlaque, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Plinko_CrownCornice", new Vector3(0f, 2.078f, 0.060f), Vector3.zero, new Vector3(0.90f, 0.038f, 0.24f), matGold, false);
        CreatePrimitiveShape(root.transform, PrimitiveType.Cube, "Plinko_CrownPeak", new Vector3(0f, 2.110f, 0.060f), Vector3.zero, new Vector3(0.56f, 0.028f, 0.18f), matCabRed, false);

        visuals.marqueeTitleText = CreateTableTmpText(
            root.transform, "Text_PlinkoTitle", new Vector3(0f, 1.972f, -0.070f), Vector3.zero,
            "PLINKO", 0.42f, new Color(1.0f, 0.88f, 0.24f, 1f), new Vector2(0.72f, 0.08f), font);

        visuals.statusText = CreateTableTmpText(
            root.transform, "Text_PlinkoStatus", new Vector3(0f, 1.912f, -0.070f), Vector3.zero,
            "SET BET & RISK - CLICK DROP BALL", 0.18f, new Color(0.48f, 1.0f, 0.64f, 1f), new Vector2(0.74f, 0.05f), font);

        visuals.balanceText = CreateTableTmpText(
            root.transform, "Text_PlinkoBalance", new Vector3(-0.245f, 1.848f, -0.070f), Vector3.zero,
            "BAL: $0.00", 0.21f, new Color(0.45f, 1.0f, 0.58f, 1f), new Vector2(0.24f, 0.055f), font);

        visuals.betText = CreateTableTmpText(
            root.transform, "Text_PlinkoBet", new Vector3(0.0f, 1.848f, -0.070f), Vector3.zero,
            "BET: $5", 0.21f, new Color(1.0f, 0.90f, 0.35f, 1f), new Vector2(0.22f, 0.055f), font);

        visuals.riskText = CreateTableTmpText(
            root.transform, "Text_PlinkoRisk", new Vector3(0.245f, 1.848f, -0.070f), Vector3.zero,
            "RISK: MED", 0.21f, new Color(0.84f, 0.92f, 1.0f, 1f), new Vector2(0.24f, 0.055f), font);

        visuals.lastPayoutText = CreateTableTmpText(
            root.transform, "Text_PlinkoLast", new Vector3(0f, 1.795f, -0.070f), Vector3.zero,
            "LAST: --", 0.18f, new Color(0.82f, 0.84f, 0.88f, 1f), new Vector2(0.72f, 0.045f), font);

        controller.balanceManager = sharedBalance;
        controller.visuals = visuals;

        visuals.BuildBoardElementsIfNeeded();
        visuals.RefreshRiskMultipliers(PlinkoRiskLevel.Medium);

        return root;
    }

    private static Light CreateAtmosphericSpotLight(
        Transform parent, string name, Vector3 localPos, Vector3 localEuler,
        Color color, float intensity, float range, float spotAngle, float innerSpotAngle)
    {
        GameObject lightGo = new GameObject(name);
        lightGo.transform.SetParent(parent, false);
        lightGo.transform.localPosition = localPos;
        lightGo.transform.localRotation = Quaternion.Euler(localEuler);

        Light lt = lightGo.AddComponent<Light>();
        lt.type = LightType.Spot;
        lt.color = color;
        lt.intensity = intensity;
        lt.range = range;
        lt.spotAngle = spotAngle;
        lt.innerSpotAngle = innerSpotAngle;
        lt.shadows = LightShadows.None;
        return lt;
    }

    private static void ConfigureSeatedZoomSettings(TableCameraZoomController zoom, Vector3 desiredZoomPos)
    {
        if (zoom == null) return;
        zoom.enableTableZoom = true;
        zoom.enableAutoZoomOnApproach = false;
        zoom.allowScrollWheelZoom = false;
        zoom.localZoomPosition = desiredZoomPos;
        zoom.zoomPitchAngle = 36f;
        zoom.zoomedFieldOfView = 60f;
        zoom.zoomedMaxHorizontalLook = 8f;
        zoom.zoomedMaxVerticalLook = 7f;
        zoom.maxSessionDistance = 3.2f;
    }

    private static bool EnsureSeatedZoomAnchor(Transform tableRoot, TableCameraZoomController zoom)
    {
        if (tableRoot == null || zoom == null) return false;
        bool createdOrMoved = false;
        Transform zoomAnchor = tableRoot.Find("CameraZoomAnchor");
        if (zoomAnchor == null)
        {
            GameObject anchorGo = new GameObject("CameraZoomAnchor");
            anchorGo.transform.SetParent(tableRoot, false);
            zoomAnchor = anchorGo.transform;
            createdOrMoved = true;
        }

        SmoothCameraFollow sc = Object.FindFirstObjectByType<SmoothCameraFollow>();
        Vector3 followOffset = sc != null ? sc.offset : Vector3.zero;
        Vector3 targetWorldPos = tableRoot.TransformPoint(zoom.localZoomPosition) - followOffset;
        Quaternion targetWorldRot = tableRoot.rotation * Quaternion.Euler(zoom.zoomPitchAngle, 0f, 0f);

        if (Vector3.Distance(zoomAnchor.position, targetWorldPos) > 0.005f || Quaternion.Angle(zoomAnchor.rotation, targetWorldRot) > 0.25f)
        {
            zoomAnchor.position = targetWorldPos;
            zoomAnchor.rotation = targetWorldRot;
            createdOrMoved = true;
        }
        zoomAnchor.localScale = Vector3.one;
        zoom.zoomAnchor = zoomAnchor;
        return createdOrMoved;
    }

    private static void SetChildTransform(Transform root, string childName, Vector3 localPos, Vector3 localScale)
    {
        Transform t = root != null ? root.Find(childName) : null;
        if (t == null) return;
        t.localPosition = localPos;
        t.localScale = localScale;
    }

    private static void SetChildPositionOnly(Transform root, string childName, Vector3 localPos)
    {
        Transform t = root != null ? root.Find(childName) : null;
        if (t == null) return;
        t.localPosition = localPos;
    }

    private static Vector3 ComputePlaqueTextPos(Vector3 plaquePos, Vector3 plaqueEuler, Vector2 localXYOffset)
    {
        // Backing front face is at local Z = +0.007; placing text at local Z = -0.004 guarantees 11mm clearance along the plaque normal.
        return plaquePos + Quaternion.Euler(plaqueEuler) * new Vector3(localXYOffset.x, localXYOffset.y, -0.004f);
    }

    private static void CreateTextPlaque(
        Transform parent, string name, Vector3 localPos, Vector3 localEuler, Vector2 sizeXY,
        Material darkPlaqueMat, Material goldTrimMat)
    {
        GameObject holder = new GameObject(name);
        holder.transform.SetParent(parent, false);
        holder.transform.localPosition = localPos;
        holder.transform.localRotation = Quaternion.Euler(localEuler);

        CreatePrimitiveShape(holder.transform, PrimitiveType.Cube, "Backing", new Vector3(0f, 0f, 0.012f), Vector3.zero, new Vector3(sizeXY.x, sizeXY.y, 0.010f), darkPlaqueMat, false);
        CreatePrimitiveShape(holder.transform, PrimitiveType.Cube, "GoldBorder", new Vector3(0f, 0f, 0.022f), Vector3.zero, new Vector3(sizeXY.x + 0.020f, sizeXY.y + 0.020f, 0.008f), goldTrimMat, false);
    }

    private static SlotMachineInteractiveElement CreateSlotButtonCube(
        Transform deckParent, string name, Vector3 localPos, Vector3 localScale,
        Material mat, Color activeColor, SlotMachineInteractiveElement.SlotActionType actionType,
        string hoverPrompt, string labelStr, float fontSize, TMP_FontAsset font, SlotMachineGameController controller)
    {
        // Dark steel bezel collar strictly below button top (top y = +0.012 < button top +0.047)
        CreatePrimitiveShape(deckParent, PrimitiveType.Cube, $"{name}_Bezel",
            new Vector3(localPos.x, 0.007f, localPos.z), Vector3.zero,
            new Vector3(localScale.x + 0.016f, 0.010f, localScale.z + 0.016f),
            LoadOrCreateColoredMaterial("Slot_DarkSteel", mat, new Color(0.10f, 0.11f, 0.14f, 1f)), false);

        GameObject go = CreatePrimitiveShape(deckParent, PrimitiveType.Cube, name, localPos, Vector3.zero, localScale, mat, true);

        InteractableObject io = go.AddComponent<InteractableObject>();
        io.hoverText = hoverPrompt;

        TMP_Text labelTmp = CreateTableTmpText(
            deckParent, $"{name}_Label",
            new Vector3(localPos.x, localPos.y + localScale.y * 0.5f + 0.006f, localPos.z),
            new Vector3(90f, 0f, 0f),
            labelStr, fontSize, Color.white, new Vector2(0.24f, 0.16f), font);

        SlotMachineInteractiveElement sie = go.AddComponent<SlotMachineInteractiveElement>();
        sie.gameController = controller;
        sie.actionType = actionType;
        sie.activeHoverPrompt = hoverPrompt;
        sie.labelText = labelTmp;
        sie.primaryRenderer = go.GetComponent<MeshRenderer>();
        sie.activeColor = activeColor;
        sie.EnsureUniformLabelHierarchyAndCaptureState();
        return sie;
    }

    private static PlinkoInteractiveElement CreatePlinkoButtonCube(
        Transform deckParent, string name, Vector3 localPos, Vector3 localScale,
        Material mat, Color activeColor, PlinkoInteractiveElement.PlinkoActionType actionType,
        string hoverPrompt, string labelStr, float fontSize, TMP_FontAsset font, PlinkoGameController controller)
    {
        CreatePrimitiveShape(deckParent, PrimitiveType.Cube, $"{name}_Bezel",
            new Vector3(localPos.x, 0.007f, localPos.z), Vector3.zero,
            new Vector3(localScale.x + 0.014f, 0.010f, localScale.z + 0.014f),
            LoadOrCreateColoredMaterial("Slot_DarkSteel", mat, new Color(0.10f, 0.11f, 0.14f, 1f)), false);

        GameObject go = CreatePrimitiveShape(deckParent, PrimitiveType.Cube, name, localPos, Vector3.zero, localScale, mat, true);

        InteractableObject io = go.AddComponent<InteractableObject>();
        io.hoverText = hoverPrompt;

        TMP_Text labelTmp = CreateTableTmpText(
            deckParent, $"{name}_Label",
            new Vector3(localPos.x, localPos.y + localScale.y * 0.5f + 0.006f, localPos.z),
            new Vector3(90f, 0f, 0f),
            labelStr, fontSize, Color.white, new Vector2(0.22f, 0.15f), font);

        PlinkoInteractiveElement pie = go.AddComponent<PlinkoInteractiveElement>();
        pie.gameController = controller;
        pie.actionType = actionType;
        pie.activeHoverPrompt = hoverPrompt;
        pie.labelText = labelTmp;
        pie.primaryRenderer = go.GetComponent<MeshRenderer>();
        pie.activeColor = activeColor;
        pie.EnsureUniformLabelHierarchyAndCaptureState();
        return pie;
    }

    private static GameObject CreatePrimitiveShape(
        Transform parent, PrimitiveType shapeType, string name, Vector3 localPos,
        Vector3 localEuler, Vector3 localScale, Material mat, bool keepCollider)
    {
        GameObject go = GameObject.CreatePrimitive(shapeType);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.Euler(localEuler);
        go.transform.localScale = localScale;

        if (!keepCollider)
        {
            Collider col = go.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);
        }

        MeshRenderer mr = go.GetComponent<MeshRenderer>();
        if (mr != null && mat != null)
        {
            mr.sharedMaterial = mat;
        }
        return go;
    }

    private static GameObject CreateStaticCube(Transform parent, string name, Vector3 localPos, Vector3 localScale, Material mat, bool keepCollider)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = localScale;

        if (!keepCollider)
        {
            Collider col = go.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);
        }

        MeshRenderer mr = go.GetComponent<MeshRenderer>();
        if (mr != null && mat != null)
        {
            mr.sharedMaterial = mat;
        }
        return go;
    }

    private static TMP_Text CreateTableTmpText(
        Transform parent, string name, Vector3 localPos, Vector3 localEuler,
        string text, float fontSize, Color color, Vector2 rectSize, TMP_FontAsset font)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.localPosition = localPos;
        rt.localRotation = Quaternion.Euler(localEuler);
        rt.localScale = Vector3.one;
        rt.sizeDelta = rectSize;

        TextMeshPro tmp = go.AddComponent<TextMeshPro>();
        if (font != null) tmp.font = font;
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.fontStyle = FontStyles.Bold;
        tmp.characterSpacing = 1.4f;
        tmp.color = color;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.overflowMode = TextOverflowModes.Overflow;
        return tmp;
    }

    private static BlackjackInteractiveElement CreateBlackjackInteractiveCube(
        Transform tableRoot, string name, Vector3 localPos, Vector3 localScale,
        Material mat, Color activeColor, BlackjackInteractiveElement.ElementActionType actionType,
        float chipDenom, string hoverPrompt, string labelStr, float fontSize,
        TMP_FontAsset font, BlackjackGameController controller)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(tableRoot, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = localScale;

        MeshRenderer mr = go.GetComponent<MeshRenderer>();
        if (mr != null && mat != null) mr.sharedMaterial = mat;

        InteractableObject io = go.AddComponent<InteractableObject>();
        io.hoverText = hoverPrompt;

        Vector3 labelPos = localPos + new Vector3(0f, localScale.y * 0.5f + 0.009f, 0f);
        TMP_Text labelTmp = CreateTableTmpText(
            tableRoot, $"{name}_Label", labelPos, new Vector3(86f, 0f, 0f),
            labelStr, fontSize, Color.white, new Vector2(0.45f, 0.25f), font);

        BlackjackInteractiveElement bie = go.AddComponent<BlackjackInteractiveElement>();
        bie.gameController = controller;
        bie.actionType = actionType;
        bie.chipDenomination = chipDenom;
        bie.activeHoverPrompt = hoverPrompt;
        bie.labelText = labelTmp;
        bie.primaryRenderer = mr;
        bie.activeColor = activeColor;
        bie.EnsureUniformLabelHierarchyAndCaptureState();
        return bie;
    }

    private static RouletteInteractiveElement CreateRouletteInteractiveCube(
        Transform tableRoot, string name, Vector3 localPos, Vector3 localScale,
        Material mat, Color activeColor, RouletteInteractiveElement.RouletteActionType actionType,
        float chipDenom, RouletteBetType betType, int betNumber,
        string hoverPrompt, string labelStr, float fontSize, Color labelColor,
        TMP_FontAsset font, RouletteGameController controller)
    {
        return CreateRouletteInteractiveShape(
            tableRoot, PrimitiveType.Cube, name, localPos, localScale, mat, activeColor,
            actionType, chipDenom, betType, betNumber, hoverPrompt, labelStr, fontSize, 90f, labelColor, font, controller);
    }

    private static RouletteInteractiveElement CreateRouletteInteractiveShape(
        Transform parent, PrimitiveType shapeType, string name, Vector3 localPos, Vector3 localScale,
        Material mat, Color activeColor, RouletteInteractiveElement.RouletteActionType actionType,
        float chipDenom, RouletteBetType betType, int betNumber,
        string hoverPrompt, string labelStr, float fontSize, float labelPitchDeg, Color labelColor,
        TMP_FontAsset font, RouletteGameController controller)
    {
        GameObject go = GameObject.CreatePrimitive(shapeType);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = localScale;

        if (shapeType == PrimitiveType.Cylinder)
        {
            Collider oldCol = go.GetComponent<Collider>();
            if (oldCol != null) Object.DestroyImmediate(oldCol);
            BoxCollider boxCol = go.AddComponent<BoxCollider>();
            boxCol.size = new Vector3(1.05f, 1.35f, 1.05f);
        }

        MeshRenderer mr = go.GetComponent<MeshRenderer>();
        if (mr != null && mat != null) mr.sharedMaterial = mat;

        InteractableObject io = go.AddComponent<InteractableObject>();
        io.hoverText = hoverPrompt;

        float halfHeight = shapeType == PrimitiveType.Cylinder ? localScale.y : localScale.y * 0.5f;
        Vector3 labelPos = localPos + new Vector3(0f, halfHeight + 0.008f, 0f);
        TMP_Text labelTmp = CreateTableTmpText(
            parent, $"{name}_Label", labelPos, new Vector3(labelPitchDeg, 0f, 0f),
            labelStr, fontSize, labelColor, new Vector2(0.35f, 0.20f), font);

        RouletteInteractiveElement rie = go.AddComponent<RouletteInteractiveElement>();
        rie.gameController = controller;
        rie.actionType = actionType;
        rie.chipDenomination = chipDenom;
        rie.betType = betType;
        rie.betNumber = betNumber;
        rie.activeHoverPrompt = hoverPrompt;
        rie.labelText = labelTmp;
        rie.primaryRenderer = mr;
        rie.activeColor = activeColor;
        return rie;
    }

    private static TMP_FontAsset GetReadableCasinoFont(GameObject bjRoot)
    {
#if UNITY_EDITOR
        TMP_FontAsset libEdFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/AssetSlop/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");
        if (libEdFont != null) return libEdFont;
#endif
        TMP_FontAsset libResFont = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
        if (libResFont != null) return libResFont;

        if (bjRoot != null)
        {
            BlackjackTableVisuals vis = bjRoot.GetComponent<BlackjackTableVisuals>();
            if (vis != null && vis.optionalFontAsset != null) return vis.optionalFontAsset;
            TMP_Text anyTmp = bjRoot.GetComponentInChildren<TMP_Text>(true);
            if (anyTmp != null && anyTmp.font != null) return anyTmp.font;
        }
        return null;
    }

    private static Material LoadOrFindMaterial(string matName, GameObject bjRoot, string fallbackChildName)
    {
#if UNITY_EDITOR
        Material edMat = AssetDatabase.LoadAssetAtPath<Material>($"Assets/Barni/Materials/{matName}.mat");
        if (edMat != null) return edMat;
#endif
        if (bjRoot != null && !string.IsNullOrEmpty(fallbackChildName))
        {
            Transform child = bjRoot.transform.Find(fallbackChildName);
            if (child != null)
            {
                MeshRenderer mr = child.GetComponent<MeshRenderer>();
                if (mr != null && mr.sharedMaterial != null) return mr.sharedMaterial;
            }
        }
        if (bjRoot != null)
        {
            BlackjackTableVisuals vis = bjRoot.GetComponent<BlackjackTableVisuals>();
            if (vis != null && vis.baseCubeMaterial != null) return vis.baseCubeMaterial;
        }
        return null;
    }

    private static Material LoadOrCreateColoredMaterial(string matName, Material templateMat, Color col)
    {
#if UNITY_EDITOR
        Material edMat = AssetDatabase.LoadAssetAtPath<Material>($"Assets/Barni/Materials/{matName}.mat");
        if (edMat != null) return edMat;
#endif
        Material runtimeMat = null;
        if (templateMat != null)
        {
            runtimeMat = new Material(templateMat);
        }
        else
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Lit");
            if (sh == null) sh = Shader.Find("Standard");
            if (sh != null) runtimeMat = new Material(sh);
        }

        if (runtimeMat != null)
        {
            runtimeMat.color = col;
            if (runtimeMat.HasProperty("_BaseColor")) runtimeMat.SetColor("_BaseColor", col);
        }
        return runtimeMat;
    }

    private static void EnforceMatteReadableMaterial(Material mat)
    {
        if (mat == null) return;
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.05f);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
        if (mat.HasProperty("_SpecularHighlights")) mat.SetFloat("_SpecularHighlights", 0f);
        if (mat.HasProperty("_EnvironmentReflections")) mat.SetFloat("_EnvironmentReflections", 0f);
        if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", Color.black);
        mat.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
        mat.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
    }

    // =========================================================================
    // BLEAK DIVE-BAR ATMOSPHERE DECOR (V1) & TABLE RAIL PROPS
    // =========================================================================

    private static bool EnsureCasinoAtmosphereDecor(GameObject bjRoot)
    {
        GameObject existing = GameObject.Find("CasinoAtmosphereDecor");
        if (existing != null && existing.transform.Find("CasinoAtmosphereDecor_V1") != null)
        {
            return false;
        }
        if (existing != null)
        {
            Object.DestroyImmediate(existing);
        }

        TMP_FontAsset font = GetReadableCasinoFont(bjRoot);
        Material matCardWhite = LoadOrFindMaterial("BJ_CardBaseMat", bjRoot, null);
        Material matWood = LoadOrFindMaterial("BJ_TableWood", bjRoot, "TablePedestal");
        Material matGold = LoadOrFindMaterial("BJ_GoldTrimMat", bjRoot, "DealerCardZoneTrim");
        Material matPlaque = LoadOrCreateColoredMaterial("Casino_PlaqueDark", matWood, new Color(0.05f, 0.06f, 0.08f, 1f));
        EnforceMatteReadableMaterial(matPlaque);
        Material matLeather = LoadOrCreateColoredMaterial("Casino_LeatherBurgundy", matWood, new Color(0.26f, 0.055f, 0.065f, 1f));
        Material matRustIron = LoadOrCreateColoredMaterial("Atmosphere_RustIron", matCardWhite, new Color(0.13f, 0.10f, 0.09f, 1f));
        EnforceMatteReadableMaterial(matRustIron);
        Material matTubeGlow = LoadOrCreateColoredMaterial("Atmosphere_FlickerTube", matGold, new Color(0.96f, 0.80f, 0.36f, 1f));
        Material matBottleGreen = LoadOrCreateColoredMaterial("Atmosphere_BottleOlive", matCardWhite, new Color(0.10f, 0.24f, 0.11f, 1f));

        GameObject root = new GameObject("CasinoAtmosphereDecor");
        root.transform.position = Vector3.zero;
        root.transform.rotation = Quaternion.identity;
        root.transform.localScale = Vector3.one;

        GameObject marker = new GameObject("CasinoAtmosphereDecor_V1");
        marker.transform.SetParent(root.transform, false);

        // 1. Standing Rusted-Iron Gantry Sign behind the Slot Machine ("HOUSE ALWAYS WINS")
        GameObject gantry = new GameObject("GantrySign_HouseAlwaysWins");
        gantry.transform.SetParent(root.transform, false);
        gantry.transform.position = new Vector3(-0.50f, 4.52f, 11.25f);

        CreatePrimitiveShape(gantry.transform, PrimitiveType.Cube, "GantryPost_L", new Vector3(-0.66f, 1.15f, 0f), Vector3.zero, new Vector3(0.048f, 2.30f, 0.048f), matRustIron, false);
        CreatePrimitiveShape(gantry.transform, PrimitiveType.Cube, "GantryPost_R", new Vector3(0.66f, 1.15f, 0f), Vector3.zero, new Vector3(0.048f, 2.30f, 0.048f), matRustIron, false);
        CreatePrimitiveShape(gantry.transform, PrimitiveType.Cube, "SignFrame", new Vector3(0f, 2.18f, 0f), new Vector3(0f, 0f, -1.2f), new Vector3(1.52f, 0.32f, 0.045f), matRustIron, false);
        CreatePrimitiveShape(gantry.transform, PrimitiveType.Cube, "SignFaceBacking", new Vector3(0f, 2.18f, -0.025f), new Vector3(0f, 0f, -1.2f), new Vector3(1.44f, 0.25f, 0.012f), matPlaque, false);

        CreateTableTmpText(
            gantry.transform, "SignTitle", new Vector3(0f, 2.215f, -0.036f), new Vector3(0f, 0f, -1.2f),
            "HOUSE ALWAYS WINS", 0.42f, new Color(0.95f, 0.80f, 0.38f, 1f), new Vector2(1.40f, 0.14f), font);
        CreateTableTmpText(
            gantry.transform, "SignSubtext", new Vector3(0f, 2.105f, -0.036f), new Vector3(0f, 0f, -1.2f),
            "NO CREDIT  •  NO REFUNDS  •  NO WAY OUT", 0.18f, new Color(0.70f, 0.72f, 0.74f, 1f), new Vector2(1.40f, 0.08f), font);

        // Cracked fluorescent bar + existing LightFlicker component for eerie buzzing atmosphere
        CreatePrimitiveShape(gantry.transform, PrimitiveType.Cube, "BuzzingTube", new Vector3(0f, 1.99f, -0.015f), new Vector3(0f, 0f, -2.5f), new Vector3(1.12f, 0.024f, 0.024f), matTubeGlow, false);
        GameObject flickerLightGo = new GameObject("SignFlickerLight");
        flickerLightGo.transform.SetParent(gantry.transform, false);
        flickerLightGo.transform.localPosition = new Vector3(0f, 1.96f, -0.14f);
        Light flickerLight = flickerLightGo.AddComponent<Light>();
        flickerLight.type = LightType.Point;
        flickerLight.color = new Color(0.95f, 0.80f, 0.45f, 1f);
        flickerLight.intensity = 1.6f;
        flickerLight.range = 2.4f;
        flickerLight.shadows = LightShadows.None;
        LightFlicker lf = flickerLightGo.AddComponent<LightFlicker>();
        lf.lightSource = flickerLight;
        lf.flickerRate = 6.5f;
        lf.intensity = 0.55f;

        // 2. Crooked Weathered Chalkboard Easel between Roulette and Slot Machine
        GameObject easel = new GameObject("HouseRulesEasel");
        easel.transform.SetParent(root.transform, false);
        easel.transform.position = new Vector3(-1.55f, 4.52f, 10.95f);
        easel.transform.rotation = Quaternion.Euler(0f, 8f, -2.5f);

        CreatePrimitiveShape(easel.transform, PrimitiveType.Cube, "EaselLeg_L", new Vector3(-0.22f, 0.55f, 0.02f), new Vector3(7f, 0f, 0f), new Vector3(0.035f, 1.12f, 0.035f), matWood, false);
        CreatePrimitiveShape(easel.transform, PrimitiveType.Cube, "EaselLeg_R", new Vector3(0.22f, 0.55f, 0.02f), new Vector3(7f, 0f, 0f), new Vector3(0.035f, 1.12f, 0.035f), matWood, false);
        CreatePrimitiveShape(easel.transform, PrimitiveType.Cube, "EaselBackLeg", new Vector3(0f, 0.52f, 0.22f), new Vector3(-18f, 0f, 0f), new Vector3(0.032f, 1.08f, 0.032f), matWood, false);
        CreatePrimitiveShape(easel.transform, PrimitiveType.Cube, "ChalkboardFrame", new Vector3(0f, 0.88f, -0.01f), new Vector3(7f, 0f, 0f), new Vector3(0.56f, 0.66f, 0.028f), matWood, false);
        CreatePrimitiveShape(easel.transform, PrimitiveType.Cube, "ChalkboardSlate", new Vector3(0f, 0.88f, -0.024f), new Vector3(7f, 0f, 0f), new Vector3(0.50f, 0.60f, 0.010f), matPlaque, false);
        CreateTableTmpText(
            easel.transform, "ChalkboardText", new Vector3(0f, 0.89f, -0.036f), new Vector3(7f, 0f, 0f),
            "HOUSE RULES\n\n1. CASH ONLY\n2. NO CRYING\n3. PAY UP", 0.25f, new Color(0.84f, 0.83f, 0.78f, 1f), new Vector2(0.48f, 0.56f), font);

        // 3. Lonely & Tipped-Over Barstools + Empty Glass Bottles
        CreateTableProp_Barstool(root.transform, "Barstool_LeftLonely", new Vector3(-3.90f, 4.52f, 10.75f), new Vector3(0f, 18f, 0f), matWood, matLeather, matGold);
        CreateTableProp_Barstool(root.transform, "Barstool_TippedOver", new Vector3(3.55f, 4.68f, 11.10f), new Vector3(0f, -25f, 84f), matWood, matLeather, matGold);

        CreateTableProp_EmptyBottle(root.transform, "EmptyBottle_Upright", new Vector3(-1.05f, 4.52f, 10.72f), Vector3.zero, matBottleGreen, matGold);
        CreateTableProp_EmptyBottle(root.transform, "EmptyBottle_Tipped", new Vector3(-0.92f, 4.552f, 10.64f), new Vector3(88f, 34f, 0f), matBottleGreen, matGold);

        // 4. Subtle Drifting Dive-Bar Dust Motes
        GameObject dustGo = new GameObject("DiveBarDustMotes");
        dustGo.transform.SetParent(root.transform, false);
        dustGo.transform.position = new Vector3(-0.50f, 6.25f, 10.65f);
        ParticleSystem ps = dustGo.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = true;
        main.startLifetime = 6.0f;
        main.startSpeed = 0.04f;
        main.startSize = 0.022f;
        main.maxParticles = 24;
        main.startColor = new Color(0.92f, 0.86f, 0.72f, 0.16f);
        main.gravityModifier = -0.004f;

        var emission = ps.emission;
        emission.rateOverTime = 4f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(5.2f, 1.4f, 1.4f);

        ParticleSystemRenderer psr = dustGo.GetComponent<ParticleSystemRenderer>();
        if (psr != null)
        {
            Shader pShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (pShader == null) pShader = Shader.Find("Sprites/Default");
            if (pShader != null)
            {
                Material dustMat = new Material(pShader);
                dustMat.color = new Color(0.92f, 0.86f, 0.72f, 0.22f);
                psr.sharedMaterial = dustMat;
            }
        }

        return true;
    }

    private static void CreateTableProp_Ashtray(Transform parent, Vector3 localPos, Material brassMat, Material darkAshMat)
    {
        GameObject tray = new GameObject("Prop_Ashtray");
        tray.transform.SetParent(parent, false);
        tray.transform.localPosition = localPos;
        CreatePrimitiveShape(tray.transform, PrimitiveType.Cylinder, "Rim", new Vector3(0f, 0.008f, 0f), Vector3.zero, new Vector3(0.068f, 0.008f, 0.068f), brassMat, false);
        CreatePrimitiveShape(tray.transform, PrimitiveType.Cylinder, "AshBed", new Vector3(0f, 0.013f, 0f), Vector3.zero, new Vector3(0.052f, 0.004f, 0.052f), darkAshMat, false);
        CreatePrimitiveShape(tray.transform, PrimitiveType.Cylinder, "Cigarette", new Vector3(0.012f, 0.019f, -0.006f), new Vector3(76f, 28f, 0f), new Vector3(0.006f, 0.024f, 0.006f), LoadOrFindMaterial("BJ_CardBaseMat", null, null), false);
        CreatePrimitiveShape(tray.transform, PrimitiveType.Sphere, "EmberTip", new Vector3(0.001f, 0.015f, 0.016f), Vector3.zero, new Vector3(0.007f, 0.007f, 0.007f), LoadOrCreateColoredMaterial("Atmosphere_EmberRed", darkAshMat, new Color(0.95f, 0.25f, 0.05f, 1f)), false);
    }

    private static void CreateTableProp_WhiskeyGlass(Transform parent, Vector3 localPos, Material darkTemplate)
    {
        Material glassMat = LoadOrCreateColoredMaterial("Atmosphere_SmokeGlass", darkTemplate, new Color(0.55f, 0.58f, 0.62f, 1f));
        Material amberMat = LoadOrCreateColoredMaterial("Atmosphere_AmberWhiskey", darkTemplate, new Color(0.72f, 0.34f, 0.06f, 1f));
        GameObject glass = new GameObject("Prop_WhiskeyGlass");
        glass.transform.SetParent(parent, false);
        glass.transform.localPosition = localPos;
        CreatePrimitiveShape(glass.transform, PrimitiveType.Cylinder, "GlassBase", new Vector3(0f, 0.005f, 0f), Vector3.zero, new Vector3(0.052f, 0.005f, 0.052f), glassMat, false);
        CreatePrimitiveShape(glass.transform, PrimitiveType.Cylinder, "WhiskeyFill", new Vector3(0f, 0.022f, 0f), Vector3.zero, new Vector3(0.044f, 0.015f, 0.044f), amberMat, false);
        CreatePrimitiveShape(glass.transform, PrimitiveType.Cylinder, "GlassTopRim", new Vector3(0f, 0.046f, 0f), Vector3.zero, new Vector3(0.050f, 0.004f, 0.050f), glassMat, false);
    }

    private static void CreateTableProp_ShotGlass(Transform parent, Vector3 localPos, Material darkTemplate)
    {
        Material glassMat = LoadOrCreateColoredMaterial("Atmosphere_SmokeGlass", darkTemplate, new Color(0.55f, 0.58f, 0.62f, 1f));
        CreatePrimitiveShape(parent, PrimitiveType.Cylinder, "Prop_TippedShotGlass", localPos, new Vector3(84f, -35f, 0f), new Vector3(0.032f, 0.024f, 0.032f), glassMat, false);
    }

    private static void CreateTableProp_Barstool(Transform parent, string name, Vector3 worldPos, Vector3 eulerDeg, Material woodMat, Material leatherMat, Material brassMat)
    {
        GameObject stool = new GameObject(name);
        stool.transform.SetParent(parent, false);
        stool.transform.position = worldPos;
        stool.transform.rotation = Quaternion.Euler(eulerDeg);
        CreatePrimitiveShape(stool.transform, PrimitiveType.Cylinder, "CenterPost", new Vector3(0f, 0.34f, 0f), Vector3.zero, new Vector3(0.055f, 0.34f, 0.055f), woodMat, false);
        CreatePrimitiveShape(stool.transform, PrimitiveType.Cylinder, "BaseFoot", new Vector3(0f, 0.025f, 0f), Vector3.zero, new Vector3(0.36f, 0.025f, 0.36f), woodMat, false);
        CreatePrimitiveShape(stool.transform, PrimitiveType.Cylinder, "FootRing", new Vector3(0f, 0.20f, 0f), Vector3.zero, new Vector3(0.28f, 0.012f, 0.28f), brassMat, false);
        CreatePrimitiveShape(stool.transform, PrimitiveType.Cylinder, "SeatCushion", new Vector3(0f, 0.68f, 0f), Vector3.zero, new Vector3(0.34f, 0.042f, 0.34f), leatherMat, false);
    }

    private static void CreateTableProp_EmptyBottle(Transform parent, string name, Vector3 worldPos, Vector3 eulerDeg, Material bottleMat, Material corkMat)
    {
        GameObject bottle = new GameObject(name);
        bottle.transform.SetParent(parent, false);
        bottle.transform.position = worldPos;
        bottle.transform.rotation = Quaternion.Euler(eulerDeg);
        CreatePrimitiveShape(bottle.transform, PrimitiveType.Cylinder, "Body", new Vector3(0f, 0.095f, 0f), Vector3.zero, new Vector3(0.072f, 0.095f, 0.072f), bottleMat, false);
        CreatePrimitiveShape(bottle.transform, PrimitiveType.Cylinder, "Neck", new Vector3(0f, 0.215f, 0f), Vector3.zero, new Vector3(0.026f, 0.045f, 0.026f), bottleMat, false);
        CreatePrimitiveShape(bottle.transform, PrimitiveType.Cylinder, "LabelBand", new Vector3(0f, 0.095f, 0f), Vector3.zero, new Vector3(0.074f, 0.032f, 0.074f), corkMat, false);
    }
}
